#!/bin/bash
# Writes the API's OpenAPI document to a file. The document only exists while the app runs, so this
# starts the app with an in-memory database and throwaway settings, reads it, and stops the app.
#
# This is how the API's contract gets into contracts/openapi/api.json, which is committed: run it after changing an
# endpoint and commit the result. CI runs tools/scripts/check-contracts.sh, which fails when the two differ.
#
# Usage: export-openapi.sh [output file]   (default: contracts/openapi/api.json)
# Env:   OPENAPI_SERVER_URL  base URL written into the document (default: the local dev URL)
#        OPENAPI_EXPORT_PORT port to run on while exporting (default: 5917)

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

dotnet build "$app_root/src/VerticalSlice.Api/VerticalSlice.Api.csproj" --nologo -v quiet -o "$build_output" >&2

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
    exec dotnet "$build_output/VerticalSlice.Api.dll"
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
