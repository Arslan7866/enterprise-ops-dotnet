namespace EnterpriseOps.Domain.Events;

public interface IDomainEvent
{
    Guid TenantId { get; }
    DateTime OccurredAt { get; }
    string EventName { get; }
}

// Handlers are registered in DI. A module can add its own handler without touching the services that raise events.
public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken ct);
}

public interface IDomainEventPublisher
{
    Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct = default);
}

public abstract record DomainEvent(Guid TenantId) : IDomainEvent
{
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
    public abstract string EventName { get; }
}

public record StockChangedEvent(Guid TenantId, Guid WarehouseId, Guid ProductId, string Sku, string WarehouseCode,
    string MovementType, int Quantity, int OnHandAfter, int ReservedAfter, string Actor) : DomainEvent(TenantId)
{
    public override string EventName => "stock.changed";
}

public record LowStockDetectedEvent(Guid TenantId, Guid ProductId, string Sku, string WarehouseCode,
    int Available, int ReorderPoint) : DomainEvent(TenantId)
{
    public override string EventName => "stock.low";
}

public record OrderStatusChangedEvent(Guid TenantId, Guid OrderId, string OrderNumber, string FromStatus,
    string ToStatus, decimal Total, string Actor) : DomainEvent(TenantId)
{
    public override string EventName => "order.status_changed";
}

public record InvoiceStatusChangedEvent(Guid TenantId, Guid InvoiceId, string InvoiceNumber, string FromStatus,
    string ToStatus, decimal Total, string Actor) : DomainEvent(TenantId)
{
    public override string EventName => "invoice.status_changed";
}
