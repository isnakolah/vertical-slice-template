#!/bin/bash
# Writes the API's OpenAPI document to a file. The document only exists while the app runs, so this
# starts the app with an in-memory database and throwaway settings, reads it, and stops the app.
#
# This is how the API's contract gets into contracts/openapi/api.json, which is committed. Building the API runs it
# (see the ExportOpenApi target in VerticalSlice.Api.csproj), so commit the diff a build leaves. CI runs
# tools/scripts/check-contracts.sh, which fails when the two differ.
#
# Usage: export-openapi.sh [output file]   (default: contracts/openapi/api.json)
# Env:   OPENAPI_SERVER_URL  base URL written into the document (default: the local dev URL)
#        OPENAPI_EXPORT_PORT port to run on while exporting (default: 5917)
#        OPENAPI_APP_DLL     an already built VerticalSlice.Api.dll to run instead of building one (the build passes it)
#        OPENAPI_OPERATIONS_FILE  the frozen list of operations (operations.txt) to add new ones to (the build passes it).
#                            It only adds: a line the API no longer serves stays, so the contract test fails on a
#                            removed or renamed operation, which is a breaking change.

set -euo pipefail

if [ $# -gt 1 ]; then
    echo "Usage: $0 [output file]" >&2
    exit 2
fi

app_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
repo_root=$(cd "$app_root/../.." && pwd)
output=${1:-$repo_root/contracts/openapi/api.json}
port=${OPENAPI_EXPORT_PORT:-5917}
server_url=${OPENAPI_SERVER_URL:-https://localhost:57293}
base="http://127.0.0.1:$port"

if curl -s -o /dev/null "$base/health"; then
    echo "Something is already listening on port $port. Set OPENAPI_EXPORT_PORT to another port." >&2
    exit 1
fi

build_output=$(mktemp -d)
work_dir=$(mktemp -d)
app_pid=""

cleanup() {
    if [ -n "$app_pid" ]; then
        kill "$app_pid" 2>/dev/null || true
        wait "$app_pid" 2>/dev/null || true
    fi

    rm -rf "$build_output" "$work_dir"
}
trap cleanup EXIT

if [ -n "${OPENAPI_APP_DLL:-}" ]; then
    app_dll=$OPENAPI_APP_DLL
else
    # ExportOpenApi=false: this build must not run the export again.
    dotnet build "$app_root/src/VerticalSlice.Api/VerticalSlice.Api.csproj" --nologo -v quiet -o "$build_output" -p:ExportOpenApi=false >&2
    app_dll="$build_output/VerticalSlice.Api.dll"
fi

# Run from an empty folder so the app doesn't load a developer's .env or write logs into the repo.
(
    cd "$work_dir"
    ASPNETCORE_ENVIRONMENT=Development \
    ASPNETCORE_URLS="$base" \
    DevDatabase__Provider=inmemory \
    DevDatabase__Name=openapi-export \
    HASHIDS_SALT=openapi-export \
    JwtSettings__Secret="$(openssl rand -hex 32)" \
    JwtSettings__Issuer=openapi-export \
    JwtSettings__Audience=openapi-export \
    JwtSettings__ExpiryMinutes=15 \
    RefreshTokenSettings__ExpiryDays=30 \
    exec dotnet "$app_dll"
) > "$work_dir/app.log" 2>&1 &
app_pid=$!

for _ in $(seq 1 120); do
    curl -s -o /dev/null "$base/health" && break

    if ! kill -0 "$app_pid" 2>/dev/null; then
        echo "The app exited before it was ready:" >&2
        tail -n 30 "$work_dir/app.log" >&2
        exit 1
    fi

    sleep 0.5
done

curl -sS --fail -o "$work_dir/swagger.json" "$base/swagger/v1/swagger.json"

# Swashbuckle leaves servers out. Postman uses the first one as the collection's baseUrl.
jq --arg url "$server_url" '.servers = [{ url: $url }]' "$work_dir/swagger.json" > "$output"

echo "Wrote $output ($(jq '[.paths[][]] | length' "$output") operations)" >&2

if [ -n "${OPENAPI_OPERATIONS_FILE:-}" ]; then
    # One "METHOD /route OperationId" line per operation, merged with the lines already frozen, in ordinal order.
    jq -r '.paths | to_entries[] | .key as $path | .value | to_entries[]
           | select(.value | type == "object" and has("operationId"))
           | "\(.key | ascii_upcase) \($path) \(.value.operationId)"' "$output" > "$work_dir/operations.txt"
    touch "$OPENAPI_OPERATIONS_FILE"
    added=$(LC_ALL=C comm -13 <(LC_ALL=C sort -u "$OPENAPI_OPERATIONS_FILE") <(LC_ALL=C sort -u "$work_dir/operations.txt"))

    if [ -n "$added" ]; then
        LC_ALL=C sort -u "$OPENAPI_OPERATIONS_FILE" "$work_dir/operations.txt" -o "$OPENAPI_OPERATIONS_FILE"
        echo "Added to $OPENAPI_OPERATIONS_FILE:" >&2
        echo "$added" | sed 's/^/  /' >&2
    fi
fi
