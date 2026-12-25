# Organizations: List My Organizations

## Problem

A client can read one organization by ID but can't list the ones the signed-in user belongs to, so it has nothing to show in an organization switcher.

## Endpoint impact

**New endpoint:** `GET /api/v1/organizations`, operation ID `OrganizationGetListQuery`. This issue delivers it. No existing endpoint changes.

## Expected behavior

- Return a page of the organizations the caller can see, the same ones `GET /api/v1/organizations/{id}` returns: those they're an active member of, unless suspended. A system admin gets every organization, suspended ones included.
- `status` limits the page to organizations with that status. `q` limits it to names that contain it, ignoring case and any space around `q`. Together, both apply.
- Ties in the sort are broken in a stable order, so paging never repeats or skips an organization.
- Deleted organizations are never returned.

## Client contract

### Request

| Part | Definition |
|---|---|
| `status` (query) | Optional. `Active`, `Inactive` or `Suspended`, by name only. |
| `q` (query) | Optional string. Blank is the same as leaving it out. |
| `sort` (query) | Optional. `name`, `-name`, `createdAt` or `-createdAt`. Default `name`. |
| `limit` (query) | Optional integer ≥ 1. Default 20; more than 100 is lowered to 100. |
| `cursor` (query) | Optional. A previous page's `nextCursor`, valid only with the filters and sort it was issued for. |
| `Authorization` | Required: `Bearer <access token>`. |
| Body | None. |

### Success: `200 OK`

`{ "data": [...], "nextCursor": "..." }`. `data` is never null. Each item has the schema `GET /api/v1/organizations/{id}` returns (`OrganizationViewModel`). `nextCursor` is a string, left out on the last page.

### Errors

All are `application/problem+json`.

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | An unknown `status` or `sort`, a `limit` below 1, or an unknown query parameter; `errors` names it. |
| 400 | `paging.invalid_cursor` | A cursor the server didn't issue, or one issued for other filters or another sort. |
| 401 | `request.unauthenticated` | No valid bearer token. |
| 403 | `feature.disabled` | The feature is switched off for the caller. |

## Constraints and scope

- Read-only: no side effects.
- Out of scope: the caller's own membership (their status, whether they're an admin) on each item.

## Test cases

Fixture: a user who signed up, which gives them one active organization they administer.

| ID | Precondition / input | Expected |
|---|---|---|
| G1 | The user creates a second organization; someone else has their own | 200, exactly the user's two |
| G2 | An active member who isn't an admin | Includes that organization |
| G3 | One of the user's organizations is suspended | Left out for the user; a system admin gets it with `status=Suspended` |
| G4 | One active and one inactive; `status=Inactive`, then `Active` | Only the matching one each time |
| G5 | `status=Retired`; `status=1` | 400 `request.invalid` naming `status` |
| G6 | `Zebra Workshop`, `The Zebra` and `Garden Club`; `q=zEBRA`, then with space around it | `The Zebra` and `Zebra Workshop` |
| G7 | `Zoo B` created before `Zoo A`; each sort | By name by default; `-name`, `createdAt` and `-createdAt` as asked |
| G8 | Three matches, `limit=2` | 2 + 1, each once, no `nextCursor` on the last page |
| G9 | `cursor=made-up` | 400 `paging.invalid_cursor` |
| G10 | `limit=0`; `sort=slug` | 400 `request.invalid` naming it |
| G11 | No bearer token | 401 |

Executable tests: [`OrganizationGetListQueryTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Organizations/Queries/OrganizationGetListQueryTests.cs). Each display name starts with its case ID. `RequestPromisesTests` also checks who sees what.
