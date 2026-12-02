# Cross-cutting HTTP API protocol conventions (versioning, idempotency, concurrency, PATCH, rate limits, tracing, caching, data formats, security headers)

Research date: 2026-12-01. Context: .NET 11 minimal-API template (multi-tenant, JWT bearer, EF Core + SQL Server rowversion available, OpenTelemetry with W3C traceparent, ASP.NET Core rate limiter on password endpoints, responses carry `timestamp`, errors carry `traceId`, no versioning/idempotency/ETags, full PUT updates, enums serialized as strings).

Status legend used below: **REQ** = normative requirement of a published standard (RFC/W3C REC); **DRAFT** = normative text in an unfinished IETF draft; **GUIDE** = rule in a provider style guide (Azure, Google AIP, Zalando); **PRACTICE** = what a major provider does.

## Standards status snapshot (as of December 2026)

### Takeaway
Of the IETF items asked about, only the Deprecation header has become an RFC (RFC 9745, March 2025). Idempotency-Key (-09) and RateLimit headers (-12) are still Working Group Internet-Drafts with no IESG state, both revised in November 2026. `traceresponse` is not part of any W3C standard.

### Cited Findings
- httpapi WG documents page lists: `draft-ietf-httpapi-idempotency-key-header-09` (2026-11-21, "I-D Exists; WG Document"), `draft-ietf-httpapi-ratelimit-headers-12` (2026-11-20, "I-D Exists; WG Document; httpdir Early review"). Published WG RFCs: RFC 9457 Problem Details (2023-07), RFC 9745 Deprecation header (2025-03), RFC 9727 api-catalog (2025-06), RFC 9652 Link-Template (2024-09), RFC 9264 Linkset. `draft-ietf-httpapi-rest-api-mediatypes-09` is expired (it was in WG Last Call). — [IETF Datatracker httpapi documents](https://datatracker.ietf.org/wg/httpapi/documents/)
- Idempotency-Key draft-09: expires 25 May 2027. No responsible AD or intended RFC status yet. — [Datatracker: idempotency-key-header](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/)
- RateLimit draft-12: intended Standards Track, expires 24 May 2027, no RFC number. An early HTTPDIR review of -10 was marked "Not ready". — [Datatracker: ratelimit-headers](https://datatracker.ietf.org/doc/draft-ietf-httpapi-ratelimit-headers/)
- W3C Trace Context Level 1 is a Recommendation and defines only the `traceparent` and `tracestate` request headers. Level 2 is a Candidate Recommendation Draft. — [W3C Trace Context](https://www.w3.org/TR/trace-context/); [Trace Context Level 2](https://w3.org/TR/trace-context-2)
- `traceresponse` appeared only in Level 2 editor's drafts (2020–2025) and "never reached a published version". http.dev reports the editors removed it in October 2025 in favor of a Server-Timing `trace` metric. — [http.dev traceresponse](https://http.dev/traceresponse). This comes from a secondary source only. I could not confirm the removal on a W3C page.

### Inferences
- Shipping `Idempotency-Key` and `RateLimit`/`RateLimit-Policy` today means adopting draft syntax. The RateLimit syntax has changed between drafts (see the rate-limiting section), so treat it as unstable and isolate it behind one middleware or helper.

### Gaps
- No W3C primary source confirming the October 2025 `traceresponse` removal was located.

---

## 1. Versioning: mechanisms, breaking-change rules, Deprecation/Sunset

### Takeaway
There is no single standard for versioning, and the major providers split four ways: a URL major version (Google `/v1`), a required date query parameter (Azure `api-version=YYYY-MM-DD`), a date-named header (GitHub `X-GitHub-Api-Version`, Stripe `Stripe-Version` with account pinning), and media-type versioning (Zalando, which prefers avoiding versions altogether). They largely agree on what counts as breaking: removing or renaming fields, changing types, adding required inputs, tightening validation, changing defaults, and removing enum values. Deprecation signalling is now standardized: `Deprecation` (RFC 9745) plus `Sunset` (RFC 8594).

### Cited Findings
**Mechanisms**
- Google AIP-185 (GUIDE): every API "must" include a major version, which is the first REST path segment. There are no minor or patch numbers ("`v1`, not `v1.0`, `v1.1`"). Channel-based versioning (`v1alpha`, `v1beta`) is recommended, and the stable channel "must not" have a stability suffix. Beta features should get a deprecation period of about 180 days before removal. Alpha may be removed at any time. — [AIP-185](https://google.aip.dev/185)
- Azure (GUIDE): "DO use a required query parameter named `api-version` on every operation" (#versioning-api-version-query-param). "DO use `YYYY-MM-DD` date values, with a `-preview` suffix" (#versioning-date-based-versioning). "DO NOT include a version number segment in any operation path" (#versioning-no-version-in-path). A missing or unknown version returns 400 with `MissingApiVersionParameter` or `UnsupportedApiVersionValue`. "DO NOT introduce any breaking changes" (#versioning-no-breaking-changes) unless the Stewardship Board approves. Previews stay in preview at most 1 year. `nextLink` and `operation-location` must carry `api-version`. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- GitHub (PRACTICE): header `X-GitHub-Api-Version: 2026-03-10`. Versions are named by release date. Supported versions are 2026-03-10 and 2022-11-28, which ends support on 2028-03-10. Requests without the header default to 2022-11-28. Previous versions are supported for at least 24 months. `Deprecation`/`Sunset` headers are sent near end of support. Retired versions return **410 Gone**. — [GitHub API versions](https://docs.github.com/en/rest/about-the-rest-api/api-versions)
- Stripe (PRACTICE): `Stripe-Version` header. If the header is absent, the request uses the account's default (pinned) version. Since 2024-09-30.acacia, Stripe ships monthly non-breaking versions plus two major (breaking) releases per year. The current version is `2026-11-18.endive`. Webhooks use the version pinned on the endpoint. — [Stripe Versioning](https://docs.stripe.com/api/versioning)
- Zalando (GUIDE): #113 SHOULD avoid versioning. #114 MUST use media type versioning. #115 MUST NOT use URL versioning. #116 MUST use semantic versioning in OpenAPI `info.version`. Only rule titles were captured; the bodies were truncated. — [Zalando RESTful API Guidelines](https://opensource.zalando.com/restful-api-guidelines/)
- .NET tooling: Asp.Versioning v10 (10.0.0 released 2026-04-21, latest seen 10.2.3 on 2026-08-22) is the first release to officially support .NET 10 and the built-in OpenAPI. Minimal APIs use `Asp.Versioning.Http` plus `Asp.Versioning.Mvc.ApiExplorer`, and the `Asp.Versioning.OpenApi` package was at RC as of April 2026. — [.NET Blog: API versioning in .NET 10](https://devblogs.microsoft.com/dotnet/api-versioning-in-dotnet-10-applications/); [NuGet Asp.Versioning.Http](https://www.nuget.org/packages/Asp.Versioning.Http/)

**What counts as breaking**
- Google AIP-180 (GUIDE) defines source, wire and semantic compatibility. It allows adding fields, methods, enums and enum values, but new fields must not be required and must default to prior behavior. Response enums may gain values but "should be documented and handled with caution". The following are breaking: adding required fields; removing or renaming anything; changing a field type even when wire-compatible; increasing a string max length; changing resource-name formats; changing a field's value format (even output-only); changing a static default; starting to serialize a previously omitted default; semantic changes; shrinking the default `page_size`. — [AIP-180](https://google.aip.dev/180)
- GitHub (PRACTICE) treats these as breaking: removing an operation; removing or renaming a parameter or response field; adding a required parameter or making an optional one required; changing a type; removing enum values; adding validation to an existing parameter; changing auth requirements. These are additive and ship to all versions: new operations, optional params and headers, response fields, response headers, and enum values. — [GitHub API versions](https://docs.github.com/en/rest/about-the-rest-api/api-versions)
- Azure (GUIDE) says "DO NOT remove values from your enumeration list" (#json-removing-enum-value-is-breaking). Adding top-level error codes "SHOULD NOT" happen without a version bump (#rest-add-codes-in-new-api-version). The `x-ms-error-code` values "are part of your API contract". — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando (GUIDE): #106 MUST NOT break backward compatibility. #107 SHOULD prefer compatible extensions. #108 MUST prepare clients to accept compatible extensions (tolerant reader). #111 OpenAPI is open for extension by default. #112 SHOULD use open-ended enumerations (`x-extensible-enum`). — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)

**Deprecation and Sunset**
- RFC 9745 (REQ, Proposed Standard, March 2025): §2.1 says `Deprecation` is an Item Structured Field whose value "MUST be a Date" (RFC 9651 §3.3.7), e.g. `Deprecation: @1688169599`. The date may be in the past or the future. §3 defines the `deprecation` link relation, e.g. `Link: <https://developer.example.com/deprecation>; rel="deprecation"; type="text/html"`. §4 says the `Sunset` value "MUST NOT be earlier than" the Deprecation date. §2.2 scopes the header to the resource identified by the response. §5 says deprecation does not change behavior. — [RFC 9745](https://www.rfc-editor.org/rfc/rfc9745.html)
- RFC 8594 (Informational): `Sunset: <HTTP-date>` plus a `sunset` link relation. Note the date-format mismatch: Sunset uses IMF-fixdate, Deprecation uses `@epoch`. RFC 9745 §4 shows `Sunset: Sun, 30 Jun 2024 23:59:59 UTC` alongside `Deprecation: @1688169599`. — [RFC 9745](https://www.rfc-editor.org/rfc/rfc9745.html); [RFC 8594](https://www.rfc-editor.org/rfc/rfc8594)
- Zalando #189 SHOULD add `Deprecation` and `Sunset` headers. #187 MUST reflect deprecation in the spec. #185/#186 cover client approval and consent. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- Azure uses its own `azure-deprecating` header ("<description> will retire on <date> (<url>)") and says clients are not expected to parse it. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)

### Inferences
- For a template whose clients are mostly first-party apps, a URL major version (`/v1`) plus a strict additive-change policy (AIP-180/GitHub lists) is the least machinery. Date-pinned versions (Stripe/GitHub) need per-version response transformation layers, which is a heavy cost for a template. Azure's query-parameter style is mandatory only inside Azure.
- Whatever mechanism is chosen, the breaking-change list should be written into repository docs. GitHub's list maps one-to-one onto client-visible contract rules in the project's issue format, which states adds/changes/no endpoint.
- Emit `Deprecation` (RFC 9745 syntax), `Sunset` and `Link rel="deprecation"` from endpoint metadata. Asp.Versioning has sunset-policy support, but I did not verify whether v10 emits RFC 9745 `@epoch` syntax (see Gaps).

### Gaps
- I did not confirm whether Asp.Versioning 10.x emits the `Deprecation` header in RFC 9745 structured-date format or in its older format.
- The bodies of Zalando #113–#115 (exact media-type versioning syntax) were truncated in the fetch.

---

## 2. Idempotency keys

### Takeaway
The `Idempotency-Key` header (IETF draft-09, not an RFC) codifies Stripe's pattern. The client sends a unique String key, typically a UUIDv4, on non-idempotent methods (POST, PATCH). The server stores the key with the first response and replays that response on retries. The draft recommends 400 for a missing key, 409 for a concurrent in-flight retry, and 422 for reuse with a different payload. Retention is server-defined and documented; 24 hours is the de facto norm (Stripe, Zalando).

### Cited Findings
- Draft-09 (DRAFT): Item Structured Field, value "MUST be a String" (RFC 9651). It targets non-idempotent methods (POST, PATCH per RFC 9110). Keys MUST be unique, MUST NOT be reused with a different payload, are opaque and match by exact value. UUID or similar is RECOMMENDED. Resources MAY expire keys and SHOULD publish the expiry policy. Resources MAY fingerprint the payload: a fingerprint mismatch makes the request fail, and without fingerprinting a reused key is treated as a duplicate. Errors (all SHOULD): **400** when the key is missing for an operation that requires it (with Problem Details RFC 9457 or a Link to docs); **422** when the key is reused with a different payload; **409** when a retry arrives while the original is still processing. Clients MUST correct the request before retrying, except after a 409. — [Datatracker: idempotency-key-header](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/)
- Stripe API v1 (PRACTICE): `Idempotency-Key` header, up to 255 chars, V4 UUID suggested, never put sensitive data (e.g. emails) in keys. Stripe saves "the status code and body of the first request … after endpoint execution begins". Retries return the saved response "including `500` errors". Keys can be pruned once ≥24h old, and a reused pruned key creates a new request. Stripe compares incoming parameters and errors on mismatch. Results are not saved if validation fails or the request conflicts with a concurrently executing one, so those requests can be retried. All POSTs accept keys; sending them on GET or DELETE "has no effect". API v2 instead re-drives failed or partial work to completion on retry. — [Stripe Idempotent requests](https://docs.stripe.com/api/idempotent_requests)
- Zalando (GUIDE): #229 SHOULD consider making POST and PATCH idempotent, via one of three patterns: `If-Match` conditional key (PATCH), a secondary key in the body (POST), or the `Idempotency-Key` header (POST/PATCH). #230 MAY support `Idempotency-Key`: store the key temporarily ("e.g. for 24 hours") with the response and an optional request hash, serve retries from the cache, and reject differing retries with **400**. The header definition says "Keys expire after 24 hours". #231 secondary-key retries "should fail with status code 409". — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- Azure (GUIDE): "DO ensure that _all_ HTTP methods are idempotent" (#http-all-methods-idempotent). Azure recommends OASIS Repeatable Requests v1.0 (`Repeatability-Request-ID`, `Repeatability-First-Sent`) for POST, with a tracked window of at least 5 minutes, and 501 if unsupported. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- RFC 9110 §9.2.2 (REQ) defines PUT, DELETE and the safe methods as idempotent. POST and PATCH are not idempotent by definition. — [RFC 9110 §9.2.2](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2.2)

### Inferences
- The status codes conflict: the IETF draft says 422 for a payload mismatch, Zalando says 400, and Stripe uses an error *type* (see Gaps). For a new template, the draft's 400/409/422 triad is the most defensible because it is the emerging standard.
- Multi-tenant scoping: store keys per (tenant, principal/client, key), not globally. Otherwise one tenant could replay or probe another's response. The draft's "match on exact value" does not address scoping. Stripe scopes per account implicitly.
- Storage design: a table with key, tenant, user, method+route, request fingerprint (hash of the canonical body), status (in-progress/completed), response status code, headers and body, created_at, and expires_at with a ≥24h TTL. Insert the "in-progress" row under a unique constraint before executing, so a concurrent duplicate gets 409. Writing the response row in the same EF Core transaction as the business write gives exactly-once semantics.
- Decide whether to cache 5xx. Stripe v1 caches them; the draft is silent. Not caching validation failures (as Stripe does) lets clients fix and retry with the same key.
- Fit with this repo's "errors are values" rule: missing, mismatched and in-flight keys should be distinct `Error` values mapped to 400/422/409 Problem Details.

### Gaps
- Stripe's exact HTTP status for parameter mismatch (believed to be 400 with `type: idempotency_error`) and for concurrent use (believed to be 409) was not verified on its error docs page this session.

---

## 3. Optimistic concurrency (ETag / If-Match / 412 / 428)

### Takeaway
The HTTP-native pattern is a REQ in RFC 9110: return `ETag` on reads and writes, have clients send `If-Match` on PUT, PATCH and DELETE, and return **412 Precondition Failed** on mismatch. **428 Precondition Required** (RFC 6585) lets a server demand `If-Match`. Google puts the etag in the resource body and returns ABORTED (409). Azure and Zalando use headers and 412. A SQL Server `rowversion` maps directly to a strong ETag (base64 or hex of the 8 bytes, quoted).

### Cited Findings
- RFC 9110 (REQ): §8.8.3 `ETag` is an opaque quoted string. `W/` marks a weak validator. §8.8.3.2: strong comparison requires both tags to be non-weak and identical, while weak comparison ignores `W/`. §13.1.1 `If-Match` uses *strong* comparison, and if the condition is false the server MUST NOT perform the method and responds 412, or 2xx if the change has already been applied. §13.1.2 `If-None-Match` uses weak comparison; for GET/HEAD a false condition yields **304**, and for other methods **412**. `If-None-Match: *` prevents overwriting an existing resource on create. §15.5.13 defines 412. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1)
- RFC 6585 §3 (REQ, Proposed Standard): **428 Precondition Required**, meaning "the origin server requires the request to be conditional", intended to prevent lost updates. — [RFC 6585](https://www.rfc-editor.org/rfc/rfc6585#section-3)
- Azure (GUIDE): "DO honor any precondition headers" (#condreq-support). For PUT, PATCH and DELETE, a failed `If-Match`/`If-None-Match` returns "412-Precondition Failed" (#condreq-behavior), and GET with a matching `If-None-Match` returns 304 (#condreq-for-read-behavior). "YOU SHOULD return an `ETag` with any operation returning the resource" (#condreq-return-etags). Azure prefers "a hash of the representation … rather than a last modified/version number" (#condreq-etag-is-hash), requires different ETags per representation/encoding (#condreq-etag-depends-on-encoding), and states ETags are "strongly preferred" over timestamps. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Google AIP-154 (GUIDE): optional `etag` string field in the resource body, quoted per RFC 7232, required for declarative-friendly resources. Weak etags must use `W/`, and APIs should document which kind they use. On mismatch the service returns **`ABORTED`** (HTTP 409); this changed from `FAILED_PRECONDITION`/400 on 2021-03-05. If no etag is sent, the service should allow the request, but services MAY require it and reject its absence with `INVALID_ARGUMENT`. Delete carries the etag on the request message. AIP-154 does not mention If-Match or 412. — [AIP-154](https://google.aip.dev/154)
- AIP-134: an etag on Update that mismatches "must fail with an `ABORTED` error", regardless of the update mask. — [AIP-134](https://google.aip.dev/134)
- Zalando #182 (MAY): ETag with `If-Match`/`If-None-Match`. The ETag may be a body hash, a last-modified hash or a version id. Failed `If-Match` returns 412, and `If-None-Match: *` on create returns 412 when the resource exists. #174 defines a common `etag` body field for embedded sub-resources. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- ASP.NET Core output caching supports ETag revalidation (304 on `If-None-Match`) automatically once a response sets `ETag`. — [Microsoft Learn: Output caching](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/output)

### Inferences
- Mapping to EF Core: expose the `rowversion` (EF `[Timestamp]`/`IsRowVersion()`, a `byte[]`) as `ETag: "<base64url>"`. On PUT/PATCH/DELETE, parse `If-Match`, set it as the entity's original concurrency value, and map `DbUpdateConcurrencyException` to 412 Problem Details through an `[ErrorAdapter]`, as this repo's AGENTS.md requires. A rowversion changes on any column update, so it is a *strong* validator for the stored row. If the JSON representation also depends on other things (joins, per-user projection, tenant), consider a weak ETag or a hash of the representation, as Azure recommends.
- Choosing between 412 and 409: the HTTP header approach (`If-Match`) gives 412 (RFC 9110, Azure, Zalando). Google's body-field approach gives 409 because it is not an HTTP precondition. Supporting both (header and an `etag` body field, as Google and Zalando #174 do) helps clients that cannot set headers easily. If a body field mismatches, 409 is consistent with AIP-154.
- Returning 428 when `If-Match` is missing makes concurrency mandatory, which is a breaking change for existing clients. Introduce it as optional first, per Google's "should permit" default.

### Gaps
- No Microsoft Learn page on EF Core concurrency tokens was fetched this session. The `DbUpdateConcurrencyException`/rowversion behavior is from established EF Core docs ([EF Core concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)) but was not re-verified for EF Core 10/11.

---

## 4. Partial updates: PUT vs PATCH, Merge Patch vs JSON Patch, field masks

### Takeaway
The guides converge on PATCH with JSON Merge Patch (RFC 7396, `application/merge-patch+json`) for partial updates and keep PUT for full replace or upsert. Google discourages PUT because adding fields later makes full-replace semantics breaking. In Merge Patch, `null` means "remove/clear" and arrays are replaced wholesale. JSON Patch (RFC 6902) is the fallback when you need array-element operations or atomic test-and-set.

### Cited Findings
- RFC 7396 (REQ, Proposed Standard): a merge patch is a JSON document whose members replace target members. A member with value `null` removes the target member. Non-object patch values (including arrays) replace the target entirely, so you cannot patch individual array elements. Because `null` is reserved for removal, you cannot set a value to JSON null. Media type `application/merge-patch+json`. — [RFC 7396](https://www.rfc-editor.org/rfc/rfc7396)
- RFC 6902 (REQ): JSON Patch is an array of operations (`add`, `remove`, `replace`, `move`, `copy`, `test`) addressed by JSON Pointer (RFC 6901), applied atomically. Media type `application/json-patch+json`. — [RFC 6902](https://www.rfc-editor.org/rfc/rfc6902)
- RFC 5789 defines the PATCH method. RFC 9110 §9.3.4 says PUT replaces the target's state with the enclosed representation. — [RFC 5789](https://www.rfc-editor.org/rfc/rfc5789); [RFC 9110 §9.3.4](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.4)
- Azure (GUIDE): "DO create and update resources using PATCH [RFC 5789] with JSON Merge Patch" (#rest-patch-use-merge-patch). "DO use PUT with JSON for wholesale create/replace operations" (#rest-put-for-create-or-replace). With PUT, "any fields introduced in V2+ should be reset to their default values". The PATCH schema has the same fields with none required. "DO accept JSON fields with a null value only for a PATCH operation with a JSON Merge Patch payload" (#json-null-request-values), and null "instructs the service to delete the field". PATCH must not be an LRO. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Google AIP-134 (GUIDE): Update uses `PATCH`. PUT is "strongly discouraged because it becomes a backwards-incompatible change to add fields to the resource". There is an optional `update_mask` (FieldMask). If the mask is omitted, it is treated as all populated fields; an empty mask is a no-op; `*` means full replacement and must be implemented by the service. `allow_missing` enables upsert. The response returns the full resource. — [AIP-134](https://google.aip.dev/134)
- Zalando #148 (GUIDE): "choose one and only one of the following patterns per endpoint", in preference order: (1) JSON Merge Patch, (2) JSON Patch, (3) POST when neither fits. JSON Patch addresses arrays by index, not key. #149 says PATCH is not idempotent by default, and #229 recommends making it idempotent via `If-Match`. #123 makes Merge Patch the only exception to "null = absent". — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)

### Inferences
- The template's current full PUT has the AIP-134/Azure V2+ problem. When a field is added later, old clients sending PUT without it will reset it to its default. Moving updates to `PATCH` with `application/merge-patch+json`, and optionally keeping PUT for create-or-replace, fixes this.
- Implementation in .NET: System.Text.Json cannot natively distinguish "absent" from "null" when deserializing into a POCO. Merge Patch therefore needs either a `JsonElement`/`JsonNode`-based patch DTO or an `Optional<T>`-style wrapper per field. This interacts with the repo's `IValidatable` validators: "present-and-null" (clear) must be validated differently from "absent" (unchanged).
- An optional `If-Match` on PATCH makes it both conditional and safely retryable (Zalando #229), which reduces the need for an Idempotency-Key on PATCH.

### Gaps
- Built-in Merge Patch support in ASP.NET Core minimal APIs for .NET 11 was not researched. Historically only JSON Patch existed, via `Microsoft.AspNetCore.JsonPatch` and, from .NET 10, `Microsoft.AspNetCore.JsonPatch.SystemTextJson`. Verify before recommending.

---

## 5. Rate limiting headers

### Takeaway
The only *standardized* parts are 429 Too Many Requests (RFC 6585 §4) and `Retry-After` (RFC 9110 §10.2.3). The IETF `RateLimit`/`RateLimit-Policy` fields (draft-12, Nov 2026) are the emerging replacement for the de facto `X-RateLimit-Limit/Remaining/Reset` trio. The draft syntax has changed repeatedly and is not final. ASP.NET Core's limiter emits no headers by default and returns 503 unless configured.

### Cited Findings
- RFC 6585 §4 (REQ): **429 Too Many Requests**. The response MAY include `Retry-After`. — [RFC 6585 §4](https://www.rfc-editor.org/rfc/rfc6585#section-4)
- RFC 9110 §10.2.3 (REQ): `Retry-After` is either an HTTP-date or delay-seconds, usable with 503, 429 and 3xx. — [RFC 9110 §10.2.3](https://www.rfc-editor.org/rfc/rfc9110.html#section-10.2.3)
- draft-ietf-httpapi-ratelimit-headers-12 (DRAFT, 2026-11-20), all Structured Field Lists keyed by policy name:
  - `RateLimit-Policy` parameters: `q` (REQUIRED quota), `qu` (quota unit: "requests" default, "content-bytes", "concurrent-requests"), `w` (window seconds), `pk` (partition key, Byte Sequence).
  - `RateLimit` parameters: `a` (REQUIRED available quota), `w` (effective window), `pk`, `c` (cost of this request).
  - New `RateLimit-Partition` field declares the partition dimensions (registry: `user_id`, `client_id`, `method`).
  - Examples: `RateLimit-Policy: burst;q=100;w=60,"daily";q=1000;w=86400` and `RateLimit: "default";a=50;w=30`.
  - Servers "are not required to return RateLimit header fields in every response". Clients "MUST NOT assume" future responses carry them.
  - When both `RateLimit` and `Retry-After` are present, "the Retry-After field MUST take precedence". The fields are not tied to the status code.
  - Problem types: 429 for quota-exceeded, 503 for temporarily reduced capacity.
  - Appendix C only catalogs the legacy `X-RateLimit-*` headers.
  - Source: [draft-12 text](https://www.ietf.org/archive/id/draft-ietf-httpapi-ratelimit-headers-12.html); [Datatracker](https://datatracker.ietf.org/doc/draft-ietf-httpapi-ratelimit-headers/).
  - Internal inconsistencies in -12: §3.1.1 and Appendix A still mention `r=`, and the FAQ mentions "limit, remaining and reset". Earlier drafts (roughly -07 to -09) used `r` (remaining) and `t` (reset seconds) on `RateLimit`. -12 renamed these to `a` and `w` and added `c` and `RateLimit-Partition`. — [draft-12 text](https://www.ietf.org/archive/id/draft-ietf-httpapi-ratelimit-headers-12.html). The earlier-draft syntax is from my background knowledge, not verified this session.
- GitHub (PRACTICE): headers `x-ratelimit-limit`, `x-ratelimit-remaining`, `x-ratelimit-used`, `x-ratelimit-reset` (**UTC epoch seconds**) and `x-ratelimit-resource`. Exceeding a limit returns 403 or 429. For secondary limits, clients should honor `retry-after` if present, otherwise wait until `x-ratelimit-reset` when remaining is 0, otherwise wait at least 60s and back off exponentially. GitHub uses point costs: GET is 1 point and mutations are 5. — [GitHub rate limits](https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api)
- Zalando #153 (MUST): use 429 with either `Retry-After` ("prefer … a delay in seconds") or the `X-RateLimit-Limit/Remaining/Reset` trio, where Reset is "the relative time in seconds", unlike GitHub's epoch. The trio is "generally returned on every request". — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- OWASP: return 429 when clients send too fast. — [OWASP REST Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html)
- ASP.NET Core (docs for 11.0, updated 2026-11): the default rejection status is 503, so set `options.RejectionStatusCode = 429`. `OnRejected` is "the most common approach". The sample copies `MetadataName.RetryAfter` from the lease into the `Retry-After` header. In .NET 11, `FixedWindowRateLimiter` reports RetryAfter from the next window boundary, and `ConcurrencyLimiter` provides no RetryAfter. Counters are per instance and in memory, so with N instances the effective limit is N×. Partitioning on user-controlled input such as IPs or keys is a DoS and memory risk. — [Microsoft Learn: Rate limiting middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit)

### Inferences
- Minimum standards-based contract today: 429 plus `Retry-After` in delay-seconds, plus a Problem Details body (RFC 9457). Wire this in `OnRejected` and set `RejectionStatusCode = 429`.
- Optionally emit draft `RateLimit-Policy`/`RateLimit`, documented as "draft-ietf-httpapi-ratelimit-headers-12 syntax, subject to change". Avoid the `X-RateLimit-*` trio because GitHub (epoch) and Zalando (relative) disagree on the meaning of Reset.
- The built-in limiter does not expose "remaining" for all limiter types through public lease metadata, so emitting `RateLimit: a=` may require custom statistics (`RateLimiter.GetStatistics()`), especially for partitioned limiters. This is unverified.
- For multi-tenant fairness, partition by tenant id and user id from the validated JWT, not by IP or raw headers.

### Gaps
- I did not verify whether .NET 11 added built-in RateLimit header emission. The docs page fetched shows none.

---

## 6. Request IDs and trace context

### Takeaway
W3C `traceparent`/`tracestate` (REC) carries trace context on *requests*. There is no standard response header for it: `traceresponse` was never standardized. Providers return their own request-id header (`Request-Id` at Stripe, `x-ms-request-id` at Azure, `X-GitHub-Request-Id` at GitHub) and optionally echo a client-supplied correlation id. Including the trace or request id in error bodies is common practice.

### Cited Findings
- W3C Trace Context (REC): defines the `traceparent` (version-traceid-parentid-flags) and `tracestate` request headers. Level 2 is a Candidate Recommendation Draft. — [W3C Trace Context](https://www.w3.org/TR/trace-context/); [Level 2](https://w3.org/TR/trace-context-2)
- `traceresponse`: never in a published spec; reportedly removed in Oct 2025 in favor of a Server-Timing `trace` metric. — [http.dev traceresponse](https://http.dev/traceresponse) (secondary source)
- Azure (GUIDE): `x-ms-request-id` response header is "Required. Service generated correlation id … GUID", and the service "must ensure that this value is globally unique". `x-ms-client-request-id` (both directions) is "Optional. Caller-specified … GUID". If provided, the service "must include this in their log entries", and "it should not be assumed to be unique". The guidelines do not mandate echoing it. "DO follow the Azure SDK client guidelines for supporting telemetry headers and Open Telemetry", and `traceparent` appears in the header table. Azure also says "DO NOT use 'x-' prefix for custom headers, unless the header already exists in production" (#http-no-x-custom-headers) and "DO NOT fail a request that contains an unrecognized header". — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Stripe (PRACTICE): every response carries a `Request-Id` header, which is used in support and dashboard logs. — [Stripe Request IDs](https://docs.stripe.com/api/request_ids)
- Zalando #233 (MUST): support `X-Flow-ID`. Only the title was captured. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- Azure error correlation: `x-ms-error-code` header must equal the body's top-level `code` (#rest-error-code-header-and-body-match). — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)

### Inferences
- With OpenTelemetry already in place, the W3C trace-id (32 hex chars) is the natural single correlation key. Return it in a response header on *every* response, not just errors, and keep `traceId` in error bodies. Header-name options: a non-`x-` name like `Request-Id` (Stripe style, consistent with Azure's no-`x-` rule and RFC 6648), or `traceresponse`/Server-Timing, which is non-standard and not recommended.
- Accepting a client correlation header (e.g. `Client-Request-Id`) and logging it, without trusting it as unique (per Azure), helps support for mobile and SPA clients that cannot see server traces.
- Security: accepting an inbound `traceparent` from untrusted public clients lets them choose trace IDs and sampling. Many gateways restart the trace at the edge. This is a policy decision for the template, not covered by the sources above.
- ASP.NET Core's default ProblemDetails writer adds a `traceId` extension populated from `Activity.Current?.Id ?? HttpContext.TraceIdentifier`. `Activity.Id` is the full W3C id (`00-<trace>-<span>-<flags>`), not the bare 32-hex trace id, so header and body values may not match unless normalized. This comes from my knowledge of the ASP.NET Core source and was not verified this session.

### Gaps
- GitHub's `X-GitHub-Request-Id` was not fetched. Its existence is well known but uncited here.
- No primary W3C source confirmed the traceresponse removal or the Server-Timing `trace` syntax.

---

## 7. Caching for authenticated JSON APIs

### Takeaway
For authenticated, per-user or per-tenant JSON, default to `Cache-Control: no-store` (OWASP) or `private` with revalidation. Use `ETag` + `If-None-Match` → 304 where bandwidth matters. RFC 9111 already prevents shared caches from reusing responses to requests carrying `Authorization` unless the response explicitly allows it. ASP.NET Core output caching skips authenticated requests by default.

### Cited Findings
- RFC 9111 §3.5 (REQ): a shared cache MUST NOT reuse a response to a request with an `Authorization` header unless the response contains `public`, `s-maxage` or `must-revalidate`. §5.2.2.5 `no-store` means caches MUST NOT store any part of the response. §5.2.2.7 `private` means shared caches MUST NOT store the response, while private (browser) caches may. — [RFC 9111](https://www.rfc-editor.org/rfc/rfc9111.html#section-3.5)
- RFC 9110 §12.5.5 (REQ): `Vary` lists the request headers that select the representation. — [RFC 9110 §12.5.5](https://www.rfc-editor.org/rfc/rfc9110.html#section-12.5.5)
- RFC 9110 §13.1.2 / §15.4.5: `If-None-Match` on GET with a matching ETag returns **304 Not Modified**. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.2)
- OWASP (GUIDE): `Cache-Control: no-store` for API responses (it "does not stop application code from caching"). — [OWASP REST Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html)
- Azure: GET with matching `If-None-Match` returns 304 (#condreq-for-read-behavior), and Azure points to `cache-control` for finer control. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando #227 (MUST): document cacheable GET, HEAD and POST endpoints. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- ASP.NET Core output caching defaults: only 200, only GET/HEAD, no responses that set cookies, and "Responses to authenticated requests aren't cached". `UseOutputCache` must come after `UseAuthentication`/`UseAuthorization`. In .NET 11, `IOutputCachePolicyProvider` resolves policies dynamically, with the warning to "ensure the cache key varies by tenant". ETag/`If-None-Match` and `If-Modified-Since` revalidation is automatic once output caching is on. The default store is in-process MemoryCache; Redis (`AddStackExchangeRedisOutputCache`) is the shared option. — [Microsoft Learn: Output caching](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/output)

### Inferences
- Recommended default for this template: a middleware that sets `Cache-Control: no-store` on all API responses unless an endpoint opts in. For opted-in GETs, emit `Cache-Control: private, no-cache` plus `ETag` (from rowversion or a representation hash) and return 304 on `If-None-Match`, which saves bandwidth without risking cross-user reuse.
- `Vary: Authorization` is belt-and-braces. RFC 9111 §3.5 already protects shared caches, but `Vary` matters if any endpoint marks responses `public`. For multi-tenant apps, tenant is usually derived from the JWT, so server-side caches must key on tenant and user explicitly (per the .NET 11 doc warning).

### Gaps
- None material beyond verifying .NET 11 default `Cache-Control` behavior; I found no source on whether ASP.NET Core sets any Cache-Control by default.

---

## 8. Data formats

### Takeaway
The sources agree on RFC 3339 UTC timestamps with uppercase `T`/`Z`, civil dates as `YYYY-MM-DD`, string enums, never emitting `null` (null and absent mean the same thing except in Merge Patch), and decimal money with an ISO 4217 currency. They split on field-name casing (Azure and Google JSON use camelCase; Zalando uses snake_case), enum value casing (Google and Zalando use UPPER_SNAKE_CASE; Azure has no rule), timestamp naming (Google `create_time`/`createTime`, not past tense) and int64 encoding (ProtoJSON emits strings; Azure keeps integers within ±2^53).

### Cited Findings
**Timestamps, dates, durations**
- RFC 3339 §5.6 (REQ for formats that cite it): `date-time = full-date "T" full-time`, with offset `Z` or `±hh:mm`. — [RFC 3339](https://www.rfc-editor.org/rfc/rfc3339#section-5.6)
- Azure: "DO use RFC 3339 for date/time" (#json-date-time-is-rfc3339). Query format is `YYYY-MM-DDTHH:mm:ss.sssZ` with at most 3 fractional digits. Durations use fixed intervals with the unit in the property name (#json-durations-use-fixed-time-intervals, e.g. `timeoutInSeconds`). RFC 3339 intervals are allowed only for month-variable spans. Header dates use HTTP-date. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando #169 (MUST): RFC 3339 with uppercase `T` and `Z`. #255 (SHOULD): `date-time` for instants and `date` for day values. #127 (SHOULD): ISO 8601 durations and intervals. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- Google AIP-142: timestamp fields "should have names ending in `_time`, such as `create_time` or `update_time`" and "should not be named using the past tense (such as `published_time`, `created_time` …)". Durations use `google.protobuf.Duration`. Civil dates use `google.type.Date` with names ending `_date`. — [AIP-142](https://google.aip.dev/142)
- ProtoJSON: Timestamp is RFC 3339, "Z-normalized with 0, 3, 6 or 9 fractional digits". Duration is a string like `"1.5s"`. — [ProtoJSON format](https://protobuf.dev/programming-guides/json/)

**Enums**
- Google AIP-126: "All enum values must use `UPPER_SNAKE_CASE`". The first value should be `<ENUM>_UNSPECIFIED` (or a useful zero like `UNKNOWN`). Enums should document whether they are frozen. Enums should change rarely (about once a year); frequently changing sets should be documented strings. Don't use enums where a standard exists (language codes, media types). — [AIP-126](https://google.aip.dev/126)
- Zalando #240 (SHOULD): enum values as UPPER_SNAKE_CASE strings. #112 (SHOULD): open-ended lists via `x-extensible-enum`. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- Azure: "use extensible enumerations unless you are positive that the symbol set will NEVER change" (#json-use-extensible-enums). Document that new values may appear, may return values not defined for the api-version, and "DO NOT remove values". Field values are case-sensitive (#json-field-values-case-sensitivity). — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- ProtoJSON: enums are serialized by name, and parsers accept a name or an integer. — [ProtoJSON](https://protobuf.dev/programming-guides/json/)
- GitHub treats adding enum values as non-breaking and removing them as breaking. — [GitHub API versions](https://docs.github.com/en/rest/about-the-rest-api/api-versions)

**Null vs absent**
- Azure: "DO NOT send JSON fields with a null value from the service to the client" (#json-null-response-values). Missing and null "are identical". Null is accepted only in a Merge Patch, where it deletes. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando #123 (MUST): for optional properties, null and absent must mean the same thing, with Merge Patch the only exception. #122 (MUST): no `null` for booleans; use an enum (e.g. YES/NO/UNDEFINED) if a third state is needed. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- ProtoJSON: serializers should not emit `null`. Fields without presence at their default value should be omitted. Parsers accept `null` as "unset". — [ProtoJSON](https://protobuf.dev/programming-guides/json/)

**Numbers, IDs, money**
- ProtoJSON: int64/uint64 encode as "decimal string", and parsers accept a number or a string. — [ProtoJSON](https://protobuf.dev/programming-guides/json/)
- Azure: "DO use integers within the acceptable range of JSON number", i.e. IEEE-754 binary64, -2^53+1 to 2^53-1. Azure has no explicit int64-as-string rule. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando #171 (MUST): declare formats (`int32`, `int64`, `bigint`, `float`, `double`, `decimal`). #173 (MUST): Money object `{ amount (format decimal), currency (ISO 4217) }`, treated as closed (composition, not inheritance). — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)

**Naming**
- Azure: camelCase JSON field names (#json-field-name-casing), camelCase query parameters, kebab-case headers. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando #118 (MUST): snake_case (`^[a-z_][a-z_0-9]*$`). — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- Google AIP-140: proto fields use lower_snake_case and are mapped for JSON (ProtoJSON uses lowerCamelCase keys). Booleans "should omit the prefix 'is'" (`disabled`, not `is_disabled`). Use well-known abbreviations (`id`, `config`) and units in names (`distance_km`). No prepositions. — [AIP-140](https://google.aip.dev/140); [ProtoJSON](https://protobuf.dev/programming-guides/json/)
- AIP-126: a boolean's default must be `false`. — [AIP-126](https://google.aip.dev/126)

### Inferences
- The template already serializes enums as strings, which matches all sources. The remaining decisions are casing and extensibility. System.Text.Json's `JsonStringEnumConverter` with a naming policy can emit `camelCase` or `UPPER_SNAKE_CASE` (`JsonNamingPolicy.SnakeCaseUpper` exists since .NET 8). Document all enums as extensible, so clients must tolerate unknown values, and never remove values without a major version.
- Timestamps: emit `DateTimeOffset` normalized to UTC with `Z`. System.Text.Json writes `+00:00` for a `DateTimeOffset` with zero offset and `Z` only for a `DateTime` with Kind=Utc (not verified this session). A custom converter may be needed to guarantee `Z`. Use `DateOnly` → `YYYY-MM-DD` for civil dates.
- Naming: camelCase JSON (the ASP.NET Core default, and Azure/Google JSON) fits a .NET template. For timestamp names, Google's `createTime`/`updateTime` is principled, but `createdAt`/`updatedAt` is widespread; the key point is consistency. For the existing response-envelope `timestamp`, note that no guide recommends a per-response timestamp body field. HTTP already carries a `Date` header (RFC 9110 §6.6.1).
- Nulls: configure `JsonIgnoreCondition.WhenWritingNull` globally to follow Azure, Zalando and ProtoJSON. This also makes Merge Patch's null-means-clear unambiguous on input.
- IDs and large numbers: emit IDs as strings. This aligns with ProtoJSON int64 and protects JavaScript clients beyond 2^53, and GUID IDs are strings anyway. Money: decimal string, or decimal number with an explicit `format: decimal`, plus an ISO 4217 `currency` (Zalando #173).
- Booleans: prefer adjectives or state names without `is` (`active`, `enabled`, `disabled`) per AIP-140. Never make a boolean nullable (Zalando #122).

### Gaps
- No source states a universal "money as string" rule. Zalando says `decimal` format (a JSON number with format annotation). The string-vs-number choice for money is practice-dependent and unverified here.
- Did not fetch Microsoft Graph guidelines, which differ from the Azure guidelines.

---

## 9. Security headers and CORS basics for JSON APIs

### Takeaway
OWASP's REST cheat sheet sets the baseline: `Cache-Control: no-store`, `Content-Security-Policy: frame-ancestors 'none'`, a correct `Content-Type`, HSTS, `X-Content-Type-Options: nosniff`, and legacy `X-Frame-Options: DENY`. Validate request `Content-Type` (415) and `Accept` (406). Disable CORS unless needed and allowlist origins. Never put secrets in URLs.

### Cited Findings
- OWASP REST Security Cheat Sheet:
  - Response headers: `Cache-Control: no-store`, `Content-Security-Policy: frame-ancestors 'none'`, `Content-Type` matching the body, `Strict-Transport-Security`, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` (legacy, superseded by CSP frame-ancestors).
  - Request and response negotiation: require a supported `Content-Type` on requests with a body and return **415** otherwise. Return **406** when no acceptable response type exists, and don't echo `Accept` into `Content-Type`.
  - CORS: disable it if cross-origin calls aren't expected, and allow only specific origins when they are.
  - Secrets: no passwords, tokens or API keys in URLs.
  - Errors: generic messages, no stack traces.
  - Status codes: 201 with `Location`, 429 for rate limits. Don't return 200 with an empty body for an invalid key.
  - Source: [OWASP REST Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html)
- Azure: "DO NOT fail a request that contains an unrecognized header", and treat JSON field values as case-sensitive. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- RFC 9457 (Problem Details, Proposed Standard) is the httpapi WG's standard error format (`application/problem+json`), and the Idempotency-Key draft references it for error responses. — [IETF httpapi documents](https://datatracker.ietf.org/wg/httpapi/documents/); [Idempotency-Key draft](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/)
- httpapi WG `draft-ietf-httpapi-privacy-06`, "Protecting Credentials with HTTP APIs" (BCP), is in the RFC Editor queue as of 2026. — [IETF httpapi documents](https://datatracker.ietf.org/wg/httpapi/documents/)

### Inferences
- A single response-header middleware in the template can set `X-Content-Type-Options: nosniff`, `Cache-Control: no-store` (default), `Content-Security-Policy: frame-ancestors 'none'` and, behind TLS, HSTS via ASP.NET Core `UseHsts()`. Minimal APIs already return 415 for wrong body content types on JSON-bound parameters, but verify this for .NET 11.
- CORS: with JWT bearer (not cookies), CSRF risk is low. Still default to no CORS policy and configure origins per environment.

### Gaps
- Did not read the content of draft-ietf-httpapi-privacy-06 (credential protection BCP). It may contain normative guidance on API keys and tokens worth citing once published.
