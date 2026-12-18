# Testing and correctness backlog

Ideas for raising testing and correctness from strong to complete, not yet refined. None of them adds or changes an endpoint: each changes what the tests can find. Refine one at a time into its own file in this folder, following [.github/issue-instructions.md](../../.github/issue-instructions.md), and remove it from here when it is.

Where things stand (December 2026): errors are values and checked at compile time (ET0001–ET0015, the ELG rules); every request and entity states its promises, and property-based tests check them as five callers, on the in-memory database and on each real one ([ADR 0010](../adr/0010-promises.md)); the API contract is committed and drift fails CI. What's left are the cases only argued in docs: different requests racing, bugs that need history, failures from code we don't own, and more than one server.

Suggested order: 1 and 2 are cheap and close a known hole; 3 reuses the existing checker; 4 to 6 find the most new bugs; 7 and 8 come with the production fixes they test.

## 1. Promises: Race Two Different Requests

**No endpoint added or changed.**

`RequestPromisesDatabaseTests` races only two identical requests. The last-admin rule is exactly a race between *different* ones: two admins removing each other. The [last-admin spec](../specs/last-admin/README.md) says a database test still has to send two different removals at once and check that one gets 204 and the other 409 `organization.last_admin`.

To settle when refining:

- Which pairs to race: generated pairs about the same subject (delete × delete of two members, complete × patch, delete × patch), or a hand-picked list?
- The oracle: the end state and both answers must match running the two one after the other, in some order. Is a 409 `persistence.changed` always an acceptable answer for the loser?
- Where promises need to say which pairs conflict, and which must both succeed.

## 2. Specs: Model What the Code Does, and Check It in CI

**No endpoint added or changed.**

The [last-admin model](../specs/last-admin/README.md) checks "read, then delete" (fails) and "lock the organization's row" (passes). [`OrganizationMemberDeleteCommandHandler`](../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs#L49-L115) does neither: it saves the organization too, so its version moves on and the second of two racing saves fails ([line 96](../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs#L96 "dbContext.Update(organization)")). Nothing proves that design, and nothing runs `docs/specs/check.sh` in CI, so a model can fall behind the code unnoticed.

To settle when refining:

- Add a model of the version-bump design, or change the handler to the locking design the spec proves.
- Run `docs/specs/check.sh` in CI (it needs Java), on every change or only when `docs/specs` or the modelled handlers change.

## 3. Contract: Check Every Generated Answer Against the Committed OpenAPI

**No endpoint added or changed.**

The promise checker sends thousands of generated requests but checks only what the promises predict. Nothing checks that an answer's status and `code` are ones the OpenAPI document lists for that operation, that its body matches the schema, or that no generated request gets a 500. In the other direction, an `Outcome<...>` can list errors the handler can never produce (`PersistenceErrors.Duplicate` and `ReferenceMissing` on [`TodoCompleteCommand`](../../apps/api/src/VerticalSlice.Api/Features.Todos/Commands/TodoCompleteCommand.cs#L7-L13)), and they are documented to clients as possible.

To settle when refining:

- Fail on any undocumented status or code, any body that breaks its schema, and any 500.
- Report declared errors no generated case produced: a warning, a failure, or a list to review? Some (`SaveFailed`) can only come from a fault (see 6).

## 4. Promises: Generate Sequences of Requests

**No endpoint added or changed.**

Each request case starts from a fresh world, so a bug that needs history is never tried. Examples: a removed member's old access token still works; a deleted todo can be reopened; paging skips or repeats rows while rows are added; a refresh token works twice.

To settle when refining:

- The model to compare against: the promises themselves, applied in order, or a separate in-memory model of each feature (CsCheck's model-based testing).
- How long a sequence, how many callers, and how a failure is shrunk to the shortest sequence.
- Whether it replaces the single-request checks or runs beside them.

## 5. Tests: Measure Their Strength With Mutation Testing

**No endpoint added or changed.**

Nothing measures whether the tests would notice a wrong change. Mutation testing (Stryker.NET) changes the code on purpose and lists each change no test caught.

To settle when refining:

- Scope: entities and their promises, handlers, the kernel, the generator.
- Whether CI gates on a score, and which, or only reports it; how long a run may take, and whether it runs only on changed files.

## 6. Errors: Inject Faults Into the Adapters

**No endpoint added or changed.**

Errors are values, but most error paths only run when code we don't own fails: `SaveChangesOrErrorAsync`, the cache adapters, `EmailService.SendAsync`. `HttpFaultTests` covers a few. Nothing checks, across every request, that a failure returns the declared error and saves nothing.

To settle when refining:

- Which faults: a failed save, a concurrency conflict, a cache that's down, an SMTP timeout; at which step.
- The promise: a request that fails saves nothing and answers with an error its outcome declares.

## 7. Scale-out: Run Two Instances on One Database and Cache

**No endpoint added or changed.** Tests the behavior of existing endpoints with two servers.

Every test runs one server. With two, an idempotency key must work when the retry reaches the other instance, a feature change must reach both within about 6 seconds ([ADR 0005](../adr/0005-feature-flag-snapshot.md)), and a write on one must invalidate what the other has cached. Today the distributed cache and the cache versions are in memory per server and Redis isn't wired up, so the first and last would fail. These tests come first and drive that fix.

To settle when refining:

- Two in-process hosts sharing a database and a Redis container, or a compose setup in CI.
- Which behaviors to cover first.

## 8. Events: Prove At-least-once Delivery

**No endpoint added or changed.** Depends on the outbox ([ADR 0007](../adr/0007-transactional-outbox.md)).

Today an event lives only in memory between the commit and its `Task.Run`, so a crash in that window loses it. Once the outbox exists, a test must stop the server between commit and dispatch, and between a handler and recording it done, and check every event is still handled, and that handling one twice does no harm.

## Smaller items

- **Compare the databases.** Run the same generated sequence on SQL Server, PostgreSQL and SQLite and require the same answers. The three faults ADR 0010's real-database run found were all differences of this kind.
- **Look harder at night.** A nightly job with a high `PROMISE_ITERATIONS` and `PROMISE_DATABASE_ITERATIONS` on the real databases, keeping each failing seed as a regression case.
- **Control time.** Through `IDateTimeService`, test token expiry, the 24-hour idempotency window and, once something is deprecated, `Sunset` and the 410 after it.
- **Close ADR 0010's own gaps.** `Creates` and `Decides` compare collections and related entities; `Answers` checks more than success (the token is the caller's, a refresh token works once).
- **Snapshot the generator.** Verify tests of the generated pipelines, validators and mappings, so a generator change shows as a reviewable diff (`Verify.Xunit` is already a package).
