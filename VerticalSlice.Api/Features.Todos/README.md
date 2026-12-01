# Todos: the placeholder slice

This slice exists to show the conventions end to end. Copy it for your first real feature, then delete it (and its tests and table).

## Files a slice needs

| File | Notes |
|---|---|
| `Routes.cs` | A `partial class Routes` with the feature's route constants. |
| `TodosEndpoints.cs` | Generated on build from the route attributes: the feature's minimal API mappings. Commit it, don't edit it. |
| `Entities/Todo.cs` | `[StrongId] partial record struct TodoID` and an `IAuditableEntity<TodoID>`. Audit fields and soft delete are handled by `ApplicationDbContext`. Implementing `IOrganizationOwned` scopes it to the signed-in user's organizations on every query (see Query Filters in [WARP.md](../WARP.md)). |
| `Entities/EntityTypeConfigurations/TodoConfiguration.cs` | Public `IEntityTypeConfiguration<T>`: applied automatically. |
| `DTOs/` | View models implement `IViewModel<T>` and are `partial`: the endpoint writer writes their mapping (`<Name>ViewModel.Mapping.cs`) beside them, from a `Mapping` rules property for the members that don't map by name (see `Common/Mappings/Mapping.cs`). Body DTOs carry their own input rules by implementing `IValidatable`; see `TodoCreateDTO` and the [validation guide](../Common/Validation/README.md). Checks that need the database (a missing record, a taken value) go in the handler as a 404 or 409. |
| `TodoErrors.cs` | The feature's expected failures, one sealed record each (`TodoErrors.NotFound`, `TodoErrors.AlreadyCompleted`). Handlers return them as values; see the [errors guide](../Common/Errors/README.md). |
| `Commands/TodoCompleteCommand.cs` | The endpoint on errors as values: a plain request record, and a handler whose `IRequestHandler<TodoCompleteCommand, Outcome<TodoViewModel, TodoErrors.NotFound, TodoErrors.AlreadyCompleted>>` declaration drives its pipeline, endpoint and documented errors. Copy this shape for new endpoints. |
| `Commands/`, `Queries/` | One file per request: the record with its route attribute (and `IValidatable` rules, if it has any of its own) and its handler. The handler holds its whole query. Tenancy isn't part of it: the tenant query filter already limits todos to the current user's organizations, so another organization's todo is a 404. Only pagination goes through a shared helper, `PageAsync`. |

The namespace must be `VerticalSlice.Api.Features.<Feature>.*`: feature flag keys come from it (`Features.Todos.TodoCreate`, ...).

## After adding or changing a slice

1. `dotnet build`. It writes `Features.<Feature>/<Feature>Endpoints.cs` and updates `Common/Pipeline/EndpointMappings.cs`: commit both.
2. `dotnet ef migrations add <Name> --output-dir Common/Persistence/Migrations` from `VerticalSlice.Api/`. `PersistenceTests.Migrations_match_the_model` fails until you do.
3. Add tests under `VerticalSlice.Api.Tests.Integration/Features/<Feature>/` (see `TodoCrudTests`).

## Removing Todos

Delete `Features.Todos/`, `Features/Todos/` in the tests, and the `TodoGetByIdQuery`/`TodoCreateCommand` entries in `GeneratedRegistrationsTests`, then add a migration that drops the `Todo` table.
