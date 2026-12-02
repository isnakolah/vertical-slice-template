# Error response conventions for HTTP/REST APIs (standards and major providers), as of December 2026

Scope note: the template already sends `application/problem+json` (RFC 9457) with `type`/`title`/`status`/`detail`, plus the extensions `code` (for example `todo.not_found`), `errors` (field name to messages), `success: false`, `message`, `timestamp` and `traceId`. Its `type` is the RFC 9110 section URL. In the notes below, "[unverified in this session]" marks a claim from background knowledge that was not re-fetched. Treat those claims as lower confidence.

## 1. RFC 9457 Problem Details: semantics, `type` URIs, the registry, multiple problems, and the ASP.NET Core mapping

### Takeaway
RFC 9457 (which obsoletes RFC 7807) makes every member optional and advisory. It does say that `type` SHOULD be a URI that, when dereferenced, gives human-readable documentation for the problem type, and that `title` SHOULD stay the same from one occurrence to the next. The template's `code` extension is a legitimate extension member, but using RFC 9110 section URLs as `type` means `type` adds no meaning beyond the status code. Under RFC 9457 that is what `about:blank` is for. ASP.NET Core fills in exactly those RFC 9110 URLs by default whenever `type` is null.

### Cited Findings
**Core members (RFC 9457 §3.1)**
- §3.1.1 `type`: "a JSON string containing a URI reference". When absent, "its value is assumed to be "about:blank"". When dereferenced, "dereferencing it SHOULD provide human-readable documentation for the problem type". Clients: "consumers SHOULD NOT automatically dereference the type URI". "The type URI is allowed to be a non-resolvable URI." — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- §3.1.2 `status`: "is only advisory; it conveys the HTTP status code used for the convenience of the consumer". §5 warns that it "duplicates the information available in the HTTP status code itself, bringing the possibility of disagreement between the two". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- §3.1.3 `title`: "a short, human-readable summary of the problem type" that "SHOULD NOT change from occurrence to occurrence of the problem, except for localization". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- §3.1.4 `detail`: "a human-readable explanation specific to this occurrence of the problem". It "ought to focus on helping the client correct the problem, rather than giving debugging information". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- §3.1.5 `instance`: a URI reference identifying "the specific occurrence of the problem", which may be "opaque to the client". This is the standards-sanctioned slot for an occurrence or correlation identifier. — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

**Extensions (§3.2)**
- Problem types "MAY extend the problem details object with additional members that are specific to that problem type", and "Clients consuming problem details MUST ignore any such extensions that they don't recognize". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

**Defining problem types (§4)**
- "New problem type definitions MUST document:" a type URI, a title and the HTTP status code. "A problem type URI SHOULD resolve to HTML [HTML5] documentation that explains how to resolve the problem." "Problem details are not a debugging tool for the underlying implementation". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

**about:blank (§4.2.1)**
- `about:blank` "indicates that the problem has no additional semantics beyond that of the HTTP status code", and "the title SHOULD be the same as the recommended HTTP status phrase for that code". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

**IANA registry (§4.2, §6)**
- RFC 9457 creates the "HTTP Problem Types" registry "for common, widely used problem type URIs, to promote reuse". Its policy is "Specification Required", and "Vendor-specific, application-specific, and deployment-specific values are unable to be registered." — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- Registry contents as fetched: `about:blank` (RFC 9457), `#date` "Date Not Acceptable" (400, RFC 9458 §6.5.2), `#ohttp-key` (400, RFC 9458 §5.3), and three digest-fields types, `#digest-unsupported-algorithms`, `#digest-invalid-values` and `#digest-mismatched-values` (400, draft-ietf-httpapi-digest-fields-problem-types). The registry holds no generic "validation error" or "not found" type. — [IANA HTTP Problem Types](https://www.iana.org/assignments/http-problem-types/http-problem-types.xhtml)

**Multiple problems (§3)**
- "it is RECOMMENDED that the most relevant or urgent problem be represented in the response". The RFC's validation example uses an `errors` extension: an array where "Each member is an object containing "detail" to describe the issue and "pointer" to locate the problem", with the pointer written as a JSON Pointer (RFC 6901). — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- Appendix D lists the changes from RFC 7807: the new registry, the clarification on multiple problems, and guidance for non-dereferenceable type URIs. — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

**Security (§5)**
- "avoid making implementation details such as a stack dump available through the HTTP interface". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

**ASP.NET Core mapping**
- ASP.NET Core's `ProblemDetailsDefaults` sets `problemDetails.Type ??= defaults.Type` from a status-code table that points at `https://tools.ietf.org/html/rfc9110#section-15.5.x`: 400→§15.5.1, 401→§15.5.2, 403→§15.5.4, 404→§15.5.5, 409→§15.5.10, 412→§15.5.13, 500→§15.6.1. 422 is an outlier and still maps to `rfc4918#section-11.2` with the title "Unprocessable Entity", not the RFC 9110 §15.5.21 name "Unprocessable Content". Status codes missing from the table (for example 429) get no default `type`. — [dotnet/aspnetcore ProblemDetailsDefaults.cs](https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/Shared/ProblemDetails/ProblemDetailsDefaults.cs)
- `AddProblemDetails()` registers `IProblemDetailsService`. ExceptionHandlerMiddleware, StatusCodePagesMiddleware and DeveloperExceptionPageMiddleware then emit problem details for error responses that have no body, provided the `Accept` header allows it. The default writer supports `application/json`, `application/problem+json` and wildcards, but not XML or `text/html`. — [Microsoft Learn: Handle errors in ASP.NET Core APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0)
- In Production, `RouteHandlerOptions.ThrowOnBadRequest` defaults to false. Minimal-API binding failures (malformed JSON, type conversion) then write a bare 400 without going through custom exception handlers. In ASP.NET Core 10 and earlier, a thrown `BadHttpRequestException` becomes a 500 unless the handler keeps its `StatusCode`. ASP.NET Core 11 keeps it by default. — [Microsoft Learn: Handle errors in ASP.NET Core APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0)
- .NET 10 added built-in Minimal API validation, which formats its error responses through the registered `IProblemDetailsService`, so `CustomizeProblemDetails` applies to them. Microsoft's own sample adds a `traceId` extension there. — [Microsoft Learn: Create responses in Minimal API apps](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses?view=aspnetcore-10.0)
- Validation failures (`ValidationProblemDetails` / `HttpValidationProblemDetails`) carry `errors` as an object keyed by property name, with an array of messages for each key, under the title "One or more validation errors occurred." — [DEV Community: Minimal API validation in .NET 10](https://dev.to/adrianbailador/minimal-api-validation-in-net-10-3c02); [Microsoft Learn (controllers tab: ValidationProblemDetails)](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0)
- A .NET 10 Preview 3 issue reported that built-in validation errors did not come back as `application/problem+json`. I could not confirm whether the final release changed this. — [dotnet/aspnetcore#61533](https://github.com/dotnet/aspnetcore/issues/61533)

**The `errors` shape debate**
- Object keyed by field name, `{"title": ["msg"]}`: ASP.NET Core `ValidationProblemDetails` (sources above).
- Array of `{detail, pointer}` objects using JSON Pointer: the RFC 9457 §3 example ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)). JSON:API uses a similar array of objects with `source.pointer`, `source.parameter` or `source.header` ([JSON:API](https://jsonapi.org/format/#errors)).
- Array of `{resource, field, code}` objects: GitHub ([GitHub REST troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)).
- A single `param` per error: Stripe ([Stripe errors](https://docs.stripe.com/api/errors)).

### Inferences
- The template's `type` (RFC 9110 section URLs) conforms to the RFC but carries no meaning beyond the status code. RFC 9457 intends `type` to identify a problem type, which is the role the template's `code` currently plays. Two consistent options:
  1. Keep `type` at the RFC 9110 URL (or `about:blank`) and treat `code` as the contract.
  2. Make `type` a per-code URI, absolute (for example `https://errors.example.com/todo.not_found`) or relative (Zalando style, `/problems/todo-not-found`), and keep `code` for terse matching.

  Option 2 matches RFC 9457 more closely. It does commit the template to maintaining documentation pages, or to accepting a non-resolvable URI, which §3.1.1 allows.
- The keyed-object `errors` shape is the de facto .NET convention, is what client form libraries expect, and is what `HttpValidationProblemDetails` produces. A keyed object cannot attach a per-field machine code (such as `required` or `too_long`) or represent errors that aren't tied to a field, unless it is extended. An array of `{pointer, detail, code}` objects covers both cases and matches RFC 9457 §3 and JSON:API, but departs from ASP.NET defaults.
- Under §3.1.3, `title` should be fixed per problem type, so the occurrence-specific text belongs in `detail`.

### Gaps
- I could not confirm from source that ASP.NET Core adds `traceId` by default. From background knowledge, the default problem details service adds `traceId` (Activity id or `HttpContext.TraceIdentifier`), but the `ProblemDetailsDefaults.cs` I fetched contained no such code, so it may have moved [unverified in this session].
- The IANA registry fetch reported "five" entries but listed six. The table above lists all six.

## 2. Google (google.rpc.Status, ErrorInfo, AIP-193, canonical codes)

### Takeaway
Google requires every error to be a `google.rpc.Status`, with an `ErrorInfo` whose `reason` is UPPER_SNAKE_CASE and unique together with `domain`. The `(reason, domain)` pair is the stable machine contract, and the message is for developers only. Google also requires checking permission before existence, so a caller without permission gets 403 whether or not the resource exists.

### Cited Findings
- "Services must return a google.rpc.Status message when an API error occurs" and "must use the canonical error codes defined in google.rpc.Code". — [AIP-193](https://google.aip.dev/193)
- `Status.message`: a developer-facing, human-readable "debug message" which should be in English. "Any dynamic aspects of the message must be included as metadata within the ErrorInfo". — [AIP-193](https://google.aip.dev/193)
- "All error responses must include an ErrorInfo within details." Each type of detail payload appears at most once, and there must not be more than one `BadRequest`. — [AIP-193](https://google.aip.dev/193)
- `ErrorInfo.reason` "must be at most 63 characters and match a regular expression of [A-Z][A-Z0-9_]+[A-Z0-9]". `domain` "must be a globally unique value, and is typically the name of the service". Services "must use the same (reason, domain) pair for the same error" and "must not use the same (reason, domain) pair for logically different errors." — [AIP-193](https://google.aip.dev/193)
- Metadata stability: metadata keys are at most 64 characters. Request-specific information that appears in the message must also appear in metadata. "All keys that have been included must continue to be included (but may have empty values)". — [AIP-193](https://google.aip.dev/193)
- `LocalizedMessage` carries user-facing text, defaulting to en-US. The `Help` payload holds a URL that "must be an absolute URL" and is accessible without authentication for public services. — [AIP-193](https://google.aip.dev/193)
- Partial errors: "APIs should not support partial errors." — [AIP-193](https://google.aip.dev/193)
- Existence leaks: "Permission must be checked prior to checking if the resource or parent exists." Without permission, "regardless of whether or not it exists, the service must error with PERMISSION_DENIED (HTTP 403)." With permission and no resource, the service returns NOT_FOUND (404). — [AIP-193](https://google.aip.dev/193)
- In the HTTP/JSON mapping, `error.code` is the HTTP status, and the JSON `status` field carries the `google.rpc.Code` name (for example "NOT_FOUND"). — [AIP-193](https://google.aip.dev/193)
- The old `cloud.google.com/apis/design/errors` page now 301-redirects to AIP-193. — [Google Cloud redirect](https://docs.cloud.google.com/apis/design/errors)

### Inferences
- Google's "check permission first, then return 403 uniformly" policy is an alternative to GitHub's "return 404 to hide" (section 7). Both avoid existence leaks. Google's choice is easier to debug. For multi-tenant isolation, where the caller should not learn that another tenant's resource exists, the 404 approach (RFC 9110 §15.5.4 MAY) is the more common choice.
- Google's reason-plus-domain pair is equivalent to a namespaced code like `todo.not_found`, with the domain split out.

### Gaps
- The fetched AIP-193 text does not define the `BadRequest.FieldViolation` field path format. From background knowledge, `error_details.proto` describes `field` as a dot-separated path with array indexes (for example `items[0].name`), plus `reason` and `localized_message` fields added in 2024 [unverified in this session].
- I did not retrieve the full canonical-code-to-HTTP table. From background knowledge: INVALID_ARGUMENT, FAILED_PRECONDITION and OUT_OF_RANGE→400, UNAUTHENTICATED→401, PERMISSION_DENIED→403, NOT_FOUND→404, ABORTED and ALREADY_EXISTS→409, RESOURCE_EXHAUSTED→429, CANCELLED→499, UNKNOWN, INTERNAL and DATA_LOSS→500, UNIMPLEMENTED→501, UNAVAILABLE→503, DEADLINE_EXCEEDED→504 [unverified in this session; see google/rpc/code.proto]. Notably, Google never uses 422.

## 3. Microsoft / Azure / Graph

### Takeaway
Microsoft uses a non-RFC envelope, `{"error": {code, message, target, details[], innererror}}`. Only `code`, which is mirrored in the `x-ms-error-code` header, is the contract. The message, target, details and innererror are explicitly not part of the contract. Azure says to return 404 instead of 403 only when 403 would leak existence.

### Cited Findings
- ErrorResponse = `{ error: ErrorDetail }`. ErrorDetail = `code` (required), `message` (required), `target`, `details[]`, `innererror` (optional, nested `code`/`innererror`). — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `#rest-error-code-header`: always return an `x-ms-error-code` header. Codes are part of the API contract and cannot change. `#rest-error-code-header-and-body-match`: `error.code` must equal the header. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `#rest-add-codes-in-new-api-version`: do not add new top-level error codes to an existing API version. `#rest-error-code-enum`: codes may be modelled as an extensible enum, and changing the code for the same condition is breaking. `#rest-descriptive-error-code-values`: give recoverable errors unique codes. `#rest-document-error-code-values`: document the codes. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `#rest-error-non-api-contract-fields`: message, target, details and innererror are not contract. `#rest-error-use-default-response`: in OpenAPI, avoid documenting specific error status codes unless the `default` response can't describe them. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Status codes: 400 for malformed requests, unknown fields, read-only fields or missing required fields. 409 when a create-only field differs on PATCH. 412 on an `If-Match` mismatch or `If-None-Match: *` on an existing resource. DELETE returns 204 even if the resource doesn't exist. The guidelines do not mention 422. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `#http-return-403-vs-404`: return 403 when the user lacks access, but 404 if admitting existence would leak information. 403 is preferred otherwise because it is easier to debug. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- `#http-header-request-id`: return `x-ms-request-id`. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Microsoft Graph uses `{"error": {"code": "badRequest", "message": ..., "innerError": {"code": "invalidRange", "request-id": ..., "date": ...}}}` with camelCase codes. Apps should "only code against error codes returned in code properties". The message isn't localized and "shouldn't be displayed directly to the user". Graph does return 422 ("semantically incorrect"). — [Microsoft Graph errors](https://learn.microsoft.com/en-us/graph/errors)

### Inferences
- Graph's `innerError.date` and `request-id` are precedent for a timestamp and a correlation ID in error bodies, but nested under a diagnostic sub-object rather than at the top level.
- Both Azure and Graph treat the message as volatile. That supports treating the template's `code`, not `message`/`detail`, as the contract.

### Gaps
- I did not fetch the separate Graph `errorResponses.md` guideline article.

## 4. Stripe, GitHub, Zalando, Twilio, Slack, JSON:API, Shopify

### Takeaway
Every major provider pairs a coarse category (HTTP status or error type) with a stable fine-grained string or numeric code and a documentation link. Zalando is the only major guideline that mandates `problem+json`, and it explicitly prefers 400 over 422 and relative, non-resolvable `type` URIs. GitHub is the main proponent of 422 for validation failures and of 404 for hiding resources.

### Cited Findings
**Stripe**
- Error object fields: `type` (enum: `api_error`, `card_error`, `idempotency_error`, `invalid_request_error`), `code` (short string for programmatic handling), `decline_code`, `advice_code`, `network_decline_code`, `network_advice_code`, `param` ("the parameter related to the error"), `message` (for card errors, "can be shown to your users"), `doc_url`, `request_log_url`, plus the related `charge`, `payment_intent`, `payment_method`, `setup_intent` and `source` objects. — [Stripe API: Errors](https://docs.stripe.com/api/errors)
- Status codes: 400, 401, 402 (Request Failed), 403, 404, 409 (idempotency conflict), 424, 429, 5xx. Stripe does not list 422. — [Stripe API: Errors](https://docs.stripe.com/api/errors)

**GitHub**
- 400 for invalid JSON, a non-object body, or an unsupported API version. 422 for "Invalid request" (missing parameters or wrong types) and "Validation Failed". The `errors` items carry a `code` from: `missing`, `missing_field`, `invalid`, `already_exists`, `unprocessable`, `custom`. — [GitHub REST: Troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)
- "GitHub uses a 404 Not Found response instead of a 403 Forbidden response" for private resources, to avoid confirming that they exist. — [GitHub REST: Troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)
- Uniqueness: GitHub reports it as 422 with `already_exists`, not as 409. — [GitHub REST: Troubleshooting](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)

**Zalando RESTful API Guidelines**
- Rule 176, "MUST support problem JSON". Rule 177, "MUST not expose stack traces" (they contain implementation details clients should never rely on, and can leak sensitive information). Rule 220, "MUST use most specific HTTP status codes". Rule 243, "MUST use official HTTP status codes". Rule 151, "MUST specify success and error responses". Rule 150, "SHOULD only use most common HTTP status codes". Rule 257, "SHOULD be careful with interpreting 404" (proxies and routers can return 404). — [Zalando guidelines](https://opensource.zalando.com/restful-api-guidelines/); [chapter source](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)
- Rule 176 on `type`: "Problem type and instance identifiers in our APIs are not meant to be resolved." Zalando recommends relative URI references such as `/problems/out-of-stock`. Absolute URIs are "strongly discouraged". — [Zalando chapter source](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)
- 422 is not recommended because 400 "already covers most use-cases". Use 400 for semantic and business validation too. 409 is for conflicts with current state and must be documented if used. 412 is for failed conditional requests (optimistic locking). 401 means unauthenticated and normally goes undocumented. — [Zalando chapter source](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)

**Twilio**
- `{"status": 400, "message": "...", "code": 21201, "more_info": "http://www.twilio.com/docs/errors/21201"}`. `code` and `more_info` are optional (the 404 example omits them). Codes are numeric and Twilio-specific. — [Twilio: Twilio's response](https://www.twilio.com/docs/usage/twilios-response)

**Slack**
- Every Web API response has a top-level `ok` boolean. On failure, `error` holds "a short machine-readable error code", for example `{"ok": false, "error": "something_bad"}`. — [Slack Web API](https://docs.slack.dev/apis/web-api/)

**JSON:API**
- Errors go in a top-level `errors` array, and a document cannot contain both `data` and `errors`. Error object members: `id`, `links.about`, `links.type`, `status` (string), `code`, `title` (constant per type), `detail`, `source.{pointer|parameter|header}`, `meta`. When several problems occur, use "the most generally applicable HTTP error code" (for example 400 or 500). — [JSON:API: Errors](https://jsonapi.org/format/#errors)

### Inferences
- `doc_url`, `more_info`, `documentation_url` and Google's `Help` are all the same idea as a dereferenceable RFC 9457 `type`. A per-code `type` URI would give the template that feature without a new field.
- Slack's `ok: false` exists because Slack's Web API is RPC-style and the HTTP status does not reliably signal failure (my inference: the fetched page does not state the HTTP status). An API that uses correct HTTP status codes gets nothing from `success: false`.

### Gaps
- I did not fetch Shopify. From background knowledge, Shopify REST returns `{"errors": ...}`, with `errors` either a string or an object keyed by field, and uses 422 for validation. Shopify GraphQL returns `userErrors[] {field[], message, code}` with HTTP 200 [unverified in this session].
- I did not fetch the GitHub REST error-body shape (`message`, `documentation_url`, `errors[] {resource, field, code}`). It is well known from GitHub's API but was not on the troubleshooting page [unverified in this session].

## 5. Error code design: format, stability, OpenAPI documentation

### Takeaway
Industry practice converges on one stable, documented, machine-readable string code per error condition, carried separately from the human-readable message. Format varies (Google `UPPER_SNAKE`, Stripe/GitHub/Slack `snake_case`, Graph `camelCase`, Azure `PascalCase`, Twilio numeric). Stability rules are stricter than format rules: never reuse a code for a different condition, never change the code for the same condition, and (Azure) never add top-level codes within an API version.

### Cited Findings
- Google: `reason` UPPER_SNAKE, at most 63 characters, unique together with `domain`. Never reuse it for a different error, and keep metadata keys stable. — [AIP-193](https://google.aip.dev/193)
- Azure: codes are API contract, and changing the code for the same condition is breaking. Don't add new top-level codes without a new API version. Codes may be an extensible string enum. Document them. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Azure on OpenAPI: prefer a single `default` error response over enumerating every 4xx status. — [Azure REST API Guidelines](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Zalando rule 151: MUST specify success and error responses. 401 is normally undocumented, and only object-specific 403s are documented. — [Zalando chapter source](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)
- RFC 9457 §4: a problem type definition MUST document its type URI, title and status. — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- Graph: code against `code`, never `message`. — [Microsoft Graph errors](https://learn.microsoft.com/en-us/graph/errors)
- Examples of each format: Stripe `code` strings such as `card_declined` (documented at [Stripe error codes](https://docs.stripe.com/error-codes.md), linked from [Stripe API: Errors](https://docs.stripe.com/api/errors)); GitHub `already_exists` ([GitHub](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)); Graph `badRequest` ([Graph](https://learn.microsoft.com/en-us/graph/errors)); Twilio `21201` ([Twilio](https://www.twilio.com/docs/usage/twilios-response)).

### Inferences
- Dotted, namespaced codes (`todo.not_found`, `request.invalid`) are uncommon among the big providers. Google gets namespacing from a separate `domain` field, and most providers use flat codes. They are fully compatible with RFC 9457 extensions, though, and they map cleanly onto per-type URIs (`type: https://…/problems/todo.not_found`). The essential properties are a documented catalogue, uniqueness, immutability and an additive-only policy.
- To list error codes per endpoint in OpenAPI, the template can reference one shared ProblemDetails schema (Azure-style `default`) and document per-endpoint `code` values as an enum or extension, or list them in the operation description.

### Gaps
- I found no authoritative cross-industry statistic on code formats. The comparison above covers only the providers sampled.

## 6. Validation errors: field paths, all errors at once, 400 vs 422, 409 for uniqueness, 412 for preconditions

### Takeaway
RFC 9110 §15.5.21 standardises 422 (Unprocessable Content). Usage is still split: GitHub and Graph use 422 for validation failures, while Google, Azure, Zalando and Stripe use 400. Most sources return all field errors at once. Path syntax varies: JSON Pointer (RFC 9457, JSON:API), dotted or bracket paths (Google, from background knowledge), or bare parameter names (Stripe, ASP.NET). For uniqueness, GitHub returns 422 `already_exists`, while Google uses ALREADY_EXISTS→409 (background knowledge) and Azure uses 409 for create-only conflicts. 412 is universally the status for failed `If-Match`/ETag preconditions.

### Cited Findings
- RFC 9110 §15.5.21: "The 422 (Unprocessable Content) status code indicates that the server understands the content type of the request content," and its syntax is correct, but it could not process the contained instructions. §15.5.1 400: "the server cannot or will not process the request" because of a perceived client error. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html)
- RFC 9110 §15.5.10 409: "the request could not be completed due to a conflict" with the current state of the target resource, which the user may be able to resolve. §15.5.13 412: "one or more conditions given in the request header fields" evaluated to false. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html)
- Use 422: GitHub (validation failures) ([GitHub](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)) and Microsoft Graph ([Graph](https://learn.microsoft.com/en-us/graph/errors)).
- Use 400, not 422: Zalando (explicit) ([Zalando](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)), Azure (400 for unknown, read-only and missing fields; no 422) ([Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)), Stripe (no 422 in its table) ([Stripe](https://docs.stripe.com/api/errors)), and ASP.NET Core `ValidationProblem` (400 by default) ([Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0)).
- JSON Pointer paths: the RFC 9457 §3 example `"pointer"` ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)) and JSON:API `source.pointer` ([JSON:API](https://jsonapi.org/format/#errors)).
- Multiple errors: JSON:API servers "may" report several, using the most general status ([JSON:API](https://jsonapi.org/format/#errors)). RFC 9457 recommends representing the most relevant problem, but its own example uses an `errors` array for several validation issues ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)). Google allows at most one `BadRequest`, which itself holds multiple field violations ([AIP-193](https://google.aip.dev/193)).
- 409 usage: Azure uses 409 when a create-only field differs on PATCH ([Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)). Stripe uses 409 for idempotency-key conflicts ([Stripe](https://docs.stripe.com/api/errors)). Graph uses 409 for state conflicts ([Graph](https://learn.microsoft.com/en-us/graph/errors)). Zalando says to return 200/204, not 409, for robust (idempotent) creation when the resource already exists ([Zalando](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)).
- 412: Azure uses it for an `If-Match` mismatch and for `If-None-Match: *` on an existing resource ([Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)). So do Zalando (optimistic locking) ([Zalando](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)) and Graph ([Graph](https://learn.microsoft.com/en-us/graph/errors)).
- ASP.NET Core still titles 422 "Unprocessable Entity" and points it at RFC 4918 §11.2 rather than RFC 9110 §15.5.21. — [ProblemDetailsDefaults.cs](https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/Shared/ProblemDetails/ProblemDetailsDefaults.cs)

### Inferences
- A defensible split: 400 for unparseable or ill-typed bodies, and either 400 (the Zalando/Azure/Google camp) or 422 (the GitHub/Rails/Laravel camp) for well-formed bodies that fail validation. Which camp matters less than consistency and documenting the choice. Keeping 400 matches ASP.NET defaults and avoids the outdated RFC 4918 `type` on 422.
- For "email already taken", 409 matches the RFC 9110 meaning (conflict with current server state) and Google's ALREADY_EXISTS. 422 with a field-level code matches GitHub. Either way, return a field-level entry so forms can highlight the field, and see section 7 on enumeration risk for registration.
- Field paths: whatever syntax the template picks, it should handle nested and array members unambiguously (for example `/items/0/name` or `items[0].name`) and use the same casing as the wire JSON (camelCase), not C# property names.

### Gaps
- I did not verify Rails and Laravel directly. From background knowledge, Laravel's `ValidationException` yields 422 with `{message, errors: {field: [msgs]}}`, and Rails scaffolds `render json: errors, status: :unprocessable_entity` (renamed `:unprocessable_content` in Rack 3.1) [unverified in this session].
- I did not confirm the Google `BadRequest.FieldViolation` path format (see section 2).

## 7. Authentication and authorization semantics: 401, 403, 404 hiding, enumeration

### Takeaway
RFC 9110 requires a `WWW-Authenticate` header on every 401. It allows 404 to hide the existence of a forbidden resource (§15.5.4 "MAY"). GitHub uses 404 for that purpose. Azure uses 404 only when existence would leak and otherwise prefers 403. Google instead returns 403 uniformly after checking permission first. OWASP ranks BOLA as API1:2023 and requires per-object authorization checks. For login, registration and password reset, OWASP requires generic messages, identical status codes and similar response times.

### Cited Findings
- RFC 9110 §15.5.2: "The server generating a 401 response MUST send a WWW-Authenticate header field" containing at least one challenge. — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html)
- RFC 9110 §15.5.4: 403 means "the server understood the request but refuses to fulfill it". "An origin server that wishes to "hide" the current existence of a forbidden target resource MAY" respond with 404 instead. §15.5.5: 404 covers a server that did not find the resource or "is unwilling to disclose that one exists". — [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html)
- GitHub: 404 instead of 403 for private resources. Tokens with insufficient permissions get "Resource not accessible by integration", and the `X-Accepted-GitHub-Permissions` header lists the permissions required. — [GitHub](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api)
- Azure `#http-return-403-vs-404`: 404 only if admitting existence leaks information. — [Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)
- Google: check permission before existence, then return PERMISSION_DENIED (403) regardless of existence. — [AIP-193](https://google.aip.dev/193)
- Zalando: 401 "really means unauthenticated", and 403 means not authorized. — [Zalando](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)
- OWASP API1:2023 BOLA: "Implement a proper authorization mechanism that relies on the user policies and hierarchy". Check that the logged-in user may perform the action on the record in every function that uses client input to access a record. "Prefer the use of random and unpredictable values as GUIDs for records' IDs". Write authorization tests. Comparing the JWT user ID to the parameter alone isn't sufficient. The page does not take a position on 404 vs 403. — [OWASP API Security Top 10 2023: API1](https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization)
- OWASP Authentication Cheat Sheet: respond with "a generic error message regardless of whether" the user ID or password was wrong, or the account is missing, locked or disabled. Correct examples: login, "Login failed; Invalid user ID or password."; password reset, "If that email address is in our database, we will send you an email to reset your password."; registration, "A link to activate your account has been emailed to the address provided." Processing time differs between cases unless the same hashing is done (timing attack). Differing HTTP status codes "may differ which can leak information". — [OWASP Authentication Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)

### Inferences
- For a multi-tenant template, the cleanest rule is: when the caller's tenant does not own a resource, return the same 404 problem (same `code`, same `title`/`detail`) as for a resource that does not exist, so the two cases are indistinguishable. Reserve 403 for "you can see it but may not do this action", or for role and permission failures on endpoints the caller knows exist. This is the RFC 9110 §15.5.4 MAY plus the GitHub/Azure practice.
- On registration, a 409 `user.email_taken` response is an enumeration oracle. OWASP's guidance favours accepting the request and sending an email out-of-band. If the product needs an inline "email taken" error, it should be a conscious, documented risk acceptance, ideally rate-limited.
- 401 problem responses should carry `WWW-Authenticate: Bearer …`. ASP.NET Core's JwtBearer handler emits it on challenge, but any custom 401 written by a handler must add it (from background knowledge).

### Gaps
- I did not re-fetch RFC 6750 §3 in this session. From background knowledge: Bearer 401s carry `WWW-Authenticate: Bearer realm=..., error="invalid_token", error_description=...`. The error codes are `invalid_request` (400), `invalid_token` (401) and `insufficient_scope` (403, with a `scope` attribute). A request with no credentials at all SHOULD NOT include an error code [unverified in this session; see https://www.rfc-editor.org/rfc/rfc6750#section-3].

## 8. What not to leak in 5xx; correlation IDs; `success: false` and `timestamp`

### Takeaway
Every standard and guideline sampled forbids stack traces and implementation details in error bodies (RFC 9457 §5, Zalando rule 177, AIP-193, ASP.NET guidance on the developer exception page). Correlation IDs are standard practice, but most providers carry them in a header (`x-ms-request-id`, Stripe `Request-Id`) or a diagnostic sub-object (Graph `innerError.request-id`). Top-level `success: false` appears only in RPC-style APIs that don't rely on HTTP status (Slack's `ok`). No sampled REST guideline recommends it alongside correct status codes. A timestamp appears only in Graph, nested as `innerError.date`.

### Cited Findings
- RFC 9457 §5: avoid exposing "implementation details such as a stack dump". §4: "Problem details are not a debugging tool for the underlying implementation". §3.1.4: `detail` should help the client fix the problem, "rather than giving debugging information". — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)
- Zalando rule 177: stack traces contain implementation details clients should never rely on, can leak sensitive information and can reveal vulnerabilities. — [Zalando](https://raw.githubusercontent.com/zalando/restful-api-guidelines/main/chapters/http-status-codes-and-errors.adoc)
- AIP-193: messages "must not assume that the user will know anything about its underlying implementation". — [AIP-193](https://google.aip.dev/193)
- ASP.NET Core: "Don't enable the Developer Exception Page unless the app is running in the Development environment". The page exposes the stack trace, query, cookies and headers. — [Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0)
- Correlation IDs: Azure `x-ms-request-id` ([Azure](https://github.com/microsoft/api-guidelines/blob/vNext/azure/Guidelines.md)), Graph `innerError.request-id` and `client-request-id` ([Graph](https://learn.microsoft.com/en-us/graph/errors)), Stripe `request_log_url` in the body ([Stripe](https://docs.stripe.com/api/errors)), and RFC 9457 `instance` as an opaque occurrence identifier ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)). Microsoft's ASP.NET sample adds `traceId` through `CustomizeProblemDetails` ([Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses?view=aspnetcore-10.0)).
- `ok`/`success` flags: only Slack among those sampled (`{"ok": false, "error": "..."}`). — [Slack](https://docs.slack.dev/apis/web-api/)
- Timestamp: only Graph (`innerError.date`). — [Graph](https://learn.microsoft.com/en-us/graph/errors)
- RFC 9457 §5 warns that duplicating the status (the `status` member) risks disagreement with the real HTTP status. — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)

### Inferences
- `success: false` repeats information already in the HTTP status and the `application/problem+json` media type. Like `status`, it is redundant data that can disagree with the real status, though it can never be wrong for a problem document. It is harmless under RFC 9457 §3.2, since clients must ignore unknown members, but no major REST guideline uses it. It mainly helps clients that ignore HTTP status, which is an anti-pattern.
- `message` duplicating `detail` is redundant in the same way. Keeping both doubles the surface that must stay in sync, and the Azure and Graph guidance says not to depend on message text anyway.
- `timestamp`: the client already has the HTTP `Date` header (RFC 9110 §6.6.1, from background knowledge), and the server logs have exact times keyed by trace ID. Graph is the only sampled precedent, and it nests the timestamp under diagnostics. It is optional at best.
- `traceId` (W3C trace-context ID) is broadly useful and matches ASP.NET convention. RFC 9457 `instance` is the standards-aligned alternative slot. Exposing the trace ID in a response header (for example `traceparent`/`traceresponse`, or `X-Request-Id`) as well would match Azure and Stripe practice.
- For 500s, a fixed generic `title`/`detail` plus `traceId` and a stable code (for example `server.error`) aligns with RFC 9457 §5, Zalando rule 177 and AIP-193. Never echo exception messages, because EF Core and database messages can contain SQL, constraint names or PII.

### Gaps
- I did not fetch Spring Boot's default `/error` body, which includes `timestamp`, `status`, `error` and `path`. That body is probably the origin of `timestamp` in many APIs [unverified in this session].
- I did not verify that Stripe returns a `Request-Id` header. The Stripe errors page fetched here mentions only `request_log_url`.
- I did not fetch the W3C Trace Context `traceresponse` header status (whether it is still a draft).
