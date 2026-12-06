#!/bin/bash
# Lints every committed OpenAPI document in contracts/openapi/ with Spectral against contracts/.spectral.yaml, the
# rules every API contract in this repo follows. check-contracts.sh is what proves each document matches what its app
# serves, so this lints the files reviewers read.
#
# Usage: lint-openapi.sh [spectral lint options]
# Needs: node (npx fetches Spectral).

set -euo pipefail

repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)

npx --yes @stoplight/spectral-cli@6 lint "$repo_root/contracts/openapi/*.json" \
    --ruleset "$repo_root/contracts/.spectral.yaml" \
    --fail-severity error \
    "$@"
