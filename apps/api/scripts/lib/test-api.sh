#!/bin/bash
# Starts the API for an HTTP test run, with an in-memory database and throwaway secrets, and stops
# it when the calling script exits. Sourced by run-journeys.sh and run-load.sh.
#
#   start_test_api <port> <build configuration> <ASPNETCORE_ENVIRONMENT>
#
# Sets test_api_base to the URL it listens on, and test_api_admin_email and test_api_admin_password to a system
# admin that exists only in that run. Needs app_root (apps/api) set by the caller.

test_api_pid=""
test_api_build_output=""
test_api_work_dir=""
test_api_admin_email="system-admin@example.com"
test_api_admin_password="Aa1!$(openssl rand -hex 16)"

stop_test_api() {
    if [ -n "$test_api_pid" ]; then
        kill "$test_api_pid" 2>/dev/null || true
        wait "$test_api_pid" 2>/dev/null || true
    fi

    [ -z "$test_api_build_output" ] || rm -rf "$test_api_build_output"
    [ -z "$test_api_work_dir" ] || rm -rf "$test_api_work_dir"
}

start_test_api() {
    local port=$1 configuration=$2 environment=$3

    test_api_base="http://127.0.0.1:$port"

    if curl -s -o /dev/null "$test_api_base/health"; then
        echo "Something is already listening on port $port. Choose another port, or point the script at a running API." >&2
        exit 1
    fi

    trap stop_test_api EXIT

    test_api_build_output=$(mktemp -d)
    test_api_work_dir=$(mktemp -d)

    dotnet build "$app_root/src/VerticalSlice.Api/VerticalSlice.Api.csproj" --nologo -v quiet -c "$configuration" -o "$test_api_build_output" >&2

    # Run from an empty folder so the app doesn't load a developer's .env or write logs into the repo.
    (
        cd "$test_api_work_dir"
        ASPNETCORE_ENVIRONMENT="$environment" \
        ASPNETCORE_URLS="$test_api_base" \
        DevDatabase__Provider=inmemory \
        DevDatabase__Name=test-api \
        DevDatabase__SystemAdmin__Email="$test_api_admin_email" \
        DevDatabase__SystemAdmin__Password="$test_api_admin_password" \
        HASHIDS_SALT="$(openssl rand -hex 16)" \
        JwtSettings__Secret="$(openssl rand -hex 32)" \
        JwtSettings__Issuer=test-api \
        JwtSettings__Audience=test-api \
        JwtSettings__ExpiryMinutes=15 \
        RefreshTokenSettings__ExpiryDays=30 \
        exec dotnet "$test_api_build_output/VerticalSlice.Api.dll"
    ) > "$test_api_work_dir/app.log" 2>&1 &
    test_api_pid=$!

    for _ in $(seq 1 120); do
        curl -s -o /dev/null "$test_api_base/health" && return 0

        if ! kill -0 "$test_api_pid" 2>/dev/null; then
            echo "The API exited before it was ready:" >&2
            cat "$test_api_work_dir/app.log" >&2
            exit 1
        fi

        sleep 0.5
    done

    echo "The API didn't answer $test_api_base/health in time:" >&2
    cat "$test_api_work_dir/app.log" >&2
    exit 1
}
