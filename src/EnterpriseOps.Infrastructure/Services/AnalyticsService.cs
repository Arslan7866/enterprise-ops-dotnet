using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Services;

public class AnalyticsService : IAnalyticsService
{
    private readonly AppDbContext _db;

    public AnalyticsService(AppDbContext db) => _db = db;

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var lastMonthStart = monthStart.AddMonths(-1);

        var orders = await _db.SalesOrders.AsNoTracking().Include(o => o.Lines).ThenInclude(l => l.Product)
            .Where(o => o.Status != SalesOrderStatus.Cancelled).ToListAsync(ct);
        var invoices = await _db.Invoices.AsNoTracking().Where(i => i.Status != InvoiceStatus.Void && i.Status != InvoiceStatus.Draft).ToListAsync(ct);
        var balances = await _db.StockBalances.AsNoTracking().Include(b => b.Product).Include(b => b.Warehouse).ToListAsync(ct);
        var warehouses = await _db.Warehouses.AsNoTracking().OrderBy(w => w.Code).ToListAsync(ct);

        // Revenue is recognised on issued and paid invoices.
        decimal RevenueBetween(DateTime from, DateTime to) => invoices.Where(i => i.IssuedAt >= from && i.IssuedAt < to).Sum(i => i.Total);

        var revThis = RevenueBetween(monthStart, monthStart.AddMonths(1));
        var revLast = RevenueBetween(lastMonthStart, monthStart);
        var change = revLast == 0 ? 0 : Math.Round((revThis - revLast) * 100m / revLast, 1);

        var lowStock = balances
            .Select(b => new { b, Reorder = b.ReorderPoint ?? b.Product.ReorderPoint })
            .Where(x => x.b.Available <= x.Reorder)
            .OrderBy(x => x.b.Available - x.Reorder)
            .ToList();

        var outstanding = invoices.Where(i => i.Status == InvoiceStatus.Issued).ToList();

        var kpis = new KpiDto(
            revThis,
            revLast,
            change,
            orders.Count(o => o.OrderedAt >= monthStart),
            orders.Count(o => o.OrderedAt >= lastMonthStart && o.OrderedAt < monthStart),
            orders.Where(o => o.Status is SalesOrderStatus.Draft or SalesOrderStatus.Confirmed).Sum(o => o.Total),
            outstanding.Sum(i => i.Total),
            outstanding.Where(i => i.DueAt < now).Sum(i => i.Total),
            balances.Sum(b => b.OnHand * b.Product.UnitCost),
            lowStock.Count,
            await _db.Customers.CountAsync(c => c.IsActive, ct));

        var monthly = new List<MonthlyPoint>();
        for (var i = 11; i >= 0; i--)
        {
            var start = monthStart.AddMonths(-i);
            var end = start.AddMonths(1);
            monthly.Add(new MonthlyPoint(start.ToString("MMM yy"), RevenueBetween(start, end), orders.Count(o => o.OrderedAt >= start && o.OrderedAt < end)));
        }

        var whUtil = warehouses.Select(w =>
        {
            var rows = balances.Where(b => b.WarehouseId == w.Id).ToList();
            var units = rows.Sum(b => b.OnHand);
            return new WarehouseUtilisation(w.Code, w.Name, units, w.CapacityUnits,
                w.CapacityUnits == 0 ? 0 : Math.Round(units * 100m / w.CapacityUnits, 1),
                rows.Sum(b => b.OnHand * b.Product.UnitCost));
        }).ToList();

        var alerts = lowStock.Take(8).Select(x => new LowStockAlert(x.b.Id, x.b.Product.Sku, x.b.Product.Name, x.b.Warehouse.Code,
            x.b.Available, x.Reorder, Math.Max(x.Reorder * 2 - x.b.Available, x.Reorder), x.b.Product.PreferredSupplier)).ToList();

        var top = await TurnoverCoreAsync(orders, balances, 90, ct);

        var categories = balances.GroupBy(b => b.Product.Category)
            .Select(g => new CategoryShare(g.Key, g.Sum(b => b.OnHand * b.Product.UnitCost), g.Sum(b => b.OnHand)))
            .OrderByDescending(c => c.StockValue)
            .ToList();

        var activity = await _db.AuditEntries.AsNoTracking().OrderByDescending(a => a.CreatedAt).Take(10)
            .Select(a => new ActivityItem(a.Actor, a.Action, a.Entity, a.EntityRef, a.Detail, a.CreatedAt))
            .ToListAsync(ct);

        var allOrders = await _db.SalesOrders.AsNoTracking().Include(o => o.Lines).ToListAsync(ct);
        var pipeline = Enum.GetValues<SalesOrderStatus>()
            .Select(s => new OrderStatusCount(s.ToString(), allOrders.Count(o => o.Status == s), allOrders.Where(o => o.Status == s).Sum(o => o.Total)))
            .ToList();

        return new DashboardDto(kpis, monthly, whUtil, alerts, top.Take(6).ToList(), categories, activity, pipeline);
    }

    public async Task<IReadOnlyList<TopProduct>> TurnoverAsync(int days = 90, CancellationToken ct = default)
    {
        var orders = await _db.SalesOrders.AsNoTracking().Include(o => o.Lines).ThenInclude(l => l.Product)
            .Where(o => o.Status != SalesOrderStatus.Cancelled).ToListAsync(ct);
        var balances = await _db.StockBalances.AsNoTracking().Include(b => b.Product).ToListAsync(ct);
        return await TurnoverCoreAsync(orders, balances, days, ct);
    }

    // Turnover = units dispatched in the window / average units on hand.
    private Task<List<TopProduct>> TurnoverCoreAsync(List<SalesOrder> orders, List<StockBalance> balances, int days, CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-days);
        var sold = orders
            .Where(o => o.Status is SalesOrderStatus.Dispatched or SalesOrderStatus.Invoiced && (o.DispatchedAt ?? o.OrderedAt) >= since)
            .SelectMany(o => o.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g =>
            {
                var product = g.First().Product;
                var units = g.Sum(l => l.Quantity);
                var onHand = balances.Where(b => b.ProductId == g.Key).Sum(b => b.OnHand);
                var avgStock = Math.Max(onHand + units / 2.0, 1);
                return new TopProduct(product.Sku, product.Name, units, g.Sum(l => l.Quantity * l.UnitPrice),
                    Math.Round((decimal)(units / avgStock), 2));
            })
            .OrderByDescending(p => p.Revenue)
            .ToList();
        return Task.FromResult(sold);
    }
}
