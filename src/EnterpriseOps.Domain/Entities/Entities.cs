namespace EnterpriseOps.Domain.Entities;

public enum UserRole
{
    Admin = 0,
    OpsManager = 1,
    WarehouseStaff = 2
}

public enum SalesOrderStatus
{
    Draft = 0,
    Confirmed = 1,
    Dispatched = 2,
    Invoiced = 3,
    Cancelled = 4
}

public enum PurchaseOrderStatus
{
    Draft = 0,
    Ordered = 1,
    Received = 2,
    Cancelled = 3
}

public enum InvoiceStatus
{
    Draft = 0,
    Issued = 1,
    Paid = 2,
    Void = 3
}

public enum MovementType
{
    Receipt = 0,
    Reserve = 1,
    Release = 2,
    Dispatch = 3,
    Adjustment = 4,
    TransferIn = 5,
    TransferOut = 6
}

public class Tenant
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Currency { get; set; } = "USD";
    public DateTime CreatedAt { get; set; }
}

public class AppUser
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }
}

public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByHash { get; set; }

    public bool IsActive(DateTime now) => RevokedAt == null && ExpiresAt > now;
}

public class Warehouse
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public int CapacityUnits { get; set; }
}

public class Product
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Unit { get; set; } = "ea";
    public decimal UnitCost { get; set; }
    public decimal UnitPrice { get; set; }
    public int ReorderPoint { get; set; }
    public string? PreferredSupplier { get; set; }
}

public class StockBalance
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ProductId { get; set; }
    public int OnHand { get; set; }
    public int Reserved { get; set; }
    public int? ReorderPoint { get; set; }
    public DateTime UpdatedAt { get; set; }

    // Bumped on every ledger write and checked by EF on save.
    public int Version { get; set; }

    public Warehouse Warehouse { get; set; } = null!;
    public Product Product { get; set; } = null!;

    public int Available => OnHand - Reserved;
}

public class StockMovement
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ProductId { get; set; }
    public MovementType Type { get; set; }
    public int Quantity { get; set; }
    public int OnHandAfter { get; set; }
    public int ReservedAfter { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public string Actor { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class Customer
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string ContactName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string Segment { get; set; } = "";
    public int PaymentTermsDays { get; set; } = 30;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

public class SalesOrder
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Number { get; set; } = "";
    public Guid CustomerId { get; set; }
    public Guid WarehouseId { get; set; }
    public SalesOrderStatus Status { get; set; }
    public DateTime OrderedAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public string? Notes { get; set; }

    public Customer Customer { get; set; } = null!;
    public Warehouse Warehouse { get; set; } = null!;
    public List<SalesOrderLine> Lines { get; set; } = new();

    public decimal Total => Lines.Sum(l => l.Quantity * l.UnitPrice);
}

public class SalesOrderLine
{
    public Guid Id { get; set; }
    public Guid SalesOrderId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public Product Product { get; set; } = null!;
}

public class PurchaseOrder
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Number { get; set; } = "";
    public string Supplier { get; set; } = "";
    public Guid WarehouseId { get; set; }
    public PurchaseOrderStatus Status { get; set; }
    public DateTime OrderedAt { get; set; }
    public DateTime ExpectedAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public List<PurchaseOrderLine> Lines { get; set; } = new();
}

public class PurchaseOrderLine
{
    public Guid Id { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public Product Product { get; set; } = null!;
}

public class Invoice
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Number { get; set; } = "";
    public Guid CustomerId { get; set; }
    public Guid? SalesOrderId { get; set; }
    public InvoiceStatus Status { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TaxRate { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }

    public Customer Customer { get; set; } = null!;
    public SalesOrder? SalesOrder { get; set; }
    public List<InvoiceLine> Lines { get; set; } = new();
}

public class InvoiceLine
{
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid ProductId { get; set; }
    public string Description { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public class AuditEntry
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string EntityRef { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

// Module tables: webhook subscriptions and their delivery log.
public class WebhookSubscription
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string TargetUrl { get; set; } = "";
    public string Secret { get; set; } = "";
    // Comma separated event names, or "*" for all.
    public string Events { get; set; } = "*";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

public class WebhookDelivery
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SubscriptionId { get; set; }
    public string EventName { get; set; } = "";
    public string Payload { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public int? ResponseCode { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
}

public class LowStockAlertRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public string Sku { get; set; } = "";
    public string WarehouseCode { get; set; } = "";
    public int Available { get; set; }
    public int ReorderPoint { get; set; }
    public bool Acknowledged { get; set; }
    public DateTime CreatedAt { get; set; }
}

