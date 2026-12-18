# Critique of this repo, 18 December 2026

**Verdict:** the engineering discipline is far above a normal template, but it's aimed at the wrong things. The build fails when a comment sits above a `Promises` method, yet a person removed from an organization can still write into it. Fix the four security and correctness bugs first, then cut the machinery.

**How this was checked:** I read the auth, tenancy, persistence, caching, idempotency, CI, Docker and template code, and skimmed or skipped the generator internals, the feature-management internals and most tests. The full suite passed: 1,091 passed, 6 real-database tests skipped (no database configured). Findings marked **reproduced** were confirmed over HTTP with a temporary test, since deleted. The rest come from reading the code.

## Bugs to fix first

### 1. A removed member can still write to the organization (reproduced)

[`TodoCreateCommandHandler`](../../apps/api/src/VerticalSlice.Api/Features.Todos/Commands/TodoCreateCommand.cs#L31) takes the organization from the token's claim and never checks membership. After removal, the old access token still creates todos that the organization's admin then sees, until it expires (15 minutes in `.env.example`).

- The remove-member endpoint's own documentation says they "lose access to it at once, even with an access token issued before". Test R3 only checks reads.
- The tenant filter covers reads only. Its remarks say writes are safe because handlers load through a filtered query first, but a create loads nothing.
- This is the slice people are told to copy, so every new feature inherits the hole.

**Fix:** enforce it centrally. On save, refuse an added `IOrganizationOwned` row whose organization the caller isn't an active member of.

### 2. Account takeover through provider sign-in (reproduced)

1. An attacker registers, then changes their email to the victim's. [`Update`](../../apps/api/src/VerticalSlice.Api/Features.UserManagement/Entities/ApplicationUser.cs#L107) needs no password or confirmation, and leaves `IsEmailVerified` as it was.
2. The victim signs in with Google. [`FindOrCreateAccountAsync`](../../apps/api/src/VerticalSlice.Api/Features.Auth/Commands/LoginWithProviderCommand.cs#L128) matches on email alone and signs them in to the attacker's account.
3. The attacker's password still works, so both now share the account.

Registering directly with the victim's email works too. In the other direction, [`OAuthUserInfo`](../../apps/api/src/VerticalSlice.Api/Features.Auth/Services/Models/OAuthUserInfo.cs#L12) carries `EmailVerified`, but nothing reads it: the reproduction signed in with `verified_email: false`. The provider's user ID is never stored, so accounts can't be linked properly.

**Fix:** store (provider, provider user ID) and sign in by that. Link by email only when both sides are verified. Keep a new email pending until it's confirmed, and tie confirmation tokens to the address they were sent to.

### 3. Deleting an account doesn't end access (reproduced)

[`UserDeleteCommandHandler`](../../apps/api/src/VerticalSlice.Api/Features.UserManagement/Commands/UserDeleteCommand.cs#L36) leaves memberships alone, and the tenant filter checks membership but not the user. A deleted user's token still creates and reads todos. It also skips the last-admin rule, so deleting your account can leave an organization with no admin, the case the TLA+ model exists to prevent.

### 4. The second deletion of an email fails

Deletion renames the email to `<email>+deleted`, and `NormalizedEmail` is unique across deleted rows. Register, delete, register again, delete again: the second delete hits the unique index and returns an error. The in-memory test database enforces no unique indexes, so the suite can't see it.

**Fix:** use a unique suffix, such as the user's ID.

### 5. Smaller bugs

- **Case-sensitive provider lookup.** Provider sign-in compares `Email`, not `NormalizedEmail`. On PostgreSQL and SQLite, a provider returning `Ann@x.com` for `ann@x.com` finds no account, tries to create one and hits the unique index, every time. The comment saying a retry signs in is wrong here.
- **Provider users have no organization.** The README says every new user gets one. They don't, so their first todo points at an organization that doesn't exist.
- **Several organizations, one chosen arbitrarily.** [`ActiveOrganizationOfAsync`](../../apps/api/src/VerticalSlice.Api/Features.Auth/Services/TokenGenerator.cs#L45) takes the first with no ordering, and no endpoint switches. A member of two can't choose where a todo goes.

## It isn't ready to deploy

- **One server only.** Cache versions, the distributed cache, idempotency keys and sign-in lockouts are all in memory. Redis runs in Compose but nothing uses it. The README admits this; the feature list doesn't.
- **Cursors break.** Data protection keys aren't persisted, so in a container, page cursors stop working after a restart or on another server.
- **Rate limits behind a proxy.** Nothing reads forwarded headers, so everyone behind a load balancer can share one anonymous limit of 20 requests per 10 seconds.
- **Events can vanish.** [`EmitEventPublisher`](../../packages/dotnet/VerticalSlice.Generator/PipelinesEmitter.cs#L303) runs handlers in an untracked `Task.Run`. A crash or deploy loses confirmation emails. ADR 0007 designs the fix; it isn't built.
- **The Docker build looks broken in this repo.** `Directory.Build.props` imports `Database.props`, which the [Dockerfile](../../apps/api/docker/Dockerfile#L8) doesn't copy. Generated apps drop that import. I didn't run the build.
- **The Pulumi stack is fiction.** It has a literal `/subscriptions/...` plan ID, uses `admin` as the SQL login (Azure reserves it), and calls `ctx.Config()`, which I don't believe the Go SDK has. Delete it.

## The template itself is never tested

The product is `dotnet new vertical-slice`, and no CI job runs it. Three databases, `#if` blocks inside YAML, commented-out alternatives and string replacement make generation the likeliest thing to break. CI tests the source repo, which differs from what users get.

`Database.props` is also missing from the [API workflow's path filter](../../.github/workflows/api.yml#L8), so changing the database switch alone triggers no CI.

**Fix:** one job per database that generates an app under another name, builds it and runs its tests.

## Too much machinery for the product

| Part | Lines of C# |
|---|---|
| Features, handwritten (49 operations) | about 10,000 |
| App plumbing in `Common/`, without migrations | about 4,100 |
| Kernel, generator and endpoint writer | about 10,700 |
| Tests | about 20,500 |

There are also about 125,000 words of Markdown.

- **You own a framework.** It replaces MediatR, FluentValidation, a mapper, an ID library and endpoint mapping, and adds about 40 diagnostics. [ADR 0006](../adr/0006-owned-generator.md) is honest about the cost, but all 112 commits have one author. Every team that adopts this inherits a compiler project with one expert.
- **The endpoint writer exists for one IDE window.** About 1,900 lines, a pre-compile step and committed generated files, largely because Rider's Endpoints window can't read generator output.
- **The caching system serves one query.** `GetUserFeaturesQuery` is the only request with a cache key builder, for data drawn from flags already held in memory.
- **Permissions do nothing.** You can create, patch and list them, but no request is authorized by one. `PaywallSettings`, `AbTestSettings` and the OAuth refresh token table are leftovers that ship in every app's first migration. A permission system that doesn't enforce is worse than none, because people will trust it.

## The errors model costs more than it says

- **Boilerplate.** Completing a todo is one line of logic in a 61-line file. Most writes list the same four persistence errors.
- **The contract overstates.** `TodoCompleteCommand` declares `Duplicate` and `ReferenceMissing`, which it can't produce, and clients see them documented. The backlog admits it.
- **"Never thrown" isn't true.** Reads such as [`FirstOrErrorAsync`](../../apps/api/src/VerticalSlice.Api/Common/Persistence/PersistenceOutcomeExtensions.cs#L33) don't catch database failures, and the tenant filter throws by design. That's reasonable. The absolute rule in `AGENTS.md` isn't.

**Fix:** group the four persistence errors into one declared type, and reserve named errors for what a client can act on.

## The promises have gaps where nobody stated a rule

- **`Decides` checks the wiring, not the rule.** `TodoCompleteCommand` predicts its result by running `todo.Complete(...)`, the method its handler calls. That catches a handler that skips the call, doesn't save, or lets the wrong person in, but not a bug inside the method. The entity's own promises cover that, only as far as someone wrote them.
- **Some entity promises are thin.** [`Todo`](../../apps/api/src/VerticalSlice.Api/Features.Todos/Entities/Todo.Promises.cs#L7) states what completing does, so a broken `Complete` fails. For editing it only states that completion doesn't change, so an `Update` that ignored the new title would keep every promise (an ordinary test may still catch it). The user promises cover active and admin status after a profile change, but not email verification, which is finding 2.
- **The five generated callers are all in good standing** (or not signed in). None is a removed member or a deleted user with a live token, which is why findings 1 and 3 were missed.
- **Setup skips the real path.** The test that a deleted account can't return through a provider sets `IsDeleted` directly. The real endpoint also renames the email, so the real flow creates a second account, which the test's name says can't happen.
- **The default database enforces no constraints.** SQLite needs no server, so it could be the default and catch finding 4's kind of bug.

A TLA+ model, property-based tests and 1,091 passing tests missed four ordinary bugs. The missing piece is a short list of abuse cases: the removed member, the deleted user, the unverified email, the second time.

## The documentation is too much to use

The README is 314 dense lines covering the contract, the recipe, CI, Postman and load tests. Its table cells hold whole paragraphs of `ELG` codes. Adding a feature means learning promises, outcomes, feature keys, snapshots, operation IDs and several generated files. Only `docs/research` is left out of generated apps, so your issue backlog and TLA+ specs go to every user.

## What's good

- Refresh token rotation, with reuse ending the session.
- Sign-in that hides which accounts exist, in both its answer and its timing.
- Named tenant filters that fail loudly with no signed-in user.
- A committed OpenAPI contract with drift checks.
- A last-admin rule that handles concurrent removals.
- ADRs that state their costs.

## What I'd do, in order

1. Fix findings 1 to 4, each with a test that goes through the real endpoints.
2. Add the CI job that generates and tests an app per database, and make SQLite the default test database.
3. Enforce permissions or delete them, along with the paywall, A/B test, OAuth token and Pulumi leftovers.
4. Either wire up Redis, persisted keys, forwarded headers and the outbox, or say "single server" at the top of the README.
5. Freeze the framework: no new diagnostics or promise features until the above is done. Then consider dropping the endpoint writer.
6. Cut the README to a one-page quick start with links.
