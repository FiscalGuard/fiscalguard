using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FiscalGuard.Infrastructure.Services;

public sealed class SubscriptionService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    IConfiguration configuration) : ISubscriptionService
{
    public async Task<SubscriptionDto> GetAsync(CancellationToken cancellationToken)
    {
        var subscription = await db.Subscriptions
            .Include(x => x.Plan)
            .SingleAsync(x => x.OrganizationId == currentUser.OrganizationId, cancellationToken);

        return await ToDtoAsync(subscription, cancellationToken);
    }

    public async Task<SubscriptionDto> ChangePlanAsync(ChangeSubscriptionPlanRequest request, CancellationToken cancellationToken)
    {
        var plan = await db.Plans.SingleAsync(x => x.Code == request.PlanCode, cancellationToken);
        var subscription = await db.Subscriptions
            .Include(x => x.Plan)
            .SingleAsync(x => x.OrganizationId == currentUser.OrganizationId, cancellationToken);

        if (plan.Code != "free" || !string.IsNullOrWhiteSpace(subscription.ProviderSubscriptionId))
            throw new BusinessRuleException("Planos pagos são ativados após confirmação do pagamento. Use a opção Contratar na tela de planos.");

        await EnsureCurrentUsageFitsPlanAsync(plan, cancellationToken);

        subscription.PlanId = plan.Id;
        subscription.Plan = plan;
        subscription.Status = SubscriptionStatus.Free;
        subscription.TrialEndsAt = null;
        subscription.PastDueSince = null;

        var now = DateTimeOffset.UtcNow;
        var companies = await db.Companies
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.Status == CompanyStatus.Active)
            .ToListAsync(cancellationToken);
        foreach (var company in companies)
        {
            company.NextConsultationAt = company.LastConsultedAt is null
                ? now
                : Max(now, company.LastConsultedAt.Value.AddMinutes(plan.MonitoringIntervalMinutes));
        }

        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = currentUser.OrganizationId,
            UserId = currentUser.UserId,
            Action = "subscription.plan.changed",
            EntityName = nameof(Subscription),
            EntityId = subscription.Id.ToString(),
            AfterValues = plan.Code
        });

        await db.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(subscription, cancellationToken);
    }

    private async Task EnsureCurrentUsageFitsPlanAsync(Plan plan, CancellationToken cancellationToken)
    {
        var activeCompanies = await db.Companies.CountAsync(
            x => x.OrganizationId == currentUser.OrganizationId && x.Status == CompanyStatus.Active,
            cancellationToken);
        var activeUsers = await db.OrganizationUsers.CountAsync(
            x => x.OrganizationId == currentUser.OrganizationId && x.IsActive,
            cancellationToken);

        if (activeCompanies > plan.CnpjLimit)
        {
            throw new BusinessRuleException("A carteira atual excede o limite de CNPJs do plano selecionado.");
        }

        if (activeUsers > plan.UserLimit)
        {
            throw new BusinessRuleException("A equipe atual excede o limite de usuários do plano selecionado.");
        }
    }

    private async Task<SubscriptionDto> ToDtoAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        var activeCompanies = await db.Companies.CountAsync(
            x => x.OrganizationId == currentUser.OrganizationId && x.Status == CompanyStatus.Active,
            cancellationToken);
        var activeUsers = await db.OrganizationUsers.CountAsync(
            x => x.OrganizationId == currentUser.OrganizationId && x.IsActive,
            cancellationToken);

        var graceDays = int.TryParse(configuration["Billing:PastDueGraceDays"], out var configuredGraceDays)
            ? Math.Clamp(configuredGraceDays, 0, 30)
            : 5;
        var graceEndsAt = subscription.PastDueSince?.AddDays(graceDays);
        var effectiveStatus = subscription.Status == SubscriptionStatus.PastDue && graceEndsAt <= DateTimeOffset.UtcNow
            ? SubscriptionStatus.Blocked
            : subscription.Status;

        return new SubscriptionDto(
            subscription.Id,
            subscription.Plan!.Code,
            subscription.Plan.Name,
            effectiveStatus,
            subscription.StartedAt,
            subscription.TrialEndsAt,
            subscription.EndsAt,
            subscription.Plan.CnpjLimit,
            subscription.Plan.UserLimit,
            subscription.Plan.MonitoringIntervalMinutes,
            activeCompanies,
            activeUsers,
            CalculateDaysRemaining(subscription.TrialEndsAt),
            subscription.PastDueSince,
            graceEndsAt,
            subscription.CancellationRequestedAt,
            !string.IsNullOrWhiteSpace(subscription.ProviderSubscriptionId));
    }

    private static int CalculateDaysRemaining(DateTimeOffset? trialEnd) =>
        trialEnd is null ? 0 : Math.Max(0, (int)Math.Ceiling((trialEnd.Value - DateTimeOffset.UtcNow).TotalDays));

    private static DateTimeOffset Max(DateTimeOffset left, DateTimeOffset right) => left >= right ? left : right;
}
