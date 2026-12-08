# 0005: Declared feature flags, evaluated from an in-memory snapshot

**Status:** accepted. Stages 1–3 are implemented; stages 4–6 are open. Where the code differs from this text, see [Implementation notes](#implementation-notes).

## Context

Every routed request is a feature flag today. The generator's `FeatureManifestEmitter` gives each one a key built from its namespace and class name (`Features.{Area}.{Name}`), startup writes a `Feature` row per key, and `FeatureGateFilter` checks it on 38 endpoints. `FeatureEvaluator` answers each check with up to two EF queries, caches the boolean per (feature, organization, user) in `IMemoryCache` for two minutes, and clears those answers by changing a version string it keeps in `IDistributedCache`.

That design has these problems, all present in the code today (see `docs/research/feature-flags/report.md` for the survey behind them):

1. **The control plane is gated.** Login, provider login, token refresh, logout and the two toggle commands each have a flag. Only `FeatureKillSwitchCommand` is exempt (`IUngatedRequest`). A kill switch on login locks everyone out once their 15-minute token expires, because refresh is gated too. An organization admin who turns off `ToggleOrganizationFeature` for their own organization can't turn it back on.
2. **Renaming a class can re-enable a disabled feature.** The key comes from the class name. A rename makes a new key, startup creates its row with `enabledByDefault: true`, and the admin's "off" stays on the old row, which nothing reads. No diagnostic catches duplicate keys.
3. **An outage takes down every gated endpoint.** The evaluator's queries throw when the database is unreachable, so every gated request is a 500 once the two-minute answers expire.
4. **Answers are cached at the wrong level.** Entries multiply by features × organizations × users, every miss pays two round trips, simultaneous misses all hit the database, and `AddDistributedMemoryCache` is in-process, so a change made on one server reaches the others only when their answers expire.
5. **The override model is muddled.** `SetupOrganizationAdminFeatureOverridesEventHandler` writes an `Organization`-scoped override for every enabled feature for each new organization, with the admin's `UserId` also set. The evaluator treats it as organization-wide; `GetUserFeaturesQuery` lists it as the admin's own. Within a scope, overrides apply in storage order. `RolloutPercentage` is stored and never read.
6. **Two invalidation mechanisms.** Every toggle calls `IFeatureEvaluator.InvalidateAsync()` and also publishes an `Invalidate*CacheEvent` for `ICacheVersionStore`. They update different stores.

## Decision

Flags are declared, few and stable. Each server holds the whole flag configuration in memory as one immutable snapshot, evaluates every check against it with no I/O, and reloads it when a version row in the database changes.

```
 write path                                         read path (every gated request)
 ──────────                                         ───────────────────────────────
 Toggle / kill-switch handler                       FeatureGateFilter<TRequest>
   │  changes Feature / FeatureOverride               │  key = generated constant (compile time)
   ▼                                                  ▼
 ApplicationDbContext.SaveChanges                   IFeatureSnapshot.Current   ← volatile reference, no I/O
   │  same transaction: FeatureConfigVersion += 1     │
   ▼                                                  ▼
 commit ──► signal local loader (reload now)        FeatureRules.Decide(key, caller, now)
                                                      │  → FeatureDecision(Enabled, Reason)
 FeatureSnapshotLoader (BackgroundService)            ▼
   • startup: load, bounded wait                    pass │ 403 feature.disabled (unchanged for now)
   • every 5 s ± jitter: read version row
   • changed → load all rows → build → swap
   • failure → keep the last snapshot, log, report unhealthy
```

### 1. Flags are opt-in and keyed explicitly

- A request is gated only when it carries `[FeatureFlag(key, ...)]` (a renamed, extended `[FeatureMetadata]`). The key is a required string literal. It never derives from a namespace or class name, so renaming code never changes it.
- The attribute also declares the flag's **default**, used before the first snapshot has loaded and for a key with no row, and its **kind**: `Release` (temporary, off by default) or `Operational` (a long-lived kill switch, on by default). An owner and an expiry date are optional for now; stage 5 makes the expiry required for `Release`.
- The generator emits one `const string` per key and gates exactly the requests that declare one. The manifest becomes the inventory of declared flags.
- New build diagnostics: two requests declaring the same key (error, unless they share it on purpose through the same constant); a flag on a request marked `IControlPlaneRequest` (error); an invalid key format (error).
- `IControlPlaneRequest` (in the kernel) marks requests that must work whatever the flag state: login, provider login, refresh, logout and every feature-management command. It replaces `IUngatedRequest`. With opt-in gating, these are ungated simply because they declare no flag; the marker turns any later attempt to gate them into a build error.

### 2. One snapshot per server, swapped atomically

- `FeatureSnapshot` is an immutable record: the configuration version, and per key the kill switch, the stored default, the system override and frozen dictionaries of organization and user overrides with their time windows. Built once per load, never mutated.
- `IFeatureSnapshot` (singleton) exposes `Current` through a `volatile` reference. A reload builds a new snapshot and swaps the reference, so a request always sees one consistent configuration.
- `FeatureRules.Decide(FeatureSnapshot, string key, OrganizationId?, ApplicationUserId?, DateTime now)` is a pure, synchronous function returning `FeatureDecision(bool Enabled, FeatureReason Reason)`, where the reason is one of `KillSwitch`, `User`, `Organization`, `System`, `StoredDefault`, `DeclaredDefault` or `NotLoaded`. It has no dependencies, so the precedence rules are covered by table-driven unit tests.
- Precedence: kill switch, then user override, then organization override, then system override, then the feature's stored default. Time windows are `[StartsOnUtc, EndsOnUtc)` in UTC. Within one scope at most one override per (feature, target) may exist; a unique index enforces it, so storage order no longer matters.
- `IFeatureEvaluator` and `FeatureEvaluator`, with its `IMemoryCache` answers, `HeldVersion` and `InvalidateAsync`, are deleted. `FeatureGateFilter` calls `Decide` synchronously.

### 3. A version row propagates changes

- A new single-row table, `FeatureConfigVersion(Id = 1, Version bigint)`. `ApplicationDbContext.StampChanges` already visits every changed entity; when any of them is a `Feature` or `FeatureOverride` (marked `IFeatureConfiguration`), it increments the version row in the **same** `SaveChanges`. A change and its version bump commit together or not at all.
- After a successful save that bumped the version, the context signals the local loader to reload at once, so the server that made a change sees it on the next request.
- `FeatureSnapshotLoader` polls the version row every 5 seconds plus up to 1 second of jitter, and reloads all `Feature` and `FeatureOverride` rows only when the version differs from its snapshot's. Ten servers polling one indexed row cost two queries per second in total.
- **Staleness bound:** immediate on the server that made the change; at most poll interval + jitter + load time (about 7 seconds) on the others. This is a documented guarantee, tested with two hosts on one database.
- Redis, pub/sub and a cache library aren't needed. Push can be added later for a sub-second bound, with the poll kept as the backstop, because a pub/sub message can be lost.

### 4. Failures fall back, never crash

- **Startup:** the host waits up to 10 seconds for the first load. A new readiness endpoint, `GET /health/ready`, answers 503 until the snapshot has loaded and 200 after; `GET /health` stays liveness only.
- **Not loaded yet** (cold start during a database outage): `Decide` returns the flag's declared default with reason `NotLoaded`.
- **Reload fails after a successful load:** the previous snapshot keeps serving indefinitely. The loader logs at warning level and retries on the next poll, and readiness stays 200, because an old configuration is better than none.
- Evaluation never throws and never touches the database, so no gated request can fail because of the flag store. This also brings the gate in line with the errors-as-values rule.

### 5. The override model is simplified

- New organizations no longer get seeded overrides: the feature's stored default already covers them. `SetupOrganizationAdminFeatureOverridesEventHandler` is removed.
- A data migration deletes the seeded overrides whose state equals the feature's stored default. It moves any remaining `Organization`-scoped override with a `UserId` into one organization override, with the `UserId` cleared.
- `RolloutPercentage` stays unread until stage 6 defines bucketing. Its column is kept.

### Where the code lives

The attribute, `IControlPlaneRequest` and the generator diagnostics go in `VerticalSlice.Kernel` and `VerticalSlice.Generator`, because any app with gated endpoints would want them unchanged. The snapshot, `FeatureRules`, the loader and the version row stay in `apps/api`, because they know this app's organizations, users and database.

## Client-visible contract

| Endpoint | Change in this ADR |
|---|---|
| Login, provider login, refresh, logout, the toggle and kill-switch commands | Can no longer answer 403 `feature.disabled`: they're never gated. The response drops from their OpenAPI operations. |
| Endpoints that keep a flag | Unchanged: still 403 `feature.disabled`. |
| Endpoints that lose their flag | Can no longer answer 403 `feature.disabled`. |
| `GET /health/ready` | **New**, unversioned and needing no token, like `/health`: 200 `{"status":"Healthy"}`, or 503 with a `feature.not_loaded` problem (see the implementation notes). |
| Feature queries (`/features/...`) | No schema change. They list only declared flags; archived ones (`IsDeprecated`) are omitted. |

Changing "feature off" from 403 to 404, or to 503 with `Retry-After` for an operational switch, is a breaking change for every gated endpoint. It's deliberately **not** part of this decision. It gets its own issue once the set of gated endpoints is known.

## Migration

Each stage is one issue, refined as `AGENTS.md` describes, and leaves the build green.

1. **Declare and ungate.** Add `[FeatureFlag]`, the constants, the diagnostics and `IControlPlaneRequest`; gate only declared requests. To keep the admins' stored state, each flag that stays declares its **current** derived key literally (for example `"Features.Todos.TodoCreate"`). Rows for keys no longer declared are marked `IsDeprecated` by startup, not deleted, so a key is never reused.
2. **Snapshot.** Version row and migration, the loader, `FeatureRules`, readiness; delete `FeatureEvaluator` and the `InvalidateAsync` calls.
3. **Override cleanup.** Stop seeding, add the unique index, and run the data migration.
4. **Disabled contract** (404 or 503): a separate, breaking change.
5. **Operations:** an audit table (actor, scope, old and new state), a required expiry on `Release` flags with a failing test once one passes it, and OpenTelemetry `feature_flag.key` and `feature_flag.result.reason` on the request span.
6. **Targeting:** percentage rollouts bucketed by organization with a per-flag salt, so raising the percentage never removes a member.

The `Invalidate*CacheEvent` events and `ICacheVersionStore` stay for `CachingStep` until the caching work (see the caching review) replaces them. Stage 2 removes only their use by the toggle commands where it duplicated the evaluator's invalidation.

## Verification

- `FeatureRules`: a table of (snapshot, caller, time) → (enabled, reason) cases, covering each precedence step, both time-window edges and an unknown key.
- Generator: a duplicate key, a flag on an `IControlPlaneRequest` and an invalid key each fail the build with their diagnostic; renaming a class with a declared key leaves its key unchanged.
- A gated request issues **zero** database commands, counted by an EF command interceptor.
- Two `WebApplicationFactory` hosts on one database: toggle through A, and B reflects it within the staleness bound; A reflects it on the very next request.
- Readiness answers 503 before the first load and 200 after. With the database stopped after loading, gated requests keep their previous answers.
- With every `Feature` row's kill switch on, login, refresh and every feature-management command still succeed.

## Consequences

- Most endpoints stop being switchable. A team that wants to switch one adds an attribute and a key, which is the point: each flag is a deliberate, named, owned decision.
- `FeatureEvaluator`, its version holding and its cache tests are deleted, about 200 lines. The snapshot, loader and rules are smaller, and the rules are pure.
- Memory grows with the number of overrides, not with traffic. With seeding removed, that's a handful per flag; per-user overrides need a cap before they reach tens of thousands (stage 5).
- Changes reach other servers within about 7 seconds, not instantly. A requirement for sub-second kill switches across servers would add push on top of the poll.
- One more table and one more background service to run and monitor.

## Alternatives considered

- **Keep caching answers, but in Redis with HybridCache or FusionCache.** This fixes cross-server propagation but keeps the per-answer explosion and the database on the miss path. HybridCache can't clear other servers' memory caches. FusionCache's backplane needs Redis. Both solve keeping cached answers consistent, a problem the snapshot doesn't have.
- **Microsoft.FeatureManagement over a custom definition provider.** Its rollouts hash the user, not the organization; `WithFeatureGate` answers a bare 404 that isn't documented; and it brings its own telemetry schema. We borrow its time-window and exclusion rules instead.
- **OpenFeature with flagd, or a hosted vendor.** They would replace the EF-backed admin endpoints and add infrastructure, which is too heavy as a template default. An OpenFeature provider over `FeatureRules` stays possible later without changing call sites.
- **Keep opt-out gating, with an exempt list.** It still makes every new endpoint a flag that nobody owns, and a forgotten exemption becomes a lockout. Opt-in makes "ungated" the default and the safe case.

## Open questions

Answered for stages 1–3 with the proposal's defaults; each can be revisited without changing the design.

1. **Which endpoints keep a flag?** The seven Todos endpoints, as the template's example, with their existing keys (`Features.Todos.TodoCreate`, ...) and kind `Operational`, so they stay on unless switched off. Everything else lost its flag.
2. **Precedence between an organization "off" and a user "on".** The user override wins.
3. **Staleness bound.** A 5-second poll with up to 1 second of jitter (`FeatureFlags:PollInterval`, `FeatureFlags:PollJitter`).
4. **Break-glass.** None for now.

## Implementation notes

Where stages 1–3 differ from the decision above, and why.

- **The version is a token, not a counter.** `FeatureConfigurationVersion(Id = 1, Token uniqueidentifier)`. Every save that changes a `Feature` or `FeatureOverride` writes a fresh `Guid` in the same `SaveChanges`. An increment is a read followed by a write, so two concurrent saves could both write the same number and one server could miss a change; a new token needs no read, and any token that differs from a snapshot's means reload. A database without the row (a context the tests build by hand) gets it inserted on the first such save.
- **The handler reloads, not the context.** The toggle and kill-switch handlers call `IFeatureSnapshotLoader.ReloadAsync` after their save. `ApplicationDbContext` doesn't know the loader, and `IEventPublisher` runs handlers in the background, so neither could promise the next request sees the change. A change saved anywhere else (a migration, an operator's SQL) arrives at the next poll.
- **No generated constants.** The key is a string written out by hand: since `ELG024`, a hand-written `const` in `Features.<Feature>/FeatureKeys.cs`, so each stored key is written once and a feature's keys are listed together. Nothing derives or generates it; `FeatureGateFilter<TRequest>` reads the attribute once per request type into a static field. Requests may share a key on purpose (one feature over several endpoints) provided their attributes agree on kind, group and description; `ELG022` fails the build otherwise. `ELG020` rejects a flag on an `IControlPlaneRequest`, `ELG021` a malformed key (dotted segments of letters, digits, `-` and `_`, each starting with a letter, at most 256 characters).
- **Readiness answers with a problem.** The API's contract is that every non-2xx response is a problem body, so the 503 is `FeatureErrors.NotLoaded` (`feature.not_loaded`) rather than `{"status":"Unhealthy"}`. The startup load is bounded by `FeatureFlags:StartupTimeout` (10 seconds); the server starts either way, serving declared defaults until a load succeeds.
- **One unique index, filtered on live rows.** `(FeatureId, Scope, OrganizationId, UserId)` is unique where `IsDeleted = 0`. SQL Server's default filter for a unique index on nullable columns (both set) would have checked none of the organization or user overrides. The covering lookup index is dropped: nothing reads overrides per request any more.
- **The data migration soft-deletes.** It removes only the overrides sign-up seeded (organization scope, a `UserId` set, the feature's own state, no end date), clears `UserId` on the remaining organization overrides, keeps the latest saved override per target, then moves the token on. `Down` restores the schema only.
- **The feature queries follow the model.** The organization queries list the organization's overrides, the user query the user's own, both leaving out archived features and overrides outside their window. The grouping uses the flag's group, falling back to the area in a `Features.<Area>.<Name>` key.
- **Zero database work per gated request** is checked by the gate's dependencies (the snapshot, the caller and the clock, and no `DbContext`, configuration source or loader) rather than by an EF interceptor: the gate can't query what it can't reach.
- **Tests now isolate their databases.** The API loads `.env` into the process environment, which outranks `UseSetting`, so hosts the tests meant to give their own in-memory database shared one. `CustomWebApplicationFactory.WithOwnDatabase` adds its settings after the environment.
