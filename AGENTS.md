# Inventory Management System - AI Agent Instructions

## 1. Project Identity

This repository is the **Inventory Management System**.

It is a backend-focused enterprise application built using:

- C# and .NET 10 (`net10.0`)
- ASP.NET Core Web API
- Clean Architecture, applied per module
- Modular Monolith architecture
- Entity Framework Core 10 with SQL Server
- JWT authentication with permission-based authorization
- React 19 + TypeScript frontend (`ui_inventory`)

Key locations and values:

| Item | Value |
| --- | --- |
| Solution | `InventoryManagement.slnx` |
| Backend root | `C:\Development\InventoryManagement` |
| Frontend root | `C:\Development\InventoryManagement\ui_inventory` (separate Git repository) |
| Local API | `http://localhost:5067` |
| Swagger (Development) | `http://localhost:5067/swagger` |
| Health endpoint | `GET /health` (anonymous) |
| Database | `InventoryManagementDbV3` |
| Connection string name | `InventoryManagement` |
| Frontend dev server | `http://localhost:5173` |

This is NOT an HRIS project. Employee records exist only to support inventory,
requisition, approval and delivery workflows.

The frontend is a **nested, separate Git repository**. Backend and frontend changes
must be committed separately, inside their own repositories.

## 2. Most Important Development Rules

Follow these rules at all times.

1. Understand the existing implementation before suggesting changes.
2. Inspect relevant source files before modifying anything.
3. Do not assume that a class, interface, service, or configuration exists. Verify it first.
4. Do not introduce unnecessary architectural changes.
5. Do not replace existing implementations without understanding their purpose.
6. Preserve existing naming conventions and coding patterns.
7. Do not generate unnecessary files, folders, abstractions, or dependencies.
8. Do not modify unrelated modules.
9. Explain architectural implications before implementing significant changes.
10. Never claim that a build, migration, test, or database operation succeeded without verifying its result.

### User approval requirement

The user prefers understanding the system before implementation.

Therefore:

- When asked to explain something, explain it without modifying files.
- When asked to analyze architecture, inspect and report findings without changing files.
- When asked to plan an implementation, provide the proposed changes first.
- Do not implement changes until the user explicitly authorizes implementation.
- Do not automatically run database migrations or destructive database operations.
- Never delete existing data, files, migrations, or database objects without explicit approval.

## 3. Repository Layout

```
InventoryManagement.slnx
AGENTS.md                      This file
README.md
docs\
  database-commands.md         Canonical EF Core / migration / seeding reference
phase3-planning-progress.patch  Historical patch, not part of the build

src\
  InventoryManagement.Api\              ASP.NET Core host (composition root)
    Program.cs                          DI, JWT, authorization, CORS, controller parts
    Authorization\                      Permission policy provider + handler
    Integrations\                       Cross-module adapters (see section 6)
    appsettings.json                    Connection string, logging
    appsettings.Development.json        CORS origins, EF logging
    Properties\launchSettings.json      Ports 5067 (http) / 7067 (https)

  InventoryManagement.DatabaseSetup\    Console app: migrate all contexts, then seed
    Program.cs                          Migration order and seeding orchestration
    Seeding\                            Organization, Identity, FiscalYear, Inventory,
                                        OpeningStock, Navigation seeders

  BuildingBlocks\
    BuildingBlocks.Application\         Shared security contract:
                                        AccessContext, AccessPermissions,
                                        IAccessContextProvider, ICurrentUserAccessor
    BuildingBlocks.Domain\              Placeholder (Class1.cs)
    BuildingBlocks.Infrastructure\      Placeholder (Class1.cs)

  Modules\<Module>\
    <Module>.Domain\                    Entities, enums, invariants
    <Module>.Application\               Services, DTOs, interfaces, cross-module contracts
    <Module>.Infrastructure\            DbContext, configurations, repositories,
                                        migrations, DependencyInjection.cs
    <Module>.Presentation\              API controllers

tests\
  InventoryManagement.UnitTests\        The real test suite (xUnit + EF InMemory)
  InventoryManagement.IntegrationTests\ SQL Server-backed tests (few, but real)
  InventoryManagement.ApiTests\         Placeholder (UnitTest1.cs only)
  InventoryManagement.ArchitectureTests\ Placeholder (UnitTest1.cs only)

ui_inventory\                    React/Vite frontend (own Git repository)
```

## 4. Modules

There are **twelve** module folders. Each module owns its own business rules and
data. Only eight of them currently own a database context.

| Module | Projects | Persistence | Responsibility |
| --- | --- | --- | --- |
| Identity | Domain, Application, Infrastructure, Presentation | `IdentityDbContext` | Users, roles, permissions, user-role and role-permission assignments, login, JWT issuance, token revocation, password hashing |
| Organization | all four | `OrganizationDbContext` | Departments, employees, positions, groups, group members, employee-user account synchronization |
| Planning | all four | `PlanningDbContext` | Fiscal years, PPMP and PPMP items, PPMP approval history |
| Inventory | all four | `InventoryDbContext` | Items, categories, units of measure, warehouses, storage locations, stock balances, stock transactions, stock card |
| Requisitions | all four | `RequisitionsDbContext` | Requisitions, issuance, returns, corrections, number sequences |
| Delivery | all four | `DeliveryDbContext` | Deliveries and delivery items, dispatch workflow |
| Approvals | all four | `ApprovalsDbContext` | Department approval workflows and steps, requisition approvals, approval audit log, approval inbox |
| Navigation | all four | `NavigationDbContext` | Menu items (parent/child), group-menu assignments, menu visibility |
| Reporting | all four | **none** | Read-only report models and queries over Inventory, Requisitions, Delivery and Organization data |
| Search | Application, Presentation | **none** | Universal search that fans out to other modules' read contracts |
| Notifications | all four | **none** | Scaffold only (`Class1.cs`); not registered in the API |
| Fulfillment | all four | **none** | Scaffold only (`Class1.cs`); not registered in the API |

Fulfillment and Notifications are placeholders. Do not build on them without first
confirming with the user what they are intended to become.

## 5. Architecture Rules

The system is a modular monolith using Clean Architecture inside each module.

### Dependency direction

- `Domain` has no dependency on Application, Infrastructure, Presentation, or EF Core.
- `Application` depends on `Domain` (and shared contracts in `BuildingBlocks.Application`).
- `Infrastructure` depends on `Application` and `Domain`; implements repositories and persistence.
- `Presentation` depends on `Application`; contains controllers only.
- `Api` references every module's `Infrastructure` and `Presentation`.

### Module independence

- Each module owns its data. Never query another module's `DbContext` from a module's
  Application or Infrastructure layer.
- Cross-module needs are expressed as interfaces in the **consuming** module's
  `Application` layer (`Contracts\` or `Interfaces\` folders), then implemented by
  adapters in the API host.
- Do not create project references between two modules just to reuse a service.
- Avoid circular project references.

### Composition root

`src\InventoryManagement.Api` composes the application:

- `builder.Services.Add<Module>Infrastructure(configuration)` for each module.
- `AddControllers().AddApplicationPart(...)` for each Presentation assembly.

**Important:** a new module's controllers are invisible until its Presentation
assembly is added to `AddApplicationPart(...)` in `Program.cs`.

### Verified exceptions to module isolation

These exist today and are intentional. Do not "fix" them without discussion.

1. **Reporting** injects four contexts directly (`InventoryDbContext`,
   `RequisitionsDbContext`, `DeliveryDbContext`, `OrganizationDbContext`) because it
   is a read-only reporting layer that joins across modules with `AsNoTracking`.
   It has no DbContext and no migrations of its own.
2. **Delivery dispatch** spans Delivery and Inventory. The unit of work lives in
   `src\InventoryManagement.Api\Integrations\DeliveryDispatchUnitOfWork.cs`, which
   shares one physical SQL connection so both saves commit in one transaction.
   It requires both contexts to use the same connection string.
3. **Requisitions approval endpoint** is exposed from
   `src\InventoryManagement.Api\Integrations\RequisitionApprovalController.cs`
   because it coordinates Requisitions and Approvals.

All other cross-module adapters are in `src\InventoryManagement.Api\Integrations`
(for example `RequisitionInventoryService`, `RequisitionPpmpService`,
`ApprovalOrganizationDirectory`, `GroupMenuVisibilityService`).

## 6. Persistence

### One DbContext per module

There are eight contexts, each living in its module's
`Infrastructure\Persistence\` folder:

- `OrganizationDbContext`
- `IdentityDbContext`
- `PlanningDbContext`
- `InventoryDbContext`
- `RequisitionsDbContext`
- `DeliveryDbContext`
- `ApprovalsDbContext`
- `NavigationDbContext`

They all point at the same database through the single connection string
`InventoryManagement`. There is no shared or aggregate DbContext.

Configuration conventions (follow them):

- Entity configurations in `Persistence\Configurations`, one class per entity.
- Migrations in `Persistence\Migrations` (never a top-level `Migrations` folder).
- Repositories in `Persistence\Repositories`.
- Module DI in `Infrastructure\DependencyInjection.cs` as
  `Add<Module>Infrastructure(this IServiceCollection, IConfiguration)`.

### Migrations

- Exactly one migration set per context: `InitialOrganization`, `InitialIdentity`,
  `InitialPlanning`, `InitialInventory`, `InitialRequisitions`, `InitialDelivery`,
  `InitialApprovals`, `InitialNavigation`.
- Migration order matters because some migrations add database-level foreign keys:
  `Organization -> Identity -> Planning -> Inventory -> Requisitions -> Delivery -> Approvals -> Navigation`.
- EF Core cannot model a relationship spanning two DbContexts. Those foreign keys are
  hand-written SQL inside the migration. There are five of them:
  - `Users.EmployeeId` -> `Employees.Id`
  - `Requisitions.ReceivedByEmployeeId` -> `Employees.Id`
  - `RequisitionIssuances.IssuedByEmployeeId` -> `Employees.Id`
  - `RequisitionIssuanceItems.InventoryItemId` -> `InventoryItems.Id`
  - `RequisitionIssuanceItems.StorageLocationId` -> `StorageLocations.Id`
- Any change that affects those columns must keep the constraints intact.
- `docs\database-commands.md` is the authoritative command reference (context-to-project
  mapping, `-o Persistence\Migrations`, rollback order, troubleshooting). Read it before
  running EF commands.

### Database setup

`InventoryManagement.DatabaseSetup` is the normal path for schema and seed data:

1. Applies migrations for all eight contexts in dependency order.
2. Seeds organization data.
3. Prompts interactively for the Administrator password (minimum 12 characters;
   never generated, stored, or read from configuration).
4. Seeds Identity, Planning fiscal year, Inventory reference data, opening stock, and
   Navigation menus.

The seeder uses `SeedingAccessContextProvider` because there is no HTTP request; it
never replaces the API's request-based provider.

Rules:

- Never apply migrations automatically without user authorization.
- Never drop or recreate a database without explicit permission.
- Preserve existing data unless an approved migration requires a transformation.
- Keep credentials in user-secrets or environment variables.

## 7. Identity, Authentication and Authorization

### Configuration

JWT settings live in **user-secrets**, not in `appsettings.json`. The API project has a
`UserSecretsId` in `InventoryManagement.Api.csproj`.

Required keys:

- `Jwt:SecretKey` (at least 32 bytes, otherwise startup fails)
- `Jwt:Issuer`
- `Jwt:Audience`
- `Jwt:AccessTokenMinutes` (optional)

### Token lifetime

- Default: **15 minutes**
- Configurable through `Jwt:AccessTokenMinutes`
- Rejected if not a valid integer, `<= 0`, or greater than **60**

### Claims issued

- `sub` (user id), `jti` (token id)
- `sstamp` (security stamp)
- `employeeId`
- name and email claims
- one `role` claim per role
- one `permission` claim per permission

### Per-request token validation

`JwtBearerEvents.OnTokenValidated` calls `IAccessTokenValidator`, which rejects the
token when:

- the user does not exist or is inactive,
- the `sstamp` does not match the stored security stamp,
- the linked employee is inactive,
- the `jti` exists in `RevokedTokens`.

Logout revokes the current `jti`. Changing a role, permission, or employee status
therefore takes effect without waiting for the token to expire.

### Authorization

- There is one global fallback policy: every endpoint requires an authenticated user
  unless it explicitly uses `[AllowAnonymous]` (`/health`, `POST api/users/login`).
- Permission policies use the naming convention `permission:<code>` and are resolved
  dynamically by `PermissionPolicyProvider`. Do not pre-register each policy.
- Apply them per action, for example:

```csharp
[Authorize(Policy = "permission:requisitions.create")]
```

### Department-scoped data access

`AccessContext` (`BuildingBlocks.Application.Security`) describes the caller:

- `UserId`, `EmployeeId`
- `DepartmentId` — resolved **per request** from Organization data, not from a JWT claim
- `EffectivePermissions` (from role assignments)
- `HasGlobalAccess` — true only when the user holds `data.global.read`

Critical rule: **a null `DepartmentId` means "deny department-scoped access"**, never
"unrestricted access". Cross-department reads require `data.global.read`.

Query services and read contracts therefore take `departmentId` plus a
`hasGlobalAccess` flag, and apply the scope themselves. Follow this pattern for any new
department-scoped feature.

### Passwords

- Hashed with ASP.NET Core Identity's `PasswordHasher<string>`.
- Never expose hashes, secrets, or signing keys in responses or logs.

### Groups and menus (verified design)

- Group membership is **snapshot-based**: explicit `GroupMember` rows.
- A group is not tied to one department, and an employee may belong to several groups.
- Menus are not permission-gated through a `PermissionId` column. Visibility comes
  from `GroupMenuItem` rows plus a separate `IsActive` flag on the menu item.
- Parent/child menu relationships must be preserved.

## 8. Verified Business Rules

These are confirmed in the current code. Verify again before changing them.

### Inventory

- Items are deactivated through an `IsActive` flag, not hard-deleted.
- Permanent deletion is a separate, explicit operation and is only allowed for
  inactive items that are not referenced by other records.
- Stock is tracked at both warehouse and storage-location level, with a transaction
  ledger and a stock card.

### Requisitions

- Requisition, issuance, return and correction numbers come from dedicated sequence
  entities, so numbers are never reused.
- Issuance deducts stock through the Inventory module's service contract; the
  Requisitions module never touches Inventory tables.
- Requisitions carry approval summaries provided by the Approvals module.

### Approvals

- Approval workflows belong to a **department** and consist of ordered steps with
  assigned approver employees.
- A requisition gets an approval instance with per-step state, plus an audit log.
- Self-approval prevention is enforced by the API coordinator
  (`RequisitionApprovalCoordinator.EnsureNotRequester`), not inside the Approvals
  domain. The requester can never approve or reject their own requisition, even when
  assigned as an approver.

### Planning

- PPMP belongs to a fiscal year and a department, with line items and approval history.
- PPMP access is department-scoped using `AccessContext`.

### Delivery

- Dispatch deducts inventory stock and updates delivery status inside one SQL
  transaction (`DeliveryDispatchUnitOfWork`).

### Search

- Fans out to menu visibility and module search contracts.
- Each source is gated by its own permission code (for example
  `inventory.items.read`, `requisitions.read`, `deliveries.read`, `employees.read`,
  `departments.read`, `planning.ppmp.read`, `navigation.menus.read`).
- Menu routes are normalized to internal paths; external URLs are rejected.

### Reporting

- Read-only. Reports include inventory stock, low stock, stock movements, requisitions,
  deliveries and the monthly RSMI report.
- Reads span modules through multiple contexts with `AsNoTracking`.

## 9. API Development Conventions

- Controllers live in each module's `Presentation\Controllers`.
- Route prefix: `api/<plural-resource>` (for example `api/requisitions`,
  `api/inventory/items`, `api/organization/employees`).
- Use `[ApiController]`, constructor injection, and `CancellationToken` parameters.
- Apply `[Authorize(Policy = "permission:<code>")]` per action; the global fallback
  already requires authentication.
- Declare `[ProducesResponseType(...)]` for each outcome.
- Request/response types are DTOs from the module's `Application\DTOs`; never expose
  domain entities directly.
- Follow the existing error mapping pattern: application services throw
  `ArgumentException`, `InvalidOperationException`, `UnauthorizedAccessException`, or
  not-found results, and controllers translate them to `400`, `409`/`422`, `403`, `404`.
- Do not add business logic to controllers. They validate input shape, derive the
  caller's employee id, call the service, and map results.
- Inspect a similar endpoint in the same module before creating a new one.

## 10. Frontend (`ui_inventory`)

Separate repository, separate commit history. Do not commit frontend changes from the
backend repository.

### Stack

- React 19, TypeScript 6, Vite 8
- React Router 7 (`react-router-dom`)
- TanStack Query 5 for server state
- Redux Toolkit for local application state only (`app-state` slice; no server data)
- react-hook-form + Zod for forms and validation
- Tailwind CSS 4, `@base-ui/react`, `lucide-react`, `recharts`
- Vitest + Testing Library

### Structure

```
src\
  app\                 providers, router, store, config
    providers\         AppProviders, QueryProvider
    router\            AppRouter, ProtectedRoute, PermissionRoute
    store\             Redux store and typed hooks
    config\            static navigation metadata
  components\          shared presentational components
  features\<domain>\   feature-sliced modules, for example:
    approvals, auth, dashboard, deliveries, inventory, menu,
    organization, planning, requisitions, search
    each may contain: api\, components\, hooks\, pages\, schemas\, types\, utils\,
                      permissions\
  lib\                 `cn()` helper and small utilities
  services\            `apiRequest`, `ApiError`, error parsing
  types\               shared API types
  test\                test setup
```

- Import alias: `@/*` maps to `./src/*`. Use it instead of long relative paths.
- One folder per business domain, mirroring backend modules.

### API access

- `src\services\api-client.ts` exposes `apiRequest<T>()`.
- Base URL: `VITE_API_BASE_URL`, defaulting to `http://localhost:5067`.
  It is set in `.env.local`.
- The bearer token is read from the stored auth session, unless `token: null` is passed
  (login) or `suppressUnauthorizedEvent` is set for expected 401s.
- 401 responses clear the session and notify auth listeners.
- Backend `{ message }` / ProblemDetails payloads are converted into a readable message.

### Auth and permissions in the UI

- Session and token are kept by `features\auth\api\auth-storage.ts`.
- `usePermissions()` reads `permission` claims from the JWT (`getPermissionsFromToken`).
- `ProtectedRoute` handles authentication; `PermissionRoute` handles authorization and
  renders a Forbidden state (not a login redirect) when a permission is missing.
- UI permission checks are **cosmetic only**. The backend must always enforce access.

### Frontend commands (Windows cmd)

```cmd
cd /d C:\Development\InventoryManagement\ui_inventory
npm run dev
npm run build
npm run lint
npm test
```

Keep new API calls inside the owning feature's `api\` folder, wrapped in TanStack Query
hooks, with Zod schemas for validation where the existing feature does so.

## 11. Coding Conventions

- Use modern C# features when consistent with the existing codebase (file-scoped
  namespaces, primary constructors, collection expressions).
- Follow existing namespace conventions (one namespace per project, no folder nesting
  beyond the project name except where already used).
- Prefer constructor dependency injection.
- Keep classes focused on one responsibility.
- Avoid unnecessary abstractions and duplicated business logic.
- Use asynchronous database operations and pass `CancellationToken`.
- Never block on async code.
- Use nullable reference types consistently.
- Do not suppress compiler warnings without justification.
- Use `sealed` for services and controllers where the surrounding code does.
- TypeScript: strict typing, no `any` without reason, follow feature folder layout.

## 12. Windows Development Environment

The user works on Windows. Provide **Windows cmd.exe** commands only, never PowerShell.

Known environment:

- Repository: `C:\Development\InventoryManagement`
- Solution: `InventoryManagement.slnx`
- .NET SDK: 10.0.401, runtime 10.0.12
- EF Core CLI: 10.0.12 (packages are 10.0.16; a tool/runtime version warning is not an error)
- SQL Server 2022 Developer Edition on `localhost`, Windows trusted authentication
- Node.js + npm for the frontend

### Common commands

```cmd
:: Backend
cd /d C:\Development\InventoryManagement
dotnet build InventoryManagement.slnx
dotnet run --project src\InventoryManagement.Api\InventoryManagement.Api.csproj
dotnet test InventoryManagement.slnx
dotnet --info
dotnet ef --version

:: Migrate every context and seed (interactive; asks for admin password)
dotnet run --project src\InventoryManagement.DatabaseSetup\InventoryManagement.DatabaseSetup.csproj
```

Add a migration (the pattern never changes):

```cmd
dotnet ef migrations add <Name> ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj ^
    -o Persistence\Migrations
```

See `docs\database-commands.md` for the full context-to-project table, inspection
commands, rollback order, and reset procedure.

Do not assume every command succeeds. Read and report the actual output.

## 13. Testing

- Framework: xUnit, with `Microsoft.NET.Test.Sdk` and `coverlet.collector`.
- `InventoryManagement.UnitTests` is the main suite. It uses EF Core InMemory and
  contains module folders: Approvals, Delivery, Identity, Inventory, Navigation,
  Organization, Planning, Reporting, Requisitions, Search, Security, plus shared
  test-support helpers (`*TestContexts.cs`, `*TestSupport.cs`).
- `InventoryManagement.IntegrationTests` uses SQL Server and contains
  `DeliveryDispatchTransactionTests` plus access-context support.
- `InventoryManagement.ApiTests` and `InventoryManagement.ArchitectureTests` currently
  contain only the template `UnitTest1.cs`. Do not claim architecture rules are tested.
- When changing behavior:
  1. Find the closest existing test and follow its pattern.
  2. Add meaningful tests for the changed behavior.
  3. Run focused tests first, then the full suite.
  4. Report real failures; never weaken or delete tests to make a build pass.
- `dotnet test` requires the database only for integration tests; unit tests run
  in memory.

## 14. Git and Repository Safety

- Inspect `git status` before significant modifications, in **both** repositories.
- Preserve existing user changes; never overwrite unrelated modifications.
- Do not automatically commit or push.
- Do not rewrite history without approval.
- Do not modify the remote without explicit authorization.
- Backend and frontend commits are separate and belong in separate repositories.

## 15. Required AI Working Process

For significant development tasks, follow this workflow.

### Phase 1: Understand

Inspect the relevant files and understand the current implementation.

### Phase 2: Explain

Explain:

- What currently exists.
- How it works.
- What problem needs solving.
- Which architectural layers are involved.

### Phase 3: Plan

Identify:

- Files to create.
- Files to modify.
- Files to remove, if any.
- Project dependencies.
- Database implications.
- API implications.
- Testing requirements.

### Phase 4: Obtain approval

Wait for the user's authorization before implementing significant changes.

### Phase 5: Implement

Make small, controlled changes. Follow existing architecture and conventions.

### Phase 6: Verify

Build, test, and inspect the results. For schema work, check
`dotnet ef migrations has-pending-model-changes` for the affected context.

### Phase 7: Explain

Summarize:

- What changed.
- Why it changed.
- How the implementation works.
- Which files were affected.
- What the user should understand.
- Any remaining work.

## 16. Communication Style

The user wants to understand the entire backend system, not simply copy and paste code.

Therefore:

- Explain concepts in beginner-friendly language without sacrificing technical accuracy.
- Explain why a class, interface, folder, or project exists.
- Describe how components communicate, including which module owns which data.
- Use practical examples from the Inventory Management System.
- Explain unfamiliar architectural terminology.
- Do not skip important implementation details.
- Avoid overwhelming the user with unrelated information.
- Proceed step by step.
- Do not assume the user understands an implementation simply because the code compiles.

The main objective is to build a maintainable, secure, scalable and well-understood
Inventory Management System.

## 17. Known Incomplete Areas

State these honestly when relevant.

- `Notifications` and `Fulfillment` are empty scaffolds (only `Class1.cs`), not
  registered in the API host.
- `ApiTests` and `ArchitectureTests` are template placeholders.
- `Search` has no Domain or Infrastructure project; it consumes other modules'
  read contracts.
- `BuildingBlocks.Domain` and `BuildingBlocks.Infrastructure` are placeholders; the
  shared security contracts live in `BuildingBlocks.Application`.
- A stale backup file `src\Modules\Reporting\Reporting.Presentation\Reporting.Presentation.csproj.Backup.tmp`
  exists and is not part of the build.
