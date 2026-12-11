# SupplyFlow — System Report

> **Purpose:** future-reference document describing what the system is, how it is built, what is implemented from
> `Supply_Management_Plan.docx`, what was intentionally left out, and what remains as roadmap.
>
> **Version:** 1.0 · **Date:** 11 December 2026 · **Stack:** ASP.NET Core 10 · EF Core 10 · SQL Server 2022 · React 19

---

## 1. Executive summary

SupplyFlow is an open-source, multi-organization supply and asset management system for organizations with
several branches and management levels (head office → region → branch → department). It tracks:

- **Consumables** (paper, toner, safety gear) by quantity, using an append-only stock ledger.
- **Reusable assets** (laptops, projectors, machines) one by one, using check-out/return loans.
- **Barcodes/QR codes** for items, assets, people and locations.
- **Multi-level supply requests**: a branch asks the level above, the upper level approves (fully, partly, rejects or
  escalates), dispatches a shipment, and the branch confirms receipt by scanning.
- **In-app notifications and chat** (no email/SMS, so there is no sending cost).
- **Audit, reports and exports** for trust and visibility.

The system is a **modular monolith**: one deployable ASP.NET Core API plus a React web frontend, split into ten
strictly isolated modules that each own a database schema and a `DbContext`. It is designed so a module can later be
extracted into a service without rewriting its data model.

**Scope of this report:** the whole plan of `Supply_Management_Plan.docx` was applied, **except**:

1. **Cloud deployment** (Kubernetes/cloud hosting) — excluded on request.
2. **Mobile integration** (PWA install, phone camera scanning, offline mobile sync) — excluded on request.

Local Docker-based running remains fully supported (it is iteration 0 of the plan, not cloud deployment).

---

## 2. Architecture

### 2.1 Shape

```
Browser (React SPA)
   │  /api/*  (HttpOnly cookie JWT)
   ▼
SupplyFlow.Api (ASP.NET Core host)
   │  composition root: controllers, middleware, SignalR hub, jobs, outbox
   ▼
BuildingBlocks (Domain / Application / Infrastructure)
   ▲
10 isolated modules (one schema + one DbContext each)
   ▼
SQL Server 2022  (11 schemas: identity, org, catalog, barcode, stock, asset, loan,
                  request, notify, audit, platform)
```

### 2.2 Non-negotiable boundary rules

1. **One schema and one `DbContext` per module.** No cross-schema joins and no cross-schema foreign keys.
2. **External references are plain ids.** For example `ItemId` in Stock or `AssetId` in Loans are `bigint` columns,
   not FKs.
3. **Zero sibling references.** A module never references another module assembly. Verified by
   `ArchitectureAndSecurityTests`.
4. **Events for reactions.** Modules talk through integration events (`IModuleEventBus`) instead of direct calls.
5. **Notifications can never break business operations.** Event handlers are isolated and failures are logged only.
6. **Module feature flags.** Any module can be switched off in configuration (`Modules:Flags:<Name>:Enabled`).
7. **Frontend module independence.** Each feature folder owns its code and ESLint blocks sibling imports.

### 2.3 Project layout

| Project | Role |
|---|---|
| `BuildingBlocks.Domain` | Zero-dependency entities, roles, permission names, module ids |
| `BuildingBlocks.Application` | Contracts, tenant context, integration events, realtime/directory/audit abstractions |
| `BuildingBlocks.Infrastructure` | EF Core base context (schema, tenant filters, soft delete, audit capture), event bus, permission policies |
| `Modules.Identity` | Users, roles, unit roles, refresh tokens |
| `Modules.Organization` | Organizations, unit tree, locations |
| `Modules.Catalog` | Categories, units of measure, items, suppliers, external codes |
| `Modules.Barcode` | Barcode records, label batches, QR/Code128 rendering, label & ID-card PDFs |
| `Modules.Stock` | Balances, append-only ledger, goods receipts |
| `Modules.Assets` | Physical assets, maintenance logs, status history |
| `Modules.Loans` | Loans, reservations |
| `Modules.Requests` | Supply requests, approval decisions, shipments |
| `Modules.Notifications` | Notifications, preferences, conversations, messages, event handlers |
| `Modules.Audit` | Audit log, outbox messages |
| `SupplyFlow.Api` | Host: auth, middleware, controllers, SignalR hub, Hangfire jobs, outbox dispatcher, reports |
| `tests.UnitTests` | Architecture/boundary and RBAC invariants |
| `tests.IntegrationTests` | API security/health, barcode/PDF/report/outbox features, Testcontainers SQL Server check |

---

## 3. Modules and database design

### 3.1 Database conventions

- Primary key: `bigint Id`.
- Enums stored as text for readability.
- Every table has `CreatedAt`/`CreatedBy`; main tables additionally `UpdatedAt`/`IsDeleted` (soft delete).
- Tenant entities carry `OrganizationId`; EF Core global query filters isolate organizations automatically.
- Tables with concurrent edits (`StockBalances`, `Assets`) carry `RowVersion` for optimistic concurrency.
- SQL Server is the production provider; a SQLite provider (one file per module) is available for local
  development without Docker.
- Stock and loans are never silently edited: stock is an append-only ledger, loans keep their full history.

### 3.2 Module → schema → key tables

| Module | Schema | Key tables |
|---|---|---|
| Identity | `identity` | `AspNetUsers` (`AppUser`), `AspNetRoles`, `UserUnitRoles`, `RefreshTokens` |
| Organization | `org` | `Organizations`, `OrgUnits` (materialized `Path`), `Locations` |
| Catalog | `catalog` | `Categories`, `UnitsOfMeasure`, `Items`, `Suppliers`, `ItemExternalCodes` |
| Barcode | `barcode` | `Barcodes`, `LabelBatches` |
| Stock | `stock` | `StockBalances`, `StockMovements`, `GoodsReceipts`, `GoodsReceiptLines` |
| Assets | `asset` | `Assets`, `MaintenanceLogs`, `AssetStatusHistory` |
| Loans | `loan` | `Loans` (unique filtered index: one open loan per asset), `Reservations` |
| Requests | `request` | `SupplyRequests`, `SupplyRequestLines`, `RequestApprovals`, `Shipments`, `ShipmentLines` |
| Notifications | `notify` | `Notifications`, `NotificationPreferences`, `Conversations`, `ConversationMembers`, `Messages` |
| Audit | `audit` / `platform` | `AuditLogs`, `OutboxMessages` |

Each module has its own EF Core migrations and its own history table (`__EFMigrationsHistory_<schema>`).
The Identity context is based on ASP.NET Core Identity; the other nine module contexts share `ModuleDbContextBase`.

---

## 4. Functional behavior

### 4.1 Roles and access

| Role | Scope | Main abilities |
|---|---|---|
| Platform Admin | Whole installation | Create organizations, system administration, audit |
| Organization Admin | One organization | Unit tree, users, catalog, approvals, audit |
| Unit Manager | Own unit and below | Approve/escalate child requests, reports, audit |
| Store Keeper | Own store/branch | Stock in/out, check-out/in, dispatch/receive, labels |
| Staff | Self | Borrow, raise requests, own loans, notifications |

A role is granted at a unit (`UserUnitRoles`) and applies to that unit and all descendants. The tenant middleware
resolves `OrganizationId`, active unit, hierarchy scope (`OrgUnit.Path` prefix) and permissions on every request.

### 4.2 Check-out and return (Flow A)

1. The store keeper identifies the borrower (user id / scanned staff code via barcode lookup).
2. The asset id is scanned (barcode lookup maps code → `Asset` id).
3. The API checks the asset is `Available`, ensures there is no open loan, creates the loan with a due date, sets
   the asset to `CheckedOut` and writes status history.
4. The `LoanCheckedOut` event is written to the outbox; the dispatcher creates an in-app notification for the
   borrower and pushes it over SignalR.
5. On return, the loan closes, condition is recorded, and the asset becomes `Available` or `Maintenance` (if damaged).

### 4.3 Supply requests (Flow B)

Statuses: `Draft → Submitted → Approved | PartiallyApproved | Rejected | Escalated → Dispatched → Received → Closed`
(plus `Cancelled`). Escalation creates a new request linked by `ParentRequestId` to the next level up. Dispatch
deducts source stock (ledger `TransferOut`) and creates shipment lines; receipt adds stock at the destination
(`TransferIn`) and closes the request when all shipments are received. Every transition raises an event that
creates notifications, and a request chat thread is created automatically.

### 4.4 Notifications and chat

Integration events handled by the Notifications module:

| Event | Notification / action |
|---|---|
| `LoanCheckedOutEvent` | "Item checked out" to borrower |
| `LoanReturnedEvent` | "Item returned" to borrower |
| `LoanOverdueEvent` | "Item overdue" to borrower (nightly job) |
| `SupplyRequestSubmittedEvent` | "Approval needed" to unit approvers + creates request chat thread |
| `SupplyRequestDecidedEvent` | Decision notification to requester + adds approver to chat |
| `SupplyRequestDispatchedEvent` | "Supplies on the way" to requester |
| `SupplyRequestReceivedEvent` | "Supplies received" to requester |
| `LowStockDetectedEvent` | "Low stock" to store users (max once per user/item/day) |
| `ChatMessageSentEvent` | Live chat push to the conversation group |

Users can mute notification types through preferences (exact type or category prefix).
SignalR hub: `/hubs/notifications` (`notification` and `chatMessage` messages, per-user and per-conversation groups).
The React frontend currently refreshes by polling because the SignalR browser client is not part of the
pre-installed frontend dependencies; the hub is fully functional for any client.

### 4.5 Barcodes, labels and ID cards

- QR codes are rendered with **QRCoder** (SVG and PNG).
- Code128 is encoded with **ZXing.Net** and drawn as SVG.
- Uploaded PNG images can be decoded back to text (**ZXing.Net** + a small dependency-free PNG reader in the Barcode module).
- Label sheets and staff ID cards are PDFs generated with **QuestPDF** (Community license).
- Every generated label sheet is recorded in `LabelBatches`.

### 4.6 Reports and data exchange

| Endpoint group | Content | Formats |
|---|---|---|
| `GET /api/v1/reports/stock-by-branch` | Balances per unit/location/item | JSON, Excel, PDF |
| `GET /api/v1/reports/overdue-loans` | Late loans with days late | JSON, Excel, PDF |
| `GET /api/v1/reports/usage-by-department` | Consumables issued and assets loaned per unit (90 days, configurable) | JSON, Excel, PDF |
| `GET /api/v1/reports/summary` | Operational counters | JSON |
| `GET/POST /api/v1/reports/items/...` | Item Excel export and import | Excel |
| `GET/POST /api/v1/reports/opening-stock/...` | Opening stock Excel export and import | Excel |

Excel uses **ClosedXML**, PDF uses **QuestPDF**. Imports validate rows, resolve categories/units/locations, report
row-level errors, and keep the stock ledger consistent.

### 4.7 Background jobs (Hangfire)

| Job | Schedule (default) | Behavior |
|---|---|---|
| `overdue-loans` | `0 2 * * *` | Marks open loans past due as `Overdue` and notifies borrowers |
| `low-stock` | `30 2 * * *` | Compares available stock with item reorder levels and alerts the unit's users |

Storage is in-memory by default; Docker Compose configures durable SQL Server storage. The dashboard is exposed at
`/hangfire` whenever jobs are enabled, restricted to Platform/Organization admins.

### 4.8 Audit

Two complementary layers:

1. **Automatic row-level audit** (EF Core): every change made through the nine module contexts is captured
   (`Entity.Added/Modified/Deleted`, old/new JSON values, actor, organization, IP) and flushed by middleware into
   `audit.AuditLogs`. Sensitive fields (password hashes, security stamps, refresh token hashes, row versions) are
   excluded.
2. **Explicit business audit**: controllers write meaningful actions (`Loan.CheckedOut`, `SupplyRequest.Approved`,
   `Stock.Received`, login/logout) with the same writer.

Audit rows are append-only: no update or delete endpoint exists.

### 4.9 Reliability (outbox)

Business events are not dispatched inline. They are written to `platform.OutboxMessages` and delivered by a
background dispatcher (default poll 5 s). This means:

- A failing notification never fails the business transaction.
- Events survive an API restart and are retried until processed.

### 4.10 User experience for non-technical staff

- A larger base type scale (17 px root) makes content readable for inventory staff, not just developers.
- The dashboard combines metric cards with dependency-free SVG charts: stock composition (ready vs set aside),
  equipment status (ready/borrowed/repair), borrowing bars and a "needs attention" queue.
- The stock screen shows totals, a health donut (in stock / running low / out of stock) and one visual card per
  item group with a status badge and a ready-vs-set-aside bar.
- Internal numeric ids are replaced by item, store, asset and user names in the dashboard, notifications and
  lists; technical identifiers remain only where they are the business key (asset tags, barcode values, request
  numbers) or on the admin audit screen.
- Empty states, plain-language status labels and role-specific subtitles are used throughout.

---

## 5. Security

- **Authentication:** ASP.NET Core Identity + JWT (HMAC-SHA256) delivered in `HttpOnly`, `SameSite=Lax` cookies
  (`SupplyFlow.AccessToken`, `SupplyFlow.RefreshToken`). Refresh tokens are stored hashed (SHA-256) and rotated.
- **Authorization:** policy-based permissions (`[RequirePermission]`) with unit-scoped hierarchy; every endpoint is
  `[Authorize]` except health/system info and login.
- **Tenant isolation:** global query filters plus explicit unit-path scoping; cross-tenant headers are validated.
- **Rate limiting:** global fixed window (240 requests/min per user/IP) and a strict auth policy (20/min per IP).
- **Security headers:** `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`.
- **Concurrency:** `RowVersion` on stock balances and assets, unique filtered index on open loans, transactional
  stock operations.
- **Demo seed** runs only in Development or when `SUPPLYFLOW_ALLOW_DEMO_SEED=true`.

---

## 6. Technology status

| Plan technology | Status in this codebase |
|---|---|
| ASP.NET Core Web API | Used (.NET 10) |
| EF Core + migrations | Used (one `DbContext` per module) |
| PostgreSQL **or** SQL Server | SQL Server 2022 (the plan allows either); SQLite for zero-setup local development |
| Docker & Compose | Used (SQL Server + API + frontend + Redis) |
| Serilog | Used |
| Swagger / OpenAPI | Used (Swashbuckle) |
| GitHub Actions | Added (`.github/workflows/ci.yml`: backend build/test, frontend lint/typecheck/build) |
| ASP.NET Core Identity | Used |
| JWT + refresh tokens | Used (cookie transport) |
| Policy-based authorization | Used |
| FluentValidation | Not adopted; controllers validate with explicit guard clauses returning RFC 7807 `ProblemDetails` |
| Mapster / AutoMapper | Not adopted; DTOs are explicit records |
| MediatR (CQRS/events) | Not adopted; equivalent custom in-process event bus + outbox |
| QRCoder & ZXing.Net | Used (QR/Code128 rendering, PNG decoding via the in-repo PNG reader) |
| QuestPDF | Used (labels, ID cards, report PDFs) |
| React / Next.js PWA + camera scanning | React 19 + Vite web SPA used; PWA and camera scanning excluded (mobile integration) |
| NSwag / openapi-typescript | Not adopted; small handwritten typed client |
| SignalR | Used server-side (hub + Redis backplane option); frontend polls |
| Hangfire | Used (recurring jobs + dashboard) |
| ClosedXML | Used (Excel import/export) |
| xUnit / Moq / Testcontainers | xUnit + Testcontainers used; Moq not needed yet |
| Redis | Used when configured (dashboard cache + SignalR backplane) |
| Rate limiting, versioning, health checks | Rate limiting + health checks used; versioning is URL-based (`/api/v1`) |
| OpenTelemetry | Used (ASP.NET Core traces/metrics, OTLP exporter when configured) |
| Outbox pattern | Used (store + dispatcher) |
| RabbitMQ / MassTransit, YARP gateway, Keycloak SSO, Kubernetes | Not applied: iteration 10 is optional, and cloud deployment is excluded |

---

## 7. Running and building

### Docker (full stack)

```bash
cp .env.example .env
docker compose up --build -d
docker compose logs -f api
```

- UI: `http://localhost:3000`
- API: `http://localhost:5008` (health `/health`, Swagger `/swagger`, Hangfire `/hangfire`)
- SQL Server: `localhost,1433`; Redis: `localhost:6379`

### Local development

```bash
# prerequisites: .NET 10 SDK, dotnet-ef, Node 22, SQL Server or Docker
dotnet build SupplyFlow.sln
dotnet test SupplyFlow.sln
dotnet run --project src/SupplyFlow.Api

# without Docker/SQL Server: local SQLite development database
dotnet run --project src/SupplyFlow.Api --launch-profile http-sqlite

cd frontend
npm ci
npm run lint && npm run typecheck && npm run dev
```

### Configuration reference (`appsettings` / env)

| Key | Meaning | Default |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | SQL Server connection | required |
| `Database:Provider` | `SqlServer` or `Sqlite` (local development) | `SqlServer` |
| `Database:SqliteDirectory` | Folder for the per-module SQLite files | `App_Data` |
| `Jwt:SigningKey` | HMAC key (≥ 32 chars) | required |
| `Redis:ConnectionString` | Enables Redis cache + SignalR backplane | empty (memory) |
| `BackgroundJobs:Enabled` | Starts Hangfire | `true` |
| `BackgroundJobs:Storage` | `Memory` or `SqlServer` | `Memory` |
| `BackgroundJobs:OverdueLoansCron` / `LowStockCron` | Job schedules | nightly |
| `Outbox:DispatcherEnabled` / `PollSeconds` / `BatchSize` | Outbox delivery | `true` / 5 / 50 |
| `Modules:Flags:<Name>:Enabled` | Turns a module on/off | all on |
| `SUPPLYFLOW_SKIP_MIGRATE` | Skips startup migrations | `false` |
| `SUPPLYFLOW_ALLOW_DEMO_SEED` | Seeds demo data outside Development | `false` |

Demo accounts (Development only, password `SupplyFlow!2026`): `platform@supplyflow.local`,
`orgadmin@horizon.local`, `manager.bagmati@horizon.local`, `store.pokhara@horizon.local`, `staff.ktm@horizon.local`,
`admin@everest.local` (second tenant).

---

## 8. Verification status

| Check | Result |
|---|---|
| `dotnet build SupplyFlow.sln` | Succeeds, 0 errors |
| Unit tests (architecture, boundaries, RBAC) | 6 passed |
| Integration tests (API security/health, barcode, PDF, Excel/PDF export, outbox round-trip, event catalog, PNG round-trip, audit collector, Testcontainers) | 26 passed |
| Frontend `lint`, `typecheck`, `build` | Passed with Node 22 |
| SQLite development run | API started; login, dashboard, stock, reports (XLSX/PDF), barcode image/label PDF/decode, outbox dispatch, notifications and automatic audit verified end to end |
| Testcontainers SQL Server test | Runs with Docker and `SUPPLYFLOW_TESTCONTAINERS=1`; self-skips otherwise |
| Docker Compose run | Not run in this environment (no Docker); CI builds both images |

---

## 9. Known limitations and deliberate deviations

1. **No cloud deployment artifacts** (Kubernetes manifests, cloud hosting). Local Docker Compose only, by request.
2. **No mobile integration**: no PWA service worker/install, no phone camera scanning, no offline mode. Barcode input
   is manual or keyboard-wedge scanner; the web UI works in mobile browsers.
3. **Frontend realtime** uses polling; the SignalR hub and backplane are ready but the browser client package is not
   installed.
4. **Library choices**: the plan lists FluentValidation, Mapster and MediatR; the codebase uses equivalent explicit
   patterns instead (guard-clause validation, record DTOs, custom event bus) to avoid a broad rewrite.
5. **API versioning** is URL-based (`/api/v1`) rather than a versioning package.
6. **Identity context auditing** is explicit (login/user actions), not via the row-level interceptor, because the
   Identity context does not derive from `ModuleDbContextBase`.
7. **Module write logic lives in the API controllers** rather than in one service class per module as the plan
   suggests. Module isolation, one schema per module, append-only ledgers and boundary tests are still enforced;
   extracting module services is a refactoring item for the roadmap.
8. **Demo data is seeded deterministically in code** rather than with Bogus.
9. **QuestPDF** uses its Community license (free for open-source use). The image decoder is an
   in-repo PNG reader, so no extra imaging library license is required.
10. **Iteration 10** (service split, SSO, gateway, message broker) was not applied; the plan marks it optional and the
    system is intentionally a modular monolith.
11. The Testcontainers check self-skips when no container runtime is present, so a green run without Docker does not
    prove real SQL Server behavior. Run it on a Docker host for that.
12. Not every module has dedicated automated tests yet; architecture/RBAC, API surface, barcode/PDF, report export
    and outbox behavior are covered.
13. The SQLite development provider builds the schema from the EF model (`EnsureCreated`) instead of applying the
    SQL Server migrations, and `RowVersion` there is a plain concurrency token without database-generated values,
    so it is for local development only.

---

## 10. Suggested next steps (roadmap for future reference)

1. Add the SignalR browser client and replace polling with live updates.
2. Add FluentValidation/MediatR only if the team wants the libraries rather than the current patterns.
3. Introduce API-versioning conventions when a v2 is actually needed.
4. Choose one iteration-10 option if advanced engineering is desired (service split behind YARP + RabbitMQ, or OIDC SSO).
5. Add Kubernetes manifests only if cloud deployment is later required.
6. Expand Testcontainers coverage (concurrency, cross-tenant IDOR) on a Docker-capable CI agent.
7. Add end-to-end browser tests for the React app.
