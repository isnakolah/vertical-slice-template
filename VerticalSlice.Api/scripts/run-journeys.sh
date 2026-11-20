#!/bin/bash
# Runs the Postman user journeys (postman/collections/VerticalSlice Journeys) end to end over HTTP.
#
# By default this starts the API with an in-memory database and throwaway settings, runs every
# journey against it, and stops it. Set JOURNEYS_BASE_URL to run against an API that's already up
# instead (local, staging): the journeys register their own users, so they write data there.
#
# Usage: run-journeys.sh [postman collection run options]
#   run-journeys.sh                        every journey
#   run-journeys.sh -i "04 Todos"          one folder
# Env:   JOURNEYS_BASE_URL  API to test instead of starting one
#        JOURNEYS_PORT      port to start the API on (default: 5918)

set -euo pipefail

repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
collection="$repo_root/postman/collections/VerticalSlice Journeys"
environment="$repo_root/postman/environments/Local.environment.yaml"

if ! command -v postman > /dev/null; then
    echo "The Postman CLI isn't installed: https://learning.postman.com/docs/postman-cli/postman-cli-installation/" >&2
    exit 1
fi

app_pid=""
build_output=""
work_dir=""

cleanup() {
    if [ -n "$app_pid" ]; then
        kill "$app_pid" 2>/dev/null || true
        wait "$app_pid" 2>/dev/null || true
    fi

    [ -z "$build_output" ] || rm -rf "$build_output"
    [ -z "$work_dir" ] || rm -rf "$work_dir"
}
trap cleanup EXIT

if [ -n "${JOURNEYS_BASE_URL:-}" ]; then
    base=$JOURNEYS_BASE_URL
else
    port=${JOURNEYS_PORT:-5918}
    base="http://127.0.0.1:$port"

    if curl -s -o /dev/null "$base/health"; then
        echo "Something is already listening on port $port. Set JOURNEYS_PORT to another port, or JOURNEYS_BASE_URL to test it." >&2
        exit 1
    fi

    build_output=$(mktemp -d)
    work_dir=$(mktemp -d)

    dotnet build "$repo_root/VerticalSlice.Api/VerticalSlice.Api.csproj" --nologo -v quiet -o "$build_output" >&2

    # Run from an empty folder so the app doesn't load a developer's .env or write logs into the repo.
    (
        cd "$work_dir"
        ASPNETCORE_ENVIRONMENT=Development \
        ASPNETCORE_URLS="$base" \
        DevDatabase__Provider=inmemory \
        DevDatabase__Name=journeys \
        HASHIDS_SALT="$(openssl rand -hex 16)" \
        JwtSettings__Secret="$(openssl rand -hex 32)" \
        JwtSettings__Issuer=journeys \
        JwtSettings__Audience=journeys \
        JwtSettings__ExpiryMinutes=15 \
        RefreshTokenSettings__ExpiryDays=30 \
        exec dotnet "$build_output/VerticalSlice.Api.dll"
    ) > "$work_dir/app.log" 2>&1 &
    app_pid=$!

    for _ in $(seq 1 120); do
        curl -s -o /dev/null "$base/health" && break

        if ! kill -0 "$app_pid" 2>/dev/null; then
            echo "The API exited before it was ready:" >&2
            cat "$work_dir/app.log" >&2
            exit 1
        fi

        sleep 0.5
    done

    if ! curl -s -o /dev/null "$base/health"; then
        echo "The API didn't answer $base/health in time:" >&2
        cat "$work_dir/app.log" >&2
        exit 1
    fi
fi

echo "Running the journeys against $base" >&2

# --insecure: local HTTPS uses the ASP.NET development certificate.
postman collection run "$collection" \
    --environment "$environment" \
    --env-var "baseUrl=$base" \
    --insecure \
    "$@"
