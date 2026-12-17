# Promises: how the code would read

**Status:** preview. Nothing here is built; every name is a proposal. It shows the Todos slice as it would look with
refined types and promises, so the syntax can be judged before ADR 0010 is written.

The whole thing a feature author learns is seven names:

| Name | Says |
|---|---|
| `[Text(...)]` | This string type only ever holds a value that meets its rules |
| `IHasPromises<T>` | This type states what its operations guarantee |
| `Always(name, condition)` | True of every value, before and after every operation |
| `When(name, (inputs) => { ... })` | For any such inputs, this happens; a block that reads like a unit test |
| `Given(name, condition)` | The block only covers inputs where this is true |
| `Snapshot(value)` | A copy of the value as it is now, to compare against later |
| `Promise(name, condition)` | This must be true here |

Rules about **what a value is** go in its type, in the signature. Rules about **what an operation does** go in
`Promises`. Handlers don't change shape: they still return `Outcome<...>` and are covered by tests, because no prover
sees through EF Core or HTTP.

## 1. Refined types

Today the title's rules live in [`TodoCreateDTO.Validate`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/DTOs/TodoCreateDTO.cs#L13-L17)
and [`TodoPatchDTO.Validate`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/DTOs/TodoCreateDTO.cs#L31-L38), and the
trimming lives in [`Todo.Create`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/Entities/Todo.cs#L41-L49) and
[`Todo.Update`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/Entities/Todo.cs#L51-L55). They move into two
declarations:

```csharp
// Features.Todos/Entities/TodoText.cs
namespace VerticalSlice.Api.Features.Todos.Entities;

/// <summary>A todo's title: not blank, at most 200 characters, stored trimmed.</summary>
[Text(MaxLength = TodoLimits.TitleMaxLength, Blank = Blank.Refused)]
public readonly partial record struct TodoTitle;

/// <summary>A todo's notes: at most 2000 characters, stored trimmed; blank notes are no notes.</summary>
[Text(MaxLength = TodoLimits.NotesMaxLength, Blank = Blank.MeansNone)]
public readonly partial record struct TodoNotes;
```

The generator writes the rest, as it does for `[StrongId]`:

- a private constructor that trims, so no code can build an invalid one;
- `From(string)`, returning `Outcome<TodoTitle, RequestErrors.Invalid>` for code that builds one from text;
- an implicit conversion to `string`, so view models and logs read it as text;
- the JSON converter, the OpenAPI schema (`"type": "string", "minLength": 1, "maxLength": 200`, as today) and the EF
  value converter, registered by convention in `ConfigureConventions` beside the strong IDs.

A request whose body breaks a rule gets today's 400 `RequestErrors.Invalid`, with the same field names and messages
("Title must not be empty."), and still lists every bad field at once: the validation step checks refined members along
with the other rules. **The wire contract doesn't change**, so `api.json` stays the same.

## 2. The DTOs

Before:

```csharp
public sealed record TodoCreateDTO : IValidatable
{
    [Example("Write the API contract")]
    public string Title { get; init; } = "";
    [Example("One page, with examples.")]
    public string? Notes { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Title).NotEmpty().MaxLength(TodoLimits.TitleMaxLength);
        rules.For(Notes).MaxLength(TodoLimits.NotesMaxLength);
    }
}
```

After:

```csharp
/// <summary>The body for creating a todo, or replacing one with PUT.</summary>
public sealed record TodoCreateDTO
{
    [Example("Write the API contract")]
    public required TodoTitle Title { get; init; }
    [Example("One page, with examples.")]
    public TodoNotes? Notes { get; init; }
}

/// <summary>
/// The JSON Merge Patch body for a todo: only the members sent change. <c>"notes": null</c> clears the notes; a title
/// can be changed but not cleared.
/// </summary>
public sealed record TodoPatchDTO
{
    [Example("Write the API contract")]
    public Optional<TodoTitle> Title { get; init; }
    [Example("One page, with examples.")]
    public Optional<TodoNotes?> Notes { get; init; }
}
```

The rules didn't disappear; the type states them. `IValidatable` stays for rules that relate fields to each other or
need more than one value, such as "the end date is after the start date".

## 3. The entity

```csharp
namespace VerticalSlice.Api.Features.Todos.Entities;

[StrongId] public readonly partial record struct TodoId;

public sealed partial class Todo : IAuditableEntity<TodoId>, IVersioned, IOrganizationOwned
{
    private Todo()
    {
    }

    #region AuditTrail
    // ... unchanged ...
    #endregion

    public OrganizationId OrganizationId { get; private set; }
    public TodoTitle Title { get; private set; }
    public TodoNotes? Notes { get; private set; }
    public bool IsCompleted { get; private set; }
    public DateTime? CompletedOn { get; private set; }

    public static Todo Create(OrganizationId organizationId, TodoTitle title, TodoNotes? notes) =>
        new() { OrganizationId = organizationId, Title = title, Notes = notes };

    public void Replace(TodoTitle title, TodoNotes? notes)
    {
        Title = title;
        Notes = notes;
    }

    /// <summary>Changes only the members sent; <c>"notes": null</c> clears the notes.</summary>
    public void Patch(Optional<TodoTitle> title, Optional<TodoNotes?> notes)
    {
        Title = title.Or(Title);
        Notes = notes.Or(Notes);
    }

    public void Complete(DateTime completedOn)
    {
        if (IsCompleted)
            return;

        IsCompleted = true;
        CompletedOn = completedOn;
    }

    public void Reopen()
    {
        IsCompleted = false;
        CompletedOn = null;
    }
}
```

The entity is `partial` so its promises can sit beside it in their own file, the way a feature's tests sit beside its
code.

### Its promises: `Todo.Promises.cs`

Each `When` block reads like a unit test: set up, act, then state what must be true. Its parameters mean "for any":
any title, any notes, any todo, any time. The tools pick them, not the author.

```csharp
// Features.Todos/Entities/Todo.Promises.cs
namespace VerticalSlice.Api.Features.Todos.Entities;

public sealed partial class Todo : IHasPromises<Todo>
{
    public static void Promises(Promises<Todo> promises)
    {
        promises.Always("is completed exactly when it has a completion time",
            todo => todo.IsCompleted == todo.CompletedOn.HasValue);

        promises.When("a todo is created", (OrganizationId organizationId, TodoTitle title, TodoNotes? notes) =>
        {
            Todo todo = Create(organizationId, title, notes);

            Promise("it starts open", !todo.IsCompleted);
            Promise("it keeps what was sent",
                todo.OrganizationId == organizationId && todo.Title == title && todo.Notes == notes);
        });

        promises.When("a todo is patched", (Todo todo, Optional<TodoTitle> title, Optional<TodoNotes?> notes) =>
        {
            Todo before = Snapshot(todo);

            todo.Patch(title, notes);

            if (!title.IsSet)
                Promise("a title not sent is kept", todo.Title == before.Title);

            if (!notes.IsSet)
                Promise("notes not sent are kept", todo.Notes == before.Notes);

            Promise("editing never completes or reopens", todo.IsCompleted == before.IsCompleted);
        });

        promises.When("a todo is completed", (Todo todo, DateTime now) =>
        {
            Todo before = Snapshot(todo);

            todo.Complete(now);

            Promise("it is completed", todo.IsCompleted);
            Promise("the title and notes don't change", todo.Title == before.Title && todo.Notes == before.Notes);

            if (before.IsCompleted)
                Promise("completing again keeps the first time", todo.CompletedOn == before.CompletedOn);
        });

        promises.When("a todo is reopened", (Todo todo) =>
        {
            Todo before = Snapshot(todo);

            todo.Reopen();

            Promise("it is open", !todo.IsCompleted);
            Promise("the title and notes don't change", todo.Title == before.Title && todo.Notes == before.Notes);
        });

        promises.When("an open todo is completed, then reopened", (Todo todo, DateTime now) =>
        {
            Given("it is open", !todo.IsCompleted);
            Todo before = Snapshot(todo);

            todo.Complete(now);
            todo.Reopen();

            Promise("it is back as it was", todo.IsCompleted == before.IsCompleted && todo.CompletedOn == before.CompletedOn);
        });
    }
}
```

How to read it:

- `Snapshot(todo)` keeps a copy of the todo as it was, so a promise can compare before and after by name.
- A promise that only holds in some cases sits under a plain `if`. There is no implication operator to decode.
- `Given` limits a block to the inputs it describes: the tools never try a completed todo in the last block.
- `Always` needs no block: the tools check it after every `When`, and after any sequence of them.
- `Promises` is never called by the app. It costs nothing at run time.

Nothing about the title's length or blankness appears here: `TodoTitle` already guarantees it, and the tools take it as
given.

## 4. The handlers

They barely change. The only edits are the method names that moved into the entity.

`TodoCreateCommandHandler`: no change at all. `request.Todo.Title` is already a `TodoTitle`.

`TodoPatchCommandHandler`, the one real edit, because "only the members sent change" is now the entity's promise
instead of two `Or` calls in the handler:

```diff
         RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, todo.Version);

         if (stale is RequestErrors.PreconditionFailed)
             return stale;

-        todo.Update(
-            title: request.Todo.Title.Or(todo.Title),
-            notes: request.Todo.Notes.Or(todo.Notes));
+        todo.Patch(request.Todo.Title, request.Todo.Notes);

         SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);
```

`TodoUpdateCommandHandler` calls `todo.Replace(...)` instead of `todo.Update(...)`. `TodoCompleteCommandHandler` and
`TodoReopenCommandHandler` don't change; their comment "Idempotent: a completed todo keeps its first completion time"
is now a proven promise, so it can point at it.

## 5. What the build says

Every promise is **proven** (Z3, for every input) or **checked** (thousands of generated inputs and operation
sequences, shrunk to the smallest failure). A promise the prover can't translate is checked and says why; nothing is
skipped.

All well:

```
Promises  Todo: 12 proven, 0 checked
```

A proof fails. Someone drops `CompletedOn = null` from `Reopen`:

```
Todo.cs(69,17): error VER0001: Todo.Reopen breaks "is completed exactly when it has a completion time".
    before  new Todo { IsCompleted = true, CompletedOn = 2026-01-01T00:00:00Z }
    after   new Todo { IsCompleted = false, CompletedOn = 2026-01-01T00:00:00Z }
```

A sequence fails. Someone makes `Patch` reset completion while editing, and the prover can't model the change, so the
checker finds it by running operations in random orders and shrinking to the shortest one that breaks:

```
Todo.Promises.cs(26,13): error VER0002: a sequence breaks "editing never completes or reopens".
    1. Todo.Create(organizationId: 1, title: "a", notes: null)
    2. todo.Complete(now: 2026-01-01T00:00:00Z)
    3. todo.Patch(title: "a", notes: (not sent))
    after 3: new Todo { IsCompleted = false, CompletedOn = null }
```

Something the prover can't translate yet, reported as information, never a warning (warnings are errors here):

```
Todo.Promises.cs(21,17): info VER0003: "a title not sent is kept" is checked, not proven:
    Optional<T>.Or isn't modelled yet.
```

## 6. What stays out

| Not promised here | Covered by |
|---|---|
| A todo in another organization answers 404 | The tenant query filter and its tests |
| `If-Match` and concurrent saves | `ETag.Check`, `IVersioned` and the concurrency tests |
| The save itself, and every error it returns | `SaveChangesOrErrorAsync`, ET0015 and the database tests |
| What the client sees | `api.json`, the contract tests and the flows |
