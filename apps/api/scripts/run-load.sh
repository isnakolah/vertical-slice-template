#!/bin/bash
# Load tests: simulated user sessions (postman/collections/VerticalSlice Load) run by many virtual
# users at once, with postman performance run. Each virtual user (VU) signs up and signs in once,
# then repeats a Todo session as fast as the API answers.
#
# By default this builds the API in Release, starts it with an in-memory database, runs the profile
# against it, and stops it. In-memory numbers show how the API's own code scales; they say nothing
# about SQL Server. Set LOAD_BASE_URL to measure a deployed API instead: it writes data there.
#
# Usage: run-load.sh [profile] [postman performance run options]
#   run-load.sh                   load: ramps from 2 to 20 VUs, then holds, over 3 minutes
#   run-load.sh smoke             2 VUs for 1 minute: checks the wiring before a bigger run
#   run-load.sh spike             from 2 to 30 VUs and back, for sudden surges
#   run-load.sh load --peak-vu 40 options after the profile override it
# Env:   LOAD_BASE_URL       API to test instead of starting one
#        LOAD_PORT           port to start the API on (default: 5919)
#        LOAD_P95_MS         fail when the 95th percentile response time is over this (default: 500)
#        LOAD_MAX_ERROR_RATE fail when more than this percentage of requests fail (default: 1)
#
# Every VU comes from this machine's IP, and sign-up and sign-in are rate limited to 20 requests
# per 10 seconds per IP. The profiles add VUs slowly enough to stay under that. One that adds them
# faster measures the rate limiter: expect 429s from the sign-in requests.

set -euo pipefail

app_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
repo_root=$(cd "$app_root/../.." && pwd)
collection="$repo_root/postman/collections/VerticalSlice Load"

if ! command -v postman > /dev/null; then
    echo "The Postman CLI isn't installed: https://learning.postman.com/docs/postman-cli/postman-cli-installation/" >&2
    exit 1
fi

profile=load
if [ $# -gt 0 ] && [[ $1 != -* ]]; then
    profile=$1
    shift
fi

case "$profile" in
    smoke) profile_options=(--load-profile fixed --peak-vu 2 --duration 1) ;;
    # 18 VUs join over 45 seconds: under 1 sign-up or sign-in a second.
    load)  profile_options=(--load-profile ramp-up --base-vu 2 --peak-vu 20 --duration 3 --load-segments 45s,45s) ;;
    # 28 VUs join over 40 seconds: about 1.4 a second.
    spike) profile_options=(--load-profile spike --base-vu 2 --peak-vu 30 --duration 3 --load-segments 1m,40s,40s) ;;
    *) echo "Unknown profile '$profile'. Use smoke, load or spike." >&2; exit 1 ;;
esac

source "$app_root/scripts/lib/test-api.sh"

if [ -n "${LOAD_BASE_URL:-}" ]; then
    base=$LOAD_BASE_URL
else
    # Release, and Production for its quieter logging: Development logs every request at Debug.
    start_test_api "${LOAD_PORT:-5919}" Release Production
    base=$test_api_base
fi

# The live dashboard needs a terminal. Elsewhere, such as CI, print one JSON object per line.
output=auto
[ -t 1 ] || output=ndjson

echo "Running the '$profile' profile against $base" >&2

# Variables can't come from an environment file on a local performance run, so baseUrl is
# written into a copy of the collection.
run_dir=$(mktemp -d)
trap 'rm -rf "$run_dir"; stop_test_api' EXIT
cp -R "$collection" "$run_dir/"
sed -i.bak "s#value: 'http://127.0.0.1:5919'#value: '$base'#" "$run_dir/VerticalSlice Load/.resources/definition.yaml"
rm "$run_dir/VerticalSlice Load/.resources/definition.yaml.bak"

postman performance run "$run_dir/VerticalSlice Load" \
    "${profile_options[@]}" \
    --pass-if "less_than(p95, ${LOAD_P95_MS:-500})" \
    --pass-if "less_than(error_rate, ${LOAD_MAX_ERROR_RATE:-1})" \
    --insecure \
    --output "$output" \
    "$@"
