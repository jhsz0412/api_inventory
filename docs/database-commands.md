# Database Commands Reference

Practical command reference for Entity Framework Core, migrations, and seeding in the
Inventory Management System.

Conventions in this document:

- Commands are written for **Windows cmd.exe**.
- `^` is cmd's line-continuation character. Every command also works on a single line.
- The local SQL Server instance is `localhost`, using Windows trusted authentication (`-E`).
- The database is `InventoryManagementDbV3`.

---

## 1. Which command do I want?

| Goal | Command |
| --- | --- |
| Get a fresh developer machine working | `dotnet run --project src\InventoryManagement.DatabaseSetup\...` |
| Build only | `dotnet build InventoryManagement.slnx` |
| Run the API | `dotnet run --project src\InventoryManagement.Api\...` |
| See applied / pending migrations | `dotnet ef migrations list ...` |
| Check for model drift | `dotnet ef migrations has-pending-model-changes ...` |
| Add a migration | `dotnet ef migrations add <Name> ...` |
| Preview SQL without running it | `dotnet ef migrations script ...` |
| Apply schema only, one module | `dotnet ef database update ...` |
| Rebuild the database from scratch | Drop the database, then run `DatabaseSetup` |

`DatabaseSetup` is the normal path. It migrates all eight contexts in the correct order and
then seeds default data. Reach for the individual `dotnet ef` commands when you are working
on a single module.

---

## 2. The eight DbContexts

Every `dotnet ef` command needs the same set of parameters. The mapping never changes.

| Context (`--context`) | Project (`-p`) |
| --- | --- |
| `OrganizationDbContext` | `src\Modules\Organization\Organization.Infrastructure\Organization.Infrastructure.csproj` |
| `IdentityDbContext` | `src\Modules\Identity\Identity.Infrastructure\Identity.Infrastructure.csproj` |
| `PlanningDbContext` | `src\Modules\Planning\Planning.Infrastructure\Planning.Infrastructure.csproj` |
| `InventoryDbContext` | `src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj` |
| `RequisitionsDbContext` | `src\Modules\Requisitions\Requisitions.Infrastructure\Requisitions.Infrastructure.csproj` |
| `DeliveryDbContext` | `src\Modules\Delivery\Delivery.Infrastructure\Delivery.Infrastructure.csproj` |
| `ApprovalsDbContext` | `src\Modules\Approvals\Approvals.Infrastructure\Approvals.Infrastructure.csproj` |
| `NavigationDbContext` | `src\Modules\Navigation\Navigation.Infrastructure\Navigation.Infrastructure.csproj` |

The **startup project (`-s`) is always the same**:

```
src\InventoryManagement.Api\InventoryManagement.Api.csproj
```

### Why the startup project is required

Each `DbContext` lives inside a module's `*.Infrastructure` class library. Class libraries
cannot be started as an application, and this codebase has no
`IDesignTimeDbContextFactory` implementation. EF therefore needs a runnable host to

1. discover the `AddDbContext` registration and its connection string, and
2. decide which migrations assembly to use.

The API host registers all eight contexts, which is also why **`--context` is mandatory**.
Without it EF stops with:

```
More than one DbContext was found. Specify which one to use.
```

### Migrations output folder

Migrations live in `Persistence\Migrations`, not in a top-level `Migrations` folder. Always
pass `-o Persistence\Migrations` when adding a migration, or EF will break the convention and
place the files in the wrong folder (and generate the wrong namespace).

---

## 3. Migration order

```
Organization -> Identity -> Planning -> Inventory -> Requisitions -> Delivery -> Approvals -> Navigation
```

This order is **not cosmetic**. Some migrations add database-level foreign keys that span
modules, so the referenced tables must already exist:

| Dependent | Depends on |
| --- | --- |
| Identity (`Users.EmployeeId`) | Organization (`Employees`) |
| Requisitions (`ReceivedByEmployeeId`, `IssuedByEmployeeId`) | Organization (`Employees`) |
| Requisitions (`RequisitionIssuanceItems`) | Inventory (`InventoryItems`, `StorageLocations`) |

`Inventory` therefore **must** run before `Requisitions`. Applying them out of order fails
with error 1767 (`references invalid table 'InventoryItems'`), the migration transaction
rolls back, and the program exits before seeding runs — leaving a partially migrated
database with no data.

`DatabaseSetup` already implements this order in `Program.cs`.

---

## 4. Build and run

```cmd
cd /d C:\Development\InventoryManagement

:: Build the whole solution
dotnet build InventoryManagement.slnx

:: Run the API (http://localhost:5067)
dotnet run --project src\InventoryManagement.Api\InventoryManagement.Api.csproj

:: Migrate every context, then seed default data (prompts for the admin password)
dotnet run --project src\InventoryManagement.DatabaseSetup\InventoryManagement.DatabaseSetup.csproj

:: Run all tests
dotnet test InventoryManagement.slnx

:: Run one test project
dotnet test tests\InventoryManagement.UnitTests\InventoryManagement.UnitTests.csproj
```

### About the admin password

`DatabaseSetup` prompts for the Administrator password twice, with input hidden
(`Console.ReadKey(intercept: true)`). The password is never generated, defaulted, stored in
configuration, or read from an environment variable. It is used only in memory to create the
Administrator account.

Because the prompt requires a real console, the seeder cannot run from piped or redirected
input. Run it in an interactive Command Prompt window.

---

## 5. Inspect migration state

These commands are read-only.

```cmd
:: List migrations; unapplied ones are marked [Pending]
dotnet ef migrations list ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj

:: Detect model changes that have no migration
dotnet ef migrations has-pending-model-changes ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj

:: Write the migration SQL to a file without executing it
dotnet ef migrations script ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj ^
    -o migrations.sql

:: EF tooling version
dotnet ef --version
```

Run `has-pending-model-changes` before committing. Any output other than
`No changes have been made to the model since the last migration.` means an entity or
configuration was edited without a matching migration, and the database is about to drift
from the code.

---

## 6. Create a migration

```cmd
dotnet ef migrations add AddSomethingUseful ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj ^
    -o Persistence\Migrations
```

Rules:

1. One migration per `DbContext`. A change that affects both Inventory and Requisitions
   entities needs **two** migrations.
2. Always pass `-o Persistence\Migrations`.
3. Review the generated `Up` and `Down` before applying anything.

### Hand-written cross-module foreign keys

EF Core cannot model a relationship that spans two `DbContext` types, because a relationship
requires both entities in the same model. Where such a link is needed, the foreign key is
added as raw SQL inside the migration.

Any change to the following columns must keep (or add) the corresponding hand-written
constraint:

| Column | References | Migration lives in |
| --- | --- | --- |
| `Users.EmployeeId` | `Employees.Id` | Identity |
| `Requisitions.ReceivedByEmployeeId` | `Employees.Id` | Requisitions |
| `RequisitionIssuances.IssuedByEmployeeId` | `Employees.Id` | Requisitions |
| `RequisitionIssuanceItems.InventoryItemId` | `InventoryItems.Id` | Requisitions |
| `RequisitionIssuanceItems.StorageLocationId` | `StorageLocations.Id` | Requisitions |

Pattern to copy — insert at the **end** of `Up`:

```csharp
// Employees lives in the Organization module's DbContext, so EF Core cannot model
// this relationship. The database-level foreign key is added here to preserve
// referential integrity. ON DELETE NO ACTION keeps historical records from being
// cascaded away.
migrationBuilder.Sql(
    "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
    "WHERE name = N'FK_Requisitions_Employees_ReceivedByEmployeeId') " +
    "ALTER TABLE [Requisitions] ADD CONSTRAINT " +
    "[FK_Requisitions_Employees_ReceivedByEmployeeId] FOREIGN KEY " +
    "([ReceivedByEmployeeId]) REFERENCES [Employees] ([Id]) " +
    "ON DELETE NO ACTION;");
```

And the mirror image at the **start** of `Down`:

```csharp
migrationBuilder.Sql(
    "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
    "WHERE name = N'FK_Requisitions_Employees_ReceivedByEmployeeId') " +
    "ALTER TABLE [Requisitions] DROP CONSTRAINT " +
    "[FK_Requisitions_Employees_ReceivedByEmployeeId];");
```

The `IF NOT EXISTS` / `IF EXISTS` guards make the statements safe to re-run.

---

## 7. Apply migrations

```cmd
:: Preferred: all contexts in dependency order, then seed
dotnet run --project src\InventoryManagement.DatabaseSetup\InventoryManagement.DatabaseSetup.csproj

:: Schema only, one context, no seeding
dotnet ef database update ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj
```

There is **no** EF command that updates all contexts at once. `database update` targets
exactly one context. If you apply them by hand, follow the order in section 3.

---

## 8. Undo and reset

Everything in this section is destructive.

```cmd
:: Remove the most recent migration. Only works if it is NOT yet applied.
dotnet ef migrations remove ^
    --context InventoryDbContext ^
    -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj

:: Roll one context all the way back (runs every Down migration)
dotnet ef database update 0 ^
    --context NavigationDbContext ^
    -p src\Modules\Navigation\Navigation.Infrastructure\Navigation.Infrastructure.csproj ^
    -s src\InventoryManagement.Api\InventoryManagement.Api.csproj
```

`migrations remove` refuses to run once the migration ID exists in `__EFMigrationsHistory`.
At that point your options are `database update 0`, or dropping the database.

Rollback must run in **reverse** order — Navigation first, Organization last. Rolling back
Organization while Identity or Requisitions still hold foreign keys to `Employees` fails.

### Rebuild the database from scratch

```cmd
:: 1. Drop the database
sqlcmd -S localhost -E -Q "IF DB_ID('InventoryManagementDbV3') IS NOT NULL BEGIN ALTER DATABASE [InventoryManagementDbV3] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [InventoryManagementDbV3]; END"

:: 2. Recreate the schema and reseed
dotnet run --project src\InventoryManagement.DatabaseSetup\InventoryManagement.DatabaseSetup.csproj
```

Step 1 is mandatory. If you delete migration files but keep the database, EF finds an
`__EFMigrationsHistory` table that does not match the migrations in code and fails while
trying to `CREATE TABLE` objects that already exist.

### Regenerating every migration (rare, deliberate)

Only do this when the database can be discarded and no other environment still depends on
the current migration history.

1. Delete every `*.cs` file under each module's `Persistence\Migrations` folder —
   migrations, `.Designer.cs`, and `…ModelSnapshot.cs`. Deleting the snapshot is required;
   a stale snapshot makes EF generate empty or nonsensical migrations.
2. Drop the database.
3. Regenerate one baseline migration per context:

```cmd
dotnet ef migrations add InitialOrganization --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure\Organization.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialIdentity --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure\Identity.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialPlanning --context PlanningDbContext -p src\Modules\Planning\Planning.Infrastructure\Planning.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialInventory --context InventoryDbContext -p src\Modules\Inventory\Inventory.Infrastructure\Inventory.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialRequisitions --context RequisitionsDbContext -p src\Modules\Requisitions\Requisitions.Infrastructure\Requisitions.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialDelivery --context DeliveryDbContext -p src\Modules\Delivery\Delivery.Infrastructure\Delivery.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialApprovals --context ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure\Approvals.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
dotnet ef migrations add InitialNavigation --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure\Navigation.Infrastructure.csproj -s src\InventoryManagement.Api\InventoryManagement.Api.csproj -o Persistence\Migrations
```

4. **Re-add the five cross-module foreign keys from section 6 by hand.** A regenerated
   migration will not contain them, and nothing warns you. Without them, a requisition can
   point at a deleted employee, or an issuance item at a non-existent storage location.

Everything else regenerates correctly from the `Persistence\Configurations` classes: tables,
columns, types, nullability, primary keys, intra-module foreign keys, unique indexes,
filtered indexes, check constraints, and rowversion columns.

---

## 9. Inspect the database directly

```cmd
:: Quick query
sqlcmd -S localhost -E -d InventoryManagementDbV3 -Q "SELECT COUNT(*) FROM InventoryItems"

:: Which migrations are recorded as applied
sqlcmd -S localhost -E -d InventoryManagementDbV3 -Q "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId"

:: Do the cross-module foreign keys exist?
sqlcmd -S localhost -E -d InventoryManagementDbV3 -Q "SELECT name FROM sys.foreign_keys WHERE OBJECT_NAME(referenced_object_id) IN ('Employees','InventoryItems','StorageLocations') ORDER BY name"

:: Interactive session
sqlcmd -S localhost -E -d InventoryManagementDbV3
```

`-E` means Windows trusted authentication, so no password is supplied. The connection string
is defined in `src\InventoryManagement.Api\appsettings.json`.

For any script containing quotes or semicolons, put the SQL in a `.sql` file and use
`sqlcmd -i file.sql`. This avoids cmd/PowerShell quoting problems entirely.

---

## 10. Troubleshooting

**`More than one DbContext was found`**
Add `--context <Name>` to the command.

**`Your target project doesn't match your migrations assembly`**
The `-p` project is wrong for the chosen `--context`. Check the table in section 2.

**`Unable to create a DbContext` or a confusing type error**
`dotnet ef` builds the API and its referenced projects before doing anything. A compile
error anywhere surfaces as a vague EF error. Run `dotnet build InventoryManagement.slnx`
first to see the real message.

**Error 1767, `references invalid table`**
A migration referenced a table from a module that had not been migrated yet. Apply contexts
in the order given in section 3.

**`There is already an object named ... in the database`**
The database schema and `__EFMigrationsHistory` are out of sync — commonly after deleting
migration files. Drop the database and re-run `DatabaseSetup`.

**EF tools and runtime version mismatch**
A message such as `The Entity Framework tools version '10.0.12' is older than that of the
runtime '10.0.16'` is a warning, not an error. To update the tool:

```cmd
dotnet tool update --global dotnet-ef
```

---

## 11. Related files

| File | Purpose |
| --- | --- |
| `src\InventoryManagement.DatabaseSetup\Program.cs` | Migration order and seeding orchestration |
| `src\InventoryManagement.DatabaseSetup\Seeding\` | Default data seeders |
| `src\Modules\<Module>\<Module>.Infrastructure\Persistence\Configurations\` | Entity configurations (source of truth for schema) |
| `src\Modules\<Module>\<Module>.Infrastructure\Persistence\Migrations\` | Module migrations |
| `src\InventoryManagement.Api\appsettings.json` | Connection string |
