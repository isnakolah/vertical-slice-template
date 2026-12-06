# Collections, pagination, filtering, resource naming, URL structure, IDs and multi-tenancy in URLs

Scope: how major HTTP APIs (Google AIP, Microsoft/Azure, Zalando, Stripe, GitHub, Slack, Shopify, JSON:API) design collections and URLs, compared against the template's current routes. Research date: 1 December 2026.

Sourcing note: facts marked **[spec, not re-fetched]** come from stable, well-known primary specs or API references that were not fetched in this session (because of the tool-call budget). The report writer should treat them as high-confidence but re-verify any exact quote before using it. Everything else was read from the cited page in this session.

Template baseline (from the assignment): `GET /api/todos?last=<id>&pageSize=..`, `GET /api/users?searchTerm=..`, `GET /api/users/{id}`, `PUT /api/users/permissions/{id}/activate`, `PUT /api/features/{featureId}/user/{userId}/toggle?targetState=true`, `POST /api/users/role`, `POST /api/organization/{organizationId}/user`, `GET /api/organization/{id}` (singular), `POST /organizations` (no `/api`), `POST /api/users/auth/login/email`, `PUT /api/users/auth/refresh`, `GET /api/users/me`. IDs are hashids. Paged envelope is `{ data, lastId, nextId, pageSize }`. Tenant comes from the JWT. JSON is camelCase.

## Pagination: cursor/keyset vs offset, response shapes, totals, page sizes, cursor encoding, invalid cursors

### Takeaway
Every major guideline requires that collections be paginated from day one, because adding it later breaks clients. They prefer opaque, server-issued cursors over offsets, and they avoid or make optional any total count. The shapes differ (a token field in the body for Google, Slack and Stripe; a `nextLink` URL for Azure and JSON:API; a `Link` header for GitHub and Shopify), but all of them signal the end of the list by omitting the next pointer or leaving it empty, never by returning a short page. On page size, the common practice is to silently lower an oversized request to the maximum and to reject only negative or invalid values.

### Cited Findings

**Google AIP-158 (Pagination) and AIP-132 (List)**
- Request fields: `page_size` (int32) and `page_token` (string) "must not be required"; the response has `next_page_token`; `total_size` (int32) "may" be provided and "may be an estimate" (the API should document that). An optional `skip` counts resources, not pages. — [AIP-158](https://google.aip.dev/158)
- AIP-132 makes it a requirement for list methods: `page_size` and `page_token` "must" be on all list requests, and `next_page_token` "must be set if there are subsequent pages, and must not be set if the response represents the final page." — [AIP-132](https://google.aip.dev/132)
- Page size: if it is unspecified or 0, the API picks a documented default and "must not return an error". If it is above the maximum, the API "should coerce down to the maximum permitted page size". If it is negative, the API "must send an INVALID_ARGUMENT error". The API "may return fewer results than the number requested (including zero results)". AIP-158 sets no numeric default or maximum; the 50/1000 in its example are only illustrative. — [AIP-158](https://google.aip.dev/158)
- An empty `next_page_token` is "the only way to communicate 'end-of-collection'". When the server cannot tell whether it has reached the end in time, it "must provide a next_page_token". — [AIP-158](https://google.aip.dev/158)
- Tokens "must be opaque (but URL-safe) strings, and must not be user-parseable". "Base-64 encoding an otherwise-transparent page token is not a sufficient obfuscation mechanism." Tokens "must not provide any form of authorization", so authorization must run on every request. — [AIP-158](https://google.aip.dev/158)
- Expiry: APIs "may expire page tokens a reasonable time after they have been sent", with three days given as a rule of thumb. AIP-158 does not name an error code for an invalid or expired token. — [AIP-158](https://google.aip.dev/158)
- Changing parameters between pages: a new `page_size` "must" be honored. If any other argument differs from the first request, the API "should send an INVALID_ARGUMENT error". — [AIP-158](https://google.aip.dev/158)
- Backward compatibility: pagination has to be present from the start, because adding it later is breaking, and it must be "actually implemented with a non-infinite default value". Responses "must not" be streamed. — [AIP-158](https://google.aip.dev/158)

**Microsoft Azure REST API Guidelines (vNext)**
- Shape: a list response "DO" return an object with a top-level array (`#collections-response-is-object`), named `value` unless a better name exists (`#collections-response-array-name`, SHOULD). It "DO" returns `nextLink` as an absolute URL (`#collections-include-nextlink-for-more-results`). On the last page `nextLink` is omitted entirely (`#collections-no-nextlink-on-last-page`), never `null` (`#collections-nextlink-value-never-null`), and `nextLink` carries every required query parameter, including `api-version` (`#collections-nextlink-includes-all-query-params`). — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Paging: support server-driven paging if a collection could grow large, because "adding paging later is a breaking change" (`#collections-support-server-driven-paging`, SHOULD). Document that items may be skipped or duplicated across pages (`#collections-document-pagination-reliability`, DO). Use the same filter and sort on every page (`#collections-consistent-options-with-pagination`). — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Optional client parameters: `top` (integer, minimum 1), `skip` (integer, default and minimum 0), and `maxpagesize` (optional integer with a collection-appropriate default; the server must document that it may return fewer items). The only continuation mechanism described is the opaque `nextLink`. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Totals: "YOU SHOULD NOT" return a count of all objects in the collection, because it may be expensive to compute (`#collections-avoid-count-property`). — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Microsoft Graph (OData) uses `@odata.nextLink` with `$top` and a server-issued `$skipToken`, and offers `$count=true` as an opt-in. **[spec, not re-fetched]** — [Microsoft Graph paging](https://learn.microsoft.com/en-us/graph/paging)

**Zalando RESTful API Guidelines**
- #159 "MUST support pagination", "to protect the service against overload". — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- #160 "SHOULD prefer cursor-based pagination, avoid offset-based pagination". Cursors are more efficient at high data volumes and on NoSQL stores. Offset is more familiar and is the only option when clients must jump to an arbitrary page, but it can produce duplicates or gaps when data changes between requests. The cursor is opaque, and clients must not inspect or construct it. It "usually encodes (encrypts) the page position", together with the direction and the applied filters, or a hash over them. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- #161 "SHOULD use pagination links" and #248 "SHOULD use pagination response page object". The page object has `self`, `first`, `prev` (omitted on the first page), `next` (omitted on the last page), `last`, `items` (the array) and `query` (the applied filters, used for GET-with-body). — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- #254 "SHOULD avoid a total result count": counts are costly on complex queries, grow more expensive with data volume, and are hard to remove once clients depend on them. If a client needs one, it can opt in with `Prefer: return=total-count`. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- #137 lists the conventional query parameters: `q`, `sort`, `fields`, `embed`, `offset`, `cursor`, `limit`. — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)

**Stripe**
- A list response is `{ "object": "list", "url": "/v1/customers", "has_more": bool, "data": [...] }`, where `has_more: false` means "this set comprises the end of the list". — [Stripe pagination](https://docs.stripe.com/api/pagination)
- Parameters: `limit` (1 to 100, default 10), `starting_after=<object id>` and `ending_before=<object id>`. These two "are mutually exclusive", their cursors are object IDs, and results come back in reverse chronological order. Stripe offers no total count. Client libraries provide auto-pagination helpers. — [Stripe pagination](https://docs.stripe.com/api/pagination)
- The `/v2` namespace uses "a different pagination interface" from v1. — [Stripe pagination](https://docs.stripe.com/api/pagination)

**GitHub**
- Pagination uses the `Link` response header with `rel="next"`, `"prev"`, `"first"` and `"last"`. `prev` is absent on the first page, `last` "won't be included if it can't be calculated", and the header is absent when everything fits on one page. Clients "can use the URLs from the `link` header" to fetch further pages. — [GitHub docs](https://docs.github.com/en/rest/using-the-rest-api/using-pagination-in-the-rest-api)
- `per_page` has a maximum of 100 on most endpoints. A larger value is "automatically reduced to the maximum" without an error. Endpoints use `page`, `before`/`after` or `since`, which varies by endpoint. — [GitHub docs](https://docs.github.com/en/rest/using-the-rest-api/using-pagination-in-the-rest-api)
- The `Link` header format and the registered relations `next`, `prev`, `first` and `last` are defined by RFC 8288 (Web Linking) and the IANA link-relation registry. **[spec, not re-fetched]** — [RFC 8288](https://www.rfc-editor.org/rfc/rfc8288)

**Slack**
- Parameters are `cursor` and `limit`. The recommended limit is 100 to 200, and the maximum is 1000 ("subject to change and may vary per method"). Invalid limits are adjusted rather than rejected. — [Slack pagination](https://docs.slack.dev/apis/web-api/pagination)
- The next pointer is `response_metadata.next_cursor`. The end is an empty string, and null or missing also mean the end. "Don't infer completion from receiving fewer results than `limit`." — [Slack pagination](https://docs.slack.dev/apis/web-api/pagination)
- "Cursors expire and are meant to be used within a reasonable amount of time", so clients should not store them for hours or days. A malformed, wrongly encoded or too-old cursor returns the error `invalid_cursor`. Slack calls the older `page`/`count` paging "archaic". — [Slack pagination](https://docs.slack.dev/apis/web-api/pagination)

**Shopify REST**
- Pagination uses the `Link` header with `page_info` and `rel` set to `next` or `previous`. `limit` defaults to 50 with a maximum of 250. "Any request that sends the `page` parameter will return an error", which means page numbers were removed. — [Shopify](https://shopify.dev/docs/api/usage/pagination-rest)
- A request with `page_info` "can't include any other parameters except for `limit` and `fields`", so filters go on the first request only. `page_info` "can't be modified and must be used exactly as it appears". Link URLs are "temporary" and should not be saved. — [Shopify](https://shopify.dev/docs/api/usage/pagination-rest)

**JSON:API**
- The links object has `first`, `last`, `prev` and `next`, and unavailable links "MUST either be omitted or have a `null` value". The `page[...]` query parameter family is reserved for pagination, and the spec is "agnostic about the pagination strategy" (examples: `page[number]`/`page[size]` and `page[cursor]`). — [JSON:API](https://jsonapi.org/format/)

### Inferences
- Consensus requirements across the sources:
  1. Paginate every collection from version 1.
  2. Use an opaque, server-issued continuation value.
  3. Signal the end by omitting or emptying the next pointer.
  4. Never require clients to infer the end from a short page.
  5. Silently lower an oversized page size to the maximum, and reject only negative or invalid values.
  6. Keep filters and sort fixed across pages.
  7. Run authorization on every page request.
- **Template gap: cursor encoding.** The template's `?last=<id>` is keyset pagination in substance, which matches Stripe's `starting_after=<id>`. But AIP-158 and Zalando #160 say the cursor should be opaque and should encode the sort position plus the filters. A raw last ID only works for a single fixed sort order (ID). It stops working once `sort` options exist, because then the cursor must carry the sort key value as well as the ID.
- **Template gap: envelope fields.** The envelope's `lastId`/`nextId` exposes the mechanism. The common practice is one opaque field that is absent at the end: `nextCursor`/`nextPageToken`, or a `next` link (Azure `nextLink`, Zalando `next`, JSON:API `links.next`). A boolean is optional; Stripe uses `has_more`.
- **Template gap: echoed page size.** Echoing `pageSize` is harmless, but no major API requires it.
- Defaults and maximums seen: Stripe 10/100, GitHub ?/100, Shopify 50/250, Slack 100-200 recommended/1000. A default of 20 to 50 with a maximum of 100 falls squarely within this range.
- Invalid or expired cursor: Google points to `INVALID_ARGUMENT`, which maps to HTTP 400. Slack returns the explicit error `invalid_cursor`. A 400 problem response with a specific error code (for example `invalid_cursor`) is the consistent choice, and it fits the template's errors-as-values model as a named error.
- Totals: Azure (SHOULD NOT), Zalando (#254 SHOULD avoid), Stripe (none) and Google (`total_size` optional and may be an estimate) all point the same way. If the template needs a total, it should be opt-in.

### Gaps
- Stripe v2 list pagination fields (believed to be `next_page_url`/`previous_page_url`) were not verified this session.
- GitHub's default `per_page` (commonly 30) is not stated on the fetched page.
- I found no source that states a single industry-standard default page size.

## Filtering and sorting conventions

### Takeaway
Three styles exist: (1) a single expression-language parameter (Google `filter`, OData `$filter`, Azure `filter`); (2) simple named query parameters per field, plus `sort` with a `-` prefix for descending (JSON:API, Zalando, Stripe, GitHub); and (3) a free-text `q` or `search` parameter. For a template, styles (2) and (3) are the low-cost, widely understood choice. All guidelines require an error, not silent ignoring, for unsupported fields, operators or parameters.

### Cited Findings
- **Google AIP-160 (filter syntax):**
  - A request "should have exactly one filtering field, `string filter`".
  - Operators: `AND`, `OR` ("the `OR` operator has higher precedence than `AND`"), `NOT`/`-`, `=`, `!=`, `<`, `>`, `<=`, `>=`, `.` for traversal, `:` for "has", and documented `call(arg...)` functions.
  - Fields "must exist on the filtered schema", and an invalid filter "should error with `INVALID_ARGUMENT`".
  - [AIP-160](https://google.aip.dev/160)
- **Google AIP-132 (`order_by`):**
  - Syntax is a comma-separated field list (`"foo,bar"`), ascending by default, with a `desc` suffix for descending. Subfields use dots.
  - Add ordering or filtering "only if there is an established need", because removing it later is breaking.
  - Soft-deleted items are excluded by default and included with `show_deleted`.
  - [AIP-132](https://google.aip.dev/132)
- **Azure:**
  - `filter` (MAY) and `orderby` (MAY). The guideline notes that `orderby` is unusual because it is expensive.
  - Return errors for an unsupported filter operator (`#collections-filter-unknown-operator`), an unsupported sort field (`#collections-orderby-unsupported-field`) and any unknown query parameter (`#collections-error-on-unknown-parameter`).
  - Query parameter names are case-sensitive and camelCase (`#http-query-names-casing`). "DO NOT" prefix query options with `$` (`#collections-query-options-no-dollar-sign`). This departs from classic OData `$filter`/`$orderby`/`$top`.
  - [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- **JSON:API:**
  - `sort` is comma-separated, ascending by default, and a `-` prefix "MUST be descending" (`GET /articles?sort=-created,title`). An unsupported sort "MUST return `400 Bad Request`".
  - The `filter[...]` family is reserved, and the spec is agnostic about filter strategy.
  - Custom query parameters should contain a capital letter (camelCase) so they fall outside the reserved lowercase family.
  - [JSON:API](https://jsonapi.org/format/)
- **Zalando:**
  - #137 conventional names: `q` (free-text search), `sort`, `fields`, `embed`, `offset`, `cursor`, `limit`.
  - #130 "MUST use snake_case (never camelCase) for query parameters". Zalando's casing conflicts with Azure's camelCase rule.
  - [Zalando](https://opensource.zalando.com/restful-api-guidelines/)

### Inferences
- `searchTerm` is non-standard. `q` (Zalando #137, also GitHub search) or `search` are the recognized names.
- `sort=-createdOn,name` (JSON:API style) is the most recognizable simple-sort syntax.
- **Query parameter casing.** For a camelCase JSON API, Azure's camelCase rule is a better fit than Zalando's snake_case. Whichever the template picks, it should be consistent and documented.
- **Strict parameter handling.** Unknown parameters, fields or operators should return a 400 problem response (Azure, JSON:API and AIP all agree). This is also a natural fit for the template's errors-as-values model.
- **Filters and the cursor.** The cursor should bind to the filters that were applied (Zalando #160, AIP-158 INVALID_ARGUMENT on changed args, Shopify forbids filters with `page_info`). The template can either encode the filters in the cursor, or reject a request whose filters differ from the ones the cursor was issued for.

### Gaps
- GitHub's and Stripe's specific filter and sort parameter conventions were not fetched this session.

## Resource naming and URL structure (plural nouns, nesting, "me", /v1 and /api prefixes, casing)

### Takeaway
Every source requires plural collection nouns used consistently, path segments that are kebab-case or camelCase, and shallow nesting (three levels at most). A "me" alias for the caller is endorsed by Google (`users/me`) and widely used (GitHub uses `/user`), on the condition that responses carry canonical IDs. Versioning is the one area where the guides disagree: Stripe and Google put `/v1` in the path, while Azure (a query parameter) and Zalando (a media type) forbid path versions. Zalando also advises against `/api` as a base path.

### Cited Findings
- **Plural names:**
  - Google AIP-122: collection identifiers "must be the plural form", camelCase, matching `/[a-z][a-zA-Z0-9]*/`. They must not coin plurals (no "infos").
  - Zalando #134: "MUST pluralize resource names".
  - Azure: collection names must be unabbreviated and pluralized (`#http-url-pattern`).
  - Sources: [AIP-122](https://google.aip.dev/122); [Zalando](https://opensource.zalando.com/restful-api-guidelines/); [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- **Path structure:**
  - AIP-122: paths alternate collection and ID segments (`publishers/123/books/les-miserables`), and collection identifiers must be unique within one name.
  - AIP-122 nested collections "should use the less-redundant form" (`users/x/events/y` rather than `userEvents`).
  - Responses must use the canonical name, and resources "must not expose tuples, self-links, or other forms of resource identification".
  - Source: [AIP-122](https://google.aip.dev/122)
- **Casing:**
  - Zalando #129: "MUST use kebab-case for path segments".
  - Azure `#http-url-casing`: kebab-case (preferred) or camelCase. Path segments are case-sensitive and a mismatch returns 404 (`#http-url-case-sensitivity`).
  - Zalando #136: no empty segments and no trailing slashes.
  - Sources: [Zalando](https://opensource.zalando.com/restful-api-guidelines/); [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- **Nesting:**
  - Zalando #147: "SHOULD limit number of sub-resource levels" (three or fewer). #145 "MAY consider using (non-) nested URLs". #146 "SHOULD limit number of resource types".
  - Source: [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- **Aliases:**
  - AIP-122 gives `users/me` as the example. APIs "may provide programmatic aliases", but "all data returned from the API must use the canonical resource name".
  - GitHub uses `GET /user` for the authenticated user, and `/user/repos`, `/user/starred` and so on for the caller's resources. **[spec, not re-fetched]**
  - Sources: [AIP-122](https://google.aip.dev/122); [GitHub Users API](https://docs.github.com/en/rest/users/users)
- **Prefixes and versioning:**
  - Zalando #135: "SHOULD not use /api as base path". #115: "MUST not use URL versioning". #114: "MUST use media type versioning". #113: "SHOULD avoid versioning".
  - Azure: an `api-version` query parameter is required on every operation, using `YYYY-MM-DD` values (`#versioning-api-version-query-param`). "DO NOT" put a version segment in the path (`#versioning-no-version-in-path`). A missing version returns 400 `MissingApiVersionParameter`.
  - Google AIP HTTP mappings use a `/v1/` path prefix (as in `/v1/{parent=publishers/*}/books`), and Stripe uses `/v1` and `/v2`.
  - Sources: [Zalando](https://opensource.zalando.com/restful-api-guidelines/); [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [AIP-132](https://google.aip.dev/132); [Stripe](https://docs.stripe.com/api/pagination)
- **URL length:**
  - Azure: return `414 URI Too Long` beyond 2083 characters.
  - Source: [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)

### Inferences
- **Inconsistent singular/plural.** The template mixes singular and plural (`/api/organization/{id}` vs `POST /organizations`), and one route lacks the `/api` prefix. These are direct violations of the plural and consistency rules in all three guides. Recommended forms: `/organizations`, `/organizations/{id}`, `/users`, `/todos`.
- **Sub-collection naming.** `POST /api/organization/{organizationId}/user` should be a plural sub-collection: `POST /organizations/{organizationId}/members` (or `/users`), or a flat `/memberships` resource.
- **Nested `auth` and `permissions` under `/users`.** These routes (`/api/users/auth/login/email`, `/api/users/permissions/{id}/activate`) suggest a user-scoped sub-resource where none exists. Here `{id}` is a permission's ID placed after the collection `users`, which breaks the collection/ID alternation of AIP-122.
- **`/users/me`** is well supported (Google `users/me`, GitHub `/user`). Keep it, and make sure the response carries the canonical `id`.
- **`/api` prefix.** It is optional. Zalando argues against it, but it is common practice for apps that share a host with a SPA. If kept, apply it to every route.
- **Version prefix.** A `/v1` prefix is common practice (Stripe, Google). It is not a universal requirement, since Azure and Zalando forbid it. The template should pick one versioning mechanism deliberately.

### Gaps
- The Zalando "me" or user-scoped resource rule was not located in the fetched excerpts.
- I did not verify whether Microsoft Graph's `/me` is documented as an alias of `/users/{id}`, although it is widely known to be.

## Custom actions and state changes (toggles, activate, method choice, idempotency)

### Takeaway
Use standard methods first (PATCH a field, or PUT/DELETE a sub-resource). When an operation is truly imperative, both Google and Azure define a colon-verb custom method, `POST /resources/{id}:verb`, while Stripe uses a sub-path verb, `POST /v1/x/{id}/cancel`. Both forms use POST. GitHub models boolean relationships ("starred", "following") as sub-resources toggled with PUT (on) and DELETE (off), which is naturally idempotent. A `PUT .../toggle?targetState=true` mixes these styles: it is a verb in the path, the target state is in the query string, and PUT is used for something that is not a full replacement.

### Cited Findings
- **Google AIP-136 (custom methods):**
  - The URI "must use a `:` character followed by the custom verb" (`/v1/{name=publishers/*/books/*}:archive`). The verb is camelCase and must match the RPC name.
  - Only GET and POST are allowed. `POST` "must be used if the method has side effects or mutates resources".
  - Names are verb + noun, with no prepositions and no standard verbs. Custom methods are only for "functionality that cannot be easily expressed with standard methods".
  - Declarative-friendly resources "usually should not use custom methods".
  - [AIP-136](https://google.aip.dev/136)
- **Azure:**
  - `/<resource-collection>/<resource-id>:<action>` (`#actions-url-pattern-for-resource-action`) and `/<resource-collection>:<action>` for collection actions.
  - "DO" use POST for any action (`#actions-use-post-method`), with a verb as the action name. "DO NOT" use actions where CRUD fits (`#actions-no-actions-for-crud`).
  - A synchronous success returns 200. User-supplied path values should not contain `:`, to avoid collisions.
  - [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- **Zalando:**
  - #141 "MUST keep URLs verb-free". #138 "MUST avoid actions — think about resources". #139 "SHOULD model complete business processes".
  - On idempotency: #229 "SHOULD consider to design POST and PATCH idempotent", #231 secondary key for idempotent POST, #230 "MAY consider to support Idempotency-Key header".
  - [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- **Stripe action sub-paths:** `POST /v1/payment_intents/{id}/confirm`, `/capture` and `/cancel`, and `POST /v1/invoices/{id}/finalize` and `/void`. Canceling a subscription is `DELETE /v1/subscriptions/{id}`, not a `/cancel` path. **[spec, not re-fetched]** — [Stripe API reference](https://docs.stripe.com/api/payment_intents/confirm)
- **GitHub toggles:** `PUT /user/starred/{owner}/{repo}` stars and `DELETE /user/starred/{owner}/{repo}` unstars, and `PUT`/`DELETE /user/following/{username}` follow and unfollow. These return 204, and a `GET` on the same path checks state (204 or 404). **[spec, not re-fetched]** — [GitHub Starring API](https://docs.github.com/en/rest/activity/starring)
- RFC 9110 defines PUT and DELETE as idempotent and POST as not idempotent. **[spec, not re-fetched]** — [RFC 9110 §9.2.2](https://www.rfc-editor.org/rfc/rfc9110#section-9.2.2)

### Inferences
- Toggling a feature for a user has three standard-conforming models:
  - (a) A sub-resource: `PUT /features/{featureId}/users/{userId}` enables and `DELETE` disables. This is idempotent and mirrors GitHub.
  - (b) A field update: `PATCH /features/{featureId}/users/{userId}` with body `{ "enabled": true }`.
  - (c) Custom methods: `POST /features/{featureId}/users/{userId}:enable` and `:disable`.
- None of these keeps `toggle` plus `?targetState=`. A literal "toggle" (flip) is not idempotent, so retries flip the state again. This is the strongest argument for setting the state explicitly.
- `PUT /api/users/permissions/{id}/activate` should become either `POST /permissions/{id}:activate` (Google or Azure style) or `POST /permissions/{id}/activate` (Stripe style), or a `PATCH /permissions/{id}` with `{ "active": true }`.
- `POST /api/users/role` (assign a role) is better as a sub-collection: `PUT /users/{userId}/roles/{roleId}` and `DELETE` to remove (idempotent), or `POST /users/{userId}/roles`.
- **Colon syntax and ASP.NET Core.** Colon-verb paths are supported by the Google and Azure specs. Note for the writer: in ASP.NET Core route templates, a literal `:` inside a segment can conflict with route-constraint syntax. Whether a template like `{id}:activate` works in minimal APIs was not verified, so slash-verb (Stripe style) may be the pragmatic choice.

### Gaps
- I did not verify how ASP.NET Core minimal-API routing handles colon-suffixed segments.
- The Microsoft Graph action convention (`POST /resource/{id}/microsoft.graph.action` style) was not fetched.

## Auth endpoints (login, token, refresh, logout)

### Takeaway
The OAuth 2.0 conventions are POST to a single token endpoint, with `grant_type` selecting a password-style exchange or a refresh, and POST to a revocation endpoint for logout. RFC 7009 requires that the revocation endpoint return 200 even for unknown tokens. Refresh is a POST under OAuth. PUT is not used, because refresh mints a new token rather than replacing a resource at a known URI. Non-OAuth APIs often model login as `POST /sessions` (create) with `DELETE /sessions/current` (logout).

### Cited Findings
- RFC 7009 §2: revocation is "an HTTP POST request to the token revocation endpoint URL". The required parameter is `token`, and `token_type_hint` (`access_token` or `refresh_token`) is optional. The client authenticates as in RFC 6749 §2.3. — [RFC 7009](https://www.rfc-editor.org/rfc/rfc7009)
- RFC 7009 §2.2: the server responds 200 "if the token has been revoked successfully or if the client submitted an invalid token". An invalid token is not an error. — [RFC 7009](https://www.rfc-editor.org/rfc/rfc7009)
- RFC 7009 §2.1: when a refresh token is revoked, the server SHOULD also invalidate the access tokens from the same grant (if it supports access-token revocation). — [RFC 7009](https://www.rfc-editor.org/rfc/rfc7009)
- RFC 6749 §3.2: the client must use HTTP POST for access-token requests to the token endpoint. §6: refresh is a token-endpoint request with `grant_type=refresh_token` and `refresh_token=...`, and the server may issue a new refresh token (rotation). §5.2 defines errors such as `invalid_grant`, returned with 400. **[spec, not re-fetched]** — [RFC 6749](https://www.rfc-editor.org/rfc/rfc6749)
- Atlassian exposes tenant discovery as `GET api.atlassian.com/oauth/token/accessible-resources`, which lists the sites (cloudIds) a token can access. — [Atlassian community (staff answer)](https://community.atlassian.com/forums/Jira-questions/What-is-th-correct-URL-to-get-cloud-ID-in-jira/qaq-p/3218463)

### Inferences
- `PUT /api/users/auth/refresh` should be POST (OAuth §6, and refresh is non-idempotent under rotation).
- **Template gap: auth location.** Auth endpoints sit outside the user resource tree in all the conventions above. The template nests them under `/users`. Examples of the conventional placement:
  - `POST /auth/token`, or `POST /auth/login` with a `/auth/refresh` endpoint
  - `POST /auth/logout`, or `POST /auth/revoke`
  - `POST /sessions`, `POST /sessions/refresh`, `DELETE /sessions/current`
- `/login/email` encodes the credential type in the path. The OAuth convention puts it in the body (`grant_type`). A path-per-method layout is acceptable, but it should live under `/auth`.
- A logout or revoke endpoint should return success for an already-invalid token, mirroring RFC 7009 §2.2.

### Gaps
- Big-platform first-party login endpoints (non-OAuth) were not surveyed, so the `/sessions` pattern is cited as a common practice without a primary source in this session.

## IDs: opaque strings, prefixed IDs, UUID/ULID, sequential ints, hashids weaknesses

### Takeaway
The guidelines agree that IDs are opaque strings, compared case-sensitively and never parsed by clients. OWASP recommends random, unpredictable IDs as a BOLA mitigation. Hashids and Sqids are explicitly not security mechanisms: their own maintainers say the IDs decode back to the integers, so they reveal counts and do not protect against enumeration once the alphabet is known. Stripe-style type prefixes (`cus_`, `pi_`) are a readability and safety pattern that is common practice, not a standard.

### Cited Findings
- **Azure** `#json-field-values-id`: treat IDs as opaque strings compared case-sensitively, which clients only get, store and send. `#http-url-should-be-readable` (SHOULD) says to avoid UUIDs and %-encoding where possible. — [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- **Zalando** #174: "IDs must be opaque strings and not numbers". #144: "SHOULD only use UUIDs if necessary". — [Zalando](https://opensource.zalando.com/restful-api-guidelines/)
- **Google AIP-122:**
  - Server-generated IDs should have a documented format and upper bounds. User-specified IDs should follow RFC-1034 (lowercase letters, digits and hyphens, at most 63 characters), and uppercase should be avoided in IDs.
  - Every resource exposes its `name`.
  - [AIP-122](https://google.aip.dev/122)
- **OWASP API Security Top 10, API1:2023 (BOLA):**
  - The example scenario is `/shops/{shopName}/revenue_data.json`, where swapping the name exposes other shops' data.
  - Prevention: "Prefer the use of random and unpredictable values as GUIDs for records' IDs", and apply authorization "in every function that uses an input from the client to access a record".
  - [OWASP API1:2023](https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization)
- **Sqids (the Hashids successor) FAQ:**
  - "Generated IDs are not hashes and could be decoded back into numbers". The salt was removed because "There is no encryption of any kind".
  - Shuffling the alphabet "is by no means a technique to hide sensitive data".
  - IDs "might not be a good choice for user IDs, because once decoded, they could reveal your app's user count".
  - Decoding arbitrary strings can map to the same numbers, so re-encode to check that an ID is canonical. IDs are case-sensitive by default.
  - [Sqids FAQ](https://sqids.org/faq)
- **Stripe prefixed IDs** (Paul Asjes, Stripe, 2022):
  - Prefixes make IDs "human readable" (`pi_` means PaymentIntent). They make wrong-type IDs obvious (`cus_` passed where `acct_` was expected).
  - They enable polymorphic parameters, for example `payment_method` accepting PaymentMethod, Card or Source IDs without a separate type field.
  - Secret keys `sk_live_` and `sk_test_` enable leak scanning and prevent mixing environments.
  - Stripe stores IDs as strings with the prefix and has done so since about 2012.
  - [Stripe/DEV](https://dev.to/stripe/designing-apis-for-humans-object-ids-3o5a)
- **Stripe pagination cursors** are object IDs (`starting_after=obj_foo`), which shows that opaque IDs double as keyset cursors when the sort order is fixed. — [Stripe pagination](https://docs.stripe.com/api/pagination)

### Inferences
- **What hashids do and don't give the template.** They provide opaque-looking string IDs, which meets the Azure and Zalando "opaque string" rule at the wire level. But they are deterministic encodings of sequential integers. Anyone who learns the alphabet (for example from source code or a leaked config) can decode them, enumerate them and estimate record counts. Per OWASP, this means authorization checks on every ID are the real control, which ties into the tenant-filter work. Hashids are acceptable as cosmetics but are not a security boundary.
- **Non-canonical decodes.** The template should reject non-canonical decodes (re-encode and compare, per the Sqids FAQ) to avoid duplicate IDs aliasing the same row.
- **Alternatives.** If unpredictability matters, random IDs (UUIDv4, or time-ordered UUIDv7 or ULID for index locality) stored as the key or as a public-ID column are the alternatives. A Stripe-like type prefix (`usr_`, `org_`) can be layered on any of them. UUIDv7 (RFC 9562) and TypeID were not fetched this session; see Gaps.
- **Casing.** Hashids' mixed case conflicts with AIP-122's "avoid upper-case" advice, but satisfies Azure's case-sensitive comparison rule. Clients must not case-fold the IDs.

### Gaps
- RFC 9562 (UUIDv7), the ULID spec and the TypeID (jetify) spec were not fetched. Their properties (time-ordered, 128-bit, k-sortable; TypeID = prefix + base32 UUIDv7) are from background knowledge only.
- I found no primary source quantifying hashids decode attacks beyond the Sqids FAQ's own statements.

## Multi-tenancy in URLs (path, subdomain, header, token-implied)

### Takeaway
Large multi-tenant platforms that serve users belonging to several tenants put the tenant explicitly in the URL:
- GitHub: `/orgs/{org}/...`
- Google: `projects/{p}/...` parents
- Atlassian: `api.atlassian.com/ex/jira/{cloudId}/...`
- Azure: `<tenant>` in the URL pattern
- Slack and Shopify: a per-workspace or per-shop token or host

An explicit tenant makes the authorization target visible, keeps URLs canonical and cacheable per tenant, and lets one token act across tenants. Its cost is that it puts a client-supplied tenant ID on every request that must be authorized (BOLA). Implying the tenant from the token is simpler and safe from cross-tenant ID swapping, but it makes "switch organization" a token re-issue and makes the URLs ambiguous across tenants.

### Cited Findings
- **Azure:**
  - The URL pattern includes `<tenant>`, described as a regionally unique ID for isolation and billing (`#http-url-pattern`).
  - Return tenant URLs consistently, always as a UUID or always as one verified domain (`#http-url-return-consistent-form`).
  - A tenant-specific direct endpoint is allowed (`#http-direct-endpoints`, MAY).
  - [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- **Google AIP-122/132:**
  - Resources live under parents (`publishers/123/books/...`), and List takes a `parent` path variable (`GET /v1/{parent=publishers/*}/books`).
  - "A `parent` field must be included unless the listed resource is top-level."
  - [AIP-122](https://google.aip.dev/122); [AIP-132](https://google.aip.dev/132)
- **Atlassian:**
  - OAuth 2.0 (3LO) calls go to `https://api.atlassian.com/ex/jira/{cloudId}/rest/api/3/...`. The cloudId is discovered via `GET /oauth/token/accessible-resources`.
  - A known bug: `self` links omit the `/ex/jira/{cloudId}` segment, which shows the pitfall of mixing tenant-in-host and tenant-in-path URLs.
  - [Atlassian Jira REST intro](https://developer.atlassian.com/cloud/jira/platform/rest/v3/intro/); [Atlassian community](https://community.atlassian.com/forums/Jira-questions/What-is-th-correct-URL-to-get-cloud-ID-in-jira/qaq-p/3218463); [JRACLOUD-82818](https://jira.atlassian.com/browse/JRACLOUD-82818)
- **GitHub:**
  - Org-scoped resources live under `/orgs/{org}/...` (for example `/orgs/{org}/members` and `/orgs/{org}/repos`), and the caller's own resources live under `/user/...`.
  - One token can act across every org the user belongs to.
  - **[spec, not re-fetched]** [GitHub Orgs API](https://docs.github.com/en/rest/orgs/members)
- **Slack and Shopify:**
  - Slack Web API calls are scoped by the workspace of the token (with `team_id` parameters for org-wide apps).
  - Shopify scopes by host (`{shop}.myshopify.com/admin/api/...`).
  - **[spec, not re-fetched]** [Slack Web API](https://docs.slack.dev/apis/web-api/); [Shopify REST](https://shopify.dev/docs/api/usage/pagination-rest)
- **OWASP API1:2023:**
  - The tenant-in-path scenario `/shops/{shopName}/revenue_data.json` is the canonical BOLA example. Every client-supplied object or tenant ID must be authorized against the caller.
  - [OWASP API1:2023](https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization)
- Google AIP-158 says page tokens "must not provide any form of authorization", so tenant scope cannot be trusted from a cursor. — [AIP-158](https://google.aip.dev/158)

### Inferences
Trade-offs for the template, which currently takes the tenant from the JWT:
- **Token-implied (current):**
  - Pros: URLs are short. Clients cannot request another tenant by swapping a path segment, so cross-tenant BOLA via the URL is eliminated, though object IDs still need tenant filtering. It matches EF Core global tenant query filters.
  - Cons: a user in several orgs must re-issue or switch the token to change context. URLs are not globally canonical, because the same URL means different data per token, so shared caches must vary on Authorization. Logs and links are ambiguous. Tooling cannot express cross-tenant admin operations cleanly.
- **Explicit path (`/organizations/{orgId}/...`):**
  - Pros: aligns with GitHub, Google and Azure, makes the authorization target visible, supports multi-org users with one token, and keeps URLs canonical.
  - Cons: every request must check that the caller is a member of `{orgId}` and that the object belongs to `{orgId}`, which is a BOLA surface. It duplicates information already in the token, and the two can disagree, so the server must decide which one wins (typically the path, authorized against the token's memberships).
- **Template gap: mixed model.** The template currently mixes the two: `/api/organization/{organizationId}/user` puts the tenant in the path, while `/api/todos` takes it from the token. Either style is defensible, but the report should recommend one consistently. A common hybrid is token-implied for tenant-owned data, with `/organizations` and `/organizations/{id}` as top-level resources for organization management and membership.
- **Subdomain tenancy** (Shopify-style, `{tenant}.example.com`) suits white-label products but complicates CORS, TLS and local development. It is probably out of scope for a template.
- **Cursors and tenants.** Cursors should not encode or imply the tenant. Re-derive the tenant from auth on every page (AIP-158).

### Gaps
- I found no primary-source quantitative comparison (for example, incident data) of tenant-in-path vs tenant-in-token designs. The trade-offs above are reasoned from the cited guidelines and the OWASP scenario.
- Header-based tenancy (for example `X-Tenant-Id`) is used in practice but was not found in any of the major guidelines fetched, so treat it as uncommon in public APIs.
