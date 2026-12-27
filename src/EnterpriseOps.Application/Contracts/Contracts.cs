using EnterpriseOps.Application.Common;
using EnterpriseOps.Domain.Entities;

namespace EnterpriseOps.Application.Contracts;

// Who is making the request. Filled from the JWT on the API side.
public interface ICurrentUser
{
    Guid TenantId { get; }
    Guid UserId { get; }
    string Name { get; }
    string Role { get; }
    bool IsAuthenticated { get; }
}

public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);

public record UserDto(Guid Id, string Email, string DisplayName, string Role, Guid TenantId, string TenantName);

public record AuthResponse(string AccessToken, string RefreshToken, DateTime ExpiresAt, UserDto User);

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(string refreshToken, CancellationToken ct = default);
    Task LogoutAsync(string refreshToken, CancellationToken ct = default);
    Task<UserDto> MeAsync(CancellationToken ct = default);
}

public record WarehouseDto(Guid Id, string Code, string Name, string City, int CapacityUnits, int OnHandUnits, decimal Utilization);

public record InventoryRowDto(
    Guid BalanceId,
    Guid ProductId,
    string Sku,
    string ProductName,
    string Category,
    string Unit,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int OnHand,
    int Reserved,
    int Available,
    int ReorderPoint,
    string Status,
    decimal UnitCost,
    decimal UnitPrice,
    decimal StockValue,
    DateTime UpdatedAt);

public class InventoryQuery : PageQuery
{
    public Guid? WarehouseId { get; set; }
    public string? Category { get; set; }
    public string? Status { get; set; }
}

public record MovementDto(
    Guid Id,
    string Type,
    int Quantity,
    int OnHandAfter,
    int ReservedAfter,
    string WarehouseCode,
    string Sku,
    string? Reference,
    string? Note,
    string Actor,
    DateTime CreatedAt);

public record AdjustStockRequest(Guid WarehouseId, Guid ProductId, int QuantityDelta, string? Note);
public record TransferStockRequest(Guid ProductId, Guid FromWarehouseId, Guid ToWarehouseId, int Quantity, string? Note);

public interface IInventoryService
{
    Task<PagedResult<InventoryRowDto>> ListAsync(InventoryQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<MovementDto>> MovementsAsync(Guid balanceId, int take = 50, CancellationToken ct = default);
    Task<IReadOnlyList<MovementDto>> RecentMovementsAsync(int take = 20, CancellationToken ct = default);
    Task<InventoryRowDto> AdjustAsync(AdjustStockRequest request, CancellationToken ct = default);
    Task TransferAsync(TransferStockRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<WarehouseDto>> WarehousesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<string>> CategoriesAsync(CancellationToken ct = default);
}

public record CustomerDto(
    Guid Id,
    string Code,
    string Name,
    string ContactName,
    string Email,
    string Phone,
    string City,
    string Segment,
    int PaymentTermsDays,
    bool IsActive,
    int OrderCount,
    decimal LifetimeValue,
    decimal Outstanding,
    DateTime CreatedAt);

public record CustomerUpsertRequest(
    string Name,
    string ContactName,
    string Email,
    string Phone,
    string City,
    string Segment,
    int PaymentTermsDays);

public class CustomerQuery : PageQuery
{
    public string? Segment { get; set; }
}

public interface ICustomerService
{
    Task<PagedResult<CustomerDto>> ListAsync(CustomerQuery query, CancellationToken ct = default);
    Task<CustomerDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<CustomerDto> CreateAsync(CustomerUpsertRequest request, CancellationToken ct = default);
    Task<CustomerDto> UpdateAsync(Guid id, CustomerUpsertRequest request, CancellationToken ct = default);
}

public record OrderLineDto(Guid ProductId, string Sku, string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal);
public record OrderLineRequest(Guid ProductId, int Quantity, decimal? UnitPrice);

public record SalesOrderDto(
    Guid Id,
    string Number,
    Guid CustomerId,
    string CustomerName,
    Guid WarehouseId,
    string WarehouseCode,
    string Status,
    DateTime OrderedAt,
    DateTime? ConfirmedAt,
    DateTime? DispatchedAt,
    string? Notes,
    decimal Total,
    int LineCount,
    Guid? InvoiceId,
    string? InvoiceNumber,
    IReadOnlyList<OrderLineDto> Lines);

public record CreateOrderRequest(Guid CustomerId, Guid WarehouseId, string? Notes, IReadOnlyList<OrderLineRequest> Lines);

public class OrderQuery : PageQuery
{
    public string? Status { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? WarehouseId { get; set; }
}

public record OrderStatusCount(string Status, int Count, decimal Value);

public interface ISalesOrderService
{
    Task<PagedResult<SalesOrderDto>> ListAsync(OrderQuery query, CancellationToken ct = default);
    Task<SalesOrderDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<SalesOrderDto> CreateAsync(CreateOrderRequest request, CancellationToken ct = default);
    Task<SalesOrderDto> ConfirmAsync(Guid id, CancellationToken ct = default);
    Task<SalesOrderDto> DispatchAsync(Guid id, CancellationToken ct = default);
    Task<SalesOrderDto> CancelAsync(Guid id, CancellationToken ct = default);
    Task<InvoiceDto> CreateInvoiceAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<OrderStatusCount>> PipelineAsync(CancellationToken ct = default);
}

public record InvoiceLineDto(string Sku, string Description, int Quantity, decimal UnitPrice, decimal LineTotal);

public record InvoiceDto(
    Guid Id,
    string Number,
    Guid CustomerId,
    string CustomerName,
    Guid? SalesOrderId,
    string? OrderNumber,
    string Status,
    DateTime IssuedAt,
    DateTime DueAt,
    DateTime? PaidAt,
    decimal Subtotal,
    decimal TaxRate,
    decimal Tax,
    decimal Total,
    bool Overdue,
    IReadOnlyList<InvoiceLineDto> Lines);

public class InvoiceQuery : PageQuery
{
    public string? Status { get; set; }
    public Guid? CustomerId { get; set; }
}

public interface IInvoiceService
{
    Task<PagedResult<InvoiceDto>> ListAsync(InvoiceQuery query, CancellationToken ct = default);
    Task<InvoiceDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<InvoiceDto> IssueAsync(Guid id, CancellationToken ct = default);
    Task<InvoiceDto> MarkPaidAsync(Guid id, CancellationToken ct = default);
    Task<InvoiceDto> VoidAsync(Guid id, CancellationToken ct = default);
}

public record PurchaseOrderDto(
    Guid Id,
    string Number,
    string Supplier,
    string WarehouseCode,
    string Status,
    DateTime OrderedAt,
    DateTime ExpectedAt,
    DateTime? ReceivedAt,
    int LineCount,
    decimal Total);

public interface IPurchaseOrderService
{
    Task<PagedResult<PurchaseOrderDto>> ListAsync(PageQuery query, string? status, CancellationToken ct = default);
    Task<PurchaseOrderDto> ReceiveAsync(Guid id, CancellationToken ct = default);
}

public record AuditDto(Guid Id, string Actor, string Action, string Entity, string EntityRef, string Detail, DateTime CreatedAt);

public interface IAuditService
{
    Task<PagedResult<AuditDto>> ListAsync(PageQuery query, string? entity, CancellationToken ct = default);
}

public record KpiDto(
    decimal RevenueThisMonth,
    decimal RevenueLastMonth,
    decimal RevenueChangePct,
    int OrdersThisMonth,
    int OrdersLastMonth,
    decimal OpenOrderValue,
    decimal OutstandingReceivables,
    decimal OverdueReceivables,
    decimal InventoryValue,
    int LowStockCount,
    int ActiveCustomers);

public record MonthlyPoint(string Month, decimal Revenue, int Orders);
public record WarehouseUtilisation(string Code, string Name, int OnHandUnits, int CapacityUnits, decimal Utilization, decimal StockValue);
public record LowStockAlert(Guid BalanceId, string Sku, string ProductName, string WarehouseCode, int Available, int ReorderPoint, int SuggestedReorder, string? Supplier);
public record TopProduct(string Sku, string Name, int UnitsSold, decimal Revenue, decimal Turnover);
public record CategoryShare(string Category, decimal StockValue, int Units);
public record ActivityItem(string Actor, string Action, string Entity, string EntityRef, string Detail, DateTime CreatedAt);

public record DashboardDto(
    KpiDto Kpis,
    IReadOnlyList<MonthlyPoint> Monthly,
    IReadOnlyList<WarehouseUtilisation> Warehouses,
    IReadOnlyList<LowStockAlert> LowStock,
    IReadOnlyList<TopProduct> TopProducts,
    IReadOnlyList<CategoryShare> Categories,
    IReadOnlyList<ActivityItem> Activity,
    IReadOnlyList<OrderStatusCount> Pipeline);

public interface IAnalyticsService
{
    Task<DashboardDto> DashboardAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TopProduct>> TurnoverAsync(int days = 90, CancellationToken ct = default);
}
