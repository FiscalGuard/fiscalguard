using FiscalGuard.Application;
using FiscalGuard.Domain;
using FiscalGuard.Infrastructure;
using FiscalGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FiscalGuard.Tests;

public sealed class IssueDeduplicationTests
{
    [Fact]
    public async Task ConsultCompanyAsync_UpdatesExistingIssueInsteadOfDuplicating()
    {
        var options = new DbContextOptionsBuilder<FiscalGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new FiscalGuardDbContext(options);
        var organizationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var customer = new Customer { OrganizationId = organizationId, LegalName = "Cliente" };
        var company = new Company { OrganizationId = organizationId, Customer = customer, LegalName = "Empresa", Cnpj = "11222333000182", TaxRegime = TaxRegime.SimplesNacional };
        db.Customers.Add(customer);
        db.Companies.Add(company);
        await db.SaveChangesAsync();

        var processor = new FiscalMonitoringProcessor(
            db,
            new StaticFiscalDataProvider(),
            new NoopNotificationService(),
            NullLogger<FiscalMonitoringProcessor>.Instance);
        var service = new FiscalMonitoringService(new TestCurrentUserContext(organizationId, userId), processor);
        await service.ConsultCompanyAsync(company.Id, CancellationToken.None);
        await service.ConsultCompanyAsync(company.Id, CancellationToken.None);

        Assert.Equal(1, await db.FiscalIssues.CountAsync());
        Assert.Equal(2, await db.FiscalConsultations.CountAsync());
        Assert.Equal(43, company.RiskScore);
    }

    [Fact]
    public async Task SuccessfulConsultation_ResolvesFiscalSignalsThatDisappeared()
    {
        var options = new DbContextOptionsBuilder<FiscalGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new FiscalGuardDbContext(options);
        var organizationId = Guid.NewGuid();
        var company = new Company
        {
            OrganizationId = organizationId,
            Customer = new Customer { OrganizationId = organizationId, LegalName = "Cliente" },
            LegalName = "Empresa",
            Cnpj = "11222333000182",
            TaxRegime = TaxRegime.Unknown
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync();

        var provider = new SequenceFiscalDataProvider(
            new FiscalConsultationResult("test", FiscalStatus.Irregular, true, "{}", null,
                [new("same-finding", IssueType.Registration, "Cadastro irregular", "Sinal detectado", IssueSeverity.High)]),
            new FiscalConsultationResult("test", FiscalStatus.Regular, true, "{}", null, []));
        var processor = new FiscalMonitoringProcessor(
            db,
            provider,
            new NoopNotificationService(),
            NullLogger<FiscalMonitoringProcessor>.Instance);

        await processor.ProcessAsync(organizationId, company.Id, null, CancellationToken.None);
        await processor.ProcessAsync(organizationId, company.Id, null, CancellationToken.None);

        var issue = await db.FiscalIssues.SingleAsync();
        Assert.Equal(IssueStatus.Resolved, issue.Status);
        Assert.NotNull(issue.ResolvedAt);
        Assert.Equal(1, await db.FiscalIssueHistory.CountAsync());
        Assert.Equal(18, company.RiskScore);
    }

    [Fact]
    public async Task FailedConsultation_DoesNotResolvePreviousFiscalSignals()
    {
        var options = new DbContextOptionsBuilder<FiscalGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new FiscalGuardDbContext(options);
        var organizationId = Guid.NewGuid();
        var company = new Company
        {
            OrganizationId = organizationId,
            Customer = new Customer { OrganizationId = organizationId, LegalName = "Cliente" },
            LegalName = "Empresa",
            Cnpj = "11222333000182",
            TaxRegime = TaxRegime.Unknown
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync();

        var provider = new SequenceFiscalDataProvider(
            new FiscalConsultationResult("test", FiscalStatus.Irregular, true, "{}", null,
                [new("same-finding", IssueType.Registration, "Cadastro irregular", "Sinal detectado", IssueSeverity.High)]),
            new FiscalConsultationResult("test", FiscalStatus.QueryError, false, "{}", "Fonte indisponível",
                [new("provider-failure", IssueType.IntegrationFailure, "Falha da fonte", "Sem resposta", IssueSeverity.Low)]));
        var processor = new FiscalMonitoringProcessor(
            db,
            provider,
            new NoopNotificationService(),
            NullLogger<FiscalMonitoringProcessor>.Instance);

        await processor.ProcessAsync(organizationId, company.Id, null, CancellationToken.None);
        await processor.ProcessAsync(organizationId, company.Id, null, CancellationToken.None);

        var originalIssue = await db.FiscalIssues.SingleAsync(x => x.DeduplicationKey.Contains("same-finding"));
        Assert.Equal(IssueStatus.Open, originalIssue.Status);
        Assert.Null(originalIssue.ResolvedAt);
    }

    private sealed record TestCurrentUserContext(Guid OrganizationId, Guid UserId) : ICurrentUserContext
    {
        public UserRole Role => UserRole.Owner;
    }

    private sealed class StaticFiscalDataProvider : IFiscalDataProvider
    {
        public Task<FiscalConsultationResult> ConsultAsync(string cnpj, CancellationToken cancellationToken)
        {
            FiscalFinding[] findings = [new("same-finding", IssueType.MissingFiling, "Declaracao pendente", "Teste", IssueSeverity.High)];
            return Task.FromResult(new FiscalConsultationResult("test", FiscalStatus.Irregular, true, "{}", null, findings));
        }
    }

    private sealed class SequenceFiscalDataProvider(params FiscalConsultationResult[] results) : IFiscalDataProvider
    {
        private readonly Queue<FiscalConsultationResult> queuedResults = new(results);

        public Task<FiscalConsultationResult> ConsultAsync(string cnpj, CancellationToken cancellationToken) =>
            Task.FromResult(queuedResults.Dequeue());
    }

    private sealed class NoopNotificationService : INotificationService
    {
        public Task CreateForAlertAsync(Alert alert, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task QueueRegulatoryMatchesAsync(
            Guid organizationId,
            Guid radarRunId,
            Guid companyId,
            IReadOnlyList<RegulatoryEmailMatter> matters,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
