using EnterpriseOps.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseOps.Infrastructure.Persistence;

// Demo data for a fictional industrial distributor. Dates are relative to the day the database is created
// so the dashboard always shows a full trailing twelve months.
public static class DbSeeder
{
    public const string DemoPassword = "Demo123!";

    private record SkuSeed(string Sku, string Name, string Category, string Unit, decimal Cost, decimal Price, int Reorder, string Supplier);

    private static readonly SkuSeed[] Catalog =
    {
        new("BRG-6204-2RS", "Deep groove ball bearing 6204-2RS", "Bearings", "ea", 4.80m, 9.50m, 120, "SKF Distribution"),
        new("BRG-6205-2RS", "Deep groove ball bearing 6205-2RS", "Bearings", "ea", 5.40m, 10.80m, 120, "SKF Distribution"),
        new("BRG-6206-ZZ", "Deep groove ball bearing 6206-ZZ", "Bearings", "ea", 6.10m, 12.40m, 90, "SKF Distribution"),
        new("BRG-30205", "Tapered roller bearing 30205", "Bearings", "ea", 11.20m, 21.00m, 60, "Timken Supply"),
        new("BRG-NU206", "Cylindrical roller bearing NU206", "Bearings", "ea", 18.50m, 34.00m, 40, "Timken Supply"),
        new("BRG-UCP205", "Pillow block bearing unit UCP205", "Bearings", "ea", 14.00m, 27.50m, 50, "SKF Distribution"),
        new("VLV-BV-050", "Brass ball valve 1/2 in BSP", "Valves", "ea", 6.90m, 13.20m, 80, "Flowserve Parts"),
        new("VLV-BV-100", "Stainless ball valve 1 in BSP", "Valves", "ea", 18.40m, 35.00m, 50, "Flowserve Parts"),
        new("VLV-GV-080", "Cast iron gate valve 3 in", "Valves", "ea", 62.00m, 110.00m, 15, "Flowserve Parts"),
        new("VLV-CV-050", "Swing check valve 1/2 in", "Valves", "ea", 9.80m, 18.60m, 40, "Flowserve Parts"),
        new("VLV-SOL-024", "Solenoid valve 24V DC 1/4 in", "Valves", "ea", 22.00m, 41.00m, 35, "SMC Automation"),
        new("VLV-PRV-010", "Pressure relief valve 10 bar", "Valves", "ea", 31.50m, 58.00m, 20, "Flowserve Parts"),
        new("SEN-PT-100", "PT100 RTD temperature probe 150 mm", "Sensors", "ea", 17.00m, 32.00m, 40, "Endress Hauser"),
        new("SEN-PT-420", "Pressure transmitter 4-20 mA 0-16 bar", "Sensors", "ea", 78.00m, 142.00m, 20, "Endress Hauser"),
        new("SEN-PRX-M12", "Inductive proximity sensor M12 PNP", "Sensors", "ea", 12.50m, 24.00m, 60, "Sick Sensors"),
        new("SEN-PRX-M18", "Inductive proximity sensor M18 PNP", "Sensors", "ea", 14.80m, 28.00m, 60, "Sick Sensors"),
        new("SEN-PE-DIF", "Photoelectric sensor diffuse 300 mm", "Sensors", "ea", 26.00m, 49.00m, 30, "Sick Sensors"),
        new("SEN-FLW-MAG", "Magnetic flow meter DN50", "Sensors", "ea", 410.00m, 720.00m, 4, "Endress Hauser"),
        new("SEN-LVL-ULT", "Ultrasonic level sensor 0-5 m", "Sensors", "ea", 185.00m, 330.00m, 6, "Endress Hauser"),
        new("CBL-LIYCY-4", "LIYCY shielded control cable 4x0.75", "Cables", "m", 0.85m, 1.60m, 800, "Lapp Kabel"),
        new("CBL-LIYCY-8", "LIYCY shielded control cable 8x0.5", "Cables", "m", 1.30m, 2.40m, 600, "Lapp Kabel"),
        new("CBL-PROF-DP", "Profibus DP cable violet", "Cables", "m", 1.90m, 3.50m, 400, "Lapp Kabel"),
        new("CBL-ETH-CAT6", "Cat6 industrial Ethernet cable", "Cables", "m", 1.10m, 2.10m, 500, "Lapp Kabel"),
        new("CBL-M12-5P", "M12 5-pin sensor cable 5 m", "Cables", "ea", 7.20m, 14.00m, 70, "Lapp Kabel"),
        new("CBL-ENC-4C", "Encoder cable 4 core shielded", "Cables", "m", 2.20m, 4.10m, 300, "Lapp Kabel"),
        new("MTR-IE3-075", "IE3 induction motor 0.75 kW 4 pole", "Motors & Drives", "ea", 145.00m, 260.00m, 8, "WEG Motors"),
        new("MTR-IE3-150", "IE3 induction motor 1.5 kW 4 pole", "Motors & Drives", "ea", 198.00m, 350.00m, 8, "WEG Motors"),
        new("MTR-IE3-400", "IE3 induction motor 4 kW 4 pole", "Motors & Drives", "ea", 360.00m, 620.00m, 5, "WEG Motors"),
        new("DRV-VFD-150", "Variable frequency drive 1.5 kW", "Motors & Drives", "ea", 210.00m, 380.00m, 6, "Danfoss Drives"),
        new("DRV-VFD-400", "Variable frequency drive 4 kW", "Motors & Drives", "ea", 340.00m, 590.00m, 5, "Danfoss Drives"),
        new("DRV-SRV-750", "Servo drive 750 W with encoder feedback", "Motors & Drives", "ea", 520.00m, 890.00m, 3, "Danfoss Drives"),
        new("SEL-OR-N70", "NBR O-ring kit 70 shore, 382 pcs", "Seals & Gaskets", "kit", 18.00m, 34.00m, 25, "Trelleborg Seals"),
        new("SEL-OR-V75", "Viton O-ring kit 75 shore, 382 pcs", "Seals & Gaskets", "kit", 42.00m, 76.00m, 15, "Trelleborg Seals"),
        new("SEL-SHF-025", "Rotary shaft seal 25x40x7", "Seals & Gaskets", "ea", 1.60m, 3.20m, 150, "Trelleborg Seals"),
        new("SEL-SHF-035", "Rotary shaft seal 35x52x7", "Seals & Gaskets", "ea", 2.10m, 4.00m, 150, "Trelleborg Seals"),
        new("SEL-GSK-SW", "Spiral wound gasket DN50 PN16", "Seals & Gaskets", "ea", 4.40m, 8.50m, 60, "Trelleborg Seals"),
        new("SEL-PKG-GLD", "PTFE gland packing 10 mm, 5 m", "Seals & Gaskets", "roll", 24.00m, 45.00m, 12, "Trelleborg Seals"),
        new("FST-HX-M8", "Hex bolt M8x30 A2 stainless, box of 100", "Fasteners", "box", 9.50m, 17.00m, 40, "Bossard"),
        new("FST-HX-M10", "Hex bolt M10x40 A2 stainless, box of 100", "Fasteners", "box", 14.00m, 25.00m, 40, "Bossard"),
        new("FST-HX-M12", "Hex bolt M12x50 8.8 zinc, box of 50", "Fasteners", "box", 11.00m, 20.00m, 30, "Bossard"),
        new("FST-NY-M8", "Nyloc nut M8 A2, box of 200", "Fasteners", "box", 7.80m, 14.50m, 30, "Bossard"),
        new("FST-ANC-M12", "Wedge anchor M12x100 zinc, box of 25", "Fasteners", "box", 16.50m, 29.00m, 20, "Bossard"),
        new("PNM-CYL-032", "Pneumatic cylinder 32 mm bore 100 mm stroke", "Pneumatics", "ea", 38.00m, 69.00m, 15, "SMC Automation"),
        new("PNM-CYL-050", "Pneumatic cylinder 50 mm bore 200 mm stroke", "Pneumatics", "ea", 64.00m, 115.00m, 10, "SMC Automation"),
        new("PNM-FRL-014", "Filter regulator lubricator 1/4 in", "Pneumatics", "ea", 29.00m, 54.00m, 12, "SMC Automation"),
        new("PNM-TUB-008", "Polyurethane tube 8 mm blue, 100 m", "Pneumatics", "roll", 32.00m, 58.00m, 10, "SMC Automation")
    };

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.Tenants.AnyAsync(ct)) return;

        var rng = new Random(20261228);
        var now = DateTime.UtcNow;
        var hasher = new PasswordHasher<AppUser>();

        var tenant = new Tenant { Id = Guid.NewGuid(), Name = "Meridian Industrial Supply", Slug = "meridian", Currency = "USD", CreatedAt = now.AddYears(-2) };
        var other = new Tenant { Id = Guid.NewGuid(), Name = "Northgate Components", Slug = "northgate", Currency = "USD", CreatedAt = now.AddYears(-1) };
        db.Tenants.AddRange(tenant, other);

        AppUser User(Tenant t, string email, string name, UserRole role)
        {
            var u = new AppUser { Id = Guid.NewGuid(), TenantId = t.Id, Email = email, DisplayName = name, Role = role };
            u.PasswordHash = hasher.HashPassword(u, DemoPassword);
            return u;
        }

        var admin = User(tenant, "admin@meridian.example", "Hamza Siddiqui", UserRole.Admin);
        var ops = User(tenant, "ops@meridian.example", "Fatima Noor", UserRole.OpsManager);
        var whUser = User(tenant, "warehouse@meridian.example", "Bilal Ahmed", UserRole.WarehouseStaff);
        db.Users.AddRange(admin, ops, whUser, User(other, "admin@northgate.example", "Northgate Admin", UserRole.Admin));
        var staff = new[] { admin.DisplayName, ops.DisplayName, whUser.DisplayName };

        var warehouses = new[]
        {
            new Warehouse { Id = Guid.NewGuid(), TenantId = tenant.Id, Code = "KHI-01", Name = "Karachi Port DC", City = "Karachi", CapacityUnits = 26000 },
            new Warehouse { Id = Guid.NewGuid(), TenantId = tenant.Id, Code = "LHE-02", Name = "Lahore North Hub", City = "Lahore", CapacityUnits = 18000 },
            new Warehouse { Id = Guid.NewGuid(), TenantId = tenant.Id, Code = "ISB-03", Name = "Islamabad Regional", City = "Islamabad", CapacityUnits = 12000 }
        };
        db.Warehouses.AddRange(warehouses);

        var products = Catalog.Select(c => new Product
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Sku = c.Sku,
            Name = c.Name,
            Category = c.Category,
            Unit = c.Unit,
            UnitCost = c.Cost,
            UnitPrice = c.Price,
            ReorderPoint = c.Reorder,
            PreferredSupplier = c.Supplier
        }).ToList();
        db.Products.AddRange(products);

        // Stock: each SKU in each warehouse. A handful are pushed below reorder so alerts show up.
        var balances = new Dictionary<(Guid, Guid), StockBalance>();
        var lowPlan = new HashSet<(int p, int w)> { (2, 0), (8, 1), (13, 0), (19, 2), (27, 1), (33, 0), (36, 2), (42, 1), (44, 0), (6, 2), (24, 1) };
        var outPlan = new HashSet<(int p, int w)> { (29, 2), (15, 1) };
        for (var pi = 0; pi < products.Count; pi++)
        {
            var p = products[pi];
            for (var wi = 0; wi < warehouses.Length; wi++)
            {
                var baseQty = p.Unit == "m" ? rng.Next(900, 3200) : rng.Next(p.ReorderPoint * 2, p.ReorderPoint * 6 + 20);
                if (wi == 2) baseQty = (int)(baseQty * 0.6);
                if (lowPlan.Contains((pi, wi))) baseQty = rng.Next(Math.Max(1, p.ReorderPoint / 4), p.ReorderPoint + 1);
                if (outPlan.Contains((pi, wi))) baseQty = 0;

                var b = new StockBalance
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenant.Id,
                    WarehouseId = warehouses[wi].Id,
                    ProductId = p.Id,
                    OnHand = baseQty,
                    Reserved = 0,
                    UpdatedAt = now.AddDays(-rng.Next(0, 6)).AddHours(-rng.Next(0, 20))
                };
                balances[(warehouses[wi].Id, p.Id)] = b;
                db.StockBalances.Add(b);
            }
        }

        var customerSeed = new (string Name, string Contact, string City, string Segment, int Terms)[]
        {
            ("Crescent Textile Mills", "Imran Qureshi", "Faisalabad", "Textile", 30),
            ("Pak Suzuki Assembly Plant", "Naveed Anwar", "Karachi", "Automotive", 45),
            ("Lucky Cement Works", "Shahid Mehmood", "Karachi", "Cement", 30),
            ("Engro Polymer Plant", "Ayesha Rahman", "Karachi", "Chemicals", 60),
            ("Packages Converting", "Usman Tariq", "Lahore", "Packaging", 30),
            ("Descon Engineering", "Kamran Aslam", "Lahore", "EPC Contractor", 45),
            ("National Foods Factory", "Sana Iqbal", "Karachi", "Food & Beverage", 30),
            ("Attock Refinery Services", "Tariq Javed", "Rawalpindi", "Oil & Gas", 60),
            ("Fauji Fertilizer Maintenance", "Adnan Khalid", "Mirpur Mathelo", "Fertilizer", 45),
            ("Sapphire Finishing Mills", "Rabia Sheikh", "Lahore", "Textile", 30),
            ("Master Motor Works", "Faisal Latif", "Karachi", "Automotive", 15),
            ("Hino Bus Body Builders", "Junaid Akhtar", "Karachi", "Automotive", 30),
            ("Bestway Cement Depot", "Waqas Ahmed", "Islamabad", "Cement", 30),
            ("Shan Foods Processing", "Mariam Yousuf", "Karachi", "Food & Beverage", 30),
            ("Islamabad Pharma Packaging", "Omar Farooq", "Islamabad", "Pharma", 45),
            ("Karachi Shipyard Workshop", "Zahid Hussain", "Karachi", "Marine", 60)
        };

        var customers = customerSeed.Select((c, i) => new Customer
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Code = $"CUS-{1001 + i}",
            Name = c.Name,
            ContactName = c.Contact,
            Email = "procurement@" + c.Name.Split(' ')[0].ToLowerInvariant() + ".example",
            Phone = $"+92 3{rng.Next(0, 5)}{rng.Next(0, 10)} {rng.Next(1000000, 9999999)}",
            City = c.City,
            Segment = c.Segment,
            PaymentTermsDays = c.Terms,
            CreatedAt = now.AddDays(-rng.Next(200, 700))
        }).ToList();
        db.Customers.AddRange(customers);

        void Move(StockBalance b, MovementType type, int qty, string? reference, string actor, DateTime at, string? note = null)
        {
            db.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                WarehouseId = b.WarehouseId,
                ProductId = b.ProductId,
                Type = type,
                Quantity = qty,
                OnHandAfter = b.OnHand,
                ReservedAfter = b.Reserved,
                Reference = reference,
                Note = note,
                Actor = actor,
                CreatedAt = at
            });
        }

        void Audit(string actor, string action, string entity, string reference, string detail, DateTime at)
        {
            db.AuditEntries.Add(new AuditEntry
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                Actor = actor,
                Action = action,
                Entity = entity,
                EntityRef = reference,
                Detail = detail,
                CreatedAt = at
            });
        }

        // Opening stock receipts, roughly four months back.
        foreach (var b in balances.Values)
        {
            if (b.OnHand == 0) continue;
            Move(b, MovementType.Receipt, b.OnHand, "OPENING", "System", now.AddDays(-125).AddHours(rng.Next(0, 8)), "Opening balance");
        }

        var orderSeq = 1;
        var invoiceSeq = 1;
        var orders = new List<SalesOrder>();
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-11);

        for (var m = 0; m < 12; m++)
        {
            var monthStart = start.AddMonths(m);
            var isCurrent = m == 11;
            var daysInMonth = isCurrent ? Math.Max(1, now.Day) : DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
            var count = isCurrent ? rng.Next(16, 20) : rng.Next(11, 17) + m / 3;

            for (var k = 0; k < count; k++)
            {
                var orderedAt = monthStart.AddDays(rng.Next(0, daysInMonth)).AddHours(rng.Next(8, 18)).AddMinutes(rng.Next(0, 60));
                if (orderedAt > now.AddHours(-2)) orderedAt = now.AddHours(-rng.Next(3, 40));

                var customer = customers[rng.Next(customers.Count)];
                var wh = warehouses[rng.Next(warehouses.Length)];
                var order = new SalesOrder
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenant.Id,
                    Number = $"SO-{orderedAt.Year}-{orderSeq++:D4}",
                    CustomerId = customer.Id,
                    WarehouseId = wh.Id,
                    OrderedAt = orderedAt,
                    Customer = customer,
                    Warehouse = wh
                };

                var lineCount = rng.Next(1, 5);
                var picked = products.OrderBy(_ => rng.Next()).Take(lineCount);
                foreach (var p in picked)
                {
                    var qty = p.Unit == "m" ? rng.Next(2, 12) * 50 : rng.Next(2, 30);
                    order.Lines.Add(new SalesOrderLine { Id = Guid.NewGuid(), SalesOrderId = order.Id, ProductId = p.Id, Quantity = qty, UnitPrice = p.UnitPrice, Product = p });
                }

                // Older orders are mostly closed out; recent ones are still moving through the pipeline.
                var age = (now - orderedAt).TotalDays;
                var roll = rng.NextDouble();
                if (age > 25)
                    order.Status = roll < 0.93 ? SalesOrderStatus.Invoiced : SalesOrderStatus.Cancelled;
                else if (age > 10)
                    order.Status = roll < 0.55 ? SalesOrderStatus.Invoiced : roll < 0.85 ? SalesOrderStatus.Dispatched : roll < 0.95 ? SalesOrderStatus.Confirmed : SalesOrderStatus.Cancelled;
                else
                    order.Status = roll < 0.25 ? SalesOrderStatus.Draft : roll < 0.6 ? SalesOrderStatus.Confirmed : roll < 0.85 ? SalesOrderStatus.Dispatched : SalesOrderStatus.Invoiced;

                var actor = staff[rng.Next(staff.Length)];
                Audit(actor, "order.draft", "SalesOrder", order.Number, $"Draft order for {customer.Name}", orderedAt);

                if (order.Status is SalesOrderStatus.Confirmed or SalesOrderStatus.Dispatched or SalesOrderStatus.Invoiced)
                {
                    order.ConfirmedAt = orderedAt.AddHours(rng.Next(2, 30));
                    Audit(ops.DisplayName, "order.confirmed", "SalesOrder", order.Number, $"Draft -> Confirmed, total {order.Total:N2}", order.ConfirmedAt.Value);
                }

                if (order.Status == SalesOrderStatus.Confirmed)
                {
                    foreach (var l in order.Lines)
                    {
                        var b = balances[(wh.Id, l.ProductId)];
                        if (b.Available < l.Quantity) continue;
                        b.Reserved += l.Quantity;
                        Move(b, MovementType.Reserve, l.Quantity, order.Number, ops.DisplayName, order.ConfirmedAt!.Value);
                    }
                }

                if (order.Status is SalesOrderStatus.Dispatched or SalesOrderStatus.Invoiced)
                {
                    order.DispatchedAt = order.ConfirmedAt!.Value.AddDays(rng.Next(1, 4));
                    if (order.DispatchedAt > now) order.DispatchedAt = now.AddMinutes(-30);
                    Audit(whUser.DisplayName, "order.dispatched", "SalesOrder", order.Number, $"Confirmed -> Dispatched from {wh.Code}", order.DispatchedAt.Value);
                    foreach (var l in order.Lines)
                    {
                        var b = balances[(wh.Id, l.ProductId)];
                        Move(b, MovementType.Dispatch, -l.Quantity, order.Number, whUser.DisplayName, order.DispatchedAt.Value);
                    }
                }

                if (order.Status == SalesOrderStatus.Cancelled)
                    Audit(ops.DisplayName, "order.cancelled", "SalesOrder", order.Number, "Order cancelled by customer", orderedAt.AddDays(1));

                if (order.Status == SalesOrderStatus.Invoiced)
                {
                    var issued = order.DispatchedAt!.Value.AddDays(rng.Next(0, 3));
                    if (issued > now) issued = now.AddMinutes(-10);
                    var subtotal = order.Total;
                    var invoice = new Invoice
                    {
                        Id = Guid.NewGuid(),
                        TenantId = tenant.Id,
                        Number = $"INV-{issued.Year}-{invoiceSeq++:D4}",
                        CustomerId = customer.Id,
                        SalesOrderId = order.Id,
                        IssuedAt = issued,
                        DueAt = issued.AddDays(customer.PaymentTermsDays),
                        Subtotal = subtotal,
                        TaxRate = 0m,
                        Tax = 0m,
                        Total = subtotal
                    };
                    var paidRoll = rng.NextDouble();
                    if (invoice.DueAt < now.AddDays(-5) ? paidRoll < 0.85 : paidRoll < 0.45)
                    {
                        invoice.Status = InvoiceStatus.Paid;
                        invoice.PaidAt = issued.AddDays(rng.Next(5, Math.Max(6, customer.PaymentTermsDays + 8)));
                        if (invoice.PaidAt > now) invoice.PaidAt = now.AddHours(-rng.Next(1, 48));
                    }
                    else
                    {
                        invoice.Status = InvoiceStatus.Issued;
                    }

                    foreach (var l in order.Lines)
                    {
                        invoice.Lines.Add(new InvoiceLine
                        {
                            Id = Guid.NewGuid(),
                            InvoiceId = invoice.Id,
                            ProductId = l.ProductId,
                            Description = $"{l.Product.Sku} {l.Product.Name}",
                            Quantity = l.Quantity,
                            UnitPrice = l.UnitPrice,
                            LineTotal = l.Quantity * l.UnitPrice
                        });
                    }
                    db.Invoices.Add(invoice);
                    Audit(ops.DisplayName, "invoice.issued", "Invoice", invoice.Number, $"Issued for {order.Number}, total {invoice.Total:N2}", issued);
                    if (invoice.Status == InvoiceStatus.Paid)
                        Audit("Accounts", "invoice.paid", "Invoice", invoice.Number, $"Payment received from {customer.Name}", invoice.PaidAt!.Value);
                    Audit(ops.DisplayName, "order.invoiced", "SalesOrder", order.Number, $"Dispatched -> Invoiced", issued);
                }

                orders.Add(order);
                db.SalesOrders.Add(order);
            }
        }

        // A few draft invoices waiting for review.
        foreach (var order in orders.Where(o => o.Status == SalesOrderStatus.Dispatched).Take(2))
        {
            var subtotal = order.Total;
            var invoice = new Invoice
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                Number = $"INV-{now.Year}-{invoiceSeq++:D4}",
                CustomerId = order.CustomerId,
                SalesOrderId = order.Id,
                Status = InvoiceStatus.Draft,
                IssuedAt = now.AddHours(-rng.Next(2, 20)),
                DueAt = now.AddDays(order.Customer.PaymentTermsDays),
                Subtotal = subtotal,
                Total = subtotal
            };
            foreach (var l in order.Lines)
                invoice.Lines.Add(new InvoiceLine { Id = Guid.NewGuid(), InvoiceId = invoice.Id, ProductId = l.ProductId, Description = $"{l.Product.Sku} {l.Product.Name}", Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineTotal = l.Quantity * l.UnitPrice });
            db.Invoices.Add(invoice);
        }

        // Purchase orders: received history plus open ones on order.
        var suppliers = Catalog.Select(c => c.Supplier).Distinct().ToList();
        for (var i = 0; i < 18; i++)
        {
            var supplier = suppliers[i % suppliers.Count];
            var wh = warehouses[rng.Next(warehouses.Length)];
            var orderedAt = now.AddDays(-rng.Next(2, 110));
            var po = new PurchaseOrder
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                Number = $"PO-{orderedAt.Year}-{i + 1:D4}",
                Supplier = supplier,
                WarehouseId = wh.Id,
                OrderedAt = orderedAt,
                ExpectedAt = orderedAt.AddDays(rng.Next(7, 21))
            };
            po.Status = i >= 14 ? PurchaseOrderStatus.Ordered : i == 13 ? PurchaseOrderStatus.Draft : PurchaseOrderStatus.Received;
            if (po.Status == PurchaseOrderStatus.Received) po.ReceivedAt = po.ExpectedAt.AddDays(rng.Next(-2, 3)) > now ? now.AddDays(-1) : po.ExpectedAt.AddDays(rng.Next(-2, 3));

            foreach (var p in products.Where(p => p.PreferredSupplier == supplier).OrderBy(_ => rng.Next()).Take(rng.Next(2, 5)))
            {
                var qty = p.Unit == "m" ? rng.Next(5, 20) * 100 : rng.Next(20, 150);
                po.Lines.Add(new PurchaseOrderLine { Id = Guid.NewGuid(), PurchaseOrderId = po.Id, ProductId = p.Id, Quantity = qty, UnitCost = p.UnitCost });
                if (po.Status == PurchaseOrderStatus.Received)
                    Move(balances[(wh.Id, p.Id)], MovementType.Receipt, qty, po.Number, whUser.DisplayName, po.ReceivedAt!.Value);
            }
            db.PurchaseOrders.Add(po);
            if (po.Status == PurchaseOrderStatus.Received)
                Audit(whUser.DisplayName, "purchase.received", "PurchaseOrder", po.Number, $"Received goods from {supplier} into {wh.Code}", po.ReceivedAt!.Value);
        }

        // Cycle count adjustments over the last few weeks.
        for (var i = 0; i < 14; i++)
        {
            var b = balances.Values.ElementAt(rng.Next(balances.Count));
            var delta = rng.Next(-6, 7);
            if (delta == 0) delta = -2;
            var at = now.AddDays(-rng.Next(0, 21)).AddHours(-rng.Next(0, 10));
            Move(b, MovementType.Adjustment, delta, null, whUser.DisplayName, at, delta < 0 ? "Cycle count shortage" : "Cycle count surplus");
            Audit(whUser.DisplayName, "stock.adjusted", "Stock", products.First(p => p.Id == b.ProductId).Sku, $"Adjusted by {delta:+#;-#}", at);
        }

        // Module data: webhook subscriptions and a short delivery history.
        var subs = new[]
        {
            new WebhookSubscription { Id = Guid.NewGuid(), TenantId = tenant.Id, Name = "Accounting sync", TargetUrl = "https://hooks.accounting.example/meridian/invoices", Secret = "whsec_demo_accounting", Events = "invoice.status_changed", CreatedAt = now.AddDays(-60) },
            new WebhookSubscription { Id = Guid.NewGuid(), TenantId = tenant.Id, Name = "Reorder notifier", TargetUrl = "https://alerts.ops.example/low-stock", Secret = "whsec_demo_reorder", Events = "stock.low", CreatedAt = now.AddDays(-45) },
            new WebhookSubscription { Id = Guid.NewGuid(), TenantId = tenant.Id, Name = "Warehouse events log", TargetUrl = "https://logs.wms.example/events", Secret = "whsec_demo_wms", Events = "*", CreatedAt = now.AddDays(-30) }
        };
        db.WebhookSubscriptions.AddRange(subs);

        var recentAudit = db.ChangeTracker.Entries<AuditEntry>().Select(e => e.Entity).OrderByDescending(a => a.CreatedAt).Take(12).ToList();
        foreach (var a in recentAudit)
        {
            var sub = subs[rng.Next(subs.Length)];
            var evt = a.Entity switch { "Invoice" => "invoice.status_changed", "SalesOrder" => "order.status_changed", _ => "stock.changed" };
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                SubscriptionId = sub.Id,
                EventName = evt,
                Payload = $"{{\"type\":\"{evt}\",\"ref\":\"{a.EntityRef}\"}}",
                Status = "Simulated",
                ResponseCode = 200,
                Attempts = 1,
                CreatedAt = a.CreatedAt.AddSeconds(1),
                DeliveredAt = a.CreatedAt.AddSeconds(1)
            });
        }

        // Second tenant with a small data set, used to check tenant isolation.
        var ngWh = new Warehouse { Id = Guid.NewGuid(), TenantId = other.Id, Code = "NG-01", Name = "Northgate Main", City = "Lahore", CapacityUnits = 5000 };
        var ngProduct = new Product { Id = Guid.NewGuid(), TenantId = other.Id, Sku = "NG-BRKT-01", Name = "Mounting bracket 100 mm", Category = "Fabrication", UnitCost = 3.2m, UnitPrice = 6.5m, ReorderPoint = 40 };
        db.Warehouses.Add(ngWh);
        db.Products.Add(ngProduct);
        db.StockBalances.Add(new StockBalance { Id = Guid.NewGuid(), TenantId = other.Id, WarehouseId = ngWh.Id, ProductId = ngProduct.Id, OnHand = 320, UpdatedAt = now });
        db.Customers.Add(new Customer { Id = Guid.NewGuid(), TenantId = other.Id, Code = "CUS-1001", Name = "Northgate Sample Customer", ContactName = "Sample", City = "Lahore", Segment = "General", CreatedAt = now });

        await db.SaveChangesAsync(ct);
    }
}
