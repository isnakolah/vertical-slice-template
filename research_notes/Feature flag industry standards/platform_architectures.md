# Server-side architecture of major feature flag platforms (LaunchDarkly, Unleash, Flagsmith, GrowthBook, Statsig, ConfigCat, flagd, Microsoft.FeatureManagement + Azure App Configuration)

Research date: 2026-11-20. Context: the target is a .NET 10 multi-tenant minimal API. Its in-house gate runs 2 DB queries per cache miss, caches booleans per (feature, org, user) for 2 minutes in IMemoryCache, and has no cross-instance invalidation. Bucketing and hash algorithms are out of scope; another researcher covers them.

Source note: vendor docs moved during 2025-2026. LaunchDarkly moved from docs.launchdarkly.com to launchdarkly.com/docs, and some Unleash URLs now return 404. All URLs below were fetched on the research date unless marked otherwise.

## Q1. Local (in-process) evaluation vs remote evaluation: who does what for server SDKs, why, and what is held in memory

### Takeaway
Every platform surveyed uses local, in-process evaluation by default for server SDKs, or offers it as the recommended mode. The SDK downloads the whole ruleset for an environment (flags, targeting rules, segments) once, keeps it in memory, and evaluates each call with no network I/O. Remote evaluation is reserved for frontend or mobile clients (privacy, untrusted devices), thin clients (flagd RPC), or Flagsmith's legacy default mode. None of them cache per-user results as the source of truth. They cache the rules and compute results on demand.

### Cited Findings
- **LaunchDarkly:** at startup the SDK fetches current flags. "By default, the SDK stores and evaluates this initial feature flag data in an in-memory cache that never expires." Updates are "sent through LaunchDarkly's streaming infrastructure directly to all connected SDKs." — [LaunchDarkly architecture](https://launchdarkly.com/docs/home/getting-started/architecture)
- **LaunchDarkly:** the default in-memory store has no expiration or TTL. The SDK updates it when LaunchDarkly sends changes. — [LaunchDarkly persistent data stores](https://launchdarkly.com/docs/sdk/concepts/data-stores)
- **LaunchDarkly:** server-side SDKs read flags from the in-memory store and evaluate them locally. In serverless use, variation calls run without waiting on network I/O. — [LaunchDarkly contributor's guide](https://launchdarkly.com/docs/sdk/concepts/contributors-guide); [LaunchDarkly serverless guide](https://launchdarkly.com/docs/guides/infrastructure/serverless) (via search-result summaries; pages not fetched in full)
- **Unleash:** "Backend SDKs perform the flag evaluation locally, meaning all user data is retained within the SDK." "SDKs cache feature flag data in memory, providing high reliability." Frontend SDKs "do not perform the flag evaluation locally". They fetch the list of enabled flags for a context from Edge or the server. — [Unleash SDKs overview](https://docs.getunleash.io/reference/sdks)
- **Unleash Enterprise Edge:** backend SDKs fetch the full flag configuration from Edge and evaluate locally. Frontend SDKs send evaluation requests to Edge, which returns results only. Targeting data (user IDs, emails, IPs) is evaluated on the Edge node and is not sent upstream. — [Unleash Edge](https://docs.getunleash.io/reference/unleash-edge)
- **Flagsmith** offers two server modes:
  - **Remote evaluation:** "A blocking network request is made every time you make a call to get an environment flags."
  - **Local evaluation:** the SDK downloads the "environment document" and evaluates locally. It "does not make any network requests to the Flagsmith API when evaluating flags for an identity." Only traits passed at runtime are used, because the document holds no trait data. Local mode requires a server-side key.
  - Source: [Flagsmith server-side SDKs](https://docs.flagsmith.com/clients/server-side)
- **GrowthBook:** the C# SDK loads a features JSON payload, for example from `https://cdn.growthbook.io/api/features/<clientKey>`, into the context. `IsOn`, `GetFeatureValue` and `EvalFeature` evaluate against that loaded payload. Remote evaluation is a separate option ("evaluates feature flags on a secure server"). — [GrowthBook C# SDK](https://docs.growthbook.io/lib/csharp)
- **GrowthBook Node:** recommends one singleton `GrowthBookClient` at startup plus `createScopedInstance(userContext)` per request. The docs say reusing the core instance across requests improves back-end performance "by up to 3x". A full JSON payload can be passed to `init`/`initSync` with no network calls, and stored in Postgres or Redis. — [GrowthBook Node SDK](https://docs.growthbook.io/lib/node)
- **Statsig .NET (server core):** initialization makes a network request. "After initialize completes, virtually all SDK operations are synchronous." The SDK "fetches updates from Statsig in the background, independent of your API calls." It uses "Statsig's high-performance Rust evaluation engine through FFI bindings." — [Statsig .NET Core SDK](https://docs.statsig.com/server-core/dotnet-core)
- **Statsig:** the SDK loads the project's rulesets (gates, configs, experiments and their targeting and allocation rules) from `/v1/download_config_specs`. — [Statsig data store](https://docs.statsig.com/server/concepts/data_store)
- **ConfigCat:** by default SDKs keep everything needed for evaluation "in memory". The .NET SDK offers snapshots for synchronous, non-blocking evaluation from the in-memory cache ("Creating a snapshot is a cheap operation"). — [ConfigCat caching](https://configcat.com/docs/advanced/caching/); [ConfigCat .NET SDK](https://configcat.com/docs/sdk-reference/dotnet/)
- **flagd** supports both models explicitly:
  - **RPC:** a standalone flagd process that clients call over HTTP or gRPC with flag key and context. Simple clients need no engine. The cost is remote-call latency.
  - **In-process:** "The engine is embedded in the client app". The provider pulls definitions over the gRPC sync protocol, which "has the benefit of no I/O overhead for flag evaluations." The cost is needing an engine implementation per language.
  - Source: [flagd architecture](https://flagd.dev/architecture/)
- **flagd provider spec** defines three resolver types:
  - RPC: "evaluates flags remotely by connecting to a flagd instance".
  - In-process: "downloads the flag set rules ... and evaluates them locally, offering low-latency performance".
  - File: offline.
  - Source: [flagd provider spec](https://flagd.dev/reference/specifications/providers/)
- **Microsoft.FeatureManagement:** "Feature state is provided by the `IConfiguration` system. Configuration providers are expected to handle any caching and dynamic updating. The feature manager asks `IConfiguration` for the latest value of a feature's state whenever it evaluates whether a feature is enabled." Evaluation therefore runs in-process against definitions already in memory. — [MS .NET feature management reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Microsoft.FeatureManagement:** definitions can come from a database or service through a custom `IFeatureDefinitionProvider` (`GetFeatureDefinitionAsync`, `GetAllFeatureDefinitionsAsync`). Register it before `AddFeatureManagement()`. — [MS reference, "Custom feature providers"](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)

### Inferences
- The industry pattern is "cache the rules, not the results". The current gate caches per-(feature, org, user) booleans, which multiplies cache entries by the number of users and orgs and still needs DB round-trips on every miss. The standard alternative is one in-memory snapshot of all flag definitions per process: global toggles, org allow-lists, user allow-lists, percentages and time windows. Every check then evaluates in microseconds with zero I/O. An `IFeatureDefinitionProvider` backed by such a snapshot fits the Microsoft library's extension point directly.
- Remote evaluation is mainly a privacy and trust boundary for untrusted clients, such as browser bundles that must not see targeting lists. A server API is a trusted environment, so it has no reason to evaluate remotely.
- Multi-tenant caveat: org and user targeting lists live inside the ruleset, so the in-memory snapshot grows with them. LaunchDarkly's answer for very large lists is "big segments" (more than 15,000 entries) stored in Redis or DynamoDB (see Q4). This is relevant if per-org overrides grow large.

### Gaps
- I found no vendor-published sizes for a typical in-memory ruleset. I did not verify whether LaunchDarkly's .NET SDK holds segments and flags in one structure.
- The Flagsmith docs do not say whether local evaluation will become the default.

## Q2. Config propagation: streaming (SSE) vs polling, default intervals, ETags, propagation speed, reconnect behavior

### Takeaway
Two families exist:
- **Streaming push** (usually SSE or gRPC streams): LaunchDarkly by default, Unleash Enterprise, GrowthBook Cloud/Proxy, flagd gRPC sync. Propagation is near real time.
- **Background polling** with conditional requests: Unleash 15 s, Statsig 10 s, ConfigCat 60 s, Flagsmith 60 s, Azure App Configuration 30 s (request-driven).

Every platform keeps serving the last-known snapshot while it reconnects. Streaming implementations use exponential backoff and treat a reconnect as a full resync rather than a replay of missed deltas.

### Cited Findings
- **LaunchDarkly** streams by default. Polling is a fallback the docs discourage: "We do not recommend using polling mode except in specific situations." — [LaunchDarkly architecture](https://launchdarkly.com/docs/home/getting-started/architecture)
- **LaunchDarkly** says updates arrive "within milliseconds". Its marketing elsewhere claims "process flag updates in 200ms", so the exact figure is marketing-grade and unsettled. — [LaunchDarkly blog: near-instant updates](https://launchdarkly.com/blog/how-near-instant-feature-flag-updates-ensure-your-app/); [LaunchDarkly FAQ](https://launchdarkly.com/faq) (via search summaries); see also [LaunchDarkly blog: evolution from polling to streaming](https://launchdarkly.com/blog/launchdarklys-evolution-from-polling-to-streaming/)
- **LaunchDarkly Relay Proxy** v9.0 and later connects through the "Runtime Delivery Network (RDN)". This is new in 2025-2026; older material describes the pre-RDN streaming service. — [LaunchDarkly Relay Proxy](https://launchdarkly.com/docs/sdk/relay-proxy)
- **Unleash:** the default refresh (poll) interval is 15 s for every backend SDK listed (Java, Node.js, Go, Python, Ruby, .NET, PHP, Rust). The default metrics interval is 60 s (Rust: 15 s). Frontend SDKs poll every 15-60 s. — [Unleash SDKs overview](https://docs.getunleash.io/reference/sdks)
- **Unleash delta API** (Enterprise): it "Initially returns the full set of feature flags available to the provided API key. When called again with the returned etag, only returns the flags that have changed." — [Unleash get-delta API](https://docs.getunleash.io/api/get-delta) (via search summary)
- **Unleash streaming** (Enterprise): SSE at `/api/client/streaming`. Go SDK streaming is marked Beta. Edge's SDK-to-Edge streaming is beta and "not yet recommended for production". Node client 6.3.0-alpha added `mode: {type: 'polling' | 'streaming'}`. — [Unleash Edge configure streaming](https://docs.getunleash.io/unleash-edge/configure-streaming); [Unleash Go SDK](https://docs.getunleash.io/sdks/go) (via search summaries)
- **Unleash Edge to Unleash streaming:** changes are pushed to Edge as they happen, which cuts replication lag "from the polling interval to near real time". If the connection drops, Edge reconnects automatically and keeps serving cached data. Requires an Enterprise Edge build and an Enterprise Unleash instance. — [Unleash Edge](https://docs.getunleash.io/reference/unleash-edge)
- **Flagsmith local evaluation:** the SDK re-fetches the environment document "Every 60 seconds (by default)". The Node option is `environmentRefreshIntervalSeconds`, which "Defaults to 60 seconds." The server-side page does not cover real-time (SSE) updates; a separate "Real-time Flags" page exists. — [Flagsmith server-side SDKs](https://docs.flagsmith.com/clients/server-side)
- **GrowthBook Node** keeps features current in two ways:
  - SSE streaming requires GrowthBook Cloud or a Proxy server and `init({ streaming: true })`.
  - Polling via `pollingInterval` is deduplicated per clientKey and backs off exponentially on failure, capped at 5 minutes. The docs advise: "We don't recommend polling more often than once per minute."
  - `staleTTL` defaults to 60 s and `maxAge` to 4 hours. With neither streaming nor polling, a process keeps its `init` payload until it restarts.
  - Source: [GrowthBook Node SDK](https://docs.growthbook.io/lib/node)
- **GrowthBook C#:** the docs show hand-written polling with a 60-second timer under a heading that mentions SSE. There is no documented SDK-level streaming for C#. — [GrowthBook C# SDK](https://docs.growthbook.io/lib/csharp)
- **GrowthBook Proxy:** when GrowthBook can reach `PROXY_HOST_PUBLIC`, it pushes updates to the proxy by webhook "whenever feature definitions change". Otherwise the proxy uses pull-based stale-while-revalidate (`CACHE_STALE_TTL`, `CACHE_EXPIRES_TTL`). Streaming to SDKs is documented for JS/React only and needs HTTP/2 "for high performance streaming". — [GrowthBook Proxy](https://docs.growthbook.io/self-host/proxy)
- **Statsig .NET:** `SetSpecsSyncIntervalMs` defaults to 10000 ms. ID lists sync every 60000 ms. — [Statsig .NET Core SDK](https://docs.statsig.com/server-core/dotnet-core)
- **ConfigCat polling modes** (`pollInterval` and `cacheTimeToLive` default to 60 s):
  - Auto polling is the default. The .NET SDK "downloads the latest config data from the ConfigCat CDN automatically every 60 seconds".
  - Lazy loading uses `cacheTimeToLive`.
  - Manual polling uses `ForceRefreshAsync()`.
  - Sources: [ConfigCat .NET SDK](https://configcat.com/docs/sdk-reference/dotnet/); [ConfigCat caching](https://configcat.com/docs/advanced/caching/)
- **flagd sync sources:**
  - File: watched; a symlink is recommended for atomic swaps.
  - HTTP: polled, and "uses ETags so unchanged data isn't re-downloaded".
  - gRPC: "streams flag definitions".
  - Kubernetes: a FeatureFlag custom resource.
  - Cloud storage: GCS, Azure Blob and S3, polled.
  - Multiple sources merge, and the last defined source wins. — [flagd syncs](https://flagd.dev/concepts/syncs/)
- **flagd reconnect:** streams "will forever attempt to be re-established". Backoff starts at `retryBackoffMs` (1000) and is capped at `retryBackoffMaxMs` (5000). `streamDeadlineMs` (600000) works as an application-level keepalive. In RPC mode the provider clears its whole cache on disconnect because "any number of events may have been missed". It invalidates individual flags on `configuration_change` events. — [flagd provider spec](https://flagd.dev/reference/specifications/providers/)
- **Azure App Configuration, poll model:**
  - `SetRefreshInterval` defaults to 30 seconds. Refresh is request-driven: "No refresh will occur if your app is idle", and the middleware only calls the store after the interval elapses.
  - Refresh is asynchronous and does not block the triggering request, so that request may still see old values.
  - Failures keep the cached configuration.
  - Source: [Azure App Config dynamic config tutorial](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core)
- **Azure App Configuration change detection:** either `RegisterAll()` monitors all selected keys, or a sentinel key is watched (`Register("SentinelKey", refreshAll: true)`), which reloads once after a multi-key change. Ways to reduce requests: raise the refresh interval, watch a sentinel, use the Kubernetes provider, or use geo-replicas (each has its own quota). — [Azure App Config best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)
- **Azure App Configuration push model:**
  - Change events go to Event Grid, which delivers them to Service Bus, a webhook or Functions. `IConfigurationRefresher.ProcessPushNotification(pushNotification)` resets the refresh interval to "a short, random delay" (default 0 to 30 s, adjustable with `maxDelay`) to avoid throttling from a thundering herd.
  - The sample pairs push with `SetRefreshInterval(TimeSpan.FromDays(1))` as a safety net for missed notifications.
  - Microsoft recommends `ProcessPushNotification` over `SetDirty`, and says poll "should be used in most cases unless there is a specific need for push."
  - Requires `Microsoft.Extensions.Configuration.AzureAppConfiguration` 5.0.0 or later.
  - Source: [Azure App Config push refresh](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-dotnet-core-push-refresh)

### Inferences
- Typical staleness bounds in the industry: under 1 s with streaming, 10-60 s with polling. The current 2-minute per-key TTL is at the slow end, and because instances do not coordinate, different pods can disagree for up to 2 minutes.
- A common in-house equivalent of the Azure push pattern: poll a cheap "version" or ETag value (a sentinel row or `MAX(updated_at)`) every 5-30 s. Reload the full snapshot only when it changes, and optionally add push (Postgres LISTEN/NOTIFY, Redis pub/sub) with jittered refresh. This matches flagd HTTP ETags, the Unleash delta API, and the Azure sentinel key plus jittered push.
- Jitter on push-triggered reloads, as Azure does with 0-30 s, matters when many instances share one origin store, which here is the database.

### Gaps
- I did not verify LaunchDarkly's documented defaults for server-side SDKs: minimum poll interval, initial reconnect delay and backoff. The config page lists only examples. I believe the minimum poll interval is 30 s and the initial reconnect delay is 1 s, but no source confirmed either.
- I did not confirm whether ConfigCat SDKs send ETag/If-None-Match to the CDN, or what Unleash backend SDKs do. I believe both do, but the fetched pages do not say so.
- I found no published p50/p99 propagation figures from Unleash, Flagsmith or Statsig.
- Some details are early or beta as of late 2026 and may change: GrowthBook C# streaming, Unleash .NET streaming and delta support, and the LaunchDarkly "FDv2"/RDN protocol details.

## Q3. Relay proxies and edge: LaunchDarkly Relay Proxy, Unleash Edge, Flagsmith Edge Proxy, GrowthBook Proxy, flagd sidecar

### Takeaway
Every vendor ships a self-hostable read-replica or proxy. It holds one upstream connection, caches the ruleset in memory, and serves many SDKs or clients nearby. The main reasons to run one:
- connection fan-out
- startup latency for short-lived processes
- serving clients that cannot hold streams (PHP, serverless)
- frontend evaluation without exposing rules
- shared persistent-store writes (daemon mode)
- air-gapped or offline operation

Vendors warn that a proxy adds operational complexity and can reduce availability unless it runs as a highly available deployment.

### Cited Findings
- **LaunchDarkly Relay Proxy** is "a small Go application that runs on your own infrastructure". "Each of your servers connects only to the Relay Proxy, and the Relay Proxy maintains the connection to LaunchDarkly." It "reduces outbound network connections, not billed service connections." Relay Proxy Enterprise adds features. — [LaunchDarkly Relay Proxy](https://launchdarkly.com/docs/sdk/relay-proxy)
- **LaunchDarkly Relay Proxy use cases:**
  - Thousands of servers.
  - PHP (no long-lived streams), with Relay plus a feature store recommended.
  - Startup latency in serverless or short-lived environments.
  - Large list or synced segments, but "we do not recommend using the Relay Proxy if supporting segments is your only use case".
  - Daemon mode, so a few Relay instances write to the shared store instead of every server.
  - Air-gapped environments via offline mode.
  - Source: [LaunchDarkly Relay Proxy use cases](https://launchdarkly.com/docs/sdk/relay-proxy/use-cases)
- **LaunchDarkly cautions:**
  - Resilience "requires deploying multiple Relay Proxy instances in multiple availability zones, as well as using a dedicated load balancer". Otherwise "you may experience more downtime than when using the default LaunchDarkly SDKs alone."
  - The Relay Proxy is not recommended for smaller deployments, and not for client-side or mobile streaming.
  - Source: [LaunchDarkly Relay Proxy use cases](https://launchdarkly.com/docs/sdk/relay-proxy/use-cases)
- **Unleash Enterprise Edge** is "a lightweight caching layer designed to improve scalability, performance, and resilience" and a read replica between SDKs and the Unleash API, hosted or self-hosted.
  - It "can handle thousands of connected SDKs without increasing the read load on your primary Unleash instance."
  - It serves flag data "from an in-memory cache with sub-millisecond latency".
  - It is "designed to survive restarts and maintain functionality even if you lose connection to your Unleash server."
  - It runs in 17 hosted regions.
  - Source: [Unleash Edge](https://docs.getunleash.io/reference/unleash-edge)
- **Unleash Edge OSS (time-sensitive):** OSS Edge entered long-term support on 12 Dec 2025 and reaches end-of-life on 31 Dec 2026. Unleash recommends OSS users move to Enterprise. — [Unleash Edge](https://docs.getunleash.io/reference/unleash-edge)
- **Flagsmith Edge Proxy:** a self-hosted Docker service, described as a copy of the Python server SDK running in Local Evaluation Mode. It implements the SDK endpoints, so SDKs point at it.
  - Main benefit: "you reduce your polling requests against the Flagsmith API itself."
  - It is stateless and can sit behind a load balancer.
  - It does not persist traits back to the core API.
  - Benchmark: about 2,000 requests per second at about 7 ms mean latency on an M1 MacBook Pro with simple flags.
  - Source: [Flagsmith Edge Proxy](https://docs.flagsmith.com/performance/edge-proxy)
- **Flagsmith Edge Proxy health:** `/proxy/health` returns 200 `{"status":"ok"}`, and the SDK health check verifies that the environment document is not stale. — [Flagsmith Edge Proxy (advanced-use)](https://docs.flagsmith.com/advanced-use/edge-proxy) (via search summary)
- **GrowthBook Proxy:** sits "between your application and GrowthBook".
  - Caches in memory, optionally in Redis or MongoDB, invalidated by webhooks.
  - Provides streaming, remote evaluation and Remote Groups lookups (1.6.0 and later).
  - Claims support for "millions of concurrent users".
  - Source: [GrowthBook Proxy](https://docs.growthbook.io/self-host/proxy)
- **flagd:** can run as a standalone or RPC evaluation service and also act as the gRPC sync server for in-process providers ("flagd can act as that gRPC sync service, exposing its aggregated configuration"). — [flagd architecture](https://flagd.dev/architecture/)
- **flagd and Kubernetes:** the Kubernetes sync "is best used in conjunction with the OpenFeature Operator". — [flagd syncs](https://flagd.dev/concepts/syncs/)
- **Azure App Configuration** has no relay of its own. For high fan-out it offers the Kubernetes provider (one pod materializes ConfigMaps for many workloads), Azure Front Door/CDN for client apps, or "a custom proxy service" built on the provider libraries. — [Azure App Config best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)

### Inferences
- For a single API with a few replicas reading flags from its own database, a relay layer is unnecessary. Each instance can hold its own snapshot, refreshed from the database. The "relay" problem (many processes hammering an origin) shows up only as N instances each polling the DB, and a cheap version-check query plus jitter solves that.
- A relay or sidecar becomes relevant if flags move to a separate flag service shared by several services. flagd as a sidecar with an in-process OpenFeature provider for .NET is the vendor-neutral path.

### Gaps
- I did not fetch flagd-proxy docs or OpenFeature Operator sidecar-injection docs. I believe the Operator injects flagd as a sidecar and flagd-proxy fans out Kubernetes CRD syncs, but this is unverified here.
- I did not confirm the status of the older Unleash Proxy. I believe Edge superseded it, but did not verify this here.
- No current Unleash Edge benchmark beyond "tens to hundreds of thousands of requests per second" per instance. No current LaunchDarkly Relay Proxy benchmark found.

## Q4. Failure behavior and defaults: flag service unreachable at startup or mid-run, fallbacks, bootstrap files, persistent stores, offline mode, fail-open vs fail-closed

### Takeaway
The universal contract has three parts:
- **Mid-run outage:** keep evaluating against the last-known in-memory snapshot indefinitely.
- **Cold start with no data:** return the caller-supplied default value at the call site, or "disabled".
- **Resilience extras:** bootstrap or backup files, offline mode, and shared persistent stores (Redis, DynamoDB) so a new instance can start during an outage.

No vendor's own documentation is a blanket "fail-open". The default value at each call site decides the behavior, and SDKs treat "disabled/default" as the safe value.

### Cited Findings
- **LaunchDarkly:** "If the SDK loses its connection to LaunchDarkly, your application continues to use the in-memory feature store." If unreachable at startup, "it falls back to using default flag values that you define in your application code." — [LaunchDarkly architecture](https://launchdarkly.com/docs/home/getting-started/architecture)
- **LaunchDarkly persistent stores:** Redis, DynamoDB and Consul are supported. There are two modes:
  - **Connected:** the SDK writes to the database. The main benefit is faster recovery after a restart, using the last known state until newer data arrives. Several instances sharing one database "may overwrite each other's copies".
  - **Daemon mode:** another process, such as the Relay Proxy, writes and the SDK only reads.
  - Without store data and without initialization, the SDK returns the `variation()` default and logs "Feature store unavailable - returning default".
  - Big segments (more than 15,000 entries) require Redis or DynamoDB.
  - Source: [LaunchDarkly data stores](https://launchdarkly.com/docs/sdk/concepts/data-stores)
- **Unleash:** "Once they have been initialized, all Unleash clients continue to function without an internet connection." Without bootstrap data at startup, "all flags fall back to evaluating as disabled or as the specified default value." Every backend SDK except Rust supports file-based local backup. Bootstrapping from "a file, the environment, or other local resources" allows running with no network connection. — [Unleash SDKs overview](https://docs.getunleash.io/reference/sdks)
- **Flagsmith:**
  - A default flag handler runs "when a flag cannot be found" or when "the network request to the API fails".
  - Offline mode "will prevent the SDK from making any calls to the Flagsmith API" and requires an offline handler, for example `LocalFileHandler` loading an environment document exported by the CLI.
  - An offline handler set without offline mode acts as the fallback.
  - Source: [Flagsmith server-side SDKs](https://docs.flagsmith.com/clients/server-side)
- **Statsig:** during an outage the SDK keeps serving the most recent values for `checkGate`, `getConfig` and other calls, and re-fetches automatically on recovery.
  - The data adapter or data store (`initialize/get/set/shutdown`) covers new instances that start during an outage.
  - Statsig recommends web servers implement only `get`, with "a separate writer service or a cron job" keeping the store current.
  - `localMode=true` disables all network fetches.
  - Sources: [Statsig data store](https://docs.statsig.com/server/concepts/data_store); `SetFallbackToStatsigApi` defaults to false per [Statsig .NET Core](https://docs.statsig.com/server-core/dotnet-core)
- **ConfigCat:**
  - `GetValueAsync()` returns `defaultValue` on error or when the cache is empty.
  - Offline mode works "only from its cache". One online SDK can feed a central cache read by many offline SDKs, and SDKs with the same SDK key share a cache entry.
  - Flag overrides from a local file or dictionary support `LocalOnly`, `LocalOverRemote` and `RemoteOverLocal`.
  - A custom `IConfigCatCache` enables a shared cache.
  - Sources: [ConfigCat .NET SDK](https://configcat.com/docs/sdk-reference/dotnet/); [ConfigCat caching](https://configcat.com/docs/advanced/caching/)
- **GrowthBook Node:** on network failure or timeout "the `init` call will not throw an error", and features evaluate to `null` (defaults apply). The result exposes `success` and `source` (`network|cache|init|error|timeout`). `fallbackPayload` (2.1.0 and later) is used when the fetch fails and the cache is empty. — [GrowthBook Node SDK](https://docs.growthbook.io/lib/node)
- **flagd providers:** while reconnecting the provider is STALE. In-process mode keeps resolving from stored rules, and RPC mode serves from cache. After `retryGracePeriod` (10 s) the provider moves to ERROR: RPC mode purges its cache, while in-process mode keeps resolving from stored rules. Offline file mode (`offlineFlagSourcePath`) polls a local file every 5000 ms. — [flagd provider spec](https://flagd.dev/reference/specifications/providers/)
- **Azure App Configuration:**
  - A failed refresh keeps the cached configuration.
  - Providers offer "automatic replica discovery, replica failover, startup retries with customizable timeouts, configuration caching".
  - Microsoft suggests including configuration with the app at build or release time to avoid a runtime dependency.
  - Immutable snapshots allow last-known-good rollback.
  - Sources: [Azure App Config dynamic config tutorial](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core); [Azure App Config best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)
- **Microsoft.FeatureManagement:** if a flag references a feature filter that is not registered, "an exception is thrown when the feature is evaluated" unless `FeatureManagementOptions.IgnoreMissingFeatureFilters = true`. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)

### Inferences
- Applied to the target app:
  - Keep the last good snapshot on DB errors, and never evict to "unknown".
  - Define an explicit per-gate default for cold start. For entitlement or permission-like gates, that means fail-closed (deny). For kill switches that guard optional features, use the call-site default.
  - Optionally persist the last snapshot to a shared store or a file so a pod can start while the database is degraded.
- The 2-minute TTL means a DB outage turns into a flag outage once entries expire, because cache misses then need the database. The industry model has no TTL on the snapshot (LaunchDarkly: "never expires"). Freshness comes from refresh, not expiry.
- Because Microsoft.FeatureManagement throws on unknown filters by default, any custom filters (org-level, user-level) must be registered at startup, or the option must be set deliberately.

### Gaps
- I found no explicit vendor-neutral "fail-open vs fail-closed" policy document. Each vendor delegates to the call-site default.
- I did not fetch the default behavior of Microsoft.FeatureManagement for a flag name absent from configuration. I believe it evaluates as disabled, but did not confirm it on the page.

## Q5. Initialization: blocking vs non-blocking start, readiness

### Takeaway
Most SDKs offer a bounded blocking wait at startup (LaunchDarkly .NET 10 s, Statsig .NET 3 s, ConfigCat 5 s), then continue uninitialized and serve defaults. All expose an "initialized" or "ready" signal that an application can wire into its readiness probe. Being "ready" does not always mean data was loaded (ConfigCat).

### Cited Findings
- **LaunchDarkly .NET:** "The `StartWaitTime` setting controls how long the `LdClient` constructor blocks while it waits for a successful connection". The default is 10 seconds, and zero returns immediately. "It's important to make the `LdClient` a singleton". Version 8.9 and later is compatible with .NET 8. Observability requires 8.10 or later. — [LaunchDarkly .NET server SDK](https://launchdarkly.com/docs/sdk/server-side/dotnet)
- **LaunchDarkly:** the SDK counts as initialized only after it receives an initial flag set. Applications can still use an uninitialized client, which avoids blocking on connection problems. With a persistent store holding data, evaluations log "Feature Flag evaluation attempted before client has initialized". — [LaunchDarkly data stores](https://launchdarkly.com/docs/sdk/concepts/data-stores)
- **Statsig .NET:** `SetInitTimeoutMs` defaults to 3000 ms. — [Statsig .NET Core](https://docs.statsig.com/server-core/dotnet-core)
- **ConfigCat .NET:**
  - `maxInitWaitTime` defaults to 5 s.
  - `WaitForReadyAsync` completes when the client reaches the ready state, and a `ClientReady` event is raised.
  - Caveat: "the internal cache may be empty or expired even after the ready state is reported."
  - Use singletons via `ConfigCatClient.Get(sdkKey)`.
  - Source: [ConfigCat .NET SDK](https://configcat.com/docs/sdk-reference/dotnet/)
- **GrowthBook Node:** `init({ timeout })` (2000 ms in the examples) never throws and reports `success`/`source`. — [GrowthBook Node SDK](https://docs.growthbook.io/lib/node)
- **flagd:** `deadlineMs` (default 500) applies to unary calls and to initialization timeouts. Providers emit ready, stale and error states. — [flagd provider spec](https://flagd.dev/reference/specifications/providers/)
- **Azure App Configuration:** loads synchronously when the configuration is built, with "startup retries with customizable timeouts". — [Azure App Config best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)

### Inferences
- For the target app, load the full flag snapshot during host startup, for example in an `IHostedService` `StartAsync` or a warm-up step before `app.Run`. Bound it with a timeout and report readiness through ASP.NET Core health checks, so Kubernetes does not route traffic to a pod with an empty snapshot. This mirrors `StartWaitTime`, `WaitForReadyAsync` and the readiness pattern above.

### Gaps
- I did not verify the exact LaunchDarkly .NET readiness APIs (`Initialized`, `DataSourceStatusProvider`) on a fetched page. The .NET page lists them only as linked features.
- I did not fetch the Unleash .NET SDK's synchronous-initialization option. I believe it has a synchronous-fetch-on-init option, but this is unverified.

## Q6. Microsoft.FeatureManagement specifics for ASP.NET Core (filters, IFeatureManager, FeatureGate, minimal APIs, disabled handler, variants, telemetry, Azure App Configuration refresh)

### Takeaway
Microsoft.FeatureManagement is an in-process evaluation library. Flag definitions come from `IConfiguration` (appsettings, Azure App Configuration) or from a custom `IFeatureDefinitionProvider`, such as one backed by a database.

It ships Percentage, TimeWindow (with recurrence) and Targeting filters, plus contextual filters. Since 4.0 it adds variants, telemetry through `System.Diagnostics.Activity`, and Application Insights.

Gating:
- **Minimal APIs** use `.WithFeatureGate(...)` (an `IEndpointFilter`, merged Feb 2025). It returns a plain `Results.NotFound()` and does not call `IDisabledFeaturesHandler`.
- **MVC and Razor Pages** use `[FeatureGate]`, which also returns 404 by default, through an overridable `IDisabledFeaturesHandler`.

The latest release seen is 4.8.0 (24 Sep, presumably 2026), and 4.7.0 added a .NET 10 target.

### Cited Findings
- **Core API:** `IVariantFeatureManager.IsEnabledAsync(name)` and `IsEnabledAsync<TContext>(name, context)` for contextual filters. `GetVariantAsync` returns variants. `AddFeatureManagement()` registers services as singletons. `AddScopedFeatureManagement()` exists for filters that consume scoped services. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Built-in filters:** `PercentageFilter`, `TimeWindowFilter`, `ContextualTargetingFilter` and `TargetingFilter`. All except `TargetingFilter` are registered automatically by `AddFeatureManagement()`. `TargetingFilter` is added with `.WithTargeting()` or `.WithTargeting<TAccessor>()` and needs an `ITargetingContextAccessor`. `DefaultHttpTargetingContextAccessor` reads `HttpContext.User`. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **TimeWindow:** supports a `Recurrence` setting with Daily or Weekly patterns and NoEnd, EndDate or Numbered ranges. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Targeting:** audience = users + groups (with rollout percentages) + a default rollout percentage + exclusions. "Exclusions take priority over the rest of the targeting filter." — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **requirement_type:** across filters it defaults to `Any`. `All` requires every filter to pass, for example 50% of users within a time window. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Custom filters:** implement `IFeatureFilter.EvaluateAsync(FeatureFilterEvaluationContext)` (parameters come in as `IConfiguration`), or `IContextualFeatureFilter<TContext>`. Set the alias with `[FilterAlias]`. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **MVC and Razor Pages:** `[FeatureGate("FeatureX")]` on controllers, actions or page handler types. "When an MVC controller or action is blocked because none of the features it specifies are enabled, a registered implementation of `IDisabledFeaturesHandler` is invoked. By default, a minimalistic handler is registered that returns an HTTP 404 error." The handler signature takes an `ActionExecutingContext`, so it is MVC-only. Razor Pages: "the page generates an HTTP 404 (NotFound) result." — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Minimal APIs, in source** (`Microsoft.FeatureManagement.AspNetCore`):
  - `FeatureGateEndpointFilterExtensions.WithFeatureGate(this IEndpointConventionBuilder, ...)` has overloads for features, `RequirementType` and `negate`.
  - The internal `FeatureGateEndpointFilter : IEndpointFilter` resolves `IVariantFeatureManagerSnapshot` from `RequestServices` and returns `isAllowed ? await next(context) : Results.NotFound()`.
  - So the disabled response is a bare 404 with no ProblemDetails body, and the filter does not consult `IDisabledFeaturesHandler`.
  - The commit "Add feature flags endpoint support" (PR #524) merged 2025-02-07, closing feature request #253.
  - Sources: [FeatureGateEndpointFilter.cs](https://github.com/microsoft/FeatureManagement-Dotnet/blob/main/src/Microsoft.FeatureManagement.AspNetCore/FeatureGateEndpointFilter.cs); [FeatureGateEndpointFilterExtensions.cs](https://github.com/microsoft/FeatureManagement-Dotnet/blob/main/src/Microsoft.FeatureManagement.AspNetCore/FeatureGateEndpointFilterExtensions.cs); [PR #524](https://github.com/microsoft/FeatureManagement-Dotnet/pull/524); [Issue #253](https://github.com/microsoft/FeatureManagement-Dotnet/issues/253)
- **Minimal API docs:** the Microsoft Learn reference page (updated 2026-06-22) does not document `WithFeatureGate`. It is visible only in source. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Other ASP.NET Core integration:**
  - `app.UseMiddlewareForFeature<T>("FeatureX")` and `app.UseForFeature(...)` branch the pipeline. "If the feature is enabled or disabled during runtime, the middleware pipeline can be changed dynamically."
  - `o.Filters.AddForFeature<T>()` adds feature-gated MVC filters.
  - A `<feature>` tag helper renders content conditionally.
  - Source: [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Snapshot:** `IVariantFeatureManagerSnapshot` "caches the first evaluated state of a feature during a request", keeping results consistent within a request. The endpoint filter uses it. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Variants:**
  - Allocation by user, group or percentile, with `seed`.
  - `default_when_enabled` and `default_when_disabled` choose the fallback variant.
  - `status_override` lets a variant force the flag Enabled or Disabled, so `IsEnabledAsync` and `[FeatureGate]` keep working with variant percentiles.
  - Starting with 4.0.0, variants and telemetry "aren't supported in the .NET feature management schema". Use the Microsoft schema (`feature_management` section).
  - Source: [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Telemetry:**
  - Off by default per flag (`"telemetry": {"enabled": true}`).
  - Emitted through `System.Diagnostics.Activity` on the `ActivitySource` named `Microsoft.FeatureManagement`, as a `FeatureFlag` ActivityEvent.
  - `Microsoft.FeatureManagement.Telemetry.ApplicationInsights` publishes to Application Insights. `TargetingHttpContextMiddleware` persists the targeting ID on the activity.
  - Source: [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Releases:**
  - 4.0.0 (1 Nov 2024): variants with DI, Application Insights telemetry, .NET 9.
  - 4.1.0 (22 May 2025): evaluation event fields.
  - 4.5.0 (23 Apr 2026): "Improved filter parameter caching behavior for custom feature definition providers", `ParametersObject`.
  - 4.6.0 (1 Jul 2026): keyed-DI variant service provider.
  - 4.7.0 (1 Sep): "Add .NET10", contextual variant service provider, feature status fallback.
  - 4.8.0 (24 Sep): "Open telemetry update", "Make precedence source ordered".
  - Source: [FeatureManagement-Dotnet releases](https://github.com/microsoft/FeatureManagement-Dotnet/releases)
- **4.3.0:** opt-in custom merging of feature-flag definitions across configuration sources, where the last registered source wins on conflict. — [MS reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- **Azure App Configuration refresh** (details and sources in Q2):
  - Default interval 30 s via `SetRefreshInterval`.
  - Request-driven through `app.UseAzureAppConfiguration()` middleware, non-blocking.
  - `RegisterAll()` or a sentinel key; push via Event Grid → Service Bus with `ProcessPushNotification` and a 0-30 s random delay.
  - Use `IOptionsSnapshot<T>`, not `IOptions<T>`, for dynamic values.
  - Refresh logging requires provider 6.0.0 or later.
  - Sources: [Azure App Config dynamic config tutorial](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-aspnet-core); [push refresh](https://learn.microsoft.com/en-us/azure/azure-app-configuration/enable-dynamic-configuration-dotnet-core-push-refresh); [best practices](https://learn.microsoft.com/en-us/azure/azure-app-configuration/howto-best-practices)

### Inferences
- The library maps closely onto the target app's needs:
  - Per-org and per-user gating maps to the built-in Targeting filter (users and groups, with org as group) or to a custom contextual filter.
  - Database-backed definitions map to a custom `IFeatureDefinitionProvider` that serves from an in-memory snapshot refreshed in the background, which replaces the per-key boolean cache.
  - Minimal API gating maps to `.WithFeatureGate(...)`.
- Client-visible contract: `.WithFeatureGate` returns a bare 404 with no body. A ProblemDetails 404 (or a 403) would need a custom endpoint filter, because `IDisabledFeaturesHandler` does not apply to minimal APIs. This matters for API consistency with the rest of the app's ProblemDetails responses.
- `IFeatureDefinitionProvider.GetFeatureDefinitionAsync` is called on evaluation, so the provider must serve from memory. Hitting the database there would recreate the current problem. The 4.5.0 caching note suggests Microsoft has been tuning this path.

### Gaps
- No release-notes line names `WithFeatureGate`, so I did not confirm which NuGet version first shipped it. Merged on 2025-02-07, it is likely in 4.1.0 (May 2025) or later. Verify against the package before relying on it.
- I did not confirm how `GetAllFeatureDefinitionsAsync` vs per-name lookups are cached by `FeatureManager` internally for custom providers.

## Q7. Published performance numbers (evaluation latency, memory, throughput)

### Takeaway
Hard numbers are scarce and mostly self-reported. In-process evaluation is generally described as sub-millisecond with no I/O. Proxies are measured in thousands to hundreds of thousands of requests per second. Remote RPC evaluation adds about a network hop: flagd says under 10 ms.

### Cited Findings
- **flagd RPC:** "flagd typically takes <10ms for an evaluation, and can evaluate thousands of flags per second." In-process mode has "no I/O overhead for flag evaluations." — [flagd architecture](https://flagd.dev/architecture/)
- **Unleash Edge:** "sub-millisecond latency" cache lookups, and "tens to hundreds of thousands of requests per second" per instance. — [Unleash Edge](https://docs.getunleash.io/reference/unleash-edge)
- **Flagsmith Edge Proxy:** about 2,000 requests per second at about 7 ms mean latency (M1 MacBook Pro, simple flags). Lower with complex segment rules. — [Flagsmith Edge Proxy](https://docs.flagsmith.com/performance/edge-proxy)
- **GrowthBook:** the singleton `GrowthBookClient` plus scoped instances gives "up to 3x" back-end performance improvement over per-request instances. — [GrowthBook Node SDK](https://docs.growthbook.io/lib/node)
- **GrowthBook Proxy:** claims support for "millions of concurrent users". — [GrowthBook Proxy](https://docs.growthbook.io/self-host/proxy)
- **LaunchDarkly:** propagation "within milliseconds" or "200ms" (marketing; see Q2). No SDK evaluation-latency figure on the fetched docs. — [LaunchDarkly blog](https://launchdarkly.com/blog/how-near-instant-feature-flag-updates-ensure-your-app/)
- **Statsig .NET:** synchronous evaluation on a native Rust engine. "Evaluation methods are synchronous for optimal performance". No numbers given. — [Statsig .NET Core](https://docs.statsig.com/server-core/dotnet-core)

### Inferences
- With an in-memory snapshot, a flag check becomes a dictionary lookup plus rule evaluation, likely microseconds. Compare 2 DB queries (milliseconds) on each miss today. Removing the per-(feature, org, user) cache entries also bounds memory by ruleset size, not by user count.

### Gaps
- I found no vendor-published SDK memory-footprint figures and no independent benchmarks comparing .NET flag SDKs. Third-party "sub-millisecond" claims, such as system-design handbooks, were excluded as non-authoritative.
- I did not benchmark Microsoft.FeatureManagement evaluation overhead and found no published figures for it.
