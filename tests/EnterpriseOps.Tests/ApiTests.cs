using EnterpriseOps.Application.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseOps.Tests;

public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"ops-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }
}

public class ApiTestBase : IClassFixture<ApiFactory>
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    protected readonly ApiFactory Factory;

    public ApiTestBase(ApiFactory factory) => Factory = factory;

    protected async Task<(HttpClient Client, AuthResponse Auth)> LoginAsync(string email, string password = DbSeeder.DemoPassword)
    {
        var client = Factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        res.EnsureSuccessStatusCode();
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    protected Task<(HttpClient Client, AuthResponse Auth)> AdminAsync() => LoginAsync("admin@meridian.example");

    protected async Task<T> ReadAsync<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }
}

public class AuthTests : ApiTestBase
{
    public AuthTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Login_returns_tokens_and_role()
    {
        var (_, auth) = await AdminAsync();
        Assert.False(string.IsNullOrEmpty(auth.AccessToken));
        Assert.False(string.IsNullOrEmpty(auth.RefreshToken));
        Assert.Equal("Admin", auth.User.Role);
        Assert.Equal("Meridian Industrial Supply", auth.User.TenantName);
    }

    [Fact]
    public async Task Login_with_wrong_password_is_rejected()
    {
        var client = Factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@meridian.example", password = "nope" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_token_and_old_one_stops_working()
    {
        var (client, auth) = await AdminAsync();
        var refreshed = await ReadAsync<AuthResponse>(await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = auth.RefreshToken }));
        Assert.NotEqual(auth.RefreshToken, refreshed.RefreshToken);

        var reuse = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = refreshed.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var afterLogout = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = refreshed.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_are_unauthorized()
    {
        var res = await Factory.CreateClient().GetAsync("/api/inventory");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}

public class RbacTests : ApiTestBase
{
    public RbacTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Warehouse_staff_cannot_create_orders_or_customers()
    {
        var (client, _) = await LoginAsync("warehouse@meridian.example");
        var order = await client.PostAsJsonAsync("/api/orders", new { customerId = Guid.NewGuid(), warehouseId = Guid.NewGuid(), lines = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.Forbidden, order.StatusCode);

        var customer = await client.PostAsJsonAsync("/api/customers", new { name = "X", paymentTermsDays = 30 });
        Assert.Equal(HttpStatusCode.Forbidden, customer.StatusCode);
    }

    [Fact]
    public async Task Warehouse_staff_can_adjust_stock_but_not_manage_modules()
    {
        var (client, _) = await LoginAsync("warehouse@meridian.example");
        var rows = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync("/api/inventory?pageSize=5&status=Healthy"));
        var row = rows.Items[0];

        var adjust = await client.PostAsJsonAsync("/api/inventory/adjust", new { warehouseId = row.WarehouseId, productId = row.ProductId, quantityDelta = 1, note = "test" });
        Assert.Equal(HttpStatusCode.OK, adjust.StatusCode);

        var modules = await client.GetAsync("/api/modules/webhooks");
        Assert.Equal(HttpStatusCode.Forbidden, modules.StatusCode);
    }

    [Fact]
    public async Task Ops_manager_cannot_void_invoices_or_open_modules()
    {
        var (client, _) = await LoginAsync("ops@meridian.example");
        var invoices = await ReadAsync<PagedResult<InvoiceDto>>(await client.GetAsync("/api/invoices?status=Issued&pageSize=1"));
        var res = await client.PostAsync($"/api/invoices/{invoices.Items[0].Id}/void", null);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/modules")).StatusCode);
    }

    [Fact]
    public async Task Admin_can_list_webhook_modules()
    {
        var (client, _) = await AdminAsync();
        var hooks = await ReadAsync<List<JsonElement>>(await client.GetAsync("/api/modules/webhooks"));
        Assert.Equal(3, hooks.Count);
    }

    [Fact]
    public async Task Tenant_only_sees_its_own_data()
    {
        var (meridian, _) = await AdminAsync();
        var (northgate, _) = await LoginAsync("admin@northgate.example");

        var m = await ReadAsync<PagedResult<InventoryRowDto>>(await meridian.GetAsync("/api/inventory?pageSize=200"));
        var n = await ReadAsync<PagedResult<InventoryRowDto>>(await northgate.GetAsync("/api/inventory?pageSize=200"));

        Assert.True(m.Total >= 120);
        Assert.Equal(1, n.Total);
        Assert.Equal("NG-BRKT-01", n.Items[0].Sku);
        Assert.DoesNotContain(m.Items, r => r.Sku.StartsWith("NG-"));
    }
}

public class InventoryTests : ApiTestBase
{
    public InventoryTests(ApiFactory factory) : base(factory) { }

    private async Task<(Guid TenantId, Guid WarehouseId, Guid ProductId, StockBalance Balance)> FreshSkuAsync(int onHand)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = await db.Tenants.FirstAsync(t => t.Slug == "meridian");
        var wh = await db.Warehouses.IgnoreQueryFilters().FirstAsync(w => w.TenantId == tenant.Id);
        var product = new Product { Id = Guid.NewGuid(), TenantId = tenant.Id, Sku = "TST-" + Guid.NewGuid().ToString("N")[..8], Name = "Test part", Category = "Test", UnitCost = 1, UnitPrice = 2, ReorderPoint = 5 };
        var balance = new StockBalance { Id = Guid.NewGuid(), TenantId = tenant.Id, WarehouseId = wh.Id, ProductId = product.Id, OnHand = onHand, UpdatedAt = DateTime.UtcNow };
        db.Products.Add(product);
        db.StockBalances.Add(balance);
        await db.SaveChangesAsync();
        return (tenant.Id, wh.Id, product.Id, balance);
    }

    [Fact]
    public async Task Concurrent_reservations_never_oversell()
    {
        var sku = await FreshSkuAsync(10);

        var tasks = Enumerable.Range(0, 25).Select(async _ =>
        {
            using var scope = Factory.Services.CreateScope();
            var ledger = scope.ServiceProvider.GetRequiredService<EnterpriseOps.Infrastructure.Services.StockLedger>();
            try
            {
                await ledger.ReserveAsync(sku.TenantId, sku.WarehouseId, sku.ProductId, 1, "CONC", "test");
                return true;
            }
            catch (EnterpriseOps.Application.Common.InsufficientStockException)
            {
                return false;
            }
        });

        var results = await Task.WhenAll(tasks);
        Assert.Equal(10, results.Count(r => r));

        using var check = Factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var balance = await db.StockBalances.IgnoreQueryFilters().AsNoTracking().FirstAsync(b => b.Id == sku.Balance.Id);
        Assert.Equal(10, balance.Reserved);
        Assert.Equal(10, balance.OnHand);
        Assert.Equal(0, balance.Available);
    }

    [Fact]
    public async Task Confirming_order_beyond_available_stock_is_rejected_and_leaves_no_partial_reservation()
    {
        var (client, _) = await AdminAsync();
        var sku = await FreshSkuAsync(3);
        var customers = await ReadAsync<PagedResult<CustomerDto>>(await client.GetAsync("/api/customers?pageSize=1"));
        var healthy = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync($"/api/inventory?warehouseId={sku.WarehouseId}&status=Healthy&pageSize=1"));

        var created = await ReadAsync<SalesOrderDto>(await client.PostAsJsonAsync("/api/orders", new
        {
            customerId = customers.Items[0].Id,
            warehouseId = sku.WarehouseId,
            lines = new object[]
            {
                new { productId = healthy.Items[0].ProductId, quantity = 1 },
                new { productId = sku.ProductId, quantity = 5 }
            }
        }));

        var confirm = await client.PostAsync($"/api/orders/{created.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var other = await db.StockBalances.IgnoreQueryFilters().AsNoTracking().FirstAsync(b => b.WarehouseId == sku.WarehouseId && b.ProductId == healthy.Items[0].ProductId);
        var test = await db.StockBalances.IgnoreQueryFilters().AsNoTracking().FirstAsync(b => b.Id == sku.Balance.Id);
        Assert.Equal(healthy.Items[0].Reserved, other.Reserved);
        Assert.Equal(0, test.Reserved);

        var order = await ReadAsync<SalesOrderDto>(await client.GetAsync($"/api/orders/{created.Id}"));
        Assert.Equal("Draft", order.Status);
    }

    [Fact]
    public async Task Adjustment_below_reserved_quantity_is_rejected()
    {
        var (client, _) = await AdminAsync();
        var sku = await FreshSkuAsync(4);
        var res = await client.PostAsJsonAsync("/api/inventory/adjust", new { warehouseId = sku.WarehouseId, productId = sku.ProductId, quantityDelta = -5 });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Inventory_supports_filtering_sorting_and_paging()
    {
        var (client, _) = await AdminAsync();
        var warehouses = await ReadAsync<List<WarehouseDto>>(await client.GetAsync("/api/inventory/warehouses"));
        Assert.Equal(3, warehouses.Count);

        var page1 = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync($"/api/inventory?warehouseId={warehouses[0].Id}&pageSize=10&page=1&sort=available"));
        var page2 = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync($"/api/inventory?warehouseId={warehouses[0].Id}&pageSize=10&page=2&sort=available"));
        Assert.Equal(10, page1.Items.Count);
        Assert.True(page1.Total >= 46);
        Assert.All(page1.Items, r => Assert.Equal(warehouses[0].Id, r.WarehouseId));
        Assert.True(page1.Items.Last().Available <= page2.Items.First().Available);
        Assert.Empty(page1.Items.Select(i => i.BalanceId).Intersect(page2.Items.Select(i => i.BalanceId)));

        var low = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync("/api/inventory?status=Low&pageSize=100"));
        Assert.NotEmpty(low.Items);
        Assert.All(low.Items, r => Assert.Equal("Low", r.Status));

        var search = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync("/api/inventory?search=bearing&pageSize=100"));
        Assert.NotEmpty(search.Items);
        Assert.All(search.Items, r => Assert.Contains("bearing", (r.Sku + r.ProductName).ToLower()));
    }

    [Fact]
    public async Task Movement_history_is_recorded_for_adjustments()
    {
        var (client, _) = await AdminAsync();
        var sku = await FreshSkuAsync(20);
        await ReadAsync<InventoryRowDto>(await client.PostAsJsonAsync("/api/inventory/adjust", new { warehouseId = sku.WarehouseId, productId = sku.ProductId, quantityDelta = -3, note = "damaged" }));
        var moves = await ReadAsync<List<MovementDto>>(await client.GetAsync($"/api/inventory/{sku.Balance.Id}/movements"));
        Assert.Single(moves);
        Assert.Equal("Adjustment", moves[0].Type);
        Assert.Equal(17, moves[0].OnHandAfter);
    }
}

public class OrderWorkflowTests : ApiTestBase
{
    public OrderWorkflowTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Order_moves_from_draft_to_invoice_and_paid()
    {
        var (client, _) = await AdminAsync();
        var customers = await ReadAsync<PagedResult<CustomerDto>>(await client.GetAsync("/api/customers?pageSize=1"));
        var stock = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync("/api/inventory?status=Healthy&pageSize=1&sort=available&desc=true"));
        var row = stock.Items[0];

        var order = await ReadAsync<SalesOrderDto>(await client.PostAsJsonAsync("/api/orders", new
        {
            customerId = customers.Items[0].Id,
            warehouseId = row.WarehouseId,
            notes = "workflow test",
            lines = new[] { new { productId = row.ProductId, quantity = 2 } }
        }));
        Assert.Equal("Draft", order.Status);

        var confirmed = await ReadAsync<SalesOrderDto>(await client.PostAsync($"/api/orders/{order.Id}/confirm", null));
        Assert.Equal("Confirmed", confirmed.Status);

        var afterReserve = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync($"/api/inventory?warehouseId={row.WarehouseId}&search={row.Sku}"));
        Assert.Equal(row.Reserved + 2, afterReserve.Items.Single(i => i.ProductId == row.ProductId).Reserved);

        var early = await client.PostAsync($"/api/orders/{order.Id}/invoice", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, early.StatusCode);

        var dispatched = await ReadAsync<SalesOrderDto>(await client.PostAsync($"/api/orders/{order.Id}/dispatch", null));
        Assert.Equal("Dispatched", dispatched.Status);

        var afterDispatch = (await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync($"/api/inventory?warehouseId={row.WarehouseId}&search={row.Sku}"))).Items.Single(i => i.ProductId == row.ProductId);
        Assert.Equal(row.OnHand - 2, afterDispatch.OnHand);
        Assert.Equal(row.Reserved, afterDispatch.Reserved);

        var invoice = await ReadAsync<InvoiceDto>(await client.PostAsync($"/api/orders/{order.Id}/invoice", null));
        Assert.Equal("Issued", invoice.Status);
        Assert.Equal(order.Total, invoice.Total);

        var invoiced = await ReadAsync<SalesOrderDto>(await client.GetAsync($"/api/orders/{order.Id}"));
        Assert.Equal("Invoiced", invoiced.Status);
        Assert.Equal(invoice.Number, invoiced.InvoiceNumber);

        var duplicate = await client.PostAsync($"/api/orders/{order.Id}/invoice", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.StatusCode);

        var paid = await ReadAsync<InvoiceDto>(await client.PostAsync($"/api/invoices/{invoice.Id}/pay", null));
        Assert.Equal("Paid", paid.Status);
        Assert.NotNull(paid.PaidAt);

        var audit = await ReadAsync<PagedResult<AuditDto>>(await client.GetAsync($"/api/audit?search={order.Number}&pageSize=20"));
        Assert.Contains(audit.Items, a => a.Action == "order.confirmed");
        Assert.Contains(audit.Items, a => a.Action == "order.dispatched");
        Assert.Contains(audit.Items, a => a.Action == "order.invoiced");
    }

    [Fact]
    public async Task Cancelling_confirmed_order_releases_reservation()
    {
        var (client, _) = await AdminAsync();
        var customers = await ReadAsync<PagedResult<CustomerDto>>(await client.GetAsync("/api/customers?pageSize=1"));
        var stock = await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync("/api/inventory?status=Healthy&pageSize=50&sort=available&desc=true"));
        var row = stock.Items[^1];

        var order = await ReadAsync<SalesOrderDto>(await client.PostAsJsonAsync("/api/orders", new
        {
            customerId = customers.Items[0].Id,
            warehouseId = row.WarehouseId,
            lines = new[] { new { productId = row.ProductId, quantity = 3 } }
        }));
        await ReadAsync<SalesOrderDto>(await client.PostAsync($"/api/orders/{order.Id}/confirm", null));
        var cancelled = await ReadAsync<SalesOrderDto>(await client.PostAsync($"/api/orders/{order.Id}/cancel", null));
        Assert.Equal("Cancelled", cancelled.Status);

        var after = (await ReadAsync<PagedResult<InventoryRowDto>>(await client.GetAsync($"/api/inventory?warehouseId={row.WarehouseId}&search={row.Sku}&pageSize=10"))).Items.Single(i => i.ProductId == row.ProductId);
        Assert.Equal(row.Reserved, after.Reserved);

        var again = await client.PostAsync($"/api/orders/{order.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
    }

    [Fact]
    public async Task Orders_can_be_filtered_by_status_and_sorted_by_total()
    {
        var (client, _) = await AdminAsync();
        var drafts = await ReadAsync<PagedResult<SalesOrderDto>>(await client.GetAsync("/api/orders?status=Draft&pageSize=100"));
        Assert.NotEmpty(drafts.Items);
        Assert.All(drafts.Items, o => Assert.Equal("Draft", o.Status));

        var sorted = await ReadAsync<PagedResult<SalesOrderDto>>(await client.GetAsync("/api/orders?sort=total&desc=true&pageSize=20"));
        var totals = sorted.Items.Select(o => o.Total).ToList();
        Assert.Equal(totals.OrderByDescending(t => t), totals);

        var pipeline = await ReadAsync<List<OrderStatusCount>>(await client.GetAsync("/api/orders/pipeline"));
        Assert.Equal(5, pipeline.Count);
    }
}

public class AnalyticsTests : ApiTestBase
{
    public AnalyticsTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Dashboard_aggregates_match_underlying_records()
    {
        var (client, _) = await AdminAsync();
        var dash = await ReadAsync<DashboardDto>(await client.GetAsync("/api/analytics/dashboard"));

        Assert.Equal(12, dash.Monthly.Count);
        Assert.Equal(3, dash.Warehouses.Count);
        Assert.NotEmpty(dash.LowStock);
        Assert.NotEmpty(dash.Activity);
        Assert.True(dash.Kpis.InventoryValue > 0);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = await db.Tenants.FirstAsync(t => t.Slug == "meridian");
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var invoices = await db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == tenant.Id).ToListAsync();
        var expectedRevenue = invoices
            .Where(i => (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.Paid) && i.IssuedAt >= monthStart)
            .Sum(i => i.Total);
        Assert.Equal(expectedRevenue, dash.Kpis.RevenueThisMonth);

        var expectedOutstanding = invoices.Where(i => i.Status == InvoiceStatus.Issued).Sum(i => i.Total);
        Assert.Equal(expectedOutstanding, dash.Kpis.OutstandingReceivables);

        var balances = await db.StockBalances.IgnoreQueryFilters().Include(b => b.Product).Where(b => b.TenantId == tenant.Id).ToListAsync();
        Assert.Equal(balances.Sum(b => b.OnHand * b.Product.UnitCost), dash.Kpis.InventoryValue);
        Assert.Equal(balances.Count(b => b.Available <= (b.ReorderPoint ?? b.Product.ReorderPoint)), dash.Kpis.LowStockCount);

        Assert.Equal(dash.Monthly.Sum(m => m.Revenue), invoices.Where(i => i.Status is InvoiceStatus.Issued or InvoiceStatus.Paid && i.IssuedAt >= monthStart.AddMonths(-11)).Sum(i => i.Total));
    }

    [Fact]
    public async Task Turnover_report_ranks_products_by_revenue()
    {
        var (client, _) = await AdminAsync();
        var top = await ReadAsync<List<TopProduct>>(await client.GetAsync("/api/analytics/turnover?days=365"));
        Assert.NotEmpty(top);
        Assert.Equal(top.OrderByDescending(t => t.Revenue).Select(t => t.Sku), top.Select(t => t.Sku));
        Assert.All(top, t => Assert.True(t.Turnover >= 0));
    }

    [Fact]
    public async Task Seed_contains_expected_demo_volume()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = await db.Tenants.FirstAsync(t => t.Slug == "meridian");
        Assert.True(await db.Products.IgnoreQueryFilters().CountAsync(p => p.TenantId == tenant.Id) >= 40);
        Assert.Equal(3, await db.Warehouses.IgnoreQueryFilters().CountAsync(w => w.TenantId == tenant.Id));
        Assert.True(await db.SalesOrders.IgnoreQueryFilters().CountAsync(o => o.TenantId == tenant.Id) > 100);
        Assert.True(await db.PurchaseOrders.IgnoreQueryFilters().CountAsync(o => o.TenantId == tenant.Id) >= 18);
    }
}
