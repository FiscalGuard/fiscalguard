using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace FiscalGuard.Infrastructure.Services;

public sealed class NotificationService(
    FiscalGuardDbContext db) : INotificationService
{
    public async Task CreateForAlertAsync(Alert alert, CancellationToken cancellationToken)
    {
        var recipients = await db.OrganizationUsers
            .AsNoTracking()
            .Where(x => x.OrganizationId == alert.OrganizationId && x.IsActive && x.User!.IsActive)
            .Select(x => x.User!.Email)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var recipient in recipients)
        {
            AddNotification(alert, recipient, NotificationChannel.Internal, NotificationStatus.Sent);
        }

        var emailAlertsEnabled = await db.Subscriptions
            .AsNoTracking()
            .Where(x => x.OrganizationId == alert.OrganizationId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => x.Plan != null && x.Plan.EmailAlerts)
            .FirstOrDefaultAsync(cancellationToken);

        if (emailAlertsEnabled)
        {
            foreach (var recipient in recipients)
            {
                AddNotification(alert, recipient, NotificationChannel.Email, NotificationStatus.Pending);
            }
        }

        await QueueCompanyAlertAsync(alert, cancellationToken);
    }

    public async Task QueueRegulatoryMatchesAsync(
        Guid organizationId,
        Guid radarRunId,
        Guid companyId,
        IReadOnlyList<RegulatoryEmailMatter> matters,
        CancellationToken cancellationToken)
    {
        if (matters.Count == 0)
        {
            return;
        }

        var company = await GetCompanyContactAsync(organizationId, companyId, cancellationToken);
        if (company is null || string.IsNullOrWhiteSpace(company.Email)) return;

        var marker = $"<!-- fiscalguard-radar-run:{radarRunId}:{companyId} -->";
        var alreadyQueued = await db.Notifications.AnyAsync(x =>
            x.OrganizationId == organizationId && x.Channel == NotificationChannel.Email &&
            x.Recipient == company.Email && x.Content.Contains(marker), cancellationToken);
        if (alreadyQueued) return;

        var quantityLabel = matters.Count == 1 ? "1 nova matéria relacionada" : $"{matters.Count} novas matérias relacionadas";
        var subject = $"FiscalGuard | {quantityLabel}";
        var content = $"{subject}\n\n{BuildRegulatoryDigestHtml(company.LegalName, company.Cnpj, matters, marker)}";
        db.Notifications.Add(new Notification
        {
            OrganizationId = organizationId,
            Recipient = company.Email,
            Channel = NotificationChannel.Email,
            Content = content,
            Status = NotificationStatus.Pending
        });
    }

    private async Task QueueCompanyAlertAsync(Alert alert, CancellationToken cancellationToken)
    {
        if (alert.CompanyId is not Guid companyId) return;

        var company = await GetCompanyContactAsync(alert.OrganizationId, companyId, cancellationToken);
        if (company is null || string.IsNullOrWhiteSpace(company.Email)) return;

        var alreadyQueued = await db.Notifications.AnyAsync(x =>
            x.OrganizationId == alert.OrganizationId && x.AlertId == alert.Id &&
            x.Channel == NotificationChannel.Email && x.Recipient == company.Email, cancellationToken);
        if (alreadyQueued) return;

        FiscalIssueEmailDetails? issue = null;
        if (alert.FiscalIssueId is Guid issueId)
        {
            issue = db.FiscalIssues.Local
                .Where(x => x.Id == issueId && x.OrganizationId == alert.OrganizationId)
                .Select(x => new FiscalIssueEmailDetails(x.Title, x.Description, x.Recommendation, x.Severity))
                .FirstOrDefault();
            issue ??= await db.FiscalIssues.AsNoTracking()
                .Where(x => x.Id == issueId && x.OrganizationId == alert.OrganizationId)
                .Select(x => new FiscalIssueEmailDetails(x.Title, x.Description, x.Recommendation, x.Severity))
                .SingleOrDefaultAsync(cancellationToken);
        }
        var issueTitle = issue?.Title ?? alert.Title;
        var subject = $"FiscalGuard | {issueTitle}";
        var content = $"{subject}\n\n{BuildFiscalAlertHtml(company.LegalName, company.Cnpj, issueTitle, issue?.Description ?? alert.Message, issue?.Recommendation, issue?.Severity)}";
        db.Notifications.Add(new Notification
        {
            OrganizationId = alert.OrganizationId,
            AlertId = alert.Id,
            FiscalIssueId = alert.FiscalIssueId,
            Recipient = company.Email,
            Channel = NotificationChannel.Email,
            Content = content,
            Status = NotificationStatus.Pending
        });
    }

    private Task<CompanyContact?> GetCompanyContactAsync(Guid organizationId, Guid companyId, CancellationToken cancellationToken) =>
        db.Companies.AsNoTracking()
            .Where(x => x.Id == companyId && x.OrganizationId == organizationId && x.Status == CompanyStatus.Active)
            .Select(x => new CompanyContact(x.LegalName, x.Cnpj, string.IsNullOrWhiteSpace(x.Email) ? x.Customer!.Email : x.Email))
            .SingleOrDefaultAsync(cancellationToken);

    private static string BuildFiscalAlertHtml(
        string companyName,
        string cnpj,
        string issueTitle,
        string? description,
        string? recommendation,
        IssueSeverity? severity)
    {
        var message = description ?? string.Empty;
        var recommendationSection = string.IsNullOrWhiteSpace(recommendation)
            ? string.Empty
            : $"<h2 style=\"font-size:15px;margin:22px 0 6px\">Próximo passo recomendado</h2><p style=\"line-height:1.6;color:#475569\">{H(recommendation)}</p>";
        var severityLabel = severity switch
        {
            IssueSeverity.Critical => "Crítica",
            IssueSeverity.High => "Alta",
            IssueSeverity.Medium => "Média",
            IssueSeverity.Low => "Baixa",
            _ => "Informativa"
        };
        return $"""<!doctype html><html lang="pt-BR"><body style="margin:0;background:#f4f7fb;font-family:Arial,sans-serif;color:#1e293b"><div style="max-width:640px;margin:32px auto;background:#fff;border:1px solid #dbe3ef;border-radius:12px;overflow:hidden"><div style="background:#172554;padding:22px 28px;color:#fff;font-size:20px;font-weight:700">FiscalGuard <span style="font-weight:400;color:#bfdbfe">Tech</span></div><div style="padding:28px"><p style="margin:0 0 8px;color:#52709a;font-size:13px">AVISO DE MONITORAMENTO</p><h1 style="font-size:22px;margin:0 0 8px">Um sinal foi identificado</h1><p style="margin:0 0 20px;color:#64748b">{H(companyName)} · CNPJ {H(cnpj)}</p><div style="padding:16px;background:#f8fafc;border-radius:8px"><div style="font-weight:700;font-size:17px">{H(issueTitle)}</div><p style="line-height:1.6">{H(message)}</p><span style="display:inline-block;padding:5px 10px;background:#fff7ed;color:#9a3412;border-radius:20px;font-size:12px">Prioridade {severityLabel}</span></div>{recommendationSection}<p style="font-size:12px;color:#64748b;margin-top:24px">Este aviso é informativo e baseado nos dados disponíveis na consulta. Confirme a situação nos canais oficiais antes de tomar decisões.</p></div></div></body></html>""";
    }

    private static string BuildRegulatoryDigestHtml(string companyName, string cnpj, IReadOnlyList<RegulatoryEmailMatter> matters, string marker)
    {
        var quantityLabel = matters.Count == 1 ? "1 matéria oficial" : $"{matters.Count} matérias oficiais";
        var cards = string.Join("", matters.Select(matter => $"""<article style="padding:18px 0;border-top:1px solid #e2e8f0"><p style="margin:0 0 6px;color:#52709a;font-size:12px">{H(matter.SourceName)} · {H(matter.Theme)} · impacto {H(matter.ImpactLevel)} · aderência {matter.MatchScore}/100</p><h2 style="font-size:17px;margin:0 0 8px">{H(matter.Title)}</h2><p style="line-height:1.6;color:#475569">{H(matter.Summary)}</p><p style="line-height:1.6"><strong>Por que foi relacionada:</strong> {H(matter.MatchReason)}</p><p style="line-height:1.6"><strong>Ação sugerida:</strong> {H(matter.SuggestedAction)}</p><a href="{SafeUrl(matter.SourceUrl)}" style="color:#2563eb;font-weight:700">Consultar publicação oficial</a></article>"""));
        return $"""<!doctype html><html lang="pt-BR"><body style="margin:0;background:#f4f7fb;font-family:Arial,sans-serif;color:#1e293b"><div style="max-width:680px;margin:32px auto;background:#fff;border:1px solid #dbe3ef;border-radius:12px;overflow:hidden"><div style="background:#172554;padding:22px 28px;color:#fff;font-size:20px;font-weight:700">FiscalGuard <span style="font-weight:400;color:#bfdbfe">Tech</span></div><div style="padding:28px"><p style="margin:0 0 8px;color:#52709a;font-size:13px">RADAR REGULATÓRIO</p><h1 style="font-size:22px;margin:0 0 8px">Novas matérias relacionadas</h1><p style="margin:0 0 14px;color:#64748b">{H(companyName)} · CNPJ {H(cnpj)}</p><p style="line-height:1.6;color:#475569">O monitoramento identificou {quantityLabel} com aderência ao perfil cadastral e operacional desta empresa.</p>{cards}<p style="font-size:12px;color:#64748b;margin-top:24px">Conteúdo informativo para triagem contábil. A associação é automatizada por aderência temática e não representa conclusão jurídica ou confirmação de obrigação. Confira o texto oficial e a aplicabilidade ao caso.</p></div></div>{marker}</body></html>""";
    }

    private static string H(string value) => WebUtility.HtmlEncode(value);
    private static string SafeUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? H(uri.AbsoluteUri) : "#";
    private sealed record CompanyContact(string LegalName, string Cnpj, string? Email);
    private sealed record FiscalIssueEmailDetails(string Title, string Description, string? Recommendation, IssueSeverity Severity);

    private Notification AddNotification(
        Alert alert,
        string recipient,
        NotificationChannel channel,
        NotificationStatus status)
    {
        var notification = new Notification
        {
            OrganizationId = alert.OrganizationId,
            AlertId = alert.Id,
            FiscalIssueId = alert.FiscalIssueId,
            Recipient = recipient,
            Channel = channel,
            Content = $"{alert.Title}: {alert.Message}",
            Status = status,
            SentAt = status == NotificationStatus.Sent ? DateTimeOffset.UtcNow : null
        };

        db.Notifications.Add(notification);
        return notification;
    }
}
