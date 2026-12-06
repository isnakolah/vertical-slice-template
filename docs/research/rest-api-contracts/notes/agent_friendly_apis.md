# Agent-friendly HTTP APIs: discovery, correct calls, error recovery, and OpenAPI quality (as of December 2026)

Scope note: the template under discussion is a .NET 11 minimal API that emits OpenAPI via Swashbuckle, with per-endpoint RFC 9457 problem-details responses carrying stable `code` enums (e.g. `todo.not_found`, `request.invalid`), a summary and description per endpoint, and strongly typed opaque string IDs. Findings below are oriented to what that contract should add or keep. Vendor marketing claims are marked "(vendor claim)".

## 1. Published guidance on designing APIs/tools for AI agents (OpenAI, Anthropic, MCP, Postman, Speakeasy/Stainless, llms.txt, Arazzo, OpenAPI 3.2)

### Takeaway
All primary sources converge on the same core: precise, distinct descriptions (what, when to use, when not to, what each parameter means), unambiguous typed parameters with enums, a small and non-overlapping surface, compact high-signal responses, and actionable error messages returned as data the model can read. OpenAPI 3.2 (Sept 2025) and Arazzo 1.1 (May 2026) are released; llms.txt is a widely adopted informal proposal, not a standard.

### Cited Findings

**Anthropic (tool-use docs and engineering guidance)**
- Claude docs call detailed descriptions "by far the most important factor in tool performance"; a description should cover what the tool does, when it should (and should not) be used, what each parameter means, and caveats/limitations, with "at least 3–4 sentences" per tool — [Claude docs: Define tools](https://platform.claude.com/docs/en/agents-and-tools/tool-use/define-tools)
- Optional `input_examples` (schema-validated example inputs) are recommended for complex, nested or format-sensitive inputs; each costs roughly 100–200 input tokens — [Claude docs: Define tools](https://platform.claude.com/docs/en/agents-and-tools/tool-use/define-tools)
- Claude docs recommend consolidating related operations into fewer tools (e.g. one tool with an `action` parameter instead of `create_pr`/`review_pr`/`merge_pr`), service-prefixed namespacing (`github_list_prs`), and responses that "return only high-signal information," using "semantic, stable identifiers (for example, slugs or UUIDs) rather than opaque internal references" — [Claude docs: Define tools](https://platform.claude.com/docs/en/agents-and-tools/tool-use/define-tools)
- Anthropic Engineering (11 Sep 2025): treat descriptions like onboarding "a new hire"; name parameters unambiguously ("Instead of a parameter named `user`, try a parameter named `user_id`"); don't wrap every endpoint 1:1 — prefer workflow-shaped tools (`schedule_event` over `list_users`+`list_events`+`create_event`; `search_contacts` over `list_contacts`) — [Anthropic: Writing effective tools for agents](https://www.anthropic.com/engineering/writing-tools-for-agents)
- Same post: resolving UUIDs to natural-language names (or 0-indexed IDs) "significantly improves Claude's precision in retrieval tasks by reducing hallucinations"; avoid surfacing low-level fields like `uuid`, `mime_type`, `256px_image_url` unless needed for chaining calls — [Anthropic: Writing effective tools for agents](https://www.anthropic.com/engineering/writing-tools-for-agents)
- Same post: offer a `response_format` enum (`concise`/`detailed`); measured example 206 vs 72 tokens; Claude Code caps tool responses at 25,000 tokens by default; when truncating, tell the agent how to narrow the query — [Anthropic: Writing effective tools for agents](https://www.anthropic.com/engineering/writing-tools-for-agents)
- Same post: errors should be actionable, not "opaque error codes or tracebacks," and should include specific guidance and examples of correctly formatted input so the agent can self-correct — [Anthropic: Writing effective tools for agents](https://www.anthropic.com/engineering/writing-tools-for-agents)
- Same post: namespacing scheme (prefix vs suffix) had "non-trivial effects" on evals and varies by model — choose by testing — [Anthropic: Writing effective tools for agents](https://www.anthropic.com/engineering/writing-tools-for-agents)

**OpenAI (function calling guide)**
- Write "clear and detailed function names, parameter descriptions, and instructions"; explain purpose, each parameter and its format, and what the output represents; make functions "predictable and intuitive" (least surprise) — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- "Use enums and object structure to prevent invalid states" — the guide's anti-example is `toggle_light(on: bool, off: bool)`, which permits invalid calls — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- "Intern test": could a person use the function correctly given only what the model sees? — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- Don't make the model fill arguments the code already knows; combine functions always called in sequence; aim for fewer than ~20 functions at the start of a turn (soft guideline), use tool search to defer the rest — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- Strict mode (recommended always on) requires `additionalProperties: false` on every object, every property listed in `required`, and optionality expressed as a union with `null` (e.g. `"type": ["string","null"]`); non-conforming schemas are rejected under `strict: true` and strict mode doesn't support every JSON Schema feature — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- Function output is a string whose format is up to the implementer (JSON, error codes, plain text); for no meaningful return value, return a success/failure string — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)

**Model Context Protocol (spec 2025-11-25)**
- Two error channels: protocol errors (JSON-RPC: unknown tool, malformed request) vs tool execution errors returned in the result with `isError: true` (API failures, input validation errors, business-logic errors). "Tool Execution Errors contain actionable feedback that language models can use to self-correct and retry with adjusted parameters"; clients SHOULD pass them to the model — [MCP spec: Tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)
- Example execution error text: "Invalid departure date: must be in the future. Current date is 08/08/2025." (states the rule and the context needed to fix) — [MCP spec: Tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)
- Schema reference: errors from the tool "SHOULD be reported inside the result object, with `isError` set to true, *not* as an MCP protocol-level error response. Otherwise, the LLM would not be able to see that an error occurred and self-correct" — [MCP schema 2025-11-25](https://modelcontextprotocol.io/specification/2025-11-25/schema)
- Tools may declare `outputSchema`; servers MUST return `structuredContent` conforming to it and SHOULD also return the serialized JSON as text for back-compat — [MCP spec: Tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)
- `ToolAnnotations` (all hints, untrusted unless server trusted): `readOnlyHint` (default false), `destructiveHint` (default true; meaningful only when not read-only), `idempotentHint` (default false: "calling the tool repeatedly with the same arguments will have no additional effect"), `openWorldHint` (default true) — [MCP schema 2025-11-25](https://modelcontextprotocol.io/specification/2025-11-25/schema)
- Tool names SHOULD be 1–128 chars of `[A-Za-z0-9_.-]`, unique per server, case-sensitive — [MCP spec: Tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)

**OpenAPI → MCP/tool generators (vendor blogs)**
- Speakeasy (Jun 2025, "50+ production MCP servers"): vague, near-duplicate summaries ("Fetches user details" vs "Get user info") cause wrong tool choice; each operation needs a precise description of what it does and when to use it, including distinguishing traits ("Requires admin access"); human docs are often too long and repetitive for LLM context — [Speakeasy blog](https://www.speakeasy.com/blog/generating-mcp-from-openapi-lessons-from-50-production-servers)
- Speakeasy: 1 operation ≈ 1 tool, so 200 endpoints ≈ 200 tools, "an overwhelming decision space"; prune aggressively (health/inspect endpoints, anything outside the agent's task); flatten nested envelopes such as `{result}` and strip unnecessary metadata from responses; separate LLM-facing descriptions via `x-speakeasy-mcp` (vendor feature) — [Speakeasy blog](https://www.speakeasy.com/blog/generating-mcp-from-openapi-lessons-from-50-production-servers)
- Stainless (May 2025): deep `$ref`/`$defs` nesting with unclear names confuses LLMs; clients differ in JSON Schema support (e.g. Cursor didn't handle `$ref`/`anyOf` and capped tools at 40 per server at time of writing; OpenAI agents supported `anyOf` but not at root); users generally want "about a dozen tools at a time"; for large APIs, expose three meta-tools (`list_api_endpoints`, `get_api_endpoint_schema`, `invoke_api_endpoint`) — [Stainless blog](https://www.stainless.com/blog/lessons-from-openapi-to-mcp-server-conversion)
- Stainless: when a client lacks `format` support, the generator appends the format to the field description — i.e. formats and constraints need to survive as prose too — [Stainless blog](https://www.stainless.com/blog/lessons-from-openapi-to-mcp-server-conversion)

**Postman "AI-Ready APIs" (2026)**
- Definition/framing: agents only have what is machine-readable; assessment uses 25 deterministic checks (no LLM), 5 categories (API Design, Developer Experience, Agent Discovery, Agent Understanding, Agent Usability), 7 surfaces (OpenAPI, docs, SDK, CLI, MCP server, well-known files, Postman collection), grades A+ "Agent-Optimized" → F "Not AI-Ready" — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology); [Postman blog, 28 Jul 2026](https://blog.postman.com/ai-ready-apis-agents-are-the-new-audience/)
- Blog practices: machine-readable versioned contract; complete typed schemas; discoverable auth; RFC 9457 problem details "so agents can parse failures instead of guessing and retrying"; no HTML error pages; descriptions clear enough to choose the right endpoint; documented idempotency; rate-limit headers; consistent pagination; sandbox — [Postman blog](https://blog.postman.com/ai-ready-apis-agents-are-the-new-audience/)
- Stat in a related Postman teaser (2026 State of the API Report, not independently verified): 1 in 4 organizations run AI agents in production; 13.2% say their APIs are fully ready (vendor survey) — [Postman blog](https://blog.postman.com/ai-ready-apis-agents-are-the-new-audience/)

**llms.txt**
- Proposed by Jeremy Howard on 3 Sep 2024 (page now v2.1); Markdown at `/llms.txt`: required H1, blockquote summary, optional prose, then H2 sections of `[name](url): notes` link lists; pages should offer clean `.md` twins (discoverable via `rel="alternate" type="text/markdown"`); explicitly "a proposal," not from a standards body — [llmstxt.org](https://llmstxt.org/)
- Postman's rubric weights "llms.txt present, valid, and comprehensive" at 30% of Agent Discovery, and also checks llms-full.txt, Markdown negotiation via `Accept`, MCP registry listing and `/.well-known/mcp.json` server card — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology)

**Arazzo**
- Arazzo Specification v1.1.0, dated 17 May 2026: describes sequences of API calls and their dependencies ("woven together") in human- and machine-readable form. Core objects: Workflow, Step (calls an operation or workflow), `successCriteria`, `onSuccess`/`onFailure` actions (retry governed by `retryAfter`, `retryLimit`), outputs, runtime expressions (`$statusCode`, `$response.body`, `$inputs`, `$steps`). The spec text itself does not mention AI agents as a use case — [Arazzo 1.1.0](https://spec.openapis.org/arazzo/latest.html)

**OpenAPI 3.2**
- OpenAPI 3.2.0 released September 2025 (Speakeasy lists 19 Sep 2025); backward-compatible with 3.1 (bump `openapi: 3.2.0`). Adds: formal streaming support (e.g. SSE/JSON Lines), hierarchical tags with `summary`/`parent`/`kind`, `QUERY` method and `additionalOperations`, `in: querystring` parameter location, example `dataValue`/`serializedValue`, OAuth 2.0 Device Authorization flow — [Redocly blog](https://redocly.com/blog/openapi-3-2); [Upgrading 3.1→3.2 (learn.openapis.org)](https://learn.openapis.org/upgrading/v3.1-to-v3.2); [Speakeasy release notes](https://speakeasy.com/openapi/release-notes)
- Tooling: Swagger announced 3.2 support on 10 Apr 2026; Microsoft OpenAPI.NET added 3.2 serialization/model support (Nov 2025 release announcements); Bump.sh announced partial 3.2 support Dec 2025 — [Swagger blog](https://swagger.io/blog/swagger-launches-support-for-openapi-3-2-0/); [Microsoft OpenAPI.NET blog](https://devblogs.microsoft.com/openapi/openapi-net-release-announcements/); [Bump.sh](https://docs.bump.sh/product-updates/2025/12/22/openapi-3-2-partial-support/)

### Inferences
- An HTTP API that is consumed by agents is, in practice, converted 1:1 into tools (operationId → tool name, summary/description → tool description, parameters/body schema → input schema). Every quality recommendation for tool definitions therefore applies directly to the OpenAPI document the template emits.
- The template's per-endpoint summary + description pattern is aligned with all sources; the summary should disambiguate sibling operations and the description should add "when to use / when not to use" and side effects.
- OpenAI strict mode's "all properties required, optional = nullable" rule means OpenAPI `required` and nullability must be exact, otherwise generated strict tools will be rejected or mis-typed.
- MCP's split maps cleanly onto HTTP: 4xx problem details are the "tool execution error" channel and must be readable, actionable data, not a transport failure.
- There's a tension worth stating in the contract: Anthropic prefers human-meaningful names over opaque IDs in responses, while also recommending stable identifiers for chaining. For opaque string IDs, the resolution is to return the ID *and* a human-readable label (e.g. `title`) on every reference, and document the ID's format and prefix.
- Whether the template's Swashbuckle can emit OpenAPI 3.2 depends on the Swashbuckle/OpenAPI.NET versions targeted for .NET 11 — not verified here.

### Gaps
- I did not find an official OpenAI or Anthropic doc page specifically about designing *REST APIs* (as opposed to tool definitions) for agents; guidance is extrapolated from tool-definition docs.
- The Postman API Readiness Analyzer's "48 checks across 8 pillars" and its "Agent Ready ≥ 70% with zero critical failures" threshold appeared only in search snippets; the skill page's pillar list was truncated and could not be verified ([skills.sh page](https://skills.sh/postman-devrel/agent-skills/postman-api-readiness)).
- Fern's "Agent Score" (22 checks per search snippet) was not fetched or verified.
- No primary-source detail on MCP's official guidance for *wrapping* existing REST APIs (beyond the spec) was retrieved.

## 2. Which response properties help agents most

### Takeaway
The strongest-sourced properties are: actionable error messages that say how to fix the request (Anthropic, MCP), machine-readable RFC 9457 problem details with a documented inventory of error codes (Postman), rate-limit/Retry-After signalling and documented idempotency (Postman), compact high-signal structured responses with a declared output schema (Anthropic, MCP), and enums that make invalid states unrepresentable (OpenAI). "Return the updated resource after a mutation" is consistent with this guidance but I found no primary source stating it as an agent-specific rule.

### Cited Findings
- Postman weights "Machine-readable errors, RFC 9457" at 28% of Agent Understanding: 4xx/5xx use `application/problem+json` with RFC 9457 fields, plus a "documented inventory of error codes"; CLI errors should be structured JSON "with a fix hint"; SDKs keep 401 and 403 as separate exception types — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology)
- RFC 9457 defines `type`, `title`, `status`, `detail`, `instance` and allows extension members; it obsoletes RFC 7807 — [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)
- Actionable errors with examples of correctly formatted inputs, not opaque codes/tracebacks — [Anthropic Engineering](https://www.anthropic.com/engineering/writing-tools-for-agents); MCP execution errors carry "actionable feedback that language models can use to self-correct" — [MCP spec: Tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)
- Postman Agent Usability: "Idempotency documented" 27% (mutating operations document idempotency; SDK built-in retry), "Rate-limit signaling" 22% (machine-readable rate-limit or `Retry-After` headers), "Pagination documented and consistent" 22% (one pattern: cursor, offset or page), "Sandbox separation" 20% — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology)
- The `Idempotency-Key` header is still an IETF httpapi working-group Internet-Draft (rev -07 Oct 2025, intended Standards Track; a rev -08 listing dated 2026-10-22 appears on the datatracker), not an RFC — [IETF datatracker](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/); [draft -07](https://www.ietf.org/archive/id/draft-ietf-httpapi-idempotency-key-header-07.html)
- MCP's `idempotentHint` annotation exists precisely so clients can tell whether repeating a call is safe — [MCP schema 2025-11-25](https://modelcontextprotocol.io/specification/2025-11-25/schema)
- Declaring an output schema "help[s] clients and LLMs understand and properly handle structured tool outputs" — [MCP spec: Tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)
- Include only the fields needed to reason about the next step; bloated responses "waste context" — [Claude docs: Define tools](https://platform.claude.com/docs/en/agents-and-tools/tool-use/define-tools); flatten envelopes and drop metadata — [Speakeasy blog](https://www.speakeasy.com/blog/generating-mcp-from-openapi-lessons-from-50-production-servers)
- Enums and object structure prevent invalid states — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- Examples: Postman weights "Example coverage" (examples in spec parameters and responses) at 10% of API Design — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology); adding an input example to a tool docstring measurably improved correct input construction in one study — [arXiv 2504.15546](https://arxiv.org/html/2504.15546v2)
- Pagination/truncation must tell the agent how to get more or narrow — [Anthropic Engineering](https://www.anthropic.com/engineering/writing-tools-for-agents)

### Inferences
- For the template's problem details, the agent-useful minimum is: stable `code` (machine branch key), `detail` phrased as a fix instruction ("`dueDate` must be in the future; received 2026-11-30"), and for validation errors a per-field list with a JSON Pointer to the offending field plus its own code and message. RFC 9457 permits these as extension members.
- Retry guidance should be explicit and machine-readable: `Retry-After` on 429/503, and either a documented per-code "retryable" classification in the spec (e.g. in the `code` enum's description) or a `retryable` extension member. No primary source mandates a `retryable` boolean; it is a design choice.
- Returning the full updated resource (200/201 with body) after POST/PUT/PATCH lets an agent verify the new state without an extra GET, and avoids prose-only "Updated successfully" bodies that carry no state. This follows from Anthropic's "high-signal" and MCP's structured-output guidance but is not stated by them for HTTP specifically.
- Documenting idempotency per operation (PUT/DELETE idempotent by method; POST via `Idempotency-Key` if supported) is a scored criterion and directly enables safe agent retries after timeouts.

### Gaps
- No benchmark isolates the effect of any single response property (e.g. field pointers vs no pointers, `retryable` flag) on agent recovery rates.
- No primary source found that specifically recommends returning the updated resource after mutation *for agents*.

## 3. OpenAPI quality practices and linting/scoring rubrics

### Takeaway
Agent-readiness rubrics score: valid versioned OpenAPI 3.x, typed request and 2xx schemas, declared and applied security schemes, examples on parameters and responses, meaningful operation and parameter descriptions, clear summaries with stable operationIds, RFC 9457 errors with a documented code inventory, documented idempotency, rate-limit headers and consistent pagination. Spectral's built-in OAS ruleset enforces part of this (operationId presence/uniqueness, descriptions, tags, success responses, valid examples).

### Cited Findings
- Postman API Design category weights: machine-readable versioned contract 25%; schema coverage and depth 25% (typed request and 2xx response schemas, reasonable shape); auth declared and discoverable 25% (security schemes defined *and applied*, OAuth scopes described); security/governance hygiene 15% (no credential-shaped strings, "no critical lint violations"); example coverage 10% — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology)
- Postman Agent Understanding: "Operation purpose clarity" 25% = "clear summaries and stable operationIds"; Developer Experience includes "Description completeness" (meaningful operation and parameter descriptions) 15%; "Description consistency across surfaces" 7% — [Postman methodology](https://www.postman.com/ai/ai-ready-apis/methodology)
- Spectral `spectral:oas` ruleset (severity): `operation-operationId` warn; `operation-operationId-unique` error; `operation-operationId-valid-in-url` warn; `operation-description` warn; `operation-tags` warn; `operation-success-response` warn; `oas3-valid-media-example` error; `oas3-valid-schema-example` error; `oas3-schema` error; `no-$ref-siblings` error; `info-description` warn; `oas3-parameter-description` and `tag-description` warn but off by default — [Spectral OpenAPI rules](https://raw.githubusercontent.com/stoplightio/spectral/develop/docs/reference/openapi-rules.md)
- Academic smell catalog for agent-readiness of OpenAPI: documentation smells LAZY, BLOATED, TANGLED, FRAGMENTED; REST smells PATH (action-oriented URIs), METHOD (wrong verb), INPUT (weakly specified params/bodies), RESPONSE (unclear schemas, status codes or errors), SECURITY. In one industrial scan of ~600 endpoints, RESPONSE smells were in 100% of endpoints, LAZY 90%, INPUT 88%, SECURITY 68% — [arXiv 2605.14312 (EASE 2026)](https://arxiv.org/html/2605.14312v1)
- Same paper's remediation guidance: complete summaries and descriptions (purpose, inputs, outputs, usage, examples); explicit formats (UUID, email), validation constraints and complete `required`; accurate success codes (201 for create) and detailed success *and* error schemas; defined security schemes; resource-oriented paths — [arXiv 2605.14312](https://arxiv.org/html/2605.14312v1)
- Strict-mode tool schemas require exact `required` lists and nullable unions, and reject unsupported constructs — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling); client schema support varies (`$ref`, `anyOf`, `format`) so generators inline/transform — [Stainless blog](https://www.stainless.com/blog/lessons-from-openapi-to-mcp-server-conversion)
- A Progress OpenEdge MCP guide notes tool names and arguments are derived from `operationId`, parameters and request-body schemas — [Progress docs](https://docs.progress.com/bundle/openedge-mcp-server/page/OpenAPI-specification-quality-guidelines.html) (from search snippet, not fetched)

### Inferences
- Concrete spec rules the template should enforce in CI (e.g. with Spectral plus custom rules): every operation has a unique verb-noun `operationId` (stable across releases, since it becomes the tool name), a summary distinct from its siblings, a description; every parameter and property has a description; every 4xx/5xx response references the problem-details schema with the endpoint's `code` enum; every request/response has at least one example that validates against its schema; `required`/nullable match runtime behavior; security is declared per operation.
- Enum descriptions: OpenAPI/JSON Schema has no native per-value description; a common approach is `oneOf` of `const` values each with a `description`, or documenting the values in the schema description. The template's error `code` enums benefit from per-value meanings and fix hints. (No primary source fetched on the best encoding.)
- Because operationIds become tool names, renaming one is effectively a breaking change for agent integrations.

### Gaps
- Redocly's recommended ruleset, Vacuum, and Zalando's Zally rules were not fetched; I can't give verified rule names or severities for them.
- I found no published "agent readiness" rubric beyond Postman's (and the unverified Fern/Postman-analyzer variants) with documented weights.
- No verified source on the best way to attach descriptions to individual enum values in OpenAPI 3.1/3.2.

## 4. Pitfalls that confuse agents

### Takeaway
Documented pitfalls: near-duplicate or vague operation descriptions, too many tools, envelopes/metadata that bury the payload, booleans that allow contradictory states (toggle-style designs), undocumented required headers and wrongly declared security, parameter type mismatches between spec and runtime, HTML error bodies, and verbose prose that costs tokens without adding signal.

### Cited Findings
- Near-duplicate summaries cause wrong tool selection; 200 endpoints → 200 tools overwhelms the model; nested envelopes like `{result}` should be flattened — [Speakeasy blog](https://www.speakeasy.com/blog/generating-mcp-from-openapi-lessons-from-50-production-servers)
- Overlapping tools "distract agents from efficient strategies" — [Anthropic Engineering](https://www.anthropic.com/engineering/writing-tools-for-agents)
- `toggle_light(on: bool, off: bool)` is the OpenAI guide's example of a design that "allows invalid calls"; use enums/object structure instead — [OpenAI: Function calling](https://developers.openai.com/api/docs/guides/function-calling)
- Five recurring OpenAPI defects that broke generated tools: (A) incorrect/missing security schemes (14.4% of endpoints; e.g. GitHub spec omitting security definitions); (B) malformed or relative base URLs (unresolved `servers` placeholder); (C) undocumented runtime headers/token prefixes (Notion's required `Notion-Version` header absent from its spec); (D) parameter type mismatches (GitLab `project_id` declared integer, API expects string); (E) auth declared on only some endpoints (5 of 24 → 401s) — [arXiv 2507.16044](https://arxiv.org/html/2507.16044v1)
- Errors that return HTML instead of JSON are called out as an anti-pattern — [Postman blog](https://blog.postman.com/ai-ready-apis-agents-are-the-new-audience/)
- Human-oriented descriptions are often verbose and repeat information, consuming context tokens — [Speakeasy blog](https://www.speakeasy.com/blog/generating-mcp-from-openapi-lessons-from-50-production-servers)
- Low-level identifiers like `uuid`, `mime_type` in responses increase hallucination vs natural-language names — [Anthropic Engineering](https://www.anthropic.com/engineering/writing-tools-for-agents)
- An agent appended "2025" to search queries until the description was fixed — illustrating that unstated conventions get guessed — [Anthropic Engineering](https://www.anthropic.com/engineering/writing-tools-for-agents)
- Deep `$ref` nesting and recursive schemas confuse LLMs or are dropped by clients — [Stainless blog](https://www.stainless.com/blog/lessons-from-openapi-to-mcp-server-conversion)

### Inferences
- 200-with-error-body responses defeat both HTTP-aware clients and the MCP "isError" mapping; status code plus problem details is the agent-legible pattern (consistent with Postman's RFC 9457 check, though no source tested 200-error bodies directly).
- Toggle endpoints (`POST /todos/{id}/toggle`) are non-idempotent and make the outcome depend on unseen state; explicit-state designs (`PUT .../completion` with `{ "completed": true }` or `PATCH` with the field) are idempotent and self-describing. This is an inference from the OpenAI invalid-state guidance and the idempotency emphasis, not a direct quote.
- Free-text success messages ("Todo updated") give the agent nothing to verify; return the resource or a typed result.
- Any header the template requires (tenant, correlation, API version) must be declared as a parameter in the spec; otherwise agents fail as in defect (C) above.

### Gaps
- No controlled study found specifically on 200-with-error-body or toggle endpoints and agent error rates.

## 5. Evidence on how spec/documentation quality affects LLM tool-call accuracy

### Takeaway
Evidence exists and points one way, but it is mostly small-scale or correlational. The strongest quantitative result: fixing an average of ~19 lines per flawed OpenAPI spec raised generated-tool call success from 76.5% to 99.9% across 1,023 calls on 50 APIs. An industrial case study saw ~70% planning failures with original docs vs 90% correct plans with enriched docs (10 tasks, explicitly non-causal). Anthropic reports SOTA SWE-bench Verified results after description refinements (vendor claim, no ablation numbers published).

### Cited Findings
- AutoMCP (Jul 2025): 50 real-world APIs, 5,066 endpoints; of 1,023 sampled tool calls, 783 (76.5%) succeeded with original specs; after 174 lines of fixes across nine flawed specs (~19 lines/API), 1,022/1,023 (99.9%) succeeded — all failures traced to OpenAPI omissions/inconsistencies — [arXiv 2507.16044](https://arxiv.org/html/2507.16044v1)
- Industrial study (May 2026, EASE 2026): with original OpenAPI docs ~70% of agent tasks failed in planning, 10% of expected endpoints identified, none end-to-end; with enriched docstrings 90% correct plans, 80% endpoints identified, all identified endpoints executed. Authors state results are indicative (10 tasks, single runs) and do not establish causation — [arXiv 2605.14312](https://arxiv.org/html/2605.14312v1)
- REST-APIs-as-tools framework (2025): adding a simulated input example to a tool's docstring measurably improved correct input construction (134 test cases, one application); fluent human-like utterances produced more tool-identification and input-specification errors — [arXiv 2504.15546](https://arxiv.org/html/2504.15546v2)
- DocSchisel (2026) reports a 95.89% relative improvement in agent success rate from optimized tool documentation (authors' self-reported figure; not verified against full text) — [arXiv 2608.10037](https://arxiv.org/pdf/2608.10037)
- Anthropic: Claude Sonnet 3.5 reached state-of-the-art on SWE-bench Verified after "precise refinements to tool descriptions," "dramatically reducing error rates" (vendor claim; no ablation published in the post) — [Anthropic Engineering](https://www.anthropic.com/engineering/writing-tools-for-agents)
- Gorilla/APIBench (2023): retrieval-aware fine-tuning with API documentation reduced hallucinated API calls and let the model adapt to documentation changes at test time — [arXiv 2305.15334](https://arxiv.org/abs/2305.15334)
- An "agent-callable feature coverage" paper argues structurally valid documentation does not guarantee agent usability — [arXiv 2609.35789](https://arxiv.org/pdf/2609.35789) (search snippet only)

### Inferences
- The AutoMCP data suggest the highest-return fixes are boring correctness items (security declared per operation, correct base URL, declared headers, accurate types), before description prose. The template can guarantee these by generating the spec from code and testing it against the running app.
- Description/example quality appears to matter most for *selection and planning* (which endpoint, in what order), while schema accuracy matters most for *execution* (valid call).

### Gaps
- No large controlled benchmark (e.g. BFCL, ToolBench) result was found that isolates OpenAPI description quality as the variable; BFCL/ToolBench measure model capability on fixed tool sets rather than spec quality.
- No public data on agent *error recovery* rates as a function of problem-details quality (codes, field pointers, retry hints).
- DocSchisel and 2609.35789 figures were not verified against full text.
