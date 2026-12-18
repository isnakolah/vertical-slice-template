# `Sets`: show the row a toggle ends with

**Status:** built. It replaced `Leaves`, and answers the first of the [open questions in option-b.md](option-b.md#open-questions): `Leaves` lost its description string, along with `which` and `holds`.

## How it reads

[`ToggleUserFeatureCommand`](../../../apps/api/src/VerticalSlice.Api/Features.FeatureManagement/Commands/ToggleUserFeatureCommand.cs#L39) before:

```csharp
.Leaves<FeatureOverride>(
    "of the feature for the user, set to the state sent",
    which: (row, request) => row.FeatureId == request.FeatureId
                             && row.Scope == FeatureScope.User
                             && row.UserId == request.UserId,
    holds: (row, request) => row.IsEnabled == request.State.Enabled)
```

Now:

```csharp
.Sets((user, request) => FeatureOverride.ForUser(user.Id, request.FeatureId, enabled: request.State.Enabled))
```

The snapshot, before and now:

```diff
- leaves exactly one feature override of the feature for the user, set to the state sent
+ sets exactly one feature override, for feature: request.FeatureId, scope: User, user: user.Id
+ sets the feature override to enabled: request.State.Enabled
+ sets the feature override, keeping its rollout percentage, starts on and ends on
```

Before, you read two conditions and worked out the row. Now you read the row, field by field. The code reads left to right as "sets a feature override for the user, for the feature, enabled as sent", and no description string repeats it.

## How the lines are made

[`PromisedRow.Trace`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/PromisedRow.cs#L82) runs the factory on made-up inputs, then again with one input changed at a time. A field that changes with exactly one input, and equals it, is printed as that input (`request.FeatureId`). A field that changes with none is a constant (`User`). The names of the inputs come from the factory's own parameters.

| Line | Fields |
|---|---|
| `for` | The fields of the entity's unique indexes ([`UniqueKeyOf`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/PromisedRow.cs#L197), read from the migration snapshot of the database the app is built for). A key field the factory leaves empty, such as the organization of a user's override, isn't printed. |
| `to` | Every other field the factory sets. |
| `keeping` | Every field the factory leaves empty. |

Field names are printed as words (`IsEnabled` is "enabled", `StartsOnUtc` is "starts on"). Values stay as code, so a reviewer sees exactly where each one comes from.

Each part is its own line because a snapshot sorts its lines. They read in order anyway: "sets exactly", then "sets the … to", then "sets the …, keeping".

### What that buys

- **A change to the factory's body shows in review.** If `ForUser` set the wrong scope, the `for` line would change, and a person approves it under [ADR 0010](../../adr/0010-promises.md).
- **No prose to fall behind.** Nothing in the lines is written by hand.

## How the tests check it

[`SetDifferenceAsync`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/RequestPromiseChecker.cs#L814):

1. Make the row the promise shows, from the subject and the request.
2. Find the live rows with the same key ([`RowsWithKeyOfAsync`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/RequestPromiseChecker.cs#L799)), and expect exactly one.
3. Its key and set fields must be the promised row's. Every kept field must be what the row already there had before the request, or empty when there was none.

The check that sends a request twice at once does the same. A failure names the field:

```
its RolloutPercentage (30, saved as null) isn't what it had before
```

## The factory is checked on its own

The handler and the promise both make the row with [`FeatureOverride.ForUser`](../../../apps/api/src/VerticalSlice.Api/Features.FeatureManagement/Entities/FeatureOverride.cs#L74), so a bug in it would pass the request check. [`FeatureOverride.Promises`](../../../apps/api/src/VerticalSlice.Api/Features.FeatureManagement/Entities/FeatureOverride.Promises.cs#L10) closes that gap:

- every override is for exactly whom its scope names: everyone, one organization or one user;
- an override made with `ForUser` or `ForOrganization` is theirs, for that feature, set as asked.

The lines also show the factory's result, so a change to it is reviewed.

## Rows already there are tested

The subjects the toggles are about may start with an override that's on or off, and sometimes rolled out to 30% for a week ([`ExistingOverride`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/Subjects.cs#L57)). The `keeping` line fails when no generated case started with a row already there, so it can't pass without checking anything.

## Why the other statements stay as they are

`AndLeaves`, `AndLeavesEvery` and `AndDeletesEvery` describe rows a request touches on the side, and showing the row doesn't suit them:

- [`SoloUserCreateCommand`](../../../apps/api/src/VerticalSlice.Api/Features.UserManagement/Commands/SoloUserCreateCommand.cs#L28) makes its own organization, with a random slug. The promise can't show a membership of an organization it doesn't know.
- [`UserActivateCommand`](../../../apps/api/src/VerticalSlice.Api/Features.UserManagement/Commands/UserActivateCommand.cs#L29) changes rows that already exist, and [`OrganizationMemberDeleteCommand`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs#L33) deletes them. Neither ends with a new row to show.

`Creates` still prints only "creates a todo". Printing its row the same way would be the next step, but its factories trim and hash what they're sent, read saved rows with `caller.Find`, and make random slugs, so most fields would print as "from …" rather than as one input.

No endpoint is added or changed.
