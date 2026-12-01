using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Quartz;

namespace FiscalGuard.Infrastructure.Jobs;

[DisallowConcurrentExecution]
public sealed class FiscalMonitoringJob(
    FiscalGuardDbContext db,
    IFiscalMonitoringProcessor processor,
    IRegulatoryRadarService regulatoryRadar,
    ILogger<FiscalMonitoringJob> logger,
    IConfiguration configuration) : IJob
{
    private const long LockKey = 748291036;

    public async Task Execute(IJobExecutionContext context)
    {
        await using var distributedLock = await PostgresAdvisoryLock.TryAcquireAsync(
            db,
            LockKey,
            context.CancellationToken);
        if (distributedLock is null)
        {
            logger.LogDebug("Fiscal monitoring is already running on another instance.");
            return;
        }

        var startedAt = DateTimeOffset.UtcNow;
        var graceDays = int.TryParse(configuration["Billing:PastDueGraceDays"], out var configuredGraceDays)
            ? Math.Clamp(configuredGraceDays, 0, 30)
            : 5;
        var staleProcessingCount = await db.Companies
            .Where(x => x.Status == CompanyStatus.Active
                && x.FiscalStatus == FiscalStatus.Processing
                && x.UpdatedAt <= startedAt.AddMinutes(-20))
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.FiscalStatus, FiscalStatus.QueryError)
                .SetProperty(x => x.NextConsultationAt, startedAt), context.CancellationToken);
        if (staleProcessingCount > 0)
        {
            logger.LogWarning("Recovered {Count} fiscal consultations left in processing state.", staleProcessingCount);
        }

        var dueCompanies = await db.Companies
            .AsNoTracking()
            .Where(x =>
                x.Status == CompanyStatus.Active &&
                x.FiscalStatus != FiscalStatus.Processing &&
                x.NextConsultationAt != null &&
                x.NextConsultationAt <= startedAt &&
                db.Subscriptions.Any(subscription =>
                    subscription.OrganizationId == x.OrganizationId &&
                    subscription.Plan != null &&
                    subscription.Plan.AutomatedMonitoring &&
                    (subscription.Status == SubscriptionStatus.Active
                        || subscription.Status == SubscriptionStatus.Free
                        || (subscription.Status == SubscriptionStatus.Trial
                            && (subscription.TrialEndsAt == null || subscription.TrialEndsAt > startedAt))
                        || (subscription.Status == SubscriptionStatus.PastDue
                            && subscription.PastDueSince != null
                            && subscription.PastDueSince > startedAt.AddDays(-graceDays)))))
            .OrderBy(x => x.NextConsultationAt)
            .Select(x => new DueCompany(x.OrganizationId, x.Id))
            .Take(50)
            .ToListAsync(context.CancellationToken);

        var executions = new Dictionary<Guid, ExecutionSummary>();
        foreach (var company in dueCompanies)
        {
            var summary = executions.GetValueOrDefault(company.OrganizationId) ?? new ExecutionSummary();
            executions[company.OrganizationId] = summary;

            try
            {
                await processor.ProcessAsync(company.OrganizationId, company.CompanyId, null, context.CancellationToken);
                summary.ProcessedItems++;
            }
            catch (Exception ex)
            {
                summary.Errors.Add(ex.Message);
                logger.LogWarning(ex, "Scheduled fiscal monitoring failed for company {CompanyId}", company.CompanyId);
            }
        }

        foreach (var organizationId in executions.Keys)
        {
            try
            {
                await regulatoryRadar.RunForOrganizationAsync(organizationId, context.CancellationToken);
            }
            catch (Exception ex)
            {
                executions[organizationId].Errors.Add($"Radar regulatório: {ex.Message}");
                logger.LogWarning(ex, "Scheduled regulatory radar failed for organization {OrganizationId}", organizationId);
            }
        }

        foreach (var execution in executions)
        {
            db.JobExecutions.Add(new JobExecution
            {
                OrganizationId = execution.Key,
                JobName = nameof(FiscalMonitoringJob),
                StartedAt = startedAt,
                FinishedAt = DateTimeOffset.UtcNow,
                Success = execution.Value.Errors.Count == 0,
                ProcessedItems = execution.Value.ProcessedItems,
                Error = execution.Value.Errors.Count == 0
                    ? null
                    : string.Join(" | ", execution.Value.Errors.Take(5))
            });
        }

        logger.LogInformation("Fiscal monitoring processed {Count} due companies.", dueCompanies.Count);
        await db.SaveChangesAsync(context.CancellationToken);
    }

    private sealed record DueCompany(Guid OrganizationId, Guid CompanyId);

    private sealed class ExecutionSummary
    {
        public int ProcessedItems { get; set; }
        public List<string> Errors { get; } = [];
    }
}
