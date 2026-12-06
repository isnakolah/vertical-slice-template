#!/bin/bash
# Publishes an API's committed OpenAPI document (contracts/openapi/) to Postman and updates the collection generated
# from it. CI has already checked the document matches what the app serves (check-contracts.sh).
# The first run creates the spec and collection. Later runs find them by name and update them.
#
# Env: POSTMAN_API_KEY       required
#      POSTMAN_WORKSPACE_ID  required
#      POSTMAN_SPEC_NAME     spec and collection name (default: VerticalSlice API)
#      CONTRACT              which contracts/openapi/<name>.json to publish (default: api)

set -euo pipefail

: "${POSTMAN_API_KEY:?Set POSTMAN_API_KEY}"
: "${POSTMAN_WORKSPACE_ID:?Set POSTMAN_WORKSPACE_ID}"

api_url=https://api.getpostman.com
spec_name=${POSTMAN_SPEC_NAME:-VerticalSlice API}
spec_file=openapi.json
repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
contract="$repo_root/contracts/openapi/${CONTRACT:-api}.json"

temp_dir=$(mktemp -d)
trap 'rm -rf "$temp_dir"' EXIT

# The key goes through a config file so it stays off the command line.
config="$temp_dir/curl.config"
(umask 077; printf 'header = "X-Api-Key: %s"\n' "$POSTMAN_API_KEY" > "$config")

# Usage: api <method> <path> [curl options]. Prints the response body, or exits on an error status.
api() {
    local method=$1 path=$2 response status
    shift 2

    response="$temp_dir/response.json"
    status=$(curl -sS --config "$config" -X "$method" -H 'Content-Type: application/json' -o "$response" -w '%{http_code}' "$@" "$api_url$path")

    if [ "${status:0:1}" != "2" ]; then
        echo "Postman API: $method $path returned $status" >&2
        cat "$response" >&2
        echo >&2
        exit 1
    fi

    cat "$response"
}

# Waits for the task in the given response. Usage: wait_for_task <collections|specs> <element id> <response>
wait_for_task() {
    local element=$1 id=$2 task_id task status
    task_id=$(jq -r '.taskId // empty' <<<"$3")

    if [ -z "$task_id" ]; then
        echo "Postman API: expected a task, got: $3" >&2
        exit 1
    fi

    for _ in $(seq 1 60); do
        task=$(api GET "/$element/$id/tasks/$task_id")
        status=$(jq -r '.status' <<<"$task")

        case $status in
            completed) return ;;
            failed) echo "Postman task failed: $task" >&2; exit 1 ;;
        esac

        sleep 2
    done

    echo "Timed out waiting for Postman task $task_id" >&2
    exit 1
}

find_spec_id() {
    local cursor="" page

    while :; do
        # Bash turns off set -e inside $(...), and a failed lookup must not look like a missing spec.
        page=$(api GET "/specs?workspaceId=$POSTMAN_WORKSPACE_ID&limit=100${cursor:+&cursor=$cursor}") || exit 1

        jq -er --arg name "$spec_name" '[.specs[] | select(.name == $name)][0].id // empty' <<<"$page" && return

        cursor=$(jq -r '.meta.nextCursor // empty' <<<"$page")
        [ -n "$cursor" ] || return 0
    done
}

cp "$contract" "$temp_dir/$spec_file"

spec_id=$(find_spec_id)

if [ -z "$spec_id" ]; then
    spec_id=$(jq -n --arg name "$spec_name" --arg path "$spec_file" --rawfile content "$temp_dir/$spec_file" \
        '{ name: $name, type: "OPENAPI:3.0", files: [{ path: $path, content: $content }] }' \
        | api POST "/specs?workspaceId=$POSTMAN_WORKSPACE_ID" --data-binary @- \
        | jq -er '.id')
    echo "Created spec $spec_id" >&2
else
    jq -n --rawfile content "$temp_dir/$spec_file" '{ content: $content }' \
        | api PATCH "/specs/$spec_id/files/$spec_file" --data-binary @- > /dev/null
    echo "Updated spec $spec_id" >&2
fi

collection_id=$(api GET "/specs/$spec_id/generations/collection" | jq -r '.collections[0].id // empty')

if [ -z "$collection_id" ]; then
    response=$(jq -n --arg name "$spec_name" '{
            name: $name,
            options: {
                folderStrategy: "Tags",
                parametersResolution: "Example",
                alwaysInheritAuthentication: true
            }
        }' | api POST "/specs/$spec_id/generations/collection" --data-binary @-)

    wait_for_task specs "$spec_id" "$response"

    collection_id=$(api GET "/specs/$spec_id/generations/collection" | jq -er '.collections[0].id')

    # The collection only mirrors the spec, so an endpoint removed from the API leaves it too.
    jq -n '{ syncOptions: { syncExamples: true, deleteOrphanedRequests: true } }' \
        | api PATCH "/specs/$spec_id/collections/$collection_id/sync-options" --data-binary @- > /dev/null

    echo "Created collection $collection_id" >&2
else
    response=$(api PUT "/collections/$collection_id/synchronizations?specId=$spec_id")

    wait_for_task collections "$collection_id" "$response"

    echo "Synced collection $collection_id" >&2
fi
