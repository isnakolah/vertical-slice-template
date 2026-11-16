# Writing and refining issues

Write for a backend engineer delivering a client-facing API. Define what the client sends, receives and can rely on, along with the problem, constraints and verifiable outcomes. Leave implementation choices to the engineer. These instructions apply to any contributor or agent, regardless of editor, assistant or tools. The user's instructions take precedence.

## Working flow

1. Work on one selected issue at a time. Do not rewrite related issues or implement the feature unless requested.
2. Read the issue, its parent and dependencies. Search open and closed issues before creating new work.
3. Inspect relevant code, tests and local changes. Distinguish implemented behavior from intended behavior and preserve work in progress.
4. Check the starting point when practical. Include the commit, command and result for runtime claims. Do not reuse old failure reports as current facts.
5. Draft the problem, outcomes, constraints, acceptance criteria and concrete test cases. Resolve contract ambiguities from the repository and existing instructions; ask only when necessary.
6. For issue-by-issue refinement, provide both documented cases and executable tests unless the user requests a narrower scope. Run the relevant checks and report expected test-first failures separately from test infrastructure failures. Implement the feature only when requested.
7. Save and review the draft before publishing. Verify the published issue and report its URL, local changes, test results and unverified behavior.

Consult primary guidance when the user asks for standards or unfamiliar work needs research. General guidance is not an inflexible template.

## Issue structure

Every story and subissue must state its endpoint impact. Use the other sections below when relevant, and omit sections that add no information.

### Problem

Describe the current gap and its consequence. Include only essential repository context. Technical foundation work does not need an invented user story.

### Endpoint impact

Near the start, explicitly state one of: **New endpoint**, **Changes an existing endpoint**, or **No endpoint added or changed**. List the method and full route for each affected endpoint and identify which issue delivers it.

For changes, state the existing and expected behavior and any compatibility consequences. For internal/shared-contract work, identify the consuming endpoints and provide the shared schema; do not imply that this issue delivers those endpoints. A child issue must be understandable without reconstructing its API scope from the parent.

### Expected behavior

Specify observable outcomes. For data contracts, define required fields, accepted values, normalization, boundaries, null/missing behavior and output representation. Define rules once; avoid repeating prose as YAML and checklists.

### Client contract

Specify the request and response schemas using field tables, JSON Schema or an OpenAPI fragment. Examples may supplement a schema, but must not be the only definition when types, required fields or nullability would remain ambiguous.

- Describe path/query parameters, headers and request bodies separately. State when no body is accepted.
- Specify field names, types, required/optional status, nullability, allowed values and relevant boundaries. Distinguish missing input from an explicit default/zero value.
- Show the actual response structure, including the envelope, whether data is an object or array, encoded IDs, empty results and relevant headers such as Location.
- For endpoint work, define client-visible success/error status codes and error body formats. Link shared schemas rather than duplicating them across issues.
- Define transformations from submitted to returned values. Distinguish raw input limits from limits applied after normalization.
- Specify observable side effects and compatibility requirements when applicable. Do not substitute persistence models or CLR types for the wire contract.

### Constraints and scope

State genuine compatibility, authentication, authorization, side-effect and endpoint constraints. Link dependencies and identify work owned by related issues.

For endpoints, include the method/route, request and response shapes, and exact status codes for specific success/failure cases. Use a compact table or example when a full OpenAPI fragment would repeat the contract.

For internal work, say that no endpoint is introduced. Do not invent HTTP acceptance criteria for behavior outside the issue. Keep optional follow-ups separate from completion requirements.

### Wording

Use direct, precise statements about the required behavior. Use "must" for requirements and "may" only for optional behavior. Prefer concrete verbs such as "accept", "reject", "return", "create" and "list".

Explain terms such as "valid", "normalized", "standard response" and "authorized" wherever their meaning affects a client. Distinguish current behavior, required behavior and behavior delivered by another issue. Do not describe an in-memory account value as "stored" when persistence is outside the issue.

Before publishing, read the issue as both parties: can a client engineer integrate from the contract, and can a backend engineer identify what must be delivered without being instructed how to implement it?

### Acceptance criteria

Use a short checklist of independently verifiable outcomes. Cover relevant success, failure and boundary behavior.

Do not prescribe helper names, public methods, class layouts, file paths, design patterns or the order of implementation unless an existing compatibility contract requires them.

### Test cases

Use stable case IDs with concrete inputs/preconditions and expected results, preferably in a table. State a valid fixture and vary one field at a time. Cover success, boundaries, missing/null inputs, normalization, serialization and access rules as relevant.

When executable tests are requested:

- Connect documented cases to identifiable tests and parameterized datasets.
- Exercise production behavior, not a duplicate implementation in test code.
- Use existing tooling and avoid unrelated infrastructure.
- If implementation is missing, keep test-first failures executable and diagnostic where practical. Do not disguise them with unconditional skips or assertions that missing functionality is correct.
- Keep any adapter for missing contracts small. Reflection and internal naming choices are not feature acceptance criteria.
- Distinguish compilation errors, assertion failures, skips and infrastructure failures. Never claim unrun scenarios passed.
- Do not implement the feature merely to make the new tests pass unless that work was requested.

## Leave out

- Implementation walkthroughs, generic task lists and unnecessary method/class prescriptions.
- Repeated environment dumps, unrelated suite baselines and speculative blockers.
- Code or schema listings that duplicate a concise contract.
- Workflow requirements tied to a particular assistant, proprietary memory facility or tool integration.

## Parent issues

Parents are overviews: problem, scope, intended outcome, linked subissues and completion criteria. Detailed contracts and test cases belong in the relevant subissue. Edit parents only when requested.

When organizing implementation, state the recommended order and each issue's actual prerequisites. Record genuine dependencies using the tracker's native blocking relationships when available. Keep independent work unblocked, account for completed prerequisites, and distinguish sequencing preferences from hard dependencies. Verify the resulting relationships and show which issues are ready to start.

End child issues with `Part of #<parent>.` Preserve native parent/subissue relationships.

## Titles, labels and evidence

Use `Area: Outcome`, for example `Todos: Reject Titles Longer Than 200 Characters`.

Preserve suitable existing labels. New issues use only existing labels: one release label (`mvp` or `future`), the matching area, `api` for backend API work and extras only when applicable.

Before publication, confirm:

- The issue matches the requested scope and current code.
- Endpoint impact is explicit, including for every subissue, and the client-facing schemas are sufficiently defined.
- Expected behavior is testable while implementation choices remain open.
- Documented cases and executable tests agree.
- Missing implementation and unverified assumptions are explicit.
- Handles and decorator-like text are code-formatted to avoid unintended notifications.
- There are no secrets, leftover placeholders or unrequested edits to other issues.
- The published title, body, labels and links are correct.

## Reference guidance

- [GitHub: clear problems and success criteria](https://docs.github.com/en/copilot/tutorials/customization-library/custom-instructions/issue-manager). This is writing guidance, not a required tool or integration.
- [Atlassian: outcome-focused, testable acceptance criteria](https://www.atlassian.com/work-management/project-management/acceptance-criteria).
- [GOV.UK: goals and observable acceptance outcomes](https://www.gov.uk/service-manual/agile-delivery/writing-user-stories).
