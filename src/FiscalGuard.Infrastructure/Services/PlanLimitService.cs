using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;

namespace FiscalGuard.Infrastructure.Services;

public sealed class PlanLimitService(FiscalGuardDbContext db) : IPlanLimitService
{
    public async Task EnsureCanAddCompanyAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var subscription = await db.Subscriptions
            .Include(x => x.Plan)
            .SingleAsync(x => x.OrganizationId == organizationId, cancellationToken);

        var trialExpired = subscription.Status == SubscriptionStatus.Trial &&
            subscription.TrialEndsAt is not null &&
            subscription.TrialEndsAt <= DateTimeOffset.UtcNow;

        if (subscription.Status is SubscriptionStatus.Blocked or SubscriptionStatus.PastDue or SubscriptionStatus.Canceled || trialExpired)
        {
            throw new BusinessRuleException("A assinatura está bloqueada ou o período de avaliação terminou.");
        }

        var activeCompanies = await db.Companies.CountAsync(
            x => x.OrganizationId == organizationId && x.Status == CompanyStatus.Active,
            cancellationToken);

        if (activeCompanies >= subscription.Plan!.CnpjLimit)
        {
            throw new BusinessRuleException("O limite de CNPJs do plano foi atingido.");
        }
    }
}
