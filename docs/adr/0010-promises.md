# 0010: Requests and entities state their promises, and property-based tests check them through the API

**Status:** accepted.

## Context

The integration tests check examples someone thought of: one caller, one todo, one body. Access bugs live between the examples: a member of one organization reading another's todo, a plain member doing what only an admin may do, a refused request that still saves. The rules behind those answers were spread over filters, `ICurrentUserAccess` and handlers, and no file said, for a given endpoint, who may send it and what it does.

Agents that build on this template change many endpoints at once. They need one place, beside the request, that says what must stay true, and a check that fails with a small, readable case when it stops being true.

## Decision

**Every request states its promises.** Each request record implements `IHasRequestPromises<TSelf>` (`apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs`). Its `Promises` method says:

- what the route is about, and who can see it (`About<Todo, TodoErrors.NotFound>(seenBy: Audience.ItsMembers)`); anyone else gets that error, as if it didn't exist;
- who may send it (`Allows(...)`); anyone else who can see it gets 403;
- what it does: `Reads`, `ReadsIf`, `Lists`, `Decides` (with the entity method that decides), `Creates` (with the factory that makes the new entity), `Deletes` (or `Deletes<TGone>()` when deleting it again gets an error other than the subject's not-found, as removing a membership gets `organization.member_not_found` while a stranger gets `organization.not_found`), `Leaves` (exactly one row matching the request, in the state it says: an upsert such as a feature toggle), `Answers` (succeeds for any input), or `Refuses` (a guessed secret gets only one error).

A promise that needs a saved entity, such as the organization a new role goes into, reads it with `caller.Find<Organization>(id)`; outside the tests it throws.

```csharp
public static void Promises(RequestPromises<TodoCompleteCommand> promises) => promises
    .About<Todo, TodoErrors.NotFound>(seenBy: Audience.ItsMembers)
    .Allows(Audience.ItsMembers)
    .Decides((todo, request, caller) => todo.Complete(caller.Now));
```

Nothing calls `Promises` in production. A routed request that doesn't implement it fails the build (`ELG028`), and `RequestPromisesTests` fails too.

A route value that isn't the subject's ID, such as the `organizationId` of `/organizations/{organizationId}/members/{memberId}`, is taken from the subject's member of the same name.

**Entities state their own promises.** An entity that implements `IHasPromises<T>` (in a `<Entity>.Promises.cs` partial beside it) says what is always true (`Always`), what stays true once it happens (`Once(...).ThenAlways(...)`), and what each method guarantees (`When` blocks using `Promise`, `Given`, `Snapshot` and `Unchanged` from `PromiseStatements`).

**Property-based tests check both, with CsCheck.**

- `EntityPromisesTests` runs generated sequences of each entity's `When` blocks on generated values, and checks every promise after every step. A failure is shrunk to the shortest sequence that breaks it.
- `RequestPromisesTests` sends every request through the real API, in-process, on an in-memory database of its own. For each generated case it saves a fresh world of three organizations and five people, then sends the request as each of: someone not signed in, an organization's admin, a member, another organization's admin, and a system admin. It predicts each answer from the promises, in the pipeline's order (401, 404, 403, then the effect), and checks the status, the error code, what was saved (a refused request must save nothing), and that the entity still keeps its own promises. The route, method and success status come from the request's attributes, so nothing about the endpoint is written twice.
- `PROMISE_ITERATIONS` sets how many cases each request gets (12 by default; raise it to look harder).
- `RequestPromisesDatabaseTests` runs the same checks on the app's real database (`[Trait("Category", "Database")]`, so wherever the other database tests run), and sends each request that decides, deletes or leaves a row a second time, twice at once. Each of the pair must succeed or get a 409 (`persistence.changed` or `persistence.duplicate`; a delete may also get its 404), at least one must succeed, and the state afterwards must still be what the promise says. `PROMISE_DATABASE_ITERATIONS` sets its cases (3 by default).
- `ProjectionSqlTests` reads the SQL every view model's projection sends, offline with `ToQueryString`, and fails when an ID is cast to text in SQL: clients would get the row number instead of the encoded ID. CI's build-and-test job runs it once per database.

**`promises.txt` is the reviewable record.** `apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/promises.txt` lists each promise as `Type | promise`, sorted. `PromisesContractTests` and `EntityPromisesTests` fail when a declared promise isn't listed, or a listed one is no longer made. As with `operations.txt`, a removed or changed line means someone changed who may do what, and a reviewer should see it.

**Refined types** (`[Text]`, `[WholeNumber]` in `VerticalSlice.Kernel/Primitives/RefinedTypes.cs`) let a DTO member carry its rules in its type. The generator writes the wrapper, and the OpenAPI document shows the rules. No feature uses them yet.

## Consequences

- Adding or changing a request means adding its promises and the lines they produce. The failing test prints the lines to add.
- A new body type needs a generator in `PromiseChecking/RequestInputs.cs`, and a new entity a request is about needs one in `PromiseChecking/Subjects.cs`. The checker says which one is missing.
- The request checks take about two minutes at 12 iterations. Each request gets its own host: one host shared by all of them grew past 7 GB and stalled.
- What it doesn't check:
  - `Answers` only checks that the request succeeds (the sign-in and token requests).
  - `Creates` and `Decides` compare value-type and text properties, not collections or related entities.
  - Races are only two identical requests at once, not two different ones.
- Writing the promises down found that `Permission.Create` keeps the description as sent, but `UpdateDescription` trims it. It's left as it is.
- Running them on a real database found, and this change fixed, three faults the in-memory tests couldn't show:
  - Every projection cast IDs to text in SQL, so lists sent raw row numbers (`"8"`) on all three databases. The mapping writer now emits `StrongIds.Encode(id)`, which EF leaves to C#.
  - Times came back from the database without a kind, so JSON wrote them without their `Z`. `UtcDateTimeConverter` marks them UTC as they're read.
  - A request that lost a race to change a permission or activate a user answered 404 for something that exists. It now answers 409 `persistence.changed`.

Revisit this if the request checks get too slow for every build (run them in a separate CI job), or if a request's effect can't be stated with these verbs.
