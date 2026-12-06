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
# Env:   JOURNEYS_BASE_URL        API to test instead of starting one
#        JOURNEYS_ADMIN_EMAIL     with JOURNEYS_BASE_URL, a system admin's sign-in for "06 Permissions", which
#        JOURNEYS_ADMIN_PASSWORD  fails without one: dotnet run -- grant-system-admin <email> makes one
#        JOURNEYS_PORT            port to start the API on (default: 5918)

set -euo pipefail

app_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
repo_root=$(cd "$app_root/../.." && pwd)
collection="$repo_root/postman/collections/VerticalSlice Journeys"
environment="$repo_root/postman/environments/Local.environment.yaml"

if ! command -v postman > /dev/null; then
    echo "The Postman CLI isn't installed: https://learning.postman.com/docs/postman-cli/postman-cli-installation/" >&2
    exit 1
fi

source "$app_root/scripts/lib/test-api.sh"

if [ -n "${JOURNEYS_BASE_URL:-}" ]; then
    base=$JOURNEYS_BASE_URL
    admin_email=${JOURNEYS_ADMIN_EMAIL:-}
    admin_password=${JOURNEYS_ADMIN_PASSWORD:-}
else
    start_test_api "${JOURNEYS_PORT:-5918}" Debug Development
    base=$test_api_base
    admin_email=$test_api_admin_email
    admin_password=$test_api_admin_password
fi

echo "Running the journeys against $base" >&2

# --insecure: local HTTPS uses the ASP.NET development certificate.
postman collection run "$collection" \
    --environment "$environment" \
    --env-var "baseUrl=$base" \
    --env-var "adminEmail=$admin_email" \
    --env-var "adminPassword=$admin_password" \
    --insecure \
    "$@"
