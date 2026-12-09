using AlugueMe.Domain.Enums;

namespace AlugueMe.Domain.Entities;

/// <summary>Cobrança Pix individual gerada no gateway (Mercado Pago), um registro por emissão.</summary>
public class PaymentTransaction
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? SubscriptionId { get; set; }
    /// <summary>Gateway emissor (ex.: mercadopago).</summary>
    public string Provider { get; set; } = "mercadopago";
    /// <summary>Id do pagamento no provedor (ex.: id numérico do Mercado Pago).</summary>
    public string? ProviderPaymentId { get; set; }
    /// <summary>Referência enviada ao gateway para conciliação (external_reference).</summary>
    public string ExternalReference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    /// <summary>Plano cobrado nesta emissão: monthly | yearly.</summary>
    public string Plan { get; set; } = "monthly";
    public PaymentTransactionStatus Status { get; set; } = PaymentTransactionStatus.Pending;
    /// <summary>Pix copia e cola (EMV) retornado pelo gateway.</summary>
    public string? QrCodeText { get; set; }
    /// <summary>PNG do QR em base64 retornado pelo gateway, quando disponível.</summary>
    public string? QrCodeBase64 { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Tenant? Tenant { get; set; }
    public Subscription? Subscription { get; set; }
}
