using System.Net;
using System.Net.Mail;
using AlugueMe.Api.Auth;
using AlugueMe.Application.Common;
using AlugueMe.Application.Dtos.Contact;
using AlugueMe.Application.Dtos.Payments;
using AlugueMe.Application.Dtos.Properties;
using AlugueMe.Application.Dtos.Visits;
using AlugueMe.Application.Interfaces;
using AlugueMe.Application.Payments;
using AlugueMe.Application.Themes;
using AlugueMe.Application.Visits;
using AlugueMe.Domain.Entities;
using AlugueMe.Domain.Enums;
using AlugueMe.Infrastructure.Options;
using AlugueMe.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AlugueMe.Api.Controllers;

[ApiController]
[Route("api/v1/public")]
[AllowAnonymous]
public class PublicController(
    AppDbContext db,
    VisitSlotCalculator slotCalculator,
    IFileStorage storage,
    IThemeResolver themeResolver,
    IRedisLockService lockService,
    IWhatsAppQueue whatsAppQueue,
    IOptions<PixOptions> pixOptions,
    IQrCodeGenerator qrCodeGenerator,
    IWebhookIdempotencyStore idempotency,
    IEmailSender emailSender,
    IOptions<AppPublicOptions> appOptions,
    Infrastructure.Email.TransactionalEmailService emails) : ControllerBase
{
    [HttpPost("pix/quote")]
    public ActionResult<PixQuoteResponse> QuotePix([FromBody] PixQuoteRequest request)
    {
        var accountType = (request.AccountType ?? "agency").Trim().ToLowerInvariant();
        var plan = (request.Plan ?? "monthly").Trim().ToLowerInvariant() == "yearly" ? "yearly" : "monthly";
        var amount = PlanCatalog.GetAmount(accountType, plan);
        var planLabel = PlanCatalog.GetLabel(accountType, plan);
        var txId = PixReferenceGenerator.Generate();

        var pix = pixOptions.Value;
        var copyPaste = PixBrCodeBuilder.Build(pix.Key, pix.MerchantName, pix.MerchantCity, amount, txId);
        var qrPng = qrCodeGenerator.GeneratePng(copyPaste);

        return Ok(new PixQuoteResponse(
            amount,
            planLabel,
            pix.Key,
            pix.MerchantName,
            pix.MerchantCity,
            txId,
            copyPaste,
            Convert.ToBase64String(qrPng)));
    }

    [HttpGet("properties")]
    public async Task<ActionResult<PublicPropertySearchResult>> Search(
        [FromQuery] string? city,
        [FromQuery] string? neighborhood,
        [FromQuery] decimal? maxPrice,
        [FromQuery] int? bedrooms,
        [FromQuery] string? operation,
        [FromQuery] string? tenantSlug,
        CancellationToken ct)
    {
        var query = db.Properties
            .Include(p => p.Tenant)
            .Include(p => p.Media)
            .Include(p => p.ResponsibleBroker)
            .Where(p => p.Status == PropertyStatus.Published &&
                        (p.Tenant.Status == TenantStatus.Active || p.Tenant.Status == TenantStatus.Trial));

        if (!string.IsNullOrWhiteSpace(city))
            query = query.Where(p => EF.Functions.ILike(p.City, $"%{city}%"));
        if (!string.IsNullOrWhiteSpace(neighborhood))
            query = query.Where(p => EF.Functions.ILike(p.Neighborhood, $"%{neighborhood}%"));
        if (maxPrice is not null)
            query = query.Where(p => p.Price <= maxPrice);
        if (bedrooms is not null)
            query = query.Where(p => p.Bedrooms >= bedrooms);
        if (!string.IsNullOrWhiteSpace(operation))
            query = query.Where(p => p.Operation == EnumMapper.ParsePropertyOperation(operation));
        if (!string.IsNullOrWhiteSpace(tenantSlug))
            query = query.Where(p => p.Tenant.Slug == tenantSlug);

        var items = await query.OrderByDescending(p => p.PublishedAt).Take(100).ToListAsync(ct);
        var dtos = new List<PublicPropertyDto>(items.Count);
        foreach (var p in items)
            dtos.Add(await ToPublicDtoAsync(p, ct));

        return Ok(new PublicPropertySearchResult(dtos, dtos.Count));
    }

    [HttpGet("properties/{id:guid}")]
    public async Task<ActionResult<PublicPropertyDto>> GetProperty(Guid id, CancellationToken ct)
    {
        var p = await db.Properties
            .Include(x => x.Tenant)
            .Include(x => x.Media)
            .Include(x => x.ResponsibleBroker)
            .FirstOrDefaultAsync(x => x.Id == id && x.Status == PropertyStatus.Published &&
                (x.Tenant.Status == TenantStatus.Active || x.Tenant.Status == TenantStatus.Trial), ct);

        if (p is null)
            return NotFound();

        return Ok(await ToPublicDtoAsync(p, ct));
    }

    [HttpGet("properties/{id:guid}/visit-slots")]
    public async Task<ActionResult<VisitSlotsResponse>> GetVisitSlots(Guid id, [FromQuery] DateOnly? date, CancellationToken ct)
    {
        var property = await db.Properties
            .Include(p => p.Tenant).ThenInclude(t => t.Settings)
            .FirstOrDefaultAsync(p => p.Id == id && p.Status == PropertyStatus.Published &&
                (p.Tenant.Status == TenantStatus.Active || p.Tenant.Status == TenantStatus.Trial), ct);

        if (property is null)
            return NotFound();

        var targetDate = date ?? DateOnly.FromDateTime(VisitSlotCalculator.ToSaoPaulo(DateTime.UtcNow));
        var hours = await AvailabilityResolver.ResolveAsync(
            db, property.TenantId, property.ResponsibleBrokerId, targetDate.DayOfWeek, ct);
        if (hours.IsClosed)
            return Ok(new VisitSlotsResponse([]));

        var settings = await ResolveSlotSettingsAsync(property.ResponsibleBrokerId, property.TenantId, property.Tenant.Settings, ct);
        var dayStart = VisitSlotCalculator.ToUtc(targetDate, new TimeOnly(0, 0));
        var dayEnd = VisitSlotCalculator.ToUtc(targetDate.AddDays(1), new TimeOnly(0, 0));

        var visits = await db.Visits
            .Where(v => v.BrokerId == property.ResponsibleBrokerId &&
                        (v.Status == VisitStatus.Pending || v.Status == VisitStatus.Confirmed) &&
                        v.StartAt >= dayStart && v.StartAt < dayEnd)
            .ToListAsync(ct);

        var blocks = await db.CalendarBlocks
            .Where(b => b.BrokerId == property.ResponsibleBrokerId && b.StartAt < dayEnd && b.EndAt > dayStart)
            .ToListAsync(ct);

        var occupied = visits.Select(v => VisitSlotCalculator.FromVisit(v.StartAt, v.EndAt, v.BufferMinutesApplied))
            .Concat(blocks.Select(b => new OccupiedInterval(b.StartAt, b.EndAt)))
            .ToList();

        var slots = slotCalculator.CalculateSlots(targetDate, settings, occupied, workStart: hours.Start, workEnd: hours.End)
            .Where(s => s.Start > DateTime.UtcNow)
            .Select(s => new VisitSlotDto(s.Start, s.End))
            .ToList();

        return Ok(new VisitSlotsResponse(slots));
    }

    [HttpPost("visits")]
    public async Task<ActionResult<VisitDto>> CreateVisit([FromBody] CreateVisitRequest request, CancellationToken ct)
    {
        if (!request.AcceptPrivacy)
            return BadRequest(new { message = "É necessário aceitar a Política de Privacidade (LGPD)." });

        if (User.Identity?.IsAuthenticated != true || !User.IsClient())
            return Unauthorized(new { message = "Entre com sua conta de cliente para agendar a visita." });

        var authenticatedUserId = User.GetUserId();
        var client = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == authenticatedUserId && u.IsClient, ct);
        if (client is null)
            return Unauthorized(new { message = "Entre com sua conta de cliente para agendar a visita." });

        var visitorPhone = string.IsNullOrWhiteSpace(client.Phone) ? request.VisitorPhone : client.Phone;
        if (string.IsNullOrWhiteSpace(visitorPhone))
            return BadRequest(new { message = "Complete o telefone da sua conta para agendar." });

        var property = await db.Properties
            .Include(p => p.Tenant).ThenInclude(t => t.Settings)
            .Include(p => p.ResponsibleBroker)
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId && p.Status == PropertyStatus.Published &&
                (p.Tenant.Status == TenantStatus.Active || p.Tenant.Status == TenantStatus.Trial), ct);

        if (property is null)
            return NotFound(new { message = "Imóvel não disponível." });

        await using var redisLock = await lockService.AcquireLockAsync($"visit:broker:{property.ResponsibleBrokerId}", TimeSpan.FromSeconds(30), ct);
        if (redisLock is null)
            return Conflict(new { message = "Agenda ocupada, tente novamente." });

        var settings = await ResolveSlotSettingsAsync(property.ResponsibleBrokerId, property.TenantId, property.Tenant.Settings, ct);
        var endAt = request.StartAt.AddMinutes(settings.DurationMinutes);

        var hasConflict = await db.Visits.AnyAsync(v =>
            v.BrokerId == property.ResponsibleBrokerId &&
            (v.Status == VisitStatus.Pending || v.Status == VisitStatus.Confirmed) &&
            request.StartAt < v.EndAt.AddMinutes(v.BufferMinutesApplied) &&
            endAt.AddMinutes(settings.BufferMinutes) > v.StartAt, ct);

        if (hasConflict)
            return Conflict(new { message = "Horário indisponível." });

        var visit = new Visit
        {
            Id = Guid.NewGuid(),
            PropertyId = property.Id,
            TenantId = property.TenantId,
            BrokerId = property.ResponsibleBrokerId,
            VisitorName = string.IsNullOrWhiteSpace(client.Name) ? request.VisitorName : client.Name,
            VisitorPhone = visitorPhone,
            VisitorEmail = client.Email,
            StartAt = request.StartAt,
            EndAt = endAt,
            BufferMinutesApplied = settings.BufferMinutes,
            Status = VisitStatus.Pending,
            ConfirmationCode = ConfirmationCodeGenerator.Generate(),
            ClientUserId = client.Id
        };
        db.Visits.Add(visit);

        db.ConsentRecords.Add(new ConsentRecord
        {
            Id = Guid.NewGuid(),
            Context = "visit_booking",
            PolicyVersion = "1.0",
            SubjectEmail = (request.VisitorEmail ?? request.VisitorPhone).Trim().ToLowerInvariant(),
            VisitId = visit.Id,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Request.Headers.UserAgent.ToString(),
            AcceptedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);

        await EnqueueVisitNotificationAsync(visit, property, ct);
        await emails.SendVisitReceivedToVisitorAsync(visit, property.Tenant, property.Tenant.Settings?.EmailNotifyEnabled ?? true, ct);

        await db.Entry(visit).Reference(v => v.Property).LoadAsync(ct);
        await db.Entry(visit).Reference(v => v.Broker).LoadAsync(ct);
        return Created($"/api/v1/visits/{visit.Id}", DtoMappers.ToDto(visit));
    }

    /// <summary>
    /// Formulário público de contato: envia a mensagem para a caixa de contato sem gravar nada no banco.
    /// Anti-bot: honeypot + 1 envio/minuto por IP (Redis).
    /// </summary>
    [HttpPost("contact")]
    public async Task<IActionResult> Contact([FromBody] ContactMessageRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Website))
            return Ok(new { message = "Mensagem enviada com sucesso." }); // honeypot — finge sucesso

        var name = (request.Name ?? string.Empty).Trim();
        var email = (request.Email ?? string.Empty).Trim();
        var subject = (request.Subject ?? string.Empty).Trim();
        var message = (request.Message ?? string.Empty).Trim();

        if (name.Length is < 2 or > 120)
            return BadRequest(new { message = "Informe seu nome (2 a 120 caracteres)." });
        if (!MailAddress.TryCreate(email, out _))
            return BadRequest(new { message = "Informe um e-mail válido para retorno." });
        if (subject.Length is < 2 or > 150)
            return BadRequest(new { message = "Informe um título (2 a 150 caracteres)." });
        if (message.Length is < 10 or > 4000)
            return BadRequest(new { message = "Escreva uma mensagem de 10 a 4000 caracteres." });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await idempotency.TryMarkProcessedAsync($"contact:{ip}", TimeSpan.FromSeconds(60), ct))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { message = "Aguarde um minuto antes de enviar outra mensagem." });

        var safeName = WebUtility.HtmlEncode(name);
        var safeSubject = WebUtility.HtmlEncode(subject.Replace('\r', ' ').Replace('\n', ' '));
        var html = $"""
            <div style="font-family:Arial;max-width:560px;margin:auto">
              <h2 style="color:#0f766e">Contato pelo site — {safeSubject}</h2>
              <p><strong>Nome:</strong> {safeName}<br/>
                 <strong>E-mail:</strong> {WebUtility.HtmlEncode(email)}</p>
              <p style="white-space:pre-wrap">{WebUtility.HtmlEncode(message)}</p>
              <hr/><p style="color:#64748b;font-size:12px">Enviado pelo formulário de contato do site (IP {WebUtility.HtmlEncode(ip)}).</p>
            </div>
            """;

        await emailSender.SendAsync(
            appOptions.Value.ContactInbox,
            $"[Site] {subject.Replace('\r', ' ').Replace('\n', ' ')} — {name}",
            html,
            ct: ct,
            replyTo: email);

        return Ok(new { message = "Mensagem enviada com sucesso." });
    }

    private async Task<PublicPropertyDto> ToPublicDtoAsync(Property p, CancellationToken ct)
    {
        var photos = p.Media
            .Where(m => m.MediaType == PropertyMediaType.Photo)
            .OrderBy(m => m.SortOrder)
            .Select(m => storage.GetPublicUrl(m.Path))
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .ToList();
        if (photos.Count == 0)
        {
            var location = await themeResolver.ResolveAsync(p.Tenant.ThemeKey, p.Tenant.Id, ct);
            photos.Add(ThemeListingImage.FallbackUrl(location, ThemeListingImage.VariantFor(p.Id)));
        }

        return new PublicPropertyDto(
            p.Id, p.Title, p.Description, p.City, p.Neighborhood, p.Price, p.Bedrooms, p.AreaSqm,
            EnumMapper.ToApi(p.Operation), EnumMapper.ToApi(p.PropertyType),
            p.Tenant.Name, p.Tenant.Slug,
            photos,
            p.Media.Where(m => m.MediaType == PropertyMediaType.Video).Select(m => storage.GetPublicUrl(m.Path)).FirstOrDefault(),
            p.ResponsibleBroker.Name,
            string.IsNullOrEmpty(p.ResponsibleBroker.AvatarPath) ? null : storage.GetPublicUrl(p.ResponsibleBroker.AvatarPath));
    }

    private async Task<VisitSlotSettings> ResolveSlotSettingsAsync(Guid brokerId, Guid tenantId, TenantSettings? tenantSettings, CancellationToken ct)
    {
        var brokerSettings = await db.BrokerSettings.FirstOrDefaultAsync(b => b.UserId == brokerId && b.TenantId == tenantId, ct);
        var duration = brokerSettings?.VisitDurationMinutes ?? tenantSettings?.VisitDurationMinutes ?? 60;
        var buffer = brokerSettings?.BufferMinutes ?? tenantSettings?.BufferMinutes ?? 60;
        return new VisitSlotSettings(duration, buffer);
    }

    private async Task EnqueueVisitNotificationAsync(Visit visit, Property property, CancellationToken ct)
    {
        var tenantSettings = await db.TenantSettings.FindAsync([property.TenantId], ct);
        var brokerSettings = await db.BrokerSettings.FirstOrDefaultAsync(b => b.UserId == property.ResponsibleBrokerId && b.TenantId == property.TenantId, ct);

        string? to = null;
        string? instance = tenantSettings?.EvolutionInstanceName;

        if (brokerSettings?.WhatsAppNotifyEnabled == true && !string.IsNullOrWhiteSpace(brokerSettings.WhatsAppE164))
            to = brokerSettings.WhatsAppE164;
        else if (tenantSettings?.WhatsAppNotifyEnabled == true && !string.IsNullOrWhiteSpace(tenantSettings.WhatsAppE164))
            to = tenantSettings.WhatsAppE164;

        if (!string.IsNullOrWhiteSpace(to) && !string.IsNullOrWhiteSpace(instance))
        {
            var spTime = VisitSlotCalculator.ToSaoPaulo(visit.StartAt);
            var text = $"Nova visita solicitada!\nImóvel: {property.Title}\nVisitante: {visit.VisitorName}\nData: {spTime:dd/MM/yyyy HH:mm}\nCódigo: {visit.ConfirmationCode}\nResponda SIM {visit.ConfirmationCode} para confirmar ou NAO {visit.ConfirmationCode} para recusar.";
            await whatsAppQueue.EnqueueAsync(new WhatsAppQueueMessage(property.TenantId, visit.Id, instance, to, text), ct);
        }

        var broker = property.ResponsibleBroker
            ?? await db.Users.FirstAsync(u => u.Id == property.ResponsibleBrokerId, ct);
        var emailOn = tenantSettings?.EmailNotifyEnabled ?? true;
        await emails.SendVisitCreatedToBrokerAsync(visit, property, broker, property.Tenant, emailOn, ct);
    }
}
