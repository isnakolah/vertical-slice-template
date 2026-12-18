# Architecture

How the API is built, and the commands for working on it, for anyone changing this code. Adding a feature or an endpoint has its own step-by-step recipe: [Add a feature](../../README.md#add-a-feature) in the root README.

**Where code lives.** This app is `src/VerticalSlice.Api`. What any app in the repo would need is in [`packages/dotnet/VerticalSlice.Kernel`](../../packages/dotnet/VerticalSlice.Kernel): errors and outcomes, the request and pipeline contracts, validation, HTTP conventions (results, ETags, paging, idempotency headers), strongly typed IDs and the OpenAPI filters. What only this app has stays here: features in `Features.*`, and in `Common/` one folder per capability (`Identity`, `Persistence`, `Caching`, `Email`, `Pipeline`, `Http`, `Mappings`, `Configuration`). The rule: if a BFF beside this API would want it unchanged, it belongs in the kernel; if it knows about this app's users, database or features, it stays here. The project file imports `packages/dotnet/VerticalSlice.Build/VerticalSlice.App.targets`, which wires in the kernel, the generator and the endpoint writer.

The commands below run from `apps/api/`; the scripts work from any directory.

## Common Development Commands

### Application Management
```bash
# Start the application, with its database in Docker (SQLite needs none)
./scripts/start-app.sh

# Start with file watching and hot reload (Ctrl+R)
./scripts/start-watch.sh

# Start with an empty database (drops it; startup migrates a new one)
./scripts/start-app.sh --new-db

# Build the application
dotnet build

# Clean build artifacts
dotnet clean

# Run the tests (from the solution root)
dotnet test
```

### Docker & Database
```bash
# Start all Docker services (the API, its database, Seq, Redis)
docker compose up -d

# Stop all Docker services
docker compose down

# Drop the development database
./scripts/db-reset.sh
```

### EF Core Migrations
Run from `apps/api/src/VerticalSlice.Api/` (`dotnet tool restore` installs `dotnet-ef` from the repo's tool manifest). The app applies pending migrations when it starts, so there's no `database update` step.
```bash
# Add a new migration
dotnet ef migrations add <MigrationName> --output-dir Common/Persistence/Migrations

# Remove the last migration, only if it hasn't been committed
dotnet ef migrations remove

# List all migrations
dotnet ef migrations list
```

### Port & Process Management
```bash
# Kill process on port 57293 (application default port)
lsof -ti:57293 | xargs kill -9

# Stop the application
pkill -f "dotnet.*VerticalSlice.Api"
```

## Architecture Overview

### Vertical Slice + Clean Architecture Pattern
- **Features.\*** folders organize code by feature/domain (UserManagement, Organizations, Auth, etc.)
- Each feature contains Commands, Queries, DTOs (request bodies), ViewModels (responses read from entities), Entities, Events, and their Handlers
- No mediator library: each request gets a generated pipeline, `IRequestPipeline<TRequest, TResponse>`, that calls its one handler. Endpoints inject it, and so do handlers that send another request in-process.
- Cross-cutting steps are listed once, in `Common/Pipeline/PipelineConfiguration.cs`, and each applies only to the requests it fits (see [Cross-cutting steps](#cross-cutting-steps))

### Core Components
**Common/** holds this app's plumbing, one folder per capability. What any app would share (errors, the pipeline contracts, route attributes, HTTP conventions) is in the kernel instead.
  - `Caching/` - the cache adapter (`GetStringOrErrorAsync` and friends, `CacheErrors`), cache-key versions and the events that invalidate them
  - `Configuration/` - service registration (`ServiceRegistrationExtensions`)
  - `Email/` - `EmailService`, its settings and `EmailErrors`
  - `Http/` - the shared `Routes` class each feature's `Routes.cs` extends
  - `Identity/` - the signed-in user (`ICurrentUserService`), who may do what (`ICurrentUserAccess`), and the `grant-system-admin` command
  - `Mappings/` - `GeneratedMappings.cs`, written by the endpoint writer
  - `Persistence/` - `ApplicationDbContext`, the EF adapters (`FirstOrErrorAsync`, `SaveChangesOrErrorAsync`), `PersistenceErrors`, query filters and migrations
  - `Pipeline/` - `PipelineConfiguration.cs` (which filters and steps run), the filters and steps themselves, request logging, and the written `EndpointMappings.cs`
  - `Seeding/` - the `seed` command, which fills a database with made-up organizations, members and todos (see [ADR 0009](../../docs/adr/0009-seed-data.md)), and the to-do titles it uses

### Command/Query Pattern
- A request is a plain record with a route attribute; its handler implements `IRequestHandler<TRequest, Outcome<TValue, ...errors>>`
- Input rules live on the request or DTO itself: implement `IValidatable` (see Validation below). Checks that need the database live in the handler: a missing record is a 404, a taken value a 409
- Endpoints are generated at build time from attributes: `[CreateCommand]`, `[UpdateCommand]` (PUT), `[PatchCommand]`, `[ActionCommand]`, `[DeleteCommand]`, `[Query]`
- Keep the structure flat: a handler writes its whole query inline. Don't extract filters or scopes into feature-level helpers such as `VisibleTodos` or `OrganizationsOf`, even when several handlers repeat them. `PageAsync` is the one shared query helper. The exceptions are soft delete and tenancy, which every query gets from named query filters (see Query Filters below), so handlers don't write them.

### Validation
The full guide, covering every rule, keys and messages, extending, testing and troubleshooting, is
[the validation guide](../../packages/dotnet/VerticalSlice.Kernel/Validation/README.md). In short, a request or DTO checks its own values by implementing `IValidatable`:

```csharp
public sealed record UserCreateDTO : IValidatable
{
    public string FirstName { get; init; } = "";
    public SensitiveString Email { get; init; } = "";
    public SensitiveString Password { get; init; } = "";
    public DateOnly? EndDate { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(FirstName).NotEmpty().MaxLength(50);       // "First name must not be empty."
        rules.For(Email, label: "Email address").NotEmpty().Email();
        rules.For(Password).Password();                      // reports every unmet requirement
        rules.For(EndDate).After(rules.Today);               // the clock comes from IDateTimeService

        if (IsCompany)                                       // conditions are plain C#
            rules.For(CompanyName).NotEmpty();
    }
}
```

- **Messages** are the field's label plus the rule's requirement. Pass `message:` to a built-in rule to replace the sentence, or `label:` when the property name doesn't read well. `Must` has no text of its own, so its `message:` is what follows the label. Messages never include values, so a `SensitiveString` can't leak.
- **One error per field**: a chain stops at its first failure. Policies built with `CheckAll`, such as `Password()`, report every unmet requirement instead.
- **Generated, not written**: for each type with rules, the generator writes a validator that checks non-nullable reference members for null ("Title is required."), runs the rules of nested `IValidatable` members and collection items, then the type's own `Validate`. Error keys are JSON paths (`address.city`, `tags[2]`). A request's `[FromBody]` member is left out, because it's the JSON body.
- **Rules that need the database** belong in the handler, never in `Validate`, and are returned as errors (see the [errors guide](../../packages/dotnet/VerticalSlice.Kernel/Errors/README.md)). A missing record: `FirstOrErrorAsync` with the feature's not-found error (404). A taken value: one query for every unique value, each clash added to a `Rules`, then one error that implements `IHasFieldErrors`, such as `new UserErrors.DetailsTaken(clashes.Errors)` (409, keyed like the 400).
- **Your own rules** are extension methods on `Field<T>`, written like those in the kernel's `Validation/StringRules.cs`: return the field when it passes, and call `Fail` (which builds the message) only when it doesn't.
- **Outside HTTP**: `Validation.Check(obj)` runs the same validator. In tests, `errors.ShouldHaveError("title", "Title must not be empty.")` (see `Tests.Integration/ValidationRules`, where `FeatureRulesTests` covers every feature's rules). For a 400 or 409 over HTTP, `response.ReadValidationProblemAsync()`.
- **Responses**: a broken rule is a 400 `application/problem+json` with code `request.invalid` and `errors` keyed by field. Every failure is ProblemDetails with `code` and `traceId` (the API contract is in the root README).
- **Cost**: validating a valid request allocates only its `Rules` (a test guards this). Keys, labels and messages are only built for failures.

### Cross-cutting steps
There are two kinds, both listed in `Common/Pipeline/PipelineConfiguration.cs` in the order they run:

- **Endpoint filters** (`[assembly: EndpointFilters(...)]`) are minimal API `IEndpointFilter`s with one type parameter, the request. They only run for HTTP calls. Today: `SystemAdminFilter<T>` and `SelfOrAdminFilter<T>` (who may call it), `UnknownQueryParametersFilter<T>`, `ValidationFilter<T>`, `FeatureGateFilter<T>` (only on a request with `[FeatureFlag]`) and `IdempotencyFilter<T>`. One that can answer instead of the handler returns an error's `ToProblem()` and declares it with `[FailsWith]`, so the endpoints it wraps document it.
- **Pipeline steps** (`[assembly: PipelineSteps(...)]`) implement `IPipelineStep<TRequest, TResponse>`. They also run when a handler sends another request in-process. Today: `ServerErrorLoggingStep<,>` (logs the specific error behind a 500, which the client only sees as `server.error`), `ValidationStep<,>` (answers with `RequestErrors.Invalid`, the same 400) and `CachingStep<,>`. The generator nests them around the handler, first listed outermost.

A filter or step applies to a request only when the request satisfies the step's generic constraints (`where TRequest : IMyMarker`, `class`, `struct`, `new()`, or a constraint mentioning `TResponse`), and, if the step has `[AppliesWhenImplemented(typeof(X<>))]`, when the project has a concrete `X<TheRequest>`. With `[AppliesWhenValidated]`, it applies when the request or a member, at any depth, is `IValidatable`; with `[AppliesWhenAttributed(typeof(A))]`, when the request carries `[A]` (how `FeatureGateFilter` wraps only flagged requests). That's how `ValidationFilter` and `ValidationStep` only wrap requests with rules, and `CachingStep` only requests with an `ICacheKeyBuilder<T>`. Both tools use the same checks (`packages/dotnet/VerticalSlice.Generator/StepApplicability.cs` and `ValidatedTypes.cs`), so nothing is decided at runtime.

To add a step: write the class, constrain it (or add `[AppliesWhenImplemented]`), list it in `PipelineConfiguration.cs`, build, and commit the regenerated endpoint files.

**Feature flags** are opt-in: a request carries `[FeatureFlag(FeatureKeys.<Feature>.<Name>, kind)]` or is never gated, and one marked `IControlPlaneRequest` (sign-in, refresh, logout, the feature endpoints) can't carry one. Each server holds every flag in an immutable `FeatureSnapshot` and the gate decides from it with `FeatureRules.Decide`, with no I/O. Any save that changes a `Feature` or `FeatureOverride` writes a new token to the `FeatureConfigurationVersion` row in the same transaction; `FeatureSnapshotLoader` reads that row every `FeatureFlags:PollInterval` and reloads when it moved, and the toggle handlers reload at once. A failed read keeps the last snapshot; before the first load, flags take their declared default and `/health/ready` answers 503. [ADR 0005](../../docs/adr/0005-feature-flag-snapshot.md) has the reasoning.

Domain events are raised on entities (`IHasDomainEvent`) and published after `SaveChangesAsync` through `IEventPublisher`. The generated publisher runs each event's handlers in parallel on a background task with its own scope; failures are logged, never returned to the client.

### Database Migrations
The app applies EF migrations from `Common/Persistence/Migrations` at startup, so a schema change needs a migration: `dotnet ef migrations add <Name> --project VerticalSlice.Api --startup-project VerticalSlice.Api --output-dir Common/Persistence/Migrations`. A test fails if the model and migrations differ. The in-memory provider has no migrations and uses `EnsureCreated`.

The database is the one chosen with `dotnet new vertical-slice --database` (SQL Server, PostgreSQL or SQLite); `DatabaseProvider.Name` says which. The migrations start from one `Initial` migration made for it. Where the databases differ, the code says so in `#if (UseSqlServer)`-style blocks, which the template resolves when it makes the app ([ADR 0008](../../docs/adr/0008-database-choice.md)):

- **Identity columns.** SQL Server and PostgreSQL have them. On SQLite, `UseIdentityColumn()` is `INTEGER PRIMARY KEY AUTOINCREMENT` and `IncludeProperties` does nothing (`SqliteModelBuilderExtensions` in `Common/Persistence/DatabaseProvider.cs`).
- **NULLs in unique indexes.** The feature override index counts two empty columns as equal: SQL Server does by default, PostgreSQL with `NULLS NOT DISTINCT` (15 or later), and SQLite can't, so it has one partial index per kind of target.
- **Times.** PostgreSQL stores `DateTime` as `timestamp without time zone`, as SQL Server's `datetime2` does, so a value's `Kind` doesn't matter.
- **Text comparison.** SQL Server compares text case-insensitively by default; PostgreSQL and SQLite don't. Compare on a normalized column, as `ApplicationUser.NormalizedEmail` does, rather than relying on the collation.

### Paginated Lists
A list endpoint's request implements `IPagedRequest<TSelf, TRow>`, declares its filters and its sorts, and checks them in `Validate`; the handler filters, pages and projects:

```csharp
/// <summary>List todos</summary>
/// <remarks>Returns a page of todos. Filter by <paramref name="Completed"/>.</remarks>
/// <param name="Completed">Leave it out for both.</param>
[Authorize]
[Query(Routes.Todos.Collection)]
public sealed record TodoGetListQuery(
        [FromQuery] bool? Completed = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest<TodoGetListQuery, Todo>
{
    public static SortKeys<Todo> Sorts { get; } = SortKeys.From(TodoViewModel.Projection)
        .AddDefaultDescending(todo => todo.CreatedAt)
        .Add(todo => todo.Title);

    public void Validate(Rules rules) => Paging.Validate(rules, this);
}

// In the handler:
IQueryable<Todo> query = dbContext.GetQueryable<Todo>()
    .ConditionalWhere(
        condition: request.Completed.HasValue,
        predicate: todo => todo.IsCompleted == request.Completed);

(PageQuery<Todo> page, PagingErrors.InvalidCursor? error) = await query
    .PageAsync(
        request: request,
        cursors: cursors,
        idSelector: todo => todo.Id,
        cancellationToken: cancellationToken);

if (error is PagingErrors.InvalidCursor)
    return error;

TodoViewModel[] todos = await page.Rows.ProjectToTodoViewModel().ToArrayAsync(cancellationToken);

return page.ToPage(todos, todo => todo.Id);
```

`Sorts` names members of the view model the list returns. Clients sort by the name the response has (`createdAt`), and the column comes from the view model's mapping (`CreatedAt = from.CreatedOn`), so neither is written again. A member that can be null is refused, because paging would skip rows. `Add("name", row => row.Column)` offers a sort by something the response doesn't show.

Offer only sorts the database can do cheaply: a computed member such as `UpdatedAt`, or one read through a subquery such as a user's `Role`, can't use a plain index.

`Validate` is required: a list request without one doesn't compile. `Paging.Validate(rules, this)` makes a `limit` below 1, or a `sort` that isn't in `Sorts`, a 400 before the handler runs. Rules for the request's own filters go after it, as in `OrganizationMemberGetListQuery`. A test checks that every list makes the call.

The rest follows from `Sorts`:

- `PageAsync` orders by the sort asked for, or the default, with the ID breaking ties. It lowers a larger `limit` to 100 and seeks past the row in the signed `cursor`.
- A cursor works only with the filters it was issued for. `Paging.HashRequestFilters` hashes every request member except `cursor`, `limit` and `sort`, so a new filter is covered without being listed.
- The OpenAPI document lists the sort values, both directions, and the default.

Avoid correlated subqueries or wide columns in the query that sorts: select the page's IDs first, then load those rows.

### Query Filters
Two named EF Core query filters apply to every query. Each is defined in its own file in `Common/Persistence/QueryFilters/`, and its name is a constant on `QueryFilters`.

| Filter | Applies to | Hides |
|---|---|---|
| `QueryFilters.SoftDelete` | Every entity with a `bool IsDeleted` | Rows marked deleted. `dbContext.Delete(entity)` marks a row instead of removing it. |
| `QueryFilters.Tenant` | `Organization`, and every entity implementing `IOrganizationOwned` | Organizations the signed-in user isn't an active, non-deleted `OrganizationUser` of, and those organizations' rows. |

**Scoping a new entity to its organization:** implement `IOrganizationOwned` (an `OrganizationId OrganizationId` property), as `Todo` does. Nothing else is needed: the filter is added by reflection, and `TenantQueryFilterTests` fails if an organization-owned entity lacks it. A handler then reads with a plain `dbContext.GetQueryable<T>()`. Another organization's row isn't found, so it's the same 404 as a row that doesn't exist, and outsiders can't tell which IDs are real. Writes are scoped the same way, because a handler loads what it changes through a filtered query first.

**Reading across organizations:** turn off only the filter you mean, by name, and add a comment saying why:

```csharp
dbContext.GetQueryable<Organization>()
    .IgnoreQueryFilters([QueryFilters.Tenant]) // slugs are unique across every organization
```

Never call `IgnoreQueryFilters()` without names: it turns off every filter, tenancy included. Grep for `IgnoreQueryFilters` to review every query that crosses tenants or sees deleted rows. Today these are sign-in (`TokenGenerator`, which runs before anyone is signed in), the organization uniqueness check in `OrganizationCreateCommand`, `PageAsync`'s cursor lookup (soft delete only) and the startup feature sync (soft delete only).

**No signed-in user:** a query the tenant filter applies to throws `InvalidOperationException` instead of returning nothing, so a background job or anonymous endpoint that forgets about tenants fails loudly. Opt out by name if that query is meant to cross tenants.

**How it stays per-request:** EF builds the model once and caches compiled queries. The filter reads `ApplicationDbContext.TenantUserId` through the context instance, which EF replaces with the context running each query and sends as a SQL parameter (`@ef_filter__TenantUserId`). Don't move tenant scoping into an `IQueryExpressionInterceptor` or a value captured at model build time: the interceptor runs only when a query is compiled, so the first user's ID would be baked into the cached query and served to everyone after them.

### Generated Registration
Build-time code replaces assembly scanning.

**Endpoints:** before each compile, the endpoint writer (`packages/dotnet/VerticalSlice.EndpointWriter`) writes `<Feature>Endpoints.cs` into each `Features.*` folder, beside its `Routes.cs`, and `Common/Pipeline/EndpointMappings.cs` to call them all. Each feature file maps its public routed requests on one route group that carries the shared tag, OpenAPI and `ExceptionHandlingFilter`, sorted by route, with short type names (fully qualified only where a short name could be ambiguous). Routes are written as string literals, re-read from the `Routes` constants on every build, because Rider's Endpoints window doesn't discover routes passed as constants. They're real, committed files because Rider's Endpoints window doesn't read source generator output. Don't edit them: change the route attribute or the handler, build, and commit the updated files with your change. The writer recognises its files by their header, and only ever rewrites or deletes those, so a feature folder's own files are safe.

The documented responses come from declarations, not from reading handler bodies. The success status comes from the route attribute and the `Outcome<T, ...>` the handler declares: 200 with `T`, 201 with `Location` for `[CreateCommand]`, and 204 when `T` is `Done`. The errors are the outcome's, plus each wrapping endpoint filter's `[FailsWith]` (the feature gate's 403 on a flagged request, the idempotency filter's 400, 409 and 422, and a GET's 400 for an unknown query parameter), plus `RequestErrors.Unauthenticated` (401) for `[Authorize]`, `RequestErrors.Malformed` (400) for an ID or body that can't be read, and `RequestErrors.UnsupportedMediaType` (415) for a body. `ProducesErrors` turns them into one problem response per status, and `ErrorResponsesOperationFilter` lists each status's codes in OpenAPI. `HttpContractOperationFilter` adds the headers: `Request-Id`, `Location`, `ETag`, `If-Match`, `If-None-Match`, `Idempotency-Key`, and 429 with `Retry-After` on rate-limited routes; also which endpoints need a token, what each parameter is, and an example of every body (`ContractExamples`). `ContractSchemaFilter` works out each schema's required members.

Mark a request with `[PasswordRateLimited]` to limit its endpoint per client. Use it on routes that handle credentials.

**Everything else:** the generator (`packages/dotnet/VerticalSlice.Generator`) emits the registrations below, in the app's root namespace, and reports the build diagnostics. In the kernel it only writes the `Outcome<...>`/`Errors<...>` unions, which every app then uses. To read its output in Rider, look under `VerticalSlice.Api` → Dependencies → Source Generators.

| Generated code | Covers |
|---|---|
| `AddGeneratedPipelines` | One `IRequestPipeline<,>` per request with its handler, the configured pipeline steps, notification handlers and `IEventPublisher` |
| `AddGeneratedExceptionHandlers` | `IExceptionHandler<T>` implementations |
| `AddGeneratedOptions` | Classes marked `[Options]` |
| `AddGeneratedCacheKeyBuilders` | `ICacheKeyBuilder<T>` implementations, scoped |
| `ApplyGeneratedEntityConfigurations` | `IEntityTypeConfiguration<T>` implementations |
| `FeatureManifest` | Every request with `[FeatureFlag]`: its key, kind, group and description. Startup adds a row for a new key and archives one no request declares |

Build diagnostics replace the old startup checks:
- `ELG001` (error): a public request, or anything implementing non-generic `IHttpRequest`, has no route attribute.
- `ELG002` (warning): a non-public type has a route attribute, so no endpoint is mapped for it.
- `ELG003` (error): a type that must be registered can't be referenced from generated code because it's file-local, private, protected or an open generic, or because its parameterless constructor isn't accessible.
- `ELG004` (error): a type needs something generated registration doesn't do: a route on a type that isn't an `IRequest<TResponse>`, leftover AutoMapper resolvers, converters or `[AutoMap]` (AutoMapper is gone), or a handler for an event type that can be derived from.
- `ELG005` (error, from the endpoint writer): a routed request has no handler, or its handler responds in a way the writer can't read, such as a result from an unknown `Results` method or a reassigned variable. Return a `Results`, `TypedResults` or `ApiResult` call directly.
- `ELG006` (error): a request has no handler, or more than one.
- `ELG007` (error): a type listed in `[EndpointFilters]` or `[PipelineSteps]` isn't an accessible, non-abstract open generic of the right shape.
- `ELG008` (error): a type the generator or endpoint writer finds by name (listed in `WellKnownNames` in `packages/dotnet/VerticalSlice.Generator/TypeFacts.cs`) isn't in the compilation, usually after a rename. Update the name there.
- `ELG023` (error, from the endpoint writer): none of a feature's requests is in a `Features.<Feature>` folder, so its `<Feature>Endpoints.cs` has nowhere to go. Move them there; nothing is written until it's fixed.
- `ELG024` (error, an analyzer): a `[FeatureFlag]` key isn't a `const` declared in `FeatureKeys` (or a class nested in it). Add the key to `Features.<Feature>/FeatureKeys.cs` and name that constant.
- `ELG025` (error, from the endpoint writer): a routed request's OpenAPI text is missing or can't be published: no `<summary>` or `<remarks>`, a comment below the attributes or with an unescaped `<`, text in both the comment and the route attribute, a `<param>` that matches no parameter, or a link to something clients have no name for. The message says which. Nothing is written until it's fixed.
- `ELG026` (error, an analyzer): a routed request's route and its `[FromRoute]` members disagree: a `{value}` in the route no member takes, or a `[FromRoute]` member the route has no value for. Usually the request names another endpoint's route constant, such as a `Location`.
- `ELG027` (error, an analyzer): two requests answer the same method and route (route values count as the same whatever they're called), so a call would match both. Give one its own route.
- `ELG028` (error, an analyzer): a routed request doesn't implement `IHasRequestPromises<TSelf>` (`docs/adr/0010-promises.md`). Only checked in an app that declares the interface in a namespace around its requests.
- `ELG029` (error, an analyzer): there's a comment in, or directly above, a request's `Promises` method. No test checks a comment, so state it, or give the reason as `because:` (`docs/adr/0010-promises.md`).

`GeneratedRegistrationsTests` scans the assembly with reflection and fails if the generated code misses anything.

### API Spec & Postman

The OpenAPI document comes from Swashbuckle, reading the endpoint metadata described above. It only exists while the app runs in Development, at `/swagger/v1/swagger.json`. It's also committed, as `contracts/openapi/api.json` at the repo root, so every contract change is reviewed. After changing an endpoint, rewrite it and commit the diff:

```bash
scripts/export-openapi.sh               # writes ../../contracts/openapi/api.json; pass a path to write elsewhere
```

CI runs `tools/scripts/check-contracts.sh api`, which fails when the committed file differs from what the code serves.

`.github/workflows/sync-postman.yml` publishes the committed spec to Postman after the API workflow passes on `main`. You can also run it by hand from the Actions tab. It needs the `POSTMAN_API_KEY` secret and the `POSTMAN_WORKSPACE_ID` variable in GitHub. To sync from your machine, set both and run `tools/scripts/sync-postman.sh` from the repo root.

The sync updates the "VerticalSlice API" spec and its generated collection in that workspace. Don't add requests to that collection, because a sync removes any that aren't in the spec. Fork it instead. Set `baseUrl` in a Postman environment to point at anything other than local dev.

### Key Technologies
- **.NET 11** with C# nullable reference types enabled
- **Entity Framework Core 11** with SQL Server, PostgreSQL or SQLite
- **Source-generated request pipelines** in place of a mediator library
- **Source-generated validation** (`IValidatable`, no library) for input rules
- **Generated view model mappings** (`<Name>ViewModel.Mapping.cs`, written by the endpoint writer) for every view model; there's no AutoMapper
- **Serilog** with Seq for structured logging
- **JWT Bearer** authentication with refresh tokens
- **Minimal APIs** with automatic endpoint registration

## Database & Migration Workflow

### Connection String Management
- The development connection string is `ConnectionStrings__DefaultConnection` in `.env` (copy `.env.example`), so no password is committed
- Set `DevDatabase__Provider=inmemory` to run without a database

### Database Reset Workflow
```bash
# Drop the database; the app migrates a fresh one at startup
./scripts/start-app.sh --new-db
# or
./scripts/db-reset.sh
```
Migrations are committed. Never delete them to "reset": add a new one instead.

### Docker Database Container
- SQL Server: container `verticalslice-sqlserver` (port 1433), admin password `SA_PASSWORD`, data in the volume `mssql_data`
- PostgreSQL: container `verticalslice-postgres` (port 5432), password `POSTGRES_PASSWORD`, data in the volume `postgres_data`
- SQLite: no container. `dotnet run` keeps the file beside the project; in Docker it's in the volume `sqlite_data`
- The API starts once the database's health check passes, and applies the migrations as it starts

## Service URLs & Endpoints

### Application
- **API**: https://localhost:57293
- **Swagger UI**: https://localhost:57293/swagger
- **Health Check**: https://localhost:57293/health (liveness), https://localhost:57293/health/ready (readiness: 503 until the feature flags have loaded)

### Infrastructure Services
- **Seq Logs UI**: http://localhost:8081 (admin/configured password)
- **Seq API**: http://localhost:5341
- **Database**: localhost:1433 (SQL Server) or localhost:5432 (PostgreSQL)
- **Redis**: localhost:6379

## Adding New Features

Follow [Add a feature](../../README.md#add-a-feature) in the root README. `Features.Todos/` is a complete placeholder slice to copy; its README describes each file.

## Development Tips

### Hot Reload with File Watching
Use `./scripts/start-watch.sh` for automatic rebuild on file changes. The application restarts within 2-3 seconds while preserving Docker containers and database state.

### Manual Reload (Ctrl+R)
When using the watch script, press Ctrl+R to manually trigger a rebuild without restarting containers.

### Logging & Debugging
- All logs flow to Seq at http://localhost:8081
- Structured logging with Serilog - use semantic properties
- Debug logs enabled in Development environment
- There's no file log: everything goes to the console and Seq

### Authentication & Authorization
- JWT tokens configured in `appsettings.json` under `JwtSettings`
- Every routed command and query carries `[Authorize]` or, for an endpoint anyone may call, `[AllowAnonymous]`. There is no fallback policy, so the build enforces the choice (ET0014)
- Current user accessible via `ICurrentUserService`
- Refresh tokens supported with 30-day expiry

## Troubleshooting

### Common Issues
- **Port 57293 in use**: `lsof -ti:57293 | xargs kill -9`
- **Docker not running**: Script auto-starts Docker Desktop on macOS
- **Migration conflicts**: `./scripts/start-app.sh --new-db` for a clean database
- **Seq not accessible**: Check Docker container status with `docker ps`
