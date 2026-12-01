using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FiscalGuard.Infrastructure.Services;

public sealed class AuditReportService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    IAuditService auditService) : IAuditReportService
{
    private const string Navy = "0B326F";
    private const string Blue = "008BD2";
    private const string Ink = "172033";
    private const string Muted = "64748B";
    private const string Line = "E2E8F0";

    public async Task<byte[]> GenerateCompanyReportAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var audit = await auditService.GetCompanyAsync(companyId, cancellationToken)
            ?? throw new ResourceNotFoundException("Empresa não encontrada nesta carteira.");
        var organization = await db.Organizations
            .AsNoTracking()
            .Where(x => x.Id == currentUser.OrganizationId)
            .Select(x => x.Name)
            .SingleAsync(cancellationToken);
        var logoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "fiscalguard-logo.jpeg");
        var logo = File.Exists(logoPath) ? await File.ReadAllBytesAsync(logoPath, cancellationToken) : [];
        var generatedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3));

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(42);
                page.MarginVertical(38);
                page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(9).FontColor(Ink));
                page.Header().Element(header => ComposeHeader(header, logo, organization));
                page.Content().PaddingTop(20).Column(column =>
                {
                    column.Spacing(14);
                    column.Item().Element(element => ComposeTitle(element, generatedAt));
                    column.Item().Element(element => ComposeCompanySummary(element, audit));
                    column.Item().Element(element => ComposeCompliance(element, audit));
                    column.Item().Element(element => ComposeRecommendations(element, audit));
                    column.Item().Element(element => ComposeCaseRegister(element, audit));
                    column.Item().Element(element => ComposeSourcesAndDisclaimer(element, audit));
                });
                page.Footer().PaddingTop(10).BorderTop(1).BorderColor(Line).Row(row =>
                {
                    row.RelativeItem().Text("FiscalGuard Tech  |  Relatório confidencial para uso profissional")
                        .FontSize(8).FontColor(Muted);
                    row.AutoItem().Text(text =>
                    {
                        text.Span("Página ").FontSize(8).FontColor(Muted);
                        text.CurrentPageNumber().FontSize(8).FontColor(Muted);
                        text.Span(" de ").FontSize(8).FontColor(Muted);
                        text.TotalPages().FontSize(8).FontColor(Muted);
                    });
                });
            });
        }).GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, byte[] logo, string organization)
    {
        container.BorderBottom(2).BorderColor(Blue).PaddingBottom(12).Row(row =>
        {
            row.ConstantItem(52).Height(42).AlignMiddle().Element(image =>
            {
                if (logo.Length > 0)
                {
                    image.Image(logo).FitArea();
                }
            });
            row.RelativeItem().PaddingLeft(10).AlignMiddle().Column(column =>
            {
                column.Item().Text("FiscalGuard Tech").FontSize(15).Bold().FontColor(Navy);
                column.Item().Text("INTELIGÊNCIA E CONFORMIDADE FISCAL").FontSize(7).SemiBold().FontColor(Muted).LetterSpacing(1);
            });
            row.AutoItem().AlignMiddle().AlignRight().Text(organization).FontSize(9).SemiBold().FontColor(Muted);
        });
    }

    private static void ComposeTitle(IContainer container, DateTimeOffset generatedAt)
    {
        container.Column(column =>
        {
            column.Item().Text("RELATÓRIO DE AUDITORIA FISCAL").FontSize(19).Bold().FontColor(Navy);
            column.Item().PaddingTop(4).Text($"Dossiê individual da empresa  |  Emitido em {generatedAt:dd/MM/yyyy 'às' HH:mm} (Brasília)")
                .FontSize(9).FontColor(Muted);
        });
    }

    private static void ComposeCompanySummary(IContainer container, CompanyAuditDto audit)
    {
        container.Background("F3F7FB").Border(1).BorderColor(Line).Padding(16).Column(column =>
        {
            column.Item().Text(audit.LegalName).FontSize(15).Bold().FontColor(Navy);
            if (!string.IsNullOrWhiteSpace(audit.TradeName))
            {
                column.Item().PaddingTop(2).Text(audit.TradeName).FontSize(9).FontColor(Muted);
            }
            column.Item().PaddingTop(10).Row(row =>
            {
                row.RelativeItem().Element(cell => KeyValue(cell, "CNPJ", FormatCnpj(audit.Cnpj)));
                row.RelativeItem().Element(cell => KeyValue(cell, "CONFORMIDADE", audit.ComplianceStatus));
                row.RelativeItem().Element(cell => KeyValue(cell, "SCORE DE RISCO", $"{audit.RiskLevel}  {audit.RiskScore}/100"));
            });
        });
    }

    private static void ComposeCompliance(IContainer container, CompanyAuditDto audit)
    {
        container.Column(column =>
        {
            SectionTitle(column, "01", "Resumo de conformidade");
            column.Item().PaddingTop(7).Text(audit.ComplianceSummary).FontSize(10).LineHeight(1.4f);
            column.Item().PaddingTop(9).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                });
                AddDataCell(table, "Situação cadastral", audit.RegistrationStatus ?? "Não consultada");
                AddDataCell(table, "Simples Nacional", PublicOption(audit.IsSimplesOption));
                AddDataCell(table, "MEI", PublicOption(audit.IsMeiOption));
                AddDataCell(table, "Pendências abertas", audit.OpenIssues.ToString());
                AddDataCell(table, "Sinais regulatórios", audit.RegulatorySignals.ToString());
                AddDataCell(table, "Última consulta", audit.LastConsultedAt?.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm") ?? "Sem consulta registrada");
            });
            if (!string.IsNullOrWhiteSpace(audit.MainCnaeCode) || !string.IsNullOrWhiteSpace(audit.OperationalSegment))
            {
                column.Item().PaddingTop(8).Text(text =>
                {
                    text.Span("Perfil econômico: ").SemiBold();
                    text.Span(string.Join("  |  ", new[]
                    {
                        string.IsNullOrWhiteSpace(audit.MainCnaeCode) ? null : $"CNAE {audit.MainCnaeCode} - {audit.MainCnaeDescription}",
                        audit.OperationalSegment,
                        audit.FiscalProfile
                    }.Where(x => !string.IsNullOrWhiteSpace(x))));
                });
            }
        });
    }

    private static void ComposeRecommendations(IContainer container, CompanyAuditDto audit)
    {
        container.Column(column =>
        {
            SectionTitle(column, "02", "Recomendações e plano de ação");
            column.Item().PaddingTop(8).Text(audit.NextAction).FontSize(10).Bold().FontColor(Navy);

            if (audit.Recommendations.Count == 0)
            {
                column.Item().PaddingTop(8).Text("Não há recomendações registradas nesta verificação.").FontColor(Muted);
                return;
            }

            foreach (var recommendation in audit.Recommendations)
            {
                column.Item().PaddingTop(8).BorderLeft(3).BorderColor(Blue).Background("F8FAFC").Padding(10).Column(item =>
                {
                    item.Item().Row(row =>
                    {
                        row.RelativeItem().Text(recommendation.Title).FontSize(10).Bold().FontColor(Navy);
                        row.AutoItem().Text(recommendation.Priority.ToUpperInvariant()).FontSize(7).SemiBold().FontColor(Blue);
                    });
                    item.Item().PaddingTop(4).Text(recommendation.Description).FontSize(9).LineHeight(1.35f);
                    item.Item().PaddingTop(5).Text(text =>
                    {
                        text.Span("Ação recomendada: ").SemiBold();
                        text.Span(recommendation.SuggestedAction);
                    });
                    item.Item().PaddingTop(4).Text($"Evidência: {recommendation.Evidence}  |  Origem: {recommendation.Source}")
                        .FontSize(8).FontColor(Muted);
                    if (!string.IsNullOrWhiteSpace(recommendation.SourceUrl))
                    {
                        item.Item().PaddingTop(3).Text(recommendation.SourceUrl).FontSize(7).FontColor(Blue);
                    }
                });
            }
        });
    }

    private static void ComposeSourcesAndDisclaimer(IContainer container, CompanyAuditDto audit)
    {
        container.Column(column =>
        {
            SectionTitle(column, "04", "Fontes e escopo");
            column.Item().PaddingTop(7).Text(text =>
            {
                text.Span("Dados cadastrais consultados: ").SemiBold().FontSize(8).FontColor(Muted);
                text.Span(audit.LastConsultedAt.HasValue ? "consulta pública registrada no histórico do FiscalGuard." : "nenhuma consulta pública registrada até a emissão deste relatório.").FontSize(8).FontColor(Muted);
            });
            column.Item().PaddingTop(8).Border(1).BorderColor(Line).Padding(9).Text(
                "Este relatório consolida sinais públicos, registros e regras de priorização disponíveis no FiscalGuard na data de emissão. Não representa certidão fiscal, confirmação de inexistência de débitos ou substituição de consulta autenticada nos sistemas oficiais. A análise e as providências cabem ao profissional contábil responsável.")
                .FontSize(8).FontColor(Muted).LineHeight(1.35f);
        });
    }

    private static void ComposeCaseRegister(IContainer container, CompanyAuditDto audit)
    {
        container.Column(column =>
        {
            SectionTitle(column, "03", "Registro de acompanhamento e decisões");
            if (audit.Cases.Count == 0)
            {
                column.Item().PaddingTop(7).Text("Nenhum caso ou recomendação operacional foi registrado para esta empresa.")
                    .FontSize(9).FontColor(Muted);
                return;
            }

            foreach (var issue in audit.Cases)
            {
                column.Item().PaddingTop(8).Border(1).BorderColor(Line).Padding(10).Column(item =>
                {
                    item.Item().Row(row =>
                    {
                        row.RelativeItem().Text(issue.Title).FontSize(9).Bold().FontColor(Navy);
                        row.AutoItem().Text($"{IssueStatusLabel(issue.Status)}  |  {issue.Severity}").FontSize(7).SemiBold().FontColor(Blue);
                    });
                    item.Item().PaddingTop(4).Text(text =>
                    {
                        text.Span("Responsável: ").SemiBold();
                        text.Span(issue.AssignedToName ?? "Não atribuído");
                        text.Span("    Prazo: ").SemiBold();
                        text.Span(issue.DueAt?.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy") ?? "Não definido");
                    });
                    item.Item().PaddingTop(4).Text(text =>
                    {
                        text.Span("Decisão registrada: ").SemiBold();
                        text.Span(issue.Decision ?? "Sem decisão registrada até a emissão deste relatório.");
                    });
                    if (!string.IsNullOrWhiteSpace(issue.Notes))
                    {
                        item.Item().PaddingTop(3).Text(text =>
                        {
                            text.Span("Última anotação: ").SemiBold();
                            text.Span(issue.Notes);
                        });
                    }
                });
            }
        });
    }

    private static string IssueStatusLabel(string status) => status switch
    {
        "Open" => "Aberto",
        "InReview" => "Em análise",
        "Resolved" => "Concluído",
        "Ignored" => "Desconsiderado",
        "Reopened" => "Reaberto",
        _ => status
    };

    private static void SectionTitle(ColumnDescriptor column, string number, string title)
    {
        column.Item().Row(row =>
        {
            row.ConstantItem(28).Text(number).FontSize(9).Bold().FontColor(Blue);
            row.RelativeItem().Text(title).FontSize(12).Bold().FontColor(Navy);
        });
        column.Item().PaddingTop(4).LineHorizontal(1).LineColor(Line);
    }

    private static void KeyValue(IContainer container, string label, string value)
    {
        container.Column(column =>
        {
            column.Item().Text(label).FontSize(7).SemiBold().FontColor(Muted);
            column.Item().PaddingTop(3).Text(value).FontSize(9).Bold().FontColor(Navy);
        });
    }

    private static void AddDataCell(TableDescriptor table, string label, string value)
    {
        table.Cell().BorderBottom(1).BorderColor(Line).PaddingVertical(7).PaddingRight(6).Column(column =>
        {
            column.Item().Text(label).FontSize(7).FontColor(Muted);
            column.Item().PaddingTop(2).Text(value).FontSize(8).SemiBold();
        });
    }

    private static string PublicOption(bool? value) => value switch
    {
        true => "Optante (indicador público)",
        false => "Não optante (indicador público)",
        _ => "Não informado"
    };

    private static string FormatCnpj(string value)
    {
        var digits = new string(value.Where(char.IsDigit).ToArray());
        return digits.Length == 14
            ? $"{digits[..2]}.{digits[2..5]}.{digits[5..8]}/{digits[8..12]}-{digits[12..]}"
            : value;
    }
}
