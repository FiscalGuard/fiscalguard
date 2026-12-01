using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace FiscalGuard.Infrastructure.Services;

public sealed class CompanyService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    IPlanLimitService planLimits) : ICompanyService
{
    public async Task<IReadOnlyList<CompanySummary>> ListAsync(
        string? search,
        FiscalStatus? status,
        CancellationToken cancellationToken)
    {
        var query = db.Companies.Where(x => x.OrganizationId == currentUser.OrganizationId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = search.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.Cnpj.Contains(normalized)
                || x.LegalName.ToLower().Contains(normalized)
                || (x.TradeName != null && x.TradeName.ToLower().Contains(normalized)));
        }

        if (status.HasValue)
        {
            query = query.Where(x => x.FiscalStatus == status.Value);
        }

        return await query
            .OrderBy(x => x.LegalName)
            .Select(x => new CompanySummary(
                x.Id,
                x.LegalName,
                x.TradeName,
                x.Cnpj,
                x.FiscalStatus,
                x.Status,
                x.LastConsultedAt,
                x.NextConsultationAt,
                db.FiscalIssues.Count(i => i.OrganizationId == currentUser.OrganizationId
                    && i.CompanyId == x.Id
                    && (i.Status == IssueStatus.Open || i.Status == IssueStatus.InReview || i.Status == IssueStatus.Reopened)),
                x.RiskScore,
                x.RiskLevel))
            .Take(100)
            .ToListAsync(cancellationToken);
    }

    public async Task<CompanySummary> CreateAsync(CompanyRequest request, CancellationToken cancellationToken)
    {
        var cnpj = Cnpj.Normalize(request.Cnpj);
        if (!Cnpj.IsValid(cnpj))
        {
            throw new BusinessRuleException("Informe um CNPJ válido.");
        }

        await planLimits.EnsureCanAddCompanyAsync(currentUser.OrganizationId, cancellationToken);
        var duplicated = await db.Companies.AnyAsync(
            x => x.OrganizationId == currentUser.OrganizationId && x.Cnpj == cnpj,
            cancellationToken);

        if (duplicated)
        {
            throw new ResourceConflictException("Este CNPJ já está cadastrado nesta carteira.");
        }

        var customer = new Customer
        {
            OrganizationId = currentUser.OrganizationId,
            LegalName = request.LegalName,
            TradeName = request.TradeName,
            Email = request.Email,
            Phone = request.Phone,
            ResponsibleName = request.ResponsibleName,
            Notes = request.Notes
        };
        var company = new Company
        {
            OrganizationId = currentUser.OrganizationId,
            Customer = customer,
            LegalName = request.LegalName,
            TradeName = request.TradeName,
            Cnpj = cnpj,
            StateRegistration = request.StateRegistration,
            TaxRegime = request.TaxRegime,
            Email = request.Email,
            Phone = request.Phone,
            ResponsibleName = request.ResponsibleName,
            Notes = request.Notes,
            Tags = request.Tags,
            OperationalSegment = request.OperationalSegment,
            FiscalProfile = request.FiscalProfile,
            NextConsultationAt = DateTimeOffset.UtcNow
        };

        db.Customers.Add(customer);
        db.Companies.Add(company);
        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = currentUser.OrganizationId,
            UserId = currentUser.UserId,
            Action = "company.created",
            EntityName = nameof(Company),
            EntityId = company.Id.ToString()
        });

        await db.SaveChangesAsync(cancellationToken);
        return ToSummary(company, 0);
    }

    public async Task<CompanyImportResult> ImportCsvAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync(cancellationToken);
        var rows = ParseCsv(content);
        var results = new List<CompanyImportRowResult>();
        var imported = 0;
        var duplicated = 0;
        var invalid = 0;

        if (rows.Count == 0)
        {
            return new CompanyImportResult(0, 0, 0, 0, []);
        }

        var startIndex = LooksLikeHeader(rows[0]) ? 1 : 0;
        if (rows.Count - startIndex > 1000)
        {
            throw new BusinessRuleException("A importação está limitada a 1.000 empresas por arquivo.");
        }
        for (var index = startIndex; index < rows.Count; index++)
        {
            var rowNumber = index + 1;
            var columns = rows[index];
            var cnpj = Cnpj.Normalize(GetColumn(columns, 0));
            if (!Cnpj.IsValid(cnpj))
            {
                invalid++;
                results.Add(new CompanyImportRowResult(rowNumber, cnpj, "invalido", "CNPJ invalido ou ausente.", null));
                continue;
            }

            var exists = await db.Companies.AnyAsync(
                x => x.OrganizationId == currentUser.OrganizationId && x.Cnpj == cnpj,
                cancellationToken);
            if (exists)
            {
                duplicated++;
                results.Add(new CompanyImportRowResult(rowNumber, cnpj, "duplicado", "CNPJ ja estava cadastrado nesta organizacao.", null));
                continue;
            }

            try
            {
                await planLimits.EnsureCanAddCompanyAsync(currentUser.OrganizationId, cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                invalid++;
                results.Add(new CompanyImportRowResult(rowNumber, cnpj, "bloqueado", ex.Message, null));
                continue;
            }

            var legalName = FirstNonEmpty(GetColumn(columns, 1), $"Empresa {cnpj}");
            var tradeName = EmptyToNull(GetColumn(columns, 2));
            var email = EmptyToNull(GetColumn(columns, 3));
            var responsible = EmptyToNull(GetColumn(columns, 4));
            var tags = EmptyToNull(GetColumn(columns, 5));

            var customer = new Customer
            {
                OrganizationId = currentUser.OrganizationId,
                LegalName = legalName,
                TradeName = tradeName,
                Email = email,
                ResponsibleName = responsible
            };
            var company = new Company
            {
                OrganizationId = currentUser.OrganizationId,
                Customer = customer,
                LegalName = legalName,
                TradeName = tradeName,
                Cnpj = cnpj,
                TaxRegime = TaxRegime.Unknown,
                Email = email,
                ResponsibleName = responsible,
                Tags = tags,
                NextConsultationAt = DateTimeOffset.UtcNow,
                RiskScore = 0,
                RiskLevel = "Nao avaliado",
                RiskSummary = "Empresa importada e aguardando primeira consulta fiscal."
            };

            db.Customers.Add(customer);
            db.Companies.Add(company);
            db.AuditLogs.Add(new AuditLog
            {
                OrganizationId = currentUser.OrganizationId,
                UserId = currentUser.UserId,
                Action = "company.imported",
                EntityName = nameof(Company),
                EntityId = company.Id.ToString()
            });

            await db.SaveChangesAsync(cancellationToken);
            imported++;
            results.Add(new CompanyImportRowResult(rowNumber, cnpj, "importado", "Empresa importada com sucesso.", company.Id));
        }

        return new CompanyImportResult(rows.Count - startIndex, imported, duplicated, invalid, results);
    }

    public async Task<CompanyDetails> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var company = await GetCompanyAsync(id, cancellationToken);
        return await ToDetailsAsync(company, cancellationToken);
    }

    public async Task<CompanyDetails> UpdateAsync(Guid id, CompanyRequest request, CancellationToken cancellationToken)
    {
        var company = await GetCompanyAsync(id, cancellationToken);
        var cnpj = Cnpj.Normalize(request.Cnpj);
        if (!Cnpj.IsValid(cnpj))
        {
            throw new BusinessRuleException("Informe um CNPJ válido.");
        }

        var duplicated = await db.Companies.AnyAsync(
            x => x.OrganizationId == currentUser.OrganizationId && x.Id != id && x.Cnpj == cnpj,
            cancellationToken);
        if (duplicated)
        {
            throw new ResourceConflictException("Este CNPJ já está cadastrado nesta carteira.");
        }

        company.LegalName = request.LegalName;
        company.TradeName = request.TradeName;
        company.Cnpj = cnpj;
        company.StateRegistration = request.StateRegistration;
        company.TaxRegime = request.TaxRegime;
        company.Email = request.Email;
        company.Phone = request.Phone;
        company.ResponsibleName = request.ResponsibleName;
        company.Notes = request.Notes;
        company.Tags = request.Tags;
        company.OperationalSegment = request.OperationalSegment;
        company.FiscalProfile = request.FiscalProfile;

        if (company.Customer is not null)
        {
            company.Customer.LegalName = request.LegalName;
            company.Customer.TradeName = request.TradeName;
            company.Customer.Email = request.Email;
            company.Customer.Phone = request.Phone;
            company.Customer.ResponsibleName = request.ResponsibleName;
            company.Customer.Notes = request.Notes;
        }

        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = currentUser.OrganizationId,
            UserId = currentUser.UserId,
            Action = "company.updated",
            EntityName = nameof(Company),
            EntityId = company.Id.ToString()
        });

        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailsAsync(company, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var company = await GetCompanyAsync(id, cancellationToken);

        var issueIds = await db.FiscalIssues
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var consultationIds = await db.FiscalConsultations
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var alertIds = await db.Alerts
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        if (issueIds.Count > 0)
        {
            await db.Notifications
                .Where(x => x.OrganizationId == currentUser.OrganizationId && x.FiscalIssueId != null && issueIds.Contains(x.FiscalIssueId.Value))
                .ExecuteDeleteAsync(cancellationToken);

            await db.FiscalIssueHistory
                .Where(x => x.OrganizationId == currentUser.OrganizationId && issueIds.Contains(x.FiscalIssueId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (alertIds.Count > 0)
        {
            await db.Notifications
                .Where(x => x.OrganizationId == currentUser.OrganizationId && x.AlertId != null && alertIds.Contains(x.AlertId.Value))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (consultationIds.Count > 0)
        {
            await db.FiscalConsultationItems
                .Where(x => x.OrganizationId == currentUser.OrganizationId && consultationIds.Contains(x.FiscalConsultationId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.FiscalIssues
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .ExecuteDeleteAsync(cancellationToken);

        await db.FiscalStatusHistory
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .ExecuteDeleteAsync(cancellationToken);

        await db.FiscalConsultations
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .ExecuteDeleteAsync(cancellationToken);

        await db.Alerts
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .ExecuteDeleteAsync(cancellationToken);

        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = currentUser.OrganizationId,
            UserId = currentUser.UserId,
            Action = "company.deleted",
            EntityName = nameof(Company),
            EntityId = company.Id.ToString(),
            BeforeValues = company.Cnpj
        });

        db.Companies.Remove(company);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<CompanyDetails> UpdateStatusAsync(Guid id, UpdateCompanyStatusRequest request, CancellationToken cancellationToken)
    {
        var company = await GetCompanyAsync(id, cancellationToken);
        company.Status = request.Status;

        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = currentUser.OrganizationId,
            UserId = currentUser.UserId,
            Action = "company.status.updated",
            EntityName = nameof(Company),
            EntityId = company.Id.ToString(),
            AfterValues = request.Status.ToString()
        });

        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailsAsync(company, cancellationToken);
    }

    public async Task<IReadOnlyList<FiscalConsultationDto>> ListConsultationsAsync(Guid id, CancellationToken cancellationToken)
    {
        _ = await GetCompanyAsync(id, cancellationToken);

        var consultations = await db.FiscalConsultations
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .OrderByDescending(x => x.CreatedAt)
            .Take(100)
            .Select(x => new FiscalConsultationDto(
                x.Id,
                x.CompanyId,
                x.Provider,
                x.Success,
                x.NormalizedStatus,
                x.Error,
                x.DurationMs,
                x.CreatedAt,
                Array.Empty<FiscalConsultationFindingDto>()))
            .ToListAsync(cancellationToken);

        if (consultations.Count == 0)
        {
            return consultations;
        }

        var consultationIds = consultations.Select(x => x.Id).ToArray();
        var findings = await db.FiscalConsultationItems.AsNoTracking()
            .Where(x => x.OrganizationId == currentUser.OrganizationId && consultationIds.Contains(x.FiscalConsultationId))
            .OrderBy(x => x.CreatedAt)
            .Select(x => new
            {
                x.FiscalConsultationId,
                Finding = new FiscalConsultationFindingDto(x.Title, x.Description, x.Severity, x.Recommendation, x.EvidenceType)
            })
            .ToListAsync(cancellationToken);
        var findingsByConsultation = findings
            .GroupBy(x => x.FiscalConsultationId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<FiscalConsultationFindingDto>)x.Select(y => y.Finding).ToList());

        return consultations.Select(consultation => consultation with
        {
            Findings = findingsByConsultation.GetValueOrDefault(consultation.Id, Array.Empty<FiscalConsultationFindingDto>())
        }).ToList();
    }

    public async Task<IReadOnlyList<FiscalIssueDto>> ListIssuesAsync(Guid id, CancellationToken cancellationToken)
    {
        _ = await GetCompanyAsync(id, cancellationToken);

        return await db.FiscalIssues
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.CompanyId == id)
            .OrderByDescending(x => x.DetectedAt)
            .Select(x => new FiscalIssueDto(
                x.Id,
                x.CompanyId,
                x.Company!.LegalName,
                x.Type,
                x.Title,
                x.Description,
                x.Severity,
                x.Status,
                x.DetectedAt,
                x.Recommendation,
                x.EvidenceType,
                x.AssignedToUserId,
                db.OrganizationUsers.Where(member => member.OrganizationId == currentUser.OrganizationId && member.UserId == x.AssignedToUserId)
                    .Select(member => member.User!.Name).FirstOrDefault(),
                x.DueAt,
                x.Decision,
                x.Notes))
            .ToListAsync(cancellationToken);
    }

    private async Task<Company> GetCompanyAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Companies
            .Include(x => x.Customer)
            .SingleAsync(x => x.Id == id && x.OrganizationId == currentUser.OrganizationId, cancellationToken);

    private async Task<CompanyDetails> ToDetailsAsync(Company company, CancellationToken cancellationToken)
    {
        var openIssues = await db.FiscalIssues.CountAsync(
            x => x.OrganizationId == currentUser.OrganizationId
                && x.CompanyId == company.Id
                && (x.Status == IssueStatus.Open || x.Status == IssueStatus.InReview || x.Status == IssueStatus.Reopened),
            cancellationToken);

        return new CompanyDetails(
            company.Id,
            company.CustomerId,
            company.LegalName,
            company.TradeName,
            company.Cnpj,
            company.StateRegistration,
            company.TaxRegime,
            company.Email,
            company.Phone,
            company.ResponsibleName,
            company.Notes,
            company.Tags,
            company.OperationalSegment,
            company.FiscalProfile,
            company.FiscalStatus,
            company.Status,
            company.RegistrationStatus,
            company.RegistrationStatusDate,
            company.MainCnaeCode,
            company.MainCnaeDescription,
            company.PublicAddress,
            company.PublicDataSource,
            company.PublicDataUpdatedAt,
            company.IsSimplesOption,
            company.IsMeiOption,
            company.RiskScore,
            company.RiskLevel,
            company.RiskSummary,
            company.LastConsultedAt,
            company.NextConsultationAt,
            openIssues);
    }

    private static CompanySummary ToSummary(Company company, int openIssues) =>
        new(
            company.Id,
            company.LegalName,
            company.TradeName,
            company.Cnpj,
            company.FiscalStatus,
            company.Status,
            company.LastConsultedAt,
            company.NextConsultationAt,
            openIssues,
            company.RiskScore,
            company.RiskLevel);

    private static bool LooksLikeHeader(IReadOnlyList<string> row)
    {
        var first = GetColumn(row, 0);
        return first.Contains("cnpj", StringComparison.OrdinalIgnoreCase);
    }

    private static List<List<string>> ParseCsv(string content)
    {
        var separator = DetectCsvSeparator(content);
        var rows = new List<List<string>>();
        var fields = new List<string>();
        var field = new System.Text.StringBuilder();
        var insideQuotes = false;

        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (character == '"')
            {
                if (insideQuotes && index + 1 < content.Length && content[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else
                {
                    insideQuotes = !insideQuotes;
                }
                continue;
            }

            if (!insideQuotes && character == separator)
            {
                fields.Add(field.ToString().Trim());
                field.Clear();
                continue;
            }

            if (!insideQuotes && character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < content.Length && content[index + 1] == '\n')
                {
                    index++;
                }
                fields.Add(field.ToString().Trim());
                field.Clear();
                if (fields.Any(value => !string.IsNullOrWhiteSpace(value)))
                {
                    rows.Add(fields);
                }
                fields = [];
                continue;
            }

            field.Append(character);
        }

        if (insideQuotes)
        {
            throw new BusinessRuleException("O CSV contém um campo entre aspas sem fechamento.");
        }

        fields.Add(field.ToString().Trim());
        if (fields.Any(value => !string.IsNullOrWhiteSpace(value)))
        {
            rows.Add(fields);
        }

        return rows;
    }

    private static char DetectCsvSeparator(string content)
    {
        var commas = 0;
        var semicolons = 0;
        var insideQuotes = false;
        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (character == '"')
            {
                if (insideQuotes && index + 1 < content.Length && content[index + 1] == '"')
                {
                    index++;
                }
                else
                {
                    insideQuotes = !insideQuotes;
                }
            }
            else if (!insideQuotes && character is '\r' or '\n')
            {
                break;
            }
            else if (!insideQuotes && character == ',')
            {
                commas++;
            }
            else if (!insideQuotes && character == ';')
            {
                semicolons++;
            }
        }

        return semicolons > commas ? ';' : ',';
    }

    private static string GetColumn(IReadOnlyList<string> columns, int index) =>
        columns.Count > index ? columns[index].Trim() : string.Empty;

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))!.Trim();

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
