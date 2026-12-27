# Enterprise Ops

Multi-tenant inventory, CRM and operations analytics for a distributor that runs more than one warehouse. The backend is ASP.NET Core 8 split into Clean Architecture layers, data sits in SQLite through EF Core, and the UI is React with TypeScript.

The demo tenant is a fictional industrial supplier, Meridian Industrial Supply, with three warehouses (Karachi, Lahore, Islamabad), 46 SKUs, 16 customers and about a year of orders, purchase orders, invoices and stock movements.

![Dashboard](docs/screenshots/dashboard.png)

## What it does

- Stock ledger per warehouse and SKU. Reservations, dispatches, receipts, adjustments and transfers each write a movement row with the balance after the change.
- Sales orders move Draft -> Confirmed -> Dispatched -> Invoiced. Confirming reserves stock, dispatching takes it off the shelf, and cancelling a confirmed order releases the reservation.
- Invoices are generated from dispatched orders and go Draft -> Issued -> Paid, or Void for admins.
- Dashboard with monthly revenue and order volume, warehouse utilisation, low stock reorder list, top products with turnover, and recent activity.
- Server-side search, sorting and paging on inventory, orders, invoices, customers and the audit log.
- JWT access tokens with rotating refresh tokens. Three roles: Admin, Ops Manager and Warehouse Staff.

![Inventory ledger](docs/screenshots/inventory-ledger.png)

## Stock concurrency

Every ledger write takes a process-wide semaphore and runs inside a transaction, so two requests cannot both reserve the last units. Each balance row also carries a version column that EF checks on save, and a conflicting write is retried. If an order has several lines and one of them does not have enough stock, the lines already reserved are released again and the order stays in Draft.

## Modules and domain events

Services publish domain events (`stock.changed`, `stock.low`, `order.status_changed`, `invoice.status_changed`) through `IDomainEventPublisher`. Handlers implement `IDomainEventHandler<T>` and are registered in `Program.cs`:

- `OrderAuditHandler` writes the audit trail for order and invoice transitions.
- `LowStockAlertHandler` opens an alert when available stock falls to the reorder point.
- `WebhookDispatchHandler` posts signed events (HMAC SHA256, `X-Ops-Signature` header) to the tenant's webhook subscriptions and logs each delivery.

A new module only needs a handler class and one `AddDomainEventHandler` line. A handler that throws is logged and does not undo the operation that raised the event. Webhook targets on `.example` hosts are logged as simulated deliveries so the demo does not call outside services.

![Orders and invoices](docs/screenshots/orders-crm.png)

## Project layout

```
src/
  EnterpriseOps.Domain          entities, enums, domain events
  EnterpriseOps.Application     service contracts, DTOs, exceptions
  EnterpriseOps.Infrastructure  EF Core context, migration, seeder, ledger, services, auth, modules
  EnterpriseOps.Api             controllers, JWT setup, error handling, Swagger
tests/
  EnterpriseOps.Tests           xUnit tests against the API with WebApplicationFactory
web/                            React, TypeScript, Vite, Tailwind
```

## Running locally

Requirements: .NET 8 SDK and Node 20 or newer.

```bash
dotnet run --project src/EnterpriseOps.Api
```

The API starts on http://localhost:5103 using the port in `launchSettings.json`. On first start it applies the migration and seeds the demo data. Swagger is at http://localhost:5103/swagger.

```bash
cd web
npm install
npm run dev
```

The Vite dev server runs on http://localhost:5173 and proxies `/api` to port 5103.

With Docker:

```bash
docker compose up --build
```

## Demo accounts

| Role | Email | Password |
| --- | --- | --- |
| Admin | admin@meridian.example | Demo123! |
| Ops Manager | ops@meridian.example | Demo123! |
| Warehouse Staff | warehouse@meridian.example | Demo123! |

The login page has a button for each role.

| Action | Admin | Ops Manager | Warehouse Staff |
| --- | --- | --- | --- |
| View inventory, orders, invoices, dashboard | yes | yes | yes |
| Adjust and transfer stock, dispatch orders, receive purchase orders | yes | yes | yes |
| Create, confirm and cancel orders, manage customers, issue invoices | yes | yes | no |
| Void invoices, manage modules and webhooks | yes | no | no |

## Tests

```bash
dotnet test
```

The tests cover login and refresh token rotation, role checks, tenant isolation, concurrent reservations against limited stock, rejection of orders that exceed available stock, the order to invoice flow, cancelling and releasing reservations, filtering and sorting, and the dashboard totals against the database.

## Configuration

| Key | Purpose |
| --- | --- |
| `ConnectionStrings:Default` | SQLite connection string |
| `Jwt:SigningKey` | HMAC key for access tokens, at least 32 characters. Change it outside development. |
| `Jwt:AccessTokenMinutes` | Access token lifetime, 30 by default |
| `Seed:Enabled` | Seed demo data when the database is empty |
