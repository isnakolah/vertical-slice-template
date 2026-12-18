# Promises: Read as Checked Sentences, with No Comments

**Parent issue.** Phase 1 of 2. Phase 2, [Promises: Cover What Spans Requests](promises-beyond-requests.md), starts once this is done.

**Status:** subissues 1 to 10 are built, in one change. One outcome is only partly met: nineteen errors aren't stated yet, and [Promises: State the Errors No Generated Request Reaches](promises-unstated-errors.md) covers them.

## Problem

Fifteen request promises need a `//` comment to be understood, and nothing checks a comment. Five of those comments describe behaviour that no test covers, and one is already partly wrong: "Not by the user themself" on `ToggleUserFeatureCommand`, although an admin may toggle their own features. The promise code uses different words from the lines it prints in `promises.txt`, so reviewers have to translate. Some rules can't be stated at all, such as the last-admin 409.

Agents also pay for this. After a failing test they paste lines into one shared `promises.txt`, two agents working in parallel conflict there, and a failure doesn't say which statement is missing.

The design, its options, and the reasons for choosing it are in [docs/research/readable-promises/option-b.md](../research/readable-promises/option-b.md), with the alternatives in [report.md](../research/readable-promises/report.md).

## Endpoint impact

**No endpoint added or changed.** This changes how requests state their promises and what the promise tests check. No route, request, response, status code or OpenAPI document changes. If a stricter check finds that a handler doesn't do what its comment said, fixing that handler is a separate issue, with its own endpoint impact.

## Intended outcome

- Each `Promises` method reads as the lines it prints, and has no comment in or above it.
- Every statement is checked by the promise tests. The only prose is a `because:` attached to a statement.
- Every error a handler can return appears in a statement, or is one any request can return.
- A request that succeeds changes only what its statements name.
- An agent never pastes promise lines by hand, parallel changes don't conflict over them, and a failure says which statement to add.

## Constraints

- Under ADR 0010, a person approves every removed or changed promise line. Subissues that change only wording say so, so their review is quick.
- When a new check fails, the fix goes in the code, not the promise, unless a person agrees the promise was wrong.
- The promise tests take about two minutes today. Each subissue reports its effect on that time; any extra cost must be justified.
- Steps that change both the promises and their snapshots land together, in one change.

## Subissues

Only subissue 1 was refined into its own file. The rest were built together from [option-b.md](../research/readable-promises/option-b.md), which says [what was built differently](../research/readable-promises/option-b.md#what-was-built-differently).

| # | Subissue | Needs | `promises.txt` |
|---|---|---|---|
| 1 | **[Promises: One Snapshot per Type, Written by the Tests](promises-snapshots.md).** One reviewed snapshot per request and entity, to which the tests add new promises outside CI, instead of lines pasted into one shared file. The tests write it rather than the build, because an entity's promises are only known by running its checks. | nothing | moves; no line's meaning changes |
| 2 | **Promises: Words That Match What They Print.** `IsAbout`, `SeenBy`, `OthersGet`, `IsSentBy`, `SentAgainGets`, `RefusesUnknownInput`, `ReadsOnlyIf(…).OtherwiseGets`, and `[Noun]` on entities. | 1 (recommended) | wording only |
| 3 | **Promises: Print the Code a Condition Runs.** Conditions and `Decides` print their source text, normalized so reformatting doesn't change a line. Today four permission requests print the same line. | 2 | wording only |
| 4 | **Promises: State Who Is Shut Out, and Why.** `SeenAs`, `NotEnough`, and `because:` on `IsSentBy`. A declared exclusion can't be undone without removing its statement. | 2 | new lines |
| 5 | **Promises: Refuse When a Rule Says So.** `Refuses<TError>(when:)` with a read-only view of saved data. Covers the last-admin 409, including generating an organization's only admin. | 3 | one new line |
| 6 | **Promises: State Everything a Request Changes.** `AndLeaves`, `AndLeavesEvery`, `AndDeletesEvery`. Covers the five behaviours only comments describe today, and the roles removed with a member. | 3 | new lines |
| 7 | **Promises: A Success Changes Only What Its Statements Name.** The checker fails a success that writes anything no statement covers. | 6 | none, unless it finds something |
| 8 | **Promises: Answers That Don't Depend on a Value.** `AlikeFor` (the same answer for known and unknown addresses) and `Ignores` (permission type toggles aren't stored yet, and it fails once they are). | 3 | new lines |
| 9 | **Promises: Keep Comments From Coming Back.** Every handler error accounted for; an analyzer for comments around `Promises`; a failure that prints the statement to add; the last comments deleted. | 4, 5, 6, 8 | none |
| 10 | **Docs: Revise ADR 0010.** The vocabulary, the rules, the guards and the per-request snapshots. Update the "Add a feature" recipe in the README. | 9 | none |

**Order.** 1 first, so every later step changes snapshots and not the shared file. Then 2 and 3. After that, 4, 5, 6 and 8 are independent and can run in parallel; 7 follows 6. Then 9 and 10.

**Ready to start:** 1 and 2.

## Completion criteria

- No `Promises` method has a `//` comment in or above it, and the analyzer keeps it that way.
- Each of today's fifteen comments is replaced as [option-b.md](../research/readable-promises/option-b.md#every-comment-today-rewritten) lists, or a person has agreed to a different replacement.
- The promise tests pass, and every new check has failed at least once against a deliberately broken handler.
- Every finding about a handler (such as the admin toggling their own features, or the roles removed with a member) is reported, and either fixed or recorded as accepted.
- ADR 0010 and the README describe how promises work after this change.

## Findings

| Finding | Outcome |
|---|---|
| A system admin got a 404 when removing a member of an organization they don't belong to, although the endpoint's documentation allows it | Fixed in `OrganizationMemberDeleteCommand` |
| Removing a member also deletes their roles, and saves the organization | Stated: `AndDeletesEvery<UserRole>`, `AlsoChanges<Organization>` |
| The feature toggles and the kill switch also save the configuration version | Stated: `AlsoChanges<FeatureConfigurationVersion>` |
| Signing up also saves a role and an organization | Stated: `AndLeaves<UserRole>`, `AlsoChanges<Role>`, `AlsoChanges<Organization>` |
| An admin may toggle their own features, although the comment said "Not by the user themself" | Accepted: they can change the organization's feature anyway. `NotEnough(Audience.Itself)` states the rule as it is |
| Nineteen errors no statement covers | Open: [promises-unstated-errors](promises-unstated-errors.md) |
