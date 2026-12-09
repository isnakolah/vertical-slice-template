# 0008: The template offers SQL Server, PostgreSQL and SQLite, and a generated app has only its own

**Status:** accepted

## Context

The API was written for SQL Server, and that shows up in many places: [`Program.cs`](../../apps/api/src/VerticalSlice.Api/Program.cs), the strong-ID convention in [`ApplicationDbContext`](../../apps/api/src/VerticalSlice.Api/Common/Persistence/ApplicationDbContext.cs), a filtered unique index, nine migrations with raw T-SQL in them, docker-compose, an image that waited for the server with `sqlcmd`, the dev scripts, CI, and the tests that read SQL. Teams starting from the template don't all run SQL Server.

Some limits shaped the decision:

- **Each database needs its own migrations.** A migration and its model snapshot belong to one provider: their column types, identity annotations and SQL are that provider's. EF finds a context's snapshot by type, so one compilation can't hold two sets for the same context.
- **The databases disagree in ways the model sees:**
  - NULLs in a unique index: SQL Server counts them as equal, PostgreSQL only with `NULLS NOT DISTINCT`, and SQLite never.
  - Identity columns: SQLite has none.
  - `DateTime`: PostgreSQL's `timestamp with time zone` refuses a value whose `Kind` isn't `Utc`.
  - Error messages: SQLite's names the columns, not the index.
- **Only stable .NET 11 providers.** The template supports .NET 11 from here on, and a database is offered only if its EF Core 11 provider has a stable release. In December 2026 MySQL has none: Pomelo stops at EF Core 9, and Oracle's `MySql.EntityFrameworkCore` 11 is a preview built against an EF Core 11 preview.

## Decision

- **`dotnet new vertical-slice --database sqlserver|postgres|sqlite`**, with SQL Server as the default. The generated app gets only the chosen database: its provider and EntityFramework.Exceptions packages, one `Initial` migration made for it, its connection string, compose service and CI job. The other two leave nothing behind.
- **One source tree, switched by `#if`.** Code that differs by database sits in `#if (UseSqlServer)` / `#if (UsePostgres)` / `#if (UseSqlite)` blocks:
  - In this repo, the MSBuild property `Database` ([`Database.props`](../../Database.props), default `SqlServer`) defines the matching C# symbol and picks the packages.
  - When it makes an app, the template engine evaluates the same blocks and keeps only the chosen one.
  - YAML, shell and `.env.example` files use the engine's line conditionals. The default database's lines are live in this repo; the others are commented out with `##if`/`#` and uncommented when chosen.
- **Each database's migrations live in a folder of their own**, in this repo only: `Common/Persistence/Migrations/{SqlServer,Postgres,Sqlite}`. Only the chosen folder is compiled. The template renames the chosen folder to `Migrations/` and leaves out the others. [`add-migration.sh`](../../apps/api/scripts/add-migration.sh) adds a migration to all three. It hides the other snapshots while each one is written, because `dotnet ef` finds an existing snapshot file anywhere in the project by its name.
- **Each app starts from a single `Initial` migration**, the SQL Server one included. The nine earlier migrations and their data fixes were for databases this repo had; a new app has none. The startup step that marked the baseline as applied on databases made by `EnsureCreated` went with them.
- **The schema is kept equivalent across databases:**
  - The feature override index counts two empty columns as equal on every database: SQL Server's default, PostgreSQL's `NULLS NOT DISTINCT` (so PostgreSQL 15 or later), and on SQLite one partial unique index per kind of target.
  - On SQLite, `UseIdentityColumn()` becomes `AUTOINCREMENT`, so a deleted row's ID is never reused.
  - PostgreSQL stores `DateTime` as `timestamp without time zone`, as `datetime2` stores it.
  - On SQLite, `SaveChangesOrErrorAsync` reads the columns of a `Duplicate` from the error message.
- **The tests follow the chosen database:**
  - The offline tests that read SQL or the model use its provider, through `TestDbContexts.Relational()` and the dialect helper `Sql`.
  - `Database/` replaces `SqlServer/`: its `[DatabaseFact]` tests run on a real database. On SQLite that's a temp file, always. On SQL Server and PostgreSQL it's the server named by `DATABASE_TESTS_CONNECTION`.
  - This repo's CI runs the suite once per database, and the real-database tests for SQL Server and PostgreSQL against service containers.
- **The image waits for nothing.** It starts the API directly. Compose starts the API after the database's health check passes. The image no longer installs `mssql-tools`.

## Consequences

- A schema change here means three migrations, one per database, made with `add-migration.sh`. An app made from the template has one database and uses `dotnet ef migrations add`.
- Code that touches database specifics needs a branch for each database, and CI's matrix shows when one is missing. Most code doesn't: queries go through EF.
- Text comparison differs: SQL Server is case-insensitive by default, PostgreSQL and SQLite aren't. Compare on a normalized column, as `NormalizedEmail` does.
- SQLite doesn't enforce column lengths, and it allows one writer at a time. It suits prototypes and small single-server deployments, not several servers sharing one database.
- Databases made from the old SQL Server migrations don't match the new history. Drop them (`apps/api/scripts/db-reset.sh`); the app migrates a new one at startup.
- `infra/pulumi` still provisions Azure SQL, whatever database is chosen.

## Revisit when

- MySQL or MariaDB has a stable EF Core provider for the .NET version the template targets: add it as a fourth choice in the same way.
- Keeping three migration histories in step costs more than offering the choice is worth.
