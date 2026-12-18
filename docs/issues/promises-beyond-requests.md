# Promises: Cover What Spans Requests

**Parent issue.** Phase 2 of 2. Most of it starts after [Promises: Read as Checked Sentences, with No Comments](promises-readable-wording.md).

## Problem

Request promises check one request at a time, each against freshly saved data. Several guarantees are about what happens across requests, or in shared code under every endpoint, and only prose or example tests cover them:

- **Access after a change.** `OrganizationMemberDeleteCommand` tells clients that a removed member loses access "at once, even with an access token issued before". `ICurrentUserAccess` says access is read from the database, never from the token.
- **Caching.** `GET /api/v1/features/users/{userId}` is cached, so a feature toggle must show on the next read.
- **Refresh tokens.** A refresh token sent a second time ends its whole session.
- **The access model.** It is written twice: as queries in `ICurrentUserAccess`, and as the promise checker's own model (`PromiseWorld.Includes`). Nothing compares them directly.
- **Idempotency keys.** `IdempotencyFilter` documents five promises: an exact replay, 409 while the first request runs, 422 for a reused key, keys scoped to their caller, and invalid requests not stored. Only examples check them.
- **Paging.** Each visible row should appear exactly once across a list's pages, in sort order, and a foreign or tampered cursor should be refused. The checker follows pages only to look for one entity.
- **Pure rules.** `FeatureRules.Decide`, `SignInThrottle`, and Kernel helpers such as strong IDs and `Optional` have rules stated in their doc comments and tested by examples.

## Endpoint impact

**No endpoint added or changed.** The work adds checks. A check that finds a handler or filter breaking its documented behaviour is reported, and fixing it is a separate issue, with its own endpoint impact.

## Intended outcome

Each guarantee above is either a declared promise, listed and reviewed like request promises, or a property test over generated inputs. The access model is checked against the checker's model directly.

## Subissues

| # | Subissue | Kind | Needs |
|---|---|---|---|
| 1 | **Promises: Check Sequences of Requests.** Generated sequences of requests; each answer is checked against what the earlier ones imply, using the requests' own promises as the model. Covers access after removal, the cached features read after a toggle, and refresh-token reuse. | declared promises | phase 1, subissues 6 and 7 (every effect stated) |
| 2 | **Access: Check the Access Model's Queries Against the Promise Model.** For every caller and entity, `ICurrentUserAccess` must return exactly what the checker's model says. | promise check, no HTTP | nothing |
| 3 | **Promises: State What Idempotency Keys Guarantee.** The five documented promises, for every POST and PATCH request that accepts a key. | declared, per pipeline step | phase 1, subissue 1 (snapshots) |
| 4 | **Promises: Every List Pages Through Each Row Once.** For every list request and sort key: each visible row exactly once, in order. A cursor from another list, filter or caller, or a tampered one, gets `paging.invalid_cursor`. | an addition to `Lists` | phase 1, subissue 2 |
| 5 | **Tests: Property Tests for Pure Rules.** `FeatureRules.Decide` (its order of precedence and the time windows of overrides), `SignInThrottle` (lockout and doubling, and letting sign-in through when the cache is down), strong IDs, `Optional`, validation rules. | property tests | nothing |
| 6 | **Outbox: State Its Promises Before It's Built.** At-least-once delivery, never lost once its change is saved, and dead-lettering. Written with the outbox work in ADR 0007. | declared promises | the outbox |

**Order.** 2 and 5 depend on nothing and can start at any time, even during phase 1. Then 3 and 4. Then 1, which needs every effect to be stated. 6 goes with the outbox.

**Ready to start:** 2 and 5.

## Completion criteria

- Each guarantee in the Problem section is checked, or a person has agreed to leave it out, with the reason recorded.
- Every finding is reported, and either fixed in its own issue or recorded as accepted.
- ADR 0010 says which parts of the system have declared promises, and which have property tests.
