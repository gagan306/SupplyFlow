# Contributing to SupplyFlow

Thanks for helping improve SupplyFlow. This project follows the module rules in
`Supply_Management_Plan.docx` and the architecture described in `README.md` and `SYSTEM_REPORT.md`.

## Ground rules

1. **Respect module boundaries.** A module never references another module assembly, never joins across
   schemas, and never adds a foreign key to another module's table. Reference other modules by id, and react
   through integration events.
2. **One schema, one `DbContext` per module.** Add tables only to the owning module.
3. **Raise events for side effects.** Notifications, audit reactions and similar work belong in event handlers
   that can never break the business transaction.
4. **Keep the frontend modular.** Each folder under `frontend/src/modules/*` owns its code; ESLint blocks
   sibling imports.
5. **Never edit stock movements or audit rows.** They are append-only by design.

## Development workflow

```bash
dotnet build SupplyFlow.sln
dotnet test SupplyFlow.sln

cd frontend
npm ci
npm run lint && npm run typecheck
```

- Use one iteration-sized change per pull request.
- Add or update tests for behavior changes.
- Update `README.md` or `SYSTEM_REPORT.md` when the architecture, endpoints or configuration change.
- Keep commit messages short and imperative (`add outbox dispatcher`, `fix loan concurrency`).

## Adding a module feature

1. Add the entity and configuration to the module's `DbContext`.
2. Generate a migration:
   `dotnet ef migrations add <Name> --project src/Modules/SupplyFlow.Modules.<Module> --startup-project src/SupplyFlow.Api --context <Module>DbContext`
3. Add the endpoint to the module controller (or a new controller in `SupplyFlow.Api`).
4. If other modules must react, add an integration event in `BuildingBlocks.Application/Events` and a handler
   in the consuming module.
5. Cover the change with a test.

## Code style

- `Nullable` is enabled; avoid nullable warnings.
- Use explicit record DTOs and guard-clause validation that returns `ProblemDetails`.
- Enums are stored as text in the database.
- Prefer plain language in user-facing messages.
