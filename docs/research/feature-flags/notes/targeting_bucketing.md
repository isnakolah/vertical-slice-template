# Feature flag targeting, segmentation and percentage rollout (bucketing)

Context for the report writer: the target codebase stores `FeatureOverride` rows with `Scope` set to System, Organization or User, plus `IsEnabled`, `StartsOnUtc`/`EndsOnUtc` and an unused `RolloutPercentage` column. Overrides within one scope are applied in no defined order. These notes describe how mature systems model the same problem, with enough detail to implement it.

## Targeting model: individual targets, rules/clauses, segments, prerequisites, ordering, default and off variations

### Takeaway
Every mature system uses one shape: a flag-level on/off kill switch (with an "off" value), then an ordered list of evaluation steps. The steps are prerequisites, then explicit individual targets, then rules in top-to-bottom order. Inside a rule, conditions are AND-ed and can reference reusable segments. A rule serves a fixed value or a percentage split. If nothing matches, a default/fallthrough value applies. The first match wins, so precedence is always explicit and never left to storage order. That is the property the codebase's "no defined order within a scope" lacks.

### Cited Findings

**LaunchDarkly (evaluation order, from SDK source)**
- Flag off: the evaluator returns the off variation (`if !es.flag.On { ... es.getOffValue(ldreason.NewEvalReasonOff())`). If no off variation is defined, the result has no value. — [go-server-sdk-evaluation evaluator.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator.go)
- Prerequisites are checked in order. A prerequisite fails if it is missing, is off, or returns the wrong variation; source comment: "if the prerequisite flag is off, we don't consider it a match no matter what its off variation was". A failure serves the off variation with reason PREREQUISITE_FAILED. Cycles produce MALFORMED_FLAG. — [evaluator.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator.go)
- Individual targets (`Targets`/`ContextTargets`, per context kind) are checked before rules. Rules then run in order (`for ruleIndex, rule := range es.flag.Rules`). The first rule whose clauses all match returns its variation or rollout (reason RULE_MATCH). Otherwise the fallthrough (the "default rule") variation or rollout applies. — [evaluator.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator.go)
- A flag can combine prerequisites, individual targets and targeting rules, and "must include a default rule". Targeting can use context attributes, individuals, segments, and expiration dates for targeting. — [LaunchDarkly: Target with flags](https://launchdarkly.com/docs/home/flags/target)
- Segments group contexts for reuse across flags. Selecting several segments in one clause is OR: "The rule matches if the context is a member of any one of the selected segments." Segments are environment-specific. — [LaunchDarkly: Segments](https://launchdarkly.com/docs/home/flags/segments)

**Unleash**
- "An activation strategy determines who should get a feature." A flag can have several strategies per environment. Each is evaluated independently and the flag is on if any is true (OR). — [Unleash: Activation strategies](https://docs.getunleash.io/reference/activation-strategies)
- Constraints within a strategy are AND-ed. A constraint is false if its context field is missing or its value can't be parsed. Constraints can be inverted (except regex). Operators: `IN`/`NOT_IN`; `NUM_EQ/GT/GTE/LT/LTE`; `DATE_AFTER`/`DATE_BEFORE` (need `currentTime`); `STR_CONTAINS/STARTS_WITH/ENDS_WITH` (optionally case-insensitive); `SEMVER_EQ/GT/GTE/LT/LTE`; `REGEX` (RE2, beta v8.3); `IN_CIDR` (beta v8.3). — [Unleash: Activation strategies](https://docs.getunleash.io/reference/activation-strategies)
- Segments are "reusable sets of constraints that you can apply to multiple strategies". — [Unleash: Activation strategies](https://docs.getunleash.io/reference/activation-strategies)
- Strategy variants: variants (name, weight 0–100 with one decimal, optional payload) are attached to a strategy. "Unleash evaluates activation strategies in order", so the most restrictive strategy goes first (for example, internal users get variant A while everyone else gets a 50/50 split). If no variant applies or the flag is off, the fallback is `{"name":"disabled","enabled":false}`. Environment-level variants are deprecated in favor of strategy variants (Unleash 5.4+). — [Unleash: Strategy variants](https://docs.getunleash.io/concepts/strategy-variants)

**Flagsmith**
- Identities (per environment) carry traits (string, bool, int, float). A segment is "a subset of identities, defined by a set of rules that match identity traits". Segment rule values are coerced to the trait type, and a failed coercion evaluates false. — [Flagsmith: Segments](https://docs.flagsmith.com/basic-features/segments)
- Precedence: identity override > segment override > environment default ("Identity overrides always take precedence over segment overrides"). Among several segment overrides on one feature, the first match in top-to-bottom order applies. Unidentified users get environment defaults. — [Flagsmith: Segments](https://docs.flagsmith.com/basic-features/segments)
- Segment rules are evaluated top to bottom, and a `% Split` condition is order-sensitive. Placed before a trait condition it samples all identities; placed after, it samples only the matching subset. — [Flagsmith: Segments](https://docs.flagsmith.com/basic-features/segments)

**ConfigCat (from .NET SDK source)**
- Order: targeting rules top to bottom, with conditions in a rule AND-ed and short-circuited. The first matching rule returns its simple value or evaluates its percentage options. If those can't be evaluated (missing user or attribute), evaluation continues to the next rule. Then come the top-level percentage options, then the setting's own value. The caller's default is returned only on exception. — [RolloutEvaluator.cs](https://github.com/configcat/.net-sdk/blob/master/src/ConfigCatClient/Evaluation/RolloutEvaluator.cs)
- Prerequisite-flag conditions recursively evaluate the referenced flag and compare it with Equals/NotEquals. Missing flags, type mismatches and cycles raise errors. Segment conditions (IsIn/IsNotIn) evaluate the segment's conditions with the segment name as context salt. — [RolloutEvaluator.cs](https://github.com/configcat/.net-sdk/blob/master/src/ConfigCatClient/Evaluation/RolloutEvaluator.cs)
- Sensitive comparators hash the user value: SHA-256 of (UTF-8 value + config JSON salt + context salt). The context salt is the setting key, or the segment name inside segments. The configuration therefore never contains plaintext PII such as email lists. — [RolloutEvaluator.cs](https://github.com/configcat/.net-sdk/blob/master/src/ConfigCatClient/Evaluation/RolloutEvaluator.cs)

**GrowthBook (SDK spec)**
- `evalFeature` loops through the feature rules in order. For each rule it checks prerequisites (`parentConditions`), then filters, then the condition (a MongoDB-style query over attributes). A blocking prerequisite (`gate: true`) that fails returns `"prerequisite"` for the whole feature; a non-gating one only skips that rule. Force rules return `rule.force` if the user is in coverage/range. Experiment rules return the assigned variation unless the user is not in the experiment or the rule is passthrough. If no rule matches, `feature.defaultValue` applies. — [GrowthBook: Build your own SDK](https://docs.growthbook.io/lib/build-your-own)

**Microsoft.FeatureManagement**
- Flags have `client_filters` with `requirement_type` set to `Any` (default) or `All`. With `All`, for example, a time window combined with a 50% targeting filter enables the feature for 50% of users during the window. — [MS Learn: .NET feature management reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- `Microsoft.Targeting` `Audience` has `Users`, `Groups` (each with `RolloutPercentage`), `DefaultRolloutPercentage`, and `Exclusion` (`Users`, `Groups`). "Exclusions take priority over the rest of the targeting filter." — [MS Learn](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- Exact order in `TargetingEvaluator.IsTargeted`: (1) excluded users → false; (2) excluded groups → false; (3) `Audience.Users` contains the user → true; (4) for each context group matching an `Audience.Groups` entry, apply that group's rollout percentage → true if it hits; (5) `DefaultRolloutPercentage` check. Percentages outside [0,100] fail validation. `IgnoreCase` is configurable through `TargetingEvaluationOptions`. — [TargetingEvaluator.cs](https://github.com/microsoft/FeatureManagement-Dotnet/blob/main/src/Microsoft.FeatureManagement/Targeting/TargetingEvaluator.cs)
- Variant `allocation`: `user`, `group` and `percentile` (`from`/`to`) are checked in that order, then `default_when_enabled`; `default_when_disabled` applies when the flag is off. A `status_override` on a variant can force Enabled or Disabled. The `seed` for percentile defaults to one derived from the feature name; "the percentage calculation for a specific user is the same across all features if the same seed value is used". — [MS Learn](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)

**flagd / OpenFeature**
- Targeting is JsonLogic plus custom operations such as `fractional`: `"fractional": [ <optional bucketing expression>, [variant, weight], ... ]`. Weights are relative, not percentages (omitted weight = 1), and can be JsonLogic expressions. A variant inside a bucket can be chosen with a nested `if`. — [flagd: Fractional operation](https://flagd.dev/reference/custom-operations/fractional-operation/)

### Inferences
- The common denominator to implement: (1) a kill switch with an off value; (2) optional prerequisites; (3) explicit individual targets; (4) an ordered rule list, with AND-ed clauses, segment references OR-ed within one clause, and each rule serving a fixed value or a percentage split; (5) a default (fallthrough) value. Order is a property of the configuration (a `Priority`/index column), not of storage.
- Exclusions-first (MS) and identity > segment > environment default (Flagsmith) are the two common "scope precedence" conventions. For the codebase this suggests: User override > Organization override > System default, with deny/exclusion taking priority within a level. Ties need a deterministic tiebreaker, or should be rejected by validation.
- Mapping to the current schema: Scope=User rows are "individual targets", Scope=Organization rows are tenant-level targets (or a segment keyed on organization), Scope=System is the environment default/fallthrough, and `RolloutPercentage` belongs on the default rule or a rule, not on individual override rows.

### Gaps
- LaunchDarkly's full clause operator list (in, endsWith, startsWith, matches, contains, lessThan, semVer*, before/after, segmentMatch) was not verified from a fetched page in this session. The target-rules page is https://launchdarkly.com/docs/home/flags/target-rules.
- Flagsmith's full operator list is on a page not fetched in this session: `/flagsmith-concepts/segments/segment-rule-operators`.

## Multi-tenant / B2B targeting: organization vs user, contexts and multi-contexts, consistent per-tenant rollout

### Takeaway
The standard B2B pattern is to evaluate with a context that includes both the user and the organization. Rules can then reference attributes of either. Percentage rollouts are bucketed by the organization key, not the user key, so every member of a tenant gets the same variation and the tenant moves as one unit as the percentage increases. LaunchDarkly models this with context kinds and multi-contexts. The other platforms do it by choosing the hash attribute (custom stickiness, `hashAttribute`, a bucketing expression, groups).

### Cited Findings
- LaunchDarkly contexts have a `kind`, a `key` and attributes. Besides `user` "you can create other context kinds like `organization` or `device`". "The SDK only evaluates flags based on the context you provide in the evaluation call." — [LaunchDarkly: Contexts](https://launchdarkly.com/docs/home/flags/contexts)
- "Multi-contexts are combinations of several context kinds into one context" (kind `multi`), allowing flags "to target entities based on data from multiple contexts". The example is a user at two organizations, where "the organization key is what makes her Springfield visit and her Midway visit two separate context instances". — [LaunchDarkly: Multi-contexts](https://launchdarkly.com/docs/home/flags/multi-contexts)
- "Percentage rollouts require both a context kind and a context attribute". The docs' example rolls out by an "Organization" context kind. — [LaunchDarkly: Percentage rollouts](https://launchdarkly.com/docs/home/releases/percentage-rollouts)
- In the SDK, the rollout's `ContextKind` selects which individual context in a multi-context is hashed. If the context lacks that kind, the bucket is 0 with `bucketingFailureContextLacksDesiredKind` and the result is not counted as an experiment. Individual targets are also stored per kind (`ContextTargets`). — [evaluator_bucketing.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator_bucketing.go), [evaluator.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator.go)
- LaunchDarkly larger list-based segments and synced segments can contain only one context kind. — [LaunchDarkly: Segment types](https://launchdarkly.com/docs/home/flags/segment-types)
- Unleash custom stickiness lets gradual rollout and variants hash on "any field, custom or otherwise, of the Unleash Context" (Enterprise, v4.0+). Projects can set a default stickiness field (v5.0+). — [Unleash: Stickiness](https://docs.getunleash.io/concepts/stickiness)
- GrowthBook rules and experiments take a `hashAttribute` (default `"id"`) and a `fallbackAttribute`. — [GrowthBook: Build your own SDK](https://docs.growthbook.io/lib/build-your-own)
- flagd lets you pass any bucketing expression, for example `{"cat": [{"var": "$flagd.flagKey"}, {"var": "email"}]}`. The same pattern works with an organization id. — [flagd: Fractional](https://flagd.dev/reference/custom-operations/fractional-operation/)
- ConfigCat's "Percentage Evaluation Attribute" defaults to the User Object's Identifier and can be changed per flag per environment. — [ConfigCat: Percentage options](https://configcat.com/docs/targeting/percentage-options/)
- Microsoft's `TargetingContext` has `UserId` and `Groups`. Group rollouts hash `userId + featureName + groupName`, so a group rollout is still per user within the group, not per group. — [TargetingEvaluator.cs](https://github.com/microsoft/FeatureManagement-Dotnet/blob/main/src/Microsoft.FeatureManagement/Targeting/TargetingEvaluator.cs)

### Inferences
- To roll out per tenant consistently, the bucketing key must be the organization id: `hash(flagKey/salt + "." + organizationId)`. Users with no organization (solo users) need a defined fallback, such as bucketing by user id or a fixed "not in rollout" value. This mirrors LaunchDarkly returning bucket 0 when the kind is missing and GrowthBook's `fallbackAttribute`.
- Microsoft's built-in TargetingFilter cannot do "X% of organizations" natively, because group rollouts hash the user id. A custom filter, or passing the org id as `UserId`, is needed. This matters if the codebase is considering adopting Microsoft.FeatureManagement.
- A flag should declare its rollout unit ("bucket by: user | organization") so that the client-visible behavior is predictable. Mixing user and organization buckets across rules of the same flag is allowed in LaunchDarkly, but should be a deliberate choice.

### Gaps
- LaunchDarkly docs fetched in this session did not explicitly state "all users in an org get the same variation when bucketing by organization". It follows from the hash input (context key of the chosen kind), shown in the bucketing source.
- The B2B-specific guidance pages (for example LaunchDarkly's account/organization targeting guides) were not found or fetched.

## Percentage rollout bucketing algorithms (exact)

### Takeaway
All platforms compute `bucket = H(salt-or-flag-key, bucketing-key)` with a fast deterministic hash, map it to a fixed range, and compare it to cumulative thresholds. Assignment is therefore sticky with no storage. Raising the percentage only adds buckets, so existing users stay in. Including the flag key or a per-flag salt in the hash decorrelates flags, and sharing a seed or groupId deliberately correlates them. The exact formulas differ per vendor, as listed below.

### Cited Findings

**LaunchDarkly** — [evaluator_bucketing.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator_bucketing.go)
- Input string: with a rollout `seed`: `"<seed>.<attrValue>"`. Without one: `"<flagKey>.<salt>.<attrValue>"`. (Code: `hashInput.AppendString(key); AppendByte('.'); AppendString(salt)`, then `AppendByte('.')` and the attribute value; integer attributes are appended as int.) An optional legacy `.<secondary>` suffix exists for rollouts, never for experiments.
- Hash: `sha1.Sum(hashInput)`, hex-encoded. Then `hash := hexEncodedChars[:15]`, parsed as uint64. `longScale = float32(0xFFFFFFFFFFFFFFF)` (15 F's). `bucket = float32(intVal) / longScale`, in [0,1).
- Missing kind → bucket 0 (`bucketingFailureContextLacksDesiredKind`). A missing attribute → 0 (`bucketingFailureAttributeNotFound`). Non-string, non-integer types → 0. Experiments always bucket by context key, ignoring `bucketBy`.
- Selection: weights are integers out of 100000 (`float32(bucket.Weight) / 100000.0`). The SDK sums cumulatively and returns the first bucket where `bucketVal < sum`. If the bucket exceeds the total, it "simply put[s] the user in the last bucket". — [evaluator.go](https://github.com/launchdarkly/go-server-sdk-evaluation/blob/v3/evaluator.go)
- Product docs: 100,000 buckets; minimum granularity 0.125% in the UI (three decimals). "The hash is deterministic, which means a context keeps receiving the same variation". "Because the hash includes the flag key, the same context can land in different buckets for different flags". Raising A from 50% to 70% "adds buckets 50,001 to 70,000 to the set of buckets already receiving variation A". — [LaunchDarkly: Percentage rollouts](https://launchdarkly.com/docs/home/releases/percentage-rollouts)

**Unleash** — [unleash-client-node src/strategy/util.ts](https://github.com/Unleash/unleash-client-node/blob/main/src/strategy/util.ts)
- `normalizedValue(id, groupId, normalizer, seed = 0)`: `const hash = murmurHash3.x86.hash32(\`${groupId}:${id}\`, seed); return (hash % normalizer) + 1;` (library `murmurhash3js`).
- Strategy: `normalizedStrategyValue(id, groupId) = normalizedValue(id, groupId, 100, STRATEGY_SEED)` with `STRATEGY_SEED = 0`, giving 1–100. The user is in when the value ≤ the rollout percentage.
- Variants: `normalizedVariantValue(id, groupId, normalizer)` uses `VARIANT_SEED = 86028157`, so variant assignment is independent of rollout inclusion. The normalizer is passed in by the caller (the total variant weight).
- `groupId` defaults to the flag name. "You can set the same `groupId` on multiple flags to correlate their rollouts". Changing groupId reshuffles. Stickiness fallback: `userId` → `sessionId` → random ("stickiness is not guaranteed"). "Increasing the percentage keeps existing users in the rollout and adds new ones", and returning to a previous percentage restores the same users. — [Unleash: Stickiness](https://docs.getunleash.io/concepts/stickiness)

**flagd (OpenFeature)** — [flagd: Fractional operation](https://flagd.dev/reference/custom-operations/fractional-operation/)
- Default bucketing value is the array `[flagKey, targetingKey]`; the docs say it "can't be reproduced with an explicit expression". Custom expression example: `{"cat": [{"var": "$flagd.flagKey"}, {"var": "email"}]}`. Objects are hashed independently of key order.
- Hash: MurmurHash3. Bucket mapping uses pure integer arithmetic with `math.MaxInt32` (2,147,483,647) as the maximum weight sum (about 0.00000005% granularity). The legacy version required percentages summing to 100 at 1% precision.
- Changing weights, or adding, removing or reordering variants, moves users. So does switching between the default and an explicit bucketing expression, or renaming the flag. "Hashing changed in flagd v0.18.0, so upgrade flagd and all providers together."

**Microsoft.FeatureManagement** — [TargetingEvaluator.cs](https://github.com/microsoft/FeatureManagement-Dotnet/blob/main/src/Microsoft.FeatureManagement/Targeting/TargetingEvaluator.cs)
- Hash: SHA-256 over the UTF-8 bytes of `$"{userId}\n{featureName}"` (default rollout) or `$"{userId}\n{featureName}\n{groupName}"` (group rollout). The user id is lowercased when `IgnoreCase`.
- The first 4 digest bytes are read with `BitConverter.ToUInt32(hash, 0)`, reversed first on big-endian machines so results match across architectures. `percentage = (contextMarker / (double)uint.MaxValue) * 100`.
- Range test: when `to == 100`, targeted if `pct >= from`; otherwise `pct >= from && pct < to`. Rollouts use `from = 0`, so 0% never matches and 100% always does.
- Variant `percentile` allocation uses a `seed` (default derived from the feature name). The same seed across features gives the same per-user percentage. — [MS Learn](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)

**GrowthBook** — [growthbook packages/sdk-js/src/util.ts](https://github.com/growthbook/growthbook/blob/main/packages/sdk-js/src/util.ts); [Build your own SDK](https://docs.growthbook.io/lib/build-your-own)
- FNV-1a 32: `hval = 0x811c9dc5`; per char `hval ^= str.charCodeAt(i); hval += (hval << 1) + (hval << 4) + (hval << 7) + (hval << 8) + (hval << 24);` then `return hval >>> 0`. It hashes UTF-16 code units.
- v1 (original, "biased"): `(hashFnv32a(value + seed) % 1000) / 1000`.
- v2 (unbiased, double hash): `(hashFnv32a(hashFnv32a(seed + value) + "") % 10000) / 10000`.
- Seed defaults to the feature key (`rule.seed || featureKey`) and the hash attribute to `"id"`. Rollout inclusion is `n < coverage` (or `inRange(n, range)` with `n >= range[0] && n < range[1]`). An empty hash value → not included.
- `getBucketRanges` builds contiguous `[start, start + coverage*w]` ranges and warns if weights don't sum to roughly 1 (0.99–1.01). `inNamespace` uses `hash("__" + namespace[0], hashValue, 1)` for mutually exclusive experiments. An optional sticky-bucketing service persists assignments so they survive configuration changes.

**ConfigCat** — [RolloutEvaluator.cs](https://github.com/configcat/.net-sdk/blob/master/src/ConfigCatClient/Evaluation/RolloutEvaluator.cs); [ConfigCat: Percentage options](https://configcat.com/docs/targeting/percentage-options/)
- Hash: SHA-1 over the UTF-8 bytes of `settingKey + attributeValue`. The attribute defaults to `User.Identifier`; no config salt. The bucket is the first 7 hex chars mod 100, per a source comment: `int.Parse(sha1.ToHexString().Substring(0, 7), NumberStyles.HexNumber) % 100`.
- Selection: cumulative percentages, first option whose bound exceeds the hash. Throws if the sum is below 100. Docs: the same user keeps the same value "even if the percentages change and later return to the original values". All SDKs use the same algorithm, so iOS, Android and Web agree.

**Flagsmith** — [flagsmith-engine flag_engine/utils/hashing.py](https://github.com/Flagsmith/flagsmith-engine/blob/main/flag_engine/utils/hashing.py)
- `to_hash = ",".join(str(id_) for id_ in list(object_ids) * iterations)`; `hashlib.md5(to_hash.encode("utf-8"))`; `value = ((int(hexdigest,16) % 9999) / 9998) * 100`. If the result is exactly 100, it rehashes with `iterations + 1`, so the range is [0,100).

### Inferences
- A minimal portable implementation for .NET: `bucket = first 8 bytes (or 4) of SHA-256(UTF8(flagKey + "." + salt + "." + bucketKey)) as big-endian unsigned / max`, scaled to an integer in [0, 100000), with cumulative variation weights out of 100000. This is LaunchDarkly's scheme with SHA-256 in place of SHA-1. Pin endianness explicitly, as Microsoft does.
- Why existing users stay in: a user's bucket is fixed by the hash, and a rollout is "bucket < threshold". Raising the threshold strictly grows the included set; lowering it removes only the highest buckets. This holds only while the salt or seed, the bucketing key, and the variation order stay unchanged (flagd and Unleash both document reshuffles when these change).
- Decorrelation: without a per-flag component, the same 10% of users would be early adopters of every flag. LaunchDarkly (flag key + salt), Unleash (groupId = flag name), GrowthBook (seed = feature key), Microsoft (feature name), ConfigCat (setting key) and flagd (flag key) all include one. Sharing a seed or groupId is the explicit opt-in to correlation.
- For the codebase: `RolloutPercentage` can be evaluated statelessly with no per-user rows. Storing a per-flag `Salt` (defaulting to the flag key) and a `BucketBy` (User|Organization) is enough. Integer basis points (0–10000) or 0–100000 avoid float edge cases.
- Non-sticky changes: a reassignment-on-change is acceptable for releases but not for experiments. Only GrowthBook ships optional persisted "sticky bucketing" for that case.

### Gaps
- The LaunchDarkly default `salt` value (in the flag JSON it is a per-flag random string) and how to rotate it were not confirmed in the docs fetched in this session.
- The precise murmur3 variant, seed, and hash-to-bucket formula for flagd ≥ v0.18 are not documented on the page fetched. Check the flagd Go source (`core/pkg/evaluator/fractional.go`) before porting.
- The order of `object_ids` in Flagsmith percentage splits (segment id vs identity key) was not verified from source in this session.

## Scale concerns: per-user override rows, limits on individual targets, segment sizes

### Takeaway
Vendors explicitly discourage large individual-target lists. LaunchDarkly cites roughly 10,000 individual targets per environment as a performance threshold and caps standard list segments at 15,000. Beyond that, it requires "larger list-based" (big) or synced segments backed by a persistent store. Unleash enforces hard limits (30 constraints per strategy, 250/1,000 values per constraint, 1,000 values per segment, 300 segments). The scalable model is attribute- or rule-based targeting plus hash-based percentage rollouts. Explicit per-user rows are reserved for a small number of edge cases, ideally with an expiry.

### Cited Findings
- "Do not target individual contexts unless absolutely necessary." Targeting more than 10,000 individual contexts in one environment can affect performance. "Large targeting payloads increase SDK initialization time." For large numbers of users it is "better to use big segments or target by attribute to ensure scalability". Acceptable uses are edge cases, short-lived troubleshooting with scheduled removal, and early adoption. — [LaunchDarkly: Targeting recommendations](https://launchdarkly.com/docs/guides/flags/targeting-recommendations)
- Smaller list-based segments hold "15,000 or fewer" contexts and also support rules. Larger list-based segments (formerly "big segments") are for "more than 15,000": single context kind, no targeting rules, and server-side SDKs need a persistent storage integration per environment. Synced segments support "massive numbers of targets", limited only by the persistent store. — [LaunchDarkly: Segment types](https://launchdarkly.com/docs/home/flags/segment-types)
- Unleash resource limits (Open Source / Enterprise): active flags 5,000 / 50,000; strategies per flag per environment 30; constraints per strategy 30; values per constraint 250 / 1,000; segments 300; segments per strategy 5; constraint values in a segment 1,000; environments 2 / 50. Most are overridable through `UNLEASH_*_LIMIT` environment variables, which is not recommended. — [Unleash: Resource limits](https://docs.getunleash.io/reference/resource-limits)
- Unleash advises avoiding long value lists because they increase payload size. — [Unleash: Activation strategies](https://docs.getunleash.io/reference/activation-strategies)
- LaunchDarkly expiring targets: individual targets (and segment members) can have a scheduled removal date, and a target can be scheduled for removal on only one variation per flag. — [LaunchDarkly API: Update expiring context targets](https://launchdarkly.com/docs/api/feature-flags/update-expiring-context-targets-on-feature-flag)

### Inferences
- Per-user override rows scale as O(users × flags) in storage. They also have to be loaded or queried per evaluation, which defeats in-memory local evaluation, and they leave stale rows ("flag debt"). Hash-based rollouts are O(1) in storage regardless of user count.
- Suggested guardrails, modeled on vendor limits: cap individual (User-scope) targets per flag per environment at a few thousand, and require an expiry (`EndsOnUtc`) on them. Use organization-level targeting or segments for cohorts. Introduce a separate membership table (a big-segment analogue, queried by key) only for very large explicit lists.
- Organization-scoped rows scale with the number of tenants, not users, so they are a reasonable explicit-target unit in B2B. They still benefit from a deterministic ordering rule and a cap.

### Gaps
- No vendor-published hard maximum for LaunchDarkly larger list-based or synced segments (the docs say they are limited by the persistent store).
- Flagsmith limits on identity overrides or segments were not found on the pages fetched.

## Time-based activation (schedules)

### Takeaway
Platforms model time in three ways: (a) evaluation-time conditions (Microsoft `TimeWindow` filter with recurrence, Unleash `DATE_AFTER`/`DATE_BEFORE` constraints on `currentTime`, flagd `$flagd.timestamp` in JsonLogic); (b) control-plane scheduled changes that mutate the flag configuration at a set time (LaunchDarkly scheduled changes, progressive rollouts, expiring targets); (c) time-ramped weights. The codebase's `StartsOnUtc`/`EndsOnUtc` matches pattern (a) and is closest to Microsoft's `TimeWindow` without recurrence.

### Cited Findings
- `Microsoft.TimeWindow` takes `Start` and/or `End`: with only `End` the feature is on until then, with only `Start` it is on after then. An optional `Recurrence` has a `Pattern` (`Daily`, or `Weekly` with an interval) and a `Range` (`NoEnd`, `EndDate`, `Numbered`). With recurrence, the End date defines the window duration, which can't exceed the recurrence interval. The time zone offset of `Start` applies to the recurrence. It is combined with other filters through `requirement_type: All`. — [MS Learn: .NET feature management reference](https://learn.microsoft.com/en-us/azure/azure-app-configuration/feature-management-dotnet-reference)
- Unleash `DATE_AFTER`/`DATE_BEFORE` constraints take a single value and require the `currentTime` context field. — [Unleash: Activation strategies](https://docs.getunleash.io/reference/activation-strategies)
- flagd weights can be expressions, "such as time-based ramps using `$flagd.timestamp` (Unix epoch seconds)". — [flagd: Fractional](https://flagd.dev/reference/custom-operations/fractional-operation/)
- LaunchDarkly scheduled changes "define and schedule changes to your flag's targeting rules for future points in time": timed on/off, adding or removing rules and segment targets, rule cleanup, and stepping a rollout (for example 20% → 35% → 50%). Recurring changes need one scheduled change per occurrence. They are available only on select plans. Progressive rollouts are recommended for ramps; with them "the flag variation that any particular customer encounters changes only once over the course of the rollout". — [LaunchDarkly: Scheduled changes](https://launchdarkly.com/docs/home/releases/scheduled-changes)
- LaunchDarkly supports expiration dates on individual targets and segment memberships. — [LaunchDarkly: Target with flags](https://launchdarkly.com/docs/home/flags/target); [LaunchDarkly API: expiring targets](https://launchdarkly.com/docs/api/feature-flags/update-expiring-context-targets-on-feature-flag)

### Inferences
- `StartsOnUtc`/`EndsOnUtc` on a rule or override is an evaluation-time condition; it gates the rule, and the rule is skipped outside the window. It should be documented as a half-open interval [Starts, Ends) in UTC, which matches Microsoft's from-inclusive range semantics. Evaluating it needs an injectable clock for testability.
- Progressive ramps are better modeled as a schedule of percentage steps (control plane) or a time-computed weight than as many rows. Because buckets are monotonic, a ramp never flips a user back and forth.

### Gaps
- How LaunchDarkly executes scheduled changes (a server-side job mutating the flag versus SDK evaluation) is not stated on the fetched page. It is presumed to be server-side because SDKs receive flag configuration only.
- GrowthBook and ConfigCat scheduling features were not researched in this session.
