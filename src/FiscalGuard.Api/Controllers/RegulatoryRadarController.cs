using FiscalGuard.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FiscalGuard.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/regulatory-radar")]
public sealed class RegulatoryRadarController(
    IRegulatoryRadarService regulatoryRadarService,
    IRegulatoryTaxonomyService regulatoryTaxonomyService,
    IRegulatorySourceHealthService regulatorySourceHealthService) : ControllerBase
{
    [HttpGet]
    public Task<RegulatoryRadarSummary> Get([FromQuery] bool forceRefresh, CancellationToken cancellationToken) =>
        regulatoryRadarService.GetLatestAsync(forceRefresh, cancellationToken);

    [HttpGet("taxonomy")]
    public Task<RegulatoryTaxonomySummary> GetTaxonomy(CancellationToken cancellationToken) =>
        regulatoryTaxonomyService.GetAsync(cancellationToken);

    [HttpGet("sources")]
    public Task<RegulatorySourceHealthSummary> GetSources(CancellationToken cancellationToken) =>
        regulatorySourceHealthService.GetAsync(cancellationToken);
}
