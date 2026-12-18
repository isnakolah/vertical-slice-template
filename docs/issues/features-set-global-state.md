# Feature management: Switch a Feature On or Off for Everyone

## Problem

A system admin can set a feature for one organization or one user, or pull its kill switch, but can't change whether it's on for everyone else. Today that needs a database edit. The kill switch is no substitute: it also overrides organizations and users who switched the feature on.

## Endpoint impact

**New endpoint:** `PUT /api/v1/features/{featureId}/state` (`ToggleFeatureCommand`). No existing endpoint changes.

## Expected behavior

- Sets the feature's state for everyone without an override. User and organization overrides still win, and an active kill switch still keeps it off.
- Never changes the kill switch or any override.
- System admins only.
- A deprecated feature is refused and keeps its state.
- Sending the state it already has returns 200 and saves nothing.
- Applies from the next request.

## Client contract

Request body: `{ "enabled": boolean }`, required.

Success: `200` with the feature as one item of `GET /api/v1/features` (`id`, `name`, `group`, `enabled`, `killSwitch`, `deprecated`, override counts, `createdAt`, `updatedAt`).

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | `enabled` missing or null |
| 401 | `request.unauthenticated` | Not signed in |
| 403 | `request.forbidden` | Not a system admin |
| 404 | `feature.not_found` | Unknown `featureId` |
| 409 | `feature.deprecated` | Feature is deprecated |

## Test cases

| ID | Case | Expected |
|---|---|---|
| S1 | Switch a feature off | 200, `enabled` false, saved |
| S2 | Off, then on | Feature list reads back off, then on |
| S3 | Send the state it has | 200, nothing saved |
| S4 | Feature with kill switch and overrides | All unchanged |
| S5 | Switch off, then on | User without override gets 403 `feature.disabled`, then 200 |
| S6 | An organization switched it on; switch off for everyone | That organization still gets 200; others 403 |
| S7 | Deprecated feature | 409, state unchanged |
| S8 | Unknown feature | 404 |
| S9 | Organization admin, not system admin | 403, unchanged |
| S10 | Signed out | 401, unchanged |
| S11 | Body `{}` | 400 naming `enabled` |

Tests: in [`FeatureToggleCommandsTests`](../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/FeatureManagement/FeatureToggleCommandsTests.cs), display names start with the case ID.

**Status:** implemented; S1–S11 and the request's promises pass.
