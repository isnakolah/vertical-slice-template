# Backlog

Endpoint ideas not yet refined. Each fills a gap where the domain model already supports something no endpoint exposes. Refine one at a time into its own file in this folder, following [.github/issue-instructions.md](../../.github/issue-instructions.md), and remove it from here when it is.

## Users: Change a User's Roles

**New endpoint:** `PUT /api/v1/users/{userId}/roles`.

A user gets roles only when they are created (at registration and when an admin adds a member) and nothing can change them afterwards. An admin who promotes or demotes someone has no way to do it, and the user's permissions (`GET /api/v1/users/{userId}/permissions`) stay what they were at sign-up.

To settle when refining:

- Replace the whole set, or add and remove one role at a time (`PUT`/`DELETE /api/v1/users/{userId}/roles/{roleId}`)?
- Who may call: an admin of an organization the user belongs to, a system admin, or both? Can an admin change their own roles?
- Roles belong to an organization: reject a role of another organization, and leave the user's roles in other organizations alone.
- How soon the change takes effect for a signed-in user, given that access is read from the database.

## Organizations: Suspend and Reactivate an Organization

**New endpoints:** `POST /api/v1/organizations/{id}/suspend` and `POST /api/v1/organizations/{id}/activate`.

An organization has a status (`Active`, `Inactive`, `Suspended`), but it can only be set when the organization is created. A system admin can't suspend an organization, for example one that stopped paying or broke the terms.

To settle when refining:

- Who may call: system admins only, or the organization's admins too?
- What suspension blocks: sign-in, reads, writes, or only some operations? Which status and error code a member of a suspended organization gets.
- Whether `Inactive` gets an endpoint too, and how it differs from `Suspended`.
- Repeating a call: does suspending a suspended organization succeed or fail?

## Organizations: List My Organizations

**New endpoint:** `GET /api/v1/organizations`.

A client can read one organization by ID (`GET /api/v1/organizations/{id}`) but can't list the organizations the signed-in user belongs to, so it has nothing to show in an organization switcher.

To settle when refining:

- Paged like `GET /api/v1/todos` (`{ data, nextCursor }`), with which sorts and filters (status, name)?
- Whether each item includes the caller's own membership (status, whether they're an admin).
- A system admin: their own organizations, or every organization?
