using System.Net.Http.Json;
using System.Net;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FiscalGuard.Infrastructure.Services;

public sealed class RegulatoryRadarService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    IConfiguration configuration,
    IRegulatoryTaxonomyService regulatoryTaxonomy,
    INotificationService notificationService,
    ILogger<RegulatoryRadarService> logger) : IRegulatoryRadarService
{
    private static readonly SemaphoreSlim CacheLock = new(1, 1);
    private static RegulatoryRadarSummary? CachedSummary;
    private static DateTimeOffset CachedUntil;
    private static int CachedLookbackDays;

    private static readonly string[] DefaultThemes =
    [
        "simples nacional",
        "mei",
        "microempresa",
        "empresa de pequeno porte",
        "tributario",
        "nota fiscal",
        "nfse",
        "sped",
        "dctfweb",
        "efd-reinf",
        "reforma tributaria",
        "parcelamento",
        "icms",
        "iss"
    ];

    public Task<RegulatoryRadarSummary> GetLatestAsync(bool forceRefresh, CancellationToken cancellationToken) =>
        GetLatestForOrganizationAsync(
            currentUser.OrganizationId,
            forceRefresh,
            persistCacheHit: false,
            allowExternalFetch: forceRefresh,
            cancellationToken);

    public async Task<RegulatoryRadarSummary> RunForOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        try
        {
            return await GetLatestForOrganizationAsync(organizationId, forceRefresh: false, persistCacheHit: true, allowExternalFetch: true, cancellationToken);
        }
        catch (Exception exception)
        {
            foreach (var entry in db.ChangeTracker.Entries()
                         .Where(entry => entry.Entity is RegulatorySourceRun or RegulatoryDocument or RegulatoryMatch or RegulatoryRadarRun or RegulatoryMatchObservation)
                         .ToList())
            {
                entry.State = EntityState.Detached;
            }

            db.RegulatoryRadarRuns.Add(new RegulatoryRadarRun
            {
                OrganizationId = organizationId,
                StartedAt = DateTimeOffset.UtcNow,
                FinishedAt = DateTimeOffset.UtcNow,
                SourceDataGeneratedAt = DateTimeOffset.UtcNow,
                FromCache = false,
                Success = false,
                Error = exception.Message
            });
            await db.SaveChangesAsync(cancellationToken);
            throw;
        }
    }

    private async Task<RegulatoryRadarSummary> GetLatestForOrganizationAsync(
        Guid organizationId,
        bool forceRefresh,
        bool persistCacheHit,
        bool allowExternalFetch,
        CancellationToken cancellationToken)
    {
        var configuredThemes = configuration
            .GetSection("RegulatoryRadar:Themes")
            .GetChildren()
            .Select(x => x.Value)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .ToArray();
        var themes = configuredThemes.Length > 0 ? configuredThemes : DefaultThemes;
        var baseUrl = configuration["RegulatoryRadar:CamaraBaseUrl"] ?? "https://dadosabertos.camara.leg.br/api/v2/";
        var senadoBaseUrl = configuration["RegulatoryRadar:SenadoBaseUrl"] ?? "https://legis.senado.leg.br/";
        var days = Math.Clamp(
            int.TryParse(configuration["RegulatoryRadar:LookbackDays"], out var configuredDays) ? configuredDays : 30,
            1,
            365);
        var cacheMinutes = int.TryParse(configuration["RegulatoryRadar:CacheMinutes"], out var configuredCache) ? configuredCache : 30;
        if (!forceRefresh && CachedSummary is not null && CachedUntil > DateTimeOffset.UtcNow && CachedLookbackDays == days)
        {
            return await EnrichWithPortfolioAsync(CachedSummary with { FromCache = true, CachedUntil = CachedUntil }, organizationId, persistCacheHit, cancellationToken);
        }

        var persistedSummary = !forceRefresh
            ? await LoadPersistedSnapshotAsync(organizationId, days, cacheMinutes, cancellationToken)
            : null;
        if (persistedSummary is not null &&
            (persistedSummary.CachedUntil > DateTimeOffset.UtcNow || !allowExternalFetch))
        {
            var cachedSummary = persistedSummary with
            {
                FromCache = true,
                CachedUntil = persistedSummary.CachedUntil
            };
            if (cachedSummary.CachedUntil > DateTimeOffset.UtcNow)
            {
                CachedSummary = ToSharedCache(cachedSummary);
                CachedUntil = cachedSummary.CachedUntil!.Value;
                CachedLookbackDays = days;
            }

            return await EnrichWithPortfolioAsync(cachedSummary, organizationId, persistCacheHit, cancellationToken);
        }

        if (!allowExternalFetch)
        {
            return await BuildEmptySummaryAsync(organizationId, themes, cancellationToken);
        }

        await CacheLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && CachedSummary is not null && CachedUntil > DateTimeOffset.UtcNow && CachedLookbackDays == days)
            {
                return await EnrichWithPortfolioAsync(CachedSummary with { FromCache = true, CachedUntil = CachedUntil }, organizationId, persistCacheHit, cancellationToken);
            }

            persistedSummary = !forceRefresh
                ? await LoadPersistedSnapshotAsync(organizationId, days, cacheMinutes, cancellationToken)
                : null;
            if (persistedSummary is not null &&
                (persistedSummary.CachedUntil > DateTimeOffset.UtcNow || !allowExternalFetch))
            {
                var cachedSummary = persistedSummary with { FromCache = true };
                if (cachedSummary.CachedUntil > DateTimeOffset.UtcNow)
                {
                    CachedSummary = ToSharedCache(cachedSummary);
                    CachedUntil = cachedSummary.CachedUntil!.Value;
                    CachedLookbackDays = days;
                }

                return await EnrichWithPortfolioAsync(cachedSummary, organizationId, persistCacheHit, cancellationToken);
            }

            if (!allowExternalFetch)
            {
                return await BuildEmptySummaryAsync(organizationId, themes, cancellationToken);
            }

            using var client = new HttpClient
            {
                BaseAddress = new Uri(baseUrl),
                Timeout = TimeSpan.FromSeconds(15)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FiscalGuardTech-RegulatoryRadar/1.0");
            client.DefaultRequestHeaders.Accept.Clear();
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            var officialResult = await FetchOfficialFeedsAsync(themes, days, cancellationToken);
            var diagnostics = officialResult.Diagnostics.ToList();
            var officialAlerts = officialResult.Alerts
                .OrderByDescending(x => x.PresentedAt ?? DateTimeOffset.MinValue)
                .ToList();

            var legislativeAlerts = new List<RegulatoryAlertDto>();
            var legislativeRun = StartRun("camara", "Câmara dos Deputados - Dados Abertos", $"{baseUrl}proposicoes");
            var legislativeWatch = Stopwatch.StartNew();
            foreach (var theme in themes)
            {
                try
                {
                    var alerts = await FetchThemeAsync(client, theme, days, cancellationToken);
                    legislativeAlerts.AddRange(alerts);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to fetch regulatory theme {Theme}", theme);
                    legislativeRun = legislativeRun with
                    {
                        Success = false,
                        Error = MergeError(legislativeRun.Error, $"{theme}: {ex.Message}")
                    };
                }
            }
            legislativeWatch.Stop();
            diagnostics.Add(legislativeRun with
            {
                FinishedAt = DateTimeOffset.UtcNow,
                DurationMs = legislativeWatch.ElapsedMilliseconds,
                DocumentsFound = legislativeAlerts.Count,
                DocumentsAccepted = legislativeAlerts.GroupBy(x => x.Id).Count(),
                StatusMessage = legislativeAlerts.Count == 0
                    ? "A fonte respondeu, mas nenhum projeto passou pelos temas configurados."
                    : "Proposições encontradas e normalizadas para o radar."
            });

            var senadoResult = await FetchSenadoThemesAsync(senadoBaseUrl, themes, days, cancellationToken);
            legislativeAlerts.AddRange(senadoResult.Alerts);
            diagnostics.Add(senadoResult.Diagnostic);

            var deduplicated = officialAlerts
                .Concat(legislativeAlerts)
                .GroupBy(x => x.Id)
                .Select(group => group.First())
                .OrderByDescending(x => x.SourceType == "Notícia ou ato oficial")
                .ThenByDescending(x => x.PresentedAt ?? DateTimeOffset.MinValue)
                .ToList();

            CachedUntil = DateTimeOffset.UtcNow.AddMinutes(cacheMinutes);
            CachedLookbackDays = days;
            CachedSummary = new RegulatoryRadarSummary(
                DateTimeOffset.UtcNow,
                "Receita Federal, Simples Nacional, Câmara dos Deputados e Senado Federal",
                false,
                CachedUntil,
                themes,
                diagnostics,
                0,
                0,
                "Regras auditáveis por tema, regime tributário, CNAE, UF/município e tags da empresa.",
                deduplicated);

            return await EnrichWithPortfolioAsync(CachedSummary, organizationId, true, cancellationToken);
        }
        finally
        {
            CacheLock.Release();
        }
    }

    private async Task<RegulatoryRadarSummary?> LoadPersistedSnapshotAsync(
        Guid organizationId,
        int lookbackDays,
        int cacheMinutes,
        CancellationToken cancellationToken)
    {
        var json = await db.RegulatoryRadarRuns
            .AsNoTracking()
            .Where(run => run.OrganizationId == organizationId && run.SnapshotJson != null)
            .OrderByDescending(run => run.StartedAt)
            .Select(run => run.SnapshotJson)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var snapshot = JsonSerializer.Deserialize<RegulatoryRadarSummary>(json);
            if (snapshot is null)
            {
                return null;
            }

            var now = DateTimeOffset.UtcNow;
            var cutoff = now.AddDays(-lookbackDays);
            var alerts = snapshot.Alerts
                .Where(alert => alert.PresentedAt is not null && alert.PresentedAt >= cutoff && alert.PresentedAt <= now)
                .ToList();
            var diagnostics = snapshot.Diagnostics
                .Select(diagnostic => diagnostic with
                {
                    DocumentsAccepted = alerts.Count(alert => string.Equals(alert.Source, diagnostic.SourceName, StringComparison.OrdinalIgnoreCase))
                })
                .ToList();
            var cachedUntil = snapshot.CachedUntil ?? snapshot.GeneratedAt.AddMinutes(cacheMinutes);

            return snapshot with
            {
                FromCache = true,
                CachedUntil = cachedUntil,
                Diagnostics = diagnostics,
                Alerts = alerts,
                HasSnapshot = true
            };
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Persisted regulatory radar snapshot is invalid for organization {OrganizationId}", organizationId);
            return null;
        }
    }

    private async Task<RegulatoryRadarSummary> BuildEmptySummaryAsync(
        Guid organizationId,
        IReadOnlyList<string> themes,
        CancellationToken cancellationToken)
    {
        var documentsStored = await db.RegulatoryDocuments.CountAsync(x => x.OrganizationId == organizationId, cancellationToken);
        var matchesStored = await db.RegulatoryMatches.CountAsync(x => x.OrganizationId == organizationId, cancellationToken);
        return new RegulatoryRadarSummary(
            DateTimeOffset.UtcNow,
            "Receita Federal, Simples Nacional, Câmara dos Deputados e Senado Federal",
            true,
            null,
            themes,
            [],
            documentsStored,
            matchesStored,
            "Ainda não há uma coleta do radar salva para esta carteira. Aguardando a rotina automática ou uma atualização manual.",
            [],
            false);
    }

    private static RegulatoryRadarSummary ToSharedCache(RegulatoryRadarSummary summary) => summary with
    {
        FromCache = false,
        Alerts = summary.Alerts
            .Select(alert => alert with { AffectedCompaniesCount = 0, AffectedCompanies = [] })
            .ToList()
    };

    private async Task<(IReadOnlyList<RegulatoryAlertDto> Alerts, IReadOnlyList<RegulatorySourceDiagnosticDto> Diagnostics)> FetchOfficialFeedsAsync(
        IReadOnlyList<string> themes,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        var feeds = GetOfficialFeeds();
        var alerts = new List<RegulatoryAlertDto>();
        var diagnostics = new List<RegulatorySourceDiagnosticDto>();

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FiscalGuardTech-RegulatoryRadar/1.0");
        client.DefaultRequestHeaders.Accept.Clear();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/atom+xml"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/rss+xml"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        foreach (var feed in feeds)
        {
            var run = StartRun(BuildSourceKey(feed.Name), feed.Name, feed.Url);
            var watch = Stopwatch.StartNew();
            try
            {
                var result = await FetchOfficialFeedAsync(client, feed, themes, lookbackDays, cancellationToken);
                alerts.AddRange(result.Alerts);
                watch.Stop();
                diagnostics.Add(run with
                {
                    Success = result.DocumentsFound > 0,
                    FinishedAt = DateTimeOffset.UtcNow,
                    DurationMs = watch.ElapsedMilliseconds,
                    DocumentsFound = result.DocumentsFound,
                    DocumentsAccepted = result.Alerts.Count,
                    Error = result.DocumentsFound == 0
                        ? "A resposta não contém publicações reconhecidas como RSS, Atom ou itens da página oficial."
                        : null,
                    StatusMessage = result.DocumentsFound == 0
                        ? "A fonte respondeu, mas nenhum item de publicação foi reconhecido no conteúdo recebido."
                        : result.Alerts.Count == 0
                            ? $"{result.DocumentsFound} publicações lidas; nenhuma correspondeu aos critérios de relevância fiscal."
                            : $"{result.Alerts.Count} publicações fiscais selecionadas entre {result.DocumentsFound} entradas lidas."
                });
            }
            catch (Exception ex)
            {
                watch.Stop();
                logger.LogWarning(ex, "Failed to fetch official regulatory feed {Feed}", feed.Name);
                diagnostics.Add(run with
                {
                    Success = false,
                    FinishedAt = DateTimeOffset.UtcNow,
                    DurationMs = watch.ElapsedMilliseconds,
                    Error = ex.Message,
                    StatusMessage = "Não foi possível ler esta fonte nesta atualização."
                });
            }
        }

        return (alerts, diagnostics);
    }

    private IReadOnlyList<OfficialFeedConfig> GetOfficialFeeds()
    {
        var configured = configuration
            .GetSection("RegulatoryRadar:OfficialFeeds")
            .GetChildren()
            .Select(x => new OfficialFeedConfig(
                x["Name"] ?? "Fonte oficial",
                x["Url"] ?? string.Empty,
                x["Theme"] ?? "fiscal"))
            .Where(x => Uri.TryCreate(x.Url, UriKind.Absolute, out _))
            .ToArray();

        return configured.Length > 0
            ? configured
            : [
                new(
                    "Receita Federal - Notícias oficiais",
                    "https://www.gov.br/receitafederal/pt-br/assuntos/noticias",
                    "receita federal"),
                new(
                    "Receita Federal / Simples Nacional",
                    "https://www8.receita.fazenda.gov.br/SIMPLESNACIONAL/noticias/TodasNoticias.aspx",
                    "simples nacional")
            ];
    }

    private static async Task<(IReadOnlyList<RegulatoryAlertDto> Alerts, int DocumentsFound)> FetchOfficialFeedAsync(
        HttpClient client,
        OfficialFeedConfig feed,
        IReadOnlyList<string> themes,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(feed.Url, cancellationToken);
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        var looksLikeXml = mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase) ||
            content.TrimStart().StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
            content.TrimStart().StartsWith("<feed", StringComparison.OrdinalIgnoreCase) ||
            content.TrimStart().StartsWith("<rss", StringComparison.OrdinalIgnoreCase);
        var items = looksLikeXml ? ParseOfficialXml(content) : ParseOfficialHtml(content, feed.Url);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-lookbackDays);
        var now = DateTimeOffset.UtcNow;

        var alerts = items
            .Where(item => IsContentItem(item.Type, item.Link))
            .Where(item => item.Date is not null && item.Date >= cutoff && item.Date <= now)
            .Select(item => ToOfficialAlert(item.Title, item.Description, item.Link, item.Date, feed, themes))
            .Where(alert => alert is not null)
            .Select(alert => alert!)
            .OrderByDescending(alert => alert.PresentedAt ?? DateTimeOffset.MinValue)
            .ToList();

        return (alerts, items.Count);
    }

    private static IReadOnlyList<OfficialFeedItem> ParseOfficialXml(string content)
    {
        var document = XDocument.Parse(content, LoadOptions.None);
        return document
            .Descendants()
            .Where(x => x.Name.LocalName.Equals("item", StringComparison.OrdinalIgnoreCase) ||
                x.Name.LocalName.Equals("entry", StringComparison.OrdinalIgnoreCase))
            .Select(item => new OfficialFeedItem(
                CleanText(GetElementValue(item, "title")),
                CleanText(GetFirstElementValue(item, "link") ?? GetLinkHref(item)),
                CleanText(GetFirstElementValue(item, "description", "summary", "content")),
                CleanText(GetElementValue(item, "type") ?? item.Attribute("type")?.Value),
                TryParseDate(GetElementValue(item, "date")) ??
                    TryParseDate(GetElementValue(item, "pubDate")) ??
                    TryParseDate(GetElementValue(item, "published")) ??
                    TryParseDate(GetElementValue(item, "updated"))))
            .Where(item => !string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(item.Link))
            .DistinctBy(item => item.Link, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<OfficialFeedItem> ParseOfficialHtml(string html, string pageUrl)
    {
        var headings = Regex.Matches(html, @"<h[1-6]\b[^>]*>.*?</h[1-6]>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var items = new List<OfficialFeedItem>();
        for (var index = 0; index < headings.Count; index++)
        {
            var heading = headings[index];
            var anchor = Regex.Match(heading.Value, "<a\\b[^>]*href\\s*=\\s*['\\\"](?<url>[^'\\\"]+)['\\\"][^>]*>(?<title>.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!anchor.Success)
            {
                continue;
            }

            var title = CleanText(anchor.Groups["title"].Value);
            var href = WebUtility.HtmlDecode(anchor.Groups["url"].Value);
            if (string.IsNullOrWhiteSpace(title) || !Uri.TryCreate(new Uri(pageUrl), href, out var articleUri))
            {
                continue;
            }

            var contextStart = heading.Index + heading.Length;
            var contextEnd = index + 1 < headings.Count ? headings[index + 1].Index : html.Length;
            var context = CleanText(html[contextStart..contextEnd]);
            var dateMatch = Regex.Match(context, @"\b(?<date>\d{2}/\d{2}/\d{4})\b");
            DateTimeOffset? date = null;
            if (dateMatch.Success && DateTimeOffset.TryParseExact(
                dateMatch.Groups["date"].Value,
                "dd/MM/yyyy",
                CultureInfo.GetCultureInfo("pt-BR"),
                DateTimeStyles.AssumeUniversal,
                out var parsedDate))
            {
                date = parsedDate;
            }

            items.Add(new OfficialFeedItem(title, articleUri.ToString(), context, string.Empty, date));
        }

        return items.DistinctBy(item => item.Link, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static async Task<IReadOnlyList<RegulatoryAlertDto>> FetchThemeAsync(
        HttpClient client,
        string theme,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        var alerts = new List<RegulatoryAlertDto>();
        foreach (var query in BuildQueries(theme))
        {
            var startDate = DateTime.UtcNow.AddDays(-lookbackDays).ToString("yyyy-MM-dd");
            var path = $"proposicoes?keywords={Uri.EscapeDataString(query)}&dataApresentacaoInicio={startDate}&ordem=DESC&ordenarPor=id&itens=15";
            var response = await client.GetFromJsonAsync<CamaraProposicoesResponse>(path, cancellationToken);
            var items = response?.Dados?
                .Where(item => item.DataApresentacao is not null
                    && item.DataApresentacao >= DateTimeOffset.UtcNow.AddDays(-lookbackDays)
                    && item.DataApresentacao <= DateTimeOffset.UtcNow)
                .Where(item => MatchesLegislativeQuery(item.Ementa, query))
                .Select(item => ToAlert(item, theme))
                .ToList() ?? [];

            alerts.AddRange(items);
            if (alerts.Count > 0)
            {
                break;
            }
        }

        return alerts;
    }

    private async Task<(IReadOnlyList<RegulatoryAlertDto> Alerts, RegulatorySourceDiagnosticDto Diagnostic)> FetchSenadoThemesAsync(
        string baseUrl,
        IReadOnlyList<string> themes,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        var run = StartRun("senado", "Senado Federal - Dados Abertos", $"{baseUrl.TrimEnd('/')}/dadosabertos/processo");
        var watch = Stopwatch.StartNew();
        var alerts = new List<RegulatoryAlertDto>();

        try
        {
            using var client = new HttpClient
            {
                BaseAddress = new Uri(baseUrl),
                Timeout = TimeSpan.FromSeconds(15)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FiscalGuardTech-RegulatoryRadar/1.0");
            client.DefaultRequestHeaders.Accept.Clear();
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            foreach (var theme in themes)
            {
                foreach (var query in BuildQueries(theme))
                {
                    var fetched = await FetchSenadoQueryAsync(client, query, theme, lookbackDays, cancellationToken);
                    alerts.AddRange(fetched);
                    if (alerts.Any(x => x.Theme == theme))
                    {
                        break;
                    }
                }
            }

            var accepted = alerts.GroupBy(x => x.Id).Select(x => x.First()).ToList();
            watch.Stop();
            return (
                accepted,
                run with
                {
                    FinishedAt = DateTimeOffset.UtcNow,
                    DurationMs = watch.ElapsedMilliseconds,
                    DocumentsFound = alerts.Count,
                    DocumentsAccepted = accepted.Count,
                    StatusMessage = accepted.Count == 0
                        ? "A fonte respondeu, mas nenhuma matéria do Senado passou pelos temas configurados."
                        : "Matérias do Senado encontradas e normalizadas para o radar."
                });
        }
        catch (Exception ex)
        {
            watch.Stop();
            logger.LogWarning(ex, "Failed to fetch Senado regulatory data");
            return (
                [],
                run with
                {
                    Success = false,
                    FinishedAt = DateTimeOffset.UtcNow,
                    DurationMs = watch.ElapsedMilliseconds,
                    Error = ex.Message,
                    StatusMessage = "Não foi possível consultar o Senado Federal nesta atualização."
                });
        }
    }

    private static async Task<IReadOnlyList<RegulatoryAlertDto>> FetchSenadoQueryAsync(
        HttpClient client,
        string query,
        string theme,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        var startDate = DateTime.UtcNow.AddDays(-lookbackDays).ToString("yyyy-MM-dd");
        var paths = new[]
        {
            $"dadosabertos/processo?termo={Uri.EscapeDataString(query)}&dataInicioApresentacao={startDate}&tramitando=S&v=1",
            $"dadosabertos/materia/pesquisa/lista.json?palavraChave={Uri.EscapeDataString(query)}&tramitando=S&v=7"
        };

        foreach (var path in paths)
        {
            using var response = await client.GetAsync(path, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(json))
            {
                continue;
            }

            using var document = JsonDocument.Parse(json);
            var alerts = ExtractSenadoAlerts(document.RootElement, theme, query, lookbackDays);
            if (alerts.Count > 0)
            {
                return alerts;
            }
        }

        return [];
    }

    private static IReadOnlyList<RegulatoryAlertDto> ExtractSenadoAlerts(JsonElement root, string theme, string query, int lookbackDays)
    {
        var objects = new List<JsonElement>();
        CollectJsonObjects(root, objects);

        return objects
            .Select(item => ToSenadoAlert(item, theme, query, lookbackDays))
            .Where(alert => alert is not null)
            .Select(alert => alert!)
            .GroupBy(x => x.Id)
            .Select(x => x.First())
            .Take(5)
            .ToList();
    }

    private static RegulatoryAlertDto? ToSenadoAlert(JsonElement item, string theme, string query, int lookbackDays)
    {
        var summary = FirstJsonString(item, "ementa", "ementaMateria", "Ementa", "EmentaMateria", "descricaoEmenta", "DescricaoObjetivoProcesso");
        if (string.IsNullOrWhiteSpace(summary) || !MatchesLegislativeQuery(summary, query))
        {
            return null;
        }

        var id = FirstJsonString(item, "idProcesso", "codigoMateria", "CodigoMateria", "codigo", "Codigo", "IdentificacaoProcesso")
            ?? StableHash(summary);
        var sigla = FirstJsonString(item, "sigla", "SiglaMateria", "siglaMateria", "SiglaSubtipoMateria", "siglaTipo") ?? "Matéria";
        var numero = FirstJsonString(item, "numero", "NumeroMateria", "numeroMateria", "NumeroProcesso");
        var ano = FirstJsonString(item, "ano", "AnoMateria", "anoMateria", "AnoProcesso");
        var title = $"{sigla}{(string.IsNullOrWhiteSpace(numero) ? string.Empty : $" {numero}")}{(string.IsNullOrWhiteSpace(ano) ? string.Empty : $"/{ano}")}";
        var date = TryParseDate(FirstJsonString(item, "dataApresentacao", "DataApresentacao", "data", "Data", "DataLeitura"));
        if (date is null || date < DateTimeOffset.UtcNow.AddDays(-lookbackDays) || date > DateTimeOffset.UtcNow)
        {
            return null;
        }

        var url = FirstJsonString(item, "url", "Url", "urlDetalhe", "UrlDetalhe", "link", "Link")
            ?? $"https://legis.senado.leg.br/dadosabertos/materia/{id}";
        var impact = ClassifyImpact(summary, theme);

        return new RegulatoryAlertDto(
            $"senado:{id}",
            title,
            summary,
            "Senado Federal",
            url,
            "Proposição legislativa",
            theme,
            impact.Level,
            impact.Reason,
            impact.BusinessImpact,
            impact.SuggestedAction,
            date,
            0,
            []);
    }

    private static IReadOnlyList<string> BuildQueries(string theme)
    {
        var normalized = theme.ToLowerInvariant();
        return normalized switch
        {
            "tributario" => ["tributario", "tributaria", "tributacao", "imposto"],
            "nota fiscal" => ["nota fiscal", "documento fiscal", "nfs"],
            "nfse" => ["nfse", "nfs-e", "nota fiscal de servico"],
            "sped" => ["sped", "efd", "escrituracao fiscal"],
            "dctfweb" => ["dctfweb", "dctf web"],
            "efd-reinf" => ["efd-reinf", "reinf"],
            "reforma tributaria" => ["reforma tributaria", "cbs", "ibs"],
            "parcelamento" => ["parcelamento", "regularizacao"],
            "empresa de pequeno porte" => ["empresa de pequeno porte", "pequeno porte", "epp"],
            "mei" => ["microempreendedor individual", "mei"],
            "icms" => ["icms"],
            "iss" => ["iss", "imposto sobre servicos"],
            _ => [theme]
        };
    }

    private static RegulatoryAlertDto ToAlert(CamaraProposicao item, string theme)
    {
        var impact = ClassifyImpact(item.Ementa, theme);
        var title = $"{item.SiglaTipo} {item.Numero}/{item.Ano}";
        return new RegulatoryAlertDto(
            item.Id.ToString(),
            title,
            item.Ementa ?? "Proposição legislativa sem ementa resumida.",
            "Câmara dos Deputados",
            $"https://www.camara.leg.br/proposicoesWeb/fichadetramitacao?idProposicao={item.Id}",
            "Proposição legislativa",
            theme,
            impact.Level,
            impact.Reason,
            impact.BusinessImpact,
            impact.SuggestedAction,
            item.DataApresentacao,
            0,
            []);
    }

    private static RegulatoryAlertDto? ToOfficialAlert(
        string title,
        string description,
        string link,
        DateTimeOffset? date,
        OfficialFeedConfig feed,
        IReadOnlyList<string> monitoredThemes)
    {
        var text = $"{title} {description} {feed.Theme}";
        if (!IsRelevantOfficialAlert(text))
        {
            return null;
        }

        var theme = DetectTheme(text, feed.Theme, monitoredThemes);
        var impact = ClassifyOfficialImpact(text, theme);
        var id = $"official:{link}".ToLowerInvariant();

        return new RegulatoryAlertDto(
            id,
            title,
            string.IsNullOrWhiteSpace(description) ? "Publicação oficial sem resumo curto no feed." : description,
            feed.Name,
            link,
            "Notícia ou ato oficial",
            theme,
            impact.Level,
            impact.Reason,
            impact.BusinessImpact,
            impact.SuggestedAction,
            date,
            0,
            []);
    }

    private static (string Level, string Reason, string BusinessImpact, string SuggestedAction) ClassifyImpact(string? summary, string theme)
    {
        var text = $"{summary} {theme}".ToLowerInvariant();
        if (text.Contains("simples") || text.Contains("mei") || text.Contains("microempresa") || text.Contains("empresa de pequeno porte"))
        {
            return (
                "Alto",
                "Tema ligado diretamente a Simples Nacional, MEI ou empresas de pequeno porte.",
                "Pode alterar enquadramento, obrigações, limites ou benefícios usados por clientes de pequeno porte.",
                "Acompanhar a tramitação e separar clientes do Simples/MEI que podem precisar de comunicação preventiva.");
        }

        if (text.Contains("tribut") || text.Contains("imposto") || text.Contains("icms") || text.Contains("iss"))
        {
            return (
                "Médio",
                "Tema tributário com potencial de afetar apuração, documentos fiscais ou compliance.",
                "Pode impactar apuração, compliance fiscal, precificação ou orientação tributária ao cliente.",
                "Avaliar se o tema afeta CNAEs monitorados e registrar pauta para revisão técnica do escritório.");
        }

        if (text.Contains("nota fiscal") || text.Contains("nfs") || text.Contains("documento fiscal"))
        {
            return (
                "Médio",
                "Tema operacional ligado à emissão de documento fiscal.",
                "Pode impactar emissão de documentos fiscais e processos operacionais do cliente.",
                "Monitorar prazos e preparar comunicação objetiva para empresas afetadas.");
        }

        return (
            "Baixo",
            "Tema ainda em acompanhamento, sem regra operacional imediata identificada.",
            "Tema legislativo relacionado ao ambiente de negócios e monitorado para contexto preventivo.",
            "Manter no radar e revisar se a tramitação avançar.");
    }

    private static (string Level, string Reason, string BusinessImpact, string SuggestedAction) ClassifyOfficialImpact(string text, string theme)
    {
        var normalized = Normalize(text);
        if (ContainsAny(normalized, "obrigatoriedade", "obrigatorio", "prazo", "vencimento", "prorroga", "exclusao", "indeferimento", "parada programada", "indisponivel"))
        {
            return (
                "Alto",
                "Publicação oficial com prazo, obrigação, indisponibilidade ou mudança operacional.",
                "Pode exigir ação do escritório ou comunicação preventiva aos clientes afetados.",
                "Separar empresas cruzadas, validar obrigação aplicável e abrir pauta de atendimento antes do prazo indicado.");
        }

        if (ContainsAny(normalized, "resolucao", "instrucao normativa", "ato declaratorio", "decreto", "comunicado", "reforma tributaria", "cbs", "ibs"))
        {
            return (
                "Alto",
                "Publicação oficial com norma ou orientação já divulgada por órgão competente.",
                "Pode alterar procedimento, sistema fiscal, orientação ao cliente ou preparação para nova regra.",
                "Ler a publicação oficial, registrar interpretação técnica e sinalizar clientes do regime ou atividade afetada.");
        }

        if (ContainsAny(normalized, "sped", "dctf", "reinf", "nfse", "nfs-e", "nota fiscal", "documento fiscal", "cnpj"))
        {
            return (
                "Médio",
                "Tema operacional acompanhado na rotina fiscal e cadastral do escritório.",
                "Pode afetar emissão de documentos, cadastro, entrega de declaração ou uso de sistemas oficiais.",
                "Verificar se há clientes com CNAE/regime compatível e preparar checklist operacional.");
        }

        return ClassifyImpact(text, theme);
    }

    private async Task<RegulatoryRadarSummary> EnrichWithPortfolioAsync(
        RegulatoryRadarSummary summary,
        Guid organizationId,
        bool persist,
        CancellationToken cancellationToken)
    {
        var companies = await db.Companies
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active)
            .Select(x => new
            {
                x.Id,
                x.LegalName,
                x.Cnpj,
                x.IsSimplesOption,
                x.IsMeiOption,
                x.MainCnaeCode,
                x.MainCnaeDescription,
                x.PublicAddress,
                x.Tags,
                x.OperationalSegment,
                x.FiscalProfile
            })
            .ToListAsync(cancellationToken);
        var minimumCompanyMatchScore = Math.Clamp(
            int.TryParse(configuration["RegulatoryRadar:MinimumCompanyMatchScore"], out var configuredMinimumScore) ? configuredMinimumScore : 60,
            1,
            100);

        var alertMatches = new Dictionary<string, IReadOnlyList<RegulatoryAffectedCompanyDto>>();
        var alerts = summary.Alerts
            .Select(alert =>
            {
                var affected = companies
                    .Select(company => MatchCompany(alert, company.Id, company.LegalName, company.Cnpj, company.IsSimplesOption, company.IsMeiOption, company.MainCnaeCode, company.MainCnaeDescription, company.PublicAddress, company.Tags, company.OperationalSegment, company.FiscalProfile))
                    .Where(x => x is not null && x.Score >= minimumCompanyMatchScore)
                    .Select(x => x!)
                    .OrderByDescending(x => x.Score)
                    .ToList();
                alertMatches[alert.Id] = affected;

                return alert with
                {
                    AffectedCompaniesCount = affected.Count,
                    AffectedCompanies = affected.Take(5).ToList()
                };
            })
            .ToList();

        if (persist)
        {
            await PersistRadarResultAsync(organizationId, summary, summary.Diagnostics, alerts, alertMatches, cancellationToken);
        }

        var documentsStored = await db.RegulatoryDocuments.CountAsync(x => x.OrganizationId == organizationId, cancellationToken);
        var matchesStored = await db.RegulatoryMatches.CountAsync(x => x.OrganizationId == organizationId, cancellationToken);

        return summary with
        {
            Alerts = alerts,
            DocumentsStored = documentsStored,
            MatchesStored = matchesStored
        };
    }

    private RegulatoryAffectedCompanyDto? MatchCompany(
        RegulatoryAlertDto alert,
        Guid id,
        string legalName,
        string cnpj,
        bool? isSimplesOption,
        bool? isMeiOption,
        string? cnaeCode,
        string? cnaeDescription,
        string? publicAddress,
        string? tags,
        string? operationalSegment,
        string? fiscalProfile)
    {
        var text = Normalize($"{alert.Theme} {alert.Title} {alert.Summary}");
        var segmentSignals = regulatoryTaxonomy.BuildSignals(operationalSegment, fiscalProfile);
        var score = 0;
        var terms = new List<string>();
        var reasons = new List<string>();

        if (ContainsAny(text, "simples", "microempresa", "pequeno porte", "cgsn") && isSimplesOption == true)
        {
            score += 60;
            terms.Add("Simples Nacional");
            reasons.Add("cliente optante pelo Simples Nacional ou pequeno porte");
        }

        if (ContainsAny(text, "mei", "microempreendedor") && isMeiOption == true)
        {
            score += 60;
            terms.Add("MEI");
            reasons.Add("cliente marcado como MEI");
        }

        if (ContainsAny(text, "nfse", "nfs-e", "nota fiscal de servico", "iss") &&
            TextContainsAny(cnaeDescription, "servico servicos contabilidade consultoria tecnologia desenvolvimento suporte manutencao"))
        {
            score += 35;
            terms.Add("serviços/NFS-e/ISS");
            reasons.Add("CNAE sugere prestação de serviços");
        }

        if (TextContainsAny(cnaeDescription, text))
        {
            score += 30;
            terms.Add("CNAE");
            reasons.Add("tema relacionado ao CNAE principal");
        }

        if (TextContainsAny(tags, text))
        {
            score += 30;
            terms.Add("tags");
            reasons.Add("tema relacionado às tags internas da empresa");
        }

        foreach (var signal in segmentSignals)
        {
            if (ContainsAny(text, signal.Terms.ToArray()))
            {
                score += signal.Score;
                terms.Add(signal.Label);
                reasons.Add(signal.Reason);
            }
        }

        var minimumCompanyMatchScore = Math.Clamp(
            int.TryParse(configuration["RegulatoryRadar:MinimumCompanyMatchScore"], out var configuredMinimumScore) ? configuredMinimumScore : 60,
            1,
            100);
        if (score < minimumCompanyMatchScore)
        {
            return null;
        }

        return new(
            id,
            legalName,
            cnpj,
            string.Join("; ", reasons.Distinct()),
            Math.Min(score, 100),
            string.Join(", ", terms.Distinct()));
    }

    private async Task PersistRadarResultAsync(
        Guid organizationId,
        RegulatoryRadarSummary summary,
        IReadOnlyList<RegulatorySourceDiagnosticDto> diagnostics,
        IReadOnlyList<RegulatoryAlertDto> alerts,
        IReadOnlyDictionary<string, IReadOnlyList<RegulatoryAffectedCompanyDto>> matchesByAlertId,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (!summary.FromCache)
        {
            foreach (var diagnostic in diagnostics)
            {
                db.RegulatorySourceRuns.Add(new RegulatorySourceRun
                {
                    OrganizationId = organizationId,
                    SourceKey = diagnostic.SourceKey,
                    SourceName = diagnostic.SourceName,
                    StartedAt = ToUtc(diagnostic.StartedAt),
                    FinishedAt = ToUtc(diagnostic.FinishedAt),
                    Success = diagnostic.Success,
                    DocumentsFound = diagnostic.DocumentsFound,
                    DocumentsAccepted = diagnostic.DocumentsAccepted,
                    DurationMs = diagnostic.DurationMs,
                    Error = diagnostic.Error,
                    StatusMessage = diagnostic.StatusMessage
                });
            }
        }

        var externalIds = alerts.Select(x => BuildExternalId(x.Id)).Distinct().ToList();
        var existingDocuments = await db.RegulatoryDocuments
            .Where(x => x.OrganizationId == organizationId && externalIds.Contains(x.ExternalId))
            .ToDictionaryAsync(x => x.ExternalId, cancellationToken);

        foreach (var alert in alerts)
        {
            var externalId = BuildExternalId(alert.Id);
            if (!existingDocuments.TryGetValue(externalId, out var document))
            {
                document = new RegulatoryDocument
                {
                    OrganizationId = organizationId,
                    ExternalId = externalId,
                    SourceKey = BuildSourceKey(alert.Source),
                    SourceName = alert.Source,
                    SourceType = alert.SourceType,
                    Title = alert.Title,
                    Summary = alert.Summary,
                    SourceUrl = alert.SourceUrl,
                    Theme = alert.Theme,
                    ImpactLevel = alert.ImpactLevel,
                    ImpactReason = alert.ImpactReason,
                    BusinessImpact = alert.BusinessImpact,
                    SuggestedAction = alert.SuggestedAction,
                    RawText = $"{alert.Title}\n{alert.Summary}",
                    SearchText = Normalize($"{alert.Title} {alert.Summary} {alert.Theme} {alert.SourceType}"),
                    PresentedAt = ToUtc(alert.PresentedAt),
                    CapturedAt = DateTimeOffset.UtcNow,
                    RelevanceScore = ToRelevanceScore(alert.ImpactLevel)
                };
                db.RegulatoryDocuments.Add(document);
                existingDocuments[externalId] = document;
            }
            else
            {
                document.SourceName = alert.Source;
                document.SourceType = alert.SourceType;
                document.Title = alert.Title;
                document.Summary = alert.Summary;
                document.SourceUrl = alert.SourceUrl;
                document.Theme = alert.Theme;
                document.ImpactLevel = alert.ImpactLevel;
                document.ImpactReason = alert.ImpactReason;
                document.BusinessImpact = alert.BusinessImpact;
                document.SuggestedAction = alert.SuggestedAction;
                document.SearchText = Normalize($"{alert.Title} {alert.Summary} {alert.Theme} {alert.SourceType}");
                document.PresentedAt = ToUtc(alert.PresentedAt);
                document.RelevanceScore = ToRelevanceScore(alert.ImpactLevel);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        var radarRun = new RegulatoryRadarRun
        {
            OrganizationId = organizationId,
            StartedAt = summary.FromCache || diagnostics.Count == 0 ? startedAt : diagnostics.Min(x => ToUtc(x.StartedAt)),
            FinishedAt = DateTimeOffset.UtcNow,
            SourceDataGeneratedAt = summary.GeneratedAt,
            FromCache = summary.FromCache,
            Success = diagnostics.Any(x => x.Success),
            DocumentsEvaluated = alerts.Count,
            Error = string.Join(" | ", diagnostics.Where(x => !x.Success && !string.IsNullOrWhiteSpace(x.Error)).Select(x => $"{x.SourceName}: {x.Error}").Take(5)) is { Length: > 0 } errors ? errors : null
        };
        db.RegulatoryRadarRuns.Add(radarRun);
        await db.SaveChangesAsync(cancellationToken);

        var documentIds = existingDocuments.Values.Select(x => x.Id).ToList();
        var existingMatches = await db.RegulatoryMatches
            .Where(x => x.OrganizationId == organizationId && documentIds.Contains(x.RegulatoryDocumentId))
            .ToDictionaryAsync(x => $"{x.RegulatoryDocumentId}:{x.CompanyId}", cancellationToken);
        var newlyRelatedByCompany = new Dictionary<Guid, List<RegulatoryEmailMatter>>();

        foreach (var alert in alerts)
        {
            var document = existingDocuments[BuildExternalId(alert.Id)];
            if (!matchesByAlertId.TryGetValue(alert.Id, out var matches))
            {
                continue;
            }

            foreach (var match in matches)
            {
                db.RegulatoryMatchObservations.Add(new RegulatoryMatchObservation
                {
                    OrganizationId = organizationId,
                    RegulatoryRadarRunId = radarRun.Id,
                    RegulatoryDocumentId = document.Id,
                    CompanyId = match.Id,
                    Reason = match.Reason,
                    MatchedTerms = match.MatchedTerms,
                    Score = match.Score
                });
                radarRun.CompanyMatches++;

                var key = $"{document.Id}:{match.Id}";
                if (!existingMatches.TryGetValue(key, out var entity))
                {
                    db.RegulatoryMatches.Add(new RegulatoryMatch
                    {
                        OrganizationId = organizationId,
                        RegulatoryDocumentId = document.Id,
                        CompanyId = match.Id,
                        Reason = match.Reason,
                        MatchedTerms = match.MatchedTerms,
                        Score = match.Score
                    });
                    if (!newlyRelatedByCompany.TryGetValue(match.Id, out var companyMatters))
                    {
                        companyMatters = [];
                        newlyRelatedByCompany[match.Id] = companyMatters;
                    }
                    companyMatters.Add(new RegulatoryEmailMatter(
                        alert.Title,
                        alert.Summary,
                        alert.Source,
                        alert.SourceUrl,
                        alert.Theme,
                        alert.ImpactLevel,
                        match.Score,
                        match.Reason,
                        alert.SuggestedAction));
                }
                else
                {
                    entity.Reason = match.Reason;
                    entity.MatchedTerms = match.MatchedTerms;
                    entity.Score = match.Score;
                }
            }
        }

        foreach (var companyMatches in newlyRelatedByCompany)
        {
            await notificationService.QueueRegulatoryMatchesAsync(
                organizationId,
                radarRun.Id,
                companyMatches.Key,
                companyMatches.Value,
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        var snapshot = summary with
        {
            Alerts = alerts,
            DocumentsStored = await db.RegulatoryDocuments.CountAsync(x => x.OrganizationId == organizationId, cancellationToken),
            MatchesStored = await db.RegulatoryMatches.CountAsync(x => x.OrganizationId == organizationId, cancellationToken),
            HasSnapshot = true
        };
        radarRun.SnapshotJson = JsonSerializer.Serialize(snapshot);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static bool IsContentItem(string type, string link)
    {
        var normalizedType = Normalize(type);
        if (normalizedType.Contains("image") || normalizedType.Contains("folder") || normalizedType.Contains("collection") || normalizedType.Contains("link"))
        {
            return false;
        }

        return Uri.TryCreate(link, UriKind.Absolute, out var uri) &&
            uri.Host.EndsWith("gov.br", StringComparison.OrdinalIgnoreCase) &&
            !link.EndsWith(".png/view", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsRelevantOfficialAlert(string text)
    {
        return ContainsAny(
            text,
            "simples nacional",
            "simples",
            "mei",
            "microempreendedor",
            "microempresa",
            "empresa de pequeno porte",
            "cgsn",
            "optante pelo simples",
            "optante pelo simei",
            "nfse",
            "nfs-e",
            "nota fiscal",
            "documento fiscal",
            "sped",
            "dctf",
            "reinf",
            "das",
            "pgdas",
            "defis",
            "simei",
            "sublimite",
            "optante",
            "icms",
            "iss",
            "cbs",
            "ibs",
            "reforma tributaria",
            "obrigacao acessoria",
            "parcelamento do simples",
            "parcelamento do mei",
            "exclusao do simples",
            "exclusao do mei",
            "regularizacao do simples",
            "regularizacao do mei",
            "receita bruta",
            "resolucao cgsn");
    }

    private static string DetectTheme(string text, string fallback, IReadOnlyList<string> monitoredThemes)
    {
        var normalized = Normalize(text);
        foreach (var theme in monitoredThemes)
        {
            if (ContainsNormalizedTerm(normalized, theme))
            {
                return theme;
            }
        }

        if (ContainsAny(normalized, "nfse", "nfs-e", "nota fiscal", "documento fiscal"))
        {
            return "nota fiscal";
        }

        if (ContainsAny(normalized, "reforma tributaria", "cbs", "ibs", "imposto", "tributario", "tributaria"))
        {
            return "tributário";
        }

        if (ContainsAny(normalized, "mei", "microempreendedor"))
        {
            return "mei";
        }

        if (ContainsAny(normalized, "simples", "cgsn", "microempresa", "pequeno porte"))
        {
            return "simples nacional";
        }

        return fallback;
    }

    private static RegulatorySourceDiagnosticDto StartRun(string sourceKey, string sourceName, string? requestUrl) =>
        new(
            sourceKey,
            sourceName,
            true,
            0,
            0,
            0,
            null,
            requestUrl is null ? "Consulta iniciada." : $"Consulta iniciada em {requestUrl}.",
            DateTimeOffset.UtcNow,
            null);

    private static string? MergeError(string? current, string next) =>
        string.IsNullOrWhiteSpace(current) ? next : $"{current} | {next}";

    private static string? GetElementValue(XElement element, string localName) =>
        element
            .Elements()
            .FirstOrDefault(x => x.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase))
            ?.Value;

    private static string? GetLinkHref(XElement element) =>
        element
            .Elements()
            .Where(x => x.Name.LocalName.Equals("link", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => string.Equals((string?)x.Attribute("rel"), "alternate", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Select(x => (string?)x.Attribute("href"))
            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

    private static string? GetFirstElementValue(XElement element, params string[] localNames) =>
        localNames
            .Select(name => GetElementValue(element, name))
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static string BuildSourceKey(string source)
    {
        var normalized = Normalize(source);
        var key = Regex.Replace(normalized, "[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(key) ? "fonte-oficial" : key[..Math.Min(80, key.Length)];
    }

    private static string BuildExternalId(string value)
    {
        if (value.Length <= 240)
        {
            return value;
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return $"sha256:{Convert.ToHexString(bytes).ToLowerInvariant()}";
    }

    private static string StableHash(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..16];
    }

    private static void CollectJsonObjects(JsonElement element, List<JsonElement> objects)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                objects.Add(element);
                foreach (var property in element.EnumerateObject())
                {
                    CollectJsonObjects(property.Value, objects);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectJsonObjects(item, objects);
                }
                break;
        }
    }

    private static string? FirstJsonString(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var name in names)
        {
            if (TryGetJsonProperty(element, name, out var value))
            {
                var text = JsonValueAsString(value);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return CleanText(text);
                }
            }
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                var nested = FirstJsonString(property.Value, names);
                if (!string.IsNullOrWhiteSpace(nested))
                {
                    return nested;
                }
            }
        }

        return null;
    }

    private static bool TryGetJsonProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? JsonValueAsString(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };

    private static int ToRelevanceScore(string impactLevel) =>
        Normalize(impactLevel) switch
        {
            "critico" => 100,
            "alto" => 80,
            "medio" => 55,
            "baixo" => 25,
            _ => 10
        };

    private static bool ContainsAny(string source, params string[] terms) =>
        terms.Any(term => ContainsNormalizedTerm(source, term));

    private static bool MatchesLegislativeQuery(string? summary, string query) =>
        !string.IsNullOrWhiteSpace(summary) && ContainsNormalizedTerm(summary, query);

    private static bool ContainsNormalizedTerm(string? source, string term)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(term))
        {
            return false;
        }

        var normalizedSource = $" {Regex.Replace(Normalize(source), @"[^a-z0-9]+", " ").Trim()} ";
        var normalizedTerm = $" {Regex.Replace(Normalize(term), @"[^a-z0-9]+", " ").Trim()} ";
        return normalizedSource.Contains(normalizedTerm, StringComparison.Ordinal);
    }

    private static DateTimeOffset? TryParseDate(string? value) =>
        DateTimeOffset.TryParse(value, out var date) ? ToUtc(date) : null;

    private static DateTimeOffset ToUtc(DateTimeOffset value) =>
        value.Offset == TimeSpan.Zero ? value : value.ToUniversalTime();

    private static DateTimeOffset? ToUtc(DateTimeOffset? value) =>
        value.HasValue ? ToUtc(value.Value) : null;

    private static string CleanText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var withoutTags = Regex.Replace(value, "<.*?>", " ");
        return WebUtility.HtmlDecode(withoutTags)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value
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
    }

    private static bool TextContainsAny(string? source, string target)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        var targetTerms = Regex.Replace(Normalize(target), @"[^a-z0-9]+", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);
        return Regex.Replace(Normalize(source), @"[^a-z0-9]+", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(term => term.Length >= 4)
            .Any(targetTerms.Contains);
    }

    private sealed record OfficialFeedItem(string Title, string Link, string Description, string Type, DateTimeOffset? Date);

    private sealed record CamaraProposicoesResponse(
        [property: JsonPropertyName("dados")] IReadOnlyList<CamaraProposicao>? Dados);

    private sealed record CamaraProposicao(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("uri")] string? Uri,
        [property: JsonPropertyName("siglaTipo")] string? SiglaTipo,
        [property: JsonPropertyName("numero")] int? Numero,
        [property: JsonPropertyName("ano")] int? Ano,
        [property: JsonPropertyName("ementa")] string? Ementa,
        [property: JsonPropertyName("dataApresentacao")] DateTimeOffset? DataApresentacao);

    private sealed record OfficialFeedConfig(string Name, string Url, string Theme);
}
