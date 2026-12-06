# 0003: `Error` is closed, its kinds are abstract

**Status:** accepted

## Context

`Error` and its eleven kinds (`NotFoundError`, `ConflictError`, ...) were all `closed`. A `closed` type can only be derived in the assembly that declares it (CS9382 elsewhere). That was harmless while the errors and every feature lived in one project. Once the kinds moved into the kernel, no app could declare `public sealed record NotFound() : NotFoundError(...)`.

## Decision

- `Error` stays `closed`. Its direct children are the kinds, all in the kernel, so a switch naming every kind is exhaustive with no discard. That's what maps errors to HTTP statuses in one place.
- The kinds are `abstract`. Any assembly can derive specific errors from them, and nobody can build a bare kind (CS0144).

## Consequences

- A switch over a kind (`NotFoundError e => ...`) is no longer closed over that kind's errors. Nothing relied on that: handlers switch over `Errors<...>`, the union of the specific errors an operation lists, which stays exhaustive.
- `ExhaustivenessTests` covers both halves: deriving `Error` outside the kernel gives CS9382, and another assembly can derive a kind.
- If C# later lets a `closed` type allow derivation from named assemblies, revisit this.
