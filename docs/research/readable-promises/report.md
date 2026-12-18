# Promises that read as English, with no comments

**Status:** Option B was chosen and built, in December 2026: see [ADR 0010](../../adr/0010-promises.md). [option-b.md](option-b.md) expands and corrects it. This report describes the code as it was before.

## The problem

A request's promises are meant to be the one place that says who may send it and what it does ([ADR 0010](../../adr/0010-promises.md)). Fifteen of them still need a `//` comment to be understood. A comment is checked by nothing. When the code changes, the comment stays as it was and keeps telling the reader something that may no longer be true.

[`OrganizationMemberDeleteCommand`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs#L37-L42) shows all three reasons it happens:

```csharp
// The membership is the subject; its organization's members see it, as they see the member list. The last-admin
// rule (a 409) isn't stated here: the generated memberships leave an admin behind, and the example tests cover it.
public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> promises) => promises
    .About<OrganizationUser, OrganizationErrors.NotFound>(seenBy: Audience.ItsMembers | Audience.SystemAdmins)
    .Allows(Audience.ItsAdmins | Audience.SystemAdmins)
    .Deletes<OrganizationErrors.MemberNotFound>();
```

1. **The words don't match.** The entity is `OrganizationUser`, but everyone calls it a membership. `Allows` prints as "sent by". `Deletes<MemberNotFound>` prints as "once deleted, gets…". A reader has to translate between the code and [`promises.txt`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Features/Contract/promises.txt).
2. **The reason isn't stated.** "As they see the member list" is a rule linking two requests, but only the comment says so.
3. **One behaviour can't be stated at all.** The last-admin 409 has no verb in the vocabulary, so it was left out and the comment explains why.

The English already exists: [`RequestPromises.Describe`](../../../apps/api/src/VerticalSlice.Api/Common/Promises/RequestPromises.cs#L225-L247) turns every promise into a sentence. The goal is code that reads like that sentence, plus a way to state everything the comments now say.

## What the fifteen comments say

Before picking a design, here is what the comments are doing. Each kind needs a different fix.

| Kind | Requests | What it means | Fix |
|---|---|---|---|
| **Claims something that isn't checked** | `OrganizationMemberDeleteCommand` (last admin), `OrganizationCreateCommand` ("with the caller as its admin"), `OrganizationUserCreateCommand` ("pending membership"), `SoloUserCreateCommand` ("admin of an organization of their own"), `UserActivateCommand` ("their pending memberships are activated too") | The behaviour is real, the promise doesn't cover it, so nothing fails if it breaks | Add a statement the checker verifies |
| **Explains who is left out, and why** | `ToggleUserFeatureCommand` (not the user themself), `UserDeleteCommand` and `SoloUserUpdateCommand` (not even a system admin), `EmailConfirmCommand` and `RefreshAccessTokenCommand` (anonymous) | A security decision: someone is shut out on purpose | Say who is shut out in the code, and check it |
| **A security property** | `PasswordForgotCommand`, `EmailConfirmResendCommand` ("same answer whether or not anyone has the address") | A property the API must keep | Add a statement the checker verifies |
| **Repeats the code** | `RoleCreateCommand`, `TodoCreateCommand` (which organization), `UserGetPermissionsQuery` (inactive is a 404) | The lambda already says it | Delete the comment, or name the lambda |
| **A known gap** | `PermissionUpdateCommand` ("toggles aren't stored yet") | A known limitation | Make it a statement that fails once the gap is closed, so it gets removed |
| **Explains the errors** | `LoginWithProviderCommand` (which error, when) | Which error answers which case | A refusal that says when |

Five comments claim behaviour that nothing checks. That is the main risk, more than readability. For example, if `UserActivateCommand` stopped activating memberships, no test would fail and the comment would still say it does.

## The options

Each option is shown on the same three requests:

- **Remove a member:** naming, a rule linking two requests, an unstated rule.
- **Toggle a user's feature:** someone shut out on purpose.
- **Forgot password:** a security property.

### Option A: rename only

Same structure. Method names become the words `promises.txt` prints, and an entity says what it's called.

```csharp
[Noun("membership")]
public sealed partial class OrganizationUser { … }

public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> it) => it
    .IsAbout<OrganizationUser, OrganizationErrors.NotFound>(seenBy: Audience.ItsMembers | Audience.SystemAdmins)
    .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
    .Deletes().SentAgainGets<OrganizationErrors.MemberNotFound>();
```

```
about a membership, seen by members of its organization and system admins; anyone else gets organization.not_found
sent by admins of its organization or system admins
deletes the membership; sent again, gets organization.member_not_found
```

Toggle and forgot password change only in the renames, so their comments stay.

- **Good:** cheap and mechanical. Nothing about what's checked changes, so `promises.txt` changes only in wording.
- **Bad:** removes one comment of the fifteen. The five unchecked claims stay unchecked.

### Option B: a sentence for every statement, each one checked (recommended)

Option A's words, plus enough verbs to state what the comments say. Each new verb is checked by `RequestPromisesTests` like the existing ones, so a statement that stops being true fails a test.

```csharp
public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> it) => it
    .IsAbout<OrganizationUser>()
        .SeenAs<OrganizationMemberGetListQuery>()
        .OthersGet<OrganizationErrors.NotFound>()
    .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
    .Deletes()
        .SentAgainGets<OrganizationErrors.MemberNotFound>()
        .Refuses<OrganizationErrors.LastAdmin>(when: membership => membership.IsLastActiveAdmin);
```

```
about a membership, seen as the member list is (members of its organization and system admins); anyone else gets organization.not_found
sent by admins of its organization or system admins
deletes the membership; sent again, gets organization.member_not_found
refuses with organization.last_admin when the membership is its organization's last active admin
```

`SeenAs<OrganizationMemberGetListQuery>()` copies that request's audience, and the printed line shows both the link and the result. If someone narrows who can see the member list, this request changes with it, and the reviewer sees the change in both lines.

`IsLastActiveAdmin` doesn't exist yet. The checker also has to generate organizations that have only one admin; today it never does, which is why the rule was left out.

```csharp
public static void Promises(RequestPromises<ToggleUserFeatureCommand> it) => it
    .IsAbout<ApplicationUser>()
        .SeenBy(Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins)
        .OthersGet<UserErrors.NotFound>()
    .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
    .NeverBy(Audience.Itself, because: "they could switch on what their organization has off")
    .Leaves<FeatureOverride>(…);
```

```
never sent by that user, even an admin, because they could switch on what their organization has off
```

`NeverBy` would say on purpose what is now only true by omission: adding `Itself` to `IsSentBy` later would contradict a statement instead of quietly widening access. (This section first claimed it would also refuse an admin acting on themself. The checker shows an admin may toggle their own features, so [option-b.md](option-b.md#notenoughaudience-because-being-in-an-audience-isnt-enough-to-send-it) calls it `NotEnough` and keeps only the guarantee that holds.)

`because:` is still prose. Unlike a comment, though, it belongs to a statement and prints on that statement's line, so it is reviewed with that line and removed with it.

```csharp
public static void Promises(RequestPromises<PasswordForgotCommand> it) => it
    .IsSentBy(Audience.Anyone)
    .AnswersAlikeWhetherOrNot(request => request.EmailAddressRequest.Email, "an account has the address");
```

```
answers the same whether or not an account has the address
```

The checker sends the request once with a saved user's address and once with an unknown one, and compares the status, headers and body. This is today's comment, checked.

**What this does to the other comments:**

| Comment | Becomes |
|---|---|
| "With the caller as its admin" | `.Creates(…).AndLeaves<OrganizationUser>(m => m.UserId == caller.Id && m.IsAdmin)` |
| "Their pending memberships … are activated too" | `.Decides(…).AndLeaves<OrganizationUser>(…)`, the same verb |
| "Not even a system admin may delete someone else's" | `.NeverBy(Audience.SystemAdmins, because: "an account is its owner's to close")` |
| "The permission type toggles aren't stored yet" | `.DoesNotYetStore(request => request.….Types)`. It fails once they are stored, so whoever fixes it also deletes the line. |
| "Not supported when the provider isn't configured; otherwise…" | `.Refuses<ProviderNotSupported>(when: "the provider isn't configured").Otherwise<ProviderRejected, ProviderUnavailable>()` |
| "In the organization the caller's access token is for" | Deleted: the factory lambda already says `caller.OrganizationId` |

- **Good:** removes every comment, and five behaviours that only comments mention get checked. It keeps today's model (one file, fluent C#, IDE rename and go-to-definition), and matches the entity promises in [`OrganizationUser.Promises`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Entities/OrganizationUser.Promises.cs#L9-L25), which already read as sentences.
- **Bad:** each new verb is checker work (`SeenAs`, `Refuses(when:)`, `NeverBy`, `AndLeaves`, `AnswersAlikeWhetherOrNot`, `DoesNotYetStore`). The vocabulary grows, and an agent has to learn it.

### Option C: a table of callers

The checker sends every request as five callers. This option writes the answer for each one, so nobody has to work out audiences from flags.

```csharp
public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> it) => it
    .IsAbout<OrganizationUser>()
    .Answers(
        notSignedIn:        Gets.Unauthorized,
        outsider:           Gets<OrganizationErrors.NotFound>(),
        member:             Gets.Forbidden,
        admin:              Does.Delete,
        systemAdmin:        Does.Delete,
        itsLastActiveAdmin: Gets<OrganizationErrors.LastAdmin>());
```

```
OrganizationMemberDeleteCommand
  not signed in          401
  outsider               404 organization.not_found
  member                 403
  admin                  deletes the membership
  system admin           deletes the membership
  its last active admin  409 organization.last_admin
```

- **Good:** the easiest to read. A security reviewer sees every caller's answer without knowing what `ItsMembers` means. It also matches how the checker works.
- **Bad:** it repeats itself (every request lists five callers). A new kind of caller means editing every request. It can't say why someone is shut out, and it can't express the security property in forgot password. The table also makes `promises.txt` about twice as long.

As a printout, this table could be worth having even with Option B, e.g. as a PR comment, without making it the way promises are written.

### Option D: English first, bound to code

Each request gets a `.promises` file in restricted English, which the build parses and binds to code by name.

```text
# OrganizationMemberDeleteCommand.promises
about a membership (OrganizationUser), seen as OrganizationMemberGetListQuery
  anyone else gets organization.not_found
sent by admins of its organization, or system admins
deletes it
  sent again, gets organization.member_not_found
  refuses with organization.last_admin when OrganizationUser.IsLastActiveAdmin
```

- **Good:** nothing is written twice, because `promises.txt` is just these files together. A non-developer can read and review them.
- **Bad:** a new file per request, which undoes the streamlining we wanted (fewer files, fewer conflicts). Names bound as strings break on rename unless an analyzer checks them. Lambdas (`Decides`, `Creates`) still need code, so the promise lives in two places. It also means writing a parser and a grammar to maintain.

### Option E: attributes on the request

Statements as attributes, next to `[Authorize]` and the route.

```csharp
[Authorize]
[DeleteCommand(Routes.Organizations.Member)]
[About<OrganizationUser>(SeenAs = typeof(OrganizationMemberGetListQuery), OthersGet = typeof(OrganizationErrors.NotFound))]
[SentBy(Audience.ItsAdmins | Audience.SystemAdmins)]
[Deletes(SentAgainGets = typeof(OrganizationErrors.MemberNotFound))]
public sealed record OrganizationMemberDeleteCommand(…)
```

- **Good:** everything about the endpoint sits in one block of attributes, and it fits the generator's style.
- **Bad:** attributes can't hold lambdas, so `Decides`, `Creates`, `Leaves` and `Refuses(when:)` need a second mechanism anyway. Long attribute lines read worse than a fluent chain. It is also tempting to derive `SentBy` from `[Authorize]` and `ISystemAdminRequest`. That would defeat the point: a promise is a second, independent statement that the implementation is checked against.

## Comparison

| | A: rename | B: checked sentences | C: caller table | D: English file | E: attributes |
|---|---|---|---|---|---|
| Comments removed (of 15) | 1 | 15 | ~4 | ~13 | ~4 |
| Unchecked claims that become checked (of 5) | 0 | 5 | 1 | 5 | 1 |
| Easy for a reviewer to read | better | better | best | best | same |
| Easy for an agent to write | same | same: one chain, more verbs | worse: repetitive | worse: new grammar | worse: two mechanisms |
| Files per endpoint | same | same | same | +1 | same |
| Safe to rename in the IDE | yes | yes | yes | needs an analyzer | yes |
| Checker work | none | 6 verbs | rewrite | parser + rewrite | rewrite |
| `promises.txt` churn | wording | wording + new lines | rewrite | rewrite | wording |

## Recommendation

**B, built in three steps.** Each step can be merged on its own.

1. **Rename (Option A).** `IsAbout`, `SeenBy`, `OthersGet`, `IsSentBy`, `SentAgainGets`, and `[Noun]` on entities. `promises.txt` changes in wording only, so a reviewer can approve it quickly.
2. **The verbs for unchecked claims.** `AndLeaves`, `Refuses(when:)` and `NeverBy`, in that order: they cover the five unchecked claims and the four "who is left out" comments. Each will probably turn up a request that doesn't do what its comment says. That is a finding, not a reason to change the promise.
3. **The rest.** `SeenAs`, `AnswersAlikeWhetherOrNot`, `DoesNotYetStore`, then delete the remaining comments.

Two rules keep comments from coming back. Each fits in the existing tests or analyzers:

- **Every error the handler can return is accounted for.** Every error in a handler's `Outcome<…>`, apart from the persistence ones every save can return, must appear in a promise. Today that would flag `LastAdmin`, instead of leaving it to a comment.
- **No comments inside or right above `Promises`.** An analyzer reports one and says "state it with a verb, or add a `because:`". A comment that can't be turned into a statement shows that the vocabulary is missing a verb; that verb is worth adding once, for everyone.

## Open questions

- **`because:` or nothing?** It is prose, but it is attached to a statement and printed with it. The alternative is to put the reason in the request's client doc comment (`<remarks>`), which clients read. `PasswordForgotCommand` already explains its reason there, so its comment is a third copy.
- **Does `NeverBy(Itself)` hold today?** If an admin can toggle their own features, the comment on `ToggleUserFeatureCommand` is already wrong. Find out with one example test before designing the verb.
- **The last-admin case needs the checker to generate organizations with one admin.** That is a change to `PromiseChecking/Subjects.cs`, not only a new verb. The TLA+ model in `docs/specs/` already covers the rule and may suggest which states to generate.
- **Should the caller table (Option C) be printed in PRs?** It would make review easier without changing how promises are written.
