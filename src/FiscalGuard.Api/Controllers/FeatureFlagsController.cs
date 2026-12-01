using FiscalGuard.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FiscalGuard.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/features")]
public sealed class FeatureFlagsController(IConfiguration configuration) : ControllerBase
{
    [HttpGet]
    public FeatureFlagsDto Get() => new(bool.TryParse(
        configuration["Monitoring:AllowManualConsultations"],
        out var allowed) && allowed);
}
