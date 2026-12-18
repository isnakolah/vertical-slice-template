# `Sets`: show the row a toggle ends with

**Status:** a design, not built or compiled. It replaces `Leaves`, and answers the first of the [open questions in option-b.md](option-b.md#open-questions): should `Leaves` lose its description string?

## How it reads

[`ToggleUserFeatureCommand`](../../../apps/api/src/VerticalSlice.Api/Features.FeatureManagement/Commands/ToggleUserFeatureCommand.cs#L33) today:

```csharp
.Leaves<FeatureOverride>(
    "of the feature for the user, set to the state sent",
    which: (row, request) => row.FeatureId == request.FeatureId
                             && row.Scope == FeatureScope.User
                             && row.UserId == request.UserId,
    holds: (row, request) => row.IsEnabled == request.State.Enabled)
```

Proposed:

```csharp
.Sets((user, request) => FeatureOverride.ForUser(user.Id, request.FeatureId, enabled: request.State.Enabled))
```

The snapshot line, today and proposed:

```diff
- leaves exactly one feature override of the feature for the user, set to the state sent
+ sets one feature override: ForUser(user.Id, request.FeatureId, enabled: request.State.Enabled)
```

Today you read two conditions and work out the row. Here you read the row. It's how `Creates` already works: the promise makes the entity, and the tests compare it with what was saved.

## Both promises in full

```csharp
public static void Promises(RequestPromises<ToggleUserFeatureCommand> it) => it
    .IsAbout<ApplicationUser>()
        .SeenBy(Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins)
        .OthersGet<UserErrors.NotFound>()
    .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
    .NotEnough(Audience.Itself, because: "they could switch on what their organization has off")
    .Sets((user, request) => FeatureOverride.ForUser(user.Id, request.FeatureId, enabled: request.State.Enabled))
        .AlsoChanges<FeatureConfigurationVersion>(because: "every server reloads its features once it moves on");
```

[`ToggleOrganizationFeatureCommand`](../../../apps/api/src/VerticalSlice.Api/Features.FeatureManagement/Commands/ToggleOrganizationFeatureCommand.cs#L34):

```csharp
public static void Promises(RequestPromises<ToggleOrganizationFeatureCommand> it) => it
    .IsAbout<Organization>()
        .SeenBy(Audience.ItsMembers | Audience.SystemAdmins)
        .OthersGet<OrganizationErrors.NotFound>()
    .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
    .Sets((organization, request) => FeatureOverride.ForOrganization(organization.Id, request.FeatureId, enabled: request.State.Enabled))
        .AlsoChanges<FeatureConfigurationVersion>(because: "every server reloads its features once it moves on");
```

## The handler gets shorter too

[`FeatureOverride`](../../../apps/api/src/VerticalSlice.Api/Features.FeatureManagement/Entities/FeatureOverride.cs#L9) gets two factories, so nobody has to pair a scope with the right ID by hand:

```csharp
/// <summary>Creates a user's own override of a feature.</summary>
/// <param name="userId">The user the override is for.</param>
/// <param name="featureId">The feature.</param>
/// <param name="enabled"><see langword="true"/> to turn the feature on for them; otherwise, <see langword="false"/>.</param>
public static FeatureOverride ForUser(ApplicationUserId userId, FeatureId featureId, bool? enabled) =>
    Create(featureId, FeatureScope.User, userId: userId, isEnabled: enabled);
```

```csharp
// Today, in the handler
dbContext.Add(FeatureOverride.Create(featureId: feature.Id, scope: FeatureScope.User, userId: request.UserId, isEnabled: enabled));

// Proposed
dbContext.Add(FeatureOverride.ForUser(request.UserId, feature.Id, enabled));
```

## How the tests check it

1. Make the row the promise shows.
2. Find the saved rows with the same unique key. The entity's database configuration already declares it: feature, scope, organization and user.
3. Expect exactly one that isn't deleted, and compare it with the promised row using the comparison `Creates` uses.

A failure can then name the field that's wrong:

```
its IsEnabled (True, saved as False) isn't what the promise set
```

This is stricter than today in one way and looser in none:

- It compares every simple field, not only `IsEnabled`. An override saved with a rollout percentage nobody asked for would fail.
- The handler still finds the existing row with its own query, so the promise and the handler check each other.

## Limits

- **An override that already has a rollout percentage or dates.** The handler keeps them, but the promised row has none, so the check would fail. The tests don't generate such overrides and no endpoint sets those fields today. If one ever does, the promise must say what happens to them.
- **The snapshot shows the factory's name, not its body.** `Creates` shows less: only "creates an organization".

## Why the other statements stay as they are

`AndLeaves`, `AndLeavesEvery` and `AndDeletesEvery` describe rows a request touches on the side, and showing the row doesn't suit them:

- [`SoloUserCreateCommand`](../../../apps/api/src/VerticalSlice.Api/Features.UserManagement/Commands/SoloUserCreateCommand.cs#L28) makes its own organization, with a random slug. The promise can't show a membership of an organization it doesn't know.
- [`UserActivateCommand`](../../../apps/api/src/VerticalSlice.Api/Features.UserManagement/Commands/UserActivateCommand.cs#L29) changes rows that already exist, and [`OrganizationMemberDeleteCommand`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs#L33) deletes them. Neither ends with a new row to show.
- [`OrganizationCreateCommand`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationCreateCommand.cs#L29) and [`OrganizationUserCreateCommand`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationUserCreateCommand.cs#L35) could, but would need the whole user and organization to say "an admin" or "pending".

`Leaves` itself goes away, because the two toggles are its only users. So there's no second way to say the same thing.

## What it would take

- **Builder:** `Sets` replaces [`Leaves`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs#L652), along with its description string and `holds`.
- **Checker:** [`LeftRowsAsync`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/RequestPromiseChecker.cs#L794) finds rows by unique key, and [`Difference`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/RequestPromiseChecker.cs#L963) compares them. The check that sends a request twice at once changes the same way.
- **Features:** two factories, two `Promises` methods and one line in each toggle handler.
- **Snapshots:** one reworded line in each of two files, which a person approves under [ADR 0010](../../adr/0010-promises.md). The ADR's list of verbs changes `Leaves` to `Sets`.

No endpoint is added or changed.
