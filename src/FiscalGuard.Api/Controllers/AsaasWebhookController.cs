using System.Text.Json;
using FiscalGuard.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FiscalGuard.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/asaas")]
public sealed class AsaasWebhookController(IBillingService billingService) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(256_000)]
    public async Task<IActionResult> Receive(
        [FromHeader(Name = "asaas-access-token")] string? authenticationToken,
        [FromBody] JsonDocument payload,
        CancellationToken cancellationToken)
    {
        await billingService.ProcessAsaasWebhookAsync(authenticationToken, payload, cancellationToken);
        return Ok(new { received = true });
    }
}
