# Organizations: Suspend and Reactivate an Organization

## Problem

An organization has a status (`Active`, `Inactive`, `Suspended`), but it's only set at creation and nothing reads it. A system admin can't shut out an organization that stopped paying or broke the terms, and a `Suspended` organization created through the seed data works exactly like an active one.

## Endpoint impact

**New endpoints:** `POST /api/v1/organizations/{id}/suspend` and `POST /api/v1/organizations/{id}/activate`. **Changes existing endpoints:** every endpoint that reads an organization or its data stops answering a suspended organization's members, as described below. No request or response shape changes.

## Expected behavior

- **Who may call:** system admins only. Anyone else signed in gets `403 request.forbidden`.
- **Suspend** sets the status to `Suspended`; **activate** sets it to `Active`, from any status. Each returns the organization. Repeating either returns 200 with the organization unchanged.
- **While suspended**, its members are treated as if they weren't members, from the next request:
  - `GET /organizations/{id}`, `GET .../members` and the other organization endpoints answer `404 organization.not_found`.
  - Its todos answer 404 and are left out of lists.
  - Members keep their account and their other organizations. Sign-in still works; the token names one of their other active organizations, if they have one.
- **System admins** still see and manage a suspended organization, so they can reactivate it.
- **Reactivating** gives members back everything they had: memberships, roles and data are never touched by a suspension.
- `Inactive` isn't changed by this issue: it still blocks nothing.

## Client contract

Request: `id` (path) is an organization ID. No body.

Success: `200` with the organization, as `GET /api/v1/organizations/{id}` returns it (`status` is `Suspended` or `Active`), and its `ETag`.

| Status | `code` | When |
|---|---|---|
| 400 | `request.malformed` | `id` can't be read as an ID |
| 401 | `request.unauthenticated` | Not signed in |
| 403 | `request.forbidden` | Not a system admin |
| 404 | `organization.not_found` | No organization has `id` |

## Test cases

Fixture: a system admin, and an organization admin who signed up (their own organization) with one todo and one active member.

| ID | Case | Expected |
|---|---|---|
| O1 | Suspend an active organization | 200, `status` `Suspended`, ETag; reads back as suspended |
| O2 | Suspend it again | 200, same ETag |
| O3 | Suspended: its admin opens it | 404 `organization.not_found` |
| O4 | Suspended: its admin lists its members | 404 `organization.not_found` |
| O5 | Suspended: its admin opens its todo, and lists todos | 404 `todo.not_found`; not listed |
| O6 | Suspended: a member, on the token they already had | Organization and todo 404 |
| O7 | Suspended: its admin signs in again | Succeeds; `GET /users/me` works |
| O8 | Its admin also has a second, active organization | That one still answers; a new token names it |
| O9 | Another organization's admin | Unaffected |
| O10 | Suspended: a system admin opens it and lists its members | 200, `status` `Suspended` |
| O11 | Activate it | 200, `Active`; organization, members and todo are back for its admin and member |
| O12 | Activate an active organization | 200, same ETag |
| O13 | An inactive organization | Still answers its admin; activating makes it `Active` |
| O14 | Suspend an inactive organization | `Suspended`; its admin gets 404 |
| O15 | Its own admin suspends it | 403 `request.forbidden`; still active |
| O16 | Its own admin activates it while suspended | 403; still suspended |
| O17 | Unknown `id`, suspend or activate | 404 `organization.not_found` |
| O18 | `id` is `not-an-id` | 400 `request.malformed` |
| O19 | Signed out | 401; unchanged |

Tests: [`OrganizationStatusCommandsTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Organizations/Commands/OrganizationStatusCommandsTests.cs), display names start with the case ID.

Not covered: creating something in a suspended organization (`POST /todos` stamps the token's organization without checking membership, a gap that removed members share).
