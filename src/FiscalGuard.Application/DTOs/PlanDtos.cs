namespace FiscalGuard.Application;

public sealed record PlanDto(
    string Code,
    string Name,
    int CnpjLimit,
    int UserLimit,
    bool AutomatedMonitoring,
    int MonitoringIntervalMinutes,
    bool EmailAlerts,
    bool FullHistory,
    decimal? MonthlyPrice,
    bool CheckoutConfigured);
