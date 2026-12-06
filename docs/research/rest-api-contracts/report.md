# Drop the envelope, keep the problem details

The published guidelines and the largest API providers agree on most of the contract. A single resource is returned bare, with the status code doing the signalling: 201 with `Location` for a create, 200 with the updated resource for an update or a state change, and 204 for a delete. Only collections are wrapped, in an object that carries an opaque cursor and no total count. Every error is RFC 9457 problem details with a stable, documented machine code. None of the guidelines sampled (Azure, Microsoft Graph, Google AIPs, Zalando, JSON:API, Heroku) puts a `success`/`message`/`timestamp` envelope around success bodies. Slack's RPC-style Web API is the only one with a success flag, and it has one because it doesn't rely on HTTP status. The sources genuinely split on five points: 400 vs 422 for validation, which versioning mechanism to use, JSON casing, 403 vs 404 for hidden resources, and whether a delete returns a body. Each of these is a choice to make once and write down, not a mistake to avoid. Measured against this, the template's error side is already close to best practice. It needs a meaningful `type`, and it should eventually lose its legacy extensions. The success side is where it diverges: the envelope, empty-bodied 200s, bare JSON strings, mixed singular and plural routes, and a raw-ID cursor. The recommendation is to **drop the envelope**. Errors already left it when they moved to `application/problem+json`, so it no longer gives clients one uniform shape. Because the build-time endpoint writer decides how every success is sent, the change is one generator change. It still breaks every client that reads `.data`, so ship it behind a `/api/v1` boundary (or in one coordinated release if all clients are first-party), and land the non-breaking additions first.

## Eleven sources in four families share most of the contract

The sources fall into four families. **IETF standards** fix the semantics: RFC 9110 (methods and status codes), RFC 9457 (problem details), RFC 9111 (caching), RFC 7396 (merge patch) and RFC 9745 (the `Deprecation` header). The `Idempotency-Key` (-09) and `RateLimit` (-12) headers are still working-group drafts, both revised in November 2026 ([IETF httpapi documents](https://datatracker.ietf.org/wg/httpapi/documents/)). **Style guides** turn those semantics into rules: Azure, Microsoft Graph, Google AIPs and Zalando. **Provider practice** shows what survives at scale: GitHub, Stripe, Shopify, Twilio and Slack. **Document formats** standardize the shapes: JSON:API and OData. One historical note: the original general Microsoft REST API Guidelines are deprecated and being merged into the Graph guidelines, and Azure now keeps its own ([Guidelines-deprecated](https://github.com/microsoft/api-guidelines/blob/vNext/graph/Guidelines-deprecated.md)).

| Source | Kind | Single resource | Collection | Error body | Validation status | Versioning |
|---|---|---|---|---|---|---|
| RFC 9110 / 9457 ([9110](https://www.rfc-editor.org/rfc/rfc9110.html), [9457](https://www.rfc-editor.org/rfc/rfc9457.html)) | IETF standard | Defines 200/201/204 semantics | Not covered | `application/problem+json`: `type`, `title`, `status`, `detail`, `instance`, extensions | 400 or 422 both defined | Not covered |
| Azure ([guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)) | Style guide | Bare resource after PUT/PATCH/POST/GET | `{ value, nextLink }`, no count | `{ error: { code, message, target, details, innererror } }` plus `x-ms-error-code` | 400, never 422 | Required `api-version=YYYY-MM-DD` query parameter; no path versions |
| Microsoft Graph / OData ([Graph](https://github.com/microsoft/api-guidelines/blob/vNext/graph/GuidelinesGraph.md), [errors](https://learn.microsoft.com/en-us/graph/errors)) | Style guide and protocol | Bare entity plus `@odata.*`; many PATCHes return 204 | `{ value, @odata.nextLink }` | `{ error: { code, message, innerError } }` | 400 and 422 | Not covered in these notes |
| Google AIPs ([133](https://google.aip.dev/133), [158](https://google.aip.dev/158), [193](https://google.aip.dev/193)) | Style guide | "The resource itself" | `nextPageToken`, optional estimated total | `google.rpc.Status` plus `ErrorInfo` (`reason`, `domain`) | 400 (`INVALID_ARGUMENT`) | `/v1` path segment |
| Zalando ([guidelines](https://opensource.zalando.com/restful-api-guidelines/)) | Style guide | Bare object; object root required | Page object with `items`, `next`, `prev`; cursor preferred; avoid totals | problem+json mandatory; relative `type` | 400; 422 discouraged | Media type; URL versions forbidden |
| GitHub ([issues](https://docs.github.com/en/rest/issues/issues), [troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)) | Practice | Bare; flag toggles return 204 | `Link` header; `per_page` max 100 | `errors[]` items with codes such as `missing_field`, `already_exists` | 422 | Date-named `X-GitHub-Api-Version` header |
| Stripe ([errors](https://docs.stripe.com/api/errors), [pagination](https://docs.stripe.com/api/pagination)) | Practice | Bare with `object` discriminator; delete returns `{ id, object, deleted: true }` | `{ object: "list", data, has_more }`, `starting_after=<id>` | `type`, `code`, `param`, `message`, `doc_url` | 400 (no 422) | `Stripe-Version` header, pinned per account |
| Shopify REST, legacy ([product](https://shopify.dev/docs/api/admin-rest/latest/resources/product), [pagination](https://shopify.dev/docs/api/usage/pagination-rest)) | Practice | Root key `{ "product": {...} }`; delete returns `{}` | `Link` header with `page_info`; max 250 | Not fetched | Not fetched | Not covered |
| Twilio ([response](https://www.twilio.com/docs/usage/twilios-response)) | Practice | Bare | Resource-named array plus `next_page_uri` | `{ status, message, code, more_info }` | 400 | Not covered |
| Slack Web API ([web API](https://docs.slack.dev/apis/web-api/), [pagination](https://docs.slack.dev/apis/web-api/pagination)) | RPC practice | `{ ok: true, ...fields }` | `response_metadata.next_cursor` | `{ ok: false, error: "code" }` | Not applicable | Not covered |
| JSON:API 1.1 ([format](https://jsonapi.org/format/)) | Document format | `{ data: {...} }` plus `meta`, `links` | `links.next`; `page[...]` reserved | `errors[]` with `source.pointer` | Most generally applicable code | Not covered |

The overlap is wider than the table's variety suggests. Every source requires a JSON **object** at the root, never a bare array or primitive. Graph says it "MUST use an object as the root of all JSON payloads", and Zalando requires an object top level "to allow for future extension" ([Graph guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/graph/GuidelinesGraph.md); [Zalando JSON guidelines](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/json-guidelines.adoc)). Every source treats a stable machine code as the error contract and treats human-readable text as volatile. Every source paginates collections with a server-issued continuation value, and none infers the end of a list from a short page. The disagreements cluster where reasonable people trade standards purity against ecosystem defaults.

| Area | Consensus | Real disagreement |
|---|---|---|
| Success body | Resource itself; object root; wrap only collections | Delete body: 204 (Azure, GitHub, Twilio) vs tombstone (Stripe) vs soft-deleted resource (Google AIP-164) |
| Errors | RFC 9457 or an equivalent object; stable code; no stack traces | Envelope shape (problem+json vs `{ error: {...} }`); code casing |
| Validation | Report all field errors at once | 400 (Google, Azure, Zalando, Stripe, ASP.NET) vs 422 (GitHub, Graph) |
| Hidden resources | Don't leak existence across trust boundaries | 404 to hide (GitHub; Azure when leaking) vs 403 after checking permission first (Google) |
| Pagination | Opaque cursor; end signalled by absence; lower an oversized page size silently | Cursor in body vs `nextLink` URL vs `Link` header |
| Updates | PATCH with JSON Merge Patch for partial updates | Whether PUT survives (Azure keeps it for replace; Google "strongly discourages" it) |
| Versioning | Additive changes are safe; removals and renames break | Path (Google, Stripe) vs query (Azure) vs header (GitHub, Stripe) vs media type (Zalando) |
| Casing | Pick one and apply it everywhere | camelCase (Azure, Graph) vs snake_case (Zalando, Stripe, GitHub, Twilio) |
| Enums | Strings, extensible, never remove values | Value casing: UPPER_SNAKE (Google, Zalando) vs unspecified (Azure) |

## Success bodies return state, never a status report

### No guideline wraps success in success, message and timestamp

The common pattern returns a single resource as itself. Azure's `http-return-resource` rule says to "return the state of the resource after a PUT, PATCH, POST, or GET operation", and requires the same schema for request and response on a path. Google's AIP-133 says the create response "must be the resource itself" ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [AIP-133](https://google.aip.dev/133)). The wrappers that do exist carry **structure**, not status. JSON:API's `data` sits beside `meta`, `links` and `included`, and the spec states that "`data` and `errors` MUST NOT coexist in the same document" ([JSON:API](https://jsonapi.org/format/)). The template's `"errors": []` on every success is the pattern JSON:API forbids. Shopify's legacy root key names the resource type. Only Slack puts a success boolean in the body: "All Web API responses contain a JSON object, which will always contain a top-level boolean property `ok`" ([Slack Web API](https://docs.slack.dev/apis/web-api/)). Slack does this because its RPC-style API doesn't use HTTP status as the signal, which is the opposite of a REST template that already sends 201, 204 and 4xx correctly.

No guideline reviewed defines a human-readable `message` for successes. Human text appears only in error bodies, and Slack's success-side annotations are machine-readable `warning` codes rather than prose ([Slack Web API](https://docs.slack.dev/apis/web-api/)). A body like `"Feature has been enabled for user"` breaks three rules at once. It is a primitive at the root (Graph MUST, Zalando #167). Clients can neither localize it nor branch on it. And it carries no state a client could check. The once-strong argument for wrapping arrays, JSON hijacking, is now legacy: Gareth Heyes' OWASP London 2016 slides call it "fixed in every browser" ([Heyes, OWASP London 2016](https://owasp.org/www-chapter-london/assets/slides/OWASPLondon20161124_JSON_Hijacking_Gareth_Heyes.pdf)). The modern reason to wrap collections is extensibility. Azure says "adding paging later is a breaking change", so lists should be objects from day one ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)).

### RFC 9110 fixes the status codes; guidelines split only on whether to send a body

RFC 9110 sets the outline. A POST that creates "SHOULD send a 201 (Created) response containing a Location header field". A PUT that modifies "MUST send either a 200 (OK) or a 204 (No Content)". A DELETE sends 204 "if the action has been enacted and no further information is to be supplied", 200 if the response describes the outcome, and 202 if the work isn't done yet ([RFC 9110 §9.3](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.3)). A 200 with an empty body is therefore legal but sloppy, because 204 is the code that means "done, nothing to return". **201 plus `Location` plus the created resource** is close to universal: the RFC, Azure, Google, Zalando, OData (which says the response body "MUST contain the resource created"), JSON:API, GitHub, Twilio, PayPal and Shopify all do it ([OData v4.01](https://docs.oasis-open.org/odata/odata/v4.01/odata-v4.01-part1-protocol.html); [Zalando HTTP requests](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/http-requests.adoc)). For updates, public APIs mostly return **200 with the updated resource**: Azure DO, Google, Heroku, GitHub, Stripe and Shopify. 204 is legal and is Graph's common default ([Graph device update](https://learn.microsoft.com/en-us/graph/api/device-update)).

OData and the deprecated Microsoft guidelines let a client choose with `Prefer: return=minimal` (204) or `return=representation` (the resource) ([OData v4.01 §8.2.8.7](https://docs.oasis-open.org/odata/odata/v4.01/odata-v4.01-part1-protocol.html); [Guidelines-deprecated](https://github.com/microsoft/api-guidelines/blob/vNext/graph/Guidelines-deprecated.md)). That makes `Prefer` an optional refinement layered over a representation-returning default, not a reason to return empty bodies by default. Long-running work returns 202 with a pollable status monitor everywhere. Azure requires an `operation-location` header and a monitor carrying `status` values such as `Running` and `Succeeded` ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)).

### State changes and toggles should set an explicit state, idempotently

For custom actions such as activate, archive and cancel, the sources agree that the action is a POST and that it should return the **updated resource**. Google's AIP-136 requires POST "if the method has side effects" and allows that it "may return the resource itself" ([AIP-136](https://google.aip.dev/136)). Azure requires a POST action to return 200 "and include a body, even if it has no properties" ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)). Stripe's cancel returns "The canceled `Subscription` object" ([Stripe](https://docs.stripe.com/api/subscriptions/cancel)). Google and Azure use colon-verb URLs (`/books/{id}:archive`), while Stripe uses slash-verb sub-paths (`/payment_intents/{id}/confirm`). GitHub models pure boolean relationships as sub-resources: `PUT /user/starred/{owner}/{repo}` stars and `DELETE` unstars, both returning 204, and so do lock and unlock on issues ([GitHub starring](https://docs.github.com/en/rest/activity/starring); [GitHub issues](https://docs.github.com/en/rest/issues/issues)). A 200 with an empty body matches none of these patterns. Neither does a JSON string.

The template's `PUT .../toggle?targetState=true` mixes three styles: a verb in the path, the state in the query string, and PUT used for something that isn't a replacement. Its name also describes a flip, and a real flip isn't idempotent, so a retry after a timeout reverses the change. OpenAI's function-calling guide uses `toggle_light(on: bool, off: bool)` as its example of a design that "allows invalid calls" ([OpenAI function calling](https://developers.openai.com/api/docs/guides/function-calling)). When the target state already holds, the guidelines treat the request as **success with the same response as a real change**. Retries are then safe, and 304 is wrong because RFC 9110 limits it to conditional GET and HEAD ([RFC 9110 §15.4.5](https://www.rfc-editor.org/rfc/rfc9110.html#section-15.4.5)). The one exception is Google, which returns 409 `ALREADY_EXISTS` for an explicit inverse transition such as undelete on a resource that isn't deleted ([AIP-164](https://google.aip.dev/164)).

### Soft delete, restore and logout have defensible defaults

There are two defensible soft-delete contracts. The first is **204 with no body** (Azure, Graph, Twilio, GitHub, RFC 9110), with the resource gone from its endpoint afterwards. Zalando insists that "Under no circumstances the resource must be accessible after this operation on its endpoint" ([Zalando HTTP requests](https://github.com/zalando/restful-api-guidelines/blob/main/chapters/http-requests.adoc)). The second is Google AIP-164: the delete "should return the updated resource" with `delete_time` and `purge_time`, GET still returns it, lists hide it unless `show_deleted` is set, and a POST `:undelete` returns the resource ([AIP-164](https://google.aip.dev/164)). Graph's restore is likewise a POST action that returns 200 with the restored object, and Graph keeps deleted items for up to 30 days ([Graph restore](https://learn.microsoft.com/en-us/graph/api/directory-deleteditems-restore)).

The sources split on deleting something already gone. Azure returns 204 "even if the resource does not exist". Google returns 404 unless `allow_missing` is set. JSON:API says 404 SHOULD be returned ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [AIP-135](https://google.aip.dev/135); [JSON:API](https://jsonapi.org/format/)). No fetched source prescribes a status for logout. By analogy, RFC 7009 token revocation responds 200 "if the token has been revoked successfully or if the client submitted an invalid token", which treats an already-dead token as success ([RFC 7009](https://www.rfc-editor.org/rfc/rfc7009)). That analogy, combined with RFC 9110's meaning for 204, makes **204 for logout, including for an already-revoked token**, the natural fit. This is an inference, not a sourced rule.

## Errors: RFC 9457 is settled, and the code is the contract

### type, title, detail and a code extension each have one job

RFC 9457 makes every member advisory, but each one has a defined role. `type` is a URI reference whose dereferencing "SHOULD provide human-readable documentation for the problem type". It "is allowed to be a non-resolvable URI", and clients "SHOULD NOT automatically dereference" it. `title` "SHOULD NOT change from occurrence to occurrence". `detail` is occurrence-specific and "ought to focus on helping the client correct the problem". `instance` identifies the specific occurrence. Unrecognized extensions "MUST" be ignored by clients ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)). `about:blank` "indicates that the problem has no additional semantics beyond that of the HTTP status code".

That is exactly what the template's RFC 9110 section URLs say today. ASP.NET Core fills them in whenever `type` is null, from a table in which 422 still points at RFC 4918 with the outdated title "Unprocessable Entity" ([ProblemDetailsDefaults.cs](https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/Shared/ProblemDetails/ProblemDetailsDefaults.cs)). The IANA problem-type registry holds no generic "validation" or "not found" type and won't accept application-specific ones ([IANA HTTP Problem Types](https://www.iana.org/assignments/http-problem-types/http-problem-types.xhtml)). So a per-code `type` URI under the API's own namespace is the conforming way to give `type` meaning. Stripe's `doc_url`, Twilio's `more_info` and Google's `Help` link all play the same role ([Stripe errors](https://docs.stripe.com/api/errors); [Twilio](https://www.twilio.com/docs/usage/twilios-response); [AIP-193](https://google.aip.dev/193)).

The stable code is the part every provider protects. Azure says codes "are part of the API contract and cannot change", requires the `x-ms-error-code` header to match the body, and forbids adding top-level codes within an API version. Its message, target, details and innererror are explicitly not contract. Graph tells apps to "only code against error codes returned in code properties" ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [Graph errors](https://learn.microsoft.com/en-us/graph/errors)). Google requires an `ErrorInfo` whose `(reason, domain)` pair is never reused for a different error and never changed for the same one ([AIP-193](https://google.aip.dev/193)). Formats vary: UPPER_SNAKE at Google, snake_case at Stripe, GitHub and Slack, camelCase at Graph, numeric at Twilio. The template's dotted `todo.not_found` is uncommon, but it is the same thing as Google's reason plus domain with the domain written inline, and it is fully legal as an RFC 9457 extension. What matters is a documented catalogue, uniqueness, immutability and additive-only growth.

### Validation: keep 400, keep the keyed errors, keep 409 for uniqueness

RFC 9110 §15.5.21 standardizes 422 (Unprocessable Content), but usage is split. GitHub and Graph use 422. **Google, Azure, Zalando, Stripe and ASP.NET's `ValidationProblem` use 400**. Zalando explains that 400 "already covers most use-cases" ([Zalando status codes](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc); [GitHub troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)). Both camps are defensible. Staying on 400 keeps the template on the ASP.NET default and away from the stale RFC 4918 `type`. The template's split between `request.malformed` (unparseable) and `request.invalid` (rule violations), both 400 but with distinct codes, carries the same information GitHub gets from 400 vs 422.

The `errors` member has three competing shapes. The first is an object keyed by field with arrays of messages, the ASP.NET `HttpValidationProblemDetails` default and what client form libraries expect. The second is an array of `{ detail, pointer }` objects using JSON Pointer, as in the RFC 9457 example and JSON:API's `source.pointer`. The third is an array of `{ resource, field, code }` objects, as at GitHub ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html); [JSON:API errors](https://jsonapi.org/format/#errors)). The keyed object can't carry a per-field machine code or an error that isn't tied to a field. The array shape can do both. For a .NET template whose clients already parse the keyed form, that gap doesn't justify a breaking change today. The keys should be wire names in camelCase that address nested and array members unambiguously, never C# property names.

For conflicts, 409 means "a conflict with the current state of the target resource" ([RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html)). That fits a taken email, matches Google's `ALREADY_EXISTS`, and is what the template already does. GitHub uses 422 `already_exists` instead. 412 is the status everywhere for a failed `If-Match` precondition (Azure, Zalando, Graph).

### 401, 403 and 404 decide what an attacker learns

RFC 9110 requires every 401 to carry `WWW-Authenticate`, and it lets a server "hide" a forbidden resource by answering 404 ([RFC 9110 §15.5.2–15.5.5](https://www.rfc-editor.org/rfc/rfc9110.html)). GitHub returns 404 for private resources to avoid confirming that they exist. Azure prefers 403, because it's easier to debug, except where admitting existence leaks information. Google checks permission before existence and then returns 403 whether or not the resource exists ([GitHub troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api); [Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [AIP-193](https://google.aip.dev/193)). In a multi-tenant API, the cleanest rule is: **another tenant's resource gets the same 404 problem, byte for byte, as a resource that doesn't exist**, and 403 is reserved for role or permission failures on things the caller can legitimately see. OWASP ranks broken object-level authorization first in its 2023 API Top 10 and requires a per-object check "in every function that uses an input from the client to access a record" ([OWASP API1:2023](https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization)).

For login, registration and password reset, OWASP requires generic messages and warns that differing status codes "can leak information". Its correct registration example is "A link to activate your account has been emailed to the address provided" ([OWASP Authentication Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)). The template's 409 `user.details_taken` on registration is therefore an account-enumeration oracle. Keeping it is a product decision that should be documented as an accepted risk and backed by rate limiting.

### Leak nothing in 5xx, correlate everything

RFC 9457, Zalando rule 177 and AIP-193 all forbid stack traces and implementation detail in error bodies ([RFC 9457 §5](https://www.rfc-editor.org/rfc/rfc9457.html); [Zalando](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)), so the template's generic 500 message is right. Correlation IDs are universal, but providers mostly put them in a **response header on every response**: Stripe's `Request-Id` and Azure's required, globally unique `x-ms-request-id` ([Stripe request IDs](https://docs.stripe.com/api/request_ids); [Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)). Graph nests `request-id` and `date` under `innerError` ([Graph errors](https://learn.microsoft.com/en-us/graph/errors)).

Among the sources sampled, a top-level `success: false` appears only in Slack's `ok`. A top-level timestamp appears nowhere; Graph is the only precedent, and it nests the date under diagnostics. Both fields are harmless under RFC 9457's ignore-unknown rule, but neither adds anything a client lacks: the status line and media type already say "failure", and the HTTP `Date` header already says when. The `message` extension copies `detail`, which doubles the text that has to stay in sync.

## Collections, URLs, IDs and tenancy reward boring consistency

### Opaque cursors, no totals, end signalled by absence

The pagination rules are nearly unanimous. Paginate from version 1, because "adding paging later is a breaking change" (Azure, and Google AIP-158). Prefer cursors over offsets (Zalando #160). Make the cursor opaque. AIP-158 says tokens "must not be user-parseable" and that "Base-64 encoding an otherwise-transparent page token is not a sufficient obfuscation mechanism". Signal the end only by omitting the next pointer: an empty token is "the only way to communicate 'end-of-collection'" ([AIP-158](https://google.aip.dev/158); [Zalando](https://opensource.zalando.com/restful-api-guidelines/)). Slack tells clients: "Don't infer completion from receiving fewer results than `limit`" ([Slack pagination](https://docs.slack.dev/apis/web-api/pagination)). Totals are discouraged. Azure says "YOU SHOULD NOT" return a count, Zalando #254 says to avoid one (offering `Prefer: return=total-count` as an opt-in), Stripe has none, and Google's is optional "and may be an estimate". An oversized page size is lowered to the maximum without an error (Google, GitHub, Slack). Only negative or invalid values are rejected. The maximums seen are 100 at Stripe and GitHub, 250 at Shopify and 1000 at Slack ([Stripe pagination](https://docs.stripe.com/api/pagination); [GitHub pagination](https://docs.github.com/en/rest/using-the-rest-api/using-pagination-in-the-rest-api); [Shopify](https://shopify.dev/docs/api/usage/pagination-rest)).

Filters must stay fixed across pages. Google returns `INVALID_ARGUMENT` if they change, and Shopify forbids filters alongside `page_info`. Authorization must run on every page, because tokens "must not provide any form of authorization" ([AIP-158](https://google.aip.dev/158)). The template's `?last=<id>` is keyset pagination, the same idea as Stripe's `starting_after=<id>`. It works only while the list has a single fixed sort. Once `sort` options exist, the cursor must carry the sort key value as well as the ID, and the response fields `lastId`/`nextId` expose the mechanism instead of hiding it. The template's own `paging.cursor_not_found` error is the right instinct. Slack's `invalid_cursor` and Google's `INVALID_ARGUMENT` both map to a 400 with a specific code.

### Filtering and sorting: named parameters and strict rejection

Three filtering styles exist. The first is an expression language (Google's `filter`, OData's `$filter`, Azure's `filter`). The second is named per-field parameters plus `sort` with a `-` prefix for descending, which JSON:API defines as "MUST be descending" (`?sort=-created,title`). The third is a free-text `q` (Zalando #137) ([AIP-160](https://google.aip.dev/160); [JSON:API](https://jsonapi.org/format/)). The second and third are cheap and widely recognized. Every guide requires an **error, not silent ignoring**, for unknown parameters, unsupported sort fields or unsupported operators: Azure's `collections-error-on-unknown-parameter`, JSON:API's "MUST return `400 Bad Request`", and AIP-160's `INVALID_ARGUMENT`. Azure also requires camelCase query names without a `$` prefix ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)). That fits a camelCase JSON API better than Zalando's snake_case. The template's `searchTerm` is non-standard; `q` is the recognized name.

### Plural nouns, shallow nesting, actions as POST

All three style guides require plural, unabbreviated collection names: AIP-122, Zalando #134 and Azure's `http-url-pattern` ([AIP-122](https://google.aip.dev/122)). Path segments are kebab-case (Zalando #129, Azure's preference), nesting goes three levels deep at most (Zalando #147), and paths alternate collection and ID segments. `/api/users/permissions/{id}/activate` puts a permission ID after the `users` collection, which breaks that alternation. `GET /api/organization/{id}` beside `POST /organizations` breaks both the plural rule and the consistency rule. A `me` alias is endorsed: AIP-122 uses `users/me` as its example, provided "all data returned from the API must use the canonical resource name" ([AIP-122](https://google.aip.dev/122)).

Zalando advises against an `/api` base path (#135), but sharing a host with a SPA is a common reason to keep one. If it stays, it should be on every route, including `POST /organizations`. Auth endpoints belong outside the user tree. OAuth uses POST for both token issuance and refresh (RFC 6749 §3.2 and §6) and POST for revocation (RFC 7009), so `PUT .../refresh` uses the wrong method: a refresh mints a new token and, with rotation, isn't idempotent ([RFC 7009](https://www.rfc-editor.org/rfc/rfc7009); [RFC 6749](https://www.rfc-editor.org/rfc/rfc6749)). Colon-verb actions are the Google and Azure standard. The notes didn't verify that ASP.NET Core route templates handle a literal `:` after a parameter cleanly, so the Stripe-style `/{id}/activate` is the pragmatic choice. The template already uses it for `POST /api/users/{id}/activate`.

### Hashids are cosmetics, not access control

Azure and Zalando require IDs to be opaque strings, compared case-sensitively, that clients never parse ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [Zalando #174](https://opensource.zalando.com/restful-api-guidelines/)). Hashids satisfy that on the wire. Their successor's own FAQ is blunt, though: generated IDs "are not hashes and could be decoded back into numbers", alphabet shuffling "is by no means a technique to hide sensitive data", and decoded IDs "could reveal your app's user count" ([Sqids FAQ](https://sqids.org/faq)). The same FAQ notes that different strings can decode to the same number, so a server should re-encode and compare to reject non-canonical IDs. OWASP's BOLA guidance prefers "random and unpredictable values as GUIDs" ([OWASP API1:2023](https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization)). The real control is therefore per-object authorization, which the template's tenant query filters supply, and not the ID encoding. Stripe-style type prefixes (`cus_`, `pi_`) make IDs readable and make a wrong-type ID obvious ([Stripe on object IDs](https://dev.to/stripe/designing-apis-for-humans-object-ids-3o5a)). Retrofitting them changes every stored ID, so they suit new projects more than migrations.

### Token-implied tenancy is defensible if applied consistently

Large platforms whose users belong to several tenants put the tenant in the URL: GitHub's `/orgs/{org}/...`, Google's `projects/{p}` parents, Atlassian's `/ex/jira/{cloudId}/...` and Azure's `<tenant>` segment ([Atlassian Jira REST](https://developer.atlassian.com/cloud/jira/platform/rest/v3/intro/); [AIP-122](https://google.aip.dev/122)). Slack and Shopify scope by token or host instead. An explicit tenant makes the authorization target visible and lets one token span tenants. The cost is a client-supplied tenant ID on every request, which OWASP's canonical BOLA example (`/shops/{shopName}/revenue_data.json`) exploits. The template's token-implied tenant removes cross-tenant swapping through the URL and matches EF Core global query filters. In exchange, switching organization means re-issuing the token, and URLs aren't globally canonical. What isn't defensible is the current mix, in which `POST /api/organization/{organizationId}/user` takes the tenant from the path while `/api/todos` takes it from the token. The hybrid that resolves it: tenant-owned data stays token-implied, and organization management lives at top-level `/organizations/{id}/...` with an explicit membership check.

## Protocol conventions: three standards, two drafts, many choices

**Versioning** has no standard, and the major providers split four ways. Google requires a `/v1` path segment with no minor versions. Azure requires `api-version=YYYY-MM-DD` and forbids path versions. GitHub uses a date header, keeps old versions for at least 24 months, and returns 410 for retired ones. Stripe pins a version per account ([AIP-185](https://google.aip.dev/185); [GitHub API versions](https://docs.github.com/en/rest/about-the-rest-api/api-versions); [Stripe versioning](https://docs.stripe.com/api/versioning)). The providers do agree on what breaks. GitHub's list: removing or renaming a field or parameter, adding a required parameter, changing a type, removing an enum value, adding validation to an existing parameter, and changing auth requirements. New operations, optional parameters, response fields and enum values are additive. Google's AIP-180 adds subtler cases, such as starting to serialize a previously omitted default or shrinking the default page size ([AIP-180](https://google.aip.dev/180)). Deprecation signalling is now standard: RFC 9745 defines `Deprecation: @<epoch>` plus `Link rel="deprecation"`, and it pairs with RFC 8594's `Sunset`, which may not be earlier than the deprecation date ([RFC 9745](https://www.rfc-editor.org/rfc/rfc9745.html)). For a template whose clients are mostly first-party, a URL major version plus a written additive-change policy is the least machinery. Date-pinned versions need per-version response transforms.

**Idempotency keys** follow Stripe's pattern, now draft-09 of an IETF spec. The client sends a unique `Idempotency-Key` (a UUID is RECOMMENDED) on POST or PATCH, and the server stores the first response and replays it. The draft recommends **400** for a required key that is missing, **409** for a retry while the original is still in flight, and **422** for a reused key with a different payload ([idempotency-key draft](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/)). Stripe keeps keys for at least 24 hours, replays even 500s, and doesn't save validation failures, so a client can fix a request and retry with the same key ([Stripe idempotent requests](https://docs.stripe.com/api/idempotent_requests)). Zalando uses the same 24-hour window ([Zalando](https://opensource.zalando.com/restful-api-guidelines/)). In a multi-tenant API, scope keys by tenant and principal, or one tenant can probe another's cached responses.

**Optimistic concurrency** is the most firmly standardized of these conventions. RFC 9110 has the server return `ETag`, the client send `If-Match`, and a mismatch get **412** under strong comparison. RFC 6585's **428** lets a server require the precondition ([RFC 9110 §13.1.1](https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1); [RFC 6585](https://www.rfc-editor.org/rfc/rfc6585#section-3)). Azure says to "return an `ETag` with any operation returning the resource". Google instead puts `etag` in the body and returns 409 `ABORTED` on a mismatch ([AIP-154](https://google.aip.dev/154)). The template's SQL Server `rowversion` maps directly to a strong ETag. Requiring `If-Match` (428) is a breaking change, so introduce it as optional first, as Google's "should permit" default does.

**Partial updates** converge on PATCH with JSON Merge Patch. Azure says "DO create and update resources using PATCH [RFC 5789] with JSON Merge Patch". Google calls PUT "strongly discouraged because it becomes a backwards-incompatible change to add fields to the resource", and Azure warns that under PUT "any fields introduced in V2+ should be reset to their default values" ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [AIP-134](https://google.aip.dev/134)). In Merge Patch, `null` removes a member and arrays are replaced wholesale ([RFC 7396](https://www.rfc-editor.org/rfc/rfc7396)). That is the template's hidden risk with full PUT: an old client that omits a new field silently resets it. In .NET, merge patch needs a `JsonNode`-based or `Optional<T>`-style DTO, because System.Text.Json can't otherwise tell absent from null. Validators then have to distinguish "clear" from "unchanged".

**Rate limits** have two standardized pieces: **429** (RFC 6585) and `Retry-After` (RFC 9110 §10.2.3). The IETF `RateLimit`/`RateLimit-Policy` fields are at draft-12, and their syntax changed between drafts (`r`/`t` became `a`/`w`) ([ratelimit draft-12](https://www.ietf.org/archive/id/draft-ietf-httpapi-ratelimit-headers-12.html)). The legacy `X-RateLimit-Reset` means epoch seconds at GitHub and relative seconds at Zalando ([GitHub rate limits](https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api)), so it is best avoided. ASP.NET Core's limiter rejects with 503 unless configured and emits no headers by default. `OnRejected` is where `Retry-After` gets written ([Microsoft Learn: rate limiting](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit)). The template already sets 429 but writes neither `Retry-After` nor a problem body, and it partitions by IP, which the same docs flag as a risk.

**Trace IDs and caching.** W3C Trace Context defines only *request* headers (`traceparent`, `tracestate`). `traceresponse` never reached a published spec ([W3C Trace Context](https://www.w3.org/TR/trace-context/); [http.dev](https://http.dev/traceresponse)). The practical move is a provider-style response header, ideally without the `x-` prefix that Azure discourages, carrying the same trace ID the problem body reports. For caching, RFC 9111 already stops shared caches from reusing responses to requests that carry `Authorization`. OWASP recommends `Cache-Control: no-store` for API responses, alongside `X-Content-Type-Options: nosniff` and `frame-ancestors 'none'`. ASP.NET Core output caching skips authenticated requests by default ([RFC 9111 §3.5](https://www.rfc-editor.org/rfc/rfc9111.html#section-3.5); [OWASP REST Security](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html); [output caching](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/output)).

**Data formats** are settled except for casing. Timestamps are RFC 3339 in UTC with uppercase `T` and `Z` (Azure, Zalando #169). Civil dates are `YYYY-MM-DD`. Enums are strings, documented as extensible, and values are never removed. Azure says "DO NOT send JSON fields with a null value", and Zalando #123 says null and absent mean the same thing except in merge patch ([Azure guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md); [Zalando](https://opensource.zalando.com/restful-api-guidelines/)). Google names timestamps `createTime`, not past tense ([AIP-142](https://google.aip.dev/142)), but `createdAt` is widespread, and consistency is what counts. Booleans drop the `is` prefix (`active`, not `isActive`) and are never nullable ([AIP-140](https://google.aip.dev/140)). Money is a decimal amount plus an ISO 4217 currency (Zalando #173). The template registers `JsonStringEnumConverter` with no naming policy, so enum values go out as C# member names. No source requires a particular casing, and changing it would break clients, so the right move is to document the values as extensible and leave them alone.

## Agents punish spec errors more than they reward prose

The strongest quantitative evidence is about correctness, not eloquence. Across 50 real APIs and 1,023 sampled calls, tools generated from the original OpenAPI specs succeeded **76.5%** of the time. After about 19 lines of fixes per flawed spec, success reached **99.9%**, and every failure traced back to spec omissions: missing security schemes, broken base URLs, undocumented required headers and parameter types that didn't match runtime ([arXiv 2507.16044](https://arxiv.org/html/2507.16044v1)). An industrial case study saw roughly 70% of agent tasks fail at planning with the original docs and 90% correct plans with enriched descriptions. Its authors call the result indicative and non-causal ([arXiv 2605.14312](https://arxiv.org/html/2605.14312v1)). Postman's deterministic agent-readiness rubric gives RFC 9457 machine-readable errors 28% of its "Agent Understanding" score. In "Agent Usability" it weights documented idempotency at 27%, rate-limit signalling at 22% and consistent pagination at 22% ([Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology)).

On response design, the guidance points the same way as the REST guidelines. Speakeasy, drawing on more than 50 production MCP servers generated from OpenAPI, recommends flattening nested envelopes and stripping unnecessary metadata from responses ([Speakeasy](https://www.speakeasy.com/blog/generating-mcp-from-openapi-lessons-from-50-production-servers)). Anthropic asks for errors that are actionable rather than "opaque error codes or tracebacks", ideally with an example of correct input ([Anthropic: writing tools for agents](https://www.anthropic.com/engineering/writing-tools-for-agents)). MCP's spec separates protocol errors from tool execution errors, which "contain actionable feedback that language models can use to self-correct". That maps directly onto 4xx problem details ([MCP spec: tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)). Generators turn the `operationId` into the tool name and the summary into the tool description, so renaming an `operationId` breaks agent integrations, and near-duplicate summaries cause the wrong tool to be picked. The template's per-endpoint summary, description and error `code` enum are already the right foundation. The highest-return additions are boring: stable unique operationIds, declared headers, an example on every request and response, `detail` text phrased as a fix instruction, and returning the updated resource so an agent can verify a change without another GET.

## The recommended contract for this template

This section is the normative proposal. Statements written with MUST or SHOULD are contract requirements. Statements marked as advice are implementation suggestions for the engineer.

### Success shapes

A single resource MUST be the resource object itself, in camelCase, with null-valued members omitted and timestamps in RFC 3339 UTC with `Z`.

```http
POST /api/v1/todos
Content-Type: application/json
Idempotency-Key: 7c0e4e5a-2b8e-4a0e-9a57-3f6f1a9b2d11

{ "title": "Write the API contract", "dueDate": "2026-12-15" }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/todos/k5Yq2
ETag: "AAAAAAAAB9E="
Request-Id: 4bf92f3577b34da6a3ce929d0e0e4736
Content-Type: application/json

{
  "id": "k5Yq2",
  "title": "Write the API contract",
  "completed": false,
  "dueDate": "2026-12-15",
  "createdAt": "2026-12-01T09:30:00Z",
  "updatedAt": "2026-12-01T09:30:00Z"
}
```

A collection MUST be an object whose `data` member holds the array. `nextCursor` MUST be present when more items exist and MUST be omitted on the last page, never sent as null. No total count is returned.

```json
{
  "data": [
    { "id": "k5Yq2", "title": "Write the API contract", "completed": false, "createdAt": "2026-12-01T09:30:00Z" },
    { "id": "Xr7Lm", "title": "Review migration plan", "completed": true, "createdAt": "2026-11-30T16:02:11Z" }
  ],
  "nextCursor": "q9Zt0mXlP2v8RkWcTn4H"
}
```

A state change MUST return the updated resource. A per-pair flag, such as a feature override for one user, is a sub-resource with an explicit state.

```http
PUT /api/v1/features/new-dashboard/users/8Kd2
Content-Type: application/json

{ "enabled": true }
```

```json
{
  "featureId": "new-dashboard",
  "userId": "8Kd2",
  "enabled": true,
  "updatedAt": "2026-12-01T09:41:07Z"
}
```

Login and refresh return a token object (advice: the exact members follow the template's current token view model).

```json
{
  "accessToken": "eyJhbGciOi...",
  "refreshToken": "c2a1f0...",
  "tokenType": "Bearer",
  "expiresIn": 900
}
```

### Status codes per operation

| Operation | Method and path pattern | Success | Body | Notable errors |
|---|---|---|---|---|
| Read one | `GET /todos/{id}` | 200 | Resource, `ETag` header | 404 `todo.not_found` (also for another tenant's row) |
| List | `GET /todos?cursor=&limit=&sort=&q=` | 200 | `{ data, nextCursor? }` | 400 `paging.invalid_cursor`, 400 `request.invalid` for unknown parameter or sort field |
| Create | `POST /todos` | 201 | Created resource, `Location`, `ETag` | 400 `request.invalid`, 409 for uniqueness, 409/422 for idempotency-key conflicts |
| Replace | `PUT /todos/{id}` | 200 | Updated resource | 404, 412 on `If-Match` mismatch |
| Partial update | `PATCH /todos/{id}` with `application/merge-patch+json` | 200 | Updated resource | 400, 404, 412, 415 for the wrong media type |
| Action / transition | `POST /todos/{id}/complete`, `POST /permissions/{id}/activate` | 200 | Updated resource; repeating an action whose target state already holds returns 200 with the unchanged resource | 404, 409 only when a documented precondition fails |
| Flag on a pair | `PUT /features/{featureId}/users/{userId}` with `{ "enabled": bool }` | 200 | Override state object | 404 for an unknown feature or user |
| Global switch | `PUT /features/{featureId}/kill-switch` with `{ "active": bool }` | 200 | `{ featureId, active, updatedAt }` | 403 for a non-admin |
| Delete (soft) | `DELETE /todos/{id}` | 204 | None | 404 if missing or already deleted |
| Restore (if offered) | `POST /todos/{id}/restore` | 200 | Restored resource | 404, 409 `todo.not_deleted` |
| Add member | `POST /organizations/{organizationId}/members` | 201 | Membership resource, `Location` | 404 (not a member of that org), 409 already a member |
| Create role | `POST /roles` | 201 | Role resource, `Location` | 409 for a duplicate name |
| Login | `POST /auth/login`, `POST /auth/login/{provider}` | 200 | Token object | 401 `auth.invalid_credentials` (generic), 429 |
| Refresh | `POST /auth/refresh` | 200 | Token object | 401 `auth.invalid_refresh_token` |
| Logout | `POST /auth/logout` | 204 | None, also when the token is already revoked or unknown | None beyond 401 for a missing access token |
| Register | `POST /auth/register` | 201 | User resource, `Location: /users/{id}` | 400; 409 `user.details_taken` only as a documented, rate-limited risk acceptance |
| Async work | Any | 202 | Status monitor, `Location` | 404 on the monitor after expiry |

The soft-delete choice above follows Google's and JSON:API's 404-on-repeat rather than Azure's always-204. It keeps typos visible and matches the template's existing `not_found` errors. Clients retrying a DELETE after a timeout MUST treat 404 as "already gone". If the team prefers retries that never fail, Azure's always-204 is the documented alternative.

### Error schema

Every 4xx and 5xx response MUST be `application/problem+json` with these members. `type` is a per-code URI under a configurable base. `title` is constant per code. `detail` is occurrence-specific and phrased as a fix. `code` is the stable machine key, unique and never reused. `traceId` equals the `Request-Id` response header. `errors` appears only on 400 and 409 field failures, keyed by camelCase wire path.

```http
HTTP/1.1 400 Bad Request
Content-Type: application/problem+json
Request-Id: 4bf92f3577b34da6a3ce929d0e0e4736

{
  "type": "https://api.example.com/problems/request.invalid",
  "title": "The request is invalid",
  "status": 400,
  "detail": "2 fields are invalid. Correct them and resend the request.",
  "code": "request.invalid",
  "errors": {
    "title": ["Title is required."],
    "dueDate": ["Due date must be today or later; received 2026-11-30."]
  },
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
}
```

```json
{
  "type": "https://api.example.com/problems/todo.not_found",
  "title": "Todo not found",
  "status": 404,
  "detail": "No todo with id 'k5Yq2' exists in your organization.",
  "code": "todo.not_found",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
}
```

The status mapping stays as the template has it, with these additions. 401 MUST carry `WWW-Authenticate: Bearer`. 403 covers role or permission failures on visible resources. 404 covers both missing resources and cross-tenant access. 412 covers `If-Match` mismatches and 428 a required precondition that is missing (later). 415 and 406 cover content negotiation. 429 covers rate limits and MUST carry `Retry-After` in seconds. 500 uses the fixed `server.error` code with generic text. The `success`, `message` and `timestamp` extensions are removed from the new contract.

### Pagination schema

The request takes `cursor` (an opaque string from a previous `nextCursor`) and `limit` (an integer from 1 to 100, default 20; larger values are silently lowered to 100, and zero or negative values return 400). The response is `{ data, nextCursor? }`. The cursor MUST be opaque and tamper-evident; advice: protect it with ASP.NET Data Protection rather than base64. It MUST encode the sort key, the last ID and a hash of the filters, and a request whose filters differ from the cursor's MUST return 400 `paging.invalid_cursor`. A cursor MUST NOT carry tenant or authorization; both are re-derived from the token on every page. Adding a `Link: <...>; rel="next"` header is optional.

### URL conventions

| Rule | Recommended | Replaces |
|---|---|---|
| Prefix and version | `/api/v1/...` on every route; `/health` stays unversioned | `/api/...`, plus `POST /organizations` without `/api` |
| Plural, kebab-case collections | `/organizations/{id}`, `/feature-flags` if multiword | `/api/organization/{id}` |
| Sub-collections | `/organizations/{organizationId}/members` | `/api/organization/{organizationId}/user` |
| Top-level for independent resources | `/roles`, `/permissions/{id}` | `/api/users/role`, `/api/users/permissions/{id}` |
| Actions | `POST /{collection}/{id}/{verb}` | `PUT /api/users/permissions/{id}/activate`, `PUT /api/todos/{id}/complete` |
| Explicit-state flags | `PUT /features/{featureId}/users/{userId}` with `{ "enabled": bool }` | `PUT /api/features/{featureId}/user/{userId}/toggle?targetState=` |
| Auth outside the user tree | `/auth/login`, `/auth/login/{provider}`, `/auth/refresh` (POST), `/auth/logout`, `/auth/register` | `/api/users/auth/...`, `/api/users/login/provider/{provider}`, `/api/users/register` |
| Caller alias | `GET /users/me`, `GET /features/me` | Unchanged |
| Query names | camelCase; `q`, `sort` (`-` for descending), `cursor`, `limit` | `searchTerm`, `last`, `pageSize` |
| Tenancy | Token-implied for tenant-owned data; explicit `{organizationId}` only under `/organizations`, checked against membership | Mixed |

### Headers

| Header | Direction | Rule |
|---|---|---|
| `Content-Type` | Both | `application/json`; `application/merge-patch+json` for PATCH; `application/problem+json` for errors |
| `Location` | Response | On every 201 and 202 |
| `ETag` / `If-Match` | Both | Strong ETag from `rowversion` on single-resource responses; `If-Match` optional on PUT/PATCH/DELETE, 412 on mismatch |
| `If-None-Match` | Request | Optional on GET, 304 on match |
| `Idempotency-Key` | Request | Optional on POST creates; kept 24 hours; scoped by tenant and user; replays the stored response |
| `Request-Id` | Response | On every response; the 32-hex W3C trace ID, equal to the problem `traceId` |
| `Retry-After` | Response | On 429 and 503, in seconds |
| `RateLimit-Policy` / `RateLimit` | Response | Optional, documented as draft-12 syntax and subject to change |
| `Deprecation` / `Sunset` / `Link rel="deprecation"` | Response | On legacy routes during the migration window |
| `WWW-Authenticate` | Response | On every 401 |
| `Cache-Control` | Response | `no-store` by default; an endpoint may opt in to `private, no-cache` with an ETag |
| `X-Content-Type-Options` | Response | `nosniff` |

## Where the template diverges today

| Area | Template today | Recommended | Severity |
|---|---|---|---|
| Success envelope | `{ success, data, message, errors: [], timestamp }` on most successes | Bare resource; collections `{ data, nextCursor? }` | High: every success body |
| Inconsistent creates | `POST /organizations` returns a bare model; `POST /api/todos` returns the envelope | One shape, 201 plus `Location` plus the resource | High |
| Empty-body 200s | Delete, activate, deactivate, logout, role create, permission update, add organization user | 204 (delete, logout), 200 plus resource (actions, update), 201 plus resource (creates) | Medium |
| Bare strings | Three toggles return `"Feature has been enabled for user"` | State object | Medium |
| Toggle design | `PUT .../toggle?targetState=` | Explicit-state sub-resource PUT with a body | Medium |
| Pagination | `?last=<id>&pageSize=`, response `lastId`, `nextId`, `pageSize` | `?cursor=&limit=`, response `nextCursor` omitted at the end | Medium |
| Problem `type` | RFC 9110 section URL, the same as `about:blank` | Per-code URI | Low |
| Legacy problem extensions | `success: false`, `message` (copy of `detail`), `timestamp` | Removed | Low, but widely read |
| Routes | Singular/plural mix, a missing `/api`, auth and permissions under `/users`, PUT refresh | See the URL table | Medium |
| Updates | Full PUT only | PATCH with merge patch added; PUT kept | Medium (latent data loss) |
| Concurrency | None, despite `rowversion` | ETag, optional `If-Match`, 412 | Medium |
| Idempotency | None | Optional `Idempotency-Key` on creates | Low to medium |
| Rate limiting | 429 with no `Retry-After` or body, partitioned by IP | 429 plus `Retry-After` plus problem body; partition by user when authenticated | Low |
| Correlation | `traceId` in errors only | `Request-Id` on every response, equal to `traceId` | Low |
| Caching and security headers | Not set | `no-store`, `nosniff` | Low |
| Versioning | None | `/api/v1` plus a written additive-change policy | Medium (enables everything else) |
| Registration | 409 `user.details_taken` | Documented risk acceptance or an OWASP-style generic flow | Product decision |
| Already aligned | problem+json, stable `code`, 400 validation, 409 uniqueness, generic 500, camelCase, string enums, opaque string IDs, token tenancy with query filters, per-endpoint error enums in OpenAPI | Keep | None |

## Migration plan: add first, break once, behind a version

The plan runs in three stages. The first is purely additive. The second builds the new contract as a parallel `/api/v1` surface. The third retires the legacy surface after a published sunset. All three lean on two facts about the template: the endpoint writer decides centrally how every `Outcome` success goes over HTTP, and `OutcomeHttpExtensions.ToProblemDetails` is the single place errors are shaped. As advice, the writer can emit each endpoint into two route groups, a legacy group that wraps the value in `ApiResult.Ok` and keeps the old extensions, and a `/api/v1` group that writes the value bare. Dual-serving then costs a generator change rather than a rewrite of every slice. If every client is a first-party app that deploys in lockstep with the API, skip Stage B and ship Stage C as one coordinated release.

| Step | Change | Value | Risk | What it breaks for existing clients |
|---|---|---|---|---|
| A1 | `Request-Id` header on every response; normalize problem `traceId` to the same 32-hex trace ID | High (support, agents) | Very low | Nothing, unless a client parses the current `traceId` format (if it is the full W3C `Activity.Id`, its value changes) |
| A2 | Rate limiter: `OnRejected` writes `Retry-After` and a 429 problem body (`request.rate_limited`); partition by user ID when authenticated | High (Postman scores it; enables safe retries) | Very low | Nothing; the status is already 429, and only the body goes from empty to problem JSON |
| A3 | Per-code `type` URIs and constant per-code `title` | Medium | Low | Clients that compare `type` with RFC 9110 URLs, or that display `title`, see new values |
| A4 | Default `Cache-Control: no-store` and `X-Content-Type-Options: nosniff`; `WWW-Authenticate` on custom 401s | Medium (security) | Very low | Nothing; browsers stop caching authenticated GETs |
| A5 | ETag from `rowversion` on single-resource responses; optional `If-Match` giving 412 through an `[ErrorAdapter]` around `DbUpdateConcurrencyException` | High (prevents lost updates) | Low | Nothing; clients that send no `If-Match` behave as before |
| A6 | Optional `Idempotency-Key` on POST creates (400/409/422 per draft-09), stored per tenant and user for 24 hours | Medium | Medium (storage, transactions) | Nothing; the header is opt-in |
| A7 | OpenAPI hygiene: frozen unique operationIds, request and response examples, documented headers, per-code descriptions, Spectral in CI | High for agents | Low | Generated client method names change once if operationIds are renamed, so freeze them in the same change |
| A8 | Reject non-canonical hashids (re-encode and compare) | Low | Low | Clients sending alternative encodings of an ID, which shouldn't exist |
| B1 | Add the `/api/v1` group with the full recommended contract: bare resources, the status table, toggle sub-resources, `{ data, nextCursor }` with `cursor`/`limit`, PATCH merge patch, canonical routes, POST refresh, problem details without legacy extensions | Very high | Medium (two surfaces to test) | Nothing; legacy routes keep working and start sending `Deprecation`, `Sunset` and `Link rel="deprecation"` |
| B2 | Omit nulls globally on v1 (`WhenWritingNull`) | Low to medium | Low | v1 only; clients that test for a key's presence, or strict schemas that require the key |
| C1 | Retire legacy single-resource envelopes | Very high | High | Every client reading `body.data`, `body.success` or `body.message` on a success; `POST /api/todos` consumers lose the wrapper |
| C2 | Retire empty-bodied 200s (now 204, or 200/201 with a resource) | Medium | Medium | Clients asserting `status === 200`, and generated clients typed for 200 that treat 204 as unexpected; clients that only check for 2xx are unaffected |
| C3 | Retire bare-string toggles and the `toggle?targetState=` routes | Medium | Medium | Any client that reads the string or calls the old path and method |
| C4 | Retire `last`/`pageSize` and `lastId`/`nextId`/`pageSize` | Medium | Medium | Every pagination loop; `body.data` still holds the array, so read-only list rendering survives |
| C5 | Retire legacy routes (`/api/organization`, `/organizations`, `/api/users/auth/*`, `/api/users/role`, `/api/users/permissions/*`, PUT refresh, PUT activate/complete) | Medium | Medium | Every hard-coded path and method on these routes |
| C6 | Drop `success`, `message` and `timestamp` from legacy problem bodies | Low | Medium (commonly read) | Clients displaying `message` on errors must read `detail`, which holds the same text |

Two decisions sit outside the sequence because they are product and security choices, not contract hygiene. The first is registration enumeration. Either keep 409 `user.details_taken` as a written, rate-limited risk acceptance, or move to OWASP's generic "we've emailed you" flow, which changes the status and the UX. The second is multi-organization users. If they are coming, plan an organization-switch token endpoint now rather than moving tenant IDs into every path later.

**On the envelope itself: drop it.** The best case for keeping it is uniformity: one parse path for every response, a slot for metadata, and frontend code that already reads `.data`. That case collapsed when errors moved to `application/problem+json`, because clients already branch on status and media type. The template is also already inconsistent, since `POST /organizations` and the empty 200s skip the envelope. What remains is redundancy. `success` restates the status line. `message` is unlocalizable prose that no guideline defines. `timestamp` duplicates the `Date` header. `errors: []` contradicts the one standard that does wrap, JSON:API. Agent tooling flattens envelopes like this away. Keeping `data` as the array member of collections preserves the one part of the envelope clients rely on most, so list rendering keeps working through the transition. The real cost is the client break in C1, and the v1 boundary with a published sunset exists to pay for it.

## Conclusion

The research changes where the template's effort should go. The error contract, usually the hard part, is already ahead of most published APIs. The `code` extension, typed error lists per endpoint and build-enforced errors-as-values give it what Azure and Google spend pages mandating: stable, documented, machine-readable failure codes. The success side is where the template trails the field, and it can be fixed centrally, because its own endpoint writer already owns the one decision every guideline cares about: what a success puts on the wire. A second shift is that "agent-friendly" turned out to mean neither a new protocol nor richer prose. It means the REST discipline the guidelines already demand, enforced mechanically: correct status codes, problem details, explicit-state operations, documented idempotency, `Retry-After`, and a spec generated from code that matches runtime exactly.

The template's architecture can do one thing that most of the surveyed APIs enforce only through style-guide review. Because handlers declare every error in `Outcome<T, ...>` and a generator writes the HTTP mapping, the contract can be enforced at build time: no empty-bodied 200 in any slice, a `Location` on every 201, a documented error enum on every endpoint, and an operationId that never drifts. Zalando's and Azure's guides depend on human reviewers to hold these lines. A template that compiles them in would turn the choices above from conventions into guarantees.
