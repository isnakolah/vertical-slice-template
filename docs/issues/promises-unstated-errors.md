# Promises: State the Errors No Generated Request Reaches

## Problem

[`PromisesAccountForErrorsTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/PromisesAccountForErrorsTests.cs) fails when a handler can return an error that none of its request's statements covers. Nineteen errors, across fourteen requests, aren't covered yet. They're listed in that test's `Unstated`, each with a reason. A change that breaks one of these rules doesn't fail the promise tests.

They can't just be stated: a statement fails unless a generated case reaches it, and no generated case reaches these.

| Why no case reaches it | Errors |
|---|---|
| Generated names, slugs, emails and phone numbers are always new | `organization.details_taken`, `organization.member_details_taken`, `auth.permission_name_taken`, `auth.role_name_taken`, and `user.details_taken` on `SoloUserCreateCommand`, `SoloUserUpdateCommand` and `UserPatchCommand` |
| The generated request never names something that doesn't exist | `organization.role_not_found`, `auth.role_not_found`, `auth.organization_not_found`, and `feature.not_found` on both feature toggles |
| Every generated caller still has an account, and an organization | `organization.not_found` on `GetCurrentOrganizationFeaturesQuery`, `user.not_found` on `UserGetCurrentQuery`, and `current_user.not_found` on `GetCurrentUserFeaturesQuery` and `OrganizationCreateCommand` |
| The generated password or provider code is always a guess | `auth.account_inactive` on both sign-ins, and `auth.provider_profile_incomplete` |

Example tests cover most of them. A search for their codes found no example test for these four:

- `auth.organization_not_found` on `RoleCreateCommand`
- `current_user.not_found` on `OrganizationCreateCommand`
- `organization.not_found` on `GetCurrentOrganizationFeaturesQuery`
- `user.details_taken` on `UserPatchCommand`

## Endpoint impact

**No endpoint added or changed.** This changes what the promise tests generate and what requests state. If a new case finds a handler that doesn't return the error its documentation names, fixing it is a separate issue.

## Expected behavior

- Each error above is stated by its request, and at least one generated case reaches it.
- A statement about a value that's already taken covers the same value in a different case, where the handler ignores case.
- `Unstated` is empty, or holds only errors a person has agreed to leave out, with the reason.

`Refuses<TError>(when:)` sees the entity the route names, the request, its caller and what's saved. It needs `IsAbout`, so the rules of a request that isn't about an entity, such as `RoleCreateCommand`, can't be stated with it yet.

## Acceptance criteria

- [ ] `Unstated` no longer lists the errors this issue states, and `PromisesAccountForErrorsTests` passes.
- [ ] Each new statement has failed at least once against a handler broken on purpose.
- [ ] The four errors without an example test are covered.
- [ ] The effect on how long the promise tests take is reported.

## Test cases

| ID | Precondition | Request | Expected |
|---|---|---|---|
| E1 | Another user has the email | `SoloUserUpdateCommand` or `UserPatchCommand` with that email | 409 `user.details_taken`; nothing is saved |
| E2 | The organization has the role name in another case | `RoleCreateCommand` with that name | 409 `auth.role_name_taken`; nothing is saved |
| E3 | No organization has the ID | `RoleCreateCommand` naming it, sent by a system admin | `auth.organization_not_found`; nothing is saved |
| E4 | The role belongs to another organization | `OrganizationUserCreateCommand` naming it | 400 `organization.role_not_found`; nothing is saved |
| E5 | No feature has the ID | either feature toggle, sent by an admin | 404 `feature.not_found`; nothing is saved |
| E6 | The caller's account was deleted after they signed in | `OrganizationCreateCommand` | 401 `current_user.not_found`; nothing is saved |
| E7 | The account isn't active, and the password is right | `LoginWithEmailCommand` | 401 `auth.account_inactive`; no token is issued |

Follows [Promises: Read as Checked Sentences, with No Comments](promises-readable-wording.md).
