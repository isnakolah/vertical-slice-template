# Todos: Reopen a Completed Todo

## Problem

A client can mark a todo completed (`POST /api/v1/todos/{id}/complete`) but has no way to undo it. `PUT` and `PATCH` don't touch completion, so a todo completed by mistake stays completed forever.

## Endpoint impact

**New endpoint:** `POST /api/v1/todos/{id}/reopen`, operation ID `TodoReopenCommand`. This issue delivers it. No existing endpoint changes.

## Expected behavior

- Reopening a completed todo in one of the caller's organizations must set `completed` to `false`, clear `completedAt`, save the change, and return the todo.
- Reopening a todo that's already open must succeed and change nothing: same body, same `ETag`, no save. The call is safe to retry.
- A todo that doesn't exist, was deleted, or belongs to an organization the caller isn't in must return `404 todo.not_found`. Don't reveal that another organization's todo exists.
- After a reopen, `GET /api/v1/todos/{id}` must return the todo as open, and completing it again must set a new `completedAt`.

## Client contract

### Request

| Part | Definition |
|---|---|
| Method / route | `POST /api/v1/todos/{id}/reopen` |
| `id` (path) | Required string: a todo ID as returned by the Todos endpoints. |
| `Authorization` | Required: `Bearer <access token>`. |
| `Idempotency-Key` | Optional, as on every `POST` endpoint. |
| Body | None. A body, if sent, is ignored. |

### Success: `200 OK`

The body is the todo, bare (no envelope), with the same schema as every other Todos endpoint (`TodoViewModel`):

| Field | Type | Notes |
|---|---|---|
| `id` | string | Unchanged. |
| `title` | string | Unchanged. |
| `notes` | string \| null | Unchanged. |
| `completed` | boolean | Always `false`. |
| `completedAt` | string (ISO 8601) | Always left out: the API omits null fields, and an open todo has no completion time. |
| `createdAt` | string (ISO 8601) | Unchanged. |
| `updatedAt` | string (ISO 8601) | Changes when a completed todo is reopened; unchanged when it was already open. |

Headers: `ETag` carries the todo's version. It must change when a completed todo is reopened and must stay the same when the todo was already open.

```json
{
  "id": "todo_01J...",
  "title": "Write the API contract",
  "notes": null,
  "completed": false,
  "createdAt": "2026-12-01T09:00:00Z",
  "updatedAt": "2026-12-10T14:05:00Z"
}
```

### Errors

All errors are `application/problem+json` problem details in the standard shape (`type`, `title`, `status`, `detail`, `code`, `traceId`), the same as the complete endpoint.

| Status | `code` | When |
|---|---|---|
| 400 | `request.malformed` | The `id` can't be read as a todo ID. |
| 401 | `request.unauthenticated` | No or invalid bearer token. |
| 403 | `feature.disabled` | The reopen feature flag is off for the caller. |
| 404 | `todo.not_found` | Unknown, deleted, or another organization's todo. |
| 409 | `persistence.*`, `idempotency.in_progress` | Save conflicts and in-flight idempotent retries, as on the complete endpoint. |

The OpenAPI document must list, per error status, exactly the codes the endpoint can return; the 400–503 set matches `TodoCompleteCommand`'s.

## Constraints and scope

- The endpoint requires authentication and is gated by its own feature flag (a new key, separate from Complete's).
- Follow the repo's change loop: commit the files the build writes, including `Features/Contract/operations.txt` and `contracts/openapi/api.json`.
- No migration is expected: the todo already stores completion.
- Out of scope: bulk reopen, and changing `PUT`/`PATCH` to edit completion.

## Acceptance criteria

- [ ] Reopening a completed todo returns 200 with `completed: false`, no `completedAt`, and a new `ETag`.
- [ ] Reopening an open todo returns 200 with an unchanged body and `ETag`.
- [ ] The change is persisted: a later `GET` shows the todo open.
- [ ] A reopened todo can be completed again, with a new `completedAt`.
- [ ] Unknown, deleted and other-organization todos return 404 `todo.not_found`.
- [ ] Unauthenticated calls return 401.
- [ ] OpenAPI and `operations.txt` list the operation with the error codes above.

## Test cases

Fixture: a signed-in user with their own organization, and a todo they created, titled `Finish me`.

| ID | Precondition / input | Expected |
|---|---|---|
| R1 | Todo completed, then reopened | 200, bare body, `completed: false`, no `completedAt` field, `ETag` differs from the completed response's |
| R2 | Todo never completed, then reopened | 200, body equals the created todo, `ETag` unchanged |
| R3 | R1, then `GET` the todo | 200, `completed: false`, no `completedAt` |
| R4 | R1, then complete it again | 200, `completed: true`, `completedAt` set again, no earlier than the first completion |
| R5 | Unknown ID | 404 problem, `code: todo.not_found` |
| R6 | Todo deleted, then reopened | 404 `todo.not_found` |
| R7 | Another user's (organization's) completed todo | 404 `todo.not_found`, and the owner still sees it completed |
| R8 | No bearer token | 401 |
| R9 | Endpoint metadata | Error codes per status match the table above |
| R10 | OpenAPI document | Each problem response's `code` enum lists exactly that status's codes |

Executable tests: [`TodoReopenCommandTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Todos/TodoReopenCommandTests.cs). Each test's display name starts with its case ID.
