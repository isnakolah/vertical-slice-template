# Success-response conventions in major HTTP APIs and published API guidelines

Research date: 2026-12-01. Context: the template wraps every success in `{"success": true, "data": ..., "message": "...", "errors": [], "timestamp": "..."}`, returns 200 with an empty body for delete/activate/deactivate/logout, returns a bare JSON string (`"Feature has been enabled"`) for feature toggles, and uses soft deletes.

Legend: **REQUIRES** = normative MUST/DO text in a spec or guideline. **Practice** = what a provider's documented API actually does.

## 1. Bare resource vs envelope: who wraps success bodies, and why

### Takeaway
No major guideline this research covered puts a generic `success`/`message`/`timestamp` envelope around success bodies. The common pattern is: a single resource comes back as the bare resource object. Collections come back as a JSON **object** that wraps the array, keyed `value`, `data`, or the resource name, alongside paging fields. The reason given is extensibility (and, historically, JSON hijacking), not success signalling. Three designs do use a top-level wrapper on purpose. JSON:API wraps in `data` so it can add `meta`, `links`, `included` and `errors` beside it. Slack's RPC-style Web API uses `ok`. Shopify REST (now legacy) uses a root key such as `{"product": ...}`.

### Cited Findings
**Microsoft Azure REST API Guidelines** (github.com/microsoft/api-guidelines, `azure/Guidelines.md`, vNext branch; change history lists entries as late as 2026-Oct-22)
- `http-return-resource` (DO): "DO return the state of the resource after a PUT, PATCH, POST, or GET operation with a `200-OK` or `201-Created`." The body is the resource itself, with no wrapper. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `rest-response-body-is-resource-schema` (DO): the same JSON schema is used for the PUT request and response, the PATCH response, the GET response, and the POST request and response on a path. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `collections-response-is-object` (DO): a list response is an object with a top-level array field. `collections-response-array-name` (SHOULD): name that field `value`. `collections-include-nextlink-for-more-results` (DO): include `nextLink`. `collections-avoid-count-property` (SHOULD NOT): don't return a total count. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `json-prefer-objects-over-arrays` (SHOULD): use JSON objects instead of arrays whenever possible. `json-null-response-values` (DO NOT): don't send null-valued fields; omit them. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)

**Microsoft Graph REST API Guidelines** (`graph/GuidelinesGraph.md`)
- "MUST use an object as the root of all JSON payloads." "MUST use a root object with a value property to return a collection." "MUST include @odata.type annotations when the type is ambiguous." — [Graph Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/graph/GuidelinesGraph.md)
- History: the original general "Microsoft REST API Guidelines" is now `graph/Guidelines-deprecated.md`. Its banner gives "a removal date of July 1, 2024" and says it is being merged into the Graph guidelines. Azure maintains its own `azure/Guidelines.md`. — [Guidelines-deprecated](https://github.com/microsoft/api-guidelines/blob/vNext/graph/Guidelines-deprecated.md)
- Example of Graph practice: the body of a single-entity response is the entity plus OData annotations (`@odata.context`, `@odata.type`), with no data wrapper. — [Graph: restore deleted item](https://learn.microsoft.com/en-us/graph/api/directory-deleteditems-restore)

**Zalando RESTful API Guidelines**
- Rule #167 (MUST use JSON as payload): "The JSON payload must use a JSON object as top-level data structure (if possible) to allow for future extension. This also applies to collection resources, where you ad-hoc would use an array -- see also <<110>>." — [Zalando json-guidelines.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/json-guidelines.adoc)
- Rule #110 is titled "always return JSON objects as top-level data structures". Only the title appeared in the fetched excerpts; the body was not retrieved. — [Zalando guidelines](https://opensource.zalando.com/restful-api-guidelines/)
- Zalando's #148 table describes a POST success as "201 and the new resource object", not a wrapped object. — [Zalando http-requests.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/http-requests.adoc)
- No Zalando rule found in the fetched chapters mentions a `success: true` field or messages in success bodies (see §5).

**Google AIPs**
- AIP-133 (Create): "The response message must be the resource itself." There is no `CreateXResponse` wrapper. — [AIP-133](https://google.aip.dev/133)
- AIP-136 (custom methods): "should return a response message matching the RPC name, with a `Response` suffix", and "When operating on a specific resource, a custom method may return the resource itself." — [AIP-136](https://google.aip.dev/136)

**JSON:API v1.1** (wraps on purpose)
- "A document MUST contain at least one of the following top-level members:" `data`, `errors`, `meta` (or an extension member). "The members `data` and `errors` MUST NOT coexist in the same document." — [JSON:API format](https://jsonapi.org/format/)
- "`meta` member can be used to include non-standard meta-information." The spec gives no explicit rationale for the `data` wrapper. The nearest stated goal is additive evolution: unknown members must be ignored so the spec "can evolve through additive changes." — [JSON:API format](https://jsonapi.org/format/)

**Slack Web API** (RPC-style envelope)
- "All Web API responses contain a JSON object, which will always contain a top-level boolean property `ok` that indicates success or failure." Failures carry a machine-readable `error` code. Warnings put `ok: true` together with a machine-readable `warning` code. Method data sits at the top level beside `ok`, with no `data` key. — [Slack Web API](https://docs.slack.dev/apis/web-api/)

**Stripe**
- A single object is returned bare, with a type discriminator, e.g. `{"id": "cus_…", "object": "customer", "deleted": true}`. — [Stripe: delete customer](https://docs.stripe.com/api/customers/delete)
- Lists are objects: `{"object": "list", "data": [...], "has_more": false, "total_count": 1, "url": "..."}` (visible in the nested `items` of a subscription). — [Stripe: cancel subscription](https://docs.stripe.com/api/subscriptions/cancel)

**GitHub REST**
- Create issue returns 201 with an Issue object, and update returns 200 with an Issue object. Both bodies are bare resources. — [GitHub Issues](https://docs.github.com/en/rest/issues/issues)

**Shopify Admin REST** (legacy)
- "is a legacy API as of October 1, 2024". From April 1, 2025, new public apps must use the GraphQL Admin API. — [Shopify product resource](https://shopify.dev/docs/api/admin-rest/latest/resources/product)
- Root-key wrapper: create returns 201 `{"product": {...}}`, get and update return 200 `{"product": {...}}`, list returns `{"products": [...]}`, and delete returns 200 `{}`. — [Shopify product resource](https://shopify.dev/docs/api/admin-rest/latest/resources/product)

**Twilio**
- Product APIs return JSON only. List responses put items under a key named after the resource (e.g. `"calls"`) next to paging fields (`uri`, `first_page_uri`, `next_page_uri`, `previous_page_uri`, `page`, `page_size`). — [Twilio's response](https://www.twilio.com/docs/usage/twilios-response)

**PayPal**
- Success examples show resource fields plus a HATEOAS `links` array (`href`, `rel`, `method`) at the top level. A fixed envelope structure is specified only for errors (`name`, `message`, `debug_id`, `details`, `links`). — [PayPal API responses](https://developer.paypal.com/api/rest/responses/)

**Heroku / interagent HTTP API Design**
- "Always provide the full resource on 200 and 201 responses, including `PUT`/`PATCH` and `DELETE` requests". "202 responses will not include the full resource representation" (example body `{}`). — [interagent: provide full resources](https://github.com/interagent/http-api-design/blob/master/en/responses/provide-full-resources-where-available.md)
- No guideline title in the table of contents mentions envelopes or wrappers. — [interagent SUMMARY](https://github.com/interagent/http-api-design/blob/master/en/SUMMARY.md)

**Top-level arrays and JSON hijacking (historical argument for wrapping arrays)**
- The attack was found by Joe Walker in 2007 and used against Gmail by Jeremiah Grossman. It overrode the JS `Array` constructor so that a bare JSON array, loaded through `<script>`, could be read cross-origin. Gareth Heyes' OWASP London 2016 slides say it is "fixed in every browser". — [Heyes, OWASP London 2016](https://owasp.org/www-chapter-london/assets/slides/OWASPLondon20161124_JSON_Hijacking_Gareth_Heyes.pdf); [Haacked 2009](https://haacked.com/archive/2009/06/25/json-hijacking.aspx/)
- PortSwigger documented a later UTF-16BE variant that was fixed in Chrome 54. — [PortSwigger research](https://portswigger.net/research/json-hijacking-for-the-modern-web)
- Mitigations were unparseable prefixes such as `while(1);` or `for(;;);`, returning an object instead of an array, or POST-only reads. GitLab's API security check still says GET should never return a top-level JSON array. CAPEC-111 still lists the pattern. — [GitLab JSON hijacking check](https://docs.gitlab.com/user/application_security/api_security_testing/checks/json_hijacking_check/); [CAPEC-111](https://capec.mitre.org/data/definitions/111); [Gin SecureJSON](https://gin-gonic.com/en/docs/rendering/secure-json/)

### Inferences
- The consensus is "object at the root, never a bare primitive or array". A bare JSON string body (`"Feature has been enabled"`) violates Graph's MUST (object root), Zalando #167/#110, and Azure `json-prefer-objects-over-arrays`.
- The wrappers that do exist carry structural metadata (paging, links, includes, type discriminators). None carries `success: true`, a timestamp or an empty `errors: []`. In the template's envelope, `success` restates the HTTP status. `errors: []` on success is the pattern JSON:API forbids (`data` and `errors` must not coexist).
- Only in-band RPC APIs (Slack) put a success boolean in the body, and they do it because they don't rely on HTTP status. That is the opposite design choice to a REST template that already uses 201/204/4xx codes.
- The modern reason to wrap is extensibility for collections (adding `nextLink`/`has_more`/`total` later without a breaking change). Azure says adding paging later is a breaking change, which is a reason to wrap lists from day one. JSON hijacking is now a legacy argument.

### Gaps
- The body of Zalando rule #110 and the wording of any Zalando "no envelope" rationale were not retrieved; only the title and #167 were. Treat "Zalando forbids envelopes" as **unverified**. What is verified is that Zalando requires an object root.
- Atlassian (Jira/Confluence) conventions were not researched in this pass.
- Slack's use of HTTP 200 for `ok: false` errors was not confirmed on the fetched page.
- Phil Sturgeon / APIs You Won't Hate commentary on envelopes was not found on the blog index page fetched.

## 2. Status and body per operation type

### Takeaway
HTTP semantics (RFC 9110) fix the outline. Create returns 201 with Location. PUT returns 201 when it creates and 200 or 204 when it replaces. DELETE returns 204, or 200 if a body describes the outcome, or 202 if not yet done. Guidelines then diverge mainly on **whether to return a body**. Azure, Google, Heroku, Stripe and GitHub (for full resources) return the resource after create, update and custom actions. Azure, OData/Graph, Twilio and GitHub return 204 for DELETE. Google returns `Empty` for a hard delete but **the resource** for a soft delete. Stripe returns a `{id, object, deleted: true}` tombstone. For relationship or flag toggles (star, lock), GitHub returns 204 with no body. Long-running work returns 202 plus a pollable operation or status monitor everywhere.

### Cited Findings
**RFC 9110 (REQUIRES, HTTP semantics)**
- §9.3.3 POST: "the origin server SHOULD send a 201 (Created) response containing a Location header field" when resources were created. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.3)
- §9.3.4 PUT: if it creates, the server "MUST inform the user agent by sending a 201 (Created) response". If it modifies, the server "MUST send either a 200 (OK) or a 204 (No Content) response". — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.4)
- §9.3.5 DELETE: the server SHOULD send 202 if the action "will likely succeed but has not yet been enacted", 204 "if the action has been enacted and no further information is to be supplied", and 200 "if the action has been enacted and the response message includes a representation describing the status". — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.5)
- §15.3.1 200 OK: for POST, the content represents "the status of, or results obtained from, the action"; for PUT and DELETE, "the status of the action". §15.3.2 201: the new resource is identified by Location, or else by the target URI. §15.3.3 202 is "intentionally noncommittal" and should point to a status monitor. §15.3.5 204: "no additional content to send in the response content". — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-15.3)
- Inference from the RFC: a 200 response with an empty body is legal but semantically sloppy. 204 is the code that means "done, nothing to return".

**Azure guidelines (REQUIRES within Azure)**
- `http-success-status-codes` (DO) table: PATCH 200 or 201; PUT 200 or 201; POST create returns 201 with the URL of the created resource; POST action returns 200; GET returns 200; DELETE returns 204. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `http-post-action-returns-200` (DO): a POST action returns 200 **and includes a body, even if it has no properties**. `actions-synchronous-success-status-code` (DO): 200 when an action completes synchronously. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `http-delete-returns-204` (DO): DELETE returns 204 with no body, **even if the resource does not exist**; don't return 404. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Azure prefers PUT (client-chosen ID) for create. `lro-no-post-create` (DO NOT): don't use a long-running POST to create. `lro-no-patch-lro` (DO NOT): don't implement PATCH as an LRO. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)

**Google AIPs (REQUIRES within Google APIs)**
- AIP-133 Create: POST; "The response message must be the resource itself", which "should include the fully-populated resource". An LRO create's `response_type` must be the resource. — [AIP-133](https://google.aip.dev/133)
- AIP-135 Delete: "The response message should be `google.protobuf.Empty`". For soft delete, "the response message should be the resource itself". For long-running delete it "must be a `google.longrunning.Operation`". A missing resource returns NOT_FOUND (404) unless `allow_missing` is true, in which case the call is a no-op. — [AIP-135](https://google.aip.dev/135)
- AIP-136 custom methods (activate, archive, etc.): POST is required "if the method has side effects", with URI `:verb` (e.g. `POST /v1/{name=publishers/*/books/*}:archive`) and body `"*"`. The method returns `XxxResponse` or "may return the resource itself" when it operates on a resource. Custom verbs use camelCase for word separation. — [AIP-136](https://google.aip.dev/136)
- AIP-164 soft delete: Delete "should return the updated resource instead of `google.protobuf.Empty`", and the resource should have `delete_time` and `purge_time` (the changelog renamed `expire_time` to `purge_time`). Undelete: POST, and the response "must be the resource itself". Expunge (`:expunge`, permanent) returns `Empty` or an LRO and needs a separate permission. List hides soft-deleted items unless `show_deleted`. Get on a soft-deleted item returns the resource, not 404. — [AIP-164](https://google.aip.dev/164)

**Zalando** (rule #148, "MUST use HTTP methods correctly")
- PUT: "Successful PUT requests return 200 or 204 (if the resource was updated..." and 201 when new; body optional. POST: "For single resources, you SHOULD return 201 and the new resource object". "The URL to GET the resource SHOULD be provided in the Location header." 200 or 204 for an idempotent update. PATCH: 200 or 204. DELETE: "Successful DELETE requests return 200 or 204 (if the resource was deleted -- with or without returning the resource)". Also "Under no circumstances the resource must be accessible after this operation on its endpoint." — [Zalando http-requests.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/http-requests.adoc)
- #253 (MAY support asynchronous processing): use 202 with a job resource to poll; "Do not use response code 204 or 404 instead of 202 here". — [Zalando http-requests.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/http-requests.adoc)
- #152: "MUST use code 207 for batch or bulk requests" (title only retrieved). #180: "SHOULD use Location header instead of Content-Location header". #220: "MUST use most specific HTTP status codes". — [Zalando guidelines](https://opensource.zalando.com/restful-api-guidelines/)

**OData v4.01 Part 1 (REQUIRES for OData services, which include Microsoft Graph)**
- Create Entity "returns 201 Created. In this case, the response body MUST contain the resource created". A `Location` header MUST be returned. A create that returns 204 (under `return=minimal`) MUST include `OData-EntityId`. — [OData v4.01 Part 1](https://docs.oasis-open.org/odata/odata/v4.01/odata-v4.01-part1-protocol.html)
- Async: the service "MAY process the request asynchronously and return a 202 Accepted response" with `Location` pointing to a status monitor. — [OData v4.01 Part 1](https://docs.oasis-open.org/odata/odata/v4.01/odata-v4.01-part1-protocol.html)
- The Update/Delete/Action sections (11.4.3, 11.4.5, 11.5.5.1) were truncated in the fetch and are not quoted here.

**Microsoft Graph (practice)**
- Many Graph PATCH methods (e.g. device update, organization update) document **204 No Content** with no body. — [Graph device update](https://learn.microsoft.com/en-us/graph/api/device-update); [Graph organization update](https://learn.microsoft.com/graph/api/organization-update)
- Restore from soft delete is an OData action, `POST /directory/deletedItems/{id}/restore`, which returns **200 with the restored object**. Deleted items are kept for up to 30 days. — [Graph restore deleted item](https://learn.microsoft.com/en-us/graph/api/directory-deleteditems-restore)

**JSON:API v1.1**
- Create: 201 with the created resource and SHOULD include `Location`; 202 if not finished; 204 only if the client generated the ID and the server changed nothing. Update: 200 with the resource if the server changed anything beyond the request, otherwise 200 with no primary data or 204. Delete: 200 with only `meta`, 202, or 204; 404 SHOULD be returned if the resource doesn't exist. — [JSON:API format](https://jsonapi.org/format/)

**Stripe (practice)**
- Hard delete returns `{"id": "cus_…", "object": "customer", "deleted": true}`. Deleted customers "can still be retrieved through the API in order to be able to track their history", which is effectively a soft delete. — [Stripe: delete customer](https://docs.stripe.com/api/customers/delete)
- State-changing actions return the full updated object. Cancel subscription returns "The canceled `Subscription` object" with `status: "canceled"`. — [Stripe: cancel subscription](https://docs.stripe.com/api/subscriptions/cancel)

**GitHub (practice)**
- Create issue: 201 with the Issue (no Location header documented). Update issue: 200 with the Issue. — [GitHub Issues](https://docs.github.com/en/rest/issues/issues)
- Binary state toggles return **204 No Content, empty body**: lock an issue (`PUT …/lock`) and unlock (`DELETE …/lock`). — [GitHub Issues](https://docs.github.com/en/rest/issues/issues)
- Star (`PUT /user/starred/{owner}/{repo}`) returns 204 and needs `Content-Length: 0` on the request; unstar (`DELETE`) returns 204. The check endpoint (`GET`) returns 204 if starred and 404 if not. — [GitHub Starring](https://docs.github.com/en/rest/activity/starring)

**Twilio (practice)**
- 201 means "(For `POST` requests only) Twilio successfully created a new resource". 204 means "(For `DELETE` requests only) Twilio successfully deleted the resource". — [Twilio's response](https://www.twilio.com/docs/usage/twilios-response)

**PayPal (practice)**
- 201: "A `POST` method successfully created a resource". If the resource was already created by an earlier call (an idempotent replay), PayPal returns 200 instead. 202: accepted, executes later. 204: "returns no response body". — [PayPal API responses](https://developer.paypal.com/api/rest/responses/)

**Shopify REST (legacy practice)**
- Delete returns 200 with `{}`. — [Shopify product resource](https://shopify.dev/docs/api/admin-rest/latest/resources/product)

**Heroku/interagent**
- DELETE returns 200 **with the full deleted resource**. — [interagent: provide full resources](https://github.com/interagent/http-api-design/blob/master/en/responses/provide-full-resources-where-available.md)

**Long-running operations**
- Azure: `lro-returns-202` / `http-lro-status-code` / `lro-delete-returns-202` (DO) return 202. `lro-returns-operation-location` (DO) requires an `operation-location` header. `lro-returns-only-202` (SHOULD NOT) says not to return another 2xx even if the work finished early. The status monitor has `id`, `kind`, `status` (NotStarted/Running/Succeeded/Failed/Canceled), and optional `error` and `result`; its GET returns 200 with `retry-after` while running and is kept for at least 24 hours. A PUT create is an exception: it returns 201 with the resource plus `operation-id`/`operation-location`. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Deprecated MS guidelines §13.2: "The 202 Accepted should return no body." — [Guidelines-deprecated](https://github.com/microsoft/api-guidelines/blob/vNext/graph/Guidelines-deprecated.md)
- Google: LROs return `google.longrunning.Operation`, which resolves to the normal response type (AIP-133, AIP-135, AIP-164). — [AIP-133](https://google.aip.dev/133); [AIP-135](https://google.aip.dev/135)

**Batch / bulk**
- Zalando #152: MUST use 207 for batch or bulk requests (title only retrieved). — [Zalando guidelines](https://opensource.zalando.com/restful-api-guidelines/)

**Logout / session revocation**
- No source fetched in this pass prescribes a logout status specifically.

### Inferences
- **Create**: 201 + `Location` + the created resource is the clear majority: RFC SHOULD, Azure, Google, Zalando, OData, JSON:API, GitHub, Twilio, PayPal, Shopify.
- **Update (PUT/PATCH)**: returning the updated resource with 200 is the majority among public-facing APIs (Azure DO, Google, Heroku, GitHub, Stripe, Shopify). 204 is legal (RFC, Zalando, JSON:API) and is Graph/OData's default, typically switchable with `Prefer`.
- **Custom state-change actions (activate/deactivate/archive/enable/disable)**: on a resource, Google (may), Stripe and Graph's `restore` return **the updated resource with 200**. Azure requires 200 **with a body**. GitHub uses 204 for pure flag or relationship toggles (lock, star) modelled as PUT/DELETE on a sub-resource. A 200 with an empty body matches none of these.
- **Delete (soft)**: two defensible patterns. (a) 204 with no body (Azure, Graph, Twilio, GitHub, RFC). (b) Google AIP-164's "return the soft-deleted resource (with `delete_time`/`purge_time`) and offer `:undelete` returning the resource". Stripe's `{id, object, deleted: true}` is a middle ground. 200 with `{}` or an empty body (Shopify) is the least informative option.
- **Logout**: by analogy with RFC 9110 §9.3.5 / §15.3.5 and GitHub's toggles, 204 is the natural fit for "session revoked, nothing to return". This is an inference, not a sourced rule.
- **Feature toggle**: the closest analogues are GitHub's star/lock (204) or Google/Stripe custom methods returning the updated flag resource (200 + object). A JSON string body matches neither.

### Gaps
- OData's exact Update/Delete/Action response rules (§11.4.3, §11.4.5, §11.5.5.1) were truncated, so "Update returns 204 by default, 200 with return=representation; Delete returns 204; an action with no return value returns 204" is not quoted here and should be verified before it is cited.
- Batch conventions for Google (AIP-231/233/234/235) and Azure were not fetched.
- No primary source found for logout/session revocation status codes (e.g. OAuth token revocation RFC 7009 was not fetched).
- Atlassian and Shopify GraphQL mutation payload conventions (`userErrors`) were not researched.

## 3. Expressing "no change" (idempotent toggle already in target state)

### Takeaway
The guidelines treat idempotent state changes as **success, returning the same response as a real change**: 204, or 200 with the current resource. The exceptions are explicit "inverse" methods where the precondition is violated: Google returns 409 for undelete on a resource that isn't deleted, and 404 for delete-again unless `allow_missing`. Azure goes the other way for DELETE: 204 even if the resource is already gone. 304 is not appropriate, because RFC 9110 limits it to conditional GET/HEAD.

### Cited Findings
- RFC 9110 §15.4.5: 304 applies when "a conditional GET or HEAD request has been received". It is not a status for a no-op write. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-15.4.5)
- Azure `http-delete-returns-204`: 204 even if the resource doesn't exist; don't return 404. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Google AIP-135: deleting a missing resource returns NOT_FOUND (404) unless `allow_missing=true`, in which case it is a no-op success. AIP-164: deleting an already-soft-deleted resource "must succeed if `allow_missing` is `true`", otherwise "should error with `NOT_FOUND` (HTTP 404)". Undelete on a non-deleted resource "must respond with `ALREADY_EXISTS` (HTTP 409)". — [AIP-135](https://google.aip.dev/135); [AIP-164](https://google.aip.dev/164)
- GitHub star and lock are idempotent PUT/DELETE returning 204. The docs also list 304 as a possible response, but the fetched page did not say when. — [GitHub Starring](https://docs.github.com/en/rest/activity/starring); [GitHub Issues](https://docs.github.com/en/rest/issues/issues)
- PayPal: a repeated create (an idempotent replay with `PayPal-Request-Id`) returns 200 instead of 201. — [PayPal API responses](https://developer.paypal.com/api/rest/responses/)
- Zalando #231 (secondary key for idempotent POST): after the first creation, "all subsequent retries should fail with status code 409 (conflict)". This applies to create-with-secondary-key, not toggles. — [Zalando http-requests.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/http-requests.adoc)
- JSON:API: 204 is permitted for an update when the server made no changes beyond the request. — [JSON:API format](https://jsonapi.org/format/)

### Inferences
- For `activate`/`enable` when already active, the low-surprise contract is the same success response as a real change: 200 + current resource, or 204. Retries are then safe, which matches PUT idempotency and Azure's repeatability emphasis (`repeatability-headers`, `actions-support-repeatability-headers`).
- 409 is defensible only if the operation is defined as a transition with a precondition (Google's undelete). If the template chooses 409, the contract must say so per endpoint.
- Don't use 304 for this.

### Gaps
- Stripe's behaviour when cancelling an already-cancelled subscription was not documented on the fetched page.
- When exactly GitHub returns 304 on star/unstar was not explained.

## 4. Human-readable "message" strings in success responses

### Takeaway
No guideline this research reviewed (Azure, Graph, Google AIPs, Zalando, JSON:API, Heroku) defines a human-readable `message` field for success responses. Human-readable text appears only in **error** bodies (PayPal `message`, RFC 9457 problem details via Zalando #176). Slack's success-side annotations are machine-readable `warning` codes, not prose.

### Cited Findings
- Slack: `warning` on success is "a short machine-readable warning code", and `error` is "a short machine-readable error code". — [Slack Web API](https://docs.slack.dev/apis/web-api/)
- PayPal specifies `message` only in error bodies (`name`, `message`, `debug_id`, `details`, `links`). — [PayPal API responses](https://developer.paypal.com/api/rest/responses/)
- Zalando #176: "MUST support problem JSON" for errors. — [Zalando guidelines](https://opensource.zalando.com/restful-api-guidelines/)
- JSON:API: non-standard information goes in `meta`, an object. — [JSON:API format](https://jsonapi.org/format/)
- Azure, Google and Stripe success bodies are the resource (or an operation status monitor), as cited in §1–2. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [AIP-133](https://google.aip.dev/133); [Stripe](https://docs.stripe.com/api/subscriptions/cancel)

### Inferences
- A success `message` like "Feature has been enabled" restates the status code and the request. Clients cannot localize it or branch on it reliably. If extra success info is needed, the precedents are a machine-readable code (Slack `warning`), JSON:API-style `meta`, or the updated resource itself (e.g. `{"name": "...", "enabled": true}`).

### Gaps
- I found no guideline that explicitly **forbids** a success `message`. The finding is that none prescribes one. No explicit prohibition was located.

## 5. Prefer: return=minimal / return=representation (RFC 7240)

### Takeaway
OData (and therefore Graph) and the original Microsoft guidelines define `Prefer: return=minimal` (204, empty body) and `return=representation` (return the resource) for writes. Zalando says services MAY support `Prefer`. The current Azure guidelines don't mention it in the portion reviewed. Graph's actual PATCH endpoints mostly return 204 and may ignore `return=representation`.

### Cited Findings
- OData v4.01 §8.2.8.7: return=minimal and return=representation apply to POST/PUT/PATCH and action requests (no effect on GET/DELETE). "A preference of return=minimal requests that the service invoke the request but does not return content in the response", which may be satisfied by "returning 204 No Content". "A preference of return=representation requests that the service invokes the request and returns the modified resource." §8.3.6: a service "MAY include a Preference-Applied header". — [OData v4.01 Part 1](https://docs.oasis-open.org/odata/odata/v4.01/odata-v4.01-part1-protocol.html)
- Deprecated Microsoft REST API Guidelines §7.5: with return=minimal, "services SHOULD return an empty body in response to a successful insert or update". "If return=representation is specified, services SHOULD return the created or updated resource in the response." — [Guidelines-deprecated](https://github.com/microsoft/api-guidelines/blob/vNext/graph/Guidelines-deprecated.md)
- Zalando #181: "MAY consider to support Prefer header to handle processing preferences" (title only retrieved). — [Zalando guidelines](https://opensource.zalando.com/restful-api-guidelines/)
- The current Azure Guidelines had no Prefer return=minimal/representation rule in the first ~100k characters reviewed. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Graph practice: a Microsoft Tech Community idea post reports that Graph "will always return 204 No Content when patching a user" even with `Prefer: return=representation`. This is a user report, not official documentation. — [Tech Community idea](https://techcommunity.microsoft.com/t5/microsoft-365-developer-platform/graph-api-should-return-full-content-when-patching-with-prefer/idi-p/3771966)

### Inferences
- `Prefer` is an optional refinement. A template can default to `return=representation` behaviour (200/201 + resource), honour `return=minimal` with 204, and echo `Preference-Applied`, without changing the default contract.

### Gaps
- The RFC 7240 text itself was not fetched. The last ~8.7k characters of the Azure guidelines (after Conditional Requests) were not reviewed. PayPal's per-endpoint `Prefer` support was not confirmed: its general request/response pages don't mention it.

## 6. Field casing and type discriminators

### Takeaway
There is no universal casing. Microsoft (Azure and Graph) **requires lowerCamelCase**. Zalando **requires snake_case**. Stripe, GitHub, Twilio and Shopify use snake_case in practice. Explicit type discriminators appear in Stripe (`object` on every resource and on lists), Graph/OData (`@odata.type` when ambiguous) and Azure LRO monitors (`kind`). For a .NET template, camelCase is the `System.Text.Json` web default and matches Microsoft's guidelines.

### Cited Findings
- Azure `json-field-name-casing` (DO): "DO use camel case for all JSON field names." Don't upper-case acronyms. `json-field-names-case-sensitivity` (DO): field names are case-sensitive. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Graph: "MUST use lower camel case for *all* names and namespaces"; kebab-case and snake_case are listed as wrong. — [Graph Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/graph/GuidelinesGraph.md)
- Zalando #118: "property names must be snake_case (and never camelCase)", regex `^[a-z_][a-z_0-9]*$`. The rationale is that JSON should look "as if it came from the same hand". #130: snake_case query parameters. — [Zalando json-guidelines.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/json-guidelines.adoc)
- Zalando #122: booleans must not be null. #123: null and absent mean the same thing. #124: use `[]`, not null, for empty arrays. — [Zalando json-guidelines.adoc](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/json-guidelines.adoc)
- Stripe: snake_case (`cancel_at_period_end`, `billing_cycle_anchor`) with an `object` discriminator on every resource and `"object": "list"` on lists. — [Stripe: cancel subscription](https://docs.stripe.com/api/subscriptions/cancel)
- GitHub Issue objects use snake_case (`node_id`). — [GitHub Issues](https://docs.github.com/en/rest/issues/issues)
- Twilio JSON uses snake_case (`date_created`, `account_sid`, `next_page_uri`). — [Twilio's response](https://www.twilio.com/docs/usage/twilios-response)
- Graph uses `@odata.type` (e.g. `"#microsoft.graph.user"`) and `@odata.context`. — [Graph restore deleted item](https://learn.microsoft.com/en-us/graph/api/directory-deleteditems-restore); [Graph Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/graph/GuidelinesGraph.md)
- Azure LRO status monitor includes a `kind` field. — [Azure Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Google custom-method verbs use camelCase for word separation (AIP-136). — [AIP-136](https://google.aip.dev/136)

### Inferences
- Choose one casing and apply it everywhere. In a .NET minimal API, camelCase aligns with Microsoft's guidelines and framework defaults. A `kind`/`object` discriminator is optional and mostly useful for polymorphic payloads or SDK generation.

### Gaps
- Google's JSON casing (lowerCamelCase via the proto3 JSON mapping, and the legacy Discovery-era `kind` field such as `youtube#video`) was not verified from a primary source in this pass.
- Heroku's attribute casing rule ("Downcase paths and attributes") was seen only as a title; its snake_case example was not fetched.
