# Errors as values

Expected failures (a missing todo, a todo that's already completed) are **returned**, never thrown. Exceptions are only for bugs and infrastructure faults, which become a generic 500. The compiler checks that every caller handles every error an operation declares: adding one breaks the build wherever it's ignored.

Needs C# 15 (`union`, `closed`), so the solution targets .NET 11. Every warning is an error (`Directory.Build.props`); the one that matters most here is **CS8509**, a switch expression that misses a case.

So far one endpoint uses it: `PUT /api/todos/{id}/complete` (`Features.Todos/Commands/TodoCompleteCommand.cs`). Every other endpoint still returns `ApiResponse<T>`, and the two styles work side by side.

## The model

```
Error                        closed: its only direct children are the kinds
├── ValidationError          400, carries the offending field
├── NotFoundError            404
└── ConflictError            409
      └── sealed records     one per failure, nested in the feature's XxxErrors class
```

- **Kinds** (`Error.cs`) map to HTTP statuses in one place, `OutcomeHttpExtensions.ToStatusCode`. Add a kind only for a new status; the build fails there until it's mapped.
- **Specific errors** live with their feature, one sealed record each:

  ```csharp
  public static class TodoErrors
  {
      private const string Prefix = "todo.";

      public sealed record NotFound(TodoId Id) : NotFoundError(Prefix + "not_found", "Todo not found");
      public sealed record AlreadyCompleted(TodoId Id, DateTime CompletedOn) : ConflictError(Prefix + "already_completed", $"...");
  }
  ```

  `Code` is stable and machine-readable; clients branch on it. `Message` is safe to show.
- **`Outcome<T, TError1..N>`** is the success value or one of the listed errors. **`Errors<TError1..N>`** is its error half. Both are generated for 1 to 8 errors (`VerticalSlice.Api.Generator/OutcomeArities.cs`; raise `ErrorTypes.MaxErrors` for more).

## Using it

The **handler's declaration is the single source of truth** for what an operation can return. The request is a plain record carrying only its route attribute:

```csharp
[UpdateCommand(route: Routes.Todos.Complete, summary: "...", description: "...")]
public sealed record TodoCompleteCommand([FromRoute] TodoId Id);

public sealed class TodoCompleteCommandHandler(...)
    : IRequestHandler<TodoCompleteCommand, Outcome<TodoViewModel, TodoErrors.NotFound, TodoErrors.AlreadyCompleted,
        PersistenceErrors.Duplicate, PersistenceErrors.ReferenceMissing>>
{
    public async Task<Outcome<TodoViewModel, TodoErrors.NotFound, TodoErrors.AlreadyCompleted,
        PersistenceErrors.Duplicate, PersistenceErrors.ReferenceMissing>> HandleAsync(
        TodoCompleteCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new TodoErrors.NotFound(request.Id), cancellationToken);

        if (error is TodoErrors.NotFound) return error;   // an error converts implicitly

        (Todo completed, TodoErrors.AlreadyCompleted? completeError) = todo.Complete(dateTime.UtcNow);

        if (completeError is TodoErrors.AlreadyCompleted) return completeError;

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed => new TodoErrors.NotFound(request.Id),   // no concurrency token: it was deleted
            };

        return mapper.Map<TodoViewModel>(completed);         // so does the value
    }
}
```

From that one declaration:

| Derived | By | Where |
|---|---|---|
| The request's pipeline and DI registration | `RegistrationsGenerator` (`PipelineModel`) | generated `Pipelines.g.cs` |
| `TodoCompleteCommandOutcome` alias, for callers | `RegistrationsGenerator` | generated `Outcomes.g.cs` |
| The endpoint: `ApiResponse<T>` on success, the error's problem details otherwise | endpoint writer | `Features.Todos/TodosEndpoints.cs` |
| One documented problem response per status, described by its errors | `ProducesErrors<TOutcome>()` + `ErrorResponsesOperationFilter` | OpenAPI / Swagger |

The handler's own declaration can't use the alias, because the generator needs that declaration to create it. Everywhere else it works.

**Go-style deconstruction.** `(Todo todo, TodoErrors.NotFound? error) = outcome;` gives a non-nullable `todo` (holding `default` on failure, like Go's zero value), so call sites never need `!`. Analyzer rule ET0006 makes that safe: the very next statement must check the error and must return or throw. In expressions, use `outcome.TryGetValue(out Todo todo, out TodoErrors.NotFound? error)`, whose nullability the compiler tracks on both sides.

**Name the error you're handling.** Check it by type: `if (error is TodoErrors.NotFound) return error;` says which error is handled, and the compiler and ET0006 check it:

- Naming an error the step can't return is **CS8121**.
- ET0006 accepts a type check only when it covers every error `error` can hold. When the step gains an error, `error` becomes `Errors<...>?`, the check no longer covers it, and that line fails with **ET0006** until the handler decides what to do with the new one.

A step with several errors can't be covered by one type. Check `!= null` and pass them on with a switch that names each one; it breaks with **CS8509**, naming the new case:

```csharp
(User user, Errors<UserErrors.NameRequired, UserErrors.EmailInvalid>? error) = User.Create(...);

if (error != null)
    return error switch { UserErrors.NameRequired nameRequired => nameRequired, UserErrors.EmailInvalid emailInvalid => emailInvalid };
```

Only the first deconstruction in a method can be called `error` (C# won't declare a name twice), so name later ones after their step: `(Todo completed, TodoErrors.AlreadyCompleted? completeError) = todo.Complete(now);`. Naming the one error of a single-error outcome in a switch isn't an ET0001 catch-all either: the arm stops covering the input as soon as a second error is added.

Write explicit types everywhere, outcome deconstructions included (`.editorconfig` sets this). A save's result is `SaveErrors?`, a global alias for its `Errors<...>`.

**EF Core without nulls or catches.** `PersistenceOutcomeExtensions` (`Common/Persistence`) turns EF's failure signals into error values:

| Method | Returns | The error when |
|---|---|---|
| `query.FirstOrErrorAsync(predicate, () => error, ct)` | `Outcome<T, TError>` | nothing matches; the caller names its feature's error |
| `query.FirstOrErrorAsync(() => error, ct)` | `Outcome<T, TError>` | the query, already filtered, ordered or projected, has no rows |
| `items.FirstOrError(predicate, () => error)` | `Outcome<T, TError>` | nothing in a collection already in memory matches (on a query it's a compile error: use the async one, which runs in SQL) |
| `dbContext.SaveChangesOrErrorAsync(ct)` | `SaveErrors?`: `Errors<PersistenceErrors.Duplicate, PersistenceErrors.ReferenceMissing, PersistenceErrors.Changed, PersistenceErrors.SaveFailed>?` (a save has no value: like Go's `err`) | the database refuses the save |

**A miss is an error, never a null.** A lookup that can find nothing returns the miss as an error the caller names (`FirstOrErrorAsync`, `FirstOrError`); `FirstOrDefault`, `SingleOrDefault`, `Find` and the like are ET0012 in feature code. When a miss isn't a failure (a first provider sign-in creates the account; a user with no organization still gets a token), check the error and return what a miss means, in a small helper, so ET0006 still holds: see `LoginWithProviderCommandHandler.FindOrCreateAccountAsync` and `TokenGenerator.ActiveOrganizationOfAsync`. Errors made only for this (`AuthErrors.AccountNotFound`, `AuthErrors.NoActiveOrganization`, `FeatureErrors.NotRegistered`) are handled where they're found and never reach a client. Two places may still use `OrDefault`: a lambda that becomes an expression tree (SQL, where no row is a null column the projection shapes), and a view model's mapping.

**Database errors.** [EntityFramework.Exceptions](https://github.com/Giorgi/EntityFramework.Exceptions) (`UseExceptionProcessor()` in `Program.cs`) turns SQL Server's error numbers into exceptions, and the save returns each one as a value. All three are 409s:

| Error | When |
|---|---|
| `PersistenceErrors.Duplicate` | a unique index refuses the save, such as a slug another request took between the handler's check and its insert. It names each column at fault in `errors`, the way a handler's own clash check does |
| `PersistenceErrors.ReferenceMissing` | a foreign key refuses it: the row it refers to doesn't exist, or was deleted in between |
| `PersistenceErrors.Changed` | a row it changes was changed or deleted since it was read. Without a concurrency token only a deletion causes this, so handlers usually answer with their not-found error |

A handler passes each one on, listing it in its outcome, or swaps in its feature's error where the client needs a specific code. The switch that names each one is where that happens:

```csharp
SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

if (saveError != null)
    return saveError switch
    {
        // A lost race answers like the pre-check: 409, organization.details_taken, the field named
        PersistenceErrors.Duplicate duplicate => new OrganizationErrors.DetailsTaken(duplicate.FieldErrors),
        PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
        PersistenceErrors.Changed changed => changed,
    };
```

Anything else the database throws, such as a lost connection, a value too long for its column or a null in a required one, is a fault and a 500: validation should have stopped it. The in-memory database used in development and tests enforces no unique indexes or foreign keys, so these only happen on SQL Server.

## On the wire

Success is unchanged: `200` with the usual `ApiResponse<T>` envelope. A failure is `application/problem+json` (RFC 9457):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "Todo not found",
  "code": "todo.not_found",
  "success": false,
  "message": "Todo not found",
  "timestamp": "2026-12-01T10:00:00Z",
  "traceId": "00-..."
}
```

`success`, `message` and `timestamp` match what `ApiResponse<T>` failures send, so clients read every error the same way. A `ValidationError` becomes a validation problem, with its message under `errors[field]`.

## Adding an endpoint this way

1. Add the errors to the feature's `XxxErrors` class (create `Features.<Feature>/<Feature>Errors.cs` if it has none).
2. Write the request as a plain record with its route attribute.
3. Name the handler's outcome once, as a file-local alias right after the file's `namespace` line, one item per line, named after the request without `Command`/`Query`:
   ```csharp
   namespace VerticalSlice.Api.Features.Todos.Commands;

   using TodoCompleteOutcome = Outcome<
       TodoViewModel,
       TodoErrors.NotFound,
       TodoErrors.AlreadyCompleted>;
   ```
   Then write the handler as `IRequestHandler<TRequest, TodoCompleteOutcome>`, returning `Task<TodoCompleteOutcome>`. After `namespace` the alias sees the file's `using`s, so nothing needs its full name; without the suffix it can't clash with the generator's global `TodoCompleteCommandOutcome`, which the handler can't use because it's generated from this declaration. `TValue` must be a class: it's sent as `ApiResponse<TValue>`, unless it's already a result (`CreatedAtRoute<...>`, `Ok`, `PaginatedApiResponse<T>`), which is sent as it is. If the request has rules, list `RequestErrors.Invalid` (ET0011). A handler that can only fail by fault lists `ServerErrors.Unexpected`: every endpoint already documents it, so the outcome states the truth and the contract doesn't change.
4. `dotnet build`, and commit the regenerated `<Feature>Endpoints.cs`.

Nothing in `Common/` or `Program.cs` changes.

## Code we don't own: adapters

A library that reports failure by throwing or returning null (EF Core, ASP.NET Identity, `SmtpClient`, an OAuth provider over `HttpClient`) is called through an **adapter**: a small member marked `[ErrorAdapter]` that catches only the exceptions it names and returns each as a specific error. It's the only place a `catch` is allowed (ET0009).

```csharp
[ErrorAdapter]
public async Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
{
    ...
    try { await smtpClient.SendMailAsync(mailMessage); }
    catch (SmtpException exception) { return new EmailErrors.SendFailed(exception); }

    return null;
}
```

- **Shape.** An operation with a value returns `Outcome<T, ...>`, like `FirstOrErrorAsync`; one without returns its errors alone, nullable, like `SaveChangesOrErrorAsync` (`SaveErrors?`) and `SendAsync` (`SendEmailErrors?`). Name a long `Errors<...>` once with a `global using` alias next to its errors.
- **What the client sees.** A failure the client can fix is a `ValidationError`, `ConflictError` and so on, with a message that says how. One it can't (an outage, a misconfiguration, a bug in a library) is an `UnexpectedError`: a 500 with a general message, carrying the exception as `Cause` for logs and traces, never for the response.
- **Faults.** Whatever no adapter catches still ends as a 500 with `ServerErrors.Unexpected` (`ExceptionHandlingFilter`, `GeneralExceptionHandler`, `HttpExceptionAdapter`), in the same shape as every other error and with nothing about the cause. A value ASP.NET can't bind, such as an ID not in the ID format, becomes `RequestErrors.Malformed`.

## Filters

An endpoint filter that can answer instead of the handler returns the error's `ToProblem()` and declares the error with `[FailsWith(typeof(...))]`, as `FeatureGateFilter` does with `FeatureErrors.Disabled`. The endpoint writer passes those to `ProducesErrors`, so every endpoint the filter wraps documents them.

## What breaks, and where

| You do this | The build fails with | At |
|---|---|---|
| Add an error to an operation's or domain method's `Outcome<...>` | **CS8509** naming the error | every switch over its errors that doesn't handle it, such as a handler's re-wrap |
| Add an error to a step the handler checks by type (`if (error is A) return error;`) | **ET0006** "doesn't cover every error" | that check |
| Check for an error the step can't return (`is TodoErrors.NotFound` over `AlreadyCompleted?`) | **CS8121** | that check |
| Add an error kind | **CS8509** | `OutcomeHttpExtensions.ToStatusCode`, until it has a status |
| Write `_`, `var x`, `{ }` or `Error` as an arm over errors | **ET0001** | that arm |
| Write a `switch` *statement* over errors (never checked for exhaustiveness) | **ET0002** | the `switch` keyword |
| Match a whole kind (`NotFoundError`) in a switch over an operation's errors | **ET0003** | that arm |
| Declare an error outside a `static class XxxErrors` | **ET0004** (warning, so an error here) | the record |
| `(T value, _) = ...`, or read `value` before checking the error | **ET0006** | the deconstruction |
| Derive an error kind outside this assembly | **CS9382** | the record |
| Instantiate a kind (`new NotFoundError(...)`) | **CS0144** | the `new` |
| Give a routed plain request no outcome handler, or two | **ELG006** | the request |
| Return anything but an `Outcome<...>` from a request handler | **ET0007** | the handler class |
| `throw` in a handler, filter, pipeline step or method returning an outcome (only `UnreachableException` may be thrown) | **ET0008** | the `throw` |
| `catch` outside an `[ErrorAdapter]` member or type | **ET0009** | the `catch` |
| Call `SaveChanges(Async)`, `First(Async)`, `Single(Async)`, `Last(Async)` or `ElementAt` where errors are values | **ET0010**, naming the adapter to call | the call |
| Give a request rules without listing `RequestErrors.Invalid` in its handler's outcome | **ET0011** | the handler class |
| Call `FirstOrDefault`, `SingleOrDefault`, `LastOrDefault`, `ElementAtOrDefault` (or their `Async` forms), `Find` or `FindAsync` in feature code or on a request's path | **ET0012**, naming the `FirstOrError` to call | the call |

ET0005 belonged to an earlier attribute-based design and is retired; don't reuse the ID.

## Where the pieces are

| Piece | File |
|---|---|
| Error kinds | `Common/Errors/Error.cs` |
| `IOutcome`, `Failure()`, `Match()` | `Common/Errors/Outcome.cs` |
| `FirstOrErrorAsync`, `SaveChangesOrErrorAsync` | `Common/Persistence/PersistenceOutcomeExtensions.cs` |
| `PersistenceErrors` | `Common/Persistence/PersistenceErrors.cs` |
| Status mapping, problem details, `ToHttpResult`, `ProducesErrors` | `Common/Errors/OutcomeHttpExtensions.cs` |
| OpenAPI descriptions and per-status `code` enums | `Common/OpenApi/ErrorResponsesOperationFilter.cs` |
| `Outcome`/`Errors` unions (post-initialization output) | `VerticalSlice.Api.Generator/OutcomeArities.cs` |
| ET0001–ET0006 | `VerticalSlice.Api.Generator/ErrorHandlingAnalyzer.cs` |
| ET0007–ET0012 | `VerticalSlice.Api.Generator/ErrorsAsValuesAnalyzer.cs` |
| `[ErrorAdapter]`, `[FailsWith]`, `OutcomeFailure` | `Common/Errors/` |
| `ServerErrors`, `RequestErrors`, `PagingErrors`, `CurrentUserErrors` | `Common/Errors/` |
| `HttpExceptionAdapter` (ASP.NET's exceptions as values) | `Common/Exceptions/HttpExceptionAdapter.cs` |
| Pipelines and aliases from outcome handlers | `VerticalSlice.Api.Generator/PipelinesEmitter.cs` |
| Endpoints for outcome requests | `VerticalSlice.Api.EndpointWriter/EndpointsEmitter.cs`, `ResponseAnalyzer.cs` |
| Tests | `VerticalSlice.Api.Tests.Integration/Errors/`, `Features/Todos/TodoCompleteCommandTests.cs` |

Generated sources are written to `VerticalSlice.Api/obj/<Configuration>/net11.0/generated/` for reading. When a generator output is renamed, delete that folder and build with `--no-incremental` to see the current output.
