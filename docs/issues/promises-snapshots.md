# Promises: One Snapshot per Type, Written by the Tests

## Problem

Every request and entity promise is listed in one shared file, `apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/promises.txt`. After changing a promise, the contributor runs the tests, reads the lines a failure prints, and pastes them into that file in sorted order. Two changes made in parallel both edit it, often at neighbouring lines, so they conflict. A request or entity that is deleted leaves its lines behind, and nothing notices.

## Endpoint impact

**No endpoint added or changed.** This changes where promises are recorded and how the promise tests keep that record. No route, request, response or OpenAPI document changes.

## Expected behavior

- Each type that makes promises (a request implementing `IHasRequestPromises`, or an entity implementing `IHasPromises`) has one snapshot file, named after the type, in `Features/Contract/Promises/`. It lists one promise per line, without the type's name, in ordinal order, ending with a newline.
- The snapshots hold exactly what `promises.txt` holds today: the same lines, split by type.
- When the promise tests run outside CI (the `CI` environment variable isn't `true`) and a type makes a promise its snapshot doesn't list, the tests add the line to the snapshot in the source tree, creating the file if needed, and don't fail for it. The contributor commits the new lines.
- On CI, a promise its snapshot doesn't list fails, naming the type and the missing line, as today.
- The tests never remove or change a line. A listed promise the type no longer makes fails, as today, and says a person must approve removing the line.
- A snapshot file whose type no longer makes promises (deleted, renamed, or no longer implementing the interface) fails, and says the file needs a person's approval to remove.
- `promises.txt` no longer exists.

## Acceptance criteria

- [x] The snapshots exist, and together list exactly the lines of the current `promises.txt`.
- [x] Outside CI, a new promise is written to its snapshot, and its test passes.
- [x] With `CI=true`, the same case fails and names the missing line.
- [x] A removed promise fails in both cases, and the snapshot is left unchanged.
- [x] A snapshot for an unknown type fails.
- [x] The README, AGENTS.md, ADR 0010 and the code's comments describe the snapshots, not `promises.txt`.

## Test cases

| ID | Precondition | Run | Expected |
|---|---|---|---|
| S1 | Snapshots match the code | tests | pass; no file changes |
| S2 | A request states a new promise | tests, not CI | pass; the line is added to that request's snapshot, in order |
| S3 | As S2 | tests, `CI=true` | fail, naming the type and the line; no file changes |
| S4 | A listed line is no longer made | tests, either | fail, asking for a person's approval; no file changes |
| S5 | A snapshot names a type that makes no promises | tests, either | fail, naming the file |
| S6 | An entity's `When` block states a new promise | entity promise tests, not CI | pass; the line is added to the entity's snapshot |

Part of [Promises: Read as Checked Sentences, with No Comments](promises-readable-wording.md).
