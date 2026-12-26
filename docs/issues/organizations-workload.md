# Organizations: See How Busy Each Member Is

## Problem

An admin can list an organization's members and its todos, but can't see who is falling behind or who has room for more. They'd have to page through every todo and count.

## Endpoint impact

**New endpoint:** `GET /api/v1/organizations/{organizationId}/workload`, operation ID `OrganizationWorkloadQuery`. This issue delivers it. No existing endpoint changes.

## Expected behavior

- Return every active member of the organization, even one with no todos. Pending members are left out.
- A todo counts for the member who created it. Only this organization's todos count, and deleted ones don't.
- Overdue means open and due before today, in UTC. A todo due today isn't overdue.
- Completed todos count when they were completed in the last `days` days, up to now.
- Order by most overdue, then most open, then last name, then a stable order.
- **Who may call:** an admin of the organization, and a system admin for any organization, who sees the same numbers.

## Client contract

### Request

| Part | Definition |
|---|---|
| `organizationId` (path) | Required string: an organization ID. |
| `days` (query) | Optional integer from 1 to 90. Default 7. |
| `overdueOnly` (query) | Optional boolean. `true` returns only members with something overdue. Default `false`. |
| `Authorization` | Required: `Bearer <access token>`. |
| Body | None. |

### Success: `200 OK`

`{ "data": [...] }`, never null and never paged. Each item:

| Field | Type | Meaning |
|---|---|---|
| `userId`, `firstName`, `lastName` | string | The member. |
| `openCount` | integer | Their todos that aren't completed, overdue ones included. |
| `overdueCount` | integer | Their overdue todos. |
| `completedCount` | integer | Their todos completed in the period. |
| `nextDueDate` | date or null | The earliest due date among their open todos. |

### Errors

All are `application/problem+json`.

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | `days` is outside 1 to 90; `errors` names it. |
| 401 | `request.unauthenticated` | No valid bearer token. |
| 403 | `request.forbidden` | The caller is a member, but not an admin. |
| 403 | `feature.disabled` | The feature is switched off for the caller. |
| 404 | `organization.not_found` | The organization doesn't exist, or the caller can't see it. |

## Constraints and scope

- Read-only: no side effects.
- The number of database queries must not grow with the number of members or todos.
- Out of scope: assigning a todo to someone else, and todos created by people who have left.

## Test cases

| ID | Precondition / input | Expected |
|---|---|---|
| W1 | One open todo, one due in 3 days, one 2 days overdue, one completed that was due 5 days ago | 3 open, 1 overdue, 1 completed; next due 2 days ago |
| W2 | A member with no todos | Listed by name, with zeros and no next due date |
| W3 | A todo due today | Open, not overdue |
| W4 | One completed now and one 10 days ago; default, then `days=30` | 1, then 2 |
| W5 | Members with one overdue, two open, one open and none | In that order |
| W6 | Four members with no todos | By last name |
| W7 | One member overdue, one not; `overdueOnly=true` | Only the first |
| W8 | A pending member; a deleted todo | Neither counts |
| W9 | The admin has a todo in one organization and asks about another | No todos |
| W10 | A system admin who isn't a member | The same answer the admin gets |
| W11 | A member who isn't an admin; a stranger | 403 `request.forbidden`; 404 `organization.not_found` |
| W12 | `days=0`; `days=91` | 400 `request.invalid` naming `days` |
| W13 | No bearer token | 401 |

Executable tests: [`OrganizationWorkloadQueryTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Organizations/Queries/OrganizationWorkloadQueryTests.cs). Each display name starts with its case ID. `RequestPromisesTests` also checks who may see it. The number of queries isn't tested.
