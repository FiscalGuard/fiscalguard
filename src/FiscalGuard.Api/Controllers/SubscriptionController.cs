using FiscalGuard.Application;
using FiscalGuard.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FiscalGuard.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/subscription")]
public sealed class SubscriptionController(ISubscriptionService subscriptionService, IBillingService billingService) : ControllerBase
{
    [HttpGet]
    public Task<SubscriptionDto> Get(CancellationToken cancellationToken) =>
        subscriptionService.GetAsync(cancellationToken);

    [HttpPatch("plan")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)}")]
    public Task<SubscriptionDto> ChangePlan(ChangeSubscriptionPlanRequest request, CancellationToken cancellationToken) =>
        subscriptionService.ChangePlanAsync(request, cancellationToken);

    [HttpPost("checkout")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)}")]
    public Task<BillingCheckoutDto> CreateCheckout(BillingCheckoutRequest request, CancellationToken cancellationToken) =>
        billingService.CreateCheckoutAsync(request, cancellationToken);

    [HttpGet("checkout/{id:guid}")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)}")]
    public Task<BillingCheckoutStatusDto> GetCheckout(Guid id, CancellationToken cancellationToken) =>
        billingService.GetCheckoutAsync(id, cancellationToken);

    [HttpPost("cancel")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)}")]
    public Task<BillingCancellationDto> Cancel(CancellationToken cancellationToken) =>
        billingService.CancelSubscriptionAsync(cancellationToken);

    [HttpGet("payments")]
    public Task<IReadOnlyList<BillingPaymentDto>> Payments(CancellationToken cancellationToken) =>
        billingService.ListPaymentsAsync(cancellationToken);
}
