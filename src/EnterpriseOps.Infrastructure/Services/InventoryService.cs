using EnterpriseOps.Application.Common;
using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Services;

public static class StockStatus
{
    public static string Of(int available, int reorderPoint)
    {
        if (available <= 0) return "OutOfStock";
        if (available <= reorderPoint) return "Low";
        if (available <= reorderPoint * 1.5) return "Watch";
        return "Healthy";
    }
}

public class InventoryService : IInventoryService
{
    private readonly AppDbContext _db;
    private readonly StockLedger _ledger;
    private readonly ICurrentUser _user;

    public InventoryService(AppDbContext db, StockLedger ledger, ICurrentUser user)
    {
        _db = db;
        _ledger = ledger;
        _user = user;
    }

    public async Task<PagedResult<InventoryRowDto>> ListAsync(InventoryQuery q, CancellationToken ct = default)
    {
        var rows = _db.StockBalances.AsNoTracking().Include(b => b.Product).Include(b => b.Warehouse).AsQueryable();

        if (q.WarehouseId.HasValue) rows = rows.Where(b => b.WarehouseId == q.WarehouseId);
        if (!string.IsNullOrWhiteSpace(q.Category)) rows = rows.Where(b => b.Product.Category == q.Category);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            rows = rows.Where(b => b.Product.Sku.ToLower().Contains(s) || b.Product.Name.ToLower().Contains(s));
        }

        var list = (await rows.ToListAsync(ct)).Select(Map).ToList();

        if (!string.IsNullOrWhiteSpace(q.Status))
            list = list.Where(r => string.Equals(r.Status, q.Status, StringComparison.OrdinalIgnoreCase)).ToList();

        IEnumerable<InventoryRowDto> sorted = (q.Sort ?? "sku").ToLowerInvariant() switch
        {
            "name" => list.OrderBy(r => r.ProductName),
            "warehouse" => list.OrderBy(r => r.WarehouseCode).ThenBy(r => r.Sku),
            "available" => list.OrderBy(r => r.Available),
            "onhand" => list.OrderBy(r => r.OnHand),
            "value" => list.OrderBy(r => r.StockValue),
            "updated" => list.OrderBy(r => r.UpdatedAt),
            "category" => list.OrderBy(r => r.Category).ThenBy(r => r.Sku),
            _ => list.OrderBy(r => r.Sku).ThenBy(r => r.WarehouseCode)
        };
        if (q.Desc) sorted = sorted.Reverse();

        var total = list.Count;
        var page = sorted.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList();
        return new PagedResult<InventoryRowDto>(page, q.Page, q.PageSize, total);
    }

    public async Task<IReadOnlyList<MovementDto>> MovementsAsync(Guid balanceId, int take = 50, CancellationToken ct = default)
    {
        var balance = await _db.StockBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == balanceId, ct)
            ?? throw new NotFoundException("Stock record not found.");

        var moves = await _db.StockMovements.AsNoTracking()
            .Where(m => m.WarehouseId == balance.WarehouseId && m.ProductId == balance.ProductId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);
        return await MapMovementsAsync(moves, ct);
    }

    public async Task<IReadOnlyList<MovementDto>> RecentMovementsAsync(int take = 20, CancellationToken ct = default)
    {
        var moves = await _db.StockMovements.AsNoTracking()
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);
        return await MapMovementsAsync(moves, ct);
    }

    public async Task<InventoryRowDto> AdjustAsync(AdjustStockRequest r, CancellationToken ct = default)
    {
        await _ledger.AdjustAsync(_user.TenantId, r.WarehouseId, r.ProductId, r.QuantityDelta, r.Note, _user.Name, ct);

        var balance = await _db.StockBalances.Include(b => b.Product).FirstAsync(b => b.WarehouseId == r.WarehouseId && b.ProductId == r.ProductId, ct);
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            TenantId = _user.TenantId,
            Actor = _user.Name,
            Action = "stock.adjusted",
            Entity = "Stock",
            EntityRef = balance.Product.Sku,
            Detail = $"Adjusted by {r.QuantityDelta:+#;-#;0}" + (string.IsNullOrWhiteSpace(r.Note) ? "" : $" ({r.Note})"),
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        return await RowAsync(r.WarehouseId, r.ProductId, ct);
    }

    public async Task TransferAsync(TransferStockRequest r, CancellationToken ct = default)
    {
        await _ledger.TransferAsync(_user.TenantId, r.ProductId, r.FromWarehouseId, r.ToWarehouseId, r.Quantity, r.Note, _user.Name, ct);
    }

    public async Task<IReadOnlyList<WarehouseDto>> WarehousesAsync(CancellationToken ct = default)
    {
        var warehouses = await _db.Warehouses.AsNoTracking().OrderBy(w => w.Code).ToListAsync(ct);
        var totals = await _db.StockBalances.AsNoTracking()
            .GroupBy(b => b.WarehouseId)
            .Select(g => new { g.Key, Units = g.Sum(x => x.OnHand) })
            .ToListAsync(ct);

        return warehouses.Select(w =>
        {
            var units = totals.FirstOrDefault(t => t.Key == w.Id)?.Units ?? 0;
            var util = w.CapacityUnits == 0 ? 0 : Math.Round(units * 100m / w.CapacityUnits, 1);
            return new WarehouseDto(w.Id, w.Code, w.Name, w.City, w.CapacityUnits, units, util);
        }).ToList();
    }

    public async Task<IReadOnlyList<string>> CategoriesAsync(CancellationToken ct = default)
        => await _db.Products.AsNoTracking().Select(p => p.Category).Distinct().OrderBy(c => c).ToListAsync(ct);

    private async Task<InventoryRowDto> RowAsync(Guid warehouseId, Guid productId, CancellationToken ct)
    {
        var b = await _db.StockBalances.AsNoTracking().Include(x => x.Product).Include(x => x.Warehouse)
            .FirstAsync(x => x.WarehouseId == warehouseId && x.ProductId == productId, ct);
        return Map(b);
    }

    private static InventoryRowDto Map(StockBalance b)
    {
        var reorder = b.ReorderPoint ?? b.Product.ReorderPoint;
        return new InventoryRowDto(b.Id, b.ProductId, b.Product.Sku, b.Product.Name, b.Product.Category, b.Product.Unit,
            b.WarehouseId, b.Warehouse.Code, b.Warehouse.Name, b.OnHand, b.Reserved, b.Available, reorder,
            StockStatus.Of(b.Available, reorder), b.Product.UnitCost, b.Product.UnitPrice, b.OnHand * b.Product.UnitCost, b.UpdatedAt);
    }

    private async Task<IReadOnlyList<MovementDto>> MapMovementsAsync(List<StockMovement> moves, CancellationToken ct)
    {
        var whIds = moves.Select(m => m.WarehouseId).Distinct().ToList();
        var pIds = moves.Select(m => m.ProductId).Distinct().ToList();
        var whs = await _db.Warehouses.AsNoTracking().Where(w => whIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Code, ct);
        var skus = await _db.Products.AsNoTracking().Where(p => pIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Sku, ct);

        return moves.Select(m => new MovementDto(m.Id, m.Type.ToString(), m.Quantity, m.OnHandAfter, m.ReservedAfter,
            whs.GetValueOrDefault(m.WarehouseId, ""), skus.GetValueOrDefault(m.ProductId, ""),
            m.Reference, m.Note, m.Actor, m.CreatedAt)).ToList();
    }
}
