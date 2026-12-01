using FiscalGuard.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FiscalGuard.Infrastructure.Services;

public sealed class PlanService(FiscalGuardDbContext db, IConfiguration configuration) : IPlanService
{
    public async Task<IReadOnlyList<PlanDto>> ListAsync(CancellationToken cancellationToken)
    {
        var checkoutConfigured = !string.IsNullOrWhiteSpace(configuration["Billing:Asaas:ApiKey"]) &&
            configuration["Billing:Asaas:WebhookToken"]?.Length >= 32 &&
            !string.IsNullOrWhiteSpace(configuration["Billing:Asaas:ReturnUrl"]);
        var plans = await db.Plans
            .OrderBy(x => x.CnpjLimit)
            .ToListAsync(cancellationToken);
        return plans.Select(x => new PlanDto(
                x.Code,
                x.Name,
                x.CnpjLimit,
                x.UserLimit,
                x.AutomatedMonitoring,
                x.MonitoringIntervalMinutes,
                x.EmailAlerts,
                x.FullHistory,
                GetPrice(configuration, x.Code),
                checkoutConfigured))
            .ToList();
    }

    private static decimal? GetPrice(IConfiguration configuration, string code) =>
        decimal.TryParse(configuration[$"Billing:Asaas:PlanPrices:{code}"],
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out var price) && price > 0 ? price : null;
}
