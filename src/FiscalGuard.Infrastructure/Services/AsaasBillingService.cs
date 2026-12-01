using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FiscalGuard.Infrastructure.Services;

public sealed class AsaasBillingService(
    FiscalGuardDbContext db,
    ICurrentUserContext currentUser,
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<AsaasBillingService> logger) : IBillingService
{
    private const string Pending = "Pending";
    private const string Paid = "Paid";

    public async Task<BillingCheckoutDto> CreateCheckoutAsync(BillingCheckoutRequest request, CancellationToken cancellationToken)
    {
        var apiKey = configuration["Billing:Asaas:ApiKey"];
        var webhookToken = configuration["Billing:Asaas:WebhookToken"];
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(webhookToken) || webhookToken.Length < 32)
            throw new BusinessRuleException("A contratação on-line ainda não está configurada. Configure as credenciais e o token de webhook do Asaas.");
        var returnUrl = configuration["Billing:Asaas:ReturnUrl"];
        if (!Uri.TryCreate(returnUrl, UriKind.Absolute, out var returnUri) ||
            (returnUri.Scheme != Uri.UriSchemeHttps && !(returnUri.IsLoopback && returnUri.Scheme == Uri.UriSchemeHttp)))
            throw new BusinessRuleException("Configure uma URL de retorno HTTPS válida para a contratação.");
        var checkoutBaseUrl = configuration["Billing:Asaas:CheckoutBaseUrl"] ?? "https://sandbox.asaas.com/checkoutSession/show";
        if (!Uri.TryCreate(checkoutBaseUrl, UriKind.Absolute, out var checkoutUri) || checkoutUri.Scheme != Uri.UriSchemeHttps)
            throw new BusinessRuleException("Configure uma URL HTTPS válida para o checkout do Asaas.");

        var priceText = configuration[$"Billing:Asaas:PlanPrices:{request.PlanCode}"];
        if (!decimal.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price <= 0)
            throw new BusinessRuleException("O preço mensal deste plano ainda não foi definido.");

        var plan = await db.Plans.SingleOrDefaultAsync(x => x.Code == request.PlanCode, cancellationToken)
            ?? throw new ResourceNotFoundException("Plano não encontrado.");
        if (plan.Code is "trial" or "free") throw new BusinessRuleException("Selecione um plano pago para iniciar a contratação.");
        await EnsureUsageFitsAsync(plan, cancellationToken);
        var currentSubscription = await db.Subscriptions.Include(x => x.Plan)
            .SingleAsync(x => x.OrganizationId == currentUser.OrganizationId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(currentSubscription.ProviderSubscriptionId) ||
            currentSubscription.Plan?.Code is not ("trial" or "free"))
            throw new BusinessRuleException("Este escritório já possui uma assinatura recorrente. Para trocar de plano, cancele primeiro a recorrência atual no Asaas.");

        var priorCheckout = await db.BillingCheckoutAttempts
            .Where(x => x.OrganizationId == currentUser.OrganizationId && x.Status == Pending &&
                x.CreatedAt > DateTimeOffset.UtcNow.AddHours(-24) && x.CheckoutUrl != null)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (priorCheckout is not null)
        {
            if (priorCheckout.PlanId != plan.Id)
                throw new BusinessRuleException("Há uma contratação pendente para outro plano. Conclua ou aguarde a expiração do checkout existente.");
            return ToDto(priorCheckout, plan);
        }

        var organization = await db.Organizations.SingleAsync(x => x.Id == currentUser.OrganizationId, cancellationToken);
        var user = await db.Users.SingleAsync(x => x.Id == currentUser.UserId, cancellationToken);
        var http = CreateAsaasClient(apiKey);
        var customerId = organization.BillingCustomerId;
        if (string.IsNullOrWhiteSpace(customerId))
        {
            customerId = await CreateCustomerAsync(http, organization, user, cancellationToken);
            organization.BillingCustomerId = customerId;
            await db.SaveChangesAsync(cancellationToken);
        }

        var attempt = new BillingCheckoutAttempt
        {
            OrganizationId = organization.Id,
            PlanId = plan.Id,
            ExternalReference = Guid.NewGuid().ToString("N"),
            ProviderCustomerId = customerId,
            Status = Pending,
            Amount = price
        };
        db.BillingCheckoutAttempts.Add(attempt);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var successUrl = AddReturnParameters(returnUri, attempt.Id, "sucesso");
            var cancelUrl = AddReturnParameters(returnUri, attempt.Id, "cancelado");
            var expiredUrl = AddReturnParameters(returnUri, attempt.Id, "expirado");
            var nextDueDate = DateTimeOffset.UtcNow.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var body = new
            {
                billingTypes = new[] { "CREDIT_CARD" },
                chargeTypes = new[] { "RECURRENT" },
                minutesToExpire = 1440,
                externalReference = attempt.ExternalReference,
                customer = customerId,
                callback = new
                {
                    successUrl,
                    cancelUrl,
                    expiredUrl
                },
                items = new[]
                {
                    new { name = $"FiscalGuard Tech — {plan.Name}", description = "Assinatura mensal do FiscalGuard Tech", quantity = 1, value = price }
                },
                subscription = new { cycle = "MONTHLY", nextDueDate }
            };
            using var response = await http.PostAsJsonAsync("checkouts", body, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Asaas checkout creation failed with HTTP {StatusCode} for organization {OrganizationId}.", (int)response.StatusCode, organization.Id);
                attempt.Status = "Failed";
                await db.SaveChangesAsync(cancellationToken);
                throw new BusinessRuleException("Não foi possível iniciar a contratação no Asaas. Verifique a configuração e tente novamente.");
            }

            using var document = JsonDocument.Parse(responseBody);
            var checkoutId = document.RootElement.GetProperty("id").GetString();
            if (string.IsNullOrWhiteSpace(checkoutId)) throw new InvalidOperationException("Asaas não retornou o identificador do checkout.");
            attempt.ProviderCheckoutId = checkoutId;
            attempt.CheckoutUrl = $"{checkoutBaseUrl}?id={Uri.EscapeDataString(checkoutId)}";
            await db.SaveChangesAsync(cancellationToken);
            return ToDto(attempt, plan);
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(exception, "Asaas checkout could not be reached for organization {OrganizationId}", organization.Id);
            attempt.Status = "Failed";
            await db.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleException("O serviço de pagamentos está indisponível neste momento. Tente novamente em alguns minutos.");
        }
    }

    public async Task<BillingCheckoutStatusDto> GetCheckoutAsync(Guid checkoutAttemptId, CancellationToken cancellationToken)
    {
        var result = await db.BillingCheckoutAttempts.AsNoTracking()
            .Where(x => x.Id == checkoutAttemptId && x.OrganizationId == currentUser.OrganizationId)
            .Join(db.Plans.AsNoTracking(), attempt => attempt.PlanId, plan => plan.Id,
                (attempt, plan) => new BillingCheckoutStatusDto(attempt.Id, plan.Code, plan.Name, attempt.Status, attempt.CreatedAt, attempt.PaidAt))
            .SingleOrDefaultAsync(cancellationToken);
        return result ?? throw new ResourceNotFoundException("Contratação não encontrada nesta organização.");
    }

    public async Task<BillingCancellationDto> CancelSubscriptionAsync(CancellationToken cancellationToken)
    {
        var subscription = await db.Subscriptions.SingleAsync(x => x.OrganizationId == currentUser.OrganizationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(subscription.ProviderSubscriptionId))
            throw new BusinessRuleException("Não há uma assinatura recorrente ativa para cancelar.");
        if (subscription.CancellationRequestedAt is DateTimeOffset alreadyRequested)
            return new BillingCancellationDto(subscription.Id, alreadyRequested, "CancellationPending");

        var apiKey = configuration["Billing:Asaas:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new BusinessRuleException("A integração com o Asaas não está configurada para cancelar a assinatura.");
        var http = CreateAsaasClient(apiKey);
        try
        {
            using var response = await http.DeleteAsync($"subscriptions/{Uri.EscapeDataString(subscription.ProviderSubscriptionId)}", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Asaas subscription cancellation failed with HTTP {StatusCode} for organization {OrganizationId}.", (int)response.StatusCode, subscription.OrganizationId);
                throw new BusinessRuleException("O Asaas não confirmou o cancelamento. A assinatura permanece ativa; tente novamente ou contate o suporte.");
            }
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Asaas subscription cancellation could not reach the provider for organization {OrganizationId}.", subscription.OrganizationId);
            throw new BusinessRuleException("Não foi possível conectar ao Asaas. A assinatura permanece ativa; tente novamente em alguns minutos.");
        }

        subscription.CancellationRequestedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = currentUser.OrganizationId,
            UserId = currentUser.UserId,
            Action = "subscription.cancellation.requested",
            EntityName = nameof(Subscription),
            EntityId = subscription.Id.ToString(),
            BeforeValues = subscription.ProviderSubscriptionId
        });
        await db.SaveChangesAsync(cancellationToken);
        return new BillingCancellationDto(subscription.Id, subscription.CancellationRequestedAt.Value, "CancellationPending");
    }

    public async Task<IReadOnlyList<BillingPaymentDto>> ListPaymentsAsync(CancellationToken cancellationToken) =>
        await db.BillingPayments.AsNoTracking()
            .Where(x => x.OrganizationId == currentUser.OrganizationId)
            .OrderByDescending(x => x.DueDate)
            .ThenByDescending(x => x.ProviderCreatedAt)
            .Take(50)
            .Select(x => new BillingPaymentDto(x.ProviderPaymentId, x.Amount, x.DueDate, x.ProviderCreatedAt,
                x.Status, x.BillingType, x.InvoiceUrl, x.BankSlipUrl))
            .ToListAsync(cancellationToken);

    public async Task ProcessAsaasWebhookAsync(string? authenticationToken, JsonDocument payload, CancellationToken cancellationToken)
    {
        var configuredToken = configuration["Billing:Asaas:WebhookToken"];
        if (string.IsNullOrWhiteSpace(configuredToken) || string.IsNullOrWhiteSpace(authenticationToken) || !SecureEquals(configuredToken, authenticationToken))
            throw new UnauthorizedAccessException("Token de webhook inválido.");

        var root = payload.RootElement;
        var eventId = GetString(root, "id");
        var eventType = GetString(root, "event");
        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventType))
            throw new BusinessRuleException("Evento de cobrança sem identificador ou tipo.");

        if (await db.BillingWebhookEvents.AnyAsync(x => x.ProviderEventId == eventId, cancellationToken)) return;

        var webhookEvent = new BillingWebhookEvent { ProviderEventId = eventId, EventType = eventType };
        db.BillingWebhookEvents.Add(webhookEvent);
        await ApplyWebhookEventAsync(root, eventType, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.Entry(webhookEvent).State = EntityState.Detached;
            if (await db.BillingWebhookEvents.AsNoTracking().AnyAsync(x => x.ProviderEventId == eventId, cancellationToken)) return;
            throw;
        }
    }

    private async Task ApplyWebhookEventAsync(JsonElement root, string eventType, CancellationToken cancellationToken)
    {
        if (eventType.StartsWith("CHECKOUT_", StringComparison.Ordinal))
        {
            var checkout = root.TryGetProperty("checkout", out var item) ? item : default;
            var providerId = GetString(checkout, "id");
            if (string.IsNullOrWhiteSpace(providerId)) return;
            var attempt = await db.BillingCheckoutAttempts.SingleOrDefaultAsync(x => x.ProviderCheckoutId == providerId, cancellationToken);
            if (attempt is null) return;
            switch (eventType)
            {
                case "CHECKOUT_PAID":
                    attempt.Status = Paid;
                    attempt.PaidAt = DateTimeOffset.UtcNow;
                    attempt.ProviderCustomerId = GetString(checkout, "customer") ?? attempt.ProviderCustomerId;
                    await ActivateSubscriptionAsync(attempt, cancellationToken);
                    break;
                case "CHECKOUT_CANCELED": attempt.Status = "Canceled"; break;
                case "CHECKOUT_EXPIRED": attempt.Status = "Expired"; break;
            }
            return;
        }

        if (eventType.StartsWith("SUBSCRIPTION_", StringComparison.Ordinal))
        {
            var subscriptionData = root.TryGetProperty("subscription", out var item) ? item : default;
            var providerSubscriptionId = GetString(subscriptionData, "id");
            var customerId = GetString(subscriptionData, "customer");
            if (string.IsNullOrWhiteSpace(providerSubscriptionId)) return;

            var localSubscription = await db.Subscriptions.SingleOrDefaultAsync(x => x.ProviderSubscriptionId == providerSubscriptionId, cancellationToken);
            if (localSubscription is null && !string.IsNullOrWhiteSpace(customerId))
            {
                var latestAttempt = await db.BillingCheckoutAttempts
                    .Where(x => x.ProviderCustomerId == customerId && x.Status == Paid)
                    .OrderByDescending(x => x.PaidAt)
                    .FirstOrDefaultAsync(cancellationToken);
                if (latestAttempt is not null)
                {
                    localSubscription = await db.Subscriptions.SingleAsync(x => x.OrganizationId == latestAttempt.OrganizationId, cancellationToken);
                    localSubscription.ProviderSubscriptionId = providerSubscriptionId;
                    latestAttempt.ProviderSubscriptionId = providerSubscriptionId;
                }
            }
            if (localSubscription is null) return;
            if (eventType == "SUBSCRIPTION_DELETED")
            {
                localSubscription.Status = SubscriptionStatus.Free;
                localSubscription.PlanId = await db.Plans.Where(x => x.Code == "free").Select(x => x.Id).SingleAsync(cancellationToken);
                localSubscription.ProviderSubscriptionId = null;
                localSubscription.CancellationRequestedAt = null;
                localSubscription.PastDueSince = null;
            }
            else if (eventType == "SUBSCRIPTION_INACTIVATED")
                localSubscription.Status = SubscriptionStatus.Blocked;
            return;
        }

        if (!eventType.StartsWith("PAYMENT_", StringComparison.Ordinal)) return;
        var payment = root.TryGetProperty("payment", out var paymentData) ? paymentData : default;
        var recurringId = GetString(payment, "subscription");
        if (string.IsNullOrWhiteSpace(recurringId)) return;
        var subscription = await db.Subscriptions.SingleOrDefaultAsync(x => x.ProviderSubscriptionId == recurringId, cancellationToken);
        if (subscription is null) return;
        await UpsertPaymentAsync(subscription, payment, eventType, cancellationToken);
        switch (eventType)
        {
            case "PAYMENT_CONFIRMED":
            case "PAYMENT_RECEIVED":
                subscription.Status = SubscriptionStatus.Active;
                subscription.PastDueSince = null;
                break;
            case "PAYMENT_OVERDUE":
                subscription.Status = SubscriptionStatus.PastDue;
                subscription.PastDueSince ??= DateTimeOffset.UtcNow;
                break;
            case "PAYMENT_REFUNDED":
            case "PAYMENT_CHARGEBACK_REQUESTED":
                subscription.Status = SubscriptionStatus.Blocked;
                break;
        }
    }

    private async Task UpsertPaymentAsync(Subscription subscription, JsonElement payment, string eventType, CancellationToken cancellationToken)
    {
        var providerPaymentId = GetString(payment, "id");
        if (string.IsNullOrWhiteSpace(providerPaymentId)) return;
        var billingPayment = await db.BillingPayments.SingleOrDefaultAsync(x => x.ProviderPaymentId == providerPaymentId, cancellationToken);
        if (billingPayment is null)
        {
            billingPayment = new BillingPayment
            {
                OrganizationId = subscription.OrganizationId,
                ProviderPaymentId = providerPaymentId,
                ProviderSubscriptionId = GetString(payment, "subscription"),
                Amount = GetDecimal(payment, "value"),
                DueDate = GetDateOnly(payment, "dueDate"),
                ProviderCreatedAt = GetDateTimeOffset(payment, "dateCreated"),
                Status = PaymentStatus(eventType),
                BillingType = GetString(payment, "billingType"),
                InvoiceUrl = GetString(payment, "invoiceUrl"),
                BankSlipUrl = GetString(payment, "bankSlipUrl")
            };
            db.BillingPayments.Add(billingPayment);
        }
        else
        {
            billingPayment.Status = PaymentStatus(eventType);
            billingPayment.Amount = GetDecimal(payment, "value", billingPayment.Amount);
            billingPayment.DueDate = GetDateOnly(payment, "dueDate") ?? billingPayment.DueDate;
            billingPayment.InvoiceUrl = GetString(payment, "invoiceUrl") ?? billingPayment.InvoiceUrl;
            billingPayment.BankSlipUrl = GetString(payment, "bankSlipUrl") ?? billingPayment.BankSlipUrl;
            billingPayment.BillingType = GetString(payment, "billingType") ?? billingPayment.BillingType;
        }
    }

    private async Task ActivateSubscriptionAsync(BillingCheckoutAttempt attempt, CancellationToken cancellationToken)
    {
        var subscription = await db.Subscriptions.SingleAsync(x => x.OrganizationId == attempt.OrganizationId, cancellationToken);
        var plan = await db.Plans.SingleAsync(x => x.Id == attempt.PlanId, cancellationToken);
        subscription.PlanId = plan.Id;
        subscription.Status = SubscriptionStatus.Active;
        subscription.StartedAt = DateTimeOffset.UtcNow;
        subscription.TrialEndsAt = null;
        subscription.EndsAt = null;
        subscription.PastDueSince = null;
        subscription.CancellationRequestedAt = null;
        var companies = await db.Companies.Where(x => x.OrganizationId == attempt.OrganizationId && x.Status == CompanyStatus.Active).ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var company in companies)
            company.NextConsultationAt = company.LastConsultedAt is null ? now : Max(now, company.LastConsultedAt.Value.AddMinutes(plan.MonitoringIntervalMinutes));
    }

    private async Task<string> CreateCustomerAsync(HttpClient http, Organization organization, AppUser user, CancellationToken cancellationToken)
    {
        var document = organization.Document is null ? null : new string(organization.Document.Where(char.IsDigit).ToArray());
        var phone = organization.Phone is null ? null : new string(organization.Phone.Where(char.IsDigit).ToArray());
        var body = new Dictionary<string, object?>
        {
            ["name"] = organization.Name,
            ["email"] = user.Email,
            ["externalReference"] = organization.Id.ToString()
        };
        if (document is { Length: 11 or 14 }) body["cpfCnpj"] = document;
        if (phone is { Length: >= 10 and <= 13 }) body["mobilePhone"] = phone;
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("customers", body, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Asaas customer endpoint is unavailable for organization {OrganizationId}", organization.Id);
            throw new BusinessRuleException("O serviço de pagamentos está indisponível neste momento. Tente novamente em alguns minutos.");
        }
        using (response)
        {
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Asaas customer creation failed with HTTP {StatusCode} for organization {OrganizationId}.", (int)response.StatusCode, organization.Id);
            throw new BusinessRuleException("Não foi possível preparar o pagador no Asaas. Confira os dados do escritório e tente novamente.");
        }
        using var result = JsonDocument.Parse(content);
        return result.RootElement.GetProperty("id").GetString()
            ?? throw new InvalidOperationException("Asaas não retornou o identificador do pagador.");
        }
    }

    private async Task EnsureUsageFitsAsync(Plan plan, CancellationToken cancellationToken)
    {
        var companies = await db.Companies.CountAsync(x => x.OrganizationId == currentUser.OrganizationId && x.Status == CompanyStatus.Active, cancellationToken);
        var users = await db.OrganizationUsers.CountAsync(x => x.OrganizationId == currentUser.OrganizationId && x.IsActive, cancellationToken);
        if (companies > plan.CnpjLimit || users > plan.UserLimit)
            throw new BusinessRuleException("A carteira ou a equipe atual excede os limites deste plano. Ajuste o uso antes de contratar.");
    }

    private HttpClient CreateAsaasClient(string apiKey)
    {
        var baseUrl = configuration["Billing:Asaas:ApiBaseUrl"] ?? "https://api-sandbox.asaas.com/v3/";
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var providerUri) || providerUri.Scheme != Uri.UriSchemeHttps)
            throw new BusinessRuleException("A URL da API de cobrança deve utilizar HTTPS.");
        var client = httpClient;
        client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : $"{baseUrl}/");
        client.DefaultRequestHeaders.Remove("access_token");
        client.DefaultRequestHeaders.Add("access_token", apiKey);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    private static BillingCheckoutDto ToDto(BillingCheckoutAttempt attempt, Plan plan) =>
        new(attempt.Id, plan.Code, plan.Name, attempt.Amount, attempt.Status, attempt.CheckoutUrl!);

    private static string? GetString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static decimal GetDecimal(JsonElement element, string property, decimal fallback = 0) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.TryGetDecimal(out var result)
            ? result
            : fallback;

    private static DateOnly? GetDateOnly(JsonElement element, string property) =>
        DateOnly.TryParse(GetString(element, property), CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) ? result : null;

    private static DateTimeOffset? GetDateTimeOffset(JsonElement element, string property) =>
        DateTimeOffset.TryParse(GetString(element, property), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var result) ? result : null;

    private static string PaymentStatus(string eventType) => eventType switch
    {
        "PAYMENT_CREATED" => "Pending",
        "PAYMENT_CONFIRMED" => "Confirmed",
        "PAYMENT_RECEIVED" => "Paid",
        "PAYMENT_OVERDUE" => "Overdue",
        "PAYMENT_REFUNDED" => "Refunded",
        "PAYMENT_PARTIALLY_REFUNDED" => "PartiallyRefunded",
        "PAYMENT_CHARGEBACK_REQUESTED" => "Chargeback",
        "PAYMENT_DELETED" => "Canceled",
        "PAYMENT_RESTORED" => "Pending",
        _ => eventType
    };

    private static string AddReturnParameters(Uri baseUri, Guid attemptId, string result)
    {
        var builder = new UriBuilder(baseUri);
        var existingQuery = builder.Query.TrimStart('?');
        var tracking = $"billingAttemptId={Uri.EscapeDataString(attemptId.ToString())}&billingResult={Uri.EscapeDataString(result)}";
        builder.Query = string.IsNullOrWhiteSpace(existingQuery) ? tracking : $"{existingQuery}&{tracking}";
        return builder.Uri.ToString();
    }

    private static bool SecureEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private static DateTimeOffset Max(DateTimeOffset left, DateTimeOffset right) => left >= right ? left : right;
}
