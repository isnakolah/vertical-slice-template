# Todos: Set a Due Date and List Overdue Todos

## Problem

A todo has a title, notes and completion, but no date it's due. Clients can't show a deadline or ask which todos are late, so people have to put dates in the title or notes, where the API can't filter by them.

## Endpoint impact

**New endpoint:** `PUT /api/v1/todos/{id}/due-date`, operation ID `TodoSetDueDateCommand`.

**Changes existing endpoints:**

| Endpoint | Change |
|---|---|
| `GET /api/v1/todos` | Accepts an optional `overdue` filter. Each todo gains `dueDate`. |
| Every other endpoint that returns a todo | The todo gains `dueDate`. |

This issue delivers all of it. The changes are additive: requests that work today must keep working, and a todo without a due date must have the same body as before.

## Expected behavior

- A due date is a calendar date with no time or time zone, such as `2026-12-24`. New and existing todos have none.
- Setting a date must replace any earlier one. Sending `null` must clear it.
- Past dates must be accepted, so that a client can record a deadline that has already gone by.
- Setting the date a todo already has, or clearing one it doesn't have, must succeed and change nothing: same body, same `ETag`.
- A completed todo's due date may be changed. Completing or reopening a todo must not change its due date.
- `PUT` and `PATCH /api/v1/todos/{id}` must leave the due date as it is. Only the new endpoint changes it.
- A todo is **overdue** when it's open and its due date is before today's date in UTC. A todo due today isn't overdue, and neither is one that's completed or has no due date.
- A todo that doesn't exist, was deleted, or belongs to an organization the caller isn't in must return `404 todo.not_found`, without revealing that another organization's todo exists.

## Client contract

### Set or clear a due date

| Part | Definition |
|---|---|
| Method / route | `PUT /api/v1/todos/{id}/due-date` |
| `id` (path) | Required string: a todo ID as returned by the Todos endpoints. |
| `Authorization` | Required: `Bearer <access token>`. |
| `If-Match` | Optional: the todo's `ETag`, to change only the version the client read. |
| Body | Required: `application/json`, as below. |

| Body field | Type | Required | Notes |
|---|---|---|---|
| `dueDate` | string (`date`, `YYYY-MM-DD`) \| null | Yes | `null` clears the date. Leaving the field out is an error, so an empty body never clears a date by accident. |

```json
{ "dueDate": "2026-12-24" }
```

#### Success: `200 OK`

The body is the todo, bare (no envelope), with the same schema as every other Todos endpoint ([`TodoViewModel`](../../apps/api/src/VerticalSlice.Api/Features.Todos/ViewModels/TodoViewModel.cs#L7)) plus one field:

| Field | Type | Notes |
|---|---|---|
| `dueDate` | string (`date`) | Left out when the todo has no due date: the API omits null fields. |

`ETag` carries the todo's version. `ETag` and `updatedAt` must change when the due date changes, and must stay the same when it doesn't.

```json
{
  "id": "todo_01J...",
  "title": "Write the API contract",
  "completed": false,
  "dueDate": "2026-12-24",
  "createdAt": "2026-12-01T09:00:00Z",
  "updatedAt": "2026-12-10T14:05:00Z"
}
```

#### Errors

All errors are `application/problem+json` in the standard shape.

| Status | `code` | When |
|---|---|---|
| 400 | `request.malformed` | The `id` can't be read as a todo ID, or `dueDate` is left out or isn't a real date in `YYYY-MM-DD` form. |
| 400 | `request.invalid` | The `id` is empty, as on `PUT /api/v1/todos/{id}`. |
| 401 | `request.unauthenticated` | No or invalid bearer token. |
| 403 | `feature.disabled` | The endpoint's feature flag is off for the caller. |
| 404 | `todo.not_found` | Unknown, deleted, or another organization's todo. |
| 409 | `persistence.*` | Save conflicts, as on `PUT /api/v1/todos/{id}`. |
| 412 | `request.precondition_failed` | `If-Match` isn't the todo's current version. |
| 415 | `request.unsupported_media_type` | The body isn't JSON. |

The codes for each status must match those of [`TodoUpdateCommand`](../../apps/api/src/VerticalSlice.Api/Features.Todos/Commands/TodoUpdateCommand.cs#L26).

### List overdue todos

`GET /api/v1/todos` ([`TodoGetListQuery`](../../apps/api/src/VerticalSlice.Api/Features.Todos/Queries/TodoGetListQuery.cs#L29)) accepts one more query parameter:

| `overdue` | Returns |
|---|---|
| Left out | Todos whether overdue or not, as today. |
| `true` | Overdue todos only. |
| `false` | Todos that aren't overdue, including completed ones and those with no due date. |

It combines with `completed`, `q`, `sort`, `cursor` and `limit`. `completed=true&overdue=true` must return an empty page, not an error. A value that isn't a boolean must return `400 request.malformed`.

## Constraints and scope

- The new endpoint requires authentication and has its own feature flag. The `overdue` filter stays under the list endpoint's existing flag.
- Todos gain a stored field, so a migration is needed for each supported database. Existing todos must be kept, with no due date.
- Out of scope: setting a due date while creating a todo, sorting by due date, times of day, per-user time zones, reminders and recurring todos.

**Known limitation:** "today" is the UTC date, so for someone far from UTC a todo can become overdue some hours before or after their own midnight. Users and organizations have no time zone to use instead.

## Acceptance criteria

- [ ] A due date can be set, replaced and cleared, and a later `GET` shows the result.
- [ ] Setting the same date again leaves the body and `ETag` unchanged.
- [ ] Leaving out `dueDate` returns 400 and keeps the current date.
- [ ] Completing, reopening, replacing and patching a todo keep its due date.
- [ ] `overdue=true` returns only open todos due before today in UTC; `overdue=false` returns all the others.
- [ ] Unknown, deleted and other-organization todos return 404 `todo.not_found`.
- [ ] A stale `If-Match` returns 412 and changes nothing.
- [ ] Existing requests behave as before, and todos without a due date have the same body.
- [ ] OpenAPI and `operations.txt` include the new operation, field and filter.

## Test cases

Fixture: a signed-in user with their own organization, an open todo they created with no due date, and a clock fixed at `2026-12-21T12:00:00Z`.

| ID | Precondition / input | Expected |
|---|---|---|
| D1 | Set `2026-12-24` | 200, `dueDate: "2026-12-24"`, new `ETag`; `GET` returns the same |
| D2 | D1, then set `2026-12-31` | 200, `dueDate: "2026-12-31"` |
| D3 | D1, then set `null` | 200, no `dueDate` field, new `ETag` |
| D4 | D1, then set `2026-12-24` again | 200, body and `ETag` unchanged |
| D5 | Set `null` on a todo with no due date | 200, body and `ETag` unchanged |
| D6 | Set `2020-01-01` | 200, `dueDate: "2020-01-01"` |
| D7 | D1, then send `{}` | 400 `request.malformed`; the date is still `2026-12-24` |
| D8 | Set `2026-02-30`, `24/12/2026` or `2026-12-24T10:00:00Z` | 400 `request.malformed` for each |
| D9 | D1, then complete and reopen the todo | `dueDate` is `2026-12-24` after each |
| D10 | D1, then `PUT` a new title and `PATCH` the notes | `dueDate` is `2026-12-24` after each |
| D11 | Set a date with an old `ETag` in `If-Match` | 412 `request.precondition_failed`, nothing changed |
| D12 | Unknown ID, or a deleted todo | 404 `todo.not_found` |
| D13 | Another organization's todo | 404 `todo.not_found`, and the owner sees no change |
| D14 | No bearer token | 401 `request.unauthenticated` |
| D15 | Feature flag off | 403 `feature.disabled` |
| L1 | Open todos due `2026-12-20`, `2026-12-21`, `2026-12-22` and never; `overdue=true` | Only the one due `2026-12-20` |
| L2 | Same todos, `overdue=false` | The other three |
| L3 | Same todos, no `overdue` | All four |
| L4 | Complete the todo due `2026-12-20`, then `overdue=true` | Empty page |
| L5 | `completed=true&overdue=true` | 200, empty page |
| L6 | Two overdue todos, `overdue=true&limit=1`, then follow `nextCursor` | One on each page, none repeated |
| L7 | `overdue=maybe` | 400 `request.malformed` |
| L8 | Another organization has an overdue todo; `overdue=true` | It isn't listed |
| C1 | OpenAPI document | Has the operation, `dueDate` as a `date`, the `overdue` parameter and the error codes above |

Executable tests: [`TodoDueDateTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Todos/TodoDueDateTests.cs#L21). Each test's display name starts with its case IDs.
