# Errors as values

Expected failures (a missing todo, an email that's taken) are **returned**, never thrown. Exceptions are only for bugs and infrastructure faults, which become a generic 500. The compiler checks that every caller handles every error an operation declares: adding one breaks the build wherever it's ignored.

Needs C# 15 (`union`, `closed`), so the solution targets .NET 11. Every warning is an error (`Directory.Build.props`); the one that matters most here is **CS8509**, a switch expression that misses a case.

Every endpoint works this way. The worked example below is `POST /api/v1/todos/{id}/complete` (`apps/api/src/VerticalSlice.Api/Features.Todos/Commands/TodoCompleteCommand.cs`).

The types live in the kernel (`packages/dotnet/VerticalSlice.Kernel/Errors`), so every app in the repo shares them; the specific errors live in each app's features. Paths below without a prefix are relative to the kernel.

## The model

```
Error                          closed: its only direct children are the kinds, all in the kernel
├── ValidationError            400, carries the offending field, if there is one
├── UnauthorizedError          401
├── ForbiddenError             403
├── NotFoundError              404
├── ConflictError              409
├── PreconditionFailedError    412, an If-Match that no longer names the current version
├── UnsupportedMediaTypeError  415
├── UnprocessableError         422, a well-formed request that can't be applied as sent
├── TooManyRequestsError       429
├── UnavailableError           503, a service the request needs is down; sent with Retry-After
└── UnexpectedError            500, always sent as server.error
      └── sealed records       one per failure, nested in the feature's XxxErrors class
```

- **Kinds** (`Error.cs`) map to HTTP statuses in one place, `OutcomeHttpExtensions.ToStatusCode`. Add a kind only for a new status; the build fails there until it's mapped.
- **Why `Error` is `closed` and the kinds are `abstract`.** A `closed` type can only be derived in its own assembly (CS9382 elsewhere). That's what `Error` needs: the set of kinds is fixed, so a switch naming all eleven is exhaustive with no discard. The kinds can't be `closed` too, because every app derives its own specific errors from them in its own assembly. They're `abstract` instead, which still stops anyone building a bare `NotFoundError` (CS0144). Switches over an operation's errors stay exhaustive because they switch over `Errors<...>`, a union of the listed sealed records, not over a kind.
- **Specific errors** live with their feature, one sealed record each:

  ```csharp
  public static class TodoErrors
  {
      private const string Prefix = "todo.";

      public sealed record NotFound(TodoId Id)
          : NotFoundError(Prefix + "not_found", "Todo not found")
      {
          public override string Detail => $"No todo with id '{Id}' exists in your organization.";
      }
  }
  ```

  `Code` is stable, unique and never reused; clients branch on it. `Message` names the kind of failure, is the same every time and becomes the problem's `title`. `Detail` says what happened this time and what to do about it, and may carry IDs and field names, never anything the caller couldn't see. Every error overrides it (`ErrorTextTests`).
- **`Outcome<T, TError1..N>`** is the success value or one of the listed errors. **`Errors<TError1..N>`** is its error half. Both are generated for 1 to 12 errors (`packages/dotnet/VerticalSlice.Generator/OutcomeArities.cs`; raise `ErrorTypes.MaxErrors` for more).

## Using it

The **handler's declaration is the single source of truth** for what an operation can return. The request is a plain record carrying only its route attribute:

```csharp
using TodoCompleteOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Complete a todo</summary>
/// <remarks>Marks the todo as completed and returns it.</remarks>
[Authorize]
[ActionCommand(Routes.Todos.Complete)]
public sealed record TodoCompleteCommand([FromRoute] TodoId Id);

public sealed class TodoCompleteCommandHandler(IApplicationDbContext dbContext, IDateTimeService dateTime)
    : IRequestHandler<TodoCompleteCommand, TodoCompleteOutcome>
{
    public async Task<TodoCompleteOutcome> HandleAsync(TodoCompleteCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext.GetQueryable<Todo>()
            .FirstOrErrorAsync(t => t.Id == request.Id, () => new TodoErrors.NotFound(request.Id), cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;                                   // an error converts implicitly

        // An action is idempotent: completing a completed todo changes nothing, and the save writes nothing.
        todo.Complete(dateTime.UtcNow);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoCompleteOutcome>();    // every save error, unchanged (ET0015 checks the outcome lists them)

        return todo.ToTodoViewModel();                      // so does the value
    }
}
```

From that one declaration:

| Derived | By | Where |
|---|---|---|
| The request's pipeline and DI registration | `RegistrationsGenerator` (`PipelineModel`) | generated `Pipelines.g.cs` |
| `TodoCompleteCommandOutcome` alias, for callers | `RegistrationsGenerator` | generated `Outcomes.g.cs` |
| The endpoint: the value itself as the body, with the status its route attribute sets (see [On the wire](#on-the-wire)), or the error's problem details | endpoint writer | `Features.Todos/TodosEndpoints.cs` |
| One documented problem response per status, described by its errors | `ProducesErrors<TOutcome>()` + `ErrorResponsesOperationFilter` | OpenAPI / Swagger |

The handler's own declaration can't use the alias, because the generator needs that declaration to create it. Everywhere else it works.

**Go-style deconstruction.** `(Todo todo, TodoErrors.NotFound? error) = outcome;` gives a non-nullable `todo` (holding `default` on failure, like Go's zero value), so call sites never need `!`. Analyzer rule ET0006 makes that safe: the very next statement must check the error and must return or throw. In expressions, use `outcome.TryGetValue(out Todo todo, out TodoErrors.NotFound? error)`, whose nullability the compiler tracks on both sides.

**Name the error you're handling.** Check it by type: `if (error is TodoErrors.NotFound) return error;` says which error is handled, and the compiler and ET0006 check it:

- Naming an error the step can't return is **CS8121**.
- ET0006 accepts a type check only when it covers every error `error` can hold. When the step gains an error, `error` becomes `Errors<...>?`, the check no longer covers it, and that line fails with **ET0006** until the handler decides what to do with the new one.

A step with several errors can't be covered by one type. Pass them on with `PassOn`, with a `Replace` before it for each one that needs a different answer (see [Database errors](#database-errors) below); **ET0015** names any error the outcome doesn't list, including one the step gains later:

```csharp
(User user, Errors<UserErrors.NameRequired, UserErrors.EmailInvalid>? error) = User.Create(...);

if (error is { } failed)
    return failed.PassOn<UserCreateOutcome>();
```

Write a switch that names each error only when an answer has to await something, which a `Replace` lambda can't, as `RefreshAccessTokenCommand` does for a reused refresh token. A new error breaks it with **CS8509**, naming the new case.

Only the first deconstruction in a method can be called `error` (C# won't declare a name twice), so name later ones after their step: `(IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGeneratorService.GenerateUserTokenAsync(...);` (`LoginWithEmailCommand`). Naming the one error of a single-error outcome in a switch isn't an ET0001 catch-all either: the arm stops covering the input as soon as a second error is added.

Write explicit types everywhere, outcome deconstructions included (`.editorconfig` sets this). A save's result is `SaveErrors?`, a global alias for its `Errors<...>`.

**EF Core without nulls or catches.** `PersistenceOutcomeExtensions` (the app's `Common/Persistence`) turns EF's failure signals into error values:

| Method | Returns | The error when |
|---|---|---|
| `query.FirstOrErrorAsync(predicate, () => error, ct)` | `Outcome<T, TError>` | nothing matches; the caller names its feature's error |
| `query.FirstOrErrorAsync(() => error, ct)` | `Outcome<T, TError>` | the query, already filtered, ordered or projected, has no rows |
| `items.FirstOrError(predicate, () => error)` | `Outcome<T, TError>` | nothing in a collection already in memory matches (on a query it's a compile error: use the async one, which runs in SQL) |
| `dbContext.SaveChangesOrErrorAsync(ct)` | `SaveErrors?`: `Errors<PersistenceErrors.Duplicate, PersistenceErrors.ReferenceMissing, PersistenceErrors.Changed, PersistenceErrors.SaveFailed>?` (a save has no value: like Go's `err`) | the database refuses the save |

**A miss is an error, never a null.** A lookup that can find nothing returns the miss as an error the caller names (`FirstOrErrorAsync`, `FirstOrError`); `FirstOrDefault`, `SingleOrDefault`, `Find` and the like are ET0012 in feature code. When a miss isn't a failure (a first provider sign-in creates the account; a user with no organization still gets a token), check the error and return what a miss means, in a small helper, so ET0006 still holds: see `LoginWithProviderCommandHandler.FindOrCreateAccountAsync` and `TokenGenerator.ActiveOrganizationOfAsync`. Errors made only for this (`AuthErrors.AccountNotFound`, `AuthErrors.NoActiveOrganization`) are handled where they're found and never reach a client. Two places may still use `OrDefault`: a lambda that becomes an expression tree (SQL, where no row is a null column the projection shapes), and a view model's mapping.

**Database errors.** [EntityFramework.Exceptions](https://github.com/Giorgi/EntityFramework.Exceptions) (`UseExceptionProcessor()` in `Program.cs`) turns the database's error codes (SQL Server, PostgreSQL or SQLite) into exceptions, and the save returns each one as a value. The first three are 409s:

| Error | When |
|---|---|
| `PersistenceErrors.Duplicate` | a unique index refuses the save, such as a slug another request took between the handler's check and its insert. It names each column at fault in `errors`, the way a handler's own clash check does |
| `PersistenceErrors.ReferenceMissing` | a foreign key refuses it: the row it refers to doesn't exist, or was deleted in between |
| `PersistenceErrors.Changed` | a row it changes was changed or deleted since it was read. An `IVersioned` entity's `Version` is its concurrency token, so another request's update in between causes it too; on an entity without one only a deletion does, and handlers usually answer with their not-found error |

A save's errors always end in `PassOn`. When the handler passes every one on unchanged, that's one line, and **ET0015** fails the build if the outcome doesn't list each error:

```csharp
if (saveError is { } failed)
    return failed.PassOn<TodoCompleteOutcome>();
```

Where the client needs a specific answer, put a `Replace` before `PassOn` for each error that gets one. Its lambda names the error by its parameter's type and returns the answer: one of the feature's errors, or the success value. The errors no `Replace` names are passed on unchanged:

```csharp
if (saveError is { } failed)
    return failed
        // A lost race answers like the pre-check: 409, organization.details_taken, the field named.
        .Replace((PersistenceErrors.Duplicate duplicate) => new OrganizationErrors.DetailsTaken(duplicate.FieldErrors))
        // Deleted by someone else in between: answer as if it were never there.
        .Replace((PersistenceErrors.Changed changed) => new OrganizationErrors.NotFound(request.Id))
        .PassOn<OrganizationUpdateOutcome>();
```

ET0015 reads the whole expression: the outcome must list every error left and every answer, so keep the `Replace` calls and `PassOn` together. Code with no outcome to return, such as a startup task that only logs the failure, reads `failed.Error`, the error as the `Error` every one derives from. `Replace` and `PassOn` work on any `Errors<...>`, not only a save's.

Anything else the database refuses, such as a lost connection or a value too long for its column, is `PersistenceErrors.SaveFailed`: a 500. SQLite doesn't check a column's length, so validate lengths on the request. The in-memory database used in development and tests enforces no unique indexes or foreign keys, so these only happen on a real database.

## On the wire

A success is the value itself, with no envelope. The route attribute sets the status:

| Attribute | Success |
|---|---|
| `[Query]`, `[UpdateCommand]` (PUT), `[PatchCommand]`, `[ActionCommand]` (a POST that changes state, safe to repeat) | `200` with the value |
| `[CreateCommand(location: ...)]` | `201` with the value and `Location` |
| any whose outcome's value is `Done`: every `[DeleteCommand]`, and logout | `204`, no body |
| a list query returning `Page<T>` | `200` with `{ "data": [...], "nextCursor": "..." }`; `nextCursor` is left out on the last page |

A value that implements `IVersioned` is sent with its `ETag`. Handlers return values only: building an HTTP result in feature code is **ET0013**.

A failure is `application/problem+json` (RFC 9457), and `traceId` is the same as the `Request-Id` response header:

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

`code` is the error's `Code`, and clients branch on it. `type` is built from it, so it is stable too. An error with fields (a `ValidationError`, or one that implements `IHasFieldErrors`) adds `errors`, which maps each field to its messages:

```json
{
  "type": "/problems/user.details_taken",
  "title": "The details are already in use",
  "status": 409,
  "detail": "2 fields are already in use by another user. Change them and resend the request.",
  "errors": {
    "email": ["Email is already in use."],
    "phoneNumber": ["Phone number is already in use."]
  },
  "code": "user.details_taken",
  "traceId": "3b1846154fabd98aeccbb730439e736a"
}
```

An error that knows how long the caller must wait implements `IHasRetryAfter` (its `RetryAfter` is a `TimeSpan`), and the response carries it as `Retry-After`, in whole seconds rounded up, never in the body: `AuthErrors.TooManyAttempts`, a sign-in locked for one email, is the example. On an endpoint that's also rate-limited, the OpenAPI document lists its code under the same 429 as `request.rate_limited`.

Failures ASP.NET produces before a handler runs use the same shape: a missing or invalid token (`request.unauthenticated`, 401), an unknown route (`request.route_not_found`, 404), a method the route doesn't take (`request.method_not_allowed`, 405), an `Accept` that rules out JSON (`request.not_acceptable`, 406), a body in another content type, such as `application/json` for a PATCH (`request.unsupported_media_type`, 415) and the rate limiter (`request.rate_limited`, 429, with `Retry-After`).

## Adding an endpoint this way

1. Add the errors to the feature's `XxxErrors` class (create `Features.<Feature>/<Feature>Errors.cs` if it has none).
2. Write the request as a plain record with its route attribute.
3. Name the handler's outcome once, as a file-local alias right after the file's `namespace` line, one item per line, named after the request without `Command`/`Query`:
   ```csharp
   namespace VerticalSlice.Api.Features.Todos.Commands;

   using TodoCompleteOutcome = Outcome<
       TodoViewModel,
       TodoErrors.NotFound,
       PersistenceErrors.Changed,
       PersistenceErrors.SaveFailed>;
   ```
   Then write the handler as `IRequestHandler<TRequest, TodoCompleteOutcome>`, returning `Task<TodoCompleteOutcome>`. After `namespace` the alias sees the file's `using`s, so nothing needs its full name; without the suffix it can't clash with the generator's global `TodoCompleteCommandOutcome`, which the handler can't use because it's generated from this declaration. `TValue` must be a class: a view model, `Page<T>` for a list, or `Done` when there's nothing to send back. It's the whole response body. If the request has rules, list `RequestErrors.Invalid` (ET0011). A handler that can only fail by fault lists `ServerErrors.Unexpected`: every endpoint already documents it, so the outcome states the truth and the contract doesn't change.
4. Finish with [Add a feature](../../../../README.md#add-a-feature) in the root README: build, commit the files the build writes (including `operations.txt` and `api.json`), and test.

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
- **What the client sees.** A failure the client can fix is a `ValidationError`, `ConflictError` and so on, with a message that says how. One it can't (an outage, a misconfiguration, a bug in a library) is an `UnavailableError` when the same request can work later (a provider that's down: 503 with `Retry-After`), and otherwise an `UnexpectedError`. Both carry the exception as `Cause`, for logs, never for the response.
- **One code for every 500.** Whichever `UnexpectedError` a handler returns, the client gets `server.error`, because it can do the same about each. `ServerErrorLoggingStep` logs the specific code and the cause, under the trace ID the client was given as `traceId`.
- **Faults.** Whatever no adapter catches still ends as a 500 with `ServerErrors.Unexpected` (`ExceptionHandlingFilter`, `GeneralExceptionHandler`, `HttpExceptionAdapter`), in the same shape as every other error and with nothing about the cause. A value ASP.NET can't bind, such as an ID not in the ID format, becomes `RequestErrors.Malformed`.

## Filters

An endpoint filter that can answer instead of the handler returns the error's `ToProblem()` and declares the error with `[FailsWith(typeof(...))]`, as `FeatureGateFilter` does with `FeatureErrors.Disabled`. The endpoint writer passes those to `ProducesErrors`, so every endpoint the filter wraps documents them.

## What breaks, and where

| You do this | The build fails with | At |
|---|---|---|
| Add an error to an operation's or domain method's `Outcome<...>` | **CS8509** naming the error | every switch over its errors that doesn't handle it, such as a handler's re-wrap |
| Add an error to a step the handler checks by type (`if (error is A) return error;`) | **ET0006** "doesn't cover every error" | that check |
| Check for an error the step can't return (`is TodoErrors.NotFound` over `AuthErrors.TokenSigningFailed?`) | **CS8121** | that check |
| Add an error kind | **CS8509** | `OutcomeHttpExtensions.ToStatusCode`, until it has a status |
| Write `_`, `var x`, `{ }` or `Error` as an arm over errors | **ET0001** | that arm |
| Write a `switch` *statement* over errors (never checked for exhaustiveness) | **ET0002** | the `switch` keyword |
| Match a whole kind (`NotFoundError`) in a switch over an operation's errors | **ET0003** | that arm |
| Declare an error outside a `static class XxxErrors` | **ET0004** (warning, so an error here) | the record |
| `(T value, _) = ...`, or read `value` before checking the error | **ET0006** | the deconstruction |
| `errors.PassOn<TOutcome>()`, or `errors.Replace(...)...PassOn<TOutcome>()`, where `TOutcome` lists neither an error left in `errors` (or its kind) nor a `Replace` answer (also after adding an error to the step) | **ET0015**, naming the error | the call |
| Derive an error kind outside this assembly | **CS9382** | the record |
| Instantiate a kind (`new NotFoundError(...)`) | **CS0144** | the `new` |
| Give a routed plain request no outcome handler, or two | **ELG006** | the request |
| Return anything but an `Outcome<...>` from a request handler | **ET0007** | the handler class |
| `throw` in a handler, filter, pipeline step or method returning an outcome (only `UnreachableException` may be thrown) | **ET0008** | the `throw` |
| `catch` outside an `[ErrorAdapter]` member or type | **ET0009** | the `catch` |
| Call `SaveChanges(Async)`, `First(Async)`, `Single(Async)`, `Last(Async)` or `ElementAt` where errors are values, or `IDistributedCache` (`Get`, `Set`, `Remove`, `Refresh` and their string forms) anywhere outside an `[ErrorAdapter]` | **ET0010**, naming the adapter to call | the call |
| Give a request rules without listing `RequestErrors.Invalid` in its handler's outcome | **ET0011** | the handler class |
| Call `FirstOrDefault`, `SingleOrDefault`, `LastOrDefault`, `ElementAtOrDefault` (or their `Async` forms), `Find` or `FindAsync` in feature code or on a request's path | **ET0012**, naming the `FirstOrError` to call | the call |
| Build an HTTP result (`TypedResults.*`, `Results.*`) in feature code. Return the value, or `Done` for no body, and the route attribute decides the status | **ET0013** | the call |
| Give a request a route attribute but neither `[Authorize]` nor `[AllowAnonymous]` (there's no fallback policy, so it would be open to anyone; whether it can be answered with `RequestErrors.Unauthenticated` is now a decision someone wrote down) | **ET0014** | the request |

ET0005 belonged to an earlier attribute-based design and is retired; don't reuse the ID.

## Where the pieces are

| Piece | File |
|---|---|
| Error kinds | `Errors/Error.cs` |
| `IOutcome`, `Failure()`, `Match()` | `Errors/Outcome.cs` |
| `FirstOrErrorAsync`, `SaveChangesOrErrorAsync` | `apps/api/src/VerticalSlice.Api/Common/Persistence/PersistenceOutcomeExtensions.cs` (an app's, since the kernel has no EF Core) |
| `PersistenceErrors` | `apps/api/src/VerticalSlice.Api/Common/Persistence/PersistenceErrors.cs` |
| `GetStringOrErrorAsync`, `SetStringOrErrorAsync`, `RemoveOrErrorAsync`, `CacheErrors` | `apps/api/src/VerticalSlice.Api/Common/Caching/` |
| Status mapping, problem details, `ToHttpResult`, `ProducesErrors` | `Errors/OutcomeHttpExtensions.cs` |
| OpenAPI descriptions and per-status `code` enums | `OpenApi/ErrorResponsesOperationFilter.cs` |
| `Outcome`/`Errors` unions (post-initialization output) | `packages/dotnet/VerticalSlice.Generator/OutcomeArities.cs` |
| ET0001–ET0006, ET0015 | `packages/dotnet/VerticalSlice.Generator/ErrorHandlingAnalyzer.cs` |
| `PassOn`, `Replace` and `Error` (on every `Errors<...>`) | `packages/dotnet/VerticalSlice.Generator/OutcomeArities.cs`; `ErrorReplacements.cs` |
| ET0007–ET0013 | `packages/dotnet/VerticalSlice.Generator/ErrorsAsValuesAnalyzer.cs` |
| ET0014 | `packages/dotnet/VerticalSlice.Generator/AccessDeclarationAnalyzer.cs` |
| `[ErrorAdapter]`, `[FailsWith]`, `OutcomeFailure` | `Errors/` |
| `ServerErrors`, `RequestErrors` | `Errors/` |
| `PagingErrors`, `IdempotencyErrors` | `Http/` |
| `CurrentUserErrors` | `apps/api/src/VerticalSlice.Api/Common/Identity/` |
| `HttpExceptionAdapter` (ASP.NET's exceptions as values) | `Errors/Exceptions/HttpExceptionAdapter.cs` |
| Pipelines and aliases from outcome handlers | `packages/dotnet/VerticalSlice.Generator/PipelinesEmitter.cs` |
| Endpoints for outcome requests | `packages/dotnet/VerticalSlice.EndpointWriter/EndpointsEmitter.cs`, `ResponseAnalyzer.cs` |
| Tests | `apps/api/tests/VerticalSlice.Api.Tests.Integration/Errors/`, `Features/Todos/TodoCompleteCommandTests.cs` |

Generated sources are written to each project's `obj/<Configuration>/net11.0/generated/` for reading. When a generator output is renamed, delete that folder and build with `--no-incremental` to see the current output.
