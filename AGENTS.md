# Agent instructions

- **Issue refinement:** work on one issue at a time. Describe the problem, expected behavior, constraints and verifiable test cases; leave implementation choices to the engineer. Follow [.github/issue-instructions.md](.github/issue-instructions.md).
- **Backend contracts:** write for a backend engineer delivering a client-facing API. Every story and subissue states whether it adds, changes or introduces no endpoint, and specifies the applicable request/response schemas and client-visible behavior. Use precise wording that separates requirements from implementation advice.
- **Tests:** for issue-by-issue refinement, provide documented cases and executable tests unless the user requests a narrower scope. Report what ran, failed or remains unverified. Implement features only when requested, including when test-first coverage is intentionally red.
- **Shared workflow:** keep durable instructions in repository files, in plain language that applies to any agent or editor. Avoid relying on a particular assistant's memory, tools or configuration.
