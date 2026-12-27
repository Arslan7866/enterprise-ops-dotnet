using EnterpriseOps.Application.Common;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Domain.Events;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Services;

// All stock changes go through here so the balance row and the movement log stay in step.
// Writes are serialised with a semaphore inside the process; the Version concurrency token
// on StockBalance catches anything that slips past it (for example a second app instance).
public class StockLedger
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly AppDbContext _db;
    private readonly IDomainEventPublisher _events;

    public StockLedger(AppDbContext db, IDomainEventPublisher events)
    {
        _db = db;
        _events = events;
    }

    public Task ReserveAsync(Guid tenantId, Guid warehouseId, Guid productId, int qty, string? reference, string actor, CancellationToken ct = default)
        => MutateAsync(tenantId, warehouseId, productId, MovementType.Reserve, qty, reference, null, actor, b =>
        {
            if (qty <= 0) throw new BusinessRuleException("Reserve quantity must be greater than zero.");
            if (b.Available < qty) throw new InsufficientStockException(b.Product.Sku, qty, b.Available);
            b.Reserved += qty;
        }, ct);

    public Task ReleaseAsync(Guid tenantId, Guid warehouseId, Guid productId, int qty, string? reference, string actor, CancellationToken ct = default)
        => MutateAsync(tenantId, warehouseId, productId, MovementType.Release, qty, reference, null, actor, b =>
        {
            if (qty <= 0) throw new BusinessRuleException("Release quantity must be greater than zero.");
            b.Reserved = Math.Max(0, b.Reserved - qty);
        }, ct);

    public Task DispatchAsync(Guid tenantId, Guid warehouseId, Guid productId, int qty, string? reference, string actor, CancellationToken ct = default)
        => MutateAsync(tenantId, warehouseId, productId, MovementType.Dispatch, -qty, reference, null, actor, b =>
        {
            if (qty <= 0) throw new BusinessRuleException("Dispatch quantity must be greater than zero.");
            if (b.Reserved < qty) throw new BusinessRuleException($"{b.Product.Sku} has only {b.Reserved} reserved, cannot dispatch {qty}.");
            if (b.OnHand < qty) throw new InsufficientStockException(b.Product.Sku, qty, b.OnHand);
            b.Reserved -= qty;
            b.OnHand -= qty;
        }, ct);

    public Task RestockAsync(Guid tenantId, Guid warehouseId, Guid productId, int qty, string? reference, string actor, MovementType type = MovementType.Receipt, CancellationToken ct = default)
        => MutateAsync(tenantId, warehouseId, productId, type, qty, reference, null, actor, b =>
        {
            if (qty <= 0) throw new BusinessRuleException("Receipt quantity must be greater than zero.");
            b.OnHand += qty;
        }, ct);

    public Task AdjustAsync(Guid tenantId, Guid warehouseId, Guid productId, int delta, string? note, string actor, CancellationToken ct = default)
        => MutateAsync(tenantId, warehouseId, productId, MovementType.Adjustment, delta, null, note, actor, b =>
        {
            if (delta == 0) throw new BusinessRuleException("Adjustment cannot be zero.");
            var next = b.OnHand + delta;
            if (next < 0) throw new InsufficientStockException(b.Product.Sku, -delta, b.OnHand);
            if (next < b.Reserved) throw new BusinessRuleException($"Adjustment would leave {next} on hand but {b.Reserved} are reserved.");
            b.OnHand = next;
        }, ct);

    public async Task TransferAsync(Guid tenantId, Guid productId, Guid fromWarehouseId, Guid toWarehouseId, int qty, string? note, string actor, CancellationToken ct = default)
    {
        if (fromWarehouseId == toWarehouseId) throw new BusinessRuleException("Source and destination warehouse must be different.");
        if (qty <= 0) throw new BusinessRuleException("Transfer quantity must be greater than zero.");

        await Gate.WaitAsync(ct);
        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            var reference = "TRF-" + DateTime.UtcNow.ToString("yyMMddHHmmss");

            var from = await LoadAsync(tenantId, fromWarehouseId, productId, ct);
            if (from.Available < qty) throw new InsufficientStockException(from.Product.Sku, qty, from.Available);
            from.OnHand -= qty;
            Touch(from);
            Log(from, MovementType.TransferOut, -qty, reference, note, actor);

            var to = await LoadAsync(tenantId, toWarehouseId, productId, ct, createIfMissing: true);
            to.OnHand += qty;
            Touch(to);
            Log(to, MovementType.TransferIn, qty, reference, note, actor);

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            await PublishStockAsync(from, MovementType.TransferOut, -qty, actor, ct);
            await PublishStockAsync(to, MovementType.TransferIn, qty, actor, ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task MutateAsync(Guid tenantId, Guid warehouseId, Guid productId, MovementType type, int qty,
        string? reference, string? note, string actor, Action<StockBalance> apply, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                try
                {
                    var balance = await LoadAsync(tenantId, warehouseId, productId, ct, createIfMissing: type == MovementType.Receipt);
                    apply(balance);
                    Touch(balance);
                    Log(balance, type, qty, reference, note, actor);
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    await PublishStockAsync(balance, type, qty, actor, ct);
                    return;
                }
                catch (DbUpdateConcurrencyException) when (attempt < 3)
                {
                    await tx.RollbackAsync(ct);
                    foreach (var entry in _db.ChangeTracker.Entries().ToList()) entry.State = EntityState.Detached;
                }
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task PublishStockAsync(StockBalance b, MovementType type, int qty, string actor, CancellationToken ct)
    {
        var code = b.Warehouse?.Code ?? await _db.Warehouses.IgnoreQueryFilters()
            .Where(w => w.Id == b.WarehouseId).Select(w => w.Code).FirstAsync(ct);

        await _events.PublishAsync(new StockChangedEvent(b.TenantId, b.WarehouseId, b.ProductId, b.Product.Sku, code,
            type.ToString(), qty, b.OnHand, b.Reserved, actor), ct);

        var reorder = b.ReorderPoint ?? b.Product.ReorderPoint;
        var reducesStock = type is MovementType.Dispatch or MovementType.TransferOut || (type == MovementType.Adjustment && qty < 0);
        if (reducesStock && b.Available <= reorder)
        {
            await _events.PublishAsync(new LowStockDetectedEvent(b.TenantId, b.ProductId, b.Product.Sku, code, b.Available, reorder), ct);
        }
    }

    private async Task<StockBalance> LoadAsync(Guid tenantId, Guid warehouseId, Guid productId, CancellationToken ct, bool createIfMissing = false)
    {
        var balance = await _db.StockBalances.IgnoreQueryFilters()
            .Include(x => x.Product)
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.WarehouseId == warehouseId && x.ProductId == productId, ct);

        if (balance != null) return balance;

        var product = await _db.Products.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == productId && p.TenantId == tenantId, ct)
            ?? throw new NotFoundException("Product not found.");
        var warehouseExists = await _db.Warehouses.IgnoreQueryFilters().AnyAsync(w => w.Id == warehouseId && w.TenantId == tenantId, ct);
        if (!warehouseExists) throw new NotFoundException("Warehouse not found.");
        if (!createIfMissing) throw new NotFoundException($"{product.Sku} is not stocked in this warehouse.");

        balance = new StockBalance
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            WarehouseId = warehouseId,
            ProductId = productId,
            Product = product,
            UpdatedAt = DateTime.UtcNow
        };
        _db.StockBalances.Add(balance);
        return balance;
    }

    private static void Touch(StockBalance b)
    {
        b.Version++;
        b.UpdatedAt = DateTime.UtcNow;
    }

    private void Log(StockBalance b, MovementType type, int qty, string? reference, string? note, string actor)
    {
        _db.StockMovements.Add(new StockMovement
        {
            Id = Guid.NewGuid(),
            TenantId = b.TenantId,
            WarehouseId = b.WarehouseId,
            ProductId = b.ProductId,
            Type = type,
            Quantity = qty,
            OnHandAfter = b.OnHand,
            ReservedAfter = b.Reserved,
            Reference = reference,
            Note = note,
            Actor = actor,
            CreatedAt = DateTime.UtcNow
        });
    }
}
