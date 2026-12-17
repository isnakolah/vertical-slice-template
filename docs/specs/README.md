# Specs: checking designs that can break under races

This folder holds small **TLA+ models** of the few parts of the API where requests or servers run at the same time and
can break a rule only in some orders. A tool called TLC tries every order and shows the shortest one that breaks a
rule. This page explains what that gives us, where it's worth it, where it isn't, and how to add one.

## In one paragraph

A test runs the code once, in one order. A race bug appears only in some orders, so a test can pass a thousand times
and the bug still ships. A TLA+ model describes the design in a few steps ("read the admins", "save the delete"), and
TLC checks every possible interleaving of those steps, in seconds. It doesn't read our C#, so it can't prove the code is
right. It tells us whether the **design** is right before we write the code, and which lock or check the code needs.

## What we already have, and where specs fit

Most of our checking already happens elsewhere. Specs fill one gap.

| Check | What it catches | Where |
|---|---|---|
| Build analyzers (`ET`, `ELG`) | An error thrown instead of returned, or left unhandled | Every build |
| Promises, with property-based tests | A rule about one entity or one request broken by some input or sequence of calls | [ADR 0010](../adr/0010-promises.md) |
| Integration tests and flows | An endpoint answering the wrong status or body | `apps/api/tests` |
| Database race tests | Two **identical** requests at once on a real database | ADR 0010 |
| **Specs (this folder)** | A rule that spans several rows or requests, broken only when **different** requests or servers interleave | `docs/specs` |

## Where a spec is worth it

Write one when **all three** are true:

1. The rule covers more than one row or more than one request. Example: "an organization always has an admin".
2. It can break only when things happen in a certain order, at the same time.
3. A database constraint can't enforce it. A unique index or a foreign key already handles its own case.

Places in this repo that pass that test:

| Area | The rule | Why tests alone miss it |
|---|---|---|
| Removing a member ([`last-admin`](last-admin/)) | An organization always keeps an active admin | Two admins removing each other at once both pass the check |
| Transactional outbox ([ADR 0007](../adr/0007-transactional-outbox.md)) | Every event is handled at least once; no two servers hold the same claim; a retry runs only unfinished handlers | Leases, timeouts, crashes and retries across several servers make too many orders to test by hand |
| Refresh token rotation ([`RefreshAccessTokenCommandHandler`](../../apps/api/src/VerticalSlice.Api/Features.Auth/Commands/RefreshAccessTokenCommand.cs#L36)) | A refresh token is used once; using an old one is detected | Two refreshes with the same token, from two tabs, at once |
| Future workflows with approvals across rows | For example, a budget that approvals must not exceed | Two approvals can each see room left |

## Where it isn't worth it

| Kind of code | Use instead |
|---|---|
| CRUD endpoints, validation, mapping | Integration tests and flows |
| Rules about one entity ("a completed todo has a completion time") | Promises (ADR 0010) |
| Who may see or do what | Request promises (ADR 0010) |
| Anything a unique index, foreign key or check constraint enforces | The constraint, plus a test that hits it |
| Performance, query plans, serialization | Benchmarks, `ProjectionSqlTests`, contract tests |
| One request changing one row, guarded by `If-Match` | `ETag.Check` and the concurrency tests |

If you're unsure, start with a database race test that sends the two requests at once. Write a spec when that test is
hard to make fail on demand, or when you need to choose between designs (a lock, a serializable transaction or a
conditional update) before building one.

## What a spec doesn't do

- **It doesn't check the C#.** The model is written by hand. If the code takes a step the model doesn't have, the model
  can't catch it. So every spec comes with a C# database race test of the same rule, on a real database.
- **It doesn't replace tests.** It tells you which design to build. The test tells you that you built it.
- **It checks small worlds.** Two or three requests over two or three rows. Most race bugs show up at that size, but it
  isn't a proof for every size.

## How to add one

1. **Make a folder** named after the rule: `docs/specs/<rule>/`.
2. **Write `<Module>.tla`.** Keep it short (under 150 lines). Model only the state the rule needs, and one step per
   database round trip of the handler: a read, a save, a lock taken. Name the rule as an invariant, for example
   `AlwaysAnAdmin`.
3. **Add models.** A `<Module>.<Design>.cfg` for the design you'll build, which must pass. Add a
   `<Module>.<Design>.fails.cfg` for the obvious design that is wrong, which must fail. It shows why the right design is
   needed, and the check fails if the model stops finding that bug.
4. **Write a `README.md`** beside it, with a table that maps each step of the model to a line of the handler, and what
   the result means for the C#: which lock, which isolation level, which error a loser of the race gets.
5. **Link both ways.** Put a comment above the handler pointing to the spec folder. Name the C# race test after the
   invariant (`Removal_AlwaysAnAdmin_WhenTwoAdminsRemoveEachOther`).
6. **Run** `bash docs/specs/check.sh`. It needs Java 11 or later and downloads TLC once.

Update a spec when the handler's steps change: a new read, a lock moved, a transaction split. Other changes to the
handler leave it alone. Most specs here should change once or twice a year.

## Tools

- **TLA+ with TLC** is what we use: the most widely used, with the best documentation, and it runs from one jar.
- **Quint** uses the same logic with a syntax close to TypeScript, which is easier to read and review. If TLA+ syntax
  turns out to be a barrier, convert a spec to Quint and compare before switching the rest.
- **Writing the model in C# and generating TLA+** isn't standard, and no tool does it. C# doesn't say which steps happen
  as one unit; that's decided by the database. A translator would need its own markers for that, and we'd maintain it.
  It isn't worth it for a handful of specs.
- **Microsoft Coyote** tests real C# async code in every order, but it can't see inside the database, where our races
  happen. Its latest NuGet release found was 1.7.11; check that it's still maintained before using it.

## Status

| Spec | Rule | Checked by TLC | C# race test |
|---|---|---|---|
| [`last-admin`](last-admin/) | An organization always keeps an active admin | **Not yet**: written, never run (no Java where it was written) | Not yet |

To finish setting this up: run `check.sh` once, fix whatever it finds in the model, then add a job to
`.github/workflows/api.yml` that sets up Java and runs `check.sh`.
