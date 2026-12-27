# VerticalSlice

A `dotnet new` template for a .NET 11 vertical-slice Web API, extracted from a production codebase with the product domain removed. A **Todos** slice stands in as the placeholder for your first feature.

It's laid out as a monorepo from the start: the API is one app among the ones you'll add (a frontend, a BFF, another service), and what they share lives beside them, not inside one of them.

## Repo map

```
apps/                          deployables: each owns its code, tests, image and scripts
  api/                         the vertical-slice API
    src/VerticalSlice.Api/     features (Features.*) and app plumbing (Common/)
    tests/                     integration tests
    docker/  scripts/          its image and dev scripts; docker-compose.yml and .env beside them
    ARCHITECTURE.md
packages/                      shared code; never deployed by itself
  dotnet/
    VerticalSlice.Kernel/      errors as values, request pipeline, validation, HTTP and OpenAPI conventions
    VerticalSlice.Generator/   ET/ELG analyzers; generated registrations, pipelines, validators, outcomes, IDs
    VerticalSlice.EndpointWriter/  writes each feature's endpoints and view model mappings before compile
    VerticalSlice.Build/       VerticalSlice.App.targets: the one import that makes a project a vertical-slice app
contracts/                     what apps agree on, reviewed like code
  openapi/api.json             the API's contract, committed; CI fails when it drifts from the code
  .spectral.yaml               the rules every OpenAPI contract here follows
postman/                       user journeys and load tests (stays at the root: Postman's Git sync expects it)
infra/pulumi/                  shared cloud resources
tools/scripts/                 repo-wide scripts: contract checks, OpenAPI lint, Postman sync
docs/                          decisions (adr/) and research (research/)
```

Four rules keep it that way:

1. **An app is a folder under `apps/`** with `src/`, `tests/`, its `docker/`, its `scripts/` and a README. Adding one moves nothing else. See [Add an app](#add-an-app).
2. **Apps never reference each other.** They share code through `packages/` and talk through `contracts/`.
3. **Toolchains are declared once, at the root**: `global.json`, `Directory.Build.props` and `Directory.Packages.props` (every NuGet version) for .NET. A JavaScript workspace (`package.json`, `pnpm-workspace.yaml`) joins them with the first JS app.
4. **Code moves into `packages/` when a second app needs it**, not before.

## Use the template

```bash
dotnet new install ~/dev/vertical-slice-template     # or the repo URL / path
dotnet new vertical-slice -n Acme                     # creates ./Acme with Acme.slnx, apps/api/src/Acme.Api, packages/dotnet/Acme.Kernel, ...
dotnet new vertical-slice -n Acme --database postgres # the same, on PostgreSQL: sqlserver (the default), postgres or sqlite
```

`VerticalSlice` is replaced everywhere: in project and folder names, namespaces, and strings. The lowercase `verticalslice` (database, container, network) and uppercase `VERTICALSLICE` (env var prefixes) forms are replaced too.

`--database` picks the database the app stores its data in. The app gets only that one: its EF Core provider, a single `Initial` migration made for it, its `docker-compose.yml` service and connection string, and its CI job. SQL Server and PostgreSQL (15 or later) run in a container; SQLite is a file beside the app, with nothing to run. Every database offered has a stable EF Core 11 provider, and one without isn't offered: MySQL isn't, until one ships. How the template keeps the three apart is in [ADR 0008](docs/adr/0008-database-choice.md).

Secrets are placeholders in the `.env.example` files (values containing `replaced-by-dotnet-new`). `dotnet new` replaces each with a random value and writes a ready-to-run `.env` beside each example (`apps/api/.env` and the test project's), so a new project runs without setup. The placeholders are valid on their own, so this repository also runs after `cp .env.example .env`. They're for local development only: set real secrets in each deployed environment. The generated `.env.example` holds the same dev values as `.env`.

To update the installed template after changing it: `dotnet new install ~/dev/vertical-slice-template --force`.

## What's inside

| Project | Purpose |
|---|---|
| `apps/api/src/VerticalSlice.Api` | The API. Features live in `Features.*` folders; app plumbing (identity, persistence, caching, email, the pipeline's configuration) in `Common/`, one folder per capability. |
| `packages/dotnet/VerticalSlice.Kernel` | What every app shares and no app owns: `Error` and its kinds, `Outcome<...>`, `IRequest`/`IRequestHandler`, the route attributes, validation (`IValidatable`, `Rules`), HTTP conventions (`ApiResults`, ETags, paging, idempotency headers), strongly typed IDs (`Id`, `[StrongId]`), feature-flag metadata and the OpenAPI contract filters (`AddVerticalSliceContract()`). It knows nothing about any app's users, database or features, and has no EF Core dependency, so a BFF can take it as is. Apps register its services with `AddVerticalSliceKernel()`. |
| `packages/dotnet/VerticalSlice.Generator` | Roslyn source generator: one pipeline per request (replaces MediatR), and validators for `IValidatable` requests and DTOs, registrations for handlers, EF configurations, options, cache key builders and the feature-flag manifest, all in the app's own root namespace; strongly typed IDs; the `Outcome<...>`/`Errors<...>` unions (into the kernel); the analyzer rules `ET0001`–`ET0015` for errors as values and declared access; build diagnostics `ELG001`–`ELG008` (`ELG005` and `ELG023` come from the endpoint writer), and `ELG016`: DTO is written in capitals in every name (`LoginResponseDTO`, `UserCreateRequestDTO`, `userDTO`); `ELG017`–`ELG019`: view models end in `ViewModel` and implement `IViewModel<TEntity>`, requests never take one, and they hold only values or other view models; `ELG020`–`ELG022`: a feature flag is never on an `IControlPlaneRequest`, its key is well formed, and requests sharing a key agree on it; `ELG024`: a feature flag names its key as a `const` in `FeatureKeys`, never a literal. |
| `packages/dotnet/VerticalSlice.EndpointWriter` | Runs before compile and writes each feature's minimal API mappings to `Features.<Feature>/<Feature>Endpoints.cs`, plus `Common/Pipeline/EndpointMappings.cs`. Also writes `<Name>ViewModel.Mapping.cs` beside each partial view model in a feature's `ViewModels/` folder (nested under it in the IDE): a SQL `Projection`, an in-memory `From`, and `ProjectTo<Name>ViewModel()` / `To<Name>ViewModel()` extensions. Write `Projection` or `From` in the view model to map it by hand, and that member is left out; with every mapping listed in `Common/Mappings/GeneratedMappings.cs`. A member with no source fails the build (`ELG009`–`ELG015`; rules are described on `Mapping.cs` in the kernel). All committed, don't edit. |
| `packages/dotnet/VerticalSlice.Build` | `VerticalSlice.App.targets`, imported at the end of an app's project file: references the kernel, generator and endpoint writer, and runs the writer before each compile. |
| `apps/api/tests/VerticalSlice.Api.Tests.Integration` | xUnit + `WebApplicationFactory` tests against the in-memory provider, plus the analyzer and generator tests (including a second, in-memory app built on the kernel: `SecondAppTests`). The tests that read SQL or the model use the app's database provider offline. `Database/` holds the tests only a real database can show (unique indexes, the version token, migrations): on SQLite they always run, on a temp file; on SQL Server and PostgreSQL they run when `DATABASE_TESTS_CONNECTION` names a server, as in CI's `database-*` job, and are skipped otherwise. |

Platform features included:
- **Auth**: email/password and OAuth (Google, Facebook, Twitter, Instagram, LinkedIn), JWT with refresh tokens, roles and permissions, and a rate-limited credential policy.
- **UserManagement**: register (`POST /api/v1/auth/register`), profile, activation, listing.
- **Organizations**: the tenant model. Every new user gets their own organization and is its admin.
- **FeatureManagement**: opt-in flags declared with `[FeatureFlag(key, kind)]`, with user and organization overrides and a kill switch, decided from an in-memory snapshot each server reloads within about 6 seconds of a change ([ADR 0005](docs/adr/0005-feature-flag-snapshot.md)). `GET /health/ready` answers 503 until the flags have loaded.
- **Caching**: versioned cache keys with invalidation events.

Pipeline (source-generated, no mediator library): access, validation ([guide](packages/dotnet/VerticalSlice.Kernel/Validation/README.md)), feature-gate and idempotency endpoint filters, validation and caching steps, each applied only where it fits; exception handlers; errors as values on every endpoint, checked for exhaustiveness at compile time ([guide](packages/dotnet/VerticalSlice.Kernel/Errors/README.md)); failures as ProblemDetails (RFC 9457); one Serilog event per request, with its name, status and timing, sent to Seq; Swagger/OpenAPI with strongly typed IDs as strings.

## API contract

Every endpoint follows the same rules, so a client handles them all one way. The OpenAPI document at `/swagger` describes each one, headers included, and `contracts/.spectral.yaml` lints it against these rules. The document is also committed, as [`contracts/openapi/api.json`](contracts/openapi/api.json), so a change to it shows in review and clients can generate from it.

**URLs.** Everything is under `/api/v1`, except `/health`. Paths are plural, kebab-case nouns (`/api/v1/todos/{id}`). An action that isn't plain CRUD is a POST to a sub-path (`POST /api/v1/todos/{id}/complete`). IDs are opaque strings. See [Versioning](#versioning) for how the contract changes.

**Success bodies are the resource itself**, in camelCase JSON, with no envelope. A member with no value is left out. Timestamps are UTC ISO 8601. Enums are strings, and more values can be added, so treat one you don't know as you would a missing one. Booleans are adjectives (`completed`, not `isCompleted`).

| Operation | Status | Body and headers |
|---|---|---|
| `GET` one | `200` | The resource, with `ETag`. `If-None-Match` with the current ETag gets `304` and no body |
| `GET` a list | `200` | `{ "data": [...], "nextCursor": "..." }`; `nextCursor` is left out on the last page |
| `POST` create | `201` | The resource, with `Location` and `ETag` |
| `PUT` replace | `200` | The resource |
| `PATCH` | `200` | The resource. The body is JSON Merge Patch: a member left out keeps its value, and `null` clears it. Any `Content-Type` but `application/merge-patch+json` is a 415 |
| `POST` action (`/activate`, `/complete`) | `200` | The resource in its new state. Repeating the action changes nothing and gets the same answer |
| Sign in, `POST /auth/refresh` | `200` | `{ accessToken, refreshToken, tokenType, expiresIn, ... , user }`. Refresh takes only the refresh token in its body, no access token, and each refresh token works once: store the new one |
| `DELETE`, logout | `204` | No body |

**Lists** take `limit` (default 20; more than 100 is lowered to 100), `cursor` (the previous page's `nextCursor`), `sort` (a field, with a leading `-` for descending) and, where a list has one, `q` for search. Cursors are opaque and signed. A cursor used with a different sort or filter, an unknown query parameter, or a `limit` below 1 is a 400.

**Errors** are `application/problem+json` (RFC 9457) with a stable `code` to branch on, and a `traceId` that equals the `Request-Id` response header:

```json
{
  "type": "/problems/todo.not_found",
  "title": "Todo not found",
  "status": 404,
  "detail": "No todo with id 'k5Yq2' exists in your organization.",
  "code": "todo.not_found",
  "traceId": "6f0c2b1d9a8e4f3b8c7d6e5f4a3b2c1d"
}
```

`title` is the same every time; `detail` says what happened this time and how to fix it. Field failures add `errors`, which maps each field to its messages. Every response documents its codes in OpenAPI, as an enum per status. The statuses are 400 (`request.invalid`, `request.malformed`, `paging.invalid_cursor`), 401 (with `WWW-Authenticate`), 403 (you can see it but may not do this), 404 (also for another organization's resources, so their existence isn't revealed), 405, 406 (`Accept` rules out JSON), 409, 412, 415, 422, 429 and 503 (both with `Retry-After`), and 500, which is always `server.error`. See the [errors guide](packages/dotnet/VerticalSlice.Kernel/Errors/README.md#on-the-wire).

**Headers.**

| Header | Direction | Meaning |
|---|---|---|
| `Request-Id` | response, always | The request's trace ID. Quote it when reporting a problem |
| `ETag` / `If-Match` | response / request | A resource's version (`"3"`). `PUT`, `PATCH` and `DELETE` take an optional `If-Match`; a version that's no longer current is a 412 |
| `If-None-Match` | request | On `GET`, answered with 304 when the resource hasn't changed |
| `Idempotency-Key` | request, `POST` and `PATCH`, except sign-in, refresh and registration | Optional, 1 to 255 characters. A retry with the same key and body within 24 hours gets the first response back with `Idempotent-Replayed: true`, and changes nothing. The same key with a different body is a 422. Keys are scoped to the caller. While the server's cache is down, a request with a key is a 503 `cache.unavailable`, and nothing runs |
| `Cache-Control: no-store`, `X-Content-Type-Options: nosniff` | response, always | API responses are never cached |
| `Retry-After` | response, on 429 and 503 | Seconds to wait before retrying |

**Tenancy** comes from the token, not the URL. Organizations, todos and roles are limited to the organizations the signed-in user is an active member of, and users to the people in them. Another organization's resource is a 404, the same as one that doesn't exist.

**Access.** Who may do what:

| Who | Can |
|---|---|
| Anyone signed in | Work with their organizations' todos, read the people in them, and edit or delete their own account (nobody else can) |
| An organization's admin | Add members, activate them, and set the organization's and its members' feature overrides. Whoever creates an organization is its admin |
| A system admin | Manage roles and permissions, use a feature's kill switch, and read every organization and user |

No endpoint makes someone a system admin. Run this on the server, for someone who has registered (`revoke-system-admin` undoes it):

```bash
dotnet VerticalSlice.Api.dll grant-system-admin person@example.com      # or: dotnet run -- grant-system-admin ...
```

With the in-memory database, set `DevDatabase__SystemAdmin__Email` and `DevDatabase__SystemAdmin__Password` instead, and the admin is created at startup.

**Seed data.** To try or measure the API at a realistic size, fill the database with made-up organizations, members, roles and todos (titles are real to-do items, from Microsoft's MS-LaTTE dataset). The same size always makes the same data, and running it again adds nothing:

```bash
dotnet run --project apps/api/src/VerticalSlice.Api -- seed large   # small, medium, large (default) or huge
```

| Size | Organizations | People | Todos |
|---|---|---|---|
| `small` | 20 | about 1,000 | 10,000 |
| `medium` | 100 | about 5,000 | 50,000 |
| `large` | 500 | about 25,000 | 250,000 |
| `huge` | 2,000 | about 100,000 | 1,000,000 |

Sign in as `seed.owner@example.com` (admin of the largest organization) or `seed.member@example.com`, with `DevDatabase__Seed__Password`, or with the password the command prints when that isn't set. With the in-memory database, set `DevDatabase__Seed__Size` and it's seeded at startup; but measure on SQL Server or PostgreSQL, since in-memory queries scan every row. It refuses to run in Production. See [ADR 0009](docs/adr/0009-seed-data.md).

### Versioning

`v1` only changes in ways existing clients don't notice. These are **additions**, and can ship at any time:

- a new endpoint, an optional request member or query parameter, or a new response member or header
- a new enum value, or a new error `code` on a status the endpoint already documents
- different wording in `title`, `detail` or `errors`: clients branch on `code`

So clients must ignore response members they don't know, and handle an unknown enum value or `code`.

These are **breaking**, and go in `/api/v2`, with `v1` still running beside it:

- removing or renaming an endpoint, operation ID, member, parameter, enum value or `code`
- changing a member's type or format, or what a value means
- making an optional member required, or adding a rule that refuses what was accepted
- changing a success status, a default (such as the page size) or who may call an endpoint

When `v2` replaces an endpoint, its `v1` answers carry `Deprecation: @<unix time>` (RFC 9745), `Link: <https://...>; rel="deprecation"` to the migration guide, and, once the date is set, `Sunset: <HTTP date>` (RFC 8594), at least six months after the deprecation. After that date it answers 410. Nothing is deprecated today, so no endpoint sends these.

`operations.txt` in the contract tests (`apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/`) lists every endpoint and its operation ID, and a test fails when one changes, because generated clients and AI agents name their methods after them. Building the API adds new endpoints to it; it never removes or rewrites a line, so a removed or renamed operation still fails the test.

**Accepted risk.** `POST /api/v1/auth/register` answers a taken email or phone number with 409 `user.details_taken`, which tells a caller that the account exists. It's kept because the sign-up form needs to say which field to change. The endpoint is rate-limited (20 requests per 10 seconds per IP) to slow down enumeration. A product that has to hide account existence should answer 202 and send the details by email instead.

**The OpenAPI document** is derived from the code: required members from each body's rules, security from `[Authorize]`, and an example of every body from its types. Put `[Example("...")]` on a member whose name and type don't suggest a value; a test names any that's missing. After changing an endpoint, write it to the committed contract with `bash apps/api/scripts/export-openapi.sh` and commit the diff; CI fails when the two differ (`tools/scripts/check-contracts.sh`). Lint it with `bash tools/scripts/lint-openapi.sh` (needs Node for `npx`).

## Run it

Every script works from any directory.

```bash
bash apps/api/scripts/start-app.sh                 # starts the database in Docker (none for SQLite), then the API at https://localhost:57293/swagger
bash apps/api/scripts/start-app.sh --db-mode local # use a database that's already running, or set DevDatabase__Provider=inmemory in apps/api/.env
bash apps/api/scripts/start-watch.sh               # dotnet watch
cd apps/api && docker compose up -d --build        # API + its database + Seq + Redis
```

`apps/api/.env` is generated by `dotnet new`; add email/OAuth settings to it when you need them. `dotnet run` (it searches up from the project folder) and `docker compose` both read it.

Tests, from the repo root:

```bash
dotnet test     # in this template repository, first: cp apps/api/tests/VerticalSlice.Api.Tests.Integration/.env.example apps/api/tests/VerticalSlice.Api.Tests.Integration/.env
```

## Add a feature

This is the one recipe for adding a slice or changing an endpoint; the other guides link here. `apps/api/src/VerticalSlice.Api/Features.Todos` is a complete example, and [its README](apps/api/src/VerticalSlice.Api/Features.Todos/README.md) says what each file is for.

1. **Write the slice.** Copy `Features.Todos` to `Features.<Feature>` and rename it. The namespace must be `VerticalSlice.Api.Features.<Feature>.*`. To put a request behind a flag, add its key as a `const` to `Features.<Feature>/FeatureKeys.cs` (a `partial class FeatureKeys` with one nested class per feature, as `Routes` has) and give the request `[FeatureFlag(FeatureKeys.<Feature>.<Name>, FeatureKind.Release)]`. The value is stored, so never change it once shipped; renaming the constant is safe. A literal key fails the build (`ELG024`). Each request is a public record with a route attribute (`[Query]`, `[CreateCommand]`, `[ActionCommand]`, `[UpdateCommand]`, `[PatchCommand]` or `[DeleteCommand]`) and `[Authorize]` or `[AllowAnonymous]`. Its handler implements `IRequestHandler<TRequest, Outcome<TValue, ...errors>>`. Expected failures are sealed records in `<Feature>Errors.cs` ([errors guide](packages/dotnet/VerticalSlice.Kernel/Errors/README.md#adding-an-endpoint-this-way)), input rules go on the request or DTO through `IValidatable` ([validation guide](packages/dotnet/VerticalSlice.Kernel/Validation/README.md)), and checks that need the database go in the handler.

   Say what the endpoint does in a doc comment above the request's attributes. The build publishes it in the OpenAPI document, so write it for clients, and use `//` for notes to developers:

   ```csharp
   /// <summary>List an organization's members</summary>
   /// <remarks>
   /// Filter by <paramref name="Status"/>: <see cref="OrganizationUserStatus"/>. Another organization is a 404
   /// <see cref="OrganizationErrors.NotFound"/>.
   /// </remarks>
   /// <param name="Status">Leave it out for all of them.</param>
   [Authorize]
   [Query(Routes.Organizations.Members)]
   ```

   Link names instead of typing them: the editor can follow and rename them, and clients see their own name for each one.

   | Link to | Clients see |
   |---|---|
   | A parameter or property | The name it's sent with: `nextCursor` |
   | An enum, or one of its members | Its values: `Pending, Active, Inactive or Suspended`, or the member's name |
   | A constant | Its value |
   | Another request | Its method and route: `GET /api/v1/todos` |
   | An error | Its code: `organization.not_found` |
   | Anything, with text inside the link | That text |

   `<c>` and `<para>` work too. Anything else fails the build (`ELG025`), as does missing text. `cursor`, `limit`, `sort`, `q` and IDs are described already and need no `<param>`. Every endpoint is documented this way, and a test fails if one puts its text in the attribute (`summary:` and `description:`) instead. `OrganizationMemberGetListQuery` is the full example.
2. **Build:** `dotnet build`. Fix every `ELG`/`ET` diagnostic it reports; never suppress the `ET` ones.
3. **Commit what the build writes**, in the same change: `Features.<Feature>/<Feature>Endpoints.cs`, `Common/Pipeline/EndpointMappings.cs`, each `ViewModels/<Name>ViewModel.Mapping.cs` and `Common/Mappings/GeneratedMappings.cs`. Don't edit them by hand. CI builds and fails if any of them changes.
4. **Add a migration** if an entity or its configuration changed. From `apps/api/src/VerticalSlice.Api/` (`dotnet tool restore` installs `dotnet-ef` from the repo's tool manifest):

   ```bash
   dotnet ef migrations add <Name> --output-dir Common/Persistence/Migrations
   ```

   The app applies migrations when it starts, so there's no `dotnet ef database update` step. `PersistenceTests` fails until the migrations match the model. Never edit or delete a committed migration: add another. In this template repository, which keeps migrations for every database, run `bash apps/api/scripts/add-migration.sh <Name>` from the repo root instead: it adds one for each.
5. **Freeze the operation IDs.** The build adds a `METHOD /route OperationId` line for each new endpoint to `apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/operations.txt`; commit it. Renaming or removing a line is a breaking change (see [Versioning](#versioning)).
6. **Update the contract.** Building the API rewrites `contracts/openapi/api.json` (on Windows, run `bash apps/api/scripts/export-openapi.sh` yourself). Review the diff: it's what clients see. Commit it with the change.
7. **Test it.** Add tests under `apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/<Feature>/` (see `TodoCrudTests`). Before the first run in this repository: `cp apps/api/tests/VerticalSlice.Api.Tests.Integration/.env.example apps/api/tests/VerticalSlice.Api.Tests.Integration/.env`. Then run `dotnet test` from the repo root.
   Every request also states its promises: who can see what it's about, who may send it, and what it does (`IHasRequestPromises`; see `TodoCompleteCommand`). An entity can state what stays true in a `<Entity>.Promises.cs` partial (see `Todo.Promises.cs`). Property-based tests send each request as five different callers about generated entities, and check the answers against the promises. Each type's promises are listed in its snapshot, `Features/Contract/Promises/<Type>.txt`. Running the tests outside CI adds new promises to it: commit them. A line that's no longer true fails until a person approves removing it. State every row a request saves, everyone it emails and every error its handler returns: a test fails for one left out, and names it. Each statement must be extremely easy to read; if one isn't, ask whether to reword it or add a better word. A comment on `Promises` fails the build (`ELG029`); give a reason as `because:`. [ADR 0010](docs/adr/0010-promises.md) explains it.
8. **Optionally**, copy the `04 Todos` folder in the [Postman journeys](#postman) for the new feature.

[`apps/api/ARCHITECTURE.md`](apps/api/ARCHITECTURE.md) documents the architecture and generated code in detail. Something every app should have (a new error kind, a pipeline primitive, an HTTP convention) belongs in `packages/dotnet/VerticalSlice.Kernel`, not in an app's `Common/`.

## Add an app

A frontend, a BFF or another service is a new folder under `apps/`; nothing that exists moves.

**A .NET app** (a BFF, a worker, a second API):

1. Create `apps/<app>/src/VerticalSlice.<App>/` and `apps/<app>/tests/`. In the project file, after everything else:

   ```xml
   <Import Project="$(RepoRoot)packages/dotnet/VerticalSlice.Build/VerticalSlice.App.targets" />
   ```

   That brings the kernel, the analyzers and generators, and the endpoint writer. Generated code goes in the app's own root namespace. Call `AddVerticalSliceKernel()`, `AddGeneratedPipelines()` and the other `AddGenerated*()` registrations in `Program.cs`, as `apps/api` does. `SecondAppTests` shows the smallest app that builds.
2. Add both projects to `VerticalSlice.slnx` under an `/apps/<app>/` folder.
3. Give it `apps/<app>/docker/Dockerfile` with the repo root as its build context, as `apps/api/docker/Dockerfile` does.
4. If it serves HTTP: give it `apps/<app>/scripts/export-openapi.sh <output>` and commit `contracts/openapi/<app>.json`. `tools/scripts/check-contracts.sh` finds it by that convention.
5. Copy `.github/workflows/api.yml` to `<app>.yml` and change its `paths:` and names.

**A JavaScript app** (a web frontend): put it in `apps/web/`, add the root `package.json` and `pnpm-workspace.yaml` (`packages: ["apps/*", "packages/ts/*"]`) if they don't exist yet, and generate its API client from `contracts/openapi/api.json` into `packages/ts/api-client/`, so a contract change shows up as a compile error in the frontend. Add `apps/web/` to `.dockerignore` exceptions only if its image needs it, and give it its own workflow.

## CI, API docs and infra

- `.github/workflows/api.yml`: runs when `apps/api`, `packages/dotnet`, `contracts`, `postman` or the root build files change. It builds, checks the generated endpoints are committed and tests; checks `contracts/openapi/api.json` matches what the API serves and lints it against `contracts/.spectral.yaml` (Spectral); then lints the Postman journeys and runs them against the API (no Postman account needed). Each app has its own workflow, filtered to its own paths. If you make these checks required in branch protection, a pull request that touches none of an app's paths never gets its checks: require a job that always runs, or use a ruleset that skips missing checks.
- `.github/workflows/sync-postman.yml`: after the API workflow passes on `main`, publishes to Postman. See below.
- `infra/pulumi/`: a placeholder Pulumi (Go) stack for Azure SQL and App Service. Set `pulumi config set --secret sqlAdminPassword ...`, change the module path in `go.mod`, and review it before deploying.
- `docs/adr/`: why things are the way they are. `docs/research/`: the research behind the API contract and feature flags.

## Postman

`postman/collections/VerticalSlice Journeys` holds the user journeys as runnable flows, one folder per flow (registration and login, tokens, profile, todos, account lifecycle, permissions). They mirror `apps/api/tests/VerticalSlice.Api.Tests.Integration/Journeys`, but run over HTTP. Each folder registers its own user, so any folder runs on its own.

```bash
bash apps/api/scripts/run-journeys.sh                    # starts the API in memory, runs every journey, stops it
bash apps/api/scripts/run-journeys.sh -i "04 Todos"      # one folder
JOURNEYS_BASE_URL=https://localhost:57293 JOURNEYS_ADMIN_EMAIL=... JOURNEYS_ADMIN_PASSWORD=... \
    bash apps/api/scripts/run-journeys.sh                # an API that's already running, with a system admin's sign-in for `06 Permissions`
```

When you add a feature, copy the `04 Todos` folder. `postman collection lint "postman/collections/VerticalSlice Journeys"` checks the files.

**Load tests.** `postman/collections/VerticalSlice Load` holds simulated user sessions, run by many virtual users at once with `postman performance run`. Each virtual user is one user: it signs up and signs in once, then repeats a Todo session (list open todos, create, open, edit, complete, list completed, delete) as fast as the API answers. A run fails when the 95th percentile response time is over 500 ms or more than 1% of requests fail.

```bash
bash apps/api/scripts/run-load.sh smoke   # 2 users for 1 minute: checks the wiring
bash apps/api/scripts/run-load.sh         # load: 2 → 20 users, then holds, over 3 minutes
bash apps/api/scripts/run-load.sh spike   # 2 → 30 → 2 users, for sudden surges
LOAD_BASE_URL=https://staging.example.com bash apps/api/scripts/run-load.sh   # a deployed API (writes data there)
```

By default the API runs as a Release build with the in-memory database, so the numbers show how the API's own code scales, not SQL Server. Every virtual user shares this machine's IP, and sign-up and sign-in are limited to 20 requests per 10 seconds per IP: the profiles add users slowly enough to stay under that. The load generator runs on the same machine, so at high load it competes with the API for CPU. Add a session for a new feature as a folder after `02 Todo session`.

**Keeping Postman live.** After the API workflow passes on `main`, `sync-postman.yml`:
1. publishes the committed OpenAPI spec (`contracts/openapi/api.json`) and syncs the reference collection Postman generates from it (one request per endpoint; removed endpoints are removed). It needs the `POSTMAN_WORKSPACE_ID` variable and the `POSTMAN_API_KEY` secret, and is skipped without them.
2. pushes `postman/` (the journeys and environments) with `postman workspace push`. This needs a one-time binding, committed, so pushes update the same collections instead of creating copies:

   ```bash
   postman login
   postman workspace connect-git <workspace id>     # writes .postman/resources.yaml
   postman workspace push -m "Add the journeys"     # first push records which workspace collection is which
   git add .postman/resources.yaml postman && git commit -m "Bind the Postman workspace"
   ```

   Until `.postman/resources.yaml` is committed, this step only logs a notice.

## Known follow-ups

Carried over from the source project, left as-is:
- Some namespaces don't match folders (Auth entities and DTOs live in `...UserManagement.*`).
- Redis is in docker-compose and `.env` but isn't wired up. The distributed cache is in-memory.

## License

Project-authored material is licensed under the [Apache License 2.0](LICENSE). See [NOTICE](NOTICE) for attribution. Third-party material with separate licenses, including the MS-LaTTE seeding data, remains under its own terms.
