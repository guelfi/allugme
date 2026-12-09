using System.Net.Http.Json;
using System.Text.Json.Serialization;
using AlugueMe.Application.Interfaces;
using AlugueMe.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlugueMe.Infrastructure.Payments;

public class MercadoPagoClient(
    HttpClient httpClient,
    IOptions<MercadoPagoOptions> options,
    ILogger<MercadoPagoClient> logger) : IMercadoPagoClient
{
    private readonly MercadoPagoOptions _options = options.Value;

    public async Task<MercadoPagoPixPayment> CreatePixPaymentAsync(
        MercadoPagoPixRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var payload = new MercadoPagoCreatePaymentPayload
        {
            TransactionAmount = request.Amount,
            Description = request.Description,
            PaymentMethodId = "pix",
            ExternalReference = request.ExternalReference,
            DateOfExpiration = request.ExpiresAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz"),
            NotificationUrl = string.IsNullOrWhiteSpace(_options.NotificationUrl) ? null : _options.NotificationUrl,
            Payer = new MercadoPagoPayer { Email = request.PayerEmail }
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_options.BaseUrl.TrimEnd('/')}/v1/payments");
        httpRequest.Headers.Add("Authorization", $"Bearer {_options.AccessToken}");
        httpRequest.Headers.Add("X-Idempotency-Key", idempotencyKey);
        httpRequest.Content = JsonContent.Create(payload, MercadoPagoJsonContext.Default.MercadoPagoCreatePaymentPayload);

        var response = await httpClient.SendAsync(httpRequest, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Mercado Pago create payment falhou {Status}: {Body}", (int)response.StatusCode, body);
            throw new MercadoPagoException($"Mercado Pago respondeu HTTP {(int)response.StatusCode} ao criar o Pix.");
        }

        var created = System.Text.Json.JsonSerializer.Deserialize(body, MercadoPagoJsonContext.Default.MercadoPagoPaymentResponse)
            ?? throw new MercadoPagoException("Resposta vazia do Mercado Pago ao criar o Pix.");

        return new MercadoPagoPixPayment(
            created.Id?.ToString() ?? throw new MercadoPagoException("Mercado Pago não retornou o id do pagamento."),
            created.Status ?? "pending",
            created.PointOfInteraction?.TransactionData?.QrCode,
            created.PointOfInteraction?.TransactionData?.QrCodeBase64,
            created.DateOfExpiration);
    }

    public async Task<MercadoPagoPayment?> GetPaymentAsync(string providerPaymentId, CancellationToken cancellationToken = default)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, $"{_options.BaseUrl.TrimEnd('/')}/v1/payments/{providerPaymentId}");
        httpRequest.Headers.Add("Authorization", $"Bearer {_options.AccessToken}");

        var response = await httpClient.SendAsync(httpRequest, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Mercado Pago get payment {PaymentId} falhou {Status}: {Body}", providerPaymentId, (int)response.StatusCode, body);
            throw new MercadoPagoException($"Mercado Pago respondeu HTTP {(int)response.StatusCode} ao consultar o pagamento.");
        }

        var payment = System.Text.Json.JsonSerializer.Deserialize(body, MercadoPagoJsonContext.Default.MercadoPagoPaymentResponse)
            ?? throw new MercadoPagoException("Resposta vazia do Mercado Pago ao consultar o pagamento.");

        return new MercadoPagoPayment(
            payment.Id?.ToString() ?? providerPaymentId,
            payment.Status ?? "pending",
            payment.ExternalReference,
            payment.TransactionAmount ?? 0m);
    }
}

public class MercadoPagoException(string message) : Exception(message);

public class FakeMercadoPagoClient(
    IOptions<PixOptions> pixOptions,
    IOptions<MercadoPagoOptions> options,
    ILogger<FakeMercadoPagoClient> logger) : IMercadoPagoClient
{
    private sealed record FakePayment(
        string Id,
        decimal Amount,
        string ExternalReference,
        string QrCodeText,
        DateTime CreatedAt,
        DateTime ExpiresAt);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, FakePayment> _payments = new();
    private readonly MercadoPagoOptions _options = options.Value;

    public Task<MercadoPagoPixPayment> CreatePixPaymentAsync(
        MercadoPagoPixRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var id = $"FAKE{Guid.NewGuid():N}"[..24];
        var pix = pixOptions.Value;
        var qrCode = Application.Payments.PixBrCodeBuilder.Build(
            pix.Key, pix.MerchantName, pix.MerchantCity, request.Amount, id);
        var expiresAt = request.ExpiresAt.ToUniversalTime();

        _payments[id] = new FakePayment(id, request.Amount, request.ExternalReference, qrCode, DateTime.UtcNow, expiresAt);
        logger.LogInformation("[FakeMercadoPago] cobrança Pix criada id={Id} valor={Amount} ref={Ref}", id, request.Amount, request.ExternalReference);

        return Task.FromResult(new MercadoPagoPixPayment(id, "pending", qrCode, null, expiresAt));
    }

    public Task<MercadoPagoPayment?> GetPaymentAsync(string providerPaymentId, CancellationToken cancellationToken = default)
    {
        if (!_payments.TryGetValue(providerPaymentId, out var payment))
            return Task.FromResult<MercadoPagoPayment?>(null);

        var status = DateTime.UtcNow >= payment.CreatedAt.AddSeconds(Math.Max(5, _options.FakeApproveAfterSeconds))
            ? "approved"
            : "pending";

        return Task.FromResult<MercadoPagoPayment?>(new MercadoPagoPayment(
            payment.Id, status, payment.ExternalReference, payment.Amount));
    }
}

public class MercadoPagoCreatePaymentPayload
{
    [JsonPropertyName("transaction_amount")]
    public decimal TransactionAmount { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("payment_method_id")]
    public string PaymentMethodId { get; set; } = "pix";

    [JsonPropertyName("external_reference")]
    public string ExternalReference { get; set; } = string.Empty;

    [JsonPropertyName("date_of_expiration")]
    public string? DateOfExpiration { get; set; }

    [JsonPropertyName("notification_url")]
    public string? NotificationUrl { get; set; }

    [JsonPropertyName("payer")]
    public MercadoPagoPayer Payer { get; set; } = new();
}

public class MercadoPagoPayer
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;
}

public class MercadoPagoPaymentResponse
{
    [JsonPropertyName("id")]
    public long? Id { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("external_reference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("transaction_amount")]
    public decimal? TransactionAmount { get; set; }

    [JsonPropertyName("date_of_expiration")]
    public DateTime? DateOfExpiration { get; set; }

    [JsonPropertyName("point_of_interaction")]
    public MercadoPagoPointOfInteraction? PointOfInteraction { get; set; }
}

public class MercadoPagoPointOfInteraction
{
    [JsonPropertyName("transaction_data")]
    public MercadoPagoTransactionData? TransactionData { get; set; }
}

public class MercadoPagoTransactionData
{
    [JsonPropertyName("qr_code")]
    public string? QrCode { get; set; }

    [JsonPropertyName("qr_code_base64")]
    public string? QrCodeBase64 { get; set; }
}

[JsonSerializable(typeof(MercadoPagoCreatePaymentPayload))]
[JsonSerializable(typeof(MercadoPagoPaymentResponse))]
internal partial class MercadoPagoJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
