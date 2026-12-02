# Caching and cross-instance invalidation options in .NET for a feature flag evaluator

Research date: 2026-11-20. Package versions were checked against the NuGet API on that date:

- `Microsoft.Extensions.Caching.Hybrid`: latest 11.0.0. Recent releases were 10.9.0, 10.10.0, 10.11.0, 10.11.1 and 11.0.0. About 46.7M total downloads.
- `ZiggyCreatures.FusionCache`: latest 2.9.0, about 54.2M total downloads. `ZiggyCreatures.FusionCache.Backplane.StackExchangeRedis` is also at 2.9.0.
- `StackExchange.Redis`: latest stable 3.4.35, published 2026-11-12. Preview builds 4.0.x-alpha are also published, the latest being 4.0.165-alpha on 2026-11-13.

Source for all of the above: `https://api.nuget.org/v3-flatcontainer/<id>/index.json` and the NuGet search API.

Context: the codebase under review caches a (feature, org, user) boolean in `IMemoryCache` for 2 minutes. It uses `AddDistributedMemoryCache`, which is in-process only, for a version key that is never bumped. An in-process `ICacheVersionStore` is bumped by `InvalidateUser`, `InvalidateOrganization` and `InvalidateSystemWide` events. Concurrent cache misses each hit the database.

## 1. HybridCache (Microsoft.Extensions.Caching.Hybrid) in .NET 9/10/11: L1+L2, stampede protection, tags, cross-node invalidation, limits, serialization

### Takeaway
HybridCache gives an L1 (`MemoryCache`) plus an optional L2 (any out-of-process `IDistributedCache`). It also gives per-instance stampede protection and logical tag invalidation. It still has **no backplane**: Microsoft's own docs say that removing an entry or tag does not affect the in-memory cache on other servers. Tag invalidations may also never reach other nodes, because each node caches a tag's invalidation timestamp permanently (dotnet/extensions#7411, open). The feature request for cross-node L1 sync (dotnet/extensions#5517) is still open on the Backlog milestone as of Nov 2026.

### Cited Findings
- **Read path:** `GetOrCreateAsync` checks the primary cache, then the secondary cache if one is configured, then calls the factory. It stores the result in both caches. "The factory method is never called if the object is found in the primary or secondary cache." — [MS Learn: HybridCache library in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Stampede protection only covers one instance:** "A `HybridCache` instance ensures that only one concurrent caller for a given key calls the factory method, and all other callers using the same instance wait for the result of that call... This coordination doesn't extend to other `HybridCache` instances, even if they use the same secondary distributed cache." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Factory cancellation:** the token passed to the factory "is canceled when all callers awaiting the shared operation have canceled." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **`RemoveAsync`:** "When an entry is removed, it is removed from both the primary and secondary caches." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Tag invalidation is logical, not physical:** "Calling `RemoveByTagAsync` doesn't remove values from either the local or distributed cache. Instead, it establishes an 'ignore anything created before this point' rule for entries associated with that tag." On a later read, if a value was created before the tag was invalidated, it "is treated as a cache miss and the factory method is called." Old values stay until they expire normally. — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Wildcard tag:** `RemoveByTagAsync("*")` invalidates all HybridCache data, including untagged data. This is also a logical operation. Glob matches such as `"foo*"` aren't supported. Tags can't be empty, whitespace or `*`. There is no hard limit on the number of tags, "but large sets of tags might negatively impact performance." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **No cross-node L1 invalidation (official):** "When invalidating cache entries by key or by tags, they're invalidated in the current server and in the secondary out-of-process storage. However, the in-memory cache in other servers isn't affected." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Relevant to this codebase:** with the default `MemoryCache` primary, HybridCache does not use the `IDistributedCache` registered by `AddDistributedMemoryCache` as its L2. "If it's the only `IDistributedCache` registered, `HybridCache` caches in-process only, and cache entries aren't shared between servers. To share cache entries between servers, register an out-of-process implementation, such as Redis." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **`AddDistributedMemoryCache` is not for production:** it "should only be used in development or testing scenarios and is **not** a viable production implementation." — [MS Learn: Caching in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/caching)
- **No L2 still means stampede protection:** without an `IDistributedCache`, HybridCache "still provides in-process caching and stampede protection." — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Limits:**
  - `MaximumPayloadBytes` defaults to 1 MB.
  - `MaximumKeyLength` defaults to 1024 characters.
  - Values over either limit are logged and not stored.
  - Expiration is set per entry with `Expiration` (L2) and `LocalCacheExpiration` (L1), either globally through `DefaultEntryOptions` or per call. `HybridCacheEntryOptions.Flags` controls per-call behavior.
  - Sources: [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid); [MS Learn: Caching in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/caching)
- **Serialization:** `string` and `byte[]` are handled internally and everything else uses `System.Text.Json` by default. Custom serializers can be registered with `AddSerializer<T, TSerializer>()` or `AddSerializerFactory<T>()`, for example protobuf. — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Object reuse:** by default every retrieval deserializes a new instance, matching `IDistributedCache` behavior. Instances are reused only if the type is `sealed` and marked `[ImmutableObject(true)]`. — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Third-party implementations are endorsed:** the docs say custom implementations of the abstract `HybridCache` class are welcome, "for example FusionCache". The library supports runtimes down to .NET Framework 4.7.2 and .NET Standard 2.0. — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **HybridCache was introduced in .NET 9.** — [MS Learn: Caching in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/caching)
- **Backplane status, dotnet/extensions#5517:** "[API Proposal]: Cache Synchronization for Hybrid Caching in Multi-Node Environments" was opened 2024-10-14. It is still **open** on milestone **Backlog** with labels `waiting-on-team` and `api-suggestion`. On 2025-02-26 HybridCache lead @mgravell wrote: "Working on the plan for this, hopefully for net10". Comments in Nov 2025 and Mar 2026 asking whether the plan was dropped have no Microsoft answer. — [GitHub dotnet/extensions#5517](https://github.com/dotnet/extensions/issues/5517)
- **Duplicate backplane proposal:** dotnet/runtime#125602 (Mar 2026) proposed an `IHybridCacheBackplane` with `PublishInvalidationAsync` and `Subscribe`, plus `.AddRedisBackplane()`. It was closed the same day as a duplicate of #5517. — [GitHub dotnet/runtime#125602](https://github.com/dotnet/runtime/issues/125602)
- **Docs bug, dotnet/extensions#5674:** "HybridCache L1 cache getting out of sync when using multiple instances" was a request to warn about this in the docs. It was closed 2025-02-27; the warning quoted above is now in the docs. Its example: instance 2 revokes a user's access and invalidates Redis plus its own L1, while instance 1 keeps serving from its stale L1. — [GitHub dotnet/extensions#5674](https://github.com/dotnet/extensions/issues/5674)
- **Tag timestamps are never refreshed, dotnet/extensions#7411 (open, Backlog, Mar 2026):**
  - `DefaultHybridCache` caches tag invalidation timestamps in `_tagInvalidationTimes`, and "Once a tag is seen, its entry is never refreshed."
  - The result: "if Instance B calls `RemoveByTagAsync("my-tag")`, Instance A will never learn about it... Even after L1 expires and Instance A re-reads from L2, the tag check always returns 'valid'."
  - "Without this fix, `RemoveByTagAsync` in a multi-instance deployment only reliably invalidates the instance that called it."
  - The proposed fix is a TTL on those cached timestamps.
  - Source: [GitHub dotnet/extensions#7411](https://github.com/dotnet/extensions/issues/7411)

### Inferences
- In a multi-instance deployment, HybridCache alone cannot deliver "toggle takes effect everywhere within N seconds". Staleness on other nodes is bounded only by `LocalCacheExpiration` for key-based removal. For tag-based removal it may be unbounded on other nodes until #7411 is fixed, because the cached tag timestamp is never re-read. To bound staleness, use short `LocalCacheExpiration` and key-based invalidation, or add a backplane (FusionCache or a hand-rolled pub/sub), or avoid relying on tags across nodes.
- HybridCache directly fixes the codebase's "concurrent misses each hit the DB" problem within one instance, even without Redis. With N instances, a cold key can still cause up to N concurrent database loads.
- The codebase's per-(feature, org, user) keys fit HybridCache tags well (`org:{id}`, `user:{id}`, `feature:{key}`, `*` for system-wide). The cross-node tag caveat above applies.

### Gaps
- I did not inspect the 11.0.0 source to confirm #7411 is still unfixed. The issue is open and was updated 2026-11-18, which suggests it is.
- I found no official Microsoft statement after Feb 2025 on whether a backplane is planned for .NET 11 or 12.
- I did not verify whether `HybridCacheOptions` exposes an L1 size limit. L1 is a `MemoryCache`; the docs don't mention `SizeLimit` for HybridCache's L1.

## 2. FusionCache: L1+L2, Redis backplane, fail-safe, soft/hard timeouts, eager refresh, tagging, HybridCache adapter, maturity

### Takeaway
FusionCache (v2.9.0, about 54M NuGet downloads, about 3.96k GitHub stars, actively maintained) is the de facto OSS answer to HybridCache's missing backplane. It provides:
- L1+L2 caching
- a Redis pub/sub backplane that evicts or refreshes other nodes' L1
- auto-recovery for missed backplane messages
- fail-safe (serving stale data when the factory fails)
- soft and hard factory timeouts
- eager refresh
- client-assisted tagging

It can be registered as the `HybridCache` implementation with `.AsHybridCache()`, so application code depends only on Microsoft's abstraction.

### Cited Findings
- **The backplane problem:** with L1+L2, an update on one node updates only that node's L1, and other nodes keep stale L1 copies. The backplane "is like a slim message bus where change notifications will be published to all other connected nodes each time something happens to a cache entry." — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Notifications carry no values:** each notification does NOT include the cache value, so large payloads don't overload the network. — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **What receiving nodes do:** a hybrid of "LAZY" and "adaptive PASSIVE". Nodes that already hold the key in L1 refresh it immediately from L2. Nodes that don't hold it do nothing and load from L2 on next access. "if cache key `"foo"` is in the L1 of only 2 nodes out of 10, only those 2 nodes will get the data from L2." — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Without a backplane:** the documented alternative is a low `MemoryCacheDuration` (for example 5s), which keeps L1 short so it re-reads L2 often. It must be lowered for `TagsDefaultEntryOptions` too. "if you can you should always use the backplane, as that is **THE** way to solve cache coherence for good." — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Backplane without L2 is possible but fragile:** with memory-only caches plus a backplane, automatic notifications cause nodes to evict each other's freshly loaded entries. "without a distributed cache we should **SKIP** backplane notifications by default", and publish manually only on real changes. The recommended topology is memory + distributed + backplane. — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Missed messages (auto-recovery):** "the backplane can lose the connection for some time and each (or some) of the nodes' local memory caches will become out of sync because of some missed backplane notifications." Auto-recovery keeps an internal queue of failed distributed-cache and backplane operations and retries them. It de-duplicates by key, resolves conflicts by timestamp against incoming notifications, and drops items whose entry would already have expired. — [FusionCache docs: AutoRecovery](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/AutoRecovery.md); [Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Backplane packages:** an in-memory backplane exists for testing. The Redis one can point at the same Redis instance used for L2; see the RedisNotes doc if multiple caches share one Redis. — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Fail-safe:**
  - `IsFailSafeEnabled` keeps expired entries around so they can be reused when the factory throws.
  - `FailSafeMaxDuration` sets the total time a value is kept. `FailSafeThrottleDuration` sets how long a stale value is reused before the source is tried again.
  - Fail-safe must be enabled when saving, not only when reading.
  - It applies to `GetOrSet`. Read-only methods use `AllowStaleOnReadOnly` instead.
  - Source: [FusionCache docs: FailSafe](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/FailSafe.md)
- **Soft/hard timeouts:**
  - `FactorySoftTimeout` applies only when a stale entry exists to fall back to.
  - `FactoryHardTimeout` applies always and throws `SyntheticTimeoutException`.
  - `AllowTimedOutFactoryBackgroundCompletion` is on by default: a timed-out factory keeps running and updates the cache when it finishes.
  - Source: [FusionCache docs: Timeouts](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Timeouts.md)
- **Eager refresh:**
  - `EagerRefreshThreshold` is a fraction of `Duration` between 0.0 and 1.0, exclusive.
  - A request arriving after the threshold, but before expiry, starts one background refresh, which is stampede-protected.
  - It is request-driven, not a timer, so only actively used entries are refreshed.
  - "Typically a good value is `0.8` or above."
  - Source: [FusionCache docs: EagerRefresh](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/EagerRefresh.md)
- **Tagging (client-assisted, passive):**
  - `RemoveByTag("tag123")` writes one internal entry (`"__fc:t:tag123"`) holding the current timestamp.
  - On read, entries with tags are checked against each tag's timestamp and treated as expired if older. Entries without tags cost nothing extra.
  - When an expiry is detected, the normal flow updates L1, L2 and, through the backplane, other nodes' L1.
  - "if we are not using a Backplane, the cache as a whole can become incoherent after a change (and that includes a `RemoveByTag(tag)` call) until the data in the cache expires."
  - Source: [FusionCache docs: Tagging](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Tagging.md)
- **HybridCache adapter:** `.AddFusionCache()...WithBackplane(new RedisBackplane(...)).AsHybridCache()`. "By simply setting up a backplane, the HybridCache adapter will now auto-magically handle multi-nodes invalidations too." Microsoft's default implementation supports only one instance and no keyed services. FusionCache adds named caches through `.AsKeyedHybridCache(...)`. The adapter's limitation is that per-call options are limited to `HybridCacheEntryOptions`, so FusionCache-specific options such as fail-safe must be set at startup. Flags are mapped, for example `DisableLocalCacheRead` becomes `SkipMemoryCacheRead`. — [FusionCache docs: Microsoft HybridCache](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/MicrosoftHybridCache.md)
- **Maintainer recommends it for the missing backplane:** in Nov 2025, FusionCache's creator (@jodydonetti) replied on the HybridCache backplane issue that the FusionCache backplane "works even when FusionCache is used as a HybridCache impl". He added that he is not from Microsoft. — [GitHub dotnet/extensions#5517](https://github.com/dotnet/extensions/issues/5517)
- **Microsoft docs link to FusionCache** as an example custom HybridCache implementation. — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Maturity:** 3,956 GitHub stars, last push 2026-11-10 (GitHub API). Version 2.9.0 with about 54.2M total downloads (NuGet search API). — [GitHub ZiggyCreatures/FusionCache](https://github.com/ZiggyCreatures/FusionCache)

### Inferences
- For a flag evaluator, FusionCache gives the full "L1 for speed, L2 as shared truth, pub/sub to evict stale L1, retry on missed messages" design with very little code. Using it through the `HybridCache` abstraction keeps a path back to Microsoft's implementation if Microsoft ships a backplane.
- Fail-safe matters for flags in particular. If the flag database is briefly unavailable, serving the last known value is usually better than failing the request or silently defaulting to `false`.
- FusionCache's download count is comparable to Microsoft's own HybridCache package (about 54M vs about 47M), so it is a mainstream dependency rather than a niche one.

### Gaps
- I did not verify FusionCache's exact wire format, or whether the Redis backplane uses sharded pub/sub on Redis Cluster.
- I found no independent production post-mortems or benchmarks in this pass. The adoption evidence is download and star counts only.

## 3. Redis pub/sub, keyspace notifications, and client-side caching (RESP3 tracking) in StackExchange.Redis

### Takeaway
Redis pub/sub is **at-most-once**: a subscriber that is disconnected or fails loses the message for good. Any pub/sub invalidation scheme therefore needs a safety net: a TTL on L1, a version or sequence check, or a full flush on reconnect. Keyspace notifications are also pub/sub-based, and on Redis Cluster they are not broadcast cluster-wide. Native server-assisted client-side caching (`CLIENT TRACKING`) is **not** in StackExchange.Redis 3.x. It is implemented only in the v4 line, currently alpha.

### Cited Findings
- **Delivery semantics:** "Redis' Pub/Sub exhibits _at-most-once_ message delivery semantics... Once the message is sent by the Redis server, there's no chance of it being sent again. If the subscriber is unable to handle the message (for example, due to an error or a network disconnect) the message is forever lost." For stronger guarantees, use Redis Streams, which are persisted and support at-least-once delivery. — [redis.io: Pub/Sub](https://redis.io/docs/latest/develop/pubsub/)
- **Ordering, scope and sharding:** subscribers receive messages in publish order. Pub/sub "has no relation to the key space", so a publish on db 10 is heard by a subscriber on db 1, and channels should be prefixed per environment. Sharded pub/sub (`SPUBLISH`/`SSUBSCRIBE`) exists since Redis 7.0 to scale pub/sub in cluster mode. — [redis.io: Pub/Sub](https://redis.io/docs/latest/develop/pubsub/)
- **StackExchange.Redis connections:** a separate pub/sub connection is still used by default under RESP3. Sharing one connection is opt-in with `SharedSubscriptionConnection`. The reason: the server applies the `pubsub` `client-output-buffer-limit` (default `32mb 8mb 60`) to any connection with a subscription, and on a shared connection a forced disconnect fails every in-flight command. — [StackExchange.Redis docs: Resp3.md](https://github.com/StackExchange/StackExchange.Redis/blob/main/docs/Resp3.md)
- **Keyspace notifications:**
  - They must be enabled on the server, for example `notify-keyspace-events AKE`. StackExchange.Redis offers a typed `KeyNotification` API, and the docs note "This could be used for example to implement a cache invalidation strategy."
  - "in Redis Cluster, keyspace notifications are **not** broadcast to all nodes - they are only received by clients connecting to the individual node where the keyspace notification originated." Clients must subscribe on every primary. StackExchange.Redis has dedicated APIs that handle this.
  - Redis 8.8 adds sub-key (hash field) notifications.
  - Source: [StackExchange.Redis docs: KeyspaceNotifications.md](https://github.com/StackExchange/StackExchange.Redis/blob/main/docs/KeyspaceNotifications.md)
- **`CLIENT TRACKING` is deferred in v3:** the StackExchange.Redis command coverage table lists `CLIENT TRACKING` as `deferred`: "Client-side caching is a connection-level feature (invalidation pushes routed by the multiplexer), not a command. Implemented in v4, where the handshake issues `CLIENT TRACKING`; not planned for v3." `CLIENT CACHING` and `CLIENT GETREDIR` are marked not-applicable because "the v4 cache owns that decision." — [StackExchange.Redis docs: CommandCoverage.md](https://github.com/StackExchange/StackExchange.Redis/blob/main/docs/CommandCoverage.md)
- **Release status:** latest stable is 3.4.35 (2026-11-12). v4 ships only as `4.0.x-alpha` (4.0.165-alpha on 2026-11-13). From 3.0, release notes are kept only on GitHub releases. — [GitHub StackExchange.Redis releases](https://github.com/StackExchange/StackExchange.Redis/releases); [ReleaseNotes.md](https://github.com/StackExchange/StackExchange.Redis/blob/main/docs/ReleaseNotes.md)
- **Server side:** client-side caching on Redis Software and Redis Cloud requires RESP3. — [redis.io: Client-side caching compatibility](https://redis.io/docs/latest/operate/rs/references/compatibility/client-side-caching/). This page was seen only as a search-result snippet, not fetched.

### Inferences
- A hand-rolled pub/sub invalidation scheme ("publish `org:42` on toggle, each node evicts matching L1 entries") is easy with StackExchange.Redis, but because delivery is at-most-once it needs extra protection:
  - Keep a bounded L1 TTL as the worst-case staleness bound.
  - On `ConnectionRestored` for the subscription, clear L1 or re-check a version key, since any messages sent during the outage are gone.
  - Optionally attach a monotonically increasing version to each message so a node can detect gaps.
- FusionCache's auto-recovery covers failed *publishes*. On the receive side, a node that was disconnected still relies on L1 TTL or eventual refresh. This is an inference from the auto-recovery docs, not an explicit statement.
- Keyspace notifications are a poor fit for this use case: they need server configuration, are cluster-node-local and are fire-and-forget. An explicit application-level publish is simpler and more targeted.
- Do not plan production work on RESP3 client-side caching in .NET before StackExchange.Redis v4 reaches GA.

### Gaps
- I found no published GA date for StackExchange.Redis v4.
- I did not check whether managed Redis offerings (Azure Managed Redis / Azure Cache for Redis, AWS ElastiCache, Valkey) enable keyspace notifications or RESP3 tracking by default.

## 4. Version-polling / "config version" pattern and equivalents (Azure App Configuration sentinel, Consul/etcd watches, PostgreSQL LISTEN/NOTIFY, SQL Server SqlDependency)

### Takeaway
The pull model works like this: each node checks a cheap version marker every N seconds and reloads the whole snapshot only when the marker changes. It is the standard approach in Microsoft's own configuration stack (Azure App Configuration's default refresh interval is 30s, with a "sentinel key" variant). It is self-healing: a missed poll just means the change is picked up on the next one. The cost is up to N seconds of staleness plus a steady low query rate.

The push mechanisms are:
- Consul blocking queries (long-poll)
- PostgreSQL LISTEN/NOTIFY
- SQL Server query notifications

They cut latency but add connection-management and missed-message concerns. In practice they are usually combined with a periodic poll as a backstop.

### Cited Findings
- **Azure App Configuration, monitoring all selected keys:** with `ConfigureRefresh(r => r.RegisterAll())`, "If a change is detected in any of the selected key-values, the entire configuration is reloaded." — [MS Learn: App Configuration best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)
- **Sentinel key:** `refreshOptions.Register("SentinelKey", refreshAll: true)`. "By updating the sentinel key only after all other configuration changes are completed, you ensure your application reloads configuration just once, maintaining consistency." The docs also recommend watching "a single *sentinel key*, rather than watching individual keys" to reduce request volume and throttling. — [MS Learn: App Configuration best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)
- **Refresh interval:** the default is 30 seconds. `SetRefreshInterval` specifies "the minimum time between configuration refreshes." — [MS Learn: Dynamic configuration in ASP.NET Core](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core)
- **Request-driven, non-blocking refresh:** "The configuration refresh is triggered by the incoming requests to your web app. No refresh will occur if your app is idle." The check runs only after the interval has passed. It "happens asynchronously... It will not block or slow down the incoming request that triggered the refresh." If the change check fails, "your app will continue to use the cached configuration." — [MS Learn: Dynamic configuration in ASP.NET Core](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core)
- **Consuming refreshed values:** values are exposed through `IOptionsSnapshot<T>`. "you shouldn't use the `IOptions<T>` if dynamic configuration update is desired because it doesn't read configuration data after the app has started." — [MS Learn: Dynamic configuration in ASP.NET Core](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core)
- **Snapshots:** App Configuration recommends immutable configuration snapshots for foundational config, and dynamic configuration "for emergency configuration overrides and feature flags." — [MS Learn: App Configuration best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)
- **Consul blocking queries (long-poll):**
  - The client passes `index=<X-Consul-Index>`. The server holds the request until a change happens or `wait` elapses (default 5 minutes, maximum 10 minutes, plus up to `wait/16` random jitter).
  - Caveats: "the return of a blocking request is **no guarantee** of a change". The index can go backwards (snapshot restore, deletes, upgrades), so reset to 0 when it decreases. Rate-limit the loop with a token bucket rather than a fixed sleep.
  - Source: [HashiCorp Consul: Blocking queries](https://developer.hashicorp.com/consul/api-docs/features/blocking)
- **PostgreSQL LISTEN/NOTIFY:**
  - NOTIFY delivers to each session that has "previously executed `LISTEN`" on the channel.
  - Inside a transaction, events "are not delivered until and unless the transaction is committed." Order follows commit order.
  - Identical payloads within one transaction are folded into one.
  - The payload must be shorter than 8000 bytes by default. For larger data, store it in a table "and send the key of the record."
  - The queue is 8 GB in a standard install. If it fills, "transactions calling `NOTIFY` will fail at commit". A long-running transaction on a listening session blocks queue cleanup.
  - Source: [PostgreSQL docs: NOTIFY](https://www.postgresql.org/docs/current/sql-notify.html)
- **Npgsql LISTEN/NOTIFY:** notifications arrive through the `NpgsqlConnection.Notification` event. "Npgsql only processes notification messages as part of regular (synchronous) query interaction". To receive them while idle, call `conn.Wait()` (there is a timeout overload and an async version). Keepalives are suggested. — [Npgsql docs: Waiting for notifications](https://www.npgsql.org/doc/wait.html)
- **SQL Server SqlDependency:** a `SqlDependency` is associated with a `SqlCommand` before it runs. `SqlDependency.Start` opens a listener connection. When underlying data changes, SQL Server posts a notification through Service Broker and `OnChange` fires. It requires Service Broker and query-notification permissions plus a queue and service. It is supported in `Microsoft.Data.SqlClient`. — [MS Learn: Detecting changes with SqlDependency](https://learn.microsoft.com/en-us/dotnet/framework/data/adonet/sql/detecting-changes-with-sqldependency)

### Inferences
- **For this codebase:** the cheapest robust upgrade from the current state needs no new infrastructure:
  - Store a monotonically increasing flag-config version in the database: a single row, bumped in the same transaction as every toggle.
  - Each instance polls it every few seconds, for example 5–30s, and reloads its in-memory ruleset when it changes.
  - This replaces both the never-bumped `AddDistributedMemoryCache` version key and the in-process `ICacheVersionStore`, which cannot see toggles made on other instances.
- **PostgreSQL LISTEN/NOTIFY as a push upgrade:** if the app uses PostgreSQL, run `NOTIFY flags_changed, '<version>'` in the toggle transaction. This gives near-instant push with no Redis. It needs one dedicated long-lived connection per instance, and any reconnect must be followed by a version re-poll, because NOTIFY is delivered only to sessions currently listening. The PostgreSQL docs don't state outright that disconnected sessions miss messages; that follows from the "previously executed LISTEN" semantics.
- **Making polling cheap:** per-instance cost is one tiny indexed query per interval. Ten instances polling every 5s is 2 queries per second in total.
- **SqlDependency** is generally a poor fit for modern containerized apps because of the Service Broker setup. I did not verify whether Azure SQL Database supports it; see Gaps.

### Gaps
- I did not fetch etcd watch documentation. etcd watches are revision-based streams that can resume from a revision, which is stronger than at-most-once, but that is from training knowledge and unverified in this pass.
- I did not verify Azure App Configuration's Event Grid push-refresh option or the feature-flag-specific refresh interval. Neither appeared in the fetched pages.
- I did not verify current Azure SQL Database support for SqlDependency, or the one-shot nature of query notifications (each must be re-registered after it fires). That is widely known but was not found in the fetched page.
- I did not verify whether `IDbConnection` pooling in Npgsql interferes with LISTEN. The Npgsql page is silent on dedicated connections.

## 5. Immutable snapshot pattern in .NET (volatile reference / IOptionsMonitor / IChangeToken) and memory bounding with MemoryCache SizeLimit

### Takeaway
For a ruleset like feature flags, which is small, read-heavy and changes rarely, the idiomatic .NET pattern has three parts:
- Load the *entire* ruleset into an immutable object.
- Publish it through a single reference that a background loader swaps atomically. That loader can be an `IOptionsMonitor<T>` backed by a reloadable configuration provider, or a singleton holding a reference.
- Evaluate (feature, org, user) in memory from that snapshot.

This removes per-key caching and per-key stampedes entirely. Per-user overrides that are too large to hold in full belong in a separate size-limited `MemoryCache`, because the default shared `IMemoryCache` grows without bound and must not be given a `SizeLimit`.

### Cited Findings
- **`IOptionsMonitor<T>`:** "Is registered as a singleton service". It supports "Change notifications", "Named options", "Reloadable configuration", and "Selective options invalidation (`IOptionsMonitorCache<TOptions>`)". It "retrieves current option values at any time, which is especially useful in singleton dependencies." — [MS Learn: Options pattern](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/options)
- **`IOptionsSnapshot<T>`:** scoped, "useful in scenarios where options should be recomputed on every request", and "can't be injected into a singleton service." `IOptions<T>` does not support "Reading of configuration data after the app has started." — [MS Learn: Options pattern](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/options)
- **`IOptionsMonitorCache<T>`:** `TryRemove` "invalidates options instances in the monitor so that the value is recomputed", and `Clear` recreates all named instances on demand. Options validation runs again on each reload. — [MS Learn: Options pattern](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/options)
- **Background refresh is Microsoft's own advice:** "Use a background service such as the `IHostedService` interface to update the cache. The background service can recompute the entries and assign them to the cache only after they're ready." — [MS Learn: Cache in-memory in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory). The .NET caching doc has a full `BackgroundService` example that reloads a dataset every 3 hours. — [MS Learn: Caching in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/caching)
- **Immutability:** "The cache stores references to objects, not copies. If code changes an object after reading it from the cache, every caller that reads that entry sees the change. Cache immutable objects, or copy an object before changing it." — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)
- **`IMemoryCache.GetOrCreate` has no stampede protection:** `GetOrCreate` and `GetOrCreateAsync` "aren't atomic. When several requests miss the same key at the same time, each request runs the factory, and the last value written is the one that stays in the cache... To run the factory only once per key, use `HybridCache`." — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory). This matches the codebase's current problem exactly.
- **SizeLimit semantics:**
  - "The cache size limit doesn't have a defined unit of measure... If the cache size limit is set, all entries must specify size."
  - "If the SizeLimit property isn't set, the cache grows without bound. The ASP.NET Core runtime doesn't trim the cache when system memory is low."
  - "An entry isn't cached if the sum of the cached entry sizes exceeds the value specified by `SizeLimit`."
  - A common approach is to give every entry size 1, which makes the limit a count of entries.
  - Source: [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)
- **Don't put SizeLimit on the shared cache:** "If you use a shared memory cache from dependency injection and also use `SetSize`, `Size`, and `SizeLimit` to limit the cache size, the app can fail." Create a dedicated singleton `MemoryCache` with `SizeLimit` instead. — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)
- **Compaction:** `Compact(percentage)` removes expired items first, then by priority, then LRU, then earliest absolute expiry, then earliest sliding expiry. `NeverRemove` items are never removed. — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)
- **Expiration is lazy:** "There's no timer that actively scans the cache for expired items." Cache activity triggers scans. A `CancellationChangeToken` from a `CancellationTokenSource` can evict groups of entries immediately when cancelled. — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)
- **Don't build keys from raw external input:** it can consume unpredictable amounts of memory, a denial-of-service risk. This applies to user and org IDs only if they are untrusted. — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory); [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **Server farms:** "Nonsticky sessions in a web farm require a distributed cache to avoid cache consistency problems." — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)

### Inferences
- **Snapshot design for flags:**
  - Define something like `sealed record FlagSnapshot(long Version, FrozenDictionary<string, FeatureDefinition> Features, FrozenDictionary<OrgId, ...> OrgOverrides, ...)`, held in a `volatile` field or swapped with `Interlocked.Exchange`.
  - A `BackgroundService` polls the version (section 4) or listens for a push, builds a new snapshot off the hot path, and swaps the reference.
  - Readers never lock, never hit the database and never stampede.
  - A cold start loads once at startup; it can be gated with a readiness check.
  - `IOptionsMonitor<T>` is an alternative publication channel if the loader is written as a custom `ConfigurationProvider` that calls `OnReload()`. A plain singleton with a reference swap is simpler and avoids binding overhead.
  - `FrozenDictionary` is a .NET 8+ BCL type I am citing from general knowledge, not from a fetched source.
- **Per-user overrides:**
  - If per-user overrides number in the low hundreds of thousands or fewer, they can usually live in the snapshot too.
  - If they are unbounded, keep org- and system-level rules in the snapshot and cache per-user overrides in a dedicated `MemoryCache { SizeLimit = N }`, each entry `SetSize(1)`, with a short absolute TTL.
  - Better still, use HybridCache/FusionCache with tags so per-user loads get stampede protection.
- **Caching the inputs instead of the outputs:** caching the evaluated boolean per (feature, org, user), as the codebase does today, multiplies cardinality (features × orgs × users) and makes invalidation fan-out hard. Caching the rule inputs and evaluating in memory is cheaper and makes invalidation a single snapshot swap.

### Gaps
- I did not fetch documentation on `ConfigurationProvider.OnReload` or `ChangeToken.OnChange` in this pass. Their existence is standard, but no source is cited here.
- I found no Microsoft guidance that specifically recommends the snapshot pattern for feature flags. The background-refresh advice above is generic.

## 6. Recommended approach for a small-to-medium SaaS: what to start with, when to add a backplane

### Takeaway
Most of the cited sources point to a staged path:

1. **Now, no new infrastructure:** replace per-key `IMemoryCache` and the never-bumped version keys with (a) a database-backed version counter bumped in the same transaction as each toggle, and (b) an immutable in-memory snapshot per instance, reloaded by a background poller every few seconds. Alternatively, use HybridCache with short `LocalCacheExpiration` for the stampede fix.
2. **When sub-second cross-node propagation matters, or per-user data must be shared:** add a push signal. Use PostgreSQL LISTEN/NOTIFY if already on Postgres, or Redis pub/sub. Keep the poll as a backstop because pub/sub is at-most-once.
3. **If Redis is adopted as L2 for per-key caching:** use FusionCache with its Redis backplane, exposed as `HybridCache`. Don't rely on Microsoft HybridCache's `RemoveByTagAsync` across nodes until a backplane or the #7411 fix ships.

### Cited Findings
- **Microsoft's default HybridCache leaves other nodes' L1 stale** after invalidation. — [MS Learn: HybridCache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- **No backplane yet:** the cross-node sync proposal is on the Backlog with no committed release. — [GitHub dotnet/extensions#5517](https://github.com/dotnet/extensions/issues/5517)
- **Tag invalidation may never propagate** across instances in the current implementation. — [GitHub dotnet/extensions#7411](https://github.com/dotnet/extensions/issues/7411)
- **FusionCache:** the backplane is "THE way to solve cache coherence"; low L1 duration is the fallback when no backplane is available. — [FusionCache docs: Backplane](https://github.com/ZiggyCreatures/FusionCache/blob/main/docs/Backplane.md)
- **Microsoft's own config system defaults to polling** every 30s, with a sentinel key to reduce load and keep reloads atomic. — [MS Learn: Dynamic configuration](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core); [Best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)
- **Redis pub/sub loses messages** on disconnect. — [redis.io: Pub/Sub](https://redis.io/docs/latest/develop/pubsub/)
- **`AddDistributedMemoryCache` is not a production distributed cache.** — [MS Learn: Caching in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/caching)
- **`IMemoryCache.GetOrCreate` gives no stampede protection;** HybridCache does, per instance. — [MS Learn: Cache in-memory](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/memory)

### Inferences
- **Decision rule for adding a backplane (Redis pub/sub or FusionCache):** add one when any of these holds:
  - (a) the product requirement is that flag changes, especially kill switches or access revocations, take effect on all instances in well under the poll interval;
  - (b) the per-user dataset is too large for each instance to hold, so a shared L2 is needed anyway;
  - (c) the instance count makes polling load noticeable, which is unlikely below dozens of instances at 5s intervals.
  Otherwise, a version poll plus snapshot is simpler, has fewer failure modes, and needs no new infrastructure.
- **Whatever transport is chosen,** the invariants are:
  - one monotonically increasing version that is the source of truth, bumped transactionally with the toggle;
  - each instance converges to the latest version within a bounded time, even after missing messages;
  - the hot path never blocks on the database.
- **Specific gaps in the current codebase:**
  - `ICacheVersionStore` bumps happen in-process only, so other instances never see them.
  - The `AddDistributedMemoryCache` version key is per-process and never bumped.
  - The 2-minute `IMemoryCache` TTL is therefore the *only* thing that bounds staleness on other instances.
  - `IMemoryCache.GetOrCreate` runs the database query once per concurrent miss.
- **Testing:** a verifiable acceptance test for any chosen design is to toggle on instance A and assert that instance B returns the new value within T seconds (T = poll interval + epsilon, or about 1s with push). A second test should kill B's pub/sub connection during the toggle and assert convergence within the backstop interval.

### Gaps
- I did not consult the hosted flag vendors' SDK designs (LaunchDarkly streaming with polling fallback, Unleash and Flagsmith polling intervals, OpenFeature provider caching). Other researchers are covering those areas, and they would strengthen the "industry default" claims here.
- I found no quantitative guidance (benchmarks or case studies) on poll interval vs database load for small SaaS deployments. The load estimates above are arithmetic, not sourced.
