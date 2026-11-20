# VerticalSlice

A `dotnet new` template for a .NET 10 vertical-slice Web API, extracted from a production codebase with the product domain removed. A **Todos** slice stands in as the placeholder for your first feature.

## Use the template

```bash
dotnet new install ~/dev/vertical-slice-template     # or the repo URL / path
dotnet new vertical-slice -n Acme                     # creates ./Acme with Acme.sln, Acme.Api, ...
```

`VerticalSlice` is replaced everywhere: in project and folder names, namespaces, and strings. The lowercase `verticalslice` (database, container, network) and uppercase `VERTICALSLICE` (env var prefixes) forms are replaced too. Project GUIDs are regenerated.

To update the installed template after changing it: `dotnet new install ~/dev/vertical-slice-template --force`.

## What's inside

| Project | Purpose |
|---|---|
| `VerticalSlice.Api` | The API. Features live in `Features.*` folders; shared plumbing in `Common/`. |
| `VerticalSlice.Api.Generator` | Roslyn source generator: one pipeline per request (replaces MediatR), and registrations for handlers, validators, AutoMapper maps, EF configurations, options, cache key builders and the feature-flag manifest; strongly typed IDs; build diagnostics `ELG001`–`ELG008` (`ELG005` comes from the endpoint writer). |
| `VerticalSlice.Api.EndpointWriter` | Runs before compile and writes the minimal API mappings to `Common/Pipeline/Endpoints/` (committed, don't edit). |
| `VerticalSlice.Api.Tests.Integration` | xUnit + `WebApplicationFactory` tests against the in-memory provider. |

Platform features included:
- **Auth**: email/password and OAuth (Google, Facebook, Twitter, Instagram, LinkedIn), JWT with refresh tokens, roles and permissions, and a rate-limited credential policy.
- **UserManagement**: register (`POST /api/users/register`), profile, activation, listing.
- **Organizations**: the tenant model. Every new user gets their own organization and is its admin.
- **FeatureManagement**: a flag for every request, with user and organization overrides and a kill switch.
- **Caching**: versioned cache keys with invalidation events.

Pipeline (source-generated, no mediator library): logging/timing, validation and feature-gate endpoint filters, a caching step, each applied only where it fits; exception handlers; Serilog → Seq; Swagger/OpenAPI with strongly typed IDs as strings.

## Run it

```bash
cd VerticalSlice.Api
cp .env.example .env                 # fill in the secrets
./scripts/start-app.sh               # starts SQL Server in Docker, then the API at https://localhost:57293/swagger
./scripts/start-app.sh --db-mode local   # use an existing SQL Server, or set DevDatabase__Provider=inmemory in .env
./scripts/start-watch.sh             # dotnet watch
docker compose up -d --build         # API + SQL Server + Seq + Redis
```

Tests (from the solution root):

```bash
cp VerticalSlice.Api.Tests.Integration/.env.example VerticalSlice.Api.Tests.Integration/.env
dotnet test
```

## Add a feature

Copy `VerticalSlice.Api/Features.Todos` (its README lists every file and why), build, commit the regenerated endpoints, and add a migration:

```bash
cd VerticalSlice.Api
dotnet ef migrations add <Name> --output-dir Common/Persistence/Migrations
```

`VerticalSlice.Api/WARP.md` documents the architecture and generated code in detail.

## CI, API docs and infra

- `.github/workflows/ci.yml`: build, check the generated endpoints are committed, test.
- `.github/workflows/sync-postman.yml`: on pushes to `main`, exports the OpenAPI spec (`scripts/export-openapi.sh`) and syncs it to Postman. It needs the `POSTMAN_WORKSPACE_ID` variable and the `POSTMAN_API_KEY` secret, and is skipped without them.
- `.infra/`: a placeholder Pulumi (Go) stack for Azure SQL and App Service. Set `pulumi config set --secret sqlAdminPassword ...`, change the module path in `go.mod`, and review it before deploying.

## Known follow-ups

Carried over from the source project, left as-is:
- `Microsoft.Identity.Web` and `Testcontainers.MsSql` are referenced but unused.
- The test project uses 9.x ASP.NET/EF packages on net10.
- AutoMapper 14 has published advisories.
- Some namespaces don't match folders (Auth entities and DTOs live in `...UserManagement.*`). Changing them changes feature flag keys.
- Redis is in docker-compose and `.env` but isn't wired up. The distributed cache is in-memory.
