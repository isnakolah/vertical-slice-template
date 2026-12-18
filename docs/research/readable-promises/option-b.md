# Option B in detail: promises as checked sentences

**Status:** built, in December 2026. [ADR 0010](../../adr/0010-promises.md) describes the result. This is the design it came from, so "today" below means before the change, and code and links described as today's have since moved. It expands Option B of [the report](report.md) and corrects one thing in it: see [What writing this found](#what-writing-this-found).

## What was built differently

- **`caller.Administers` is `caller.Manages`**, because it is also true for a system admin.
- **`AlikeFor` has no `known:` argument.** The checker always compares an address someone in the world has with one nobody has.
- **`AlsoChanges<T>(because:)` is new.** The rule that a success saves only what its statements name found saves that aren't an effect of their own, such as the organization's version moving on when an admin is removed.
- **`UserPatchCommand` also got `NotEnough`.** It had no comment, but it has the same rule as `SoloUserUpdateCommand`.
- **The check that every error is accounted for found nineteen gaps, not one.** This design expected only `LastAdmin`. The rest need generated cases that don't exist yet: see [promises-unstated-errors](../../issues/promises-unstated-errors.md).
- **`ELG029` also flags `/* */` and `///` comments** on the `Promises` method itself, so a rule can't move into one. The request's own `///` docs are fine.
- **Snapshots are one file per type**, not `promises.txt`.
- **The last-admin rule's case needed a role too**, so the generated memberships include Bob with a role in Acme, for `AndDeletesEvery<UserRole>`.

## The idea in one example

Today, [`OrganizationMemberDeleteCommand`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs):

```csharp
// The membership is the subject; its organization's members see it, as they see the member list. The last-admin
// rule (a 409) isn't stated here: the generated memberships leave an admin behind, and the example tests cover it.
public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> promises) => promises
    .About<OrganizationUser, OrganizationErrors.NotFound>(seenBy: Audience.ItsMembers | Audience.SystemAdmins)
    .Allows(Audience.ItsAdmins | Audience.SystemAdmins)
    .Deletes<OrganizationErrors.MemberNotFound>();
```

With Option B:

```csharp
public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> it) => it
    .IsAbout<OrganizationUser>()
        .SeenAs<OrganizationMemberGetListQuery>()
    .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
    .Deletes()
        .SentAgainGets<OrganizationErrors.MemberNotFound>()
        .Refuses<OrganizationErrors.LastAdmin>(when: (membership, saved) =>
            membership.IsAdmin && saved.None(OrganizationUser.OtherActiveAdminsOf(membership)));
```

And `promises.txt`:

```
OrganizationMemberDeleteCommand | about a membership, seen as OrganizationMemberGetListQuery sees it: by members of its organization and system admins; anyone else gets organization.not_found
OrganizationMemberDeleteCommand | sent by admins of its organization or system admins
OrganizationMemberDeleteCommand | deletes the membership; sent again, gets organization.member_not_found
OrganizationMemberDeleteCommand | refuses with organization.last_admin when membership.IsAdmin && saved.None(OrganizationUser.OtherActiveAdminsOf(membership))
```

Every line is checked by `RequestPromisesTests`. The comment is gone because everything it said is now either a statement or no longer needs saying.

## Five rules

1. **One method per clause, named as it prints.** `IsSentBy` prints "sent by", and `SentAgainGets` prints "sent again, gets". Reading the code and reading `promises.txt` should be the same experience.
2. **Every statement is checked.** If something can't be checked, it isn't a statement. The only prose allowed is a `because:` attached to a statement. It prints on that statement's line and is removed with it.
3. **Conditions are code, and the line prints that code.** A condition such as `when:` is a lambda. The printed line shows its source text, captured by the compiler with `[CallerArgumentExpression]`, so the line can't disagree with the code. If the printed line reads badly, name the condition on the entity: `OrganizationUser.OtherActiveAdminsOf(membership)` reads better than its body, and the handler can use the same definition.
4. **An entity says what it's called.** `[Noun("membership")]` on `OrganizationUser`, so lines say "a membership", not "an organization user".
5. **Every error the handler can return is accounted for.** Each error in the handler's `Outcome<…>` either appears in a statement or is one every request can return (`RequestErrors.*`, `PersistenceErrors.*`). A rule that has no statement fails a test, so it can't be left to a comment.

## The vocabulary

### Every statement a request can make

A request's promises answer a fixed set of questions, and the pipeline answers them in order. Listing the questions gives the whole vocabulary up front, so it doesn't grow one comment at a time. Every statement, existing or future, fits under one of these questions. A statement that fits none of them is a new question, and adding one is a change to ADR 0010.

Status: **today** means it exists (renamed in this design), **B** means it is new in this design, and **later** means it is named now but built only when the first request needs it.

| # | Question | Statements | Status | First needed by |
|---|---|---|---|---|
| 1 | Is it switched on? | `OnlyWhileOn(FeatureKeys.…)`: when the flag is off, everyone gets what the flag filter answers | later | the first request with `[FeatureFlag]` |
| 2 | Who is it about? | `IsAbout<T>()`, `Lists<T>()`, or nothing (`Answers()`) | today | all |
| 3 | Who can see it? | `SeenBy(…)`, `SeenAs<TRequest>()`, `OthersGet<TError>()` | today, B | all with a subject |
| 4 | Who may send it? | `IsSentBy(…, because:)`, `NotEnough(…, because:)` | today, B | all |
| 5 | Is the input one it knows? | `RefusesUnknownInput<TError>()`. Rules on the input itself (a 400) stay in `IValidatable`, not in promises | today | sign-in and token requests |
| 6 | Is it the version the caller read? | `ChecksIfMatch()`: a stale ETag gets 412 `request.precondition_failed` and changes nothing | later | `PermissionUpdateCommand`, `PermissionPatchCommand` (they take `If-Match`) |
| 7 | Does a rule refuse it? | `Refuses<TError>(when:)`, `ReadsOnlyIf(…).OtherwiseGets<TError>()`, and the errors of the entity method `Decides` calls | B, today | `OrganizationMemberDeleteCommand` |
| 8 | What does it do to the subject? | `Reads`, `Lists`, `Decides`, `Creates`, `Deletes`, `Leaves`, `Answers` | today | all |
| 9 | What else does it change? | `AndLeaves<T>`, `AndLeavesEvery<T>`, `AndDeletesEvery<T>(which:)` | B, B, later | `UserActivateCommand`; `AndDeletesEvery`: `OrganizationMemberDeleteCommand`, which also removes the member's roles |
| 10 | What does it answer with? | `AnswersWithIt()`: the body is the subject as saved, through its view model | later | every `Decides` request (today only `Creates` is compared) |
| 11 | What doesn't the answer depend on? | `AlikeFor(member, known:)`, `Ignores(member)` | B | `PasswordForgotCommand`, `PermissionUpdateCommand` |
| 12 | What if it's sent again? | `SentAgainGets<TError>()`, `SentAgainAnswersTheSame()` (for `Leaves`, `PUT`, and replays with an `Idempotency-Key`) | today, later | `OrganizationMemberDeleteCommand`; the toggles |
| 13 | What if it's sent twice at once? | none: the race check runs for every `Decides`, `Deletes` and `Leaves` | today | all that change something |
| 14 | What does it do outside the database? | `Sends<TEmail>(to:)`, `Raises<TEvent>()` (the outbox, ADR 0007) | later | `PasswordForgotCommand`, `UserActivateCommand` (emails) |
| 15 | What happens over time? | `StopsWorkingAfter(…)`, with a test clock through `caller.Now`. Rules about one entity's own history stay in its entity promises (`Once(…).ThenAlways(…)`) | later | `EmailConfirmCommand` (24 hours), `PasswordResetCommand` (30 minutes) |
| 16 | Who sees which fields? | `Shows(member, to: …)` | later | no request yet |

Two things stay out of promises on purpose. Rate limits (`[PasswordRateLimited]`) need hundreds of sends to check, so they stay an attribute with their own test. Input rules stay in `IValidatable`, which the OpenAPI document already publishes.

#### What makes the list complete for a request

The table says which statements can exist. It can't say whether a given request has made all the ones it should. One default would: **a request that succeeds may change only what its statements name.** The checker already records every write per case (`host.Writes`). It would fail when a success writes to a table no statement covers. That rule doesn't exist today: only refusals and reads are checked for changing nothing.

With that default, a handler that does more than its promises say fails a test instead of relying on a comment. `OrganizationMemberDeleteCommand` would fail until it states `AndDeletesEvery<UserRole>(…)` for the roles it removes. This is the strongest guard in the design: it turns "did we anticipate every statement?" into a test that answers it.

### Today's statements, renamed

None of these change what is checked. Only the code's wording and the printed line change.

| Today | Becomes | Prints |
|---|---|---|
| [`About<T, TNotFound>(seenBy:)`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs) | `IsAbout<T>().SeenBy(…).OthersGet<TNotFound>()` | about a membership, seen by …; anyone else gets … |
| [`Allows(…)`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs) | `IsSentBy(…)`, optionally with `because:` | sent by … |
| `Reads()` | `Reads()` | reads the membership and changes nothing |
| [`ReadsIf((user, request, caller) => user.IsActive ? null : new UserErrors.NotFound(user.Id))`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs) | `ReadsOnlyIf(user => user.IsActive).OtherwiseGets<UserErrors.NotFound>()` | reads the user only if user.IsActive; otherwise gets user.not_found |
| `Decides((todo, request, caller) => todo.Complete(caller.Now))` | unchanged | answers as todo.Complete(caller.Now) decides, and saves what it decided |
| `Deletes<TGone>()` | `Deletes().SentAgainGets<TGone>()` | deletes the membership; sent again, gets … |
| [`Refuses<TError>()`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs) | `RefusesUnknownInput<TError>()` | refuses an unknown input with …, changing nothing |
| `Lists`, `Creates`, `Leaves`, `Answers` | unchanged | unchanged |

`Decides` keeps its signature but prints the method it calls. Today, `PermissionActivateCommand`, `PermissionDeactivateCommand`, `PermissionPatchCommand` and `PermissionUpdateCommand` all print "answers as the permission decides", so their lines are identical. Printing `permission.Activate()` and `permission.UpdateDescription(…)` tells them apart.

`Refuses<T>()` becomes `RefusesUnknownInput<T>()`. That frees `Refuses` for the new conditional refusal, and the new name says what the statement is for: a guessed secret never gets more than this one error.

`Deletes<TGone>()` becomes `Deletes().SentAgainGets<TGone>()`. It covers one case only: the same delete sent again for something already deleted, such as a client retrying after a timeout. The name says that, where "afterwards" could be read as any later request. It is only needed when the answer differs from the subject's not-found error; a plain `Deletes()` gets `OthersGet`'s error when sent again.

### New statements

Each new statement is described with what you write, what prints, what the checker does, and what building it costs.

#### `SeenAs<TOtherRequest>()`: the same audience as another request

```csharp
.IsAbout<OrganizationUser>().SeenAs<OrganizationMemberGetListQuery>()
```

```
about a membership, seen as OrganizationMemberGetListQuery sees it: by members of its organization and system admins; anyone else gets organization.not_found
```

- **Checks:** it copies the other request's `SeenBy` and not-found error when the promises are declared, and the rest of the checker runs unchanged. The printed line shows both the link and what it resolves to, so narrowing the list's audience changes this line too, and the reviewer sees it.
- **Replaces:** "its organization's members see it, as they see the member list".
- **Cost:** small. It runs when promises are declared, and the checker doesn't change.

#### `Refuses<TError>(when:)`: a rule that refuses with an error

```csharp
.Deletes()
    .Refuses<OrganizationErrors.LastAdmin>(when: (membership, saved) =>
        membership.IsAdmin && saved.None(OrganizationUser.OtherActiveAdminsOf(membership)))
```

```
refuses with organization.last_admin when membership.IsAdmin && saved.None(OrganizationUser.OtherActiveAdminsOf(membership))
```

- **Checks:** for an allowed caller, the checker first evaluates `when` on the subject as it is saved. If it's true, it expects the error's status and code, and that nothing was saved, before it looks at the effect. That matches the handler's order: 404, 403, then the rule, then the delete.
- **`saved`** is a new, read-only view of the database for promises (`Find`, `Any`, `None`). Like [`RequestCaller.Find`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs) today, the checker provides it and it throws outside the tests. `caller.Find` can move onto it.
- **`OrganizationUser.OtherActiveAdminsOf(membership)`** is a new `Expression<Func<OrganizationUser, bool>>` on the entity. The handler's `AnyAsync` uses the same expression, so the promise and the handler share one definition of "another admin remains".
- **The checker must generate the case.** [`Subjects.Memberships`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/Subjects.cs) always adds a second admin before using Ada's membership. One more kind, "Ada's admin membership of Acme, its only admin", is enough, because every organization in the [world](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/PromiseWorld.cs) already has exactly one admin.
- **Cost:** medium. It needs the `saved` view, one prediction step, one generated case, and the shared expression.

When it breaks, the failure reads like today's:

```
OrganizationMemberDeleteCommand refuses with organization.last_admin when membership.IsAdmin && saved.None(…)
   world: a fresh one; it is Ada's admin membership of Acme, its only admin
 1. ada sends DELETE /api/v1/organizations/…/members/…  ->  204
    expected 409 organization.last_admin
```

#### `NotEnough(Audience, because:)`: being in an audience isn't enough to send it

```csharp
// ToggleUserFeatureCommand
.IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
.NotEnough(Audience.Itself, because: "they could switch on what their organization has off")

// UserDeleteCommand
.IsSentBy(Audience.Itself)
.NotEnough(Audience.SystemAdmins, because: "an account is its owner's to close")
```

```
being that user isn't enough, because they could switch on what their organization has off
being a system admin isn't enough, because an account is its owner's to close
```

It means that this audience on its own doesn't let a caller send the request. Someone in it may still send it as part of another audience: Ada, an admin of Acme, may toggle her own features as an admin. (The report called this `NeverBy` and claimed it was stronger. That was wrong; see below.)

- **Checks:**
  - When promises are declared, `NotEnough` and `IsSentBy` must not overlap. Adding `Itself` to `IsSentBy` later fails with "contradicts: being that user isn't enough". A deliberate exclusion can't be undone without deleting a statement, and the reviewer sees that.
  - When the tests run, the checker must reach at least one case where the caller is in that audience only, and see a 403. Bob about Bob covers it for toggles; Sam about Ada covers it for deletes. The run report already records which answers it reached.
- **Replaces:** the comments on `ToggleUserFeatureCommand`, `UserDeleteCommand` and `SoloUserUpdateCommand`.
- **Cost:** small.

#### `AndLeaves<T>` and `AndLeavesEvery<T>`: what else a request saves

```csharp
// OrganizationCreateCommand
.Creates((request, caller) => Organization.Create(…))
    .AndLeaves<OrganizationUser>(
        which: (membership, organization, caller) => membership.OrganizationId == organization.Id && membership.UserId == caller.Id,
        holds: membership => membership.IsAdmin && membership.Status == OrganizationUserStatus.Active)

// UserActivateCommand
.Decides((user, request, caller) => user.Activate())
    .AndLeavesEvery<OrganizationUser>(
        which: (membership, user, caller) => membership.UserId == user.Id
                                             && membership.Status == OrganizationUserStatus.Pending
                                             && caller.Administers(membership.OrganizationId),
        holds: membership => membership.Status == OrganizationUserStatus.Active)
```

```
and leaves one organization user where membership.OrganizationId == organization.Id && membership.UserId == caller.Id, with membership.IsAdmin && membership.Status == OrganizationUserStatus.Active
and leaves every organization user where membership.UserId == user.Id && membership.Status == OrganizationUserStatus.Pending && caller.Administers(membership.OrganizationId), with membership.Status == OrganizationUserStatus.Active
```

- **Checks:**
  - `AndLeaves` works like today's `Leaves`, after the main effect: exactly one row matches `which`, and it satisfies `holds`.
  - `AndLeavesEvery` takes the rows matching `which` before the request, and checks that each satisfies `holds` afterwards. It also fails when no generated case had any matching rows, so it can't pass without checking anything.
  - `caller.Administers` is new on [`RequestCaller`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs), filled in by the checker from the world's memberships.
- **Replaces:** the comments on `OrganizationCreateCommand` ("with the caller as its admin"), `UserActivateCommand`, `SoloUserCreateCommand` and `OrganizationUserCreateCommand`. These four claim behaviour nothing checks today.
- **Cost:** medium. The `Leaves` machinery already exists; this adds a before-snapshot and the `Administers` lookup.

These lines are long and code-like. Following rule 3, naming the conditions would make them read as English: `OrganizationUser.CreatorOf(organization, caller)` and `membership.IsActiveAdmin`. That is optional; the long form is correct, just less pleasant to read.

#### `AnswersAlikeFor(member)`: the answer doesn't depend on a value

```csharp
// PasswordForgotCommand, EmailConfirmResendCommand
.IsSentBy(Audience.Anyone)
.Answers()
    .AlikeFor(request => request.EmailAddressRequest.Email, known: world => world.Emails)
```

```
succeeds for any input, and answers alike whatever request.EmailAddressRequest.Email is, known or not
```

- **Checks:** the checker sends the request twice, once with an address from `known` and once with a generated unknown one, and compares the status, the body and the headers (apart from `Date` and trace IDs). A difference fails and shows both answers.
- **Replaces:** "the same answer whether or not anyone has the address", which is a security property no test checks today.
- **Cost:** small to medium: a second send and a comparison. It doesn't cover timing differences; that is noted under [Not in scope](#not-in-scope).

#### `Ignores(member)`: a known gap that fails once it's closed

```csharp
// PermissionUpdateCommand
.Decides((permission, request, caller) => permission.UpdateDescription(request.PermissionUpdateRequestDTO.Description))
    .Ignores(request => request.PermissionUpdateRequestDTO.PermissionTypeToggles)
```

```
ignores request.PermissionUpdateRequestDTO.PermissionTypeToggles
```

- **Checks:** the same comparison as `AlikeFor`, sending two different toggle values. Both the answer and what's saved must be the same. Once someone stores the toggles, this fails, and whoever closed the gap also deletes the line.
- **Replaces:** "The permission type toggles aren't stored yet."
- **Cost:** shares `AlikeFor`'s mechanism, so small once that exists.

#### `because:` on `IsSentBy`

```csharp
// EmailConfirmCommand
.IsSentBy(Audience.Anyone, because: "the token says whose address it is, and the link may be opened on a device that isn't signed in")
```

- **Checks:** nothing beyond `IsSentBy`. It is the one place for a reason, and it is reviewed with the line it explains.
- **Replaces:** the `// Anonymous: …` comments above `EmailConfirmCommand` and `RefreshAccessTokenCommand`.

## Every comment today, rewritten

| Request | Today's comment | Becomes |
|---|---|---|
| `OrganizationMemberDeleteCommand` | the membership is the subject… | `[Noun("membership")]`, `SeenAs<…>()`, `Refuses<LastAdmin>(when:)` |
| `OrganizationCreateCommand` | With the caller as its admin. | `AndLeaves<OrganizationUser>(…)` |
| `OrganizationUserCreateCommand` | A new user, inactive and with a pending membership… | Inactive: already an entity promise of `ApplicationUser`. Pending: `AndLeaves<OrganizationUser>(…)` |
| `SoloUserCreateCommand` | An active user, who is also the admin of an organization of their own | `AndLeaves<OrganizationUser>(…)` (the organization comes with the membership) |
| `UserActivateCommand` | Their pending memberships… are activated too. | `AndLeavesEvery<OrganizationUser>(…)` |
| `ToggleUserFeatureCommand` | Not by the user themself… | `NotEnough(Audience.Itself, because: …)` |
| `UserDeleteCommand` | not even a system admin may delete someone else's | `NotEnough(Audience.SystemAdmins, because: …)` |
| `SoloUserUpdateCommand` | not even a system admin may change someone else's | `NotEnough(Audience.SystemAdmins, because: …)` |
| `PasswordForgotCommand`, `EmailConfirmResendCommand` | The same answer whether or not anyone has the address… | `Answers().AlikeFor(…)` |
| `PermissionUpdateCommand` | The permission type toggles aren't stored yet. | `Ignores(…)` |
| `EmailConfirmCommand`, `RefreshAccessTokenCommand` | Anonymous: … | `IsSentBy(Audience.Anyone, because: …)` |
| `LoginWithProviderCommand` | Not supported when the provider isn't configured… | Deleted. Which error means what is for clients, so it goes in `<remarks>` if it isn't there already. |
| `TodoCreateCommand`, `RoleCreateCommand` | In the organization the… token is for. | Deleted: the factory lambda already says it |
| `UserGetPermissionsQuery` | An inactive user… is answered as one that doesn't exist. | `ReadsOnlyIf(user => user.IsActive).OtherwiseGets<UserErrors.NotFound>()` |

## Guards that keep comments from coming back

1. **`PromisesAccountForErrorsTests`.** For each request, every error in its handler's `Outcome<…>` must be:
   - named in a statement (`OthersGet`, `SentAgainGets`, `Refuses…`, `OtherwiseGets`);
   - implied by one (`RequestErrors.Unauthenticated`, or `Forbidden` when `IsSentBy` is narrower than `SeenBy`);
   - returned by the entity method that `Decides` or `ReadsIf` calls, read from its `Errors<…>` return type;
   - or one every request can return (`RequestErrors.Invalid`, `PreconditionFailed`, `PersistenceErrors.*`).

   This design expected it to fail once, on `LastAdmin`. It found nineteen more: see [What was built differently](#what-was-built-differently).
2. **An analyzer: no comments inside or right above `Promises`** (the next free ID, `ELG029`). Its message: "State it: a statement, or a `because:` on one. If no statement fits, the vocabulary is missing one." It flags `//` comments only; the request's `///` client docs are fine.
3. **Normalized printing.** The printed condition text has its whitespace collapsed and the lambda's parameter list removed, so reformatting code never changes `promises.txt`. Renaming a member does change it, and should.

## What writing this found

- **An admin can toggle their own features.** [`Subjects.Users`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/PromiseChecking/Subjects.cs) generates Ada as the subject, Ada is one of the callers, and Ada is an admin of Acme. So the checker already predicts, and the tests confirm, that Ada may toggle Ada's features. The comment "Not by the user themself" is only true for someone who isn't an admin. This isn't a security problem: an admin can switch on the organization's feature anyway. But it is exactly the kind of drift comments cause, and it is why the report's `NeverBy` became `NotEnough` here.
- **The last-admin rule is easy to cover.** The comment says the generated memberships "leave an admin behind", which suggests the world is the problem. It isn't: every organization in the world has one admin, and only `Subjects.Memberships` adds a second one, on purpose. The rule needs one more generated kind, not a new world.
- **Removing a member also removes their roles, and nothing checks it.** [`OrganizationMemberDeleteCommandHandler`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs) deletes the member's roles in the organization. The promise says only "deletes the membership", and the checker checks "changes nothing" only for refused requests and reads. The "changes only what it names" default in [Every statement a request can make](#every-statement-a-request-can-make) would catch this.
- **Four requests print the same effect line.** The permission requests can't be told apart in `promises.txt`, because "answers as the permission decides" says nothing about which method runs. Printing the call fixes that, at no cost.

## Plan

Each step is one change that can be merged and reviewed on its own. Under ADR 0010, a person approves every `promises.txt` change.

| Step | Changes | `promises.txt` | Size |
|---|---|---|---|
| 1. Renames and `[Noun]` | `RequestPromises.cs`, every `Promises` method (a mechanical edit), and `Describe` | wording only; the meaning of every line stays the same | small |
| 2. Printed conditions | `[CallerArgumentExpression]` on `Decides`, `ReadsOnlyIf` and `Leaves`; normalization | wording only | small |
| 3. `SeenAs`, `NotEnough`, `because:` | builder, declaration checks, and the "reached" check | new lines | small |
| 4. `Refuses(when:)` and `saved` | builder, `PredictAsync`, one generated membership, `OtherActiveAdminsOf` shared with the handler | one new line | medium |
| 5. `AndLeaves`, `AndLeavesEvery`, `caller.Administers` | builder, checker after-effect, before-snapshot | four new lines | medium |
| 6. `AlikeFor`, `Ignores` | builder, the send-twice-and-compare check | three new lines | medium |
| 7. Guards | `PromisesAccountForErrorsTests`, `ELG029`, delete the last comments | none | small |

Steps 4 to 6 may each find a request that doesn't do what its comment said. That is a finding to report and fix in the code. ADR 0010's rule applies: change the promise only if a person agrees it was wrong.

After step 7, ADR 0010 needs a short revision: the vocabulary, the five rules, and the guards.

## Open questions

- **`Leaves` keeps its `description:` string.** It is the one piece of prose that isn't a `because:`. Should it go, and print `which` and `holds` as code like `AndLeaves`? The toggle lines would be long until the conditions are named (`FeatureOverride.For(…)`).
- **Should `saved` replace `caller.Find`?** One place for reading data in promises would be clearer. `RoleCreateCommand` is the only request that uses `caller.Find`.
- **Should named conditions be the norm?** Rule 3 says to name a condition when its line reads badly. A stricter version, where an analyzer allows only member access inside `when:`, `which:` and `holds:`, would make every line read as English, but would force a name for every one-off condition.
- **Does `AlikeFor` need the email sent?** Today it compares the HTTP answer only. Whether a known address actually gets an email is a different promise, about effects outside the database.

## Not in scope

- Timing: `AlikeFor` doesn't check that known and unknown addresses take the same time to answer.
- Races between two *different* requests, such as two admins removing each other at once. ADR 0010 already lists this gap; the TLA+ model in `docs/specs/` covers the last-admin case.
- The entity promises (`IHasPromises`). They already read as sentences.
