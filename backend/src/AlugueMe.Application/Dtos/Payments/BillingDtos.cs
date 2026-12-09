namespace AlugueMe.Application.Dtos.Payments;

public record CreateBillingPixRequest(
    /// <summary>monthly | yearly — opcional; usa o plano atual do tenant quando omitido.</summary>
    string? Plan = null);

public record BillingPixResponse(
    Guid TransactionId,
    string ProviderPaymentId,
    decimal Amount,
    string PlanLabel,
    string Status,
    string? QrCode,
    string? QrCodeBase64,
    DateTime? ExpiresAt);

public record BillingPaymentDto(
    Guid Id,
    string Status,
    decimal Amount,
    DateTime? ExpiresAt,
    DateTime? PaidAt,
    string? QrCode,
    string? QrCodeBase64);

public record BillingStatusResponse(
    string TenantStatus,
    string Plan,
    decimal Amount,
    DateTime? TrialEndsAt,
    DateTime? CurrentPeriodEndsAt,
    BillingPaymentDto? LatestPayment);
