namespace AlugueMe.Domain.Entities;

/// <summary>Assinatura da plataforma (cobrança recorrente controlada pelo SaaS via Pix dinâmico).</summary>
public class Subscription
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>monthly | yearly</summary>
    public string Plan { get; set; } = "monthly";
    /// <summary>Valor cobrado por ciclo (plano + assentos extras).</summary>
    public decimal Amount { get; set; }
    /// <summary>Fim do ciclo já pago. Renovando, o novo período é somado a esta data.</summary>
    public DateTime CurrentPeriodEndsAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Tenant? Tenant { get; set; }
    public ICollection<PaymentTransaction> Payments { get; set; } = [];
}
