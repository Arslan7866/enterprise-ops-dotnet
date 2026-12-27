using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    private readonly ICurrentUser? _currentUser;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser? currentUser = null) : base(options)
    {
        _currentUser = currentUser;
    }

    // Null means no tenant filter (startup seeding, login lookup, background work).
    public Guid? TenantFilter => _currentUser is { IsAuthenticated: true } ? _currentUser.TenantId : null;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<LowStockAlertRecord> LowStockAlerts => Set<LowStockAlertRecord>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Name).HasMaxLength(120);
        });

        b.Entity<AppUser>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(160);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Warehouse>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<Product>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
            e.Property(x => x.UnitCost).HasPrecision(18, 2);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<StockBalance>(e =>
        {
            e.HasIndex(x => new { x.WarehouseId, x.ProductId }).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<StockMovement>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.WarehouseId, x.ProductId, x.CreatedAt });
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<Customer>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<SalesOrder>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Ignore(x => x.Total);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<SalesOrderLine>(e => e.Property(x => x.UnitPrice).HasPrecision(18, 2));

        b.Entity<PurchaseOrder>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<PurchaseOrderLine>(e => e.Property(x => x.UnitCost).HasPrecision(18, 2));

        b.Entity<Invoice>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.Tax).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.TaxRate).HasPrecision(6, 4);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<InvoiceLine>(e =>
        {
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });

        b.Entity<WebhookSubscription>(e => e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter));
        b.Entity<WebhookDelivery>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter);
        });
        b.Entity<LowStockAlertRecord>(e => e.HasQueryFilter(x => TenantFilter == null || x.TenantId == TenantFilter));
    }
}
