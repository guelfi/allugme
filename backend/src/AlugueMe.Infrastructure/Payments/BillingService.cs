using AlugueMe.Application.Common;
using AlugueMe.Application.Interfaces;
using AlugueMe.Application.Payments;
using AlugueMe.Domain.Entities;
using AlugueMe.Domain.Enums;
using AlugueMe.Infrastructure.Options;
using AlugueMe.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlugueMe.Infrastructure.Payments;

/// <summary>
/// Emissão e conciliação de cobranças Pix da assinatura da plataforma.
/// A renovação é controlada pelo SaaS: cada ciclo emite um novo Pix dinâmico no Mercado Pago.
/// </summary>
public class BillingService(
    AppDbContext db,
    IMercadoPagoClient mercadoPago,
    IOptions<MercadoPagoOptions> options,
    ILogger<BillingService> logger)
{
    private readonly MercadoPagoOptions _options = options.Value;

    /// <summary>Reaproveita uma cobrança pendente e válida ou emite um novo Pix dinâmico.</summary>
    public async Task<PaymentTransaction> CreatePixChargeAsync(
        Tenant tenant, string plan, string payerEmail, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var accountType = tenant.Type == TenantType.Independent ? "independent" : "agency";
        var amount = PlanCatalog.GetAmount(accountType, plan, tenant.ExtraBrokerSlots);

        var reusable = await db.PaymentTransactions
            .Where(t => t.TenantId == tenant.Id
                && t.Status == PaymentTransactionStatus.Pending
                && t.Plan == plan
                && t.Amount == amount
                && t.ExpiresAt > now.AddMinutes(5))
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (reusable is not null)
            return reusable;

        var expiresAt = now.AddMinutes(Math.Max(5, _options.PaymentExpirationMinutes));
        var transaction = new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            SubscriptionId = await db.Subscriptions
                .Where(s => s.TenantId == tenant.Id)
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync(ct),
            Provider = "mercadopago",
            ExternalReference = $"allugme-{Guid.NewGuid():N}",
            Amount = amount,
            Plan = plan,
            Status = PaymentTransactionStatus.Pending,
            ExpiresAt = expiresAt,
            CreatedAt = now,
            UpdatedAt = now
        };

        var payment = await mercadoPago.CreatePixPaymentAsync(
            new MercadoPagoPixRequest(
                amount,
                $"Allugme — {PlanCatalog.GetLabel(accountType, plan)}",
                transaction.ExternalReference,
                payerEmail,
                expiresAt),
            transaction.ExternalReference,
            ct);

        transaction.ProviderPaymentId = payment.ProviderPaymentId;
        transaction.QrCodeText = payment.QrCodeText;
        transaction.QrCodeBase64 = payment.QrCodeBase64;
        transaction.ExpiresAt = payment.ExpiresAt ?? expiresAt;

        db.PaymentTransactions.Add(transaction);
        await db.SaveChangesAsync(ct);
        return transaction;
    }

    /// <summary>
    /// Consulta o pagamento no gateway e aplica o estado à transação local.
    /// Se aprovado, ativa/estende o período do tenant. Devolve a transação atualizada (ou null se desconhecida).
    /// </summary>
    public async Task<PaymentTransaction?> RefreshPaymentAsync(string providerPaymentId, CancellationToken ct)
    {
        var transaction = await db.PaymentTransactions
            .Include(t => t.Tenant)
            .ThenInclude(t => t!.Subscription)
            .FirstOrDefaultAsync(t => t.Provider == "mercadopago" && t.ProviderPaymentId == providerPaymentId, ct);
        if (transaction is null || transaction.Tenant is null)
        {
            logger.LogWarning("Pagamento {PaymentId} do Mercado Pago sem transação local.", providerPaymentId);
            return null;
        }

        var payment = await mercadoPago.GetPaymentAsync(providerPaymentId, ct);
        if (payment is null)
            return transaction;

        if (!string.Equals(payment.ExternalReference, transaction.ExternalReference, StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Pagamento {PaymentId} com external_reference divergente ({ExternalReference}). Ignorado.",
                providerPaymentId, payment.ExternalReference);
            return transaction;
        }

        transaction.UpdatedAt = DateTime.UtcNow;

        switch (payment.Status)
        {
            case "approved":
                if (transaction.Status == PaymentTransactionStatus.Approved)
                    break;
                transaction.Status = PaymentTransactionStatus.Approved;
                transaction.PaidAt ??= DateTime.UtcNow;
                ApplyApprovedPeriod(transaction.Tenant, transaction, payment);
                break;
            case "rejected":
            case "cancelled":
                transaction.Status = payment.Status == "rejected"
                    ? PaymentTransactionStatus.Rejected
                    : PaymentTransactionStatus.Cancelled;
                break;
            case "refunded":
            case "charged_back":
                transaction.Status = PaymentTransactionStatus.Refunded;
                break;
            default:
                transaction.Status = PaymentTransactionStatus.Pending;
                break;
        }

        await db.SaveChangesAsync(ct);
        return transaction;
    }

    /// <summary>Ativa o tenant e empilha o período pago sobre o saldo atual (trial ou período vigente).</summary>
    private void ApplyApprovedPeriod(Tenant tenant, PaymentTransaction transaction, MercadoPagoPayment payment)
    {
        var now = DateTime.UtcNow;
        var baseDate = new[]
        {
            now,
            tenant.CurrentPeriodEndsAt ?? DateTime.MinValue,
            tenant.TrialEndsAt ?? DateTime.MinValue
        }.Max();
        var periodEndsAt = transaction.Plan == "yearly" ? baseDate.AddYears(1) : baseDate.AddMonths(1);

        tenant.Status = TenantStatus.Active;
        tenant.CurrentPeriodEndsAt = periodEndsAt;

        var subscription = tenant.Subscription;
        if (subscription is null)
        {
            subscription = new Subscription
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                Plan = transaction.Plan,
                Amount = transaction.Amount,
                CurrentPeriodEndsAt = periodEndsAt,
                CreatedAt = now,
                UpdatedAt = now
            };
            // Add explícito: a entidade nasce com Id preenchido, então o fixup de
            // navegação a rastrearia como Unchanged (UPDATE) em vez de Added (INSERT).
            tenant.Subscription = subscription;
            db.Subscriptions.Add(subscription);
        }
        else
        {
            subscription.Plan = transaction.Plan;
            subscription.Amount = transaction.Amount;
            subscription.CurrentPeriodEndsAt = periodEndsAt;
            subscription.UpdatedAt = now;
        }

        // Navegação (não só a FK): garante que o EF insira a Subscription antes de
        // atualizar a transação dentro do mesmo SaveChanges.
        transaction.Subscription = subscription;
    }
}
