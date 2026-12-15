# Where should a list's sort names come from?

**Status:** option D was chosen and built on 2026-12-14. "Today" below means before that change. Renaming the entities (option F) is still undecided.

## Recommendation

Read the sort from the view model's mapping. It already records that `CreatedAt` comes from `CreatedOn`, so a list would only say which view model members can be sorted by:

```csharp
public static SortKeys<Todo> Sorts { get; } = SortKeys.From(TodoViewModel.Projection)
    .AddDefaultDescending(todo => todo.CreatedAt)
    .Add(todo => todo.Title);
```

There are no strings, and no entity column to repeat. Clients send the same names as today.

Renaming the entities to match the view models is a separate question. It has some value for consistency, but it doesn't solve this problem and shouldn't be done for it.

## The problem

[`TodoGetListQuery`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/Queries/TodoGetListQuery.cs#L21) declares its sorts like this:

```csharp
public static SortKeys<Todo> Sorts { get; } = new(defaultSort: "-createdAt")
{
    { "createdAt", todo => todo.CreatedOn },
    { "title", todo => todo.Title },
};
```

- `"createdAt"` is typed twice, and a typo compiles. A test catches a bad default, but nothing checks that a sort name matches a response field.
- The pair `createdAt` and `CreatedOn` is already written in [`TodoViewModel`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/ViewModels/TodoViewModel.cs#L7)'s mapping rules.

## How far apart the names are

| Entity | View model | Where |
|---|---|---|
| `CreatedOn` | `CreatedAt` | 6 view models |
| `LastUpdatedOn ?? CreatedOn` | `UpdatedAt` | 5 view models |
| `CompletedOn` | `CompletedAt` | Todo |
| `IsActive` | `Active` | User, Role, Permission |
| `IsCompleted`, `IsPrimary`, `IsEmailVerified` | `Completed`, `Primary`, `EmailVerified` | Todo, Address, User |
| `User.LastName` | `LastName` | Organization member |

Only the first three rows are about `On` and `At`. The last row can't be fixed by renaming, because the value lives on another entity. Members need to sort by it.

## Options

| | Typo fails the build | Name matches the response | Column written once | Cost |
|---|---|---|---|---|
| A. Strings (today) | No | Not checked | No | None |
| B. Constants | Yes | Not checked | No | Small |
| C. `nameof` on the view model | Yes | Yes | No | Small |
| **D. Read the view model's mapping** | **Yes** | **Yes** | **Yes** | **Small to medium** |
| E. `[Sortable]` on the view model, generated | Yes | Yes | Yes | Medium to large |
| F. Rename entities to match | Only with another option | Only with another option | Only for matching names | Large |

### B. Constants

```csharp
{ SortFields.CreatedAt, todo => todo.CreatedOn },
```

This stops typos, and suits names shared by every list, such as `createdAt`. But the constant is a third copy of the name, beside the entity and the view model. Renaming the view model member leaves the constant behind, and the build still passes. Feature keys are constants for the opposite reason: their values are stored rows that must *not* follow a rename. A sort name should follow the response field.

### C. `nameof` on the view model

```csharp
.AddDefaultDescending(nameof(TodoViewModel.CreatedAt), todo => todo.CreatedOn)
```

Simple, with no new machinery beyond converting the name to camelCase. The author still pairs the name with the column, so `nameof(TodoViewModel.CreatedAt), todo => todo.Title` compiles.

### D. Read the view model's mapping

The build writes a `Projection` for each view model: `CreatedAt = from.CreatedOn`, and so on (see [`Projection`](../../../apps/api/src/VerticalSlice.Api/Features.Todos/ViewModels/TodoViewModel.Mapping.cs#L14 "generated")). Given `todo => todo.CreatedAt`, the column is whatever `Projection` assigns to `CreatedAt`.

I tried the lookup in a scratch program, outside the repo, with a projection of the same shape:

| Asked for | Column found |
|---|---|
| `CreatedAt` | `from.CreatedOn` |
| `Title` | `from.Title` |
| `UpdatedAt` | `from.LastUpdatedOn ?? from.CreatedOn` |
| `LastName` | `from.User.LastName` |
| A member with no mapping | Refused with an error |

The first two are exactly the expressions written by hand today, so their SQL wouldn't change. I haven't run the others against a database.

Limits:

- **An unmapped member is found at startup or in a test, not by the compiler.** A test that loads every list's `Sorts` covers it.
- **It's easy to offer a slow sort.** `UpdatedAt` is computed, so a plain index on either column won't serve it, and a user's `Role` is a subquery. The list stays explicit so that each sort is a decision.
- **A sort on something the response doesn't show** has no member to point at. Keep today's `Add("name", column)` for that.

### E. `[Sortable]` on the view model

```csharp
[Sortable] public string Title { get; init; }
```

The least to write per list. But sorts would belong to the view model, so every list returning it would offer the same ones, and the default would need a place too. It also adds generator code to maintain, for two lists today and a third on the way.

### F. Rename to match

**View models to `CreatedOn`:** no. It breaks every client, and our API research settled on `createdAt` as the widespread name.

**Entities to `CreatedAt`:** possible, and there's a fair case for it. Entities already mix the two styles: [`ApplicationUserRefreshToken`](../../../apps/api/src/VerticalSlice.Api/Features.Auth/Entities/ApplicationUserRefreshToken.cs) has `CreatedOn` beside `ExpiresAt` and `RevokedAt`, while [`PermissionFeatureSettings`](../../../apps/api/src/VerticalSlice.Api/Features.Auth/Entities/PermissionFeatureSettings.cs) has `ExpiresOn`.

What it would take, not counting tests or migrations:

| Name | Lines | Files |
|---|---|---|
| `CreatedOn` | 69 | 41 |
| `LastUpdatedOn` | 41 | 36 |
| `DeletedOn` | 21 | 21 |
| `CompletedOn` | 7 | 3 |

- The rename itself is mechanical. The columns also change, so it needs a migration for each of the three databases ([ADR 0008](../../adr/0008-database-choice.md)), checked to rename columns rather than drop and re-add them.
- Apps already made from the template don't get the change.
- `UpdatedAt` keeps its mapping rule, because it falls back to the creation date. So do the `Is...` members and `User.LastName`.
- The sort still needs a name and a column, so C or D is needed either way.

## One thing to know whichever we choose

Sorting by a column that can be null, such as `CompletedAt`, looks unsafe with today's paging. [`PageAsync`](../../../apps/api/src/VerticalSlice.Api/Common/Persistence/IQueryableExtensions.cs) finds the next page with `key > last`, and in SQL a comparison with null is never true, so rows could be skipped. This comes from reading the code; I haven't reproduced it. No list offers such a sort today. Option D would make it easier to add one, so it should refuse nullable members until paging handles them.

## Proposed steps

1. Build option D, with a test that loads every list's `Sorts`, and refuse nullable members.
2. Move the todos and users lists to it. The `sort` values in `api.json` must not change.
3. Write the members list with it.
4. Decide on the `On` to `At` rename separately, as an ADR. It's cheapest before more apps are made from the template.
