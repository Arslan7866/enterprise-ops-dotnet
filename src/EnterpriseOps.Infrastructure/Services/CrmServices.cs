using EnterpriseOps.Application.Common;
using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Domain.Events;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Services;

public class CustomerService : ICustomerService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _user;

    public CustomerService(AppDbContext db, ICurrentUser user)
    {
        _db = db;
        _user = user;
    }

    public async Task<PagedResult<CustomerDto>> ListAsync(CustomerQuery q, CancellationToken ct = default)
    {
        var query = _db.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q.Segment)) query = query.Where(c => c.Segment == q.Segment);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(c => c.Name.ToLower().Contains(s) || c.Code.ToLower().Contains(s)
                || c.ContactName.ToLower().Contains(s) || c.City.ToLower().Contains(s));
        }

        var customers = await query.ToListAsync(ct);
        var dtos = await BuildDtosAsync(customers, ct);

        IEnumerable<CustomerDto> sorted = (q.Sort ?? "name").ToLowerInvariant() switch
        {
            "code" => dtos.OrderBy(c => c.Code),
            "city" => dtos.OrderBy(c => c.City),
            "orders" => dtos.OrderBy(c => c.OrderCount),
            "value" => dtos.OrderBy(c => c.LifetimeValue),
            "outstanding" => dtos.OrderBy(c => c.Outstanding),
            "created" => dtos.OrderBy(c => c.CreatedAt),
            _ => dtos.OrderBy(c => c.Name)
        };
        if (q.Desc) sorted = sorted.Reverse();

        var page = sorted.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList();
        return new PagedResult<CustomerDto>(page, q.Page, q.PageSize, dtos.Count);
    }

    public async Task<CustomerDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Customer not found.");
        return (await BuildDtosAsync(new List<Customer> { c }, ct))[0];
    }

    public async Task<CustomerDto> CreateAsync(CustomerUpsertRequest r, CancellationToken ct = default)
    {
        Validate(r);
        var count = await _db.Customers.CountAsync(ct);
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            TenantId = _user.TenantId,
            Code = $"CUS-{count + 1001}",
            CreatedAt = DateTime.UtcNow
        };
        Apply(customer, r);
        _db.Customers.Add(customer);
        Audit("customer.created", customer.Code, $"Added {customer.Name}");
        await _db.SaveChangesAsync(ct);
        return await GetAsync(customer.Id, ct);
    }

    public async Task<CustomerDto> UpdateAsync(Guid id, CustomerUpsertRequest r, CancellationToken ct = default)
    {
        Validate(r);
        var customer = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Customer not found.");
        Apply(customer, r);
        Audit("customer.updated", customer.Code, $"Updated {customer.Name}");
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private static void Validate(CustomerUpsertRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw new BusinessRuleException("Customer name is required.");
        if (!string.IsNullOrWhiteSpace(r.Email) && !r.Email.Contains('@')) throw new BusinessRuleException("Email address is not valid.");
        if (r.PaymentTermsDays is < 0 or > 120) throw new BusinessRuleException("Payment terms must be between 0 and 120 days.");
    }

    private static void Apply(Customer c, CustomerUpsertRequest r)
    {
        c.Name = r.Name.Trim();
        c.ContactName = r.ContactName?.Trim() ?? "";
        c.Email = r.Email?.Trim() ?? "";
        c.Phone = r.Phone?.Trim() ?? "";
        c.City = r.City?.Trim() ?? "";
        c.Segment = string.IsNullOrWhiteSpace(r.Segment) ? "General" : r.Segment.Trim();
        c.PaymentTermsDays = r.PaymentTermsDays;
    }

    private void Audit(string action, string reference, string detail)
    {
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            TenantId = _user.TenantId,
            Actor = _user.Name,
            Action = action,
            Entity = "Customer",
            EntityRef = reference,
            Detail = detail,
            CreatedAt = DateTime.UtcNow
        });
    }

    private async Task<List<CustomerDto>> BuildDtosAsync(List<Customer> customers, CancellationToken ct)
    {
        var ids = customers.Select(c => c.Id).ToList();
        var orders = await _db.SalesOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => ids.Contains(o.CustomerId) && o.Status != SalesOrderStatus.Cancelled)
            .ToListAsync(ct);
        var invoices = await _db.Invoices.AsNoTracking()
            .Where(i => ids.Contains(i.CustomerId) && i.Status == InvoiceStatus.Issued)
            .ToListAsync(ct);

        return customers.Select(c =>
        {
            var co = orders.Where(o => o.CustomerId == c.Id).ToList();
            return new CustomerDto(c.Id, c.Code, c.Name, c.ContactName, c.Email, c.Phone, c.City, c.Segment,
                c.PaymentTermsDays, c.IsActive, co.Count, co.Sum(o => o.Total),
                invoices.Where(i => i.CustomerId == c.Id).Sum(i => i.Total), c.CreatedAt);
        }).ToList();
    }
}

public class SalesOrderService : ISalesOrderService
{
    private readonly AppDbContext _db;
    private readonly StockLedger _ledger;
    private readonly ICurrentUser _user;
    private readonly IDomainEventPublisher _events;

    public SalesOrderService(AppDbContext db, StockLedger ledger, ICurrentUser user, IDomainEventPublisher events)
    {
        _db = db;
        _ledger = ledger;
        _user = user;
        _events = events;
    }

    public async Task<PagedResult<SalesOrderDto>> ListAsync(OrderQuery q, CancellationToken ct = default)
    {
        var query = _db.SalesOrders.AsNoTracking().Include(o => o.Lines).ThenInclude(l => l.Product).Include(o => o.Customer).Include(o => o.Warehouse).AsQueryable();

        if (!string.IsNullOrWhiteSpace(q.Status) && Enum.TryParse<SalesOrderStatus>(q.Status, true, out var status))
            query = query.Where(o => o.Status == status);
        if (q.CustomerId.HasValue) query = query.Where(o => o.CustomerId == q.CustomerId);
        if (q.WarehouseId.HasValue) query = query.Where(o => o.WarehouseId == q.WarehouseId);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(o => o.Number.ToLower().Contains(s) || o.Customer.Name.ToLower().Contains(s));
        }

        var orders = await query.ToListAsync(ct);
        var invoices = await InvoiceLookupAsync(orders.Select(o => o.Id).ToList(), ct);
        var dtos = orders.Select(o => Map(o, invoices)).ToList();

        IEnumerable<SalesOrderDto> sorted = (q.Sort ?? "date").ToLowerInvariant() switch
        {
            "number" => dtos.OrderBy(o => o.Number),
            "customer" => dtos.OrderBy(o => o.CustomerName),
            "total" => dtos.OrderBy(o => o.Total),
            "status" => dtos.OrderBy(o => o.Status),
            _ => dtos.OrderBy(o => o.OrderedAt)
        };
        if (q.Desc || string.IsNullOrEmpty(q.Sort)) sorted = sorted.Reverse();

        var page = sorted.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList();
        return new PagedResult<SalesOrderDto>(page, q.Page, q.PageSize, dtos.Count);
    }

    public async Task<SalesOrderDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct, tracking: false);
        var invoices = await InvoiceLookupAsync(new List<Guid> { id }, ct);
        return Map(order, invoices);
    }

    public async Task<SalesOrderDto> CreateAsync(CreateOrderRequest r, CancellationToken ct = default)
    {
        if (r.Lines == null || r.Lines.Count == 0) throw new BusinessRuleException("An order needs at least one line.");
        if (r.Lines.Any(l => l.Quantity <= 0)) throw new BusinessRuleException("Line quantities must be greater than zero.");

        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == r.CustomerId, ct)
            ?? throw new NotFoundException("Customer not found.");
        if (!await _db.Warehouses.AnyAsync(w => w.Id == r.WarehouseId, ct)) throw new NotFoundException("Warehouse not found.");

        var productIds = r.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != productIds.Count) throw new NotFoundException("One or more products were not found.");

        var year = DateTime.UtcNow.Year;
        var count = await _db.SalesOrders.CountAsync(ct);

        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            TenantId = _user.TenantId,
            Number = $"SO-{year}-{count + 1:D4}",
            CustomerId = customer.Id,
            WarehouseId = r.WarehouseId,
            Status = SalesOrderStatus.Draft,
            OrderedAt = DateTime.UtcNow,
            Notes = r.Notes
        };
        foreach (var line in r.Lines)
        {
            order.Lines.Add(new SalesOrderLine
            {
                Id = Guid.NewGuid(),
                SalesOrderId = order.Id,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice ?? products[line.ProductId].UnitPrice
            });
        }

        _db.SalesOrders.Add(order);
        await _db.SaveChangesAsync(ct);
        await _events.PublishAsync(new OrderStatusChangedEvent(_user.TenantId, order.Id, order.Number, "New", "Draft", order.Lines.Sum(l => l.Quantity * l.UnitPrice), _user.Name), ct);
        return await GetAsync(order.Id, ct);
    }

    public async Task<SalesOrderDto> ConfirmAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        Require(order, SalesOrderStatus.Draft, "confirm");

        // Reserve every line; if one fails, put back what was already reserved.
        var reserved = new List<SalesOrderLine>();
        try
        {
            foreach (var line in order.Lines)
            {
                await _ledger.ReserveAsync(order.TenantId, order.WarehouseId, line.ProductId, line.Quantity, order.Number, _user.Name, ct);
                reserved.Add(line);
            }
        }
        catch
        {
            foreach (var line in reserved)
                await _ledger.ReleaseAsync(order.TenantId, order.WarehouseId, line.ProductId, line.Quantity, order.Number, _user.Name, ct);
            throw;
        }

        await TransitionAsync(order, SalesOrderStatus.Confirmed, ct);
        order.ConfirmedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<SalesOrderDto> DispatchAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        Require(order, SalesOrderStatus.Confirmed, "dispatch");

        foreach (var line in order.Lines)
            await _ledger.DispatchAsync(order.TenantId, order.WarehouseId, line.ProductId, line.Quantity, order.Number, _user.Name, ct);

        order.DispatchedAt = DateTime.UtcNow;
        await TransitionAsync(order, SalesOrderStatus.Dispatched, ct);
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<SalesOrderDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        if (order.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Confirmed))
            throw new BusinessRuleException($"A {order.Status} order cannot be cancelled.");

        if (order.Status == SalesOrderStatus.Confirmed)
        {
            foreach (var line in order.Lines)
                await _ledger.ReleaseAsync(order.TenantId, order.WarehouseId, line.ProductId, line.Quantity, order.Number, _user.Name, ct);
        }

        await TransitionAsync(order, SalesOrderStatus.Cancelled, ct);
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<InvoiceDto> CreateInvoiceAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        Require(order, SalesOrderStatus.Dispatched, "invoice");

        if (await _db.Invoices.AnyAsync(i => i.SalesOrderId == id && i.Status != InvoiceStatus.Void, ct))
            throw new BusinessRuleException($"{order.Number} already has an invoice.");

        var count = await _db.Invoices.CountAsync(ct);
        var subtotal = order.Lines.Sum(l => l.Quantity * l.UnitPrice);
        const decimal taxRate = 0.0m; // prices are quoted ex-tax for export customers; tax is set per tenant later
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            TenantId = order.TenantId,
            Number = $"INV-{DateTime.UtcNow.Year}-{count + 1:D4}",
            CustomerId = order.CustomerId,
            SalesOrderId = order.Id,
            Status = InvoiceStatus.Issued,
            IssuedAt = DateTime.UtcNow,
            DueAt = DateTime.UtcNow.AddDays(order.Customer.PaymentTermsDays),
            Subtotal = subtotal,
            TaxRate = taxRate,
            Tax = Math.Round(subtotal * taxRate, 2),
        };
        invoice.Total = invoice.Subtotal + invoice.Tax;
        foreach (var line in order.Lines)
        {
            invoice.Lines.Add(new InvoiceLine
            {
                Id = Guid.NewGuid(),
                InvoiceId = invoice.Id,
                ProductId = line.ProductId,
                Description = $"{line.Product.Sku} {line.Product.Name}",
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                LineTotal = line.Quantity * line.UnitPrice
            });
        }

        _db.Invoices.Add(invoice);
        await TransitionAsync(order, SalesOrderStatus.Invoiced, ct);
        await _db.SaveChangesAsync(ct);
        await _events.PublishAsync(new InvoiceStatusChangedEvent(order.TenantId, invoice.Id, invoice.Number, "New", "Issued", invoice.Total, _user.Name), ct);

        return await new InvoiceService(_db, _user, _events).GetAsync(invoice.Id, ct);
    }

    public async Task<IReadOnlyList<OrderStatusCount>> PipelineAsync(CancellationToken ct = default)
    {
        var orders = await _db.SalesOrders.AsNoTracking().Include(o => o.Lines).ToListAsync(ct);
        return Enum.GetValues<SalesOrderStatus>()
            .Select(s => new OrderStatusCount(s.ToString(), orders.Count(o => o.Status == s), orders.Where(o => o.Status == s).Sum(o => o.Total)))
            .ToList();
    }

    private async Task TransitionAsync(SalesOrder order, SalesOrderStatus to, CancellationToken ct)
    {
        var from = order.Status;
        order.Status = to;
        await _db.SaveChangesAsync(ct);
        await _events.PublishAsync(new OrderStatusChangedEvent(order.TenantId, order.Id, order.Number, from.ToString(), to.ToString(), order.Total, _user.Name), ct);
    }

    private static void Require(SalesOrder order, SalesOrderStatus expected, string action)
    {
        if (order.Status != expected)
            throw new BusinessRuleException($"Cannot {action} {order.Number}: it is {order.Status}, expected {expected}.");
    }

    private async Task<SalesOrder> LoadAsync(Guid id, CancellationToken ct, bool tracking = true)
    {
        var q = _db.SalesOrders.Include(o => o.Lines).ThenInclude(l => l.Product).Include(o => o.Customer).Include(o => o.Warehouse).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(o => o.Id == id, ct) ?? throw new NotFoundException("Order not found.");
    }

    private async Task<Dictionary<Guid, (Guid Id, string Number)>> InvoiceLookupAsync(List<Guid> orderIds, CancellationToken ct)
    {
        var list = await _db.Invoices.AsNoTracking()
            .Where(i => i.SalesOrderId != null && orderIds.Contains(i.SalesOrderId.Value) && i.Status != InvoiceStatus.Void)
            .Select(i => new { OrderId = i.SalesOrderId!.Value, i.Id, i.Number })
            .ToListAsync(ct);
        return list.GroupBy(x => x.OrderId).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Number));
    }

    private static SalesOrderDto Map(SalesOrder o, Dictionary<Guid, (Guid Id, string Number)> invoices)
    {
        (Guid Id, string Number)? inv = invoices.TryGetValue(o.Id, out var found) ? found : null;
        return new SalesOrderDto(o.Id, o.Number, o.CustomerId, o.Customer.Name, o.WarehouseId, o.Warehouse.Code,
            o.Status.ToString(), o.OrderedAt, o.ConfirmedAt, o.DispatchedAt, o.Notes, o.Total, o.Lines.Count,
            inv?.Id, inv?.Number,
            o.Lines.Select(l => new OrderLineDto(l.ProductId, l.Product?.Sku ?? "", l.Product?.Name ?? "", l.Quantity, l.UnitPrice, l.Quantity * l.UnitPrice)).ToList());
    }
}
