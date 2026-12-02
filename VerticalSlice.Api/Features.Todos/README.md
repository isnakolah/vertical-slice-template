# Todos: the placeholder slice

This slice exists to show the conventions end to end. Copy it for your first real feature, then delete it (and its tests and table).

## Files a slice needs

| File | Notes |
|---|---|
| `Routes.cs` | A `partial class Routes` with the feature's route constants. |
| `TodosEndpoints.cs` | Generated on build from the route attributes: the feature's minimal API mappings. Commit it, don't edit it. |
| `Entities/Todo.cs` | `[StrongId] partial record struct TodoId` and an `IAuditableEntity<TodoId>`. Audit fields and soft delete are handled by `ApplicationDbContext`. Implementing `IOrganizationOwned` scopes it to the signed-in user's organizations on every query (see Query Filters in [WARP.md](../WARP.md)). Implementing `IVersioned` gives it a `Version` that every save increments and that EF checks as a concurrency token. |
| `Entities/EntityTypeConfigurations/TodoConfiguration.cs` | Public `IEntityTypeConfiguration<T>`: applied automatically. |
| `ViewModels/` | What clients receive, sent as the whole body. View models implement `IViewModel<T>` and are `partial`: the endpoint writer writes their mapping (`<Name>ViewModel.Mapping.cs`) beside them, from a `Mapping` rules property for the members that don't map by name (see `Common/Mappings/Mapping.cs`). A view model that implements `IVersioned` is sent with its `ETag`. |
| `DTOs/` | Request bodies. They carry their own input rules by implementing `IValidatable`; see `TodoCreateDTO` and the [validation guide](../Common/Validation/README.md). `[Example("...")]` sets the value a member has in the OpenAPI examples, where its name and type don't suggest one. Checks that need the database (a missing record, a taken value) go in the handler as a 404 or 409. |
| `TodoErrors.cs` | The feature's expected failures, one sealed record each (`TodoErrors.NotFound`, `TodoErrors.AlreadyCompleted`), with a fixed message and a `Detail` saying how to fix it. Handlers return them as values; see the [errors guide](../Common/Errors/README.md). |
| `Commands/`, `Queries/` | One file per request: the record with its route attribute (and `IValidatable` rules, if it has any of its own) and its handler, whose `IRequestHandler<TRequest, Outcome<TValue, ...errors>>` declaration drives its pipeline, endpoint and documented errors (see the [errors guide](../Common/Errors/README.md)). The handler holds its whole query. Tenancy isn't part of it: the tenant query filter already limits todos to the current user's organizations, so another organization's todo is a 404. |

Each request shows one part of the HTTP contract. Copy the one that fits:

| Request | Route attribute | Shows |
|---|---|---|
| `TodoCreateCommand` | `[CreateCommand(location: Routes.Todos.Item)]` | `201` with the todo, `Location` and `ETag`. Retrying with the same `Idempotency-Key` replays the first response |
| `TodoGetByIdQuery` | `[Query]` | `200` with `ETag`; `If-None-Match` with the current ETag gets `304` |
| `TodoGetListQuery` | `[Query]` | Cursor paging: `Page<TodoViewModel>` sent as `{ data, nextCursor }`, with `cursor`, `limit` (over 100 is lowered to 100), `sort` and `q` (`IPagedRequest`, `Paging.Validate`, `PageAsync`). Any other query parameter is a 400 |
| `TodoUpdateCommand` | `[UpdateCommand]` (PUT) | Replaces the todo; an optional `If-Match` that names an old version is a 412 (`ETag.Check`) |
| `TodoPatchCommand` | `[PatchCommand]` | JSON Merge Patch (RFC 7396), sent as `application/merge-patch+json` and nothing else: a member left out keeps its value, `null` clears it (`Optional<T>`) |
| `TodoDeleteCommand` | `[DeleteCommand]` | Returns `Done`: `204` with no body |
| `TodoCompleteCommand` | `[ActionCommand]` | A state change as `POST .../complete`, returning the todo. It's idempotent: completing a completed todo returns it unchanged |

The namespace must be `VerticalSlice.Api.Features.<Feature>.*`: feature flag keys come from it (`Features.Todos.TodoCreate`, ...).

## After adding or changing a slice

1. `dotnet build`. It writes `Features.<Feature>/<Feature>Endpoints.cs` and updates `Common/Pipeline/EndpointMappings.cs`: commit both.
2. `dotnet ef migrations add <Name> --output-dir Common/Persistence/Migrations` from `VerticalSlice.Api/`. `PersistenceTests.Migrations_match_the_model` fails until you do.
3. Add its line to `Features/Contract/operations.txt` in the tests: operation IDs are frozen once published.
4. Add tests under `VerticalSlice.Api.Tests.Integration/Features/<Feature>/` (see `TodoCrudTests`).

## Removing Todos

Delete `Features.Todos/`, `Features/Todos/` in the tests, and the `TodoGetByIdQuery`/`TodoCreateCommand` entries in `GeneratedRegistrationsTests`, then add a migration that drops the `Todo` table.
