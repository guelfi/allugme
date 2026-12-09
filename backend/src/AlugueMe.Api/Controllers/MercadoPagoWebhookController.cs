using System.Text.Json.Serialization;
using AlugueMe.Application.Interfaces;
using AlugueMe.Infrastructure.Options;
using AlugueMe.Infrastructure.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AlugueMe.Api.Controllers;

/// <summary>
/// Webhook do Mercado Pago (notificações de pagamento).
/// Sempre responde 200 rápido; a conciliação consulta o pagamento no gateway antes de ativar o tenant.
/// </summary>
[ApiController]
[Route("api/v1/webhooks/mercadopago")]
[AllowAnonymous]
public class MercadoPagoWebhookController(
    IOptions<MercadoPagoOptions> options,
    IWebhookIdempotencyStore idempotency,
    BillingService billing,
    ILogger<MercadoPagoWebhookController> logger) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Handle(
        [FromBody] MercadoPagoWebhookPayload? payload,
        [FromQuery(Name = "type")] string? queryType,
        [FromQuery(Name = "data.id")] string? queryDataId,
        CancellationToken ct)
    {
        var type = queryType ?? payload?.Type;
        var dataId = queryDataId ?? payload?.Data?.Id?.ToString();

        if (!string.Equals(type, "payment", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(dataId))
            return Ok(new { message = "ignored" });

        var secret = options.Value.WebhookSecret;
        if (!string.IsNullOrEmpty(secret))
        {
            var signature = Request.Headers["x-signature"].FirstOrDefault();
            var requestId = Request.Headers["x-request-id"].FirstOrDefault();
            if (!MercadoPagoSignatureValidator.IsValid(signature, requestId, dataId, secret))
            {
                logger.LogWarning("Webhook Mercado Pago rejeitado: assinatura inválida (data.id={DataId}).", dataId);
                return Unauthorized();
            }
        }

        var requestKey = Request.Headers["x-request-id"].FirstOrDefault();
        var idemKey = string.IsNullOrEmpty(requestKey) ? $"mp:{dataId}" : $"mp:{requestKey}:{dataId}";
        if (!await idempotency.TryMarkProcessedAsync(idemKey, TimeSpan.FromHours(24), ct))
            return Ok(new { message = "duplicate" });

        try
        {
            await billing.RefreshPaymentAsync(dataId, ct);
        }
        catch (MercadoPagoException ex)
        {
            // 200 mesmo assim: evita retry-storm do gateway; a próxima notificação reconcilia.
            logger.LogWarning(ex, "Falha ao consultar pagamento {PaymentId} no Mercado Pago.", dataId);
        }

        return Ok(new { message = "processed" });
    }
}

public class MercadoPagoWebhookPayload
{
    [JsonPropertyName("action")]
    public string? Action { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("data")]
    public MercadoPagoWebhookData? Data { get; set; }
}

public class MercadoPagoWebhookData
{
    [JsonPropertyName("id")]
    public object? Id { get; set; }
}
