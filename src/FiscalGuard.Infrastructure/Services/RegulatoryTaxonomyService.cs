using FiscalGuard.Application;

namespace FiscalGuard.Infrastructure.Services;

public sealed class RegulatoryTaxonomyService : IRegulatoryTaxonomyService
{
    private const string Version = "fiscal-taxonomy-2026.10";

    private static readonly IReadOnlyList<RegulatoryTaxonomySegmentDto> Segments =
    [
        new(
            "comercio-varejo",
            "Comércio e varejo",
            "Empresas que vendem mercadorias, operam loja física, atacado, ecommerce ou estoque.",
            ["comercio", "varejo", "atacado", "loja", "ecommerce", "mercadoria", "roupas", "vestuario"],
            ["icms", "mercadoria", "nota fiscal", "nf-e", "nfe", "substituicao tributaria", "estoque", "reforma tributaria"],
            "Ajuda o escritório a separar clientes que podem ser afetados por ICMS, NF-e, estoque, benefícios fiscais e mudanças de tributação sobre mercadorias.",
            "Use para carteiras com lojas, comércio de roupas, mercado, distribuidoras, ecommerce e revendas."),
        new(
            "servicos",
            "Prestação de serviços",
            "Empresas com receita de serviços, emissão de NFS-e ou incidência de ISS.",
            ["servico", "servicos", "consultoria", "contabilidade", "agencia", "clinica", "escritorio"],
            ["iss", "nfs-e", "nfse", "nota fiscal de servico", "servico", "prefeitura", "reinf"],
            "Torna visível quando uma publicação pode afetar emissão de NFS-e, ISS, prefeitura, retenções ou rotina operacional de serviços.",
            "Use para consultorias, clínicas, escritórios, agências, manutenção, tecnologia e serviços profissionais."),
        new(
            "industria",
            "Indústria",
            "Empresas que fabricam, transformam ou industrializam produtos.",
            ["industria", "industrial", "fabricacao", "fabrica", "producao", "insumo"],
            ["ipi", "industrializados", "insumo", "producao", "sped", "icms", "cbs", "ibs"],
            "Prioriza temas ligados a IPI, insumos, SPED, ICMS e transição da reforma tributária.",
            "Use para fabricantes, pequenas indústrias, confecções e negócios com produção própria."),
        new(
            "transporte-logistica",
            "Transporte e logística",
            "Empresas com frete, transportes, entregas, armazenagem ou logística.",
            ["transporte", "logistica", "frete", "entrega", "transportadora"],
            ["ct-e", "cte", "mdf-e", "mdfe", "frete", "transporte", "icms", "antt"],
            "Destaca mudanças em documentos fiscais de transporte, ICMS sobre frete e obrigações operacionais.",
            "Use para transportadoras, operadores logísticos, entregas e empresas com frota."),
        new(
            "mei",
            "MEI",
            "Microempreendedores individuais ou carteiras com rotina de SIMEI.",
            ["mei", "microempreendedor", "simei"],
            ["mei", "microempreendedor", "das", "simei", "limite", "exclusao"],
            "Aponta temas que podem exigir orientação simples, rápida e preventiva para clientes MEI.",
            "Use quando o cliente for MEI ou tiver risco de desenquadramento por limite/atividade."),
        new(
            "simples-pme",
            "Simples Nacional e PMEs",
            "Microempresas e empresas de pequeno porte, optantes ou candidatas ao Simples Nacional.",
            ["simples", "simples nacional", "pequeno porte", "microempresa", "epp", "me"],
            ["simples", "cgsn", "empresa de pequeno porte", "microempresa", "das", "parcelamento", "exclusao"],
            "Faz o radar focar em exclusão, parcelamento, DAS, resolução CGSN, limites e mudanças específicas para pequenas empresas.",
            "Use para quase toda carteira de escritório contábil com PMEs e clientes do Simples."),
        new(
            "folha",
            "Folha, encargos e obrigações trabalhistas",
            "Empresas com empregados, pró-labore, folha recorrente ou obrigações previdenciárias.",
            ["folha", "funcionario", "funcionarios", "rh", "pro-labore", "empregado"],
            ["esocial", "dctfweb", "fgts", "inss", "reinf", "folha", "previdenciario"],
            "Ajuda a identificar publicações que podem afetar folha, encargos, DCTFWeb, eSocial, FGTS Digital e EFD-Reinf.",
            "Use para clientes com empregados, folha mensal ou rotinas de retenção previdenciária."),
        new(
            "construcao",
            "Construção civil",
            "Empresas de obras, construção, empreiteiras, reforma e incorporação.",
            ["construcao", "obra", "empreiteira", "incorporacao", "reforma"],
            ["iss", "inss", "retencao", "cei", "cno", "obra", "reinf", "nfse"],
            "Destaca temas de retenção, obra, NFS-e/ISS, INSS e obrigações específicas de construção.",
            "Use para construtoras, prestadores de obra e empresas com cadastro de obra.")
    ];

    private static readonly IReadOnlyList<string> ProfileHints =
    [
        "segmento operacional",
        "regime tributário",
        "CNAE principal",
        "tags internas da carteira",
        "perfil fiscal monitorado",
        "UF e município quando a publicação citar localidade"
    ];

    public Task<RegulatoryTaxonomySummary> GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new RegulatoryTaxonomySummary(DateTimeOffset.UtcNow, Version, Segments, ProfileHints));

    public IReadOnlyList<RegulatoryTaxonomySignalDto> BuildSignals(string? operationalSegment, string? fiscalProfile)
    {
        var profile = Normalize($"{operationalSegment} {fiscalProfile}");
        if (string.IsNullOrWhiteSpace(profile))
        {
            return [];
        }

        return Segments
            .Where(segment => MatchesSegment(profile, segment))
            .Select(segment => new RegulatoryTaxonomySignalDto(
                segment.Name,
                segment.RegulatoryTerms,
                ScoreFor(segment.Key),
                $"perfil operacional/fiscal compatível com {segment.Name.ToLowerInvariant()}"))
            .ToList();
    }

    private static bool MatchesSegment(string profile, RegulatoryTaxonomySegmentDto segment) =>
        profile.Contains(Normalize(segment.Key)) ||
        profile.Contains(Normalize(segment.Name)) ||
        segment.ProfileTerms.Any(term => profile.Contains(Normalize(term)));

    private static int ScoreFor(string key) =>
        key switch
        {
            "mei" => 35,
            "simples-pme" => 35,
            "folha" => 25,
            _ => 30
        };

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value
            .ToLowerInvariant()
            .Replace("á", "a")
            .Replace("à", "a")
            .Replace("ã", "a")
            .Replace("â", "a")
            .Replace("é", "e")
            .Replace("ê", "e")
            .Replace("í", "i")
            .Replace("ó", "o")
            .Replace("ô", "o")
            .Replace("õ", "o")
            .Replace("ú", "u")
            .Replace("ç", "c");
    }
}
