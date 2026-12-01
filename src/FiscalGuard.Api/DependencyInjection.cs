using System.Text;
using System.Text.Json.Serialization;
using FiscalGuard.Api.Security;
using FiscalGuard.Api.Health;
using FiscalGuard.Application;
using FiscalGuard.Domain;
using FiscalGuard.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Threading.RateLimiting;

namespace FiscalGuard.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddFiscalGuardApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddProblemDetails();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
        });
        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
                policy.WithOrigins(configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"])
                    .AllowAnyHeader()
                    .AllowAnyMethod());
        });

        ConfigureAuthentication(services, configuration);

        services.AddAuthorization();
        services.AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();

        return services;
    }

    private static void ConfigureAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        var jwtSecret = configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret precisa ser configurado.");
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = configuration["Jwt:Issuer"] ?? "FiscalGuard",
                    ValidAudience = configuration["Jwt:Audience"] ?? "FiscalGuard.Client",
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        var organization = context.Principal?.FindFirstValue("organization_id");
                        var role = context.Principal?.FindFirstValue(ClaimTypes.Role);
                        var session = context.Principal?.FindFirstValue("session_id");
                        if (!Guid.TryParse(subject, out var userId)
                            || !Guid.TryParse(organization, out var organizationId)
                            || !Guid.TryParse(session, out var sessionId)
                            || string.IsNullOrWhiteSpace(role))
                        {
                            context.Fail("Token sem associacao valida.");
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<FiscalGuardDbContext>();
                        var sessionIsActive = await db.RefreshTokens
                            .AsNoTracking()
                            .AnyAsync(x => x.SessionId == sessionId
                                && x.RevokedAt == null
                                && x.ExpiresAt > DateTimeOffset.UtcNow,
                                context.HttpContext.RequestAborted);
                        if (!sessionIsActive)
                        {
                            context.Fail("A sessão foi encerrada ou revogada.");
                            return;
                        }

                        var membership = await db.OrganizationUsers
                            .AsNoTracking()
                            .Where(x => x.UserId == userId && x.OrganizationId == organizationId && x.IsActive && x.User!.IsActive)
                            .Select(x => new { x.Role })
                            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

                        if (membership is null || membership.Role.ToString() != role)
                        {
                            context.Fail("A sessao ou o perfil de acesso foi revogado.");
                        }
                    }
                };
            });
    }
}
