using AlugueMe.Api.Auth;
using AlugueMe.Application.Common;
using AlugueMe.Application.Dtos.Payments;
using AlugueMe.Application.Payments;
using AlugueMe.Domain.Entities;
using AlugueMe.Domain.Enums;
using AlugueMe.Infrastructure.Payments;
using AlugueMe.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlugueMe.Api.Controllers;

/// <summary>Cobrança da assinatura da plataforma via Pix dinâmico (Mercado Pago).</summary>
[ApiController]
[Route("api/v1/billing")]
[Authorize]
public class BillingController(
    AppDbContext db,
    BillingService billing,
    ILogger<BillingController> logger) : ControllerBase
{
    [HttpPost("pix")]
    public async Task<ActionResult<BillingPixResponse>> CreatePix([FromBody] CreateBillingPixRequest? request, CancellationToken ct)
    {
        var (tenant, error) = await RequireBillingManagerAsync(ct);
        if (error is not null || tenant is null) return error ?? NotFound();

        var plan = DtoMappers.NormalizePlan(request?.Plan ?? tenant.Plan);
        var payerEmail = User.FindFirst("email")?.Value ?? string.Empty;

        PaymentTransaction transaction;
        try
        {
            transaction = await billing.CreatePixChargeAsync(tenant, plan, payerEmail, ct);
        }
        catch (MercadoPagoException ex)
        {
            logger.LogWarning(ex, "Falha ao emitir Pix no gateway para o tenant {TenantId}.", tenant.Id);
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "Não foi possível gerar o Pix agora. Tente novamente em instantes."
            });
        }

        var accountType = tenant.Type == TenantType.Independent ? "independent" : "agency";
        return Ok(new BillingPixResponse(
            transaction.Id,
            transaction.ProviderPaymentId ?? string.Empty,
            transaction.Amount,
            PlanCatalog.GetLabel(accountType, plan),
            EnumMapper.ToApi(transaction.Status),
            transaction.QrCodeText,
            transaction.QrCodeBase64,
            transaction.ExpiresAt));
    }

    [HttpGet("status")]
    public async Task<ActionResult<BillingStatusResponse>> GetStatus(CancellationToken ct)
    {
        var tenantId = User.GetTenantId();
        if (tenantId is null || User.IsSaasAdmin())
            return BadRequest(new { message = "Contexto de tenant não definido." });

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId.Value, ct);
        if (tenant is null)
            return NotFound();

        var latest = await db.PaymentTransactions
            .Where(t => t.TenantId == tenant.Id)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);

        // Conciliação ativa: se a última cobrança ainda está pendente, confere no gateway
        // (cobre o caso do webhook não alcançar este ambiente).
        if (latest?.Status == PaymentTransactionStatus.Pending
            && !string.IsNullOrEmpty(latest.ProviderPaymentId)
            && latest.ExpiresAt > DateTime.UtcNow)
        {
            try
            {
                latest = await billing.RefreshPaymentAsync(latest.ProviderPaymentId, ct) ?? latest;
                tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId.Value, ct);
            }
            catch (MercadoPagoException ex)
            {
                logger.LogWarning(ex, "Falha ao conciliar pagamento {PaymentId} no gateway.", latest.ProviderPaymentId);
            }
        }
        else if (latest?.Status == PaymentTransactionStatus.Pending
            && latest.ExpiresAt <= DateTime.UtcNow)
        {
            latest.Status = PaymentTransactionStatus.Cancelled;
            latest.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        var accountType = tenant.Type == TenantType.Independent ? "independent" : "agency";
        var plan = DtoMappers.NormalizePlan(tenant.Plan);

        return Ok(new BillingStatusResponse(
            EnumMapper.ToApi(tenant.Status),
            plan,
            PlanCatalog.GetAmount(accountType, plan, tenant.ExtraBrokerSlots),
            tenant.TrialEndsAt,
            tenant.CurrentPeriodEndsAt,
            latest is null ? null : ToDto(latest)));
    }

    private async Task<(Tenant? tenant, ActionResult? error)> RequireBillingManagerAsync(CancellationToken ct)
    {
        var tenantId = User.GetTenantId();
        if (tenantId is null || User.IsSaasAdmin())
            return (null, BadRequest(new { message = "Contexto de tenant não definido." }));

        var role = User.GetRole();
        if (role is not ("agency_admin" or "independent_broker"))
            return (null, Forbid());

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId.Value, ct);
        if (tenant is null)
            return (null, NotFound());

        return (tenant, null);
    }

    private static BillingPaymentDto ToDto(PaymentTransaction t) =>
        new(t.Id, EnumMapper.ToApi(t.Status), t.Amount, t.ExpiresAt, t.PaidAt, t.QrCodeText, t.QrCodeBase64);
}
