using EnterpriseOps.Application.Common;
using EnterpriseOps.Application.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseOps.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth) => _auth = auth;

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) => Ok(await _auth.LoginAsync(request, ct));

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct) => Ok(await _auth.RefreshAsync(request.RefreshToken, ct));

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) => Ok(await _auth.MeAsync(ct));
}

[ApiController]
[Authorize]
[Route("api/inventory")]
public class InventoryController : ControllerBase
{
    private readonly IInventoryService _inventory;

    public InventoryController(IInventoryService inventory) => _inventory = inventory;

    [HttpGet]
    public async Task<ActionResult<PagedResult<InventoryRowDto>>> List([FromQuery] InventoryQuery query, CancellationToken ct) => Ok(await _inventory.ListAsync(query, ct));

    [HttpGet("{balanceId:guid}/movements")]
    public async Task<ActionResult<IReadOnlyList<MovementDto>>> Movements(Guid balanceId, [FromQuery] int take = 50, CancellationToken ct = default)
        => Ok(await _inventory.MovementsAsync(balanceId, take, ct));

    [HttpGet("movements/recent")]
    public async Task<ActionResult<IReadOnlyList<MovementDto>>> Recent([FromQuery] int take = 20, CancellationToken ct = default)
        => Ok(await _inventory.RecentMovementsAsync(take, ct));

    [HttpPost("adjust")]
    [Authorize(Roles = Roles.ManageStock)]
    public async Task<ActionResult<InventoryRowDto>> Adjust(AdjustStockRequest request, CancellationToken ct) => Ok(await _inventory.AdjustAsync(request, ct));

    [HttpPost("transfer")]
    [Authorize(Roles = Roles.ManageStock)]
    public async Task<IActionResult> Transfer(TransferStockRequest request, CancellationToken ct)
    {
        await _inventory.TransferAsync(request, ct);
        return NoContent();
    }

    [HttpGet("warehouses")]
    public async Task<ActionResult<IReadOnlyList<WarehouseDto>>> Warehouses(CancellationToken ct) => Ok(await _inventory.WarehousesAsync(ct));

    [HttpGet("categories")]
    public async Task<ActionResult<IReadOnlyList<string>>> Categories(CancellationToken ct) => Ok(await _inventory.CategoriesAsync(ct));
}

[ApiController]
[Authorize]
[Route("api/customers")]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _customers;

    public CustomersController(ICustomerService customers) => _customers = customers;

    [HttpGet]
    public async Task<ActionResult<PagedResult<CustomerDto>>> List([FromQuery] CustomerQuery query, CancellationToken ct) => Ok(await _customers.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CustomerDto>> Get(Guid id, CancellationToken ct) => Ok(await _customers.GetAsync(id, ct));

    [HttpPost]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<CustomerDto>> Create(CustomerUpsertRequest request, CancellationToken ct)
    {
        var created = await _customers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<CustomerDto>> Update(Guid id, CustomerUpsertRequest request, CancellationToken ct) => Ok(await _customers.UpdateAsync(id, request, ct));
}

public record CancelRequest(string? Reason);

[ApiController]
[Authorize]
[Route("api/orders")]
public class OrdersController : ControllerBase
{
    private readonly ISalesOrderService _orders;

    public OrdersController(ISalesOrderService orders) => _orders = orders;

    [HttpGet]
    public async Task<ActionResult<PagedResult<SalesOrderDto>>> List([FromQuery] OrderQuery query, CancellationToken ct) => Ok(await _orders.ListAsync(query, ct));

    [HttpGet("pipeline")]
    public async Task<ActionResult<IReadOnlyList<OrderStatusCount>>> Pipeline(CancellationToken ct) => Ok(await _orders.PipelineAsync(ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SalesOrderDto>> Get(Guid id, CancellationToken ct) => Ok(await _orders.GetAsync(id, ct));

    [HttpPost]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<SalesOrderDto>> Create(CreateOrderRequest request, CancellationToken ct)
    {
        var created = await _orders.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<SalesOrderDto>> Confirm(Guid id, CancellationToken ct) => Ok(await _orders.ConfirmAsync(id, ct));

    [HttpPost("{id:guid}/dispatch")]
    [Authorize(Roles = Roles.ManageStock)]
    public async Task<ActionResult<SalesOrderDto>> Dispatch(Guid id, CancellationToken ct) => Ok(await _orders.DispatchAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<SalesOrderDto>> Cancel(Guid id, CancellationToken ct) => Ok(await _orders.CancelAsync(id, ct));

    [HttpPost("{id:guid}/invoice")]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<InvoiceDto>> Invoice(Guid id, CancellationToken ct) => Ok(await _orders.CreateInvoiceAsync(id, ct));
}

[ApiController]
[Authorize]
[Route("api/invoices")]
public class InvoicesController : ControllerBase
{
    private readonly IInvoiceService _invoices;

    public InvoicesController(IInvoiceService invoices) => _invoices = invoices;

    [HttpGet]
    public async Task<ActionResult<PagedResult<InvoiceDto>>> List([FromQuery] InvoiceQuery query, CancellationToken ct) => Ok(await _invoices.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<InvoiceDto>> Get(Guid id, CancellationToken ct) => Ok(await _invoices.GetAsync(id, ct));

    [HttpPost("{id:guid}/issue")]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<InvoiceDto>> Issue(Guid id, CancellationToken ct) => Ok(await _invoices.IssueAsync(id, ct));

    [HttpPost("{id:guid}/pay")]
    [Authorize(Roles = Roles.ManageOrders)]
    public async Task<ActionResult<InvoiceDto>> Pay(Guid id, CancellationToken ct) => Ok(await _invoices.MarkPaidAsync(id, ct));

    [HttpPost("{id:guid}/void")]
    [Authorize(Roles = Roles.AdminOnly)]
    public async Task<ActionResult<InvoiceDto>> Void(Guid id, CancellationToken ct) => Ok(await _invoices.VoidAsync(id, ct));
}

[ApiController]
[Authorize]
[Route("api/purchase-orders")]
public class PurchaseOrdersController : ControllerBase
{
    private readonly IPurchaseOrderService _pos;

    public PurchaseOrdersController(IPurchaseOrderService pos) => _pos = pos;

    [HttpGet]
    public async Task<ActionResult<PagedResult<PurchaseOrderDto>>> List([FromQuery] PageQuery query, [FromQuery] string? status, CancellationToken ct)
        => Ok(await _pos.ListAsync(query, status, ct));

    [HttpPost("{id:guid}/receive")]
    [Authorize(Roles = Roles.ManageStock)]
    public async Task<ActionResult<PurchaseOrderDto>> Receive(Guid id, CancellationToken ct) => Ok(await _pos.ReceiveAsync(id, ct));
}

[ApiController]
[Authorize]
[Route("api/audit")]
public class AuditController : ControllerBase
{
    private readonly IAuditService _audit;

    public AuditController(IAuditService audit) => _audit = audit;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditDto>>> List([FromQuery] PageQuery query, [FromQuery] string? entity, CancellationToken ct)
        => Ok(await _audit.ListAsync(query, entity, ct));
}

[ApiController]
[Authorize]
[Route("api/analytics")]
public class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsService _analytics;

    public AnalyticsController(IAnalyticsService analytics) => _analytics = analytics;

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken ct) => Ok(await _analytics.DashboardAsync(ct));

    [HttpGet("turnover")]
    public async Task<ActionResult<IReadOnlyList<TopProduct>>> Turnover([FromQuery] int days = 90, CancellationToken ct = default)
        => Ok(await _analytics.TurnoverAsync(days, ct));
}
