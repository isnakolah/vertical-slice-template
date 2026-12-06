# VerticalSlice

A `dotnet new` template for a .NET 11 vertical-slice Web API, extracted from a production codebase with the product domain removed. A **Todos** slice stands in as the placeholder for your first feature.

## Use the template

```bash
dotnet new install ~/dev/vertical-slice-template     # or the repo URL / path
dotnet new vertical-slice -n Acme                     # creates ./Acme with Acme.sln, Acme.Api, ...
```

`VerticalSlice` is replaced everywhere: in project and folder names, namespaces, and strings. The lowercase `verticalslice` (database, container, network) and uppercase `VERTICALSLICE` (env var prefixes) forms are replaced too. Project GUIDs are regenerated.

Secrets are placeholders in the `.env.example` files (values containing `replaced-by-dotnet-new`). `dotnet new` replaces each with a random value and writes a ready-to-run `.env` beside each example, so a new project runs without setup. The placeholders are valid on their own, so this repository also runs after `cp .env.example .env`. They're for local development only: set real secrets in each deployed environment. The generated `.env.example` holds the same dev values as `.env`.

To update the installed template after changing it: `dotnet new install ~/dev/vertical-slice-template --force`.

## What's inside

| Project | Purpose |
|---|---|
| `VerticalSlice.Api` | The API. Features live in `Features.*` folders; shared plumbing in `Common/`. |
| `VerticalSlice.Api.Generator` | Roslyn source generator: one pipeline per request (replaces MediatR), and validators for `IValidatable` requests and DTOs, registrations for handlers, EF configurations, options, cache key builders and the feature-flag manifest; strongly typed IDs; the `Outcome<...>`/`Errors<...>` unions and the analyzer rules `ET0001`–`ET0014` for errors as values and declared access; build diagnostics `ELG001`–`ELG008` (`ELG005` comes from the endpoint writer), and `ELG016`: DTO is written in capitals in every name (`LoginResponseDTO`, `UserCreateRequestDTO`, `userDTO`); `ELG017`–`ELG019`: view models end in `ViewModel` and implement `IViewModel<TEntity>`, requests never take one, and they hold only values or other view models. |
| `VerticalSlice.Api.EndpointWriter` | Runs before compile and writes each feature's minimal API mappings to `Features.<Feature>/<Feature>Endpoints.cs`, plus `Common/Pipeline/EndpointMappings.cs`. Also writes `<Name>ViewModel.Mapping.cs` beside each partial view model in a feature's `ViewModels/` folder (nested under it in the IDE): a SQL `Projection`, an in-memory `From`, and `ProjectTo<Name>ViewModel()` / `To<Name>ViewModel()` extensions. Write `Projection` or `From` in the view model to map it by hand, and that member is left out; with every mapping listed in `Common/Mappings/GeneratedMappings.cs`. A member with no source fails the build (`ELG009`–`ELG015`; rules are described on `Common/Mappings/Mapping.cs`). All committed, don't edit. |
| `VerticalSlice.Api.Tests.Integration` | xUnit + `WebApplicationFactory` tests against the in-memory provider. |

Platform features included:
- **Auth**: email/password and OAuth (Google, Facebook, Twitter, Instagram, LinkedIn), JWT with refresh tokens, roles and permissions, and a rate-limited credential policy.
- **UserManagement**: register (`POST /api/v1/auth/register`), profile, activation, listing.
- **Organizations**: the tenant model. Every new user gets their own organization and is its admin.
- **FeatureManagement**: a flag for every request, with user and organization overrides and a kill switch.
- **Caching**: versioned cache keys with invalidation events.

Pipeline (source-generated, no mediator library): access, validation ([guide](VerticalSlice.Api/Common/Validation/README.md)), feature-gate and idempotency endpoint filters, validation and caching steps, each applied only where it fits; exception handlers; errors as values on every endpoint, checked for exhaustiveness at compile time ([guide](VerticalSlice.Api/Common/Errors/README.md)); failures as ProblemDetails (RFC 9457); one Serilog event per request, with its name, status and timing, sent to Seq; Swagger/OpenAPI with strongly typed IDs as strings.

## API contract

Every endpoint follows the same rules, so a client handles them all one way. The OpenAPI document at `/swagger` describes each one, headers included, and `.spectral.yaml` lints it against these rules.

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

`title` is the same every time; `detail` says what happened this time and how to fix it. Field failures add `errors`, which maps each field to its messages. Every response documents its codes in OpenAPI, as an enum per status. The statuses are 400 (`request.invalid`, `request.malformed`, `paging.invalid_cursor`), 401 (with `WWW-Authenticate`), 403 (you can see it but may not do this), 404 (also for another organization's resources, so their existence isn't revealed), 405, 406 (`Accept` rules out JSON), 409, 412, 415, 422, 429 and 503 (both with `Retry-After`), and 500, which is always `server.error`. See the [errors guide](VerticalSlice.Api/Common/Errors/README.md#on-the-wire).

**Headers.**

| Header | Direction | Meaning |
|---|---|---|
| `Request-Id` | response, always | The request's trace ID. Quote it when reporting a problem |
| `ETag` / `If-Match` | response / request | A resource's version (`"3"`). `PUT`, `PATCH` and `DELETE` take an optional `If-Match`; a version that's no longer current is a 412 |
| `If-None-Match` | request | On `GET`, answered with 304 when the resource hasn't changed |
| `Idempotency-Key` | request, `POST` and `PATCH`, except sign-in, refresh and registration | Optional, 1 to 255 characters. A retry with the same key and body within 24 hours gets the first response back with `Idempotent-Replayed: true`, and changes nothing. The same key with a different body is a 422. Keys are scoped to the caller |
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

`operations.txt` in the contract tests lists every endpoint and its operation ID, and a test fails when one changes, because generated clients and AI agents name their methods after them.

**Accepted risk.** `POST /api/v1/auth/register` answers a taken email or phone number with 409 `user.details_taken`, which tells a caller that the account exists. It's kept because the sign-up form needs to say which field to change. The endpoint is rate-limited (20 requests per 10 seconds per IP) to slow down enumeration. A product that has to hide account existence should answer 202 and send the details by email instead.

**The OpenAPI document** is derived from the code: required members from each body's rules, security from `[Authorize]`, and an example of every body from its types. Put `[Example("...")]` on a member whose name and type don't suggest a value; a test names any that's missing. Lint it locally with `bash VerticalSlice.Api/scripts/lint-openapi.sh` (needs Node for `npx`).

## Run it

```bash
cd VerticalSlice.Api                 # .env is generated by dotnet new; add email/OAuth settings when you need them
bash scripts/start-app.sh               # starts SQL Server in Docker, then the API at https://localhost:57293/swagger
bash scripts/start-app.sh --db-mode local   # use an existing SQL Server, or set DevDatabase__Provider=inmemory in .env
bash scripts/start-watch.sh             # dotnet watch
docker compose up -d --build         # API + SQL Server + Seq + Redis
```

Tests (from the solution root):

```bash
dotnet test     # in this template repository, first: cp VerticalSlice.Api.Tests.Integration/.env.example VerticalSlice.Api.Tests.Integration/.env
```

## Add a feature

This is the one recipe for adding a slice or changing an endpoint; the other guides link here. `VerticalSlice.Api/Features.Todos` is a complete example, and [its README](VerticalSlice.Api/Features.Todos/README.md) says what each file is for.

1. **Write the slice.** Copy `Features.Todos` to `Features.<Feature>` and rename it. The namespace must be `VerticalSlice.Api.Features.<Feature>.*`, because feature flag keys come from it. Each request is a public record with a route attribute (`[Query]`, `[CreateCommand]`, `[ActionCommand]`, `[UpdateCommand]`, `[PatchCommand]` or `[DeleteCommand]`) and `[Authorize]` or `[AllowAnonymous]`. Its handler implements `IRequestHandler<TRequest, Outcome<TValue, ...errors>>`. Expected failures are sealed records in `<Feature>Errors.cs` ([errors guide](VerticalSlice.Api/Common/Errors/README.md#adding-an-endpoint-this-way)), input rules go on the request or DTO through `IValidatable` ([validation guide](VerticalSlice.Api/Common/Validation/README.md)), and checks that need the database go in the handler.
2. **Build:** `dotnet build`. Fix every `ELG`/`ET` diagnostic it reports; never suppress the `ET` ones.
3. **Commit what the build writes**, in the same change: `Features.<Feature>/<Feature>Endpoints.cs`, `Common/Pipeline/EndpointMappings.cs`, each `ViewModels/<Name>ViewModel.Mapping.cs` and `Common/Mappings/GeneratedMappings.cs`. Don't edit them by hand. CI builds and fails if any of them changes.
4. **Add a migration** if an entity or its configuration changed. From `VerticalSlice.Api/` (needs `dotnet tool install --global dotnet-ef`):

   ```bash
   dotnet ef migrations add <Name> --output-dir Common/Persistence/Migrations
   ```

   The app applies migrations when it starts, so there's no `dotnet ef database update` step. `PersistenceTests` fails until the migrations match the model. Never edit or delete a committed migration: add another.
5. **Freeze the operation IDs.** Add one line per new endpoint, `METHOD /route OperationId`, to `VerticalSlice.Api.Tests.Integration/Features/Contract/operations.txt`, keeping it sorted. Renaming or removing a line is a breaking change (see [Versioning](#versioning)).
6. **Test it.** Add tests under `VerticalSlice.Api.Tests.Integration/Features/<Feature>/` (see `TodoCrudTests`). Before the first run in this repository: `cp VerticalSlice.Api.Tests.Integration/.env.example VerticalSlice.Api.Tests.Integration/.env`. Then run `dotnet test` from the solution root.
7. **Optionally**, copy the `04 Todos` folder in the [Postman journeys](#postman) for the new feature.

[`VerticalSlice.Api/ARCHITECTURE.md`](VerticalSlice.Api/ARCHITECTURE.md) documents the architecture and generated code in detail.

## CI, API docs and infra

- `.github/workflows/ci.yml`: build, check the generated endpoints are committed, test, lint the OpenAPI document against the API contract (Spectral, `.spectral.yaml`), then lint the Postman journeys and run them against the API (no Postman account needed).
- `.github/workflows/sync-postman.yml`: after CI passes on `main`, publishes to Postman. See below.
- `.infra/`: a placeholder Pulumi (Go) stack for Azure SQL and App Service. Set `pulumi config set --secret sqlAdminPassword ...`, change the module path in `go.mod`, and review it before deploying.

## Postman

`postman/collections/VerticalSlice Journeys` holds the user journeys as runnable flows, one folder per flow (registration and login, tokens, profile, todos, account lifecycle, permissions). They mirror `VerticalSlice.Api.Tests.Integration/Journeys`, but run over HTTP. Each folder registers its own user, so any folder runs on its own.

```bash
bash VerticalSlice.Api/scripts/run-journeys.sh                    # starts the API in memory, runs every journey, stops it
bash VerticalSlice.Api/scripts/run-journeys.sh -i "04 Todos"      # one folder
JOURNEYS_BASE_URL=https://localhost:57293 JOURNEYS_ADMIN_EMAIL=... JOURNEYS_ADMIN_PASSWORD=... \
    bash VerticalSlice.Api/scripts/run-journeys.sh                # an API that's already running, with a system admin's sign-in for `06 Permissions`
```

When you add a feature, copy the `04 Todos` folder. `postman collection lint "postman/collections/VerticalSlice Journeys"` checks the files.

**Load tests.** `postman/collections/VerticalSlice Load` holds simulated user sessions, run by many virtual users at once with `postman performance run`. Each virtual user is one user: it signs up and signs in once, then repeats a Todo session (list open todos, create, open, edit, complete, list completed, delete) as fast as the API answers. A run fails when the 95th percentile response time is over 500 ms or more than 1% of requests fail.

```bash
bash VerticalSlice.Api/scripts/run-load.sh smoke   # 2 users for 1 minute: checks the wiring
bash VerticalSlice.Api/scripts/run-load.sh         # load: 2 → 20 users, then holds, over 3 minutes
bash VerticalSlice.Api/scripts/run-load.sh spike   # 2 → 30 → 2 users, for sudden surges
LOAD_BASE_URL=https://staging.example.com bash VerticalSlice.Api/scripts/run-load.sh   # a deployed API (writes data there)
```

By default the API runs as a Release build with the in-memory database, so the numbers show how the API's own code scales, not SQL Server. Every virtual user shares this machine's IP, and sign-up and sign-in are limited to 20 requests per 10 seconds per IP: the profiles add users slowly enough to stay under that. The load generator runs on the same machine, so at high load it competes with the API for CPU. Add a session for a new feature as a folder after `02 Todo session`.

**Keeping Postman live.** After CI passes on `main`, `sync-postman.yml`:
1. publishes the OpenAPI spec and syncs the reference collection Postman generates from it (one request per endpoint; removed endpoints are removed). It needs the `POSTMAN_WORKSPACE_ID` variable and the `POSTMAN_API_KEY` secret, and is skipped without them.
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
- FluentAssertions 8 also needs a license for commercial use.
- Some namespaces don't match folders (Auth entities and DTOs live in `...UserManagement.*`). Changing them changes feature flag keys.
- Redis is in docker-compose and `.env` but isn't wired up. The distributed cache is in-memory.
