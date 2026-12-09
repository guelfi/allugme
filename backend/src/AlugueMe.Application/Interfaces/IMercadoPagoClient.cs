namespace AlugueMe.Application.Interfaces;

/// <summary>Cliente do gateway Mercado Pago (Pix dinâmico via POST /v1/payments).</summary>
public interface IMercadoPagoClient
{
    /// <summary>Cria um pagamento Pix e devolve o QR/copia-e-cola gerado pelo gateway.</summary>
    Task<MercadoPagoPixPayment> CreatePixPaymentAsync(
        MercadoPagoPixRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    /// <summary>Consulta o estado atual de um pagamento pelo id do provedor.</summary>
    Task<MercadoPagoPayment?> GetPaymentAsync(string providerPaymentId, CancellationToken cancellationToken = default);
}

public record MercadoPagoPixRequest(
    decimal Amount,
    string Description,
    string ExternalReference,
    string PayerEmail,
    DateTime ExpiresAt);

public record MercadoPagoPixPayment(
    string ProviderPaymentId,
    string Status,
    string? QrCodeText,
    string? QrCodeBase64,
    DateTime? ExpiresAt);

public record MercadoPagoPayment(
    string ProviderPaymentId,
    string Status,
    string? ExternalReference,
    decimal Amount);
