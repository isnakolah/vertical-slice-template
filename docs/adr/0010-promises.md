# 0010: Requests and entities state their promises, and property-based tests check them through the API

**Status:** accepted.

## Context

The integration tests check examples someone thought of: one caller, one todo, one body. Access bugs live between the examples: a member of one organization reading another's todo, a plain member doing what only an admin may do, a refused request that still saves. The rules behind those answers were spread over filters, `ICurrentUserAccess` and handlers, and no file said, for a given endpoint, who may send it and what it does.

Agents that build on this template change many endpoints at once. They need one place, beside the request, that says what must stay true, and a check that fails with a small, readable case when it stops being true.

## Decision

**Every request states its promises.** Each request record implements `IHasRequestPromises<TSelf>` (`apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs`). Its `Promises` method says:

- what the route is about, and who can see it (`IsAbout<Todo>().SeenBy(Audience.ItsMembers).OthersGet<TodoErrors.NotFound>()`); anyone else gets that error, as if it didn't exist. `SeenAs<TOther>()` copies both from another request, such as the list the entity is shown in;
- who may send it (`IsSentBy(...)`); anyone else who can see it gets 403. `NotEnough(audience, because:)` says who is shut out on purpose, and contradicts an `IsSentBy` that later lets them in;
- when it says no: `Refuses<TError>(when:)`, a rule given the entity and any of the request, its caller and what's saved, such as the last-admin 409. Rules are checked in the order they're stated, before the request does anything;
- what it does: `Reads`, `ReadsOnlyIf(...).OtherwiseGets<TError>()`, `Lists`, `Does` (with the entity method it calls), `Creates` (with the factory that makes the new entity), `Deletes`, `Sets` (with the factory that makes the row: an upsert such as a feature toggle, see below), `Replaces<T>(which:, with:)` (a set of rows, such as a member's roles, becomes the ones the request names), `Answers` (succeeds for any input), or `RefusesUnknownInput<TError>()` (a guessed secret gets only this error);
- what else is true of it, after what it does:

  | Statement | Says |
  |---|---|
  | `AndLeaves<T>(which:, holds:)` | one more row it leaves, such as the creator's admin membership |
  | `AndLeavesEvery<T>(which:, holds:)`, `AndDeletesEvery<T>(which:)` | what happens to every row that matched before the request |
  | `AlsoChanges<T>(because:)` | an entity it also saves, and why |
  | `Keeps<T>(which:)` | rows close to those it changes that stay exactly as they were, such as the member's roles in other organizations |
  | `Emails(to, when:)` | who it emails, and when, if not always; an email sent by an event handler in the background counts |
  | `Afterwards<TQuery>().Succeeds()`, `.Gets<TError>()` | what the same caller gets from a query about it next: a deleted todo can't be read, a suspended organization still can |
  | `SentAgain().ChangesNothing()` | the same request again succeeds, saves nothing and emails nobody, so a client can retry |
  | `SentAgain().Gets<TError>()` | what deleting it again gets, when that isn't `OthersGet`'s error: removing a membership again gets `organization.member_not_found`, while a stranger gets `organization.not_found` |
  | `AlikeFor(member)` | the answer is the same whether or not anyone has that value, so it can't reveal who has an account |
  | `Ignores(member)` | the API accepts this member but doesn't use it yet; fails once it does |

**They read as the lines they print, and need no comments.**

They must be extremely easy to read: someone new to the code understands each one on the first read. An agent that comes across one that isn't asks the developer whether to reword it or upgrade the vocabulary, showing how it reads now and how it would read, instead of leaving it or changing it unasked.

1. Each method is named as its line reads: `IsSentBy` prints "sent by".
2. Every statement is checked. The only prose is a `because:`, which is printed on its statement's line.
3. A condition prints its own code, so the line can't disagree with it. When the line reads badly, name the condition on the entity, as `OrganizationUser.OtherActiveAdminsOf(membership)` does, and use it in the handler too. `Replaces` and `Keeps` print such a name as words: `Keeps<UserRole>(which: UserRole.HeldElsewhereBy)` is "keeps every user role held elsewhere by the membership".
4. An entity can say what it's called: `[Noun("membership")]` on `OrganizationUser`.
5. `Sets` prints the row its factory makes, field by field, not the factory's name. The tests run the factory on made-up inputs, changing one at a time, to find which input each field comes from. The entity's unique index says which fields pick the row out. So a change to the factory's body changes the lines, and a person approves it:

   ```
   sets exactly one feature override, for feature: request.FeatureId, scope: User, user: user.Id
   sets the feature override to enabled: request.State.Enabled
   sets the feature override, keeping its rollout percentage, starts on and ends on
   ```

   The check finds the one live row with that key. Its key and set fields must be the factory's, and every field the factory leaves empty must be what a row already there had.

A promise that needs a saved entity, such as the organization a new role goes into, reads it with `caller.Find<Organization>(id)`; outside the tests it throws.

```csharp
public static void Promises(RequestPromises<TodoCompleteCommand> it) => it
    .IsAbout<Todo>().SeenBy(Audience.ItsMembers).OthersGet<TodoErrors.NotFound>()
    .IsSentBy(Audience.ItsMembers)
    .Does((todo, request, caller) => todo.Complete(caller.Now))
        .SentAgain().ChangesNothing();
```

Nothing calls `Promises` in production. A routed request that doesn't implement it fails the build (`ELG028`), and `RequestPromisesTests` fails too.

**Five guards catch what a request leaves unsaid.**

- A comment in or directly above `Promises` fails the build (`ELG029`): nothing checks a comment, and one had already become partly wrong.
- A request that succeeds may save only what its statements name. The failure prints the statements to choose from.
- A request that succeeds may email only whom its `Emails` statements name, and one that's refused emails nobody. The tests replace the event publisher with one they can wait for, so this needs no sleeping.
- Every error a handler can return is named by a statement, returned by the entity method it `Does`, or one any request can return (`PromisesAccountForErrorsTests`). The errors no generated case reaches yet are listed there, with why, and in [promises-unstated-errors](../issues/promises-unstated-errors.md).
- These statements fail when no generated case reached them, so they can't pass by checking nothing: the effect, what `Sets` keeps (a case must start with the row already there), what `Replaces` adds, takes away and leaves in place, and every other statement but `AndLeaves`, which is checked each time.

A route value that isn't the subject's ID, such as the `organizationId` of `/organizations/{organizationId}/members/{memberId}`, is taken from the subject's member of the same name.

**Entities state their own promises.** An entity that implements `IHasPromises<T>` (in a `<Entity>.Promises.cs` partial beside it) says what is always true (`Always`), what stays true once it happens (`Once(...).ThenAlways(...)`), and what each method guarantees (`When` blocks using `Promise`, `Given`, `Snapshot` and `Unchanged` from `PromiseStatements`).

**Property-based tests check both, with CsCheck.**

- `EntityPromisesTests` runs generated sequences of each entity's `When` blocks on generated values, and checks every promise after every step. A failure is shrunk to the shortest sequence that breaks it.
- `RequestPromisesTests` sends every request through the real API, in-process, on an in-memory database of its own. For each generated case it saves a fresh world of three organizations and five people, then sends the request as each of: someone not signed in, an organization's admin, a member, another organization's admin, and a system admin. It predicts each answer from the promises, in the pipeline's order (401, 404, 403, then the effect), and checks the status, the error code, what was saved (a refused request must save nothing), and that the entity still keeps its own promises. The route, method and success status come from the request's attributes, so nothing about the endpoint is written twice.
- `PROMISE_ITERATIONS` sets how many cases each request gets (12 by default; raise it to look harder).
- `RequestPromisesDatabaseTests` runs the same checks on the app's real database (`[Trait("Category", "Database")]`, so wherever the other database tests run), and sends each request that decides, deletes or leaves a row a second time, twice at once. Each of the pair must succeed or get a 409 (`persistence.changed` or `persistence.duplicate`; a delete may also get its 404), at least one must succeed, and the state afterwards must still be what the promise says. `PROMISE_DATABASE_ITERATIONS` sets its cases (3 by default).
- `ProjectionSqlTests` reads the SQL every view model's projection sends, offline with `ToQueryString`, and fails when an ID is cast to text in SQL: clients would get the row number instead of the encoded ID. CI's build-and-test job runs it once per database.

**Each type's snapshot is the reviewable record.** `apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/Promises/<Type>.txt` lists each promise a request or entity makes, one a line, sorted. Outside CI, `PromisesContractTests` and `EntityPromisesTests` add a promise its snapshot doesn't list yet, so nobody pastes lines by hand; on CI (`CI=true`) a missing line fails. The tests never remove or change a line: one that's no longer made fails, and so does a snapshot whose type makes no promises any more. As with `operations.txt`, a removed or changed line means someone changed who may do what, and a reviewer should see it. One file per type keeps parallel changes from conflicting. (Until [promises-snapshots](../issues/promises-snapshots.md), all of them were in one `promises.txt`.)

**Refined types** (`[Text]`, `[WholeNumber]` in `VerticalSlice.Kernel/Primitives/RefinedTypes.cs`) let a DTO member carry its rules in its type. The generator writes the wrapper, and the OpenAPI document shows the rules. No feature uses them yet.

## Consequences

- Adding or changing a request means adding its promises. Running the tests adds the lines they produce to its snapshot.
- A new body type needs a generator in `PromiseChecking/RequestInputs.cs`, and a new entity a request is about needs one in `PromiseChecking/Subjects.cs`. The checker says which one is missing.
- The request checks take about two minutes at 12 iterations. Each request gets its own host: one host shared by all of them grew past 7 GB and stalled.
- What it doesn't check:
  - `Answers` only checks that the request succeeds (the sign-in and token requests).
  - `Creates` and `Does` compare value-type and text properties, not collections or related entities.
  - Races are only two identical requests at once, not two different ones.
  - `Replaces` isn't raced: two at once may each add the same row, unless a unique index stops the second.
  - `Emails` checks who gets an email, not what it says.
  - `AlikeFor` compares the answers, not how long they take.
  - A request may save any row of a type its statements name; the check is by type, not by row.
- Replacing the comments with statements also found, and fixed, a fault: a system admin got a 404 when removing a member of an organization they don't belong to.
- Writing the promises down found that `Permission.Create` keeps the description as sent, but `UpdateDescription` trims it. It's left as it is.
- Running them on a real database found, and this change fixed, three faults the in-memory tests couldn't show:
  - Every projection cast IDs to text in SQL, so lists sent raw row numbers (`"8"`) on all three databases. The mapping writer now emits `StrongIds.Encode(id)`, which EF leaves to C#.
  - Times came back from the database without a kind, so JSON wrote them without their `Z`. `UtcDateTimeConverter` marks them UTC as they're read.
  - A request that lost a race to change a permission or activate a user answered 404 for something that exists. It now answers 409 `persistence.changed`.

Revisit this if the request checks get too slow for every build (run them in a separate CI job), or if a request's effect can't be stated with these verbs.
