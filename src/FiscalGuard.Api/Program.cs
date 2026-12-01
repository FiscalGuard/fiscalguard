using FiscalGuard.Api;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Infrastructure;
using FiscalGuard.Infrastructure.Seed;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

ValidateRuntimeConfiguration(builder.Configuration, builder.Environment);

QuestPDF.Settings.License = LicenseType.Community;

builder.Services.AddFiscalGuardApi(builder.Configuration);
builder.Services.AddFiscalGuardInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        app.Logger.LogError(exception, "Request {TraceId} failed.", context.TraceIdentifier);
        context.Response.StatusCode = exception switch
        {
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            ResourceNotFoundException => StatusCodes.Status404NotFound,
            ResourceConflictException => StatusCodes.Status409Conflict,
            DbUpdateConcurrencyException => StatusCodes.Status409Conflict,
            Npgsql.PostgresException { SqlState: "23505" } => StatusCodes.Status409Conflict,
            BusinessRuleException => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status500InternalServerError
        };
        var title = context.Response.StatusCode switch
        {
            StatusCodes.Status400BadRequest => exception?.Message ?? "A solicitação contém dados inválidos ou uma operação não permitida.",
            StatusCodes.Status401Unauthorized => "Não foi possível autenticar a solicitação.",
            StatusCodes.Status404NotFound => exception?.Message ?? "O recurso solicitado não foi encontrado.",
            StatusCodes.Status409Conflict => exception is ResourceConflictException
                ? exception.Message
                : "O registro foi alterado por outra operação. Atualize os dados e tente novamente.",
            _ => "Ocorreu um erro interno. Informe o código de rastreamento ao suporte."
        };
        var extensions = new Dictionary<string, object?>
        {
            ["traceId"] = context.TraceIdentifier
        };
        if (app.Environment.IsDevelopment() && exception is not null)
        {
            extensions["exception"] = exception.GetType().Name;
            extensions["detail"] = exception.GetBaseException().Message;
        }

        await Results.Problem(title: title, statusCode: context.Response.StatusCode, extensions: extensions)
            .ExecuteAsync(context);
    });
});

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
app.UseHttpsRedirection();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<FiscalGuardDbContext>();
    if (app.Environment.IsDevelopment()) await BaselineEnsureCreatedDevelopmentDatabaseAsync(db);
    await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Database:SeedDemo")) await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync(CancellationToken.None);
}
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => true
});
app.MapControllers();
app.MapFallbackToFile("{*path:nonfile}", "index.html");

app.Run();

static async Task BaselineEnsureCreatedDevelopmentDatabaseAsync(FiscalGuardDbContext db)
{
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
            "MigrationId" character varying(150) NOT NULL,
            "ProductVersion" character varying(32) NOT NULL,
            CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
        );
        """);

    await db.Database.ExecuteSqlRawAsync("""
        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        SELECT '20260804235750_InitialCreate', '8.0.8'
        WHERE EXISTS (
            SELECT 1
            FROM information_schema.tables
            WHERE table_schema = 'public' AND table_name = 'Companies'
        )
        AND NOT EXISTS (
            SELECT 1
            FROM "__EFMigrationsHistory"
            WHERE "MigrationId" = '20260804235750_InitialCreate'
        );
        """);
}

static void ValidateRuntimeConfiguration(IConfiguration configuration, IHostEnvironment environment)
{
    var connectionString = configuration.GetConnectionString("DefaultConnection");
    var jwtSecret = configuration["Jwt:Secret"];
    var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("ConnectionStrings:DefaultConnection precisa ser configurada.");
    }

    if (string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < 32)
    {
        throw new InvalidOperationException("Jwt:Secret precisa ter pelo menos 32 bytes e ser fornecido por configuração segura.");
    }

    if (!environment.IsDevelopment() && jwtSecret.Contains("development-only", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException("Substitua o segredo JWT de desenvolvimento por um segredo exclusivo de produção.");
    }

    if (allowedOrigins.Length == 0)
    {
        throw new InvalidOperationException("Configure ao menos uma origem explícita em Cors:AllowedOrigins.");
    }

    if (!environment.IsDevelopment())
    {
        var databaseSettings = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        if (databaseSettings.SslMode is Npgsql.SslMode.Disable or Npgsql.SslMode.Prefer)
        {
            throw new InvalidOperationException("A conexão PostgreSQL de produção precisa exigir TLS (SSL Mode=Require ou VerifyFull).");
        }

        if (allowedOrigins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Todas as origens CORS de produção devem usar HTTPS.");
        }

        if (string.Equals(configuration["FiscalData:Provider"], "Mock", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("O provedor fiscal Mock não pode ser habilitado fora de Development.");
        }

        var requireSmtp = !configuration.GetValue<bool>("Demo:Enabled") || !string.IsNullOrWhiteSpace(configuration["Smtp:Host"]);
        if (requireSmtp && (string.IsNullOrWhiteSpace(configuration["Smtp:Host"]) || string.IsNullOrWhiteSpace(configuration["Smtp:From"])))
        {
            throw new InvalidOperationException("SMTP:Host e Smtp:From são obrigatórios fora de Development.");
        }

        if (requireSmtp && (!bool.TryParse(configuration["Smtp:EnableSsl"], out var smtpSsl) || !smtpSsl))
        {
            throw new InvalidOperationException("O SMTP de produção deve exigir TLS.");
        }

        if (string.IsNullOrWhiteSpace(configuration["Jwt:Issuer"]) || string.IsNullOrWhiteSpace(configuration["Jwt:Audience"]))
        {
            throw new InvalidOperationException("Jwt:Issuer e Jwt:Audience precisam ser configurados.");
        }
    }
}
