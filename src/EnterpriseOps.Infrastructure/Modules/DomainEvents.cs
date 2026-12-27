using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Domain.Events;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EnterpriseOps.Infrastructure.Modules;

// Resolves every handler registered for the concrete event type and runs them in order.
// A failing handler is logged and does not roll back the business operation that raised the event.
public class DomainEventPublisher : IDomainEventPublisher
{
    private readonly IServiceProvider _services;
    private readonly ILogger<DomainEventPublisher> _logger;

    public DomainEventPublisher(IServiceProvider services, ILogger<DomainEventPublisher> logger)
    {
        _services = services;
        _logger = logger;
    }

    public async Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct = default)
    {
        var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
        var handleMethod = handlerType.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.HandleAsync))!;

        foreach (var handler in _services.GetServices(handlerType))
        {
            if (handler == null) continue;
            try
            {
                await (Task)handleMethod.Invoke(handler, new object[] { domainEvent, ct })!;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Handler {Handler} failed for {Event}", handler.GetType().Name, domainEvent.EventName);
            }
        }
    }
}

public static class DomainEventHandlerExtensions
{
    public static IServiceCollection AddDomainEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IDomainEvent
        where THandler : class, IDomainEventHandler<TEvent>
    {
        services.AddScoped<IDomainEventHandler<TEvent>, THandler>();
        return services;
    }
}

// Writes an audit row for order and invoice transitions.
public class OrderAuditHandler : IDomainEventHandler<OrderStatusChangedEvent>, IDomainEventHandler<InvoiceStatusChangedEvent>
{
    private readonly AppDbContext _db;

    public OrderAuditHandler(AppDbContext db) => _db = db;

    public async Task HandleAsync(OrderStatusChangedEvent e, CancellationToken ct)
    {
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            TenantId = e.TenantId,
            Actor = e.Actor,
            Action = "order." + e.ToStatus.ToLowerInvariant(),
            Entity = "SalesOrder",
            EntityRef = e.OrderNumber,
            Detail = $"{e.FromStatus} -> {e.ToStatus}, total {e.Total:N2}",
            CreatedAt = e.OccurredAt
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task HandleAsync(InvoiceStatusChangedEvent e, CancellationToken ct)
    {
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            TenantId = e.TenantId,
            Actor = e.Actor,
            Action = "invoice." + e.ToStatus.ToLowerInvariant(),
            Entity = "Invoice",
            EntityRef = e.InvoiceNumber,
            Detail = $"{e.FromStatus} -> {e.ToStatus}, total {e.Total:N2}",
            CreatedAt = e.OccurredAt
        });
        await _db.SaveChangesAsync(ct);
    }
}

// Keeps a record of low stock crossings so the dashboard and reorder screens can show them.
public class LowStockAlertHandler : IDomainEventHandler<LowStockDetectedEvent>
{
    private readonly AppDbContext _db;

    public LowStockAlertHandler(AppDbContext db) => _db = db;

    public async Task HandleAsync(LowStockDetectedEvent e, CancellationToken ct)
    {
        var alreadyOpen = await _db.LowStockAlerts.IgnoreQueryFilters().AnyAsync(a =>
            a.TenantId == e.TenantId && a.ProductId == e.ProductId && a.WarehouseCode == e.WarehouseCode && !a.Acknowledged, ct);
        if (alreadyOpen) return;

        _db.LowStockAlerts.Add(new LowStockAlertRecord
        {
            Id = Guid.NewGuid(),
            TenantId = e.TenantId,
            ProductId = e.ProductId,
            Sku = e.Sku,
            WarehouseCode = e.WarehouseCode,
            Available = e.Available,
            ReorderPoint = e.ReorderPoint,
            CreatedAt = e.OccurredAt
        });
        await _db.SaveChangesAsync(ct);
    }
}

public interface IWebhookTransport
{
    Task<(int? StatusCode, string? Error)> PostAsync(string url, string payload, string signature, string eventName, CancellationToken ct);
}

public class HttpWebhookTransport : IWebhookTransport
{
    private readonly HttpClient _http;

    public HttpWebhookTransport(HttpClient http) => _http = http;

    public async Task<(int? StatusCode, string? Error)> PostAsync(string url, string payload, string signature, string eventName, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.TryAddWithoutValidation("X-Ops-Signature", signature);
            req.Headers.TryAddWithoutValidation("X-Ops-Event", eventName);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            using var res = await _http.SendAsync(req, cts.Token);
            return ((int)res.StatusCode, null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }
}

// Fans every domain event out to the tenant's webhook subscriptions.
// URLs ending in .example or pointing at localhost are recorded as simulated deliveries,
// which keeps the demo data honest without calling out to the internet.
public class WebhookDispatchHandler :
    IDomainEventHandler<StockChangedEvent>,
    IDomainEventHandler<LowStockDetectedEvent>,
    IDomainEventHandler<OrderStatusChangedEvent>,
    IDomainEventHandler<InvoiceStatusChangedEvent>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AppDbContext _db;
    private readonly IWebhookTransport _transport;

    public WebhookDispatchHandler(AppDbContext db, IWebhookTransport transport)
    {
        _db = db;
        _transport = transport;
    }

    public Task HandleAsync(StockChangedEvent e, CancellationToken ct) => DispatchAsync(e, ct);
    public Task HandleAsync(LowStockDetectedEvent e, CancellationToken ct) => DispatchAsync(e, ct);
    public Task HandleAsync(OrderStatusChangedEvent e, CancellationToken ct) => DispatchAsync(e, ct);
    public Task HandleAsync(InvoiceStatusChangedEvent e, CancellationToken ct) => DispatchAsync(e, ct);

    private async Task DispatchAsync(IDomainEvent e, CancellationToken ct)
    {
        var subs = await _db.WebhookSubscriptions.IgnoreQueryFilters()
            .Where(s => s.TenantId == e.TenantId && s.IsActive)
            .ToListAsync(ct);
        if (subs.Count == 0) return;

        var payload = JsonSerializer.Serialize(new
        {
            id = Guid.NewGuid(),
            type = e.EventName,
            occurredAt = e.OccurredAt,
            tenantId = e.TenantId,
            data = e
        }, JsonOptions);

        foreach (var sub in subs)
        {
            var wanted = sub.Events.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!wanted.Contains("*") && !wanted.Contains(e.EventName)) continue;

            var delivery = new WebhookDelivery
            {
                Id = Guid.NewGuid(),
                TenantId = e.TenantId,
                SubscriptionId = sub.Id,
                EventName = e.EventName,
                Payload = payload,
                Attempts = 1,
                CreatedAt = DateTime.UtcNow
            };

            if (IsSimulated(sub.TargetUrl))
            {
                delivery.Status = "Simulated";
                delivery.ResponseCode = 200;
                delivery.DeliveredAt = DateTime.UtcNow;
            }
            else
            {
                var (code, error) = await _transport.PostAsync(sub.TargetUrl, payload, Sign(payload, sub.Secret), e.EventName, ct);
                delivery.ResponseCode = code;
                delivery.Error = error;
                delivery.Status = code is >= 200 and < 300 ? "Delivered" : "Failed";
                if (delivery.Status == "Delivered") delivery.DeliveredAt = DateTime.UtcNow;
            }

            _db.WebhookDeliveries.Add(delivery);
        }

        await _db.SaveChangesAsync(ct);
    }

    public static bool IsSimulated(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return true;
        return uri.Host.EndsWith(".example", StringComparison.OrdinalIgnoreCase)
            || uri.Host is "localhost" or "127.0.0.1";
    }

    public static string Sign(string payload, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }
}
