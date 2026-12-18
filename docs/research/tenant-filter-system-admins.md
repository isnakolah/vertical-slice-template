# Let the tenant filter know about system admins

**Status:** a proposal. I prototyped it, ran the affected tests, and put the code back. Nothing here is built.

## The problem

System admins may see every organization, but the tenant filter doesn't know that. [`VisibleOrganizationsAsync`](../../apps/api/src/VerticalSlice.Api/Common/Identity/CurrentUserAccess.cs#L75) turns the filter off for its own query only. Any other query that goes through an `Organization` navigation joins the organizations table, and the filter comes back with it. The row then disappears, with no error.

It has happened twice:

| Where | What a system admin saw | State |
|---|---|---|
| `OrganizationMemberDeleteCommand` | 404 when removing another organization's member | Fixed, by comparing `OrganizationId` |
| [`RoleCreateCommand`](../../apps/api/src/VerticalSlice.Api/Features.Auth/Commands/RoleCreateCommand.cs#L63-L65) | Can create a second role with the same name in another organization: 201, not 409 | **Still there.** It reads `role.Organization.Id`, and no unique index backs the check |

## The change

### 1. The filter states the whole rule

In [`ApplyTenantFilter`](../../apps/api/src/VerticalSlice.Api/Common/Persistence/QueryFilters/TenantQueryFilter.cs#L37), for `Organization` only:

```csharp
modelBuilder.Entity<Organization>().HasQueryFilter(QueryFilters.Tenant, organization =>
    context.Set<ApplicationUser>().Any(caller =>
        caller.Id == context.TenantUserId
        && caller.IsSystemAdmin
        && caller.IsActive
        && !caller.IsDeleted)
    || context.Set<OrganizationUser>().Any(member =>
        member.OrganizationId == organization.Id
        && member.UserId == context.TenantUserId
        && member.Status == OrganizationUserStatus.Active
        && !member.IsDeleted));
```

The filter for `IOrganizationOwned` entities stays as it is. Todos use it, and their promise is "seen by members of its organization". With the exception there too, system admins would see everyone's todos.

The flag is read in the query and not from the request. It isn't in the access token, on purpose: someone who stops being a system admin must stop at once.

### 2. `VisibleOrganizationsAsync` goes away

It exists only to add this exception, so a plain query now does the same. Nine handlers change like this:

```csharp
// Before
IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

(Organization organization, OrganizationErrors.NotFound? notFound) = await visibleOrganizations
    .FirstOrErrorAsync(...);

// After
(Organization organization, OrganizationErrors.NotFound? notFound) = await dbContext
    .GetQueryable<Organization>()
    .FirstOrErrorAsync(...);
```

### 3. The warning comment goes away

In `OrganizationMemberDeleteCommandHandler`, `orgMember.OrganizationId == request.OrganizationId` can stay, as it avoids a join. The two comment lines above it are no longer needed, because the navigation would work too. `RoleCreateCommand` is fixed without being edited, though it should use `OrganizationId` for the same reason.

## What it costs

- **One more lookup in each query that reads organizations.** It's by primary key. Today the flag is read once per request, and a system admin's query has no access check in it at all.
- **Two tests in `AccessQuerySqlTests` must change**, because they assert exactly that. This reverses a deliberate choice, so it's the main thing to agree on.
- **One test needs a different setup.** `PendingMember_SeesNothing` in `AccessControlTests` uses a database context with nobody signed in, and the filter throws for that.
- `ARCHITECTURE.md`'s description of the filter changes. No migration is needed, and no promise changes.

## What I checked

With the filter changed, `VisibleOrganizationsAsync` returning the plain query, and the member lookup put back to the navigation that was broken:

- 112 of 115 tests passed: the request promises, access control, member, tenant filter and access SQL tests. The three failures are the ones listed above.
- A system admin repeating a role name in another organization got a 409. The same test on today's code got a 201.

Not checked: the full suite, a real database, or the nine handler edits.

## The alternative

Leave the filter alone, change `RoleCreateCommand` to `role.OrganizationId`, and add a build error for an `Organization` navigation inside a query. The SQL stays as it is today. But the filter would still be wrong for system admins, and every developer would keep working around it, with the build to remind them.

I recommend changing the filter: the rule is then in one place, and a query can't get it wrong. In either case, a unique index on a role's organization and name is worth adding separately, because two requests at once can still create the same role.
