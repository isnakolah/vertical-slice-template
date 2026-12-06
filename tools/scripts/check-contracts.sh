#!/bin/bash
# Fails when a committed contract no longer matches what its app serves.
#
# The convention, for any app under apps/: an app that serves an HTTP API ships scripts/export-openapi.sh, which
# writes its OpenAPI document to the path it's given, and commits that document as contracts/openapi/<app>.json.
# This script exports each one afresh and compares. Fix a failure by running the export script it names, reviewing
# the diff, and committing it: the contract changing is part of the change.
#
# Usage: check-contracts.sh [app ...]   (default: every app; an app's CI workflow passes its own name)
# Needs: jq, and whatever each export script needs.

set -euo pipefail

repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
work_dir=$(mktemp -d)
trap 'rm -rf "$work_dir"' EXIT

failed=0
checked=0

if [ $# -gt 0 ]; then
    exporters=()
    for app in "$@"; do exporters+=("$repo_root/apps/$app/scripts/export-openapi.sh"); done
else
    exporters=("$repo_root"/apps/*/scripts/export-openapi.sh)
fi

for exporter in "${exporters[@]}"; do
    if [ ! -f "$exporter" ]; then
        [ $# -eq 0 ] && continue
        echo "::error::No ${exporter#"$repo_root"/}." >&2
        failed=1
        continue
    fi

    app=$(basename "$(dirname "$(dirname "$exporter")")")
    committed="$repo_root/contracts/openapi/$app.json"
    fresh="$work_dir/$app.json"
    checked=$((checked + 1))

    bash "$exporter" "$fresh"

    if [ ! -f "$committed" ]; then
        echo "::error::apps/$app serves an API but contracts/openapi/$app.json isn't committed. Run: bash apps/$app/scripts/export-openapi.sh" >&2
        failed=1
    elif ! diff -u <(jq -S . "$committed") <(jq -S . "$fresh") > "$work_dir/$app.diff"; then
        echo "::error::contracts/openapi/$app.json is out of date with apps/$app. Run: bash apps/$app/scripts/export-openapi.sh" >&2
        cat "$work_dir/$app.diff" >&2
        failed=1
    else
        echo "contracts/openapi/$app.json matches apps/$app" >&2
    fi
done

for committed in "$repo_root"/contracts/openapi/*.json; do
    [ $# -eq 0 ] || break
    [ -f "$committed" ] || continue
    app=$(basename "$committed" .json)

    if [ ! -f "$repo_root/apps/$app/scripts/export-openapi.sh" ]; then
        echo "::error::contracts/openapi/$app.json has no app exporting it (apps/$app/scripts/export-openapi.sh)." >&2
        failed=1
    fi
done

echo "Checked $checked contract(s)." >&2
exit "$failed"
