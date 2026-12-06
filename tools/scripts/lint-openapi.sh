#!/bin/bash
# Lints the API's OpenAPI document with Spectral against .spectral.yaml, the API contract's rules.
# Exports the document with export-openapi.sh (which starts the app with an in-memory database), so
# it checks what the app serves, not a copy that could be stale.
#
# Usage: lint-openapi.sh [spectral lint options]
# Needs: node (npx fetches Spectral), jq, and what export-openapi.sh needs.

set -euo pipefail

repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
spec=$(mktemp -d)/openapi.json
trap 'rm -rf "$(dirname "$spec")"' EXIT

bash "$repo_root/VerticalSlice.Api/scripts/export-openapi.sh" "$spec"

npx --yes @stoplight/spectral-cli@6 lint "$spec" \
    --ruleset "$repo_root/.spectral.yaml" \
    --fail-severity error \
    "$@"
