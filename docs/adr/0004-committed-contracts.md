# 0004: Committed OpenAPI contracts

**Status:** accepted

## Context

The OpenAPI document existed only while the API ran in Development. A change to the contract (a renamed field, a new required property, a different status) showed up nowhere in review. A frontend or BFF that generates a client from it had nothing stable to generate from.

## Decision

- Each app that serves HTTP ships `apps/<app>/scripts/export-openapi.sh [output]`. Its document is committed as `contracts/openapi/<app>.json`.
- `tools/scripts/check-contracts.sh [app...]` exports each app's document and fails if it differs from the committed one. CI runs it, and lints every document against `contracts/.spectral.yaml`.
- The Postman sync publishes the committed document, not one exported in the workflow.

## Consequences

- Changing an endpoint means re-running the export and committing the diff, one more step in [Add a feature](../../README.md#add-a-feature). The diff is the client-visible change, reviewed beside the code.
- A frontend generates its client from `contracts/openapi/api.json`, so a breaking change becomes a compile error there.
- The file is large (about 25k lines). Review it by the diff, not by reading it.
