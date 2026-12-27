using EnterpriseOps.Application.Common;
using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Domain.Events;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Services;

public class InvoiceService : IInvoiceService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IDomainEventPublisher _events;

    public InvoiceService(AppDbContext db, ICurrentUser user, IDomainEventPublisher events)
    {
        _db = db;
        _user = user;
        _events = events;
    }

    public async Task<PagedResult<InvoiceDto>> ListAsync(InvoiceQuery q, CancellationToken ct = default)
    {
        var query = _db.Invoices.AsNoTracking().Include(i => i.Customer).Include(i => i.SalesOrder).Include(i => i.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q.Status))
        {
            if (q.Status.Equals("Overdue", StringComparison.OrdinalIgnoreCase))
                query = query.Where(i => i.Status == InvoiceStatus.Issued && i.DueAt < DateTime.UtcNow);
            else if (Enum.TryParse<InvoiceStatus>(q.Status, true, out var st))
                query = query.Where(i => i.Status == st);
        }
        if (q.CustomerId.HasValue) query = query.Where(i => i.CustomerId == q.CustomerId);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(i => i.Number.ToLower().Contains(s) || i.Customer.Name.ToLower().Contains(s));
        }

        var invoices = await query.ToListAsync(ct);
        var skus = await SkuLookupAsync(invoices, ct);
        var dtos = invoices.Select(i => Map(i, skus)).ToList();

        IEnumerable<InvoiceDto> sorted = (q.Sort ?? "issued").ToLowerInvariant() switch
        {
            "number" => dtos.OrderBy(i => i.Number),
            "customer" => dtos.OrderBy(i => i.CustomerName),
            "total" => dtos.OrderBy(i => i.Total),
            "due" => dtos.OrderBy(i => i.DueAt),
            "status" => dtos.OrderBy(i => i.Status),
            _ => dtos.OrderBy(i => i.IssuedAt)
        };
        if (q.Desc || string.IsNullOrEmpty(q.Sort)) sorted = sorted.Reverse();

        var page = sorted.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList();
        return new PagedResult<InvoiceDto>(page, q.Page, q.PageSize, dtos.Count);
    }

    public async Task<InvoiceDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.Invoices.AsNoTracking().Include(i => i.Customer).Include(i => i.SalesOrder).Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Invoice not found.");
        return Map(invoice, await SkuLookupAsync(new List<Invoice> { invoice }, ct));
    }

    public Task<InvoiceDto> IssueAsync(Guid id, CancellationToken ct = default)
        => ChangeAsync(id, InvoiceStatus.Draft, InvoiceStatus.Issued, "issue", ct);

    public Task<InvoiceDto> MarkPaidAsync(Guid id, CancellationToken ct = default)
        => ChangeAsync(id, InvoiceStatus.Issued, InvoiceStatus.Paid, "mark as paid", ct);

    public async Task<InvoiceDto> VoidAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.Invoices.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Invoice not found.");
        if (invoice.Status is InvoiceStatus.Paid or InvoiceStatus.Void)
            throw new BusinessRuleException($"Cannot void {invoice.Number}: it is {invoice.Status}.");
        await SetStatusAsync(invoice, InvoiceStatus.Void, ct);
        return await GetAsync(id, ct);
    }

    private async Task<InvoiceDto> ChangeAsync(Guid id, InvoiceStatus expected, InvoiceStatus to, string action, CancellationToken ct)
    {
        var invoice = await _db.Invoices.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Invoice not found.");
        if (invoice.Status != expected)
            throw new BusinessRuleException($"Cannot {action} {invoice.Number}: it is {invoice.Status}, expected {expected}.");
        if (to == InvoiceStatus.Paid) invoice.PaidAt = DateTime.UtcNow;
        await SetStatusAsync(invoice, to, ct);
        return await GetAsync(id, ct);
    }

    private async Task SetStatusAsync(Invoice invoice, InvoiceStatus to, CancellationToken ct)
    {
        var from = invoice.Status;
        invoice.Status = to;
        await _db.SaveChangesAsync(ct);
        await _events.PublishAsync(new InvoiceStatusChangedEvent(invoice.TenantId, invoice.Id, invoice.Number, from.ToString(), to.ToString(), invoice.Total, _user.Name), ct);
    }

    private async Task<Dictionary<Guid, string>> SkuLookupAsync(List<Invoice> invoices, CancellationToken ct)
    {
        var ids = invoices.SelectMany(i => i.Lines).Select(l => l.ProductId).Distinct().ToList();
        return await _db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Sku, ct);
    }

    private static InvoiceDto Map(Invoice i, Dictionary<Guid, string> skus)
    {
        var overdue = i.Status == InvoiceStatus.Issued && i.DueAt < DateTime.UtcNow;
        return new InvoiceDto(i.Id, i.Number, i.CustomerId, i.Customer.Name, i.SalesOrderId, i.SalesOrder?.Number,
            i.Status.ToString(), i.IssuedAt, i.DueAt, i.PaidAt, i.Subtotal, i.TaxRate, i.Tax, i.Total, overdue,
            i.Lines.Select(l => new InvoiceLineDto(skus.GetValueOrDefault(l.ProductId, ""), l.Description, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());
    }
}

public class PurchaseOrderService : IPurchaseOrderService
{
    private readonly AppDbContext _db;
    private readonly StockLedger _ledger;
    private readonly ICurrentUser _user;

    public PurchaseOrderService(AppDbContext db, StockLedger ledger, ICurrentUser user)
    {
        _db = db;
        _ledger = ledger;
        _user = user;
    }

    public async Task<PagedResult<PurchaseOrderDto>> ListAsync(PageQuery q, string? status, CancellationToken ct = default)
    {
        var query = _db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).Include(p => p.Warehouse).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<PurchaseOrderStatus>(status, true, out var st))
            query = query.Where(p => p.Status == st);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(p => p.Number.ToLower().Contains(s) || p.Supplier.ToLower().Contains(s));
        }

        var pos = await query.OrderByDescending(p => p.OrderedAt).ToListAsync(ct);
        var page = pos.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).Select(Map).ToList();
        return new PagedResult<PurchaseOrderDto>(page, q.Page, q.PageSize, pos.Count);
    }

    public async Task<PurchaseOrderDto> ReceiveAsync(Guid id, CancellationToken ct = default)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Lines).Include(p => p.Warehouse).FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException("Purchase order not found.");
        if (po.Status != PurchaseOrderStatus.Ordered)
            throw new BusinessRuleException($"Cannot receive {po.Number}: it is {po.Status}.");

        foreach (var line in po.Lines)
            await _ledger.RestockAsync(po.TenantId, po.WarehouseId, line.ProductId, line.Quantity, po.Number, _user.Name, MovementType.Receipt, ct);

        po.Status = PurchaseOrderStatus.Received;
        po.ReceivedAt = DateTime.UtcNow;
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            TenantId = po.TenantId,
            Actor = _user.Name,
            Action = "purchase.received",
            Entity = "PurchaseOrder",
            EntityRef = po.Number,
            Detail = $"Received {po.Lines.Sum(l => l.Quantity)} units from {po.Supplier} into {po.Warehouse.Code}",
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        return Map(po);
    }

    private static PurchaseOrderDto Map(PurchaseOrder p) => new(p.Id, p.Number, p.Supplier, p.Warehouse.Code, p.Status.ToString(),
        p.OrderedAt, p.ExpectedAt, p.ReceivedAt, p.Lines.Count, p.Lines.Sum(l => l.Quantity * l.UnitCost));
}

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;

    public AuditService(AppDbContext db) => _db = db;

    public async Task<PagedResult<AuditDto>> ListAsync(PageQuery q, string? entity, CancellationToken ct = default)
    {
        var query = _db.AuditEntries.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entity)) query = query.Where(a => a.Entity == entity);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(a => a.Actor.ToLower().Contains(s) || a.EntityRef.ToLower().Contains(s) || a.Detail.ToLower().Contains(s));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.CreatedAt)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(a => new AuditDto(a.Id, a.Actor, a.Action, a.Entity, a.EntityRef, a.Detail, a.CreatedAt))
            .ToListAsync(ct);
        return new PagedResult<AuditDto>(items, q.Page, q.PageSize, total);
    }
}
