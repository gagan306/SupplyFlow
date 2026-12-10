# SupplyFlow — Multi-Branch Supply & Asset Management System

> **Blueprint source:** `Supply_Management_Plan.docx` (Version 1.0, 10 December 2026)  
> **Stack:** ASP.NET Core 10 Web API • EF Core 10 • SQL Server 2022 • React 19 + TypeScript + Vite + Tailwind CSS v4 • 

SupplyFlow is an open-source, multi-organization, hierarchical multi-branch supply and reusable asset management platform. It separates **quantity-tracked consumables** (paper, toner, safety gear via an append-only ledger) from **individually tracked reusable assets** (laptops, projectors, scanners via check-out/return loans and barcode/QR lookup), and connects branches to parent units via multi-level supply requests and in-app notifications.

---

## 1. Architecture & Dependency Rules

### Clean Architecture + 10-Module Modular Monolith (Low Coupling)
```text
supplyManagement/
  docker-compose.yml                              # Full-stack runner (sqlserver + api + frontend)
  .env.example                                    # Sample environment variables (no secrets committed)
  deploy/Dockerfiles/
    Api.Dockerfile                                # Multi-stage .NET 10 API image
    Frontend.Dockerfile                           # Node 22 build + Nginx 1.27 SPA/reverse-proxy image
  src/
    BuildingBlocks/
      SupplyFlow.BuildingBlocks.Domain/           # ZERO NuGet/framework deps: entities, roles, permissions, module IDs
      SupplyFlow.BuildingBlocks.Application/      # References Domain ONLY: ITenantContext, overview contracts, event bus interface
      SupplyFlow.BuildingBlocks.Infrastructure/   # EF Core base DbContext (auto schema, tenant filters, soft-delete), permission policies
    Modules/                                      # 10 isolated modules — ZERO cross-module references or cross-schema FKs
      SupplyFlow.Modules.Identity/                # schema: identity
      SupplyFlow.Modules.Organization/            # schema: org
      SupplyFlow.Modules.Catalog/                 # schema: catalog
      SupplyFlow.Modules.Barcode/                 # schema: barcode
      SupplyFlow.Modules.Stock/                   # schema: stock
      SupplyFlow.Modules.Assets/                  # schema: asset
      SupplyFlow.Modules.Loans/                   # schema: loan
      SupplyFlow.Modules.Requests/                # schema: request
      SupplyFlow.Modules.Notifications/           # schema: notify
      SupplyFlow.Modules.Audit/                   # schemas: audit, platform
    SupplyFlow.Api/                               # Thin host: JWT/Cookie auth, TenantContextMiddleware, Swagger, controllers, seeding
  frontend/
    src/
      shared/                                     # HttpClient, AuthContext, module manifest types, reusable UI primitives
      app/                                        # AppShell, lazy module registry, route guards
      modules/                                    # 11 strictly independent feature folders (ESLint blocks cross-module imports)
        auth/ dashboard/ organization/ catalog/ barcode/ stock/ assets/ loans/ requests/ notifications/ audit/
  tests/
    SupplyFlow.UnitTests/                         # Clean-architecture dependency tests & RBAC invariant tests
    SupplyFlow.IntegrationTests/                  # Health, module flags & unauthenticated 401 security tests
```

### Non-Negotiable Boundary Rules
1. **One Schema & One `DbContext` per Module:** Modules never join across schemas and never have foreign keys across schemas (external references like `ItemId`, `LocationId`, `AssetId`, `BorrowerUserId` are plain `bigint` columns).
2. **Zero Sibling References:** Verified by automated unit tests (`ArchitectureAndSecurityTests`).
3. **Frontend Module Independence:** Each folder under `frontend/src/modules/*` owns its own types, queries, and UI, is code-split via `React.lazy`, and is mechanically blocked by ESLint (`no-restricted-imports`) from importing internals of any sibling module.
4. **Module Feature Flags:** Any module can be switched on/off in `appsettings.json` (`Modules:Flags:<ModuleName>:Enabled`).

---

## 2. Quick Start with Docker (Recommended)

### Prerequisites
- [Docker & Docker Compose](https://docs.docker.com/compose/)

### Run the Entire Stack (SQL Server + .NET 10 API + React Frontend)
```bash
# 1. Optional: copy .env.example to .env and adjust ports/passwords if needed
cp .env.example .env

# 2. Build and start all containers
docker compose up --build -d

# 3. Watch startup logs (API automatically applies all 10 EF Core migrations & dev seed)
docker compose logs -f api
```

### Access URLs
| Service | URL | Notes |
|---|---|---|
| **Web Application (UI)** | `http://localhost:3000` | Served via Nginx, proxies `/api/*` and `/health` to API |
| **API Health Check** | `http://localhost:5008/health` | Returns `Healthy` |
| **Swagger / OpenAPI** | `http://localhost:5008/swagger` | Available in `Development` mode |
| **SQL Server 2022** | `localhost,1433` | DB: `SupplyFlowDb`, User: `sa`, Password in `.env.example` |

To stop containers:
```bash
docker compose down          # keeps SQL Server volume data
docker compose down -v       # removes database volume for a clean reset
```

---

## 3. Running Locally & Applying EF Core Migrations Manually

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/) (`10.0.114`+)
- `dotnet-ef` (`dotnet tool install --global dotnet-ef --version 10.0.*`)
- [Node.js 22+](https://nodejs.org/) & `npm`
- Docker (for SQL Server)

> **Linux host note:** If `~/.local/bin/dotnet` is a Flatpak wrapper (`flatpak-spawn`), invoke `/usr/bin/dotnet` (or prefix `PATH="/usr/bin:$PATH"`) when running CLI commands.

### Step 1: Start SQL Server Only
```bash
docker compose up -d sqlserver
```

### Step 2: Configure Local API Settings
```bash
cp src/SupplyFlow.Api/appsettings.example.json src/SupplyFlow.Api/appsettings.Development.json
```
Ensure `ConnectionStrings:DefaultConnection` matches your local SQL Server credentials and `Jwt:SigningKey` is at least 32 characters.

### Step 3: Run `dotnet ef database update` Across All 10 Module DbContexts
Each module maintains its own schema and migration history table (`__EFMigrationsHistory_<schema>`):

```bash
for pair in \
  "Identity:IdentityDbContext" \
  "Organization:OrganizationDbContext" \
  "Catalog:CatalogDbContext" \
  "Barcode:BarcodeDbContext" \
  "Stock:StockDbContext" \
  "Assets:AssetDbContext" \
  "Loans:LoanDbContext" \
  "Requests:RequestDbContext" \
  "Notifications:NotifyDbContext" \
  "Audit:AuditDbContext"; do
  mod="${pair%%:*}"
  ctx="${pair##*:}"
  dotnet ef database update \
    --project "src/Modules/SupplyFlow.Modules.$mod/SupplyFlow.Modules.$mod.csproj" \
    --startup-project "src/SupplyFlow.Api/SupplyFlow.Api.csproj" \
    --context "$ctx"
done
```

### Step 4: Run Backend API, Tests & Frontend Locally
```bash
# Backend tests & API
dotnet test SupplyFlow.sln
dotnet run --project src/SupplyFlow.Api

# Frontend (in another terminal)
cd frontend
npm ci
npm run lint
npm run typecheck
npm run dev
```
Open `http://localhost:5173`.

---

## 4. Complete Database Schema Reference (EF Core Implemented)

All schemas and tables defined in Section 5 of `Supply_Management_Plan.docx` are created via EF Core migrations:

| Schema | DbContext | Tables Implemented | Key Invariants |
|---|---|---|---|
| `identity` | `IdentityDbContext` | `AspNetUsers` (`AppUser`), `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetRoleClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `UserUnitRoles`, `RefreshTokens` | `bigint` keys; SHA-256 hashed refresh tokens; unit-scoped role grants |
| `org` | `OrganizationDbContext` | `Organizations`, `OrgUnits`, `Locations` | Materialized `OrgUnits.Path` (`/1/2/4/`) for prefix hierarchy queries; unique `(OrganizationId, Code)` |
| `catalog` | `CatalogDbContext` | `Categories`, `UnitsOfMeasure`, `Items`, `Suppliers`, `ItemExternalCodes` | `ItemKind` (`Consumable` / `Reusable`) stored as text; unique `(OrganizationId, Sku)` |
| `barcode` | `BarcodeDbContext` | `Barcodes`, `LabelBatches` | Unique `Code`; `Symbology` (`QR` / `Code128`); `TargetType` (`Item` / `Asset` / `User` / `Location`) |
| `stock` | `StockDbContext` | `StockBalances`, `StockMovements`, `GoodsReceipts`, `GoodsReceiptLines` | `StockBalances` unique `(OrganizationId, ItemId, LocationId)` + `RowVersion`; append-only `StockMovements` ledger |
| `asset` | `AssetDbContext` | `Assets`, `MaintenanceLogs`, `AssetStatusHistory` | Unique `(OrganizationId, AssetTag)` + `RowVersion`; `Status` & `Condition` stored as text |
| `loan` | `LoanDbContext` | `Loans`, `Reservations` | **Unique filtered index** on `(OrganizationId, AssetId)` where `Status IN ('Open','Overdue') AND IsDeleted = 0` |
| `request` | `RequestDbContext` | `SupplyRequests`, `SupplyRequestLines`, `RequestApprovals`, `Shipments`, `ShipmentLines` | `ParentRequestId` self-FK for multi-level escalation; unique `(OrganizationId, RequestNumber)` |
| `notify` | `NotifyDbContext` | `Notifications`, `NotificationPreferences`, `Conversations`, `ConversationMembers`, `Messages` | Unique `(OrganizationId, UserId, Type)` preferences & `(ConversationId, UserId)` membership |
| `audit` / `platform` | `AuditDbContext` | `audit.AuditLogs`, `platform.OutboxMessages` | Isolated append-only audit log and transactional outbox table |

---

## 5. Security, Roles & Demo Accounts (Development Only)

- **Authentication:** Short-lived JWT signed with HMAC-SHA256, delivered in an `HttpOnly`, `SameSite=Lax` cookie (`SupplyFlow.AccessToken`) + refresh token cookie (`SupplyFlow.RefreshToken`). No tokens are stored in `localStorage`.
- **Authorization:** Every endpoint enforces `[Authorize]` + `[RequirePermission(...)]` + `TenantContextMiddleware` resolving the user's `OrganizationId` and hierarchical `ScopedUnitIds` (`OrgUnit.Path.StartsWith(...)`).
- **Demo Accounts** (seeded only when `ASPNETCORE_ENVIRONMENT=Development` or `SUPPLYFLOW_ALLOW_DEMO_SEED=true`, password `SupplyFlow!2026`):

| Role | Email | Scope | Dashboard & Permissions Focus |
|---|---|---|---|
| `PlatformAdmin` | `platform@supplyflow.local` | Global Installation | Create organizations, view cross-org overview & system audit |
| `OrganizationAdmin` | `orgadmin@horizon.local` | Nepal Horizon Logistics (HQ) | Manage unit tree, locations, catalog, users, approvals, audit |
| `UnitManager` | `manager.bagmati@horizon.local` | Bagmati Region + Branches below | Approve/escalate child branch requests, view branch stock & overdue loans |
| `StoreKeeper` | `store.pokhara@horizon.local` | Pokhara Lakeside Branch | Consumable balances, barcode lookup, assets, loans, submit requests |
| `Staff` | `staff.ktm@horizon.local` | Kathmandu IT Dept | View own active loans, submit supply requests, read own notifications |
| `OrganizationAdmin` (Tenant 2) | `admin@everest.local` | Everest Care Network | Demonstrates strict multi-tenant data isolation |

---

## 6. Creation Stage Status — What Is Built vs. What Is Left

### What Has Been Created (Completed Now)
1. **Iteration 0 — Foundation & Docker:**
   - Clean Architecture solution (`SupplyFlow.sln`) with `BuildingBlocks` (`Domain`, `Application`, `Infrastructure`) and 10 isolated module assemblies (`Identity`..`Audit`).
   - Full Docker Compose setup (`sqlserver` 2022, `api` .NET 10, `frontend` React+Nginx) + health checks + Serilog + Swagger/OpenAPI + RFC 7807 `ProblemDetails`.
2. **Full Database Schema & EF Core Migrations (Iterations 1–9 Schema Blueprint):**
   - All 50 tables across 11 SQL Server schemas designed from `Supply_Management_Plan.docx`.
   - EF Core `Initial<Module>Schema` migrations generated for all 10 DbContexts and applied via `dotnet ef database update`.
   - Automatic startup migration + idempotent `DevelopmentDataSeeder` for 2 tenants, 4-level unit hierarchy, 5 roles, items, barcodes, stock balances/movements, assets, loans, requests, notifications, and audit logs.
3. **Iteration 1 + Base Role-Based Security & Dashboard:**
   - ASP.NET Core Identity + JWT in HttpOnly cookies + RefreshToken rotation + Audit logging on login/logout/mutations.
   - `TenantContextMiddleware` enforcing `OrganizationId` query filters and `OrgUnit.Path` descendant scoping.
   - `DashboardController` + role-tailored UI dashboard (`PlatformAdmin`, `OrganizationAdmin`, `UnitManager`, `StoreKeeper`, `Staff`).
4. **Independent Frontend Shell & 11 Feature Modules:**
   - `auth`, `dashboard`, `organization`, `catalog`, `barcode`, `stock`, `assets`, `loans`, `requests`, `notifications`, `audit` — lazy-loaded, permission-gated, and ESLint-enforced module isolation.
   - Working initial workflows: Login + Demo Role Switcher, Unit Tree viewing & creation, Catalog filtering, Barcode lookup, Consumable On-Hand/Reserved/Available & Ledger view, Asset & Loan views, Supply Request creation & Maker-Checker Approval/Escalation/Rejection, Notification mark-as-read, and Audit Log viewer.
5. **Automated Architecture & Security Tests:**
   - Unit tests validating zero framework dependencies in `Domain`/`Application` and zero cross-module assembly references.
   - Integration tests verifying `/health`, `/api/v1/system/info`, and `401 Unauthorized` across protected endpoints.
6. **UX Copy Audit & Text Centralization (Step 1 & Step 2):**
   - Completed plain-language wording audit across all screens, menus, buttons, statuses, conditions (`Fair`/`Poor` -> `Worn`), errors, empty states, dates (`Due Fri 12 Dec`, `2 days late`), and plurals (`1 box`, `12 boxes`).
   - Centralized all visible UI strings, enum label maps, and date/plural helpers into `frontend/src/content/strings.ts`.
   - Removed numeric IDs from visible UI by joining read-only lookup endpoints (`/api/v1/catalog/items`, `/api/v1/organizations/locations`, `/api/v1/organizations/units`, `/api/v1/assets`) and gated quick sign-in cards behind `import.meta.env.DEV`.

### Known Frontend-to-Backend Gaps (Option A — No Backend Changes)
- ~~Borrower name lookup for StoreKeeper / UnitManager~~ — closed: `GET /api/v1/users/directory` returns a minimal, organization-scoped staff directory to every signed-in user.
- ~~Scanner & Role Home write endpoints pending later iterations~~ — closed: `POST /api/v1/loans/checkout`, `POST /api/v1/loans/{id}/return`, stock receive/issue/adjust/transfer, request dispatch/receive, barcode label creation, notification messaging, and full catalog/organization/user CRUD are now implemented and wired into the redesigned UI.

### Latest Update — Full CRUD & UI Refresh
- **Backend CRUD:** complete create/read/update/delete endpoints (with soft delete, tenant scoping and audit logging) for organizations, units, locations, users and unit roles, catalog items/categories/units/suppliers/external codes, barcode records and label batches, assets and maintenance logs, loans and reservations, supply requests (detail, edit, cancel, delete, decide, escalate, dispatch, receive), stock (receive, issue, adjust, transfer) and notifications/preferences/messages. Stock movements and audit entries stay append-only by design.
- **Frontend UI:** a shared design toolkit (buttons, fields, modal dialogs, confirm dialogs, notices, tabs, empty states, search) and working CRUD screens for every module, with inline validation feedback, search/filtering, detail panels, and role-gated actions.


---

### What Is Left To Build In Detail (Next Chunks from `Supply_Management_Plan.docx`)

> **Note:** the latest update above already closes the CRUD/UI gaps listed for iterations 1–6 (user management, catalog, stock operations, assets/loans, request lifecycle, notification messaging). The table below keeps the full roadmap; items still open are mainly real-time SignalR chat, reports/jobs, Excel import/export, and production hardening.

| Planned Iteration | Remaining Features & Implementation Details | Target Modules |
|---|---|---|
| **Iteration 1 (Finish)** | Full User Registration / User Management CRUD UI (`POST /api/v1/users`, assign/revoke `UserUnitRoles`, password reset, refresh token endpoint rotation UI), Organization editing & Location creation UI. | `Identity`, `Organization` |
| **Iteration 2 (Catalog & Barcode)** | Full CRUD endpoints & forms for Categories, UoMs, Suppliers, Items, `ItemExternalCodes`; integrate `QRCoder` + `ZXing.Net` for real QR/Code128 PNG/SVG generation & image decode; `QuestPDF` printable label sheets (`LabelBatches`) and Staff QR ID cards. | `Catalog`, `Barcode` |
| **Iteration 3 (Consumables Stock Engine)** | Single transactional `StockService` handling `Receive` (GoodsReceipt + lines), `Issue`, `Adjust`, and `TransferOut`/`TransferIn` with `RowVersion` optimistic concurrency retry/conflict handling and low-stock threshold alerts. | `Stock` |
| **Iteration 4 (Assets & Loans Scan Workflows)** | Asset registration & status history endpoints; scan-to-checkout (`POST /api/v1/loans/checkout` scanning Staff QR + Asset Barcode -> creates `Loan` + sets `AssetStatus.CheckedOut`); scan-to-return (`POST /api/v1/loans/return` updating condition to `Available` or `Maintenance`); overdue loan query & enforcement of unique open-loan index. | `Assets`, `Loans` |
| **Iteration 5 (Frontend Scanner & Polish)** | Browser/mobile camera barcode scanning (`html5-qrcode` or `@zxing/browser`) on Loans & Stock screens; printable PDF label preview page; optional `openapi-typescript` generated typed API client. | `frontend` (`barcode`, `loans`, `stock`) |
| **Iteration 6 (Supply Requests Full Lifecycle)** | `Stateless` state-machine validation for all 10 request statuses; auto-escalation creating a child/linked request (`ParentRequestId`) to the grandparent unit; `Shipments` & `ShipmentLines` dispatch (deducts source `StockBalance` / moves `Asset` to `InTransit`); scan-verified `Receive` at destination branch closing the request. | `Requests`, `Stock`, `Assets` |
| **Iteration 7 (Real-Time Notifications & Chat)** | Domain event handlers (`AssetCheckedOut`, `SupplyRequestSubmitted`, `RequestApproved`, `LoanOverdue`); `SignalR` hub for live bell badge updates & live request chat (`Conversations`, `Messages`); `NotificationPreferences` mute toggles; optional Browser Web Push. | `Notifications` |
| **Iteration 8 (Audit Interceptor, Reports & Jobs)** | EF Core `SaveChangesInterceptor` to automatically capture `OldValues`/`NewValues` JSON diffs on entity changes; `Hangfire` recurring nightly jobs (overdue loans & low-stock alerts); `ClosedXML` Excel import/export for items & opening balances; `QuestPDF` operational reports; Reservations & Maintenance scheduling UI. | `Audit`, `Stock`, `Assets`, `Loans` |
| **Iteration 9 (Production Hardening)** | Redis caching & SignalR backplane; ASP.NET Core rate limiting; API versioning; OpenTelemetry metrics/tracing; `OutboxMessages` background dispatcher; Testcontainers real SQL Server integration tests for concurrency & cross-tenant IDOR; OWASP Top 10 audit. | `Api`, `Audit`, `tests` |
| **Iteration 10 (Advanced / Optional)** | Pick 1–2 as needed: (A) Split `Notifications` or `Requests` behind YARP gateway with RabbitMQ/MassTransit; (B) Offline PWA scan queue with conflict sync; (C) Keycloak/OIDC SSO + Kubernetes manifests. | Platform |

---

## License

This project is licensed under the **Apache License 2.0** — see the [LICENSE](LICENSE) file for the full text.
