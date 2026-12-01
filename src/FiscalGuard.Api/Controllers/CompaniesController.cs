using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FiscalGuard.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/companies")]
public sealed class CompaniesController(
    ICompanyService companyService,
    IFiscalMonitoringService fiscalMonitoringService,
    IAuditService auditService,
    IAuditReportService auditReportService,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CompanySummary>> List(
        [FromQuery] string? search,
        [FromQuery] FiscalStatus? status,
        CancellationToken cancellationToken) =>
        companyService.ListAsync(search, status, cancellationToken);

    [HttpGet("{id:guid}")]
    public Task<CompanyDetails> Get(Guid id, CancellationToken cancellationToken) =>
        companyService.GetAsync(id, cancellationToken);

    [HttpGet("{id:guid}/audit")]
    public async Task<ActionResult<CompanyAuditDto>> GetAudit(Guid id, CancellationToken cancellationToken)
    {
        var audit = await auditService.GetCompanyAsync(id, cancellationToken);
        return audit is null ? NotFound() : Ok(audit);
    }

    [HttpGet("{id:guid}/regulatory-history")]
    public async Task<ActionResult<IReadOnlyList<CompanyRegulatoryHistoryDto>>> GetRegulatoryHistory(Guid id, CancellationToken cancellationToken)
    {
        _ = await companyService.GetAsync(id, cancellationToken);
        var history = await auditService.GetRegulatoryHistoryAsync(id, cancellationToken);
        return Ok(history);
    }

    [HttpGet("{companyId:guid}/regulatory-history/{runId:guid}/report")]
    public async Task<IActionResult> DownloadRegulatoryRunReport(Guid companyId, Guid runId, CancellationToken cancellationToken)
    {
        var company = await companyService.GetAsync(companyId, cancellationToken);
        var pdf = await auditReportService.GenerateRegulatoryRunReportAsync(companyId, runId, cancellationToken);
        return File(pdf, "application/pdf", $"radar-regulatorio-{company.Cnpj}-{runId:N}.pdf");
    }

    [HttpGet("{id:guid}/audit/report")]
    public async Task<IActionResult> DownloadAuditReport(Guid id, CancellationToken cancellationToken)
    {
        var audit = await auditService.GetCompanyAsync(id, cancellationToken);
        if (audit is null)
        {
            return NotFound();
        }

        var pdf = await auditReportService.GenerateCompanyReportAsync(id, cancellationToken);
        var safeName = string.Concat(audit.LegalName.Select(character =>
            char.IsLetterOrDigit(character) ? character : '-')).Trim('-');
        return File(pdf, "application/pdf", $"auditoria-fiscal-{safeName}-{audit.Cnpj}.pdf");
    }

    [HttpGet("{companyId:guid}/consultations/{consultationId:guid}/report")]
    public async Task<IActionResult> DownloadConsultationReport(Guid companyId, Guid consultationId, CancellationToken cancellationToken)
    {
        var company = await companyService.GetAsync(companyId, cancellationToken);
        var pdf = await auditReportService.GenerateConsultationReportAsync(companyId, consultationId, cancellationToken);
        return File(pdf, "application/pdf", $"verificacao-fiscal-{company.Cnpj}-{consultationId:N}.pdf");
    }

    [HttpPost]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)},{nameof(UserRole.Accountant)},{nameof(UserRole.Assistant)}")]
    public Task<CompanySummary> Create(CompanyRequest request, CancellationToken cancellationToken) =>
        companyService.CreateAsync(request, cancellationToken);

    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)},{nameof(UserRole.Accountant)},{nameof(UserRole.Assistant)}")]
    public async Task<CompanyImportResult> Import(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length == 0)
        {
            throw new BusinessRuleException("O arquivo CSV está vazio.");
        }

        if (file.Length > 5 * 1024 * 1024)
        {
            throw new BusinessRuleException("O arquivo CSV não pode ultrapassar 5 MB.");
        }

        await using var stream = file.OpenReadStream();
        return await companyService.ImportCsvAsync(stream, cancellationToken);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)},{nameof(UserRole.Accountant)},{nameof(UserRole.Assistant)}")]
    public Task<CompanyDetails> Update(Guid id, CompanyRequest request, CancellationToken cancellationToken) =>
        companyService.UpdateAsync(id, request, cancellationToken);

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)},{nameof(UserRole.Accountant)}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await companyService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)},{nameof(UserRole.Accountant)}")]
    public Task<CompanyDetails> UpdateStatus(Guid id, UpdateCompanyStatusRequest request, CancellationToken cancellationToken) =>
        companyService.UpdateStatusAsync(id, request, cancellationToken);

    [HttpPost("{id:guid}/consultations")]
    [Authorize(Roles = $"{nameof(UserRole.Owner)},{nameof(UserRole.Administrator)},{nameof(UserRole.Accountant)}")]
    public async Task<ActionResult<FiscalConsultationResult>> Consult(Guid id, CancellationToken cancellationToken)
    {
        if (!bool.TryParse(configuration["Monitoring:AllowManualConsultations"], out var allowed) || !allowed)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "A consulta manual está desativada neste ambiente. As verificações automáticas continuam ativas conforme o plano.",
                Status = StatusCodes.Status403Forbidden
            });
        }

        return Ok(await fiscalMonitoringService.ConsultCompanyAsync(id, cancellationToken));
    }

    [HttpGet("{id:guid}/consultations")]
    public Task<IReadOnlyList<FiscalConsultationDto>> ListConsultations(Guid id, CancellationToken cancellationToken) =>
        companyService.ListConsultationsAsync(id, cancellationToken);

    [HttpGet("{id:guid}/issues")]
    public Task<IReadOnlyList<FiscalIssueDto>> ListIssues(Guid id, CancellationToken cancellationToken) =>
        companyService.ListIssuesAsync(id, cancellationToken);
}
