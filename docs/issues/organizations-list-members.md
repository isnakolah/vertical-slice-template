# Organizations: List an Organization's Members

## Problem

A client can add a member (`POST /api/v1/organizations/{organizationId}/members`) but can't list who is in an organization. An admin has no way to find pending members to activate, and a member has no way to see their colleagues and how to reach them.

## Endpoint impact

**New endpoint:** `GET /api/v1/organizations/{organizationId}/members`, operation ID `OrganizationMemberGetListQuery`. This issue delivers it. No existing endpoint changes.

## Expected behavior

- Return a page of the organization's memberships, one per member, including the caller's own.
- **Who may call:** any active member of the organization, and a system admin for any organization. Anyone else gets `404 organization.not_found`, the same as for an organization that doesn't exist. That includes strangers and members who are still pending.
- **Filter:** `status` limits the page to memberships with that status. Without it, every status is returned.
- **Sort:** `createdAt` (the default, oldest first) or `lastName`, each with a leading `-` for descending. Ties are broken in a stable order, so paging never repeats or skips a member.
- **Paging:** the same as `GET /api/v1/todos`: `{ data, nextCursor }`, `nextCursor` left out on the last page. A cursor is only valid with the filter and sort it was issued for.
- Deleted memberships are never returned.

## Client contract

### Request

| Part | Definition |
|---|---|
| Method / route | `GET /api/v1/organizations/{organizationId}/members` |
| `organizationId` (path) | Required string: an organization ID. |
| `status` (query) | Optional. One of `Pending`, `Active`, `Inactive`, `Suspended`. |
| `sort` (query) | Optional. `createdAt`, `-createdAt`, `lastName` or `-lastName`. Default `createdAt`. |
| `limit` (query) | Optional integer ≥ 1. Default 20; more than 100 is lowered to 100. |
| `cursor` (query) | Optional. A previous page's `nextCursor`. |
| `Authorization` | Required: `Bearer <access token>`. |
| Body | None. |

### Success: `200 OK`

```json
{
  "data": [
    {
      "id": "om_01J...",
      "organizationId": "org_01J...",
      "userId": "usr_01J...",
      "firstName": "Ada",
      "lastName": "Lovelace",
      "organizationEmail": "ada@acme.example",
      "organizationPhone": "+15550100200",
      "status": "Active",
      "createdAt": "2026-12-01T09:00:00Z"
    }
  ],
  "nextCursor": "b3Bh..."
}
```

| Field | Type | Notes |
|---|---|---|
| `data` | array of member | Never null; empty only when the filter matches nobody. |
| `nextCursor` | string | Left out on the last page. |

Each member has the same schema `POST .../members` returns (`OrganizationMemberViewModel`): `id`, `organizationId`, `userId`, `firstName`, `lastName`, `organizationEmail`, `organizationPhone` and `createdAt` are strings, all always present. `status` is one of the four values above.

### Errors

All errors are `application/problem+json` problem details in the standard shape. Every 400 names the parameter at fault in `errors`.

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | `limit` below 1, an unknown `sort` field, a `status` that isn't one of the four values, or an unknown query parameter. |
| 400 | `paging.invalid_cursor` | A cursor the server didn't issue, or one issued for another filter or sort. |
| 400 | `request.malformed` | `organizationId` can't be read as an organization ID. |
| 401 | `request.unauthenticated` | No valid bearer token. |
| 404 | `organization.not_found` | The organization doesn't exist, or the caller isn't an active member of it and isn't a system admin. |

## Constraints and scope

- Read-only: no side effects.
- Out of scope: search by name, changing a member's status or admin flag, and showing whether a member is an admin.

## Acceptance criteria

- [ ] An admin gets every member of their organization, including themselves and pending members.
- [ ] An active non-admin member gets the same list.
- [ ] A stranger gets 404 `organization.not_found`; a system admin gets the list. (A pending member can't sign in yet; that they can't see the organization is already covered by the access tests.)
- [ ] `status` filters, and an unknown value returns 400 naming `status`.
- [ ] `sort` orders by `createdAt` (default) or `lastName`, ascending or descending.
- [ ] Paging with `limit` and `nextCursor` returns every member exactly once.
- [ ] The operation is in the OpenAPI document with `organization.not_found` for 404 and the 400 codes above.

## Test cases

Fixture: an admin who signed up (their own organization, one active membership), plus members added through `POST .../members`. A member is pending until activated with `POST /api/v1/users/{id}/activate`.

| ID | Precondition / input | Expected |
|---|---|---|
| M1 | Admin, one pending member added; admin lists | 200, `data` has 2 members: the admin (`Active`) and the new member (`Pending`), with every field present; no `nextCursor` |
| M2 | An activated member lists | 200, same members as M1 |
| M3 | A stranger (another organization's admin) lists | 404 `organization.not_found` |
| M4 | A system admin lists | 200, the organization's members |
| M5 | Unknown organization ID | 404 `organization.not_found` |
| M6 | No bearer token | 401 |
| M7 | One active and one pending member; `status=Pending` | 200, only the pending member |
| M8 | `status=Retired` | 400 `request.invalid`, `errors` has `status` |
| M9 | No `sort` | Oldest membership first (the admin) |
| M10 | Members with last names `Zed`, `Abel`; `sort=lastName` then `sort=-lastName` | Ascending, then descending by last name |
| M11 | Admin plus 4 members; `limit=2`, following `nextCursor` | 3 pages, 2 + 2 + 1, every member exactly once, no `nextCursor` on the last |
| M12 | `limit=0`; `sort=email` | 400 `request.invalid` naming `limit`; naming `sort` |
| M13 | OpenAPI document | Operation present; its 404 lists `organization.not_found`; its 400 lists `request.invalid` and `paging.invalid_cursor` |

Executable tests: [`OrganizationMemberGetListQueryTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Organizations/Queries/OrganizationMemberGetListQueryTests.cs). Each test's display name starts with its case ID.
