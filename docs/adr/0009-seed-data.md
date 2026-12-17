# 0009: Seed data is generated inside the API, from real to-do titles

**Status:** accepted.

## Context

Measuring the API needs a database the size of a real one: thousands of organizations, people who belong to several of them, and hundreds of thousands of todos spread over time. Making that through the API takes too long: registration hashes each password at 600,000 iterations, and the credential routes allow 20 requests in 10 seconds. Writing it with a script outside the API would bypass the entities' factories, the audit fields and the versions, and would need rewriting whenever an entity changes.

The made-up text should also read like real work, so that `?q=` searches and sorting by title behave as they would in use.

## Decision

The API has a `seed` command (`Common/Seeding`). It runs like `grant-system-admin`: `dotnet run -- seed large` seeds whichever database the app is configured for, and exits. With the in-memory database, `DevDatabase:Seed:Size` seeds at startup instead.

- **It uses the entities' own factories and the normal save.** Each batch is saved by its own `ApplicationDbContext`, which stamps audit fields and versions as usual. Two things differ:
  - The context's clock is set back batch by batch, so rows are created over three years rather than in one second.
  - Its event publisher does nothing, so seeded accounts get no activation or confirmation emails.
- **It's deterministic.** Bogus, already used by the tests, makes the names and companies from a fixed random seed. The same size gives the same people and todos, so two runs can be compared.
- **Sizes are skewed as real tenants are.** Members per organization fall off as 1/n<sup>0.9</sup>, so the first organization has thousands of members and the last a handful. About one in ten people also belongs to a second organization. Todos follow the members, and older todos are more often done.
- **Todo titles are real.** They are 8,573 to-do titles from Microsoft's MS-LaTTE dataset (MIT and CDLA-Permissive-2.0), embedded in the API. `apps/api/scripts/import-task-titles.sh` rebuilds them from a pinned commit. It leaves out titles that are mostly someone's name. The licenses and attribution are kept beside the file.
- **It's safe to rerun and refuses Production.** The command adds nothing if `seed.owner@example.com` exists. It exits with an error when the environment is Production, because thousands of accounts with one known password must never reach a real deployment.

## Consequences

- The API ships Bogus (about 2 MB) and 140 KB of titles that only the command uses. A separate tool project would keep them out of the deployable, but it would need its own copy of the app's service registration and its connection to the database. That's more to maintain than these files are worth.
- Seeded accounts share one password: `DevDatabase:Seed:Password`, or one the command prints.
- Timings from the in-memory database don't say how a real database performs. The tenant query filter is a correlated `EXISTS`, which an index answers on SQL Server, but which the in-memory provider evaluates by scanning every membership for each row. With the `large` size, listing todos in memory takes over a minute. Seed SQL Server or PostgreSQL to measure.

Revisit this if the API's deployable must not contain development-only code, or if seeding needs entities that only the API's endpoints can create correctly.
