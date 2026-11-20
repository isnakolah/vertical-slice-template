# WARP.md

This file provides guidance to WARP (warp.dev) when working with code in this repository.

## Common Development Commands

### Application Management
```bash
# Start application with existing database (Docker + SQL Server setup)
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
# Start all Docker services (SQL Server, Seq, Redis)
docker compose up -d

# Stop all Docker services
docker compose down

# Drop the development database
./scripts/db-reset.sh
```

### EF Core Migrations
```bash
# Add a new migration
dotnet ef migrations add <MigrationName> --output-dir Common/Persistence/Migrations

# Update database to latest migration
dotnet ef database update

# Remove last migration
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
- Each feature contains Commands, Queries, DTOs, Entities, Events, and their Handlers
- No mediator library: each request gets a generated pipeline, `IRequestPipeline<TRequest, TResponse>`, that calls its one handler. Endpoints inject it, and so do handlers that send another request in-process.
- Cross-cutting steps are listed once, in `Common/Pipeline/PipelineConfiguration.cs`, and each applies only to the requests it fits (see [Cross-cutting steps](#cross-cutting-steps))

### Core Components
- **Common/** - Shared infrastructure, cross-cutting concerns
  - `Persistence/` - EF Core DbContext (`ApplicationDbContext`), migrations
  - `Services/` - Common services (DateTime, Email, CurrentUser)
  - `Exceptions/` - Custom exception types with dedicated handlers
  - `Extensions/` - Extension methods and helpers
  - `Attributes/` - Command/Query attributes for endpoint generation
  - `ValueObjects/` - Domain value objects

### Command/Query Pattern
- Commands implement `ICreateHttpRequest<TResponse>` or similar interfaces
- Handlers implement `ICreateHttpRequestHandler<TCommand, TResponse>`
- Validators extend `AbstractValidator<TCommand>` using FluentValidation
- Endpoints are generated at build time from attributes: `[CreateCommand]`, `[UpdateCommand]`, `[DeleteCommand]`, `[Query]`
- Keep the structure flat: a handler writes its whole query inline. Don't extract filters or scopes into feature-level helpers such as `VisibleTodos` or `OrganizationsOf`, even when several handlers repeat them. `PageAsync` is the one shared query helper.

### Cross-cutting steps
There are two kinds, both listed in `Common/Pipeline/PipelineConfiguration.cs` in the order they run:

- **Endpoint filters** (`[assembly: EndpointFilters(...)]`) are minimal API `IEndpointFilter`s with one type parameter, the request. They only run for HTTP calls. Today: `RequestLoggingFilter<T>` (logging and timing), `ValidationFilter<T>` and `FeatureGateFilter<T>`. The endpoint writer adds them inside `ExceptionHandlingFilter`, so what they throw becomes the documented responses.
- **Pipeline steps** (`[assembly: PipelineSteps(...)]`) implement `IPipelineStep<TRequest, TResponse>`. They also run when a handler sends another request in-process. Today: `CachingStep<,>`. The generator nests them around the handler, first listed outermost.

A filter or step applies to a request only when the request satisfies the step's generic constraints (`where TRequest : IMyMarker`, `class`, `struct`, `new()`, or a constraint mentioning `TResponse`), and, if the step has `[AppliesWhenImplemented(typeof(X<>))]`, when the project has a concrete `X<TheRequest>`. That's how `ValidationFilter` only wraps requests with a validator and `CachingStep` only wraps requests with an `ICacheKeyBuilder<T>`. Both tools use the same check (`VerticalSlice.Api.Generator/StepApplicability.cs`), so nothing is decided at runtime.

To add a step: write the class, constrain it (or add `[AppliesWhenImplemented]`), list it in `PipelineConfiguration.cs`, build, and commit the regenerated endpoint files.

Domain events are raised on entities (`IHasDomainEvent`) and published after `SaveChangesAsync` through `IEventPublisher`. The generated publisher runs each event's handlers in parallel on a background task with its own scope; failures are logged, never returned to the client.

### Database Migrations
The app applies EF migrations from `Common/Persistence/Migrations` at startup, so a schema change needs a migration: `dotnet ef migrations add <Name> --project VerticalSlice.Api --startup-project VerticalSlice.Api --output-dir Common/Persistence/Migrations`. A test fails if the model and migrations differ. The in-memory provider has no migrations and uses `EnsureCreated`.

### Paginated Lists
Use `PageAsync` for list endpoints. It orders by the sort key with the ID breaking ties, caps the page size at 100, and seeks past the row in `LastID`. Avoid correlated subqueries or wide columns in the query that sorts: select the page's IDs first, then load those rows.

### Generated Registration
Build-time code replaces assembly scanning.

**Endpoints:** before each compile, `VerticalSlice.Api.EndpointWriter` writes `<Feature>Endpoints.cs` into each `Features.*` folder, beside its `Routes.cs`, and `Common/Pipeline/EndpointMappings.cs` to call them all. Each feature file maps its public routed requests on one route group that carries the shared tag, OpenAPI and `ExceptionHandlingFilter`, sorted by route, with short type names (fully qualified only where a short name could be ambiguous). Routes are written as string literals, re-read from the `Routes` constants on every build, because Rider's Endpoints window doesn't discover routes passed as constants. They're real, committed files because Rider's Endpoints window doesn't read source generator output. Don't edit them: change the route attribute or the handler, build, and commit the updated files with your change. The writer recognises its files by their header, and only ever rewrites or deletes those, so a feature folder's own files are safe.

The `Produces` lines come from reading each handler: its returned `Results`, `TypedResults` and `ApiResult` calls, the methods and requests it delegates to, and the handlers of exceptions it throws. A request whose declared response is already a `Microsoft.AspNetCore.Http.HttpResults` type, such as `CreatedAtRoute<T>`, reports its own success metadata. Responses from the endpoint filters are added too: 400 when the request's endpoint gets `ValidationFilter`, 401 for `[Authorize]`, and 500 from the fallback exception handler. OpenAPI keeps one body per status, so return a handler's own 400s through `ApiResult.BadRequest`, which has the same shape as a failed validation.

Mark a request with `[PasswordRateLimited]` to limit its endpoint per client. Use it on routes that handle credentials.

Data that belongs to an organization is read through a query that each handler filters to the current user's active, non-deleted `OrganizationUser` memberships (see `Features.Todos/Queries/TodoGetByIdQuery.cs`). Anyone else gets the same 404 as a row that doesn't exist, so outsiders can't tell which IDs are real.

**Everything else:** `VerticalSlice.Api.Generator` emits the registrations below and reports the build diagnostics. To read its output in Rider, look under `VerticalSlice.Api` → Dependencies → Source Generators.

| Generated code | Covers |
|---|---|
| `AddGeneratedPipelines` | One `IRequestPipeline<,>` per request with its handler, the configured pipeline steps, notification handlers and `IEventPublisher` |
| `AddGeneratedValidators` | Public FluentValidation validators; internal ones aren't registered |
| `AddGeneratedExceptionHandlers` | `IExceptionHandler<T>` implementations |
| `AddGeneratedOptions` | Classes marked `[Options]` |
| `AddGeneratedCacheKeyBuilders` | `ICacheKeyBuilder<T>` implementations, scoped |
| `AddGeneratedProfiles` | AutoMapper profiles |
| `ApplyGeneratedDtoMappings` | Public DTOs implementing `IReadDTO<T>` or `ICreateDTO<T>` |
| `ApplyGeneratedEntityConfigurations` | `IEntityTypeConfiguration<T>` implementations |
| `FeatureManifest` | Feature keys for every request |

Build diagnostics replace the old startup checks:
- `ELG001` (error): a public request, or anything implementing non-generic `IHttpRequest`, has no route attribute.
- `ELG002` (warning): a non-public type has a route attribute, so no endpoint is mapped for it.
- `ELG003` (error): a type that must be registered can't be referenced from generated code because it's file-local, private, protected or an open generic, or because its parameterless constructor isn't accessible.
- `ELG004` (error): a type needs something generated registration doesn't do: a route on a type that isn't an `IRequest<TResponse>`, AutoMapper resolvers, converters or `[AutoMap]`, or a handler for an event type that can be derived from.
- `ELG005` (error, from `VerticalSlice.Api.EndpointWriter`): a routed request has no handler, or its handler responds in a way the writer can't read, such as a result from an unknown `Results` method or a reassigned variable. Return a `Results`, `TypedResults` or `ApiResult` call directly.
- `ELG006` (error): a request has no handler, or more than one.
- `ELG007` (error): a type listed in `[EndpointFilters]` or `[PipelineSteps]` isn't an accessible, non-abstract open generic of the right shape.
- `ELG008` (error): a type the generator or endpoint writer finds by name (listed in `WellKnownNames` in `VerticalSlice.Api.Generator/TypeFacts.cs`) isn't in the compilation, usually after a rename. Update the name there.

`GeneratedRegistrationsTests` scans the assembly with reflection and fails if the generated code misses anything.

### API Spec & Postman

The OpenAPI document comes from Swashbuckle, reading the endpoint metadata described above. It only exists while the app runs in Development, at `/swagger/v1/swagger.json`. To write it to a file:

```bash
scripts/export-openapi.sh openapi.json
```

`.github/workflows/sync-postman.yml` publishes it to Postman on every push to `main` that touches the API. You can also run it by hand from the Actions tab. It needs the `POSTMAN_API_KEY` secret and the `POSTMAN_WORKSPACE_ID` variable in GitHub. To sync from your machine, set both and run `scripts/sync-postman.sh`.

The sync updates the "VerticalSlice API" spec and its generated collection in that workspace. Don't add requests to that collection, because a sync removes any that aren't in the spec. Fork it instead. Set `baseUrl` in a Postman environment to point at anything other than local dev.

### Key Technologies
- **.NET 9.0** with C# nullable reference types enabled
- **Entity Framework Core** with SQL Server
- **Source-generated request pipelines** in place of a mediator library
- **FluentValidation** for input validation
- **AutoMapper** for DTO mappings
- **Serilog** with Seq for structured logging
- **JWT Bearer** authentication with refresh tokens
- **Minimal APIs** with automatic endpoint registration

## Database & Migration Workflow

### Connection String Management
- The development connection string is `ConnectionStrings__DefaultConnection` in `.env` (copy `.env.example`), so no password is committed
- Set `DevDatabase__Provider=inmemory` to run without SQL Server

### Database Reset Workflow
```bash
# Drop the database; the app migrates a fresh one at startup
./scripts/start-app.sh --new-db
# or
./scripts/db-reset.sh
```
Migrations are committed. Never delete them to "reset": add a new one instead.

### Docker SQL Server Container
- Container name: `verticalslice-sqlserver` (port 1433)
- Default SA password configured via environment variable `SA_PASSWORD`
- Health checks configured for automatic recovery
- Data persisted in Docker volume `mssql_data`

## Service URLs & Endpoints

### Application
- **API**: https://localhost:57293
- **Swagger UI**: https://localhost:57293/swagger
- **Health Check**: https://localhost:57293/health

### Infrastructure Services
- **Seq Logs UI**: http://localhost:8081 (admin/configured password)
- **Seq API**: http://localhost:5341
- **SQL Server**: localhost:1433
- **Redis**: localhost:6379

## Adding New Features

### Create a New Feature Slice
`Features.Todos/` is a complete placeholder slice: copy it, rename it, then delete it. See its README.

1. Create folder `Features.YourFeature/` with namespace `VerticalSlice.Api.Features.YourFeature.*` (feature flag keys come from the namespace)
2. Add Commands, Queries, DTOs, Entities subdirectories as needed
3. Implement command/query with handler and validator:
   ```csharp
   [CreateCommand(route: "...", summary: "...")]
   public record YourCommand(...) : ICreateHttpRequest<ResponseDTO>;
   
   public class YourCommandHandler : ICreateHttpRequestHandler<YourCommand, ResponseDTO> { ... }
   
   public class YourCommandValidator : AbstractValidator<YourCommand> { ... }
   ```
4. Build the project: endpoints and registrations are generated, so there's no manual registration

### Database Entity Setup
1. Create the entity in the feature folder implementing `IAuditableEntity<TId>`, with a `[StrongId]` ID
2. Add a public `IEntityTypeConfiguration<T>`: it's applied automatically
3. Add migration: `dotnet ef migrations add YourMigration --output-dir Common/Persistence/Migrations`
4. Update database: `dotnet ef database update`

## Development Tips

### Hot Reload with File Watching
Use `./scripts/start-watch.sh` for automatic rebuild on file changes. The application restarts within 2-3 seconds while preserving Docker containers and database state.

### Manual Reload (Ctrl+R)
When using the watch script, press Ctrl+R to manually trigger a rebuild without restarting containers.

### Logging & Debugging
- All logs flow to Seq at http://localhost:8081
- Structured logging with Serilog - use semantic properties
- Debug logs enabled in Development environment
- Check `logs/app-{date}.log` for file-based logs

### Authentication & Authorization
- JWT tokens configured in `appsettings.json` under `JwtSettings`
- Use `[Authorize]` attribute on commands/queries requiring auth
- Current user accessible via `ICurrentUserService`
- Refresh tokens supported with 30-day expiry

## Troubleshooting

### Common Issues
- **Port 57293 in use**: `lsof -ti:57293 | xargs kill -9`
- **Docker not running**: Script auto-starts Docker Desktop on macOS
- **Migration conflicts**: `./scripts/start-app.sh --new-db` for a clean database
- **Seq not accessible**: Check Docker container status with `docker ps`
