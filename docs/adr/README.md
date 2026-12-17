# Architecture decision records

One file per decision that shapes the repo: what we chose, what we gave up, and when to revisit it. Add one when a change would surprise someone reading the code later. Number them in order and never renumber; to reverse a decision, add a new record that supersedes the old one and say so in both.

| # | Decision |
|---|---|
| [0001](0001-monorepo-layout.md) | The repo is a monorepo: deployables in `apps/`, shared code in `packages/`, agreements in `contracts/` |
| [0002](0002-shared-kernel.md) | What every app needs lives in `VerticalSlice.Kernel`; the generator writes each app's code in that app's namespace |
| [0003](0003-abstract-error-kinds.md) | `Error` stays `closed`; its kinds are `abstract` so other assemblies can declare errors |
| [0004](0004-committed-contracts.md) | Each API's OpenAPI document is committed under `contracts/openapi/` and CI fails on drift |
| [0005](0005-feature-flag-snapshot.md) | Feature flags are declared and opt-in, and each server evaluates them from an in-memory snapshot reloaded through a version row |
| [0006](0006-owned-generator.md) | The generator, endpoint writer and analyzers are owned code, kept because they make the error contract a compile-time check |
| [0007](0007-transactional-outbox.md) | Domain events are written to an outbox table in the change's transaction and delivered at least once by a dispatcher on every server (proposed) |
| [0008](0008-database-choice.md) | The template offers SQL Server, PostgreSQL and SQLite; a generated app has only the one chosen, with a single initial migration |
| [0009](0009-seed-data.md) | Seed data is made by a `seed` command inside the API, deterministic, with real to-do titles from MS-LaTTE |
| [0010](0010-promises.md) | Every request states who may send it and what it does, entities state what stays true, and property-based tests check both through the API |
