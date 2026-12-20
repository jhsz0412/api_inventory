# Database cleanup and fresh SQL Server setup

Use this guide to create a clean local database from the current Inventory
Management migration chain and load the default seed data. The commands use
Windows `cmd.exe` from `C:\Development\InventoryManagement`.

Creating a fresh database uses the migrations already in the checkout. Keep
the migration files, designers, and model snapshots together. Deleting and
regenerating them changes the IDs EF Core uses to recognize migrations and can
lose hand-written SQL, including the cross-module foreign keys and the
Fulfillment quantity backfill.

**Use a new database name.** At the time of review, the local API connection
string points to `InventoryManagementDbV2` on `localhost`, and V2 already exists.
Its history records `20261219073047_InitialOrganization`, while this checkout
expects `20261216110505_InitialOrganization`. EF checks the full migration ID,
so using this checkout against V2 can make EF try to create tables that already
exist. Keep V2 for any data you still need. This guide uses
`InventoryManagementDbFresh` as the example new database.

## 1. Pick and confirm the target

Use the .NET 10 SDK, a compatible `dotnet ef` tool, and a SQL Server login with
permission to create the local database. The examples use Windows
authentication. `sqlcmd` is used for the SQL checks below.

```cmd
cd /d C:\Development\InventoryManagement
set "IM_DB_SERVER=localhost"
set "IM_DB_NAME=InventoryManagementDbFresh"
set "IM_API_PROJECT=src\InventoryManagement.Api\InventoryManagement.Api.csproj"
sqlcmd -S "%IM_DB_SERVER%" -E -C -b -d master -Q "SET NOCOUNT ON; SELECT name FROM sys.databases WHERE name = N'%IM_DB_NAME%';"
```

Continue when the query succeeds and returns no database row. If it returns a
row, choose a different local database name and check again. A connection error
requires fixing the server or login before proceeding.

Set the connection string in the same Command Prompt. This environment override
applies to the setup tool, EF commands, and the API when launched from this
prompt. It takes precedence over the API's local JSON settings for this run.

```cmd
set "ConnectionStrings__InventoryManagement=Server=%IM_DB_SERVER%;Database=%IM_DB_NAME%;Trusted_Connection=True;TrustServerCertificate=True;"
```

`DatabaseSetup` loads the API project's required local `appsettings.json`, then
`appsettings.Development.json` if present, then environment variables. The
console tool reads these files from the API project and can run independently
of the API's JWT settings. The API itself needs its configured JWT signing key,
issuer, and audience for EF commands that use it as the startup project and for
the sign-in check. Use the API project's existing Development user-secrets or
environment configuration. [DatabaseSetup configuration](../src/InventoryManagement.DatabaseSetup/Program.cs)

## 2. Check the current migrations

```cmd
dotnet build InventoryManagement.slnx
for %M in (Organization Identity Planning Inventory Requisitions Delivery Approvals Navigation Fulfillment Notifications) do @dotnet ef migrations has-pending-model-changes --no-build --context %MDbContext -p src\Modules\%M\%M.Infrastructure\%M.Infrastructure.csproj -s "%IM_API_PROJECT%"
```

Run the model check after a successful build. Review all ten results. Each
should report `No changes have been made to the model since the last migration.`
Resolve a model change or a command failure before applying migrations. In a
`.cmd` or `.bat` file, use `%%M` wherever the interactive loop uses `%M`.

To list the migrations compiled into a module without connecting to SQL Server,
use the following command. This example uses Identity.

```cmd
dotnet ef migrations list --no-build --no-connect --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure\Identity.Infrastructure.csproj -s "%IM_API_PROJECT%"
```

### Migration order and schema

There are **12 modules, 10 DbContexts, and 16 migration IDs** in the reviewed
checkout. Reporting reads data from other modules, and Search uses their read
contracts. Those two modules have no migration chain. The setup process applies
each row below in order and runs all migrations for that context before moving
to the next.

The EF project path for each row is
`src\Modules\<Module>\<Module>.Infrastructure\<Module>.Infrastructure.csproj`.
Its migrations are in `Persistence\Migrations` under that project.

| Order | Context | Migration IDs in order | Tables and changes |
| --- | --- | --- | --- |
| 1 | `OrganizationDbContext` | `20261216110505_InitialOrganization`<br>`20261219051126_AddEmployeeProfileAndSignatureImages` | `dbo.Employees` and `Organization.Departments`, `Positions`, `Groups`, and `GroupMembers`. The follow-up adds profile picture and signature data, content types, and update timestamps to `Employees`. |
| 2 | `IdentityDbContext` | `20261216110516_InitialIdentity`<br>`20261220105144_AddUserSessions` | Users, roles, permissions, assignments, and token revocations. The follow-up adds `dbo.UserSessions` for refresh sessions, linked to `dbo.Users`. |
| 3 | `PlanningDbContext` | `20261216110525_InitialPlanning` | Fiscal years, PPMPs, their line items, and PPMP approval history. |
| 4 | `InventoryDbContext` | `20261216110532_InitialInventory` | Categories, units of measure, items, the item-number sequence, warehouses, storage locations, warehouse and location balances, and stock transactions. |
| 5 | `RequisitionsDbContext` | `20261216110540_InitialRequisitions` | Requisitions, items, issuance, returns, corrections, their line items, and document-number sequences. |
| 6 | `DeliveryDbContext` | `20261216110547_InitialDelivery`<br>`20261218075835_DeliveryDispatchPreparation` | Deliveries and delivery items. The follow-up adds dispatch planning, transport and request fields, and updates the unique indexes for request and item handling. |
| 7 | `ApprovalsDbContext` | `20261216110554_InitialApprovals`<br>`20261220064849_RequisitionApprovalClosure` | Department workflows and steps, PPMP and requisition approvals and steps, and the audit log. The follow-up adds `IsCancelled` and a filtered unique index that permits multiple cancelled approvals and at most one non-cancelled approval per requisition. |
| 8 | `NavigationDbContext` | `20261216110601_InitialNavigation` | Menu items and group-to-menu assignments. |
| 9 | `FulfillmentDbContext` | `20261216110620_InitialFulfillment`<br>`20261218082607_FulfillmentProcessing`<br>`20261218084127_DeliveryReceivingAndExceptions` | Records, items, and events in the `Fulfillment` schema. Processing adds allocation and packing quantities, picking records, packages, and package items. Receiving adds delivery receipts, receipt lines, receiving exceptions, and receiving returns to the same schema. |
| 10 | `NotificationsDbContext` | `20261220052823_InitialNotifications` | `dbo.Notifications` stores per-user notifications and read state. The API also exposes notification endpoints and the `/hubs/notifications` SignalR hub. |

`AddUserSessions` was present in the working tree when this guide was verified.
Apply the migration chain from the same checkout as the API you intend to run.
If using another branch or commit, list its migrations and compare its schema
expectations before following the guide.

### Cross-module foreign keys

These five SQL constraints are already in the baseline migrations. The tables
are in `dbo`, including `dbo.Employees`. Each constraint uses
`ON DELETE NO ACTION` to preserve referenced records. Organization must run
before Identity and Requisitions, and Inventory must run before Requisitions.

| Constraint | Source | Target | Migration |
| --- | --- | --- | --- |
| `FK_Users_Employees_EmployeeId` | `Users.EmployeeId` | `Employees.Id` | `InitialIdentity` |
| `FK_Requisitions_Employees_ReceivedByEmployeeId` | `Requisitions.ReceivedByEmployeeId` | `Employees.Id` | `InitialRequisitions` |
| `FK_RequisitionIssuances_Employees_IssuedByEmployeeId` | `RequisitionIssuances.IssuedByEmployeeId` | `Employees.Id` | `InitialRequisitions` |
| `FK_RequisitionIssuanceItems_InventoryItems_InventoryItemId` | `RequisitionIssuanceItems.InventoryItemId` | `InventoryItems.Id` | `InitialRequisitions` |
| `FK_RequisitionIssuanceItems_StorageLocations_StorageLocationId` | `RequisitionIssuanceItems.StorageLocationId` | `StorageLocations.Id` | `InitialRequisitions` |

[Identity baseline](../src/Modules/Identity/Identity.Infrastructure/Persistence/Migrations/20261216110516_InitialIdentity.cs) · [Requisitions baseline](../src/Modules/Requisitions/Requisitions.Infrastructure/Persistence/Migrations/20261216110540_InitialRequisitions.cs)

## 3. Create the database and seed it

Run the interactive console from the same Command Prompt. The first output
includes the target database name. It should match `%IM_DB_NAME%`.

```cmd
dotnet run --project src\InventoryManagement.DatabaseSetup\InventoryManagement.DatabaseSetup.csproj
```

After all ten contexts finish migrating, the tool seeds Organization and prompts
for the `Administrator` password. Enter and confirm a password of at least 12
characters. The console hides input, and the account stores a password hash.
The existing Administrator password is kept on reruns.

### What gets seeded

| Order | Seeder | Expected result on a fresh database |
| --- | --- | --- |
| 1 | Organization | `ADMIN` and 70 Quezon City department entries, the `SYSADMIN` position and group, and employee `ADMIN-001` linked to that group. |
| 2 | Identity | Login `Administrator` (`administrator@inventory.local`) linked to `ADMIN-001`, the `System Administrator` role, and the default permissions, including global data read and Fulfillment access. The role is granted every permission present in the database at seed time. |
| 3 | Planning | Five calendar fiscal years, `FY 2026` through `FY 2030`. |
| 4 | Inventory | 22 categories, 30 units of measure, warehouse `MAIN`, locations `A-01` and `A-02`, the stock-number sequence, and 30 sample items (`ITEM-001` to `ITEM-030`) with reorder level 500. |
| 5 | Opening stock | 1,000 units per item at `MAIN/A-01`, received through the Inventory service. Each receipt uses a `SEED-OPENING-<item code>` reference, such as `SEED-OPENING-ITEM-001`. |
| 6 | Navigation | 36 default menu items, including Fulfillment Queue, Fulfillment Processing, Delivery Dispatch, and Receiving & Exceptions. All menu items present at seed time are assigned to the `SYSADMIN` group. |

The setup tool creates real stock balances and stock ledger entries for the
sample items. A database with the default seed data is ready for development or
demos. PPMPs, requisitions, approval workflows, deliveries, fulfillment
records, notifications, and login sessions start empty and are created through
application use.

### If setup stops partway through

The setup tool applies and saves work in stages. A later failure can leave an
existing database with earlier migrations or seed data already saved. For
example, a password confirmation error occurs after migrations and Organization
seeding. Fix the reported error, confirm the connection override still targets
the fresh database you just created, and rerun the setup command.

On a retry, EF skips recorded migrations. The seeders reuse existing defaults
where possible. The fiscal-year seeder stops when it finds different dates for
the same fiscal year or an overlap. Opening stock recognizes earlier
`SEED-OPENING-` receipts and skips those items even if stock has since been
used. For items without a receipt, it considers **every item in the database**
and can add stock up to 1,000 units at `MAIN/A-01`. Navigation reconciles the
labels, routes, icons, parents, and sort order of its defaults. Review these
effects before running the full setup tool on a populated database.

### Optional schema-only setup

Use this path when you want an empty schema without sample inventory or default
accounts. In the same Command Prompt, run these individually in order and stop at
the first error. Running `DatabaseSetup` afterward applies any outstanding
migrations and then runs the seeders above.

```cmd
dotnet ef database update --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure\Organization.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure\Identity.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context PlanningDbContext -p src\Modules\Planning\Planning.Infrastructure\Planning.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context InventoryDbContext -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context RequisitionsDbContext -p src\Modules\Requisitions\Requisitions.Infrastructure\Requisitions.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context DeliveryDbContext -p src\Modules\Delivery\Delivery.Infrastructure\Delivery.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure\Approvals.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure\Navigation.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context FulfillmentDbContext -p src\Modules\Fulfillment\Fulfillment.Infrastructure\Fulfillment.Infrastructure.csproj -s "%IM_API_PROJECT%"
dotnet ef database update --context NotificationsDbContext -p src\Modules\Notifications\Notifications.Infrastructure\Notifications.Infrastructure.csproj -s "%IM_API_PROJECT%"
```

## 4. Verify the result

### Migration history and constraints

The first query should return the **16 exact migration IDs** listed above on a
fresh database from this checkout. The second should return the **five**
constraints listed above, each with `NO_ACTION`, `is_disabled = 0`, and
`is_not_trusted = 0`.

```cmd
sqlcmd -S "%IM_DB_SERVER%" -E -C -b -d "%IM_DB_NAME%" -Q "SET NOCOUNT ON; SELECT DB_NAME() AS TargetDatabase; SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;"
sqlcmd -S "%IM_DB_SERVER%" -E -C -b -d "%IM_DB_NAME%" -Q "SET NOCOUNT ON; SELECT name, delete_referential_action_desc, is_disabled, is_not_trusted FROM sys.foreign_keys WHERE name IN ('FK_Users_Employees_EmployeeId','FK_Requisitions_Employees_ReceivedByEmployeeId','FK_RequisitionIssuances_Employees_IssuedByEmployeeId','FK_RequisitionIssuanceItems_InventoryItems_InventoryItemId','FK_RequisitionIssuanceItems_StorageLocations_StorageLocationId') ORDER BY name;"
```

To spot-check the newer schema objects directly, connect to the new database in
`sqlcmd` and run the following query. Each row should show `IsPresent = 1`.

```cmd
sqlcmd -S "%IM_DB_SERVER%" -E -C -b -d "%IM_DB_NAME%"
```

```sql
SELECT [Check], IIF([Value] IS NULL, 0, 1) AS IsPresent
FROM (VALUES
    ('dbo.Employees.ProfilePictureData', COL_LENGTH('dbo.Employees', 'ProfilePictureData')),
    ('dbo.Employees.SignatureImageData', COL_LENGTH('dbo.Employees', 'SignatureImageData')),
    ('dbo.UserSessions', OBJECT_ID('dbo.UserSessions', 'U')),
    ('dbo.Deliveries.PlannedDispatchDate', COL_LENGTH('dbo.Deliveries', 'PlannedDispatchDate')),
    ('dbo.RequisitionApprovals.IsCancelled', COL_LENGTH('dbo.RequisitionApprovals', 'IsCancelled')),
    ('Fulfillment.FulfillmentItems.AllocatedQuantity', COL_LENGTH('Fulfillment.FulfillmentItems', 'AllocatedQuantity')),
    ('Fulfillment.FulfillmentItems.PackedQuantity', COL_LENGTH('Fulfillment.FulfillmentItems', 'PackedQuantity')),
    ('Fulfillment.FulfillmentPickingRecords', OBJECT_ID('Fulfillment.FulfillmentPickingRecords', 'U')),
    ('Fulfillment.FulfillmentPackages', OBJECT_ID('Fulfillment.FulfillmentPackages', 'U')),
    ('Fulfillment.DeliveryReceipts', OBJECT_ID('Fulfillment.DeliveryReceipts', 'U')),
    ('Fulfillment.DeliveryReceivingExceptions', OBJECT_ID('Fulfillment.DeliveryReceivingExceptions', 'U')),
    ('Fulfillment.DeliveryReceivingReturns', OBJECT_ID('Fulfillment.DeliveryReceivingReturns', 'U')),
    ('dbo.Notifications', OBJECT_ID('dbo.Notifications', 'U'))
) AS checks([Check], [Value]);
GO
EXIT
```

### Seed data

After a full setup, these spot checks should return the Administrator with
`ADMIN-001`, five fiscal years, and 30 opening-stock receipts totaling 30,000
units. Run the stock check before using the sample stock if you are also
comparing on-hand quantities in the app.

```cmd
sqlcmd -S "%IM_DB_SERVER%" -E -C -b -d "%IM_DB_NAME%" -Q "SET NOCOUNT ON; SELECT u.UserName, u.IsActive, e.EmployeeNumber FROM dbo.Users u JOIN dbo.Employees e ON e.Id = u.EmployeeId WHERE u.UserName = 'Administrator'; SELECT Name, StartDate, EndDate FROM dbo.FiscalYears ORDER BY StartDate; SELECT COUNT(*) AS OpeningReceipts, SUM(Quantity) AS TotalReceived FROM dbo.InventoryStockTransactions WHERE TransactionType = 1 AND ReferenceNumber LIKE 'SEED-OPENING-%';"
```

### API and UI

Start the API with its local HTTP profile from the Command Prompt that holds the
new connection override.

```cmd
dotnet run --project "%IM_API_PROJECT%" --launch-profile http
```

Open `http://localhost:5067/health` to verify the host is responding. To
exercise the database, sign in through the local frontend using
`Administrator` and the chosen password, then open Inventory Stock, check the
Fulfillment menu, and open the notification list. A new notification list can
be empty. The anonymous `/health` response only reports that the host is up.
The sign-in route is `POST /api/identity/login`, and the API documentation is
available in Development at `http://localhost:5067/swagger`.

After stopping the API, close the Command Prompt or clear the connection
override for future runs.

```cmd
set "ConnectionStrings__InventoryManagement="
```

## Verification recorded during this revision

- The solution build passed, and EF reported no pending model changes for all
  ten contexts. EF's offline migration lists confirmed all 16 IDs, and SQL
  script generation succeeded for every context.
- Read-only SQL checks confirmed that V2 exists, has different baseline IDs,
  and is missing the `dbo.UserSessions` table expected by the current Identity
  code. The example target `InventoryManagementDbFresh` was absent at review
  time. Repeat the target check whenever you use this guide.
- Fresh-database migration, seeding, and sign-in remain runtime checks to
  perform when you run this procedure. The expected results above come from the
  migrations and seeder source.
