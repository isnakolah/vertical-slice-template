# Roles: List Roles

## Problem

A client can create a role (`POST /api/v1/roles`) and open one by ID (`GET /api/v1/roles/{id}`), but can't list them. To show an admin which roles exist, or to let them pick one when adding a member, a client has to already know every role's ID.

## Endpoint impact

**New endpoint:** `GET /api/v1/roles`, operation ID `RoleGetListQuery`. This issue delivers it. No existing endpoint changes.

## Expected behavior

- Return a page of the roles the caller can see: the roles of every organization the caller is an active member of, and every role for a system admin. This is the same visibility rule `GET /api/v1/roles/{id}` uses.
- **Who may call:** any signed-in user. Signing up already creates a role named `SoloUser` in the new organization, so every list includes at least that role unless a filter excludes it. A filter that matches nothing returns an empty page, not an error.
- **Filter:** `active` limits the page to active roles (`true`) or inactive roles (`false`). Leave it out to get both. `q` matches roles whose name starts with it, ignoring case. An empty or whitespace-only `q` is treated as missing.
- **Sort:** `name` (the default, A to Z) or `createdAt`, each with a leading `-` for descending. Ties are broken in a stable order, so paging never repeats or skips a role.
- **Paging:** the same as `GET /api/v1/users`: `{ data, nextCursor }`, with `nextCursor` left out on the last page. A cursor is only valid with the filter and sort it was issued for.
- Deleted roles are never returned.

## Client contract

### Request

| Part | Definition |
|---|---|
| Method / route | `GET /api/v1/roles` |
| `active` (query) | Optional boolean. |
| `q` (query) | Optional string: the start of a role name. |
| `sort` (query) | Optional. `name`, `-name`, `createdAt` or `-createdAt`. Default `name`. |
| `limit` (query) | Optional integer ≥ 1. Default 20; more than 100 is lowered to 100. |
| `cursor` (query) | Optional. A previous page's `nextCursor`. |
| `Authorization` | Required: `Bearer <access token>`. |
| Body | None. |

### Success: `200 OK`

```json
{
  "data": [
    {
      "id": "ndOMmvVmA2z",
      "name": "Team lead",
      "description": "Leads a team.",
      "active": true,
      "createdAt": "2026-12-01T09:00:00Z",
      "updatedAt": "2026-12-01T09:00:00Z"
    }
  ],
  "nextCursor": "b3Bh..."
}
```

| Field | Type | Notes |
|---|---|---|
| `data` | array of role | Never null; empty when nothing matches. |
| `nextCursor` | string | Left out on the last page. |

Each role has the same schema that `GET /api/v1/roles/{id}` returns (`RoleViewModel`). Every field is always present. The list doesn't return a per-item `ETag`.

### Errors

All errors are `application/problem+json` problem details in the standard shape. Every 400 names the parameter at fault in `errors`.

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | `limit` below 1, or an unknown `sort` field. |
| 400 | `request.malformed` | A query value that can't be read as its type, such as `active=maybe`. |
| 400 | `paging.invalid_cursor` | A cursor the server didn't issue, or one issued for another filter or sort. |
| 401 | `request.unauthenticated` | No valid bearer token. |

## Constraints and scope

- Read-only: no side effects.
- Out of scope:
  - Filtering by organization. The response doesn't say which organization a role belongs to, because `RoleViewModel` doesn't expose it.
  - Listing a role's permissions or members.
  - Updating or deleting roles.

## Acceptance criteria

- [ ] A member gets the roles of their organization, and not another organization's roles.
- [ ] A system admin gets roles from every organization.
- [ ] `active` and `q` filter as described, and they combine.
- [ ] `sort` orders by `name` (the default) or `createdAt`, ascending or descending.
- [ ] Paging with `limit` and `nextCursor` returns every role exactly once.
- [ ] Invalid `limit`, `sort` or `cursor` values return the 400s above, each naming the parameter.
- [ ] The operation is in `contracts/openapi/api.json` with the codes above, and it is listed in `operations.txt`.

## Test cases

Fixture: a user signs up, which gives their new organization one role, `SoloUser`. A system admin then creates roles with `POST /api/v1/roles`, passing that organization's `organizationId`. No endpoint deactivates or deletes a role yet, so those cases change the role directly in the database.

| ID | Precondition / input | Expected |
|---|---|---|
| R1 | Roles `Editor` and `Auditor` in the member's organization; the member lists | 200, `data` is `Auditor`, `Editor`, `SoloUser`, every field present, no `nextCursor` |
| R2 | A role `Hidden` in another organization; the member lists | 200, `Hidden` isn't in `data` |
| R3 | The same setup as R2; a system admin lists | 200, `data` includes `Hidden` and the member's roles |
| R4 | A new organization, nothing added; then `q=nothing-starts-like-this` | 200, `data` is just `SoloUser`; then 200 with `data` `[]` |
| R5 | No bearer token | 401 `request.unauthenticated` |
| R6 | One active and one inactive role; `active=false` | 200, only the inactive role |
| R7 | Roles `Editor`, `Engineer`, `Auditor`; `q=e` | 200, `Editor` and `Engineer` |
| R8 | Same roles; `q=E&active=true`, with `Engineer` inactive | 200, only `Editor` |
| R9 | `sort=-name` | Names Z to A |
| R10 | Three roles created in order; `sort=createdAt`, then `sort=-createdAt` | Creation order, then the reverse |
| R11 | Five roles; `limit=2`, following `nextCursor` | 3 pages of 2, 2 and 1 roles; every role exactly once; no `nextCursor` on the last page |
| R12 | `limit=0`; `sort=description` | 400 `request.invalid`, naming `limit`, then `sort` |
| R12b | `active=maybe` | 400 `request.malformed` |
| R13 | `cursor=garbage`; a cursor from a `sort=name` page used with `sort=-name` | 400 `paging.invalid_cursor` both times |
| R14 | A deleted role in the member's organization | Not in `data` |
| R15 | OpenAPI document | Operation present; its 400 lists `request.invalid`, `request.malformed` and `paging.invalid_cursor` |
