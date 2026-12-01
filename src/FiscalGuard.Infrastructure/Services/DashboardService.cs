using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;

namespace FiscalGuard.Infrastructure.Services;

public sealed class DashboardService(FiscalGuardDbContext db, ICurrentUserContext currentUser) : IDashboardService
{
    public async Task<DashboardSummary> GetAsync(CancellationToken cancellationToken)
    {
        var organizationId = currentUser.OrganizationId;
        var analytics = await BuildAnalyticsAsync(organizationId, cancellationToken);
        var subscription = await db.Subscriptions
            .Include(x => x.Plan)
            .SingleAsync(x => x.OrganizationId == organizationId, cancellationToken);

        return new DashboardSummary(
            await CountCompaniesAsync(organizationId, null, cancellationToken),
            await CountCompaniesAsync(organizationId, FiscalStatus.Regular, cancellationToken),
            await CountCompaniesAsync(organizationId, FiscalStatus.Attention, cancellationToken),
            await CountCompaniesAsync(organizationId, FiscalStatus.Irregular, cancellationToken),
            await CountActiveIssuesAsync(organizationId, cancellationToken),
            await db.Alerts.CountAsync(x => x.OrganizationId == organizationId && !x.IsRead, cancellationToken),
            await db.FiscalConsultations.CountAsync(x => x.OrganizationId == organizationId, cancellationToken),
            await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.RiskLevel == "Alto", cancellationToken),
            await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.RiskLevel == "Critico", cancellationToken),
            await CountCompaniesAsync(organizationId, FiscalStatus.NotConsulted, cancellationToken),
            await CountCompaniesAsync(organizationId, FiscalStatus.QueryError, cancellationToken),
            await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.PublicDataUpdatedAt != null, cancellationToken),
            await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.IsSimplesOption == true, cancellationToken),
            await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.IsSimplesOption == false, cancellationToken),
            await db.FiscalIssues.CountAsync(x => x.OrganizationId == organizationId && x.Recommendation != null, cancellationToken),
            await db.Companies
                .Where(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active)
                .OrderByDescending(x => x.RiskScore)
                .ThenByDescending(x => x.LastConsultedAt)
                .Take(5)
                .Select(x => new DashboardRiskCompany(
                    x.Id,
                    x.LegalName,
                    x.Cnpj,
                    x.FiscalStatus,
                    x.RiskScore,
                    x.RiskLevel,
                    db.FiscalIssues.Count(i => i.OrganizationId == organizationId && i.CompanyId == x.Id
                        && (i.Status == IssueStatus.Open || i.Status == IssueStatus.InReview || i.Status == IssueStatus.Reopened))))
                .ToListAsync(cancellationToken),
            await BuildValueIndicatorsAsync(organizationId, cancellationToken),
            subscription.Plan!.Name,
            subscription.Plan.CnpjLimit,
            CalculateDaysRemaining(subscription.TrialEndsAt),
            analytics);
    }

    private async Task<DashboardPortfolioAnalytics> BuildAnalyticsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var currentMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var firstMonth = currentMonth.AddMonths(-5);

        var issueStatuses = await db.FiscalIssues.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .GroupBy(x => new { x.Status, x.Severity })
            .Select(group => new { group.Key.Status, group.Key.Severity, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var consultations = await db.FiscalConsultations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CreatedAt >= firstMonth)
            .Select(x => new { x.CreatedAt, x.Success })
            .ToListAsync(cancellationToken);

        var recentIssues = await db.FiscalIssues.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId &&
                (x.CreatedAt >= firstMonth || (x.ResolvedAt != null && x.ResolvedAt >= firstMonth)))
            .Select(x => new { x.CreatedAt, x.ResolvedAt })
            .ToListAsync(cancellationToken);

        var radarRuns = await db.RegulatoryRadarRuns.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.StartedAt >= firstMonth)
            .Select(x => new { x.StartedAt, x.Success })
            .ToListAsync(cancellationToken);

        var recentAssociations = await db.RegulatoryMatchObservations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CreatedAt >= firstMonth)
            .Select(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var uniqueMatters = await db.RegulatoryMatchObservations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .Select(x => x.RegulatoryDocumentId)
            .Distinct()
            .CountAsync(cancellationToken);
        var uniqueCompanyMatterAssociations = await db.RegulatoryMatchObservations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .Select(x => new { x.CompanyId, x.RegulatoryDocumentId })
            .Distinct()
            .CountAsync(cancellationToken);

        var monthActivity = Enumerable.Range(0, 6)
            .Select(offset => currentMonth.AddMonths(offset - 5))
            .Select(month => new DashboardMonthActivity(
                month.Year,
                month.Month,
                consultations.Count(x => x.CreatedAt >= month && x.CreatedAt < month.AddMonths(1)),
                recentIssues.Count(x => x.CreatedAt >= month && x.CreatedAt < month.AddMonths(1)),
                recentIssues.Count(x => x.ResolvedAt >= month && x.ResolvedAt < month.AddMonths(1)),
                recentAssociations.Count(x => x >= month && x < month.AddMonths(1)),
                radarRuns.Count(x => x.StartedAt >= month && x.StartedAt < month.AddMonths(1))))
            .ToList();

        return new DashboardPortfolioAnalytics(
            issueStatuses.Where(x => x.Status == IssueStatus.Open).Sum(x => x.Count),
            issueStatuses.Where(x => x.Status == IssueStatus.InReview).Sum(x => x.Count),
            issueStatuses.Where(x => x.Status == IssueStatus.Reopened).Sum(x => x.Count),
            issueStatuses.Where(x => x.Status == IssueStatus.Resolved).Sum(x => x.Count),
            issueStatuses.Where(x => x.Status == IssueStatus.Ignored).Sum(x => x.Count),
            issueStatuses.Where(x => x.Severity == IssueSeverity.Critical && x.Status is IssueStatus.Open or IssueStatus.InReview or IssueStatus.Reopened).Sum(x => x.Count),
            uniqueMatters,
            uniqueCompanyMatterAssociations,
            await db.RegulatoryRadarRuns.CountAsync(x => x.OrganizationId == organizationId, cancellationToken),
            consultations.Count(x => x.Success),
            consultations.Count(x => !x.Success),
            monthActivity);
    }

    private Task<int> CountCompaniesAsync(Guid organizationId, FiscalStatus? fiscalStatus, CancellationToken cancellationToken)
    {
        var query = db.Companies.Where(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active);
        if (fiscalStatus.HasValue)
        {
            query = query.Where(x => x.FiscalStatus == fiscalStatus.Value);
        }

        return query.CountAsync(cancellationToken);
    }

    private static int CalculateDaysRemaining(DateTimeOffset? trialEnd) =>
        trialEnd is null ? 0 : Math.Max(0, (int)Math.Ceiling((trialEnd.Value - DateTimeOffset.UtcNow).TotalDays));

    private Task<int> CountActiveIssuesAsync(Guid organizationId, CancellationToken cancellationToken) =>
        db.FiscalIssues.CountAsync(x => x.OrganizationId == organizationId
            && (x.Status == IssueStatus.Open || x.Status == IssueStatus.InReview || x.Status == IssueStatus.Reopened),
            cancellationToken);

    private async Task<IReadOnlyList<DashboardValueIndicator>> BuildValueIndicatorsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var activeCompanies = await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active, cancellationToken);
        var publicData = await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.PublicDataUpdatedAt != null, cancellationToken);
        var optIn = await db.Companies.CountAsync(x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active && x.IsSimplesOption == true, cancellationToken);
        var openIssues = await CountActiveIssuesAsync(organizationId, cancellationToken);
        var recommendations = await db.FiscalIssues.CountAsync(x => x.OrganizationId == organizationId && x.Recommendation != null, cancellationToken);

        return
        [
            new(
                "Carteira enriquecida",
                $"{publicData}/{activeCompanies}",
                "CNPJs com dados publicos consolidados para decisao do escritorio."),
            new(
                "Enquadramento Simples",
                optIn.ToString(),
                "Empresas identificadas como optantes quando a fonte publica informa o indicador."),
            new(
                "Acoes recomendadas",
                recommendations.ToString(),
                "Orientacoes geradas para acelerar a triagem e o contato com o cliente."),
            new(
                "Pendencias priorizadas",
                openIssues.ToString(),
                "Itens abertos organizados por severidade e score de risco.")
        ];
    }
}
