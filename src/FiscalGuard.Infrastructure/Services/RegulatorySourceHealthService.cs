using FiscalGuard.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FiscalGuard.Infrastructure.Services;

public sealed class RegulatorySourceHealthService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    IConfiguration configuration) : IRegulatorySourceHealthService
{
    public async Task<RegulatorySourceHealthSummary> GetAsync(CancellationToken cancellationToken)
    {
        var organizationId = currentUser.OrganizationId;
        var since = DateTimeOffset.UtcNow.AddDays(-30);

        var runs = await db.RegulatorySourceRuns
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.StartedAt >= since)
            .OrderByDescending(x => x.StartedAt)
            .Take(300)
            .Select(x => new SourceRunProjection(
                x.SourceKey,
                x.SourceName,
                x.StartedAt,
                x.FinishedAt,
                x.Success,
                x.DocumentsFound,
                x.DocumentsAccepted,
                x.DurationMs,
                x.Error,
                x.StatusMessage))
            .ToListAsync(cancellationToken);

        var expectedSources = GetExpectedSources(runs);
        var sourceHealth = expectedSources
            .Select(source => BuildSourceHealth(source, runs.Where(x => x.SourceKey == source.SourceKey).ToList()))
            .OrderBy(x => StatusOrder(x.Status))
            .ThenByDescending(x => x.LastRunAt ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.SourceName)
            .ToList();

        return new RegulatorySourceHealthSummary(
            DateTimeOffset.UtcNow,
            sourceHealth.Count,
            sourceHealth.Count(x => x.Status == "online"),
            sourceHealth.Count(x => x.Status == "attention"),
            sourceHealth.Count(x => x.Status == "offline"),
            runs.Where(x => x.Success).Select(x => (DateTimeOffset?)x.StartedAt).FirstOrDefault(),
            sourceHealth);
    }

    private IReadOnlyList<ExpectedSource> GetExpectedSources(IReadOnlyList<SourceRunProjection> runs)
    {
        var configuredFeeds = configuration
            .GetSection("RegulatoryRadar:OfficialFeeds")
            .GetChildren()
            .Select(feed => feed["Name"])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => new ExpectedSource(BuildSourceKey(name!), name!));

        var defaults = new[]
        {
            new ExpectedSource("camara", "Câmara dos Deputados - Dados Abertos"),
            new ExpectedSource("senado", "Senado Federal - Dados Abertos"),
            new ExpectedSource(BuildSourceKey("Receita Federal - Notícias oficiais"), "Receita Federal - Notícias oficiais"),
            new ExpectedSource(BuildSourceKey("Receita Federal / Simples Nacional"), "Receita Federal / Simples Nacional")
        };

        return defaults
            .Concat(configuredFeeds)
            .Concat(runs.Select(x => new ExpectedSource(x.SourceKey, x.SourceName)))
            .GroupBy(x => x.SourceKey)
            .Select(x => x.First())
            .ToList();
    }

    private static RegulatorySourceHealthDto BuildSourceHealth(ExpectedSource source, IReadOnlyList<SourceRunProjection> runs)
    {
        var lastRun = runs.OrderByDescending(x => x.StartedAt).FirstOrDefault();
        var lastSuccess = runs.Where(x => x.Success).OrderByDescending(x => x.StartedAt).FirstOrDefault();
        var totalRuns = runs.Count;
        var successRate = totalRuns == 0
            ? 0
            : Math.Round(runs.Count(x => x.Success) * 100m / totalRuns, 1);
        var averageDuration = totalRuns == 0
            ? 0
            : Convert.ToInt64(Math.Round(runs.Average(x => x.DurationMs), 0));
        var status = ResolveStatus(lastRun, lastSuccess, successRate);

        return new RegulatorySourceHealthDto(
            source.SourceKey,
            source.SourceName,
            status,
            StatusLabel(status),
            lastRun?.StartedAt,
            lastSuccess?.StartedAt,
            lastRun?.DocumentsFound ?? 0,
            lastRun?.DocumentsAccepted ?? 0,
            totalRuns,
            runs.Sum(x => x.DocumentsAccepted),
            successRate,
            averageDuration,
            lastRun?.Success == false ? lastRun.Error : null,
            lastRun?.StatusMessage ?? EmptyMessage(status));
    }

    private static string ResolveStatus(SourceRunProjection? lastRun, SourceRunProjection? lastSuccess, decimal successRate)
    {
        if (lastRun is null)
        {
            return "not-configured";
        }

        if (lastRun.Success && successRate >= 75)
        {
            return "online";
        }

        if (lastRun.Success || lastSuccess is not null)
        {
            return "attention";
        }

        return "offline";
    }

    private static int StatusOrder(string status) =>
        status switch
        {
            "offline" => 0,
            "attention" => 1,
            "not-configured" => 2,
            _ => 3
        };

    private static string StatusLabel(string status) =>
        status switch
        {
            "online" => "Operando",
            "attention" => "Atenção",
            "offline" => "Falha",
            _ => "Sem execução"
        };

    private static string EmptyMessage(string status) =>
        status == "not-configured"
            ? "Fonte prevista, mas ainda sem execução registrada. Atualize o radar para iniciar a coleta."
            : "Execução registrada.";

    private static string BuildSourceKey(string source)
    {
        var normalized = Normalize(source);
        var key = System.Text.RegularExpressions.Regex.Replace(normalized, "[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(key) ? "fonte-oficial" : key[..Math.Min(80, key.Length)];
    }

    private static string Normalize(string value) =>
        value
            .ToLowerInvariant()
            .Replace("á", "a")
            .Replace("à", "a")
            .Replace("ã", "a")
            .Replace("â", "a")
            .Replace("é", "e")
            .Replace("ê", "e")
            .Replace("í", "i")
            .Replace("ó", "o")
            .Replace("ô", "o")
            .Replace("õ", "o")
            .Replace("ú", "u")
            .Replace("ç", "c");

    private sealed record ExpectedSource(string SourceKey, string SourceName);

    private sealed record SourceRunProjection(
        string SourceKey,
        string SourceName,
        DateTimeOffset StartedAt,
        DateTimeOffset? FinishedAt,
        bool Success,
        int DocumentsFound,
        int DocumentsAccepted,
        long DurationMs,
        string? Error,
        string? StatusMessage);
}
