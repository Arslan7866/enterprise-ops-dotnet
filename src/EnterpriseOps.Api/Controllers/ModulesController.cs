using EnterpriseOps.Application.Common;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Api.Controllers;

public record WebhookDto(Guid Id, string Name, string TargetUrl, string Events, bool IsActive, DateTime CreatedAt, int Deliveries, DateTime? LastDeliveryAt);
public record WebhookUpsertRequest(string Name, string TargetUrl, string Events, bool IsActive);
public record DeliveryDto(Guid Id, string Subscription, string EventName, string Status, int? ResponseCode, int Attempts, string? Error, DateTime CreatedAt);
public record ModuleDto(string Key, string Name, string Description, bool Enabled);

[ApiController]
[Authorize(Roles = Roles.AdminOnly)]
[Route("api/modules")]
public class ModulesController : ControllerBase
{
    private readonly AppDbContext _db;

    public ModulesController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ModuleDto>>> List(CancellationToken ct)
    {
        var hooks = await _db.WebhookSubscriptions.CountAsync(ct);
        return Ok(new[]
        {
            new ModuleDto("audit", "Audit trail", "Records order, invoice, stock and sign-in activity.", true),
            new ModuleDto("low-stock", "Low stock alerts", "Opens an alert when available stock drops to the reorder point.", true),
            new ModuleDto("webhooks", "Webhooks", $"{hooks} subscription(s) receive signed domain events.", hooks > 0)
        });
    }

    [HttpGet("webhooks")]
    public async Task<ActionResult<IReadOnlyList<WebhookDto>>> Webhooks(CancellationToken ct)
    {
        var subs = await _db.WebhookSubscriptions.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        var deliveries = await _db.WebhookDeliveries.AsNoTracking()
            .GroupBy(d => d.SubscriptionId)
            .Select(g => new { g.Key, Count = g.Count(), Last = g.Max(x => x.CreatedAt) })
            .ToListAsync(ct);

        return Ok(subs.Select(s =>
        {
            var d = deliveries.FirstOrDefault(x => x.Key == s.Id);
            return new WebhookDto(s.Id, s.Name, s.TargetUrl, s.Events, s.IsActive, s.CreatedAt, d?.Count ?? 0, d?.Last);
        }).ToList());
    }

    [HttpPost("webhooks")]
    public async Task<ActionResult<WebhookDto>> Create(WebhookUpsertRequest r, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw new BusinessRuleException("Name is required.");
        if (!Uri.TryCreate(r.TargetUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new BusinessRuleException("Target URL must be an absolute http or https URL.");

        var tenantId = Guid.Parse(User.FindFirst("tenant_id")!.Value);
        var sub = new WebhookSubscription
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = r.Name.Trim(),
            TargetUrl = r.TargetUrl.Trim(),
            Events = string.IsNullOrWhiteSpace(r.Events) ? "*" : r.Events.Trim(),
            Secret = "whsec_" + Guid.NewGuid().ToString("N"),
            IsActive = r.IsActive,
            CreatedAt = DateTime.UtcNow
        };
        _db.WebhookSubscriptions.Add(sub);
        await _db.SaveChangesAsync(ct);
        return Ok(new WebhookDto(sub.Id, sub.Name, sub.TargetUrl, sub.Events, sub.IsActive, sub.CreatedAt, 0, null));
    }


    [HttpPut("webhooks/{id:guid}")]
    public async Task<ActionResult<WebhookDto>> Update(Guid id, WebhookUpsertRequest r, CancellationToken ct)
    {
        var sub = await _db.WebhookSubscriptions.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Webhook not found.");
        sub.Name = r.Name.Trim();
        sub.TargetUrl = r.TargetUrl.Trim();
        sub.Events = string.IsNullOrWhiteSpace(r.Events) ? "*" : r.Events.Trim();
        sub.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(new WebhookDto(sub.Id, sub.Name, sub.TargetUrl, sub.Events, sub.IsActive, sub.CreatedAt, 0, null));
    }

    [HttpDelete("webhooks/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var sub = await _db.WebhookSubscriptions.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Webhook not found.");
        _db.WebhookSubscriptions.Remove(sub);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("webhooks/deliveries")]
    public async Task<ActionResult<PagedResult<DeliveryDto>>> Deliveries([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var names = await _db.WebhookSubscriptions.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var total = await _db.WebhookDeliveries.CountAsync(ct);
        var rows = await _db.WebhookDeliveries.AsNoTracking().OrderByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = rows.Select(d => new DeliveryDto(d.Id, names.GetValueOrDefault(d.SubscriptionId, "(deleted)"), d.EventName, d.Status, d.ResponseCode, d.Attempts, d.Error, d.CreatedAt)).ToList();
        return Ok(new PagedResult<DeliveryDto>(items, page, pageSize, total));
    }

    [HttpGet("low-stock-alerts")]
    public async Task<IActionResult> Alerts(CancellationToken ct)
    {
        var alerts = await _db.LowStockAlerts.AsNoTracking().OrderByDescending(a => a.CreatedAt).Take(50).ToListAsync(ct);
        return Ok(alerts);
    }
}
