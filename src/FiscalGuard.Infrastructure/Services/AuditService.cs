using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FiscalGuard.Infrastructure.Services;

public sealed class AuditService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    IConfiguration configuration) : IAuditService
{
    public async Task<CompanyAuditDto?> GetCompanyAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var organizationId = currentUser.OrganizationId;
        var minimumRegulatoryMatchScore = Math.Clamp(
            int.TryParse(configuration["RegulatoryRadar:MinimumCompanyMatchScore"], out var configuredMinimumScore) ? configuredMinimumScore : 60,
            1,
            100);

        var companies = await db.Companies
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.Id == companyId)
            .OrderByDescending(x => x.RiskScore)
            .ThenBy(x => x.LegalName)
            .Select(x => new CompanyProjection(
                x.Id,
                x.LegalName,
                x.TradeName,
                x.Cnpj,
                x.FiscalStatus,
                x.RiskScore,
                x.RiskLevel,
                x.RegistrationStatus,
                x.IsSimplesOption,
                x.IsMeiOption,
                x.MainCnaeCode,
                x.MainCnaeDescription,
                x.OperationalSegment,
                x.FiscalProfile,
                x.LastConsultedAt,
                x.CreatedAt))
            .ToListAsync(cancellationToken);

        if (companies.Count == 0)
        {
            return null;
        }

        var companyIds = companies.Select(x => x.Id).ToList();

        var issues = await db.FiscalIssues
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && companyIds.Contains(x.CompanyId))
            .OrderByDescending(x => x.Severity)
            .ThenByDescending(x => x.DetectedAt)
            .Select(x => new IssueProjection(
                x.Id,
                x.CompanyId,
                x.Type,
                x.Title,
                x.Description,
                x.Severity,
                x.Recommendation,
                x.EvidenceType,
                x.DetectedAt,
                x.Status,
                x.AssignedToUserId,
                db.OrganizationUsers.Where(member => member.OrganizationId == organizationId && member.UserId == x.AssignedToUserId)
                    .Select(member => member.User!.Name).FirstOrDefault(),
                x.DueAt,
                x.Decision,
                x.Notes,
                x.ResolvedAt,
                x.CreatedAt))
            .ToListAsync(cancellationToken);

        var latestSuccessfulRunId = await db.RegulatoryRadarRuns
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .OrderByDescending(x => x.StartedAt)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        List<RegulatoryMatchProjection> regulatoryMatches = [];
        if (latestSuccessfulRunId is not null)
        {
            regulatoryMatches = await db.RegulatoryMatchObservations
                .AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && x.RegulatoryRadarRunId == latestSuccessfulRunId && companyIds.Contains(x.CompanyId))
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.RegulatoryDocument!.PresentedAt ?? x.RegulatoryDocument.CapturedAt)
                .Select(x => new RegulatoryMatchProjection(
                    x.CompanyId,
                    x.Score,
                    x.Reason,
                    x.MatchedTerms,
                    x.RegulatoryDocument!.Title,
                    x.RegulatoryDocument.SourceName,
                    x.RegulatoryDocument.ImpactLevel,
                    x.RegulatoryDocument.SuggestedAction,
                    x.RegulatoryDocument.SourceUrl))
                .ToListAsync(cancellationToken);
            regulatoryMatches = regulatoryMatches.Where(x => x.Score >= minimumRegulatoryMatchScore).ToList();
        }

        var companyMonitoring = await BuildCompanyMonitoringAsync(
            companies[0].Id,
            companies[0].CreatedAt,
            issues,
            organizationId,
            cancellationToken);

        var issuesByCompany = issues.GroupBy(x => x.CompanyId).ToDictionary(x => x.Key, x => x.ToList());
        var matchesByCompany = regulatoryMatches.GroupBy(x => x.CompanyId).ToDictionary(x => x.Key, x => x.ToList());

        var auditedCompanies = companies
            .Select(company =>
            {
                issuesByCompany.TryGetValue(company.Id, out var companyIssues);
                matchesByCompany.TryGetValue(company.Id, out var companyMatches);
                companyIssues ??= [];
                companyMatches ??= [];

                var openCompanyIssues = companyIssues.Where(x => IsOpen(x.Status)).ToList();
                var recommendations = BuildRecommendations(company, openCompanyIssues, companyMatches, minimumRegulatoryMatchScore);
                var complianceStatus = ResolveComplianceStatus(company, openCompanyIssues);
                return new CompanyAuditDto(
                    company.Id,
                    company.LegalName,
                    company.TradeName,
                    company.Cnpj,
                    company.FiscalStatus,
                    complianceStatus,
                    company.RiskScore,
                    company.RiskLevel,
                    company.RegistrationStatus,
                    company.IsSimplesOption,
                    company.IsMeiOption,
                    company.MainCnaeCode,
                    company.MainCnaeDescription,
                    company.OperationalSegment,
                    company.FiscalProfile,
                    company.LastConsultedAt,
                    openCompanyIssues.Count,
                    openCompanyIssues.Count(x => x.Severity == IssueSeverity.Critical),
                    companyMatches.Count,
                    minimumRegulatoryMatchScore,
                    companyMonitoring,
                    BuildComplianceSummary(company, companyIssues, companyMatches),
                    recommendations.FirstOrDefault()?.SuggestedAction ?? "Manter monitoramento periódico e registrar próxima revisão da carteira.",
                    recommendations,
                    companyIssues.OrderByDescending(x => x.DetectedAt).Select(x => new AuditCaseDto(
                        x.Id, x.Title, x.Severity.ToString(), x.Status.ToString(), x.DetectedAt,
                        x.AssignedToUserId, x.AssignedToName, x.DueAt, x.Decision, x.Notes, x.Recommendation)).ToList());
            })
            .OrderBy(x => ComplianceOrder(x.ComplianceStatus))
            .ThenByDescending(x => x.RiskScore)
            .ThenByDescending(x => x.OpenIssues)
            .ToList();

        if (auditedCompanies.Count == 0)
        {
            return null;
        }

        return auditedCompanies.Single();
    }

    public async Task<IReadOnlyList<CompanyRegulatoryHistoryDto>> GetRegulatoryHistoryAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var organizationId = currentUser.OrganizationId;
        var companyCreatedAt = await db.Companies
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.Id == companyId)
            .Select(x => (DateTimeOffset?)x.CreatedAt)
            .SingleOrDefaultAsync(cancellationToken);
        if (companyCreatedAt is null)
        {
            return [];
        }

        var runs = await db.RegulatoryRadarRuns
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.StartedAt >= companyCreatedAt)
            .OrderByDescending(x => x.StartedAt)
            .Select(x => new
            {
                x.Id,
                x.StartedAt,
                x.SourceDataGeneratedAt,
                x.FromCache,
                x.Success,
                x.DocumentsEvaluated,
                x.Error
            })
            .ToListAsync(cancellationToken);

        var runIds = runs.Select(x => x.Id).ToList();
        var observations = await db.RegulatoryMatchObservations
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CompanyId == companyId && runIds.Contains(x.RegulatoryRadarRunId))
            .OrderByDescending(x => x.Score)
            .Select(x => new
            {
                x.RegulatoryRadarRunId,
                Matter = new CompanyRegulatoryMatterDto(
                x.RegulatoryDocument!.Title,
                x.RegulatoryDocument.Summary,
                x.RegulatoryDocument.SourceName,
                x.RegulatoryDocument.SourceType,
                x.RegulatoryDocument.SourceUrl,
                x.RegulatoryDocument.Theme,
                x.RegulatoryDocument.ImpactLevel,
                x.Score,
                x.Reason,
                x.MatchedTerms,
                x.RegulatoryDocument.SuggestedAction)
            })
            .ToListAsync(cancellationToken);

        var mattersByRun = observations.GroupBy(x => x.RegulatoryRadarRunId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<CompanyRegulatoryMatterDto>)group.Select(x => x.Matter).ToList());
        return runs.Select(run => new CompanyRegulatoryHistoryDto(
            run.Id,
            run.StartedAt,
            run.SourceDataGeneratedAt,
            run.FromCache,
            run.Success,
            run.DocumentsEvaluated,
            run.Error,
            mattersByRun.GetValueOrDefault(run.Id, [])))
            .ToList();
    }

    private async Task<CompanyMonitoringAnalytics> BuildCompanyMonitoringAsync(
        Guid companyId,
        DateTimeOffset companyCreatedAt,
        IReadOnlyList<IssueProjection> issues,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var currentMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var firstMonth = currentMonth.AddMonths(-5);
        var totalConsultations = await db.FiscalConsultations.CountAsync(
            x => x.OrganizationId == organizationId && x.CompanyId == companyId,
            cancellationToken);
        var successfulConsultations = await db.FiscalConsultations.CountAsync(
            x => x.OrganizationId == organizationId && x.CompanyId == companyId && x.Success,
            cancellationToken);
        var recentConsultations = await db.FiscalConsultations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CompanyId == companyId && x.CreatedAt >= firstMonth)
            .Select(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        var recentRadarRuns = await db.RegulatoryRadarRuns.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.StartedAt >= companyCreatedAt && x.StartedAt >= firstMonth)
            .Select(x => x.StartedAt)
            .ToListAsync(cancellationToken);
        var lastRadarRunAt = await db.RegulatoryRadarRuns.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.StartedAt >= companyCreatedAt)
            .OrderByDescending(x => x.StartedAt)
            .Select(x => (DateTimeOffset?)x.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var recentAssociations = await db.RegulatoryMatchObservations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CompanyId == companyId && x.CreatedAt >= firstMonth)
            .Select(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        var uniqueMatters = await db.RegulatoryMatchObservations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CompanyId == companyId)
            .Select(x => x.RegulatoryDocumentId)
            .Distinct()
            .CountAsync(cancellationToken);

        var monthlyActivity = Enumerable.Range(0, 6)
            .Select(offset => currentMonth.AddMonths(offset - 5))
            .Select(month => new DashboardMonthActivity(
                month.Year,
                month.Month,
                recentConsultations.Count(x => x >= month && x < month.AddMonths(1)),
                issues.Count(x => x.DetectedAt >= month && x.DetectedAt < month.AddMonths(1)),
                issues.Count(x => x.ResolvedAt >= month && x.ResolvedAt < month.AddMonths(1)),
                recentAssociations.Count(x => x >= month && x < month.AddMonths(1)),
                recentRadarRuns.Count(x => x >= month && x < month.AddMonths(1))))
            .ToList();

        return new CompanyMonitoringAnalytics(
            totalConsultations,
            successfulConsultations,
            totalConsultations - successfulConsultations,
            issues.Count(x => x.Status == IssueStatus.Open),
            issues.Count(x => x.Status == IssueStatus.InReview),
            issues.Count(x => x.Status == IssueStatus.Reopened),
            issues.Count(x => x.Status == IssueStatus.Resolved),
            issues.Count(x => x.Status == IssueStatus.Ignored),
            issues.Count(x => x.Severity == IssueSeverity.Critical && IsOpen(x.Status)),
            uniqueMatters,
            lastRadarRunAt,
            monthlyActivity);
    }

    private static IReadOnlyList<AuditRecommendationDto> BuildRecommendations(
        CompanyProjection company,
        IReadOnlyList<IssueProjection> issues,
        IReadOnlyList<RegulatoryMatchProjection> regulatoryMatches,
        int minimumRegulatoryMatchScore)
    {
        var recommendations = issues
            .Take(4)
            .Select(issue => new AuditRecommendationDto(
                Priority(issue.Severity),
                issue.Title,
                issue.Description,
                $"{issue.EvidenceType} - detectado em {issue.DetectedAt:dd/MM/yyyy HH:mm}",
                issue.Recommendation ?? DefaultAction(issue),
                "Pendência fiscal",
                null))
            .ToList();

        recommendations.AddRange(regulatoryMatches
            .Where(match => match.Score >= minimumRegulatoryMatchScore)
            .Select(match => new AuditRecommendationDto(
                match.Score >= 80 ? "Alta" : "Média",
                match.Title,
                $"Publicação oficial relacionada ao perfil da empresa. Termos: {match.MatchedTerms}.",
                $"{match.SourceName} - aderência {match.Score}/100",
                match.SuggestedAction,
                "Radar regulatório",
                match.SourceUrl)));

        if (recommendations.Count == 0 && company.FiscalStatus == FiscalStatus.Regular)
        {
            recommendations.Add(new AuditRecommendationDto(
                "Baixa",
                "Manter acompanhamento preventivo",
                "Empresa sem pendências abertas na auditoria atual.",
                "Histórico interno do FiscalGuard",
                "Manter consulta periódica e registrar nova revisão conforme frequência configurada.",
                "Conformidade",
                null));
        }
        else if (recommendations.Count == 0 && company.FiscalStatus != FiscalStatus.Regular)
        {
            recommendations.Add(new AuditRecommendationDto(
                "Alta",
                "Concluir verificação fiscal",
                "Ainda não há uma consulta pública bem-sucedida suficiente para emitir um parecer de conformidade.",
                "Histórico de consultas do FiscalGuard",
                company.FiscalStatus == FiscalStatus.QueryError
                    ? "Repetir a consulta e validar os dados diretamente nos canais oficiais."
                    : "Executar a primeira consulta pública do CNPJ e revisar os dados retornados.",
                "Cobertura de dados",
                null));
        }

        return recommendations;
    }

    private static string ResolveComplianceStatus(CompanyProjection company, IReadOnlyList<IssueProjection> issues)
    {
        if (company.FiscalStatus == FiscalStatus.Irregular || company.RiskScore >= 80 || issues.Any(x => x.Severity == IssueSeverity.Critical))
        {
            return "Crítico";
        }

        if (company.FiscalStatus is FiscalStatus.NotConsulted or FiscalStatus.Processing)
        {
            return "Não avaliada";
        }

        if (company.FiscalStatus is FiscalStatus.Attention or FiscalStatus.QueryError or FiscalStatus.DataUnavailable ||
            company.RiskScore >= 40 ||
            issues.Count > 0)
        {
            return "Atenção";
        }

        return "Conforme";
    }

    private static string BuildComplianceSummary(
        CompanyProjection company,
        IReadOnlyList<IssueProjection> issues,
        IReadOnlyList<RegulatoryMatchProjection> regulatoryMatches)
    {
        if (company.FiscalStatus is FiscalStatus.NotConsulted or FiscalStatus.Processing)
        {
            return "Ainda não há consulta fiscal concluída. O status não deve ser interpretado como conformidade.";
        }

        if (issues.Any(x => x.Type == IssueType.Registration))
        {
            return "Situação cadastral exige validação antes de novas operações, emissões ou orientação ao cliente.";
        }

        if (issues.Any(x => x.Type == IssueType.SimplesNational))
        {
            return "Enquadramento tributário precisa de revisão para evitar apuração ou comunicação incorreta ao cliente.";
        }

        if (regulatoryMatches.Count > 0)
        {
            return "Há publicações oficiais recentes relacionadas ao perfil fiscal da empresa.";
        }

        if (issues.Count == 0 && company.FiscalStatus == FiscalStatus.Regular)
        {
            return "Sem pendências abertas; manter rotina preventiva e histórico de acompanhamento.";
        }

        return "Empresa com sinais de atenção; revisar pendências e priorizar orientação documentada.";
    }

    private static string DefaultAction(IssueProjection issue) =>
        issue.Type switch
        {
            IssueType.Registration => "Validar situação no comprovante oficial e orientar regularização cadastral.",
            IssueType.SimplesNational => "Conferir enquadramento no Portal do Simples Nacional e revisar regime esperado.",
            IssueType.IntegrationFailure => "Reexecutar consulta e registrar indisponibilidade da fonte externa.",
            IssueType.MissingFiling => "Conferir obrigação acessória no canal oficial e definir responsável pela regularização.",
            IssueType.TaxDebt => "Validar débito em canal autenticado antes de comunicar cobrança ou parcelamento.",
            _ => "Registrar análise do responsável contábil e acompanhar até resolução."
        };

    private static string Priority(IssueSeverity severity) =>
        severity switch
        {
            IssueSeverity.Critical => "Crítica",
            IssueSeverity.High => "Alta",
            IssueSeverity.Medium => "Média",
            _ => "Baixa"
        };

    private static bool IsOpen(IssueStatus status) => status is IssueStatus.Open or IssueStatus.InReview or IssueStatus.Reopened;

    private static int ComplianceOrder(string status) =>
        status switch
        {
            "Crítico" => 0,
            "Atenção" => 1,
            _ => 2
        };

    private sealed record CompanyProjection(
        Guid Id,
        string LegalName,
        string? TradeName,
        string Cnpj,
        FiscalStatus FiscalStatus,
        int RiskScore,
        string RiskLevel,
        string? RegistrationStatus,
        bool? IsSimplesOption,
        bool? IsMeiOption,
        string? MainCnaeCode,
        string? MainCnaeDescription,
        string? OperationalSegment,
        string? FiscalProfile,
        DateTimeOffset? LastConsultedAt,
        DateTimeOffset CreatedAt);

    private sealed record IssueProjection(
        Guid Id,
        Guid CompanyId,
        IssueType Type,
        string Title,
        string Description,
        IssueSeverity Severity,
        string? Recommendation,
        string EvidenceType,
        DateTimeOffset DetectedAt,
        IssueStatus Status,
        Guid? AssignedToUserId,
        string? AssignedToName,
        DateTimeOffset? DueAt,
        string? Decision,
        string? Notes,
        DateTimeOffset? ResolvedAt,
        DateTimeOffset CreatedAt);

    private sealed record RegulatoryMatchProjection(
        Guid CompanyId,
        int Score,
        string Reason,
        string MatchedTerms,
        string Title,
        string SourceName,
        string ImpactLevel,
        string SuggestedAction,
        string SourceUrl);
}
