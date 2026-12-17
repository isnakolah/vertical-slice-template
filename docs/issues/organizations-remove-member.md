# Organizations: Remove a Member from an Organization

## Problem

An admin can add a member (`POST /api/v1/organizations/{organizationId}/members`) and list them (`GET .../members`), but can't remove one. Someone who leaves the company, or a pending member added by mistake, keeps their membership for good. Their roles in the organization stay with them too. The domain model can already remove a membership, but no endpoint exposes it.

## Endpoint impact

**New endpoint:** `DELETE /api/v1/organizations/{organizationId}/members/{memberId}`, operation ID `OrganizationMemberDeleteCommand`. This issue delivers it. No existing endpoint changes. Other endpoints see the effects described below because they already read membership from the database.

## Expected behavior

- **What is removed:** one membership, identified by the `id` that `POST .../members` and `GET .../members` return for it (not the user's ID). A membership with any status can be removed: `Pending`, `Active`, `Inactive` or `Suspended`.
- **Who may call:** an admin of the organization, or a system admin. Their own membership counts as well: an admin may remove themselves, subject to the last-admin rule.
  - An active member who isn't an admin gets `403 request.forbidden`.
  - Anyone who isn't an active member of the organization (and isn't a system admin) gets `404 organization.not_found`, the same as for an organization that doesn't exist.
- **Last admin:** the organization must always keep at least one active admin. Removing an admin membership when no other active, non-removed admin membership remains is rejected with `409 organization.last_admin`, for system admins too. Nothing changes.
- **Not found:** a `memberId` that doesn't exist, belongs to another organization, or was already removed returns `404 organization.member_not_found`. A client retrying after a timeout should treat that as gone.
- **Effects once it returns 204:**
  - The membership no longer appears in `GET .../members`, under any `status` filter.
  - The user loses access to the organization straight away, even with an access token issued before the removal. The organization (`GET /api/v1/organizations/{id}`) and its todos return 404 to them, as they do for any non-member.
  - The user's roles in this organization are taken away: `GET /api/v1/users/{userId}/permissions` no longer lists permissions that came from them. Roles in other organizations aren't touched.
  - A new sign-in no longer issues a token for this organization.
  - The user account itself isn't deleted. It keeps its other memberships and can still sign in.
- Removal is a soft delete: the membership is kept for audit and never returned again.

## Client contract

### Request

| Part | Definition |
|---|---|
| Method / route | `DELETE /api/v1/organizations/{organizationId}/members/{memberId}` |
| `organizationId` (path) | Required string: an organization ID. |
| `memberId` (path) | Required string: a membership ID, the `id` of a member in `GET .../members`. |
| `Authorization` | Required: `Bearer <access token>`. |
| Body | None. |

Memberships have no version, so `If-Match` isn't used.

### Success: `204 No Content`

No body.

### Errors

All errors are `application/problem+json` problem details in the standard shape.

| Status | `code` | When |
|---|---|---|
| 400 | `request.malformed` | `organizationId` or `memberId` can't be read as an ID. |
| 401 | `request.unauthenticated` | No valid bearer token. |
| 403 | `request.forbidden` | The caller is an active member of the organization but not an admin, and isn't a system admin. |
| 404 | `organization.not_found` | The organization doesn't exist, or the caller isn't an active member of it and isn't a system admin. |
| 404 | `organization.member_not_found` | No membership with `memberId` in this organization, or it was already removed. |
| 409 | `organization.last_admin` | The membership is the organization's only active admin. |

The organization is checked before the membership. A caller who can't see the organization always gets `organization.not_found` and learns nothing about `memberId`.

## Constraints and scope

- The last-admin rule must also hold when two requests race, for example two admins removing each other at the same moment. This isn't covered by the executable tests below.
- Out of scope: a non-admin leaving an organization on their own, changing a member's status or admin flag, re-adding a removed member (`POST .../members` creates a new user), and deleting the user account.

## Acceptance criteria

- [ ] An admin removes an active or pending member and gets 204. The member is gone from the list.
- [ ] The removed member loses access to the organization and its todos immediately, even with their existing token, and their permissions from the organization's roles are gone.
- [ ] Removing the same membership again, an unknown one, or one from another organization returns 404 `organization.member_not_found`.
- [ ] A non-admin member gets 403 and a stranger gets 404 `organization.not_found`. A system admin can remove members of any organization.
- [ ] Removing the only active admin returns 409 `organization.last_admin`, whoever calls. With a second admin present, either admin can be removed, including by themselves.
- [ ] The operation is in the OpenAPI document with the 403, 404 and 409 codes above, and in `operations.txt`.

## Test cases

Fixture: an admin who signed up (their own organization, one active admin membership), plus members added through `POST .../members` and activated with `POST /api/v1/users/{id}/activate`. A second admin is made by setting the admin flag in the database, because no endpoint does it.

| ID | Precondition / input | Expected |
|---|---|---|
| R1 | Admin removes an active member | 204, empty body; the member is missing from `GET .../members` |
| R2 | Admin removes a pending member | 204; missing from `GET .../members?status=Pending` |
| R3 | Admin creates a todo; then removes an active member, who uses the access token they already had | The member gets 404 for `GET /organizations/{id}` and for the todo |
| R4 | Removed member signs in again | Sign-in succeeds; the token's `organizationId` claim isn't the organization |
| R5 | Member has a role of the organization with one permission; admin removes them | The member's `GET /users/{userId}/permissions` no longer lists the permission |
| R6 | R1, then the same `DELETE` again | 404 `organization.member_not_found` |
| R7 | Unknown `memberId` | 404 `organization.member_not_found` |
| R8 | `memberId` of a member of another organization, under the caller's own `organizationId` | 404 `organization.member_not_found`; the other organization's member is still listed there |
| R9 | An active non-admin member removes another member | 403 `request.forbidden`; the member is still listed |
| R10 | A stranger (another organization's admin) removes a member | 404 `organization.not_found` |
| R11 | A system admin removes a member of any organization | 204 |
| R12 | The only admin removes themselves | 409 `organization.last_admin`; still listed |
| R13 | A system admin removes an organization's only admin | 409 `organization.last_admin` |
| R14 | Two admins; one removes the other | 204 |
| R15 | Two admins; one removes themselves | 204; that admin then gets 404 `organization.not_found` from `GET .../members` |
| R16 | `memberId` is `not-an-id` | 400 `request.malformed` |
| R17 | No bearer token | 401 |
| R18 | OpenAPI document | Operation `OrganizationMemberDeleteCommand` present; 403 lists `request.forbidden`; 404 lists `organization.not_found` and `organization.member_not_found`; 409 lists `organization.last_admin` |

Executable tests: [`OrganizationMemberDeleteCommandTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Organizations/Commands/OrganizationMemberDeleteCommandTests.cs). Each test's display name starts with its case ID.
