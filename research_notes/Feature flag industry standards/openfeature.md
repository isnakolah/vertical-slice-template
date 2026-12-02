# OpenFeature: the standard for feature flag evaluation, and how .NET adopts it

Research date: 2026-11-20. All version numbers and dates were checked against primary sources (GitHub releases API, NuGet search API, raw spec files) on that date unless noted.

## 1. What does the OpenFeature specification define, and which parts are stable vs experimental?

### Takeaway
OpenFeature is a vendor-neutral evaluation API, not a flag engine. Spec v0.9.0 (released 2026-07-29) defines an evaluation API, providers, evaluation context, hooks, events, a provider lifecycle and status model, domains, tracking, and observability conventions. The Flag Evaluation API and Provider sections are now **stable**. Hooks, events and evaluation context are **hardening**. Tracking and transaction-context propagation are still **experimental**. OpenFeature remains a CNCF **incubating** project; it has not graduated.

### Cited Findings
**Releases and governance**
- Spec v0.9.0 was published 2026-07-29. The previous release, v0.8.0, was published 2024-03-11. A separate provider TCK asset (`specification/assets/provider-tck/v0.1.0`) was tagged 2026-10-16. — [GitHub releases API, open-feature/spec](https://github.com/open-feature/spec/releases)
- v0.9.0 contains three breaking changes: #280 (evaluation details are passed to the `finally` hook), #306 (the observability appendix moved to the latest OTel semconv), and #360 (requirement renumbering for immutable flag metadata). It adds tracking, a logging hook, hook data, a multi-provider appendix, an observability appendix (Appendix D), isolated API instances (#368), bound-domain-aware provider init (#393), and event-driven provider status (#385, #408). PR #314 is titled "stabilize - evaluation, providers, harden - hooks, events, context". — [Spec v0.9.0 release notes](https://github.com/open-feature/spec/releases/tag/v0.9.0)
- Status levels: **Experimental** ("Things could change anytime", breaking changes allowed in minor versions), **Hardening** ("ready for production use", breaking changes need TSC consensus), **Stable** (breaking changes need a major version). A section with no status is treated as Experimental. — [openfeature.dev/specification](https://openfeature.dev/specification/)
- Spec sections: Glossary, Types, Flag Evaluation API, Provider, Evaluation Context, Hooks, Events, Tracking, and Appendices A (Included Utilities), B (Gherkin suites), C (OFREP), D (Observability) and E (Migrations). — [openfeature.dev/specification](https://openfeature.dev/specification/)
- OpenFeature was accepted into CNCF on 2022-06-17 and moved to Incubating on 2023-11-21. I found no 2026 graduation announcement. The mid-2026 project update still calls it incubating. — [CNCF blog, 2023-12-19](https://www.cncf.io/blog/2023/12/19/openfeature-becomes-a-cncf-incubating-project/); [OpenFeature mid-2026 update](https://openfeature.dev/blog/openfeature-mid-2026-update)

**Per-section status in the current `main` branch (from the badges in the raw spec files)**

| Section | Status |
|---|---|
| 1. Flag Evaluation API (whole section) | stable |
| 1.3 Flag Evaluation, 1.4 Detailed Flag Evaluation, 1.6 Shutdown | hardening (sub-badges) |
| 1.7 Provider Lifecycle Management | no badge in 1.7.1; 1.7.2 (static-context RECONCILING) hardening |
| 2. Provider (whole section) | stable |
| 2.4 Initialization, 2.5 Shutdown, 2.6 Context reconciliation, 2.8 Provider status | hardening |
| 2.7 Tracking support | experimental |
| 3. Evaluation Context | hardening |
| 3.3 Context (transaction) propagation | experimental |
| 4. Hooks | hardening |
| 5. Events | hardening |
| 6. Tracking | experimental |

Sources: [01-flag-evaluation.md](https://github.com/open-feature/spec/blob/main/specification/sections/01-flag-evaluation.md), [02-providers.md](https://github.com/open-feature/spec/blob/main/specification/sections/02-providers.md), [03-evaluation-context.md](https://github.com/open-feature/spec/blob/main/specification/sections/03-evaluation-context.md), [04-hooks.md](https://github.com/open-feature/spec/blob/main/specification/sections/04-hooks.md), [05-events.md](https://github.com/open-feature/spec/blob/main/specification/sections/05-events.md), [06-tracking.md](https://github.com/open-feature/spec/blob/main/specification/sections/06-tracking.md)

**Flag Evaluation API**
- Typed evaluation methods exist for boolean, string, number and structure. Each takes a flag key, a default value, an optional evaluation context and optional evaluation options (hooks and hook hints). "Detailed" variants return evaluation details: flag key, value, variant, reason, error code, error message and flag metadata. — [01-flag-evaluation.md §1.3–1.5](https://github.com/open-feature/spec/blob/main/specification/sections/01-flag-evaluation.md); [types.md](https://github.com/open-feature/spec/blob/main/specification/types.md)
- Req 1.4.10: "Methods, functions, or operations on the client **MUST NOT** throw exceptions, or otherwise abnormally terminate. Flag evaluation calls must always return the `default value` in the event of abnormal execution." Setup and configuration code is exempt. — [01-flag-evaluation.md](https://github.com/open-feature/spec/blob/main/specification/sections/01-flag-evaluation.md)
- Req 1.4.11: client methods **SHOULD NOT** write log messages, because they run in hot paths and can flood logs with `FLAG_NOT_FOUND`. Use a logging hook instead. — same source
- Req 1.4.14: flag metadata, a string-keyed map of bool, string or number values, is passed through from the provider, or is an empty record. Its main consumer is a provider-specific hook. — same source; [types.md](https://github.com/open-feature/spec/blob/main/specification/types.md)
- Resolution reasons: `STATIC`, `DEFAULT`, `TARGETING_MATCH`, `SPLIT`, `CACHED`, `DISABLED`, `UNKNOWN`, `STALE`, `ERROR`. Reason is an open string, so custom values are allowed. — [types.md](https://github.com/open-feature/spec/blob/main/specification/types.md)
- Error codes: `PROVIDER_NOT_READY`, `FLAG_NOT_FOUND`, `PARSE_ERROR`, `TYPE_MISMATCH`, `TARGETING_KEY_MISSING`, `INVALID_CONTEXT`, `PROVIDER_FATAL`, `GENERAL`. — [types.md](https://github.com/open-feature/spec/blob/main/specification/types.md)

**Providers, domains and lifecycle**
- The provider mutator sets the default provider. Providers can also be bound to a **domain**, a logical name that clients use to select a provider. The mutator must call `initialize` (passing the bound domain, new in v0.9.0) before using the provider, and must call `shutdown` on a replaced provider. Instances bound to several domains are shut down only after their last binding is removed. The API SHOULD offer a "set provider and wait" function. — [01-flag-evaluation.md §1.1](https://github.com/open-feature/spec/blob/main/specification/sections/01-flag-evaluation.md)
- Provider status values: `NOT_READY`, `READY`, `STALE`, `ERROR`, `FATAL`, plus `RECONCILING` for static-context (client-side) SDKs only. Status is derived from events the provider emits. Providers **MUST** emit `PROVIDER_READY` or `PROVIDER_ERROR` before `initialize` returns, and use `PROVIDER_FATAL` for irrecoverable errors. A provider with no `initialize` is treated as READY from registration. — [01-flag-evaluation.md §1.7](https://github.com/open-feature/spec/blob/main/specification/sections/01-flag-evaluation.md); [02-providers.md §2.8](https://github.com/open-feature/spec/blob/main/specification/sections/02-providers.md)
- Two paradigms exist. **Dynamic context** (server-side): context is passed per evaluation and transaction propagation is allowed. **Static context** (client-side): context is global, the provider runs `on context changed`, and transaction propagators are forbidden. — [03-evaluation-context.md §3.2–3.3](https://github.com/open-feature/spec/blob/main/specification/sections/03-evaluation-context.md)

**Evaluation context**
- The context has an optional `targeting key` string identifying the subject (user or service). Providers may need it for fractional evaluation, rules or overrides. It also supports custom fields: string keys with boolean, string, number, datetime or structure values, unique across types. — [03-evaluation-context.md §3.1](https://github.com/open-feature/spec/blob/main/specification/sections/03-evaluation-context.md)
- Merge order, from lowest to highest precedence: API (global) → transaction → client → invocation → before-hooks. Duplicates are overwritten. — [03-evaluation-context.md Req 3.2.3](https://github.com/open-feature/spec/blob/main/specification/sections/03-evaluation-context.md)
- Transaction context (experimental): a propagator holds request-scoped context, for example user id or IP, set in a request handler or middleware. The SDK merges it automatically into every evaluation in that transaction. — [03-evaluation-context.md §3.3](https://github.com/open-feature/spec/blob/main/specification/sections/03-evaluation-context.md)

**Hooks**
- Hooks have four stages: before, after, error and finally. Since v0.9.0, `finally` receives evaluation details. Hooks can be registered at API, client, invocation and provider level. Before-stage order is API → Client → Invocation → Provider. After, error and finally run in reverse (LIFO). "Hook data" carries per-evaluation state between stages. — [04-hooks.md §4.4, 4.6](https://github.com/open-feature/spec/blob/main/specification/sections/04-hooks.md); [v0.9.0 release](https://github.com/open-feature/spec/releases/tag/v0.9.0)

**Events and tracking**
- Provider events: `PROVIDER_READY`, `PROVIDER_ERROR`, `PROVIDER_CONFIGURATION_CHANGED`, `PROVIDER_STALE`, plus `PROVIDER_CONTEXT_CHANGED` for static-context SDKs. Handlers attach at API or client level. — [05-events.md](https://github.com/open-feature/spec/blob/main/specification/sections/05-events.md); [.NET SDK README](https://github.com/open-feature/dotnet-sdk)
- Tracking (experimental): `client.track(eventName, context, trackingEventDetails{value, custom fields})` links user actions to flag evaluations, for experimentation. — [06-tracking.md](https://github.com/open-feature/spec/blob/main/specification/sections/06-tracking.md)

### Inferences
- For a backend API, the parts that matter are the stable core (typed and detailed evaluation, provider interface) and the hardening parts (context, hooks, events). The experimental parts are the AsyncLocal transaction propagator and tracking. Building a 403 gate on the stable and hardening surface carries little spec-churn risk.
- Req 1.4.10 (never throw, return the default) means any gate built on OpenFeature fails to whatever default the call site passes. The safe choice for a gate is `false`, which fails closed.

### Gaps
- I did not read the full text of Appendix A (logging hook, in-memory provider), Appendix E (migrations) or the multi-provider appendix.
- Section 1.7.1 has no explicit badge. By the default rule it inherits "stable" from the section-level badge, but I could not confirm this.

## 2. Current state of the OpenFeature .NET SDK

### Takeaway
The `OpenFeature` NuGet package is at **v2.14.1** (2026-08-10). It targets .NET 8+ and .NET Framework 4.6.2+, and v2.11.0 added .NET 10. Its README still declares spec **v0.8.0** compliance. A v0.9.0 compliance tracking issue (#792) is open, and isolated instances have already landed. ASP.NET Core DI integration is in **`OpenFeature.Hosting`**, which is still marked **experimental**. `OpenFeature.DependencyInjection` is deprecated (last version 2.9.0). A custom provider is a subclass of `FeatureProvider` with five typed `Resolve*Async` methods.

### Cited Findings
**Versions**
- Recent releases: v2.14.1 (2026-08-10), v2.14.0 (2026-06-22), v2.13.0 (2026-04-30), v2.12.0 (2026-04-06), v2.11.1 (2026-01-08), v2.11.0 (2025-12-18), v2.10.0 (2025-12-01), v2.9.0 (2025-10-16). — [GitHub releases API, open-feature/dotnet-sdk](https://github.com/open-feature/dotnet-sdk/releases)
- Notable changes by version:
  - v2.9.0: multi-provider, NativeAOT support, `AddHostedFeatureLifecycle` deprecated.
  - v2.10.0: DI for multi-provider, cancellation tokens on `SetProviderAsync` and provider init, deprecated DI code removed.
  - v2.11.0: .NET 10.
  - v2.13.0: isolated API instances (#740), variant dimension added to MetricsHook.
  - v2.14.0: DI registration uses the **isolated API instead of the global singleton** (#760), and the SDK emits native traces per evaluation (#755).
  - v2.14.1: lifecycle init fix for hosts without `IHostedLifecycleService`.
  — [dotnet-sdk release notes](https://github.com/open-feature/dotnet-sdk/releases)
- NuGet versions and downloads as of 2026-11-20: `OpenFeature` 2.14.1 (~21.3M), `OpenFeature.Hosting` 2.14.1 (~2.58M), `OpenFeature.DependencyInjection` 2.9.0 (~747k, deprecated), `OpenFeature.Providers.MultiProvider` 2.14.1 (~119k). — [NuGet search API](https://azuresearch-usnc.nuget.org/query?q=openfeature&take=100&prerelease=true)
- `OpenFeature.DependencyInjection` README: "⚠️ DEPRECATED … moved to the OpenFeature Hosting integration in version 2.9.0". It includes a migration guide to `OpenFeature.Hosting`. — [dotnet-sdk/src/OpenFeature.DependencyInjection/README.md](https://github.com/open-feature/dotnet-sdk/tree/main/src/OpenFeature.DependencyInjection)
- Feature table: Providers, Targeting, Hooks, Tracking, Logging, Domains, Eventing, Shutdown, Transaction Context Propagation and Extending are implemented. Multi-Provider and DependencyInjection are 🔬 experimental. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk)
- Spec v0.9.0 compliance is tracked in open issue #792: "Isolated instances already landed. When all tasks are completed, the README should be updated." — [dotnet-sdk#792](https://github.com/open-feature/dotnet-sdk/issues/792)

**ASP.NET Core and DI (`OpenFeature.Hosting`)**
- `builder.Services.AddOpenFeature(fb => fb.AddInMemoryProvider())`. Further builder methods: `.AddContext((contextBuilder, sp) => …)`, `.AddHook<LoggingHook>()`, `.AddHook(sp => new LoggingHook(...))`, `.AddHandler(ProviderEventTypes.ProviderReady, …)`, named providers with `.AddInMemoryProvider("name1")` plus `.AddPolicyName(o => o.DefaultNameSelector = sp => "name1")`, and custom providers with `builder.AddProvider(sp => new MyProvider(...))` or `builder.AddProvider("my-domain", (sp, domain) => …)`. — [dotnet-sdk README, Dependency Injection](https://github.com/open-feature/dotnet-sdk#dependency-injection)
- The README notes: "The OpenFeature.Hosting package is currently experimental." — same source

**Custom provider**
- `public class MyProvider : FeatureProvider` overrides `GetMetadata()` (returning `new Metadata("My Provider")`) and the methods `ResolveBooleanValueAsync`, `ResolveStringValueAsync`, `ResolveIntegerValueAsync`, `ResolveDoubleValueAsync` and `ResolveStructureValueAsync`. Each has the signature `(string flagKey, T defaultValue, EvaluationContext? context = null, CancellationToken cancellationToken = default)` and returns `Task<ResolutionDetails<T>>`. — [dotnet-sdk README, Develop a provider](https://github.com/open-feature/dotnet-sdk#develop-a-provider)
- Registration outside DI: `await Api.Instance.SetProviderAsync(new MyProvider());` in a try/catch, because setup may throw. Domains: `SetProviderAsync("clientForCache", provider)` and `Api.Instance.GetClient("clientForCache")`. A client whose domain has no provider falls back to the default provider. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk)

**Hooks, events, context, shutdown**
- Hooks subclass `Hook` and override `BeforeAsync`, `AfterAsync`, `ErrorAsync` and `FinallyAsync`. Per-evaluation state is passed through `context.Data`. Hooks can be registered globally (`Api.Instance.AddHooks`), per client, or per call (`FlagEvaluationOptions`). — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk)
- Built-in hooks in `src/OpenFeature/Hooks`: `LoggingHook`, `MetricsHook` and `TraceEnricherHook`. — [dotnet-sdk source tree](https://github.com/open-feature/dotnet-sdk/tree/main/src/OpenFeature/Hooks)
- The default transaction propagator is `NoOpTransactionContextPropagator`. Enable request scoping with `Api.Instance.SetTransactionContextPropagator(new AsyncLocalTransactionContextPropagator())`, then call `Api.Instance.SetTransactionContext(ctx)`. — [dotnet-sdk README, Transaction Context Propagation](https://github.com/open-feature/dotnet-sdk#transaction-context-propagation)
- Following the spec, the SDK does not log during evaluation. Use `LoggingHook` for troubleshooting. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk)
- `await Api.Instance.ShutdownAsync();` cleans up all providers and should be called only at application shutdown. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk)
- In the .NET contrib providers, "DISABLED is a successful evaluation" shipped with a major version bump (dotnet-sdk-contrib#671). Disabled flags now return the default value rather than an error. — [OpenFeature mid-2026 update](https://openfeature.dev/blog/openfeature-mid-2026-update)

### Inferences
- For .NET 10 minimal APIs, the practical path is `OpenFeature.Hosting` plus `AddProvider(sp => ...)`. Because v2.14 registers on an isolated instance, DI-resolved clients no longer share the process-wide `Api.Instance`. This helps integration-test isolation with `WebApplicationFactory`, but code that mixes `Api.Instance` with injected clients will see different providers.
- Hosting is still labelled experimental. Expect API churn in minor releases, and pin the version.
- The README's "spec v0.8.0" badge and open issue #792 mean the .NET SDK does not yet claim full v0.9.0 conformance. For example, the event-driven status rules (Req 2.8.x) may not be fully enforced.

### Gaps
- Not verified: the DI lifetime (scoped or singleton) of the injected `IFeatureClient`/`FeatureClient` in `OpenFeature.Hosting`, and whether `AddContext` runs per request (with access to `HttpContext`) or once. Check the Hosting source before designing per-request context.
- I did not confirm the exact .NET shape of `ResolutionDetails<T>`, for example its constructor parameters for `ErrorType`, `Reason`, `Variant` and `FlagMetadata`. Only the spec types were checked.
- The release date of v2.14.1 comes from the GitHub API. NuGet publish dates were not cross-checked.

## 3. What is OFREP?

### Takeaway
OFREP (OpenFeature Remote Evaluation Protocol) is an OpenAPI 3.1 HTTP contract, currently **v0.4.0**, between a generic OpenFeature provider and any flag backend. It defines single-flag POST evaluation for server-side, per-request context and bulk evaluation for client-side, static context. Bulk evaluation supports ETag/`If-None-Match` caching, partial success and optional SSE change notifications. It is pre-1.0. A .NET OFREP provider exists (`OpenFeature.Providers.Ofrep` 0.1.7).

### Cited Findings
- OFREP is "a standard API layer between the provider and the flag management system". It is a protocol, not a provider. Two modes: server-side (dynamic context), where each evaluation calls the API, and client-side (static context), where one call evaluates all flags and later evaluations read the cached result locally. — [open-feature/protocol README](https://github.com/open-feature/protocol)
- OpenAPI info: "OpenFeature Remote Evaluation Protocol (OFREP)", **version 0.4.0**, Apache-2.0. — [service/openapi.yaml](https://github.com/open-feature/protocol/blob/main/service/openapi.yaml)
- Endpoints: `POST /ofrep/v1/evaluate/flags/{key}` (single flag, server-side providers) and `POST /ofrep/v1/evaluate/flags` (bulk, client-side providers, cacheable). The request body is `{ "context": { "targetingKey"?: string, ...any } }`. — [openapi.yaml](https://github.com/open-feature/protocol/blob/main/service/openapi.yaml)
- Single-flag success requires `key` and `reason`, where `reason` is one of `STATIC`, `TARGETING_MATCH`, `SPLIT`, `DISABLED` or `UNKNOWN`. Optional fields are `variant`, `metadata` and `value` (bool, string, int, float or object). A response without `value` tells the provider to use its code default. Failures carry `key` plus `errorCode` (`PARSE_ERROR`, `TARGETING_KEY_MISSING`, `INVALID_CONTEXT`, `GENERAL`) and an optional `errorDetails`. A 404 returns `FLAG_NOT_FOUND`, which "can be an expected response". — [openapi.yaml](https://github.com/open-feature/protocol/blob/main/service/openapi.yaml)
- Status codes: 200, 400, 401, 403, 404 (single only), 429 with `Retry-After` (date-time, or integer seconds for bulk), and 500. Bulk responses add an `ETag` header, and a matching `If-None-Match` gets 304 with no body. A bulk 200 returns `flags[]`, where each item is a success or a failure (partial success), plus optional `metadata`, for example `version`. — [openapi.yaml](https://github.com/open-feature/protocol/blob/main/service/openapi.yaml)
- Change notification: the bulk response may include `eventStreams[]` of `type: "sse"` with a `url` or `endpoint` and `inactivityDelaySec` (default 120). SSE data `{type:"refetchEvaluation", etag?, lastModified?}` triggers a re-fetch, which passes the `flagConfigEtag` and `flagConfigLastModified` query parameters. Without `eventStreams`, providers should keep polling. Unknown stream types must be ignored. Stream URLs are sensitive and must not be logged. Auth is optional, via Bearer JWT or `X-API-Key`. — [openapi.yaml](https://github.com/open-feature/protocol/blob/main/service/openapi.yaml)
- OFREP v0.3.0 (protocol#67) added SSE push. protocol#77 accepted ADRs for push notifications, cache-first local persistence, and turning off default timer polling. The OFREP web provider disabled default polling. SSE streaming is still unimplemented in six ecosystems. — [OpenFeature mid-2026 update](https://openfeature.dev/blog/openfeature-mid-2026-update)
- `OpenFeature.Providers.Ofrep` releases: v0.1.0 (2025-06-24) through v0.1.7 (2026-10-14). — [dotnet-sdk-contrib releases](https://github.com/open-feature/dotnet-sdk-contrib/releases)
- OFREP is included in the spec as Appendix C. — [openfeature.dev/specification](https://openfeature.dev/specification/)

### Inferences
- OFREP is the obvious standard contract if the in-house evaluator should ever be consumed out of process, for example by a SPA or mobile client fetching all flags for the signed-in user. Exposing `POST /ofrep/v1/evaluate/flags` with ETags would let any OFREP-capable OpenFeature client SDK consume the in-house flags without a custom client.
- The protocol is pre-1.0 (0.4.0) and its push semantics changed during 2026, so pin to a version.

### Gaps
- I found no formal "stable/experimental" status label for OFREP itself. The only signals are the 0.x version and the release history.
- I did not verify whether the .NET OFREP provider supports SSE `eventStreams` (the mid-2026 post says six ecosystems lack it but does not name them).

## 4. flagd: flag definition schema, targeting, sync sources, in-process vs RPC

### Takeaway
flagd is OpenFeature's reference flag daemon. Flags are JSON or YAML documents with `state`, `variants`, `defaultVariant` and optional JsonLogic `targeting`, extended with the `fractional`, `sem_ver`, `starts_with` and `ends_with` operators. Flags come from file, HTTP, gRPC, Kubernetes CRD, or GCS, Azure Blob and S3 sources. Applications evaluate either remotely (RPC over gRPC/HTTP) or **in-process**, where the provider receives a sync stream and runs the engine locally.

### Cited Findings
- Top level: `$schema`, `flags` (required), optional `$evaluators` (reusable snippets referenced by `$ref`, which cannot reference each other), and `metadata` at flag-set and flag level, with flag-level values winning. — [flagd flag definitions](https://flagd.dev/reference/flag-definitions/)
- Per flag:
  - `state` (required): `ENABLED` or `DISABLED`. A disabled flag returns a successful evaluation with no value, so the code default is used.
  - `variants` (required): all of one type.
  - `defaultVariant` (optional): if null or absent, the code default is used.
  - `targeting` (optional): without it, the reason is always `STATIC`.
  - `metadata` (optional).
  — [flagd flag definitions](https://flagd.dev/reference/flag-definitions/)
- Targeting is "modified JsonLogic": `if`, `and`, `or`, comparisons, `in`, existence checks, and `var` (case-sensitive). The custom operators are `fractional` (deterministic bucketing, since v0.6.4), `sem_ver`, `starts_with` and `ends_with`. Invalid input returns `null`, so the `if` falls through. Context exposes `targetingKey`, `$flagd.flagKey` and `$flagd.timestamp` (Unix seconds, since v0.6.7). Example: `{ "fractional": [ { "var": "email" }, ["red", 50], ["green", 50] ] }`. — [flagd flag definitions](https://flagd.dev/reference/flag-definitions/)
- If targeting returns null, the result is `defaultVariant` with reason `DEFAULT`. If `defaultVariant` is also null, the response is `DEFAULT` with no value or variant. `ERROR` is returned, for example, for `FLAG_NOT_FOUND` or an invalid variant. — [flagd flag definitions](https://flagd.dev/reference/flag-definitions/)
- RPC mode: "flagd RPC providers use HTTP or gRPC to request flag evaluations from flagd". The downside is "the latency involved in the remote request", typically under 10 ms. In-process mode: the provider receives definitions over a gRPC sync stream (`sync.proto`) and evaluates locally, with "no I/O overhead for flag evaluations", but needs an engine implementation in each language. — [flagd architecture](https://flagd.dev/architecture/)
- Sync providers are `file` (fsnotify or fileinfo), `http`/`https` (`authHeader`, `headers`, OAuth), `grpc`/`grpcs`, `kubernetes` (`core.openfeature.dev/ns/crd`), `gcs`, `azblob` and `s3`. Polled sources use `interval` (default 5 s, maximum 86400) and `intervalSeed` for jitter. HTTP sync sends `If-None-Match` and skips parsing on 304. Each source update is a full snapshot by default. gRPC `incrementalUpdates` (experimental) replaces only the `flagSetId`s included in the update. Selectors take the form `flagSetId=<id>` or legacy `source=<name>`. Precedence is the `Flagd-Selector` header, then the request body, then the source config. — [flagd sync configuration](https://flagd.dev/reference/sync-configuration/)
- Recent releases: flagd v0.19.0 and core v0.19.3 (2026-11-17), plus patch line v0.15.8. — [GitHub releases API, open-feature/flagd](https://github.com/open-feature/flagd/releases)
- .NET packages: `OpenFeature.Providers.Flagd` v0.8.1 (2026-11-17) and `OpenFeature.Providers.Flagd.Core` v2.0.2 (2026-11-17). There is also an older `OpenFeature.Contrib.Providers.Flagd` (0.4.0 on NuGet, ~518k downloads). `CommunityToolkit.Aspire.Hosting.Flagd` 17.0.0 provides .NET Aspire hosting for flagd. — [dotnet-sdk-contrib releases](https://github.com/open-feature/dotnet-sdk-contrib/releases); [NuGet search](https://azuresearch-usnc.nuget.org/query?q=openfeature&take=100&prerelease=true)
- flagd v0.16.x added custom sync headers, incremental gRPC updates and content-hash deduplication. Fractional-evaluation hashing consistency across SDKs is still open in eleven repos (flagd#1737). Google Cloud App Lifecycle Manager feature flags (public preview, May 2026) use the community flagd provider. — [OpenFeature mid-2026 update](https://openfeature.dev/blog/openfeature-mid-2026-update)

### Inferences
- flagd's model maps closely onto the in-house model: kill switch maps to `state: DISABLED`, the system default to `defaultVariant`, and org/user overrides to `targeting` rules on `organizationId` and `targetingKey`. Time windows can be written with `$flagd.timestamp` comparisons. Migrating the in-house tables to flagd JSON is feasible but would replace EF-backed admin endpoints with a file, CRD or HTTP source.
- The package rename from `OpenFeature.Contrib.Providers.Flagd` to `OpenFeature.Providers.Flagd` (plus a separate `Flagd.Core`, which likely holds the evaluator) means old blog posts and samples may reference outdated package names.

### Gaps
- I did not confirm which resolver modes (rpc, in-process, file) the .NET flagd provider v0.8.x supports, or what `Flagd.Core` contains. The split suggests in-process evaluation, but this is unverified.
- The page I read did not list the reasons flagd returns for targeting matches and fractional splits (`TARGETING_MATCH` or `SPLIT`).
- I did not read flagd-proxy or flagd's OFREP service page.

## 5. Which vendors provide OpenFeature providers for .NET?

### Takeaway
Most major vendors ship a .NET provider, either vendor-published or in the OpenFeature `dotnet-sdk-contrib` repo. Maturity varies: LaunchDarkly and FeatBit are mature and vendor-maintained. ConfigCat reached 1.0 in contrib. Flagsmith, Unleash and Statsig are 0.x contrib. GrowthBook is an unverified 0.0.1. **Microsoft.FeatureManagement** has only a preview contrib provider, and I found **no OpenFeature provider for Azure App Configuration** in .NET.

### Cited Findings
NuGet data (version, approximate total downloads, owner) is from the [NuGet search API](https://azuresearch-usnc.nuget.org/query?q=openfeature&take=100&prerelease=true), retrieved 2026-11-20. Release dates are from [dotnet-sdk-contrib releases](https://github.com/open-feature/dotnet-sdk-contrib/releases).

| Vendor | Package | Version | Downloads | Maintainer | Notes |
|---|---|---|---|---|---|
| LaunchDarkly | `LaunchDarkly.OpenFeature.ServerProvider` | 2.3.2 | ~2.83M | vendor (`launchdarkly`) | Most-downloaded third-party provider |
| Unleash | `OpenFeature.Providers.Unleash` | 0.1.1 (2026-06-17) | ~48k | contrib | Mid-2026 post: a "new community Unleash .NET provider", and Unleash "now maintains seven official beta providers" |
| Flagsmith | `OpenFeature.Contrib.Providers.Flagsmith` | 0.3.1 (2026-09-04) | ~331k | contrib | |
| ConfigCat | `OpenFeature.Providers.ConfigCat` | 1.0.0 (2026-09-03) | — | contrib | Older `OpenFeature.Contrib.Providers.ConfigCat` 0.1.1 has ~645k downloads |
| GrowthBook | `GrowthBook.OpenFeature` | 0.0.1 | ~23k | individual owner, not prefix-verified | |
| Statsig | `OpenFeature.Contrib.Providers.Statsig` | 0.1.1 (2025-08-06) | ~10k | contrib | Over a year without a release; possibly stale |
| Microsoft.FeatureManagement | `OpenFeature.Contrib.Provider.FeatureManagement` | 0.1.2-preview (2026-04-02) | ~21k | contrib | See below |

- The FeatureManagement provider README says it "requires a new feature of the FeatureManagement system, Variants. This feature is still in preview". Its requirements line ("open-feature/dotnet-sdk v1.5.0 > v2.0.0") looks stale. — [FeatureManagement provider README](https://github.com/open-feature/dotnet-sdk-contrib/tree/main/src/OpenFeature.Contrib.Providers.FeatureManagement)
- Azure App Configuration: the mid-2026 post mentions only "a community JavaScript provider for Azure App Configuration". Microsoft's documented .NET path is Microsoft.FeatureManagement on top of the App Configuration configuration provider (`UseFeatureFlags`), not OpenFeature. — [OpenFeature mid-2026 update](https://openfeature.dev/blog/openfeature-mid-2026-update); [Microsoft Learn: .NET Feature Management](https://learn.microsoft.com/azure/azure-app-configuration/feature-management-dotnet-reference)
- Other .NET providers on NuGet:
  - Vendor-published: FeatBit (~838k), Octopus Deploy (`Octopus.OpenFeature` 4.0.0, ~387k), Datadog (`Datadog.FeatureFlags.OpenFeature` 2.3.2, ~287k), CloudBees, Split, Spotify Confidence, VWO, Kameleoon, Dynatrace (0.1.0-alpha).
  - Contrib: GO Feature Flag (`OpenFeature.Providers.GOFeatureFlag` 1.4.0, 2026-11-17), Flipt (0.0.5), EnvVar (0.0.7), flagd, OFREP.
  — [NuGet search API](https://azuresearch-usnc.nuget.org/query?q=openfeature&take=100&prerelease=true)
- Platform-native flag products built on OpenFeature in 2025–2026: Datadog (late 2025), Vercel Flags (GA April 2026), Cloudflare Flagship (beta May 2026), Google Cloud App Lifecycle Manager (preview May 2026, uses flagd), Mixpanel (June 2026), Octopus Deploy (July 2026, includes .NET). — [OpenFeature mid-2026 update](https://openfeature.dev/blog/openfeature-mid-2026-update)
- The contrib repo also contains `OpenFeature.Contrib.Hooks.Otel` (last release v0.2.1, 2025-07-03). — [dotnet-sdk-contrib src](https://github.com/open-feature/dotnet-sdk-contrib/tree/main/src)

### Inferences
- If the team later moves to a vendor, LaunchDarkly, FeatBit, Datadog, Octopus, GO Feature Flag and ConfigCat are the lowest-risk .NET options. Anyone choosing the Microsoft or Azure stack should not expect OpenFeature interop today: the provider is preview and depends on a preview FeatureManagement feature.
- The contrib `Hooks.Otel` package appears superseded by the hooks now in the core SDK (`MetricsHook`, `TraceEnricherHook`) and by native tracing in v2.14. This is inferred from where the code lives and the release cadence, not stated explicitly.

### Gaps
- The openfeature.dev ecosystem page is JavaScript-rendered and was not scraped, so the vendor list comes from NuGet and is not authoritative.
- I did not verify whether Unleash's own team publishes a separate .NET OpenFeature provider beyond the contrib package.
- Statsig and GrowthBook maintenance status was not confirmed with the vendors.

## 6. OpenFeature and OpenTelemetry integration; OTel feature-flag semantic conventions

### Takeaway
OTel defines a `feature_flag.evaluation` **event** (log-based, not a span) with `feature_flag.*` attributes. Both the event and its attributes are **Release Candidate**, and the overall document status is **Development**. OpenFeature's Appendix D maps evaluation details onto those attributes and gives guidance for writing telemetry hooks. The .NET SDK ships `MetricsHook` and `TraceEnricherHook`, and since v2.14 it also emits native OTel spans from an `ActivitySource` named `"OpenFeature"`.

### Cited Findings
- Event name: `feature_flag.evaluation` (Release Candidate). Document status: Development. Evaluations "should be recorded as attributes on an Event" emitted through the Logger API, one event per evaluation even when the result is unchanged. — [OTel semconv: feature flag events](https://opentelemetry.io/docs/specs/semconv/feature-flags/feature-flags-events/)
- Attributes (all RC except `error.type`, which is Stable):

| Attribute | Requirement level |
|---|---|
| `feature_flag.key` | Required |
| `error.type` | Conditionally required, on error. Well-known values: `flag_not_found`, `invalid_context`, `parse_error`, `provider_fatal`, `provider_not_ready`, `targeting_key_missing`, `type_mismatch`, `general` |
| `feature_flag.result.variant` | Conditionally required, if the provider supplies a variant |
| `feature_flag.result.value` | Conditionally required, if there is no variant. May be sensitive: redact or limit size |
| `feature_flag.result.reason` | Recommended. Values: `cached`, `default`, `disabled`, `error`, `split`, `stale`, `static`, `targeting_match`, `unknown` |
| `feature_flag.context.id` | Recommended |
| `feature_flag.provider.name` | Recommended |
| `feature_flag.set.id` | Recommended |
| `feature_flag.version` | Recommended |
| `feature_flag.error.message` | Recommended |

  — [OTel semconv: feature flag events](https://opentelemetry.io/docs/specs/semconv/feature-flags/feature-flags-events/)
- Renames: `feature_flag.variant` became `feature_flag.result.variant` and `feature_flag.evaluation.reason` became `feature_flag.result.reason` (semconv v1.32.0). `feature_flag.evaluation.error.message` became `error.message` and `feature_flag.provider_name` became `feature_flag.provider.name` (v1.33.0). `value` became `feature_flag.result.value` (v1.34.0). — [Spec Appendix D, History](https://github.com/open-feature/spec/blob/main/specification/appendix-d-observability.md)
- Possible inconsistency: Appendix D maps error messages to `error.message`, while the live OTel page lists `feature_flag.error.message`. Treat the OTel page as authoritative for current naming. — [Appendix D](https://github.com/open-feature/spec/blob/main/specification/appendix-d-observability.md) vs [OTel semconv](https://opentelemetry.io/docs/specs/semconv/feature-flags/feature-flags-events/)
- Appendix D maps flag metadata keys onto attributes: `contextId` to `feature_flag.context.id` (falling back to the targeting key), `flagSetId` to `feature_flag.set.id`, and `version` to `feature_flag.version`. Provider metadata `name` maps to `feature_flag.provider.name`. Uppercase OpenFeature enums must be converted to lowercase snake_case. — [Appendix D](https://github.com/open-feature/spec/blob/main/specification/appendix-d-observability.md)
- Hook guidance in Appendix D:
  - **Span events** are "recommended" (low overhead, but need an active span).
  - Event logging is aligned with OTel's direction.
  - **Standalone spans** add one span per evaluation, with clutter and overhead.
  - OTel is moving away from span events, per the OTEP 4430 deprecation plan.
  - The `before` stage creates a span; the `finally` stage emits signals with full details.
  - Hooks must never throw.
  - Suggested options: `attributeMapper`, `excludeAttributes`, `excludeExceptions`, `eventMutator`.
  — [Appendix D](https://github.com/open-feature/spec/blob/main/specification/appendix-d-observability.md)
- .NET: "As of v2.14, the OpenFeature SDK emits native OpenTelemetry spans for every flag evaluation without requiring any hooks". Enable them with `.AddSource("OpenFeature")` on the `TracerProviderBuilder`. `TraceEnricherHook` adds flag tags and events to the current `Activity` and does nothing if none is active. `MetricsHook` emits `feature_flag.evaluation_requests_total`, `feature_flag.evaluation_success_total` (dimension: reason), `feature_flag.evaluation_error_total` and `feature_flag.evaluation_active_count`, and needs a global `MeterProvider`. Upgrading to v2.14 may make new spans appear. — [dotnet-sdk README, Trace Enricher Hook / Metrics Hook](https://github.com/open-feature/dotnet-sdk)

### Inferences
- The .NET SDK's native per-evaluation spans are the "standalone spans" pattern that Appendix D lists as highest overhead, and they diverge from the semconv preference for log events. On a gate that runs on every request, consider filtering out the `OpenFeature` source or sampling it.
- The `MetricsHook` metric names (`feature_flag.evaluation_*_total`) are SDK-specific, not OTel semconv metrics. The semconv defines no feature-flag metrics; only the event is standardized.
- Putting the in-house evaluator behind OpenFeature gives standard flag telemetry almost for free (provider name, variant, reason) on top of whatever ASP.NET Core tracing the app already has.

### Gaps
- I did not find which OTel semconv release the RC status first appeared in, or any planned stabilization date.
- I did not verify the exact span name and attributes the .NET v2.14 native tracing emits (PR #755).

## 7. Practical guidance: cost/benefit of wrapping the in-house evaluator as an OpenFeature provider

### Takeaway
Wrapping `IFeatureEvaluator` in a `FeatureProvider` is cheap: one class, the boolean resolver plus four "not supported" stubs, and a DI registration. It buys a standard call-site API, hooks, OTel telemetry, testable in-memory providers, and an exit path to flagd, OFREP or a vendor. The costs: the Hosting package is experimental; the in-house model (org/user scopes, kill switch, time windows, a 2-minute cache) must be expressed through `targetingKey` plus context attributes and the spec's reason/error vocabulary; the gate's fail-closed 403 now depends on the default value passed at each call site, because OpenFeature never throws (Req 1.4.10); and the .NET SDK adds a layer of per-evaluation overhead (hooks, context merge, and native spans as of v2.14).

### Cited Findings
- A provider needs only `GetMetadata()` and the typed `Resolve*Async` methods returning `ResolutionDetails<T>`. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk#develop-a-provider)
- Evaluation calls never throw and return the caller's default on any error. — [Spec Req 1.4.10](https://github.com/open-feature/spec/blob/main/specification/sections/01-flag-evaluation.md)
- The targeting key identifies the subject. Custom fields carry other attributes. — [Spec §3.1](https://github.com/open-feature/spec/blob/main/specification/sections/03-evaluation-context.md)
- Reasons include `STATIC`, `DEFAULT`, `TARGETING_MATCH`, `DISABLED`, `CACHED` and `ERROR`. Error codes include `FLAG_NOT_FOUND`, `TARGETING_KEY_MISSING` and `INVALID_CONTEXT`. — [types.md](https://github.com/open-feature/spec/blob/main/specification/types.md)
- Domains bind providers to named clients, and the multi-provider (experimental in .NET) combines several providers. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk)
- The `InMemoryProvider` is intended for development and testing. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk#dependency-injection)
- `OpenFeature.Hosting` is experimental. Since v2.14 it uses isolated instances. — [dotnet-sdk README](https://github.com/open-feature/dotnet-sdk#dependency-injection); [v2.14.0 release](https://github.com/open-feature/dotnet-sdk/releases)

### Inferences
**Mapping the current gate to OpenFeature (advice, not requirements)**
- `targetingKey` = userId. Context attribute `organizationId` = orgId, which could become `targetingKey` for org-only gates. An optional `$timestamp` attribute gives deterministic time-window tests.
- Gate call: `await client.GetBooleanValueAsync(key, defaultValue: false, ctx)`. A closed gate (`false`) returns 403. Keep the default `false` so that provider errors, unknown flags or a not-ready provider fail closed, matching today's behavior.
- Reason mapping:
  - Kill switch active: `DISABLED`.
  - Explicit org or user override matched: `TARGETING_MATCH`, with the variant name, for example `"user-override"` or `"org-override"`.
  - System default applied: `STATIC` or `DEFAULT`.
  - Outside the time window: `DISABLED` or a custom reason string, which the spec allows.
  - Served from `IMemoryCache`: `CACHED`, or keep the original reason and add flag metadata such as `cached=true`.
  - Missing feature row: `FLAG_NOT_FOUND`, with reason `ERROR`.
  - Put `flagSetId`, `version` and `contextId` in flag metadata so Appendix D telemetry fills `feature_flag.set.id` and `feature_flag.version`.
- Keep the IMemoryCache inside the provider. The SDK does not cache. On admin writes (Feature or FeatureOverride changes), emit `PROVIDER_CONFIGURATION_CHANGED` from the provider so subscribers can react, and invalidate the cache. This could shorten the 2-minute staleness window.
- Context sourcing in minimal APIs: build the `EvaluationContext` in the endpoint filter from `HttpContext` (claims for user and org), and pass it per invocation. Alternatively, use the experimental `AsyncLocalTransactionContextPropagator` set in middleware. Per-invocation context is simpler and uses only the hardening and stable parts of the spec.
- Testing: integration tests can swap the provider for `InMemoryProvider` through `AddOpenFeature`, decoupling gate tests from EF seeding. Keep at least one end-to-end test that runs the real provider against the database.

**Benefits**
- A vendor-neutral call-site API (`IFeatureClient`), so a future move to flagd, OFREP, LaunchDarkly or Unleash changes only the registration.
- Standard hooks for logging and audit, and OTel telemetry aligned with semconv.
- Typed non-boolean flags (string, number, structure) if needed later.
- The option to expose the same flags to front ends through an OFREP endpoint.

**Costs and risks**
- An extra dependency whose DI package is experimental and whose spec compliance (v0.8 vs v0.9) is still catching up.
- Isolated-instance semantics in Hosting v2.14 mean `Api.Instance` and the injected client may diverge. Pick one.
- The default value moves to every call site, so a mistaken `true` default fails open.
- Error detail is swallowed into `ErrorType` and `Reason`. Logging requires a hook, per Req 1.4.11.
- An extra span per evaluation in v2.14 unless filtered.
- The in-house rule semantics (scope precedence, time windows) stay custom. OpenFeature standardizes the API, not the rules. Only flagd standardizes a rule format (JsonLogic).

**Rule of thumb**: if no switch to an external flag system is planned and flags are only used server-side for 403 gating, the wrapper is mainly a telemetry and testability win at low cost. If front-end flag delivery or a vendor migration is plausible, wrap now and consider exposing OFREP later.

### Gaps
- I found no published benchmarks of the .NET SDK's per-evaluation overhead (hooks, context merge, native tracing) for hot-path, every-request gating.
- I found no OpenFeature guidance on mapping hierarchical scope overrides (system, org, user) onto a single `targetingKey`. The mapping above is my own design inference.
- I found no case studies of teams wrapping an EF Core-backed in-house evaluator as a provider.
