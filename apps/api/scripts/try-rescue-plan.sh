#!/bin/bash
# Tries POST /api/v1/organizations/{organizationId}/rescue-plan over HTTP and says which rules hold.
#
# Starts the API with an in-memory database and throwaway settings, and stops it at the end. Every case signs up its
# own people, so none affects another. Needs curl and jq.
#
# Usage: try-rescue-plan.sh              every case
#        try-rescue-plan.sh 4 9          only those cases
#        try-rescue-plan.sh speed 1000   times a preview over that many overdue todos (default: 500)
# Env:   RESCUE_PORT   port to start the API on (default: 5921)

set -euo pipefail

app_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)

command -v jq > /dev/null || { echo "jq isn't installed: https://jqlang.org/download/" >&2; exit 1; }

source "$app_root/scripts/lib/test-api.sh"
start_test_api "${RESCUE_PORT:-5921}" Debug Development

api="$test_api_base/api/v1"
password="Correct-Horse-7"
passed=0
failed=0
people=0

# send <token> <method> <path> [body]: sets $status and $body. Waits out the sign-in rate limit.
send() {
    local token=$1 method=$2 path=$3 data=${4:-} answer
    local options=(-s -X "$method" -w $'\n%{http_code}' -H "Authorization: Bearer $token")

    [ -z "$data" ] || options+=(-H "Content-Type: application/json" -d "$data")

    while true; do
        answer=$(curl "${options[@]}" "$api$path")
        status=${answer##*$'\n'}
        body=${answer%$'\n'*}
        [ "$status" = 429 ] || return 0
        sleep 2
    done
}

# must <status> <what>: stops the script when setting a case up fails.
must() {
    [ "$status" = "$1" ] || { echo "Setup failed: $2 answered $status: $body" >&2; exit 1; }
}

field() { jq -r "$1" <<< "$body"; }

check() {
    if [ "$2" = "$3" ]; then
        passed=$((passed + 1)); echo "    ok    $1"
    else
        failed=$((failed + 1)); echo "    FAIL  $1: expected '$2', got '$3'"
    fi
}

ago() { jq -nr --argjson n "$1" '(now - $n * 86400) | strftime("%Y-%m-%d")'; }

# day <n>: the nth working day from today, 0 for the first.
day() {
    jq -nr --argjson n "$1" '[range(0; 100) | (now + . * 86400) | select(gmtime[6] != 0 and gmtime[6] != 6)][$n] | strftime("%Y-%m-%d")'
}

person() {
    people=$((people + 1))
    email="person-$people-$$@example.com"
    phone=$(printf '+1555%07d' $((1000000 + people * 2)))
    new_person=$(jq -nc --arg email "$email" --arg password "$password" --arg phone "$phone" \
        '{firstName: "Ada", lastName: "Lovelace", email: $email, password: $password, phoneNumber: $phone}')
}

sign_in() {
    send "" POST /auth/login "$(jq -nc --arg email "$email" --arg password "$password" '{email: $email, password: $password}')"
    must 200 "sign-in"
    token=$(field .accessToken)
}

# Sets $admin (a token) and $org.
new_admin() {
    person
    send "" POST /auth/register "$new_person"; must 201 "sign-up"
    sign_in; admin=$token
    send "$admin" GET /organizations; must 200 "the organizations"
    org=$(field '.data[0].id')
}

# Sets $member (a token) and $membership.
new_member() {
    person
    send "$admin" POST "/organizations/$org/members" "$(jq -nc --argjson user "$new_person" --arg email "work-$email" \
        --arg phone "$(printf '+1555%07d' $((1000001 + people * 2)))" '{organizationEmail: $email, organizationPhone: $phone, newUser: $user}')"
    must 201 "adding a member"
    membership=$(field .id)
    send "$admin" POST "/users/$(field .userId)/activate"; must 200 "activating a member"
    sign_in; member=$token
}

# todo <token> [due]: sets $todo.
todo() {
    send "$1" POST /todos '{"title":"Something to do"}'; must 201 "a new todo"
    todo=$(field .id)
    [ -z "${2:-}" ] || { send "$1" PUT "/todos/$todo/due-date" "{\"dueDate\":\"$2\"}"; must 200 "a due date"; }
}

due() { send "$1" GET "/todos/$2"; must 200 "reading a todo"; field .dueDate; }

# plan <token> <json>: sends the request; preview is false unless the JSON says otherwise.
plan() { send "$1" POST "/organizations/$org/rescue-plan" "$(jq -nc --argjson more "$2" '{preview: false} + $more')"; }

case_1() {
    echo "1. The oldest goes first, on the earliest day with room"
    new_admin
    todo "$admin" "$(ago 3)"; local newest=$todo
    todo "$admin" "$(ago 9)"; local oldest=$todo
    todo "$admin" "$(ago 5)"; local middle=$todo
    plan "$admin" '{"memberPerDay":1}'
    check "status" 200 "$status"
    check "moved" 3 "$(field .movedCount)"
    check "oldest" "$(day 0)" "$(due "$admin" "$oldest")"
    check "middle" "$(day 1)" "$(due "$admin" "$middle")"
    check "newest" "$(day 2)" "$(due "$admin" "$newest")"
}

case_2() {
    echo "2. Open todos already due take up room; completed ones don't"
    new_admin
    todo "$admin" "$(day 0)"
    todo "$admin" "$(day 1)"; send "$admin" POST "/todos/$todo/complete"; must 200 "completing"
    todo "$admin" "$(ago 2)"; local late=$todo
    plan "$admin" '{"memberPerDay":1}'
    check "late" "$(day 1)" "$(due "$admin" "$late")"
}

case_3() {
    echo "3. Weekends are skipped"
    new_admin
    local i last
    for i in 9 8 7 6 5 4 3; do todo "$admin" "$(ago "$i")"; last=$todo; done
    plan "$admin" '{"memberPerDay":1,"workingDays":7}'
    check "seventh todo" "$(day 6)" "$(due "$admin" "$last")"
    check "days" "$(for i in 0 1 2 3 4 5 6; do day "$i"; done | paste -sd, -)" "$(field '[.days[]?.date] | join(",")')"
}

case_4() {
    echo "4. Members take turns when the organization is short of room"
    new_admin; new_member
    todo "$admin" "$(ago 9)"; local a1=$todo
    todo "$admin" "$(ago 8)"; local a2=$todo
    todo "$member" "$(ago 3)"; local m1=$todo
    todo "$member" "$(ago 2)"; local m2=$todo
    plan "$admin" '{"organizationPerDay":1}'
    check "admin's first" "$(day 0)" "$(due "$admin" "$a1")"
    check "member's first" "$(day 1)" "$(due "$member" "$m1")"
    check "admin's second" "$(day 2)" "$(due "$admin" "$a2")"
    check "member's second" "$(day 3)" "$(due "$member" "$m2")"
}

case_5() {
    echo "5. A todo with no room keeps its date, and others still get theirs"
    new_admin; new_member
    todo "$admin" "$(ago 9)"
    todo "$admin" "$(ago 8)"; local stuck=$todo
    todo "$member" "$(day 0)"
    todo "$member" "$(ago 7)"; local stuck_too=$todo
    plan "$admin" '{"memberPerDay":1,"workingDays":1}'
    check "moved" 1 "$(field .movedCount)"
    check "no room" 2 "$(field .noRoomCount)"
    check "admin's second" "$(ago 8)" "$(due "$admin" "$stuck")"
    check "member's" "$(ago 7)" "$(due "$member" "$stuck_too")"
}

case_6() {
    echo "6. The limit leaves the rest waiting, and sending it again moves them"
    new_admin
    todo "$admin" "$(ago 9)"
    todo "$admin" "$(ago 8)"
    plan "$admin" '{"limit":1}'
    check "moved, waiting" "1, 1" "$(field '"\(.movedCount), \(.waitingCount)"')"
    plan "$admin" '{"limit":1}'
    check "moved, waiting again" "1, 0" "$(field '"\(.movedCount), \(.waitingCount)"')"
    plan "$admin" '{"limit":1}'
    check "nothing left" "0, 0" "$(field '"\(.movedCount), \(.waitingCount)"')"
}

case_7() {
    echo "7. A preview saves nothing, and its fingerprint saves that plan"
    new_admin
    todo "$admin" "$(ago 4)"
    plan "$admin" '{"preview":true}'
    local print; print=$(field .fingerprint)
    check "previewed" "true, 1" "$(field '"\(.preview), \(.movedCount)"')"
    check "has a fingerprint" yes "$([ -n "$print" ] && [ "$print" != null ] && echo yes || echo no)"
    check "date kept" "$(ago 4)" "$(due "$admin" "$todo")"
    plan "$admin" '{"preview":true}'
    check "same fingerprint again" "$print" "$(field .fingerprint)"
    plan "$admin" "{\"fingerprint\":\"$print\"}"
    check "saved" "200, $print" "$status, $(field .fingerprint)"
    check "date moved" "$(day 0)" "$(due "$admin" "$todo")"
}

case_8() {
    echo "8. An old fingerprint is a 409, and nothing is saved"
    new_admin
    todo "$admin" "$(ago 4)"; local first=$todo
    plan "$admin" '{"preview":true}'
    local print; print=$(field .fingerprint)
    todo "$admin" "$(ago 6)"
    plan "$admin" "{\"fingerprint\":\"$print\"}"
    check "answer" "409 organization.rescue_plan_outdated" "$status $(field .code)"
    check "date kept" "$(ago 4)" "$(due "$admin" "$first")"
}

case_9() {
    echo "9. Two at once never overfill a day"
    new_admin
    local i ids=()
    for i in 9 8 7 6; do todo "$admin" "$(ago "$i")"; ids+=("$todo"); done
    local request='{"preview":false,"memberPerDay":1}' first second out; out=$(mktemp -d)
    for i in 1 2; do
        curl -s -o /dev/null -w '%{http_code}' -X POST -H "Authorization: Bearer $admin" -H "Content-Type: application/json" \
            -d "$request" "$api/organizations/$org/rescue-plan" > "$out/$i" &
        eval "local job_$i=$!"
    done
    wait "$job_1" "$job_2"
    first=$(cat "$out/1"); second=$(cat "$out/2"); rm -rf "$out"
    local answers="$first $second"
    [ "$answers" != "200 409" ] && [ "$answers" != "409 200" ] || answers="200 200"
    check "both are a 200, or one is a 409" "200 200" "$answers"
    check "four different days" "$(for i in 0 1 2 3; do day "$i"; done | paste -sd, -)" \
        "$(for i in "${ids[@]}"; do due "$admin" "$i"; done | sort | paste -sd, -)"
}

case_10() {
    echo "10. Someone who left: their todo stays, and still takes up the organization's room"
    new_admin; new_member
    todo "$member" "$(ago 5)"; local left=$todo
    todo "$member" "$(day 0)"
    todo "$admin" "$(ago 4)"; local mine=$todo
    send "$admin" DELETE "/organizations/$org/members/$membership"; must 204 "removing a member"
    plan "$admin" '{"organizationPerDay":1}'
    check "moved" 1 "$(field .movedCount)"
    check "mine" "$(day 1)" "$(due "$admin" "$mine")"
    check "theirs" "$(ago 5)" "$(due "$admin" "$left")"
}

case_11() {
    echo "11. The answer adds up"
    new_admin
    todo "$admin" "$(day 0)"
    todo "$admin" "$(ago 5)"; todo "$admin" "$(ago 4)"; todo "$admin" "$(ago 3)"
    plan "$admin" '{"memberPerDay":2,"workingDays":2,"limit":2,"preview":true}'
    check "moved, waiting, no room" "2, 1, 0" "$(field '"\(.movedCount), \(.waitingCount), \(.noRoomCount)"')"
    check "days (moved/total)" "1/2 1/1" "$(field '[.days[]? | "\(.movedCount)/\(.totalCount)"] | join(" ")')"
    check "member (moved/left/last day)" "2/1/$(day 1)" "$(field '[.members[]? | "\(.movedCount)/\(.leftCount)/\(.lastDay)"] | join(" ")')"
}

case_12() {
    echo "12. Only admins, and only sensible numbers"
    new_admin; new_member
    local home=$org owner=$admin
    plan "$member" '{}';  check "a member" "403 request.forbidden" "$status $(field .code)"
    new_admin; org=$home
    plan "$admin" '{}';   check "a stranger" "404 organization.not_found" "$status $(field .code)"
    plan "" '{}';         check "signed out" 401 "$status"
    plan "$owner" '{"memberPerDay":0,"workingDays":61}'
    check "bad numbers" "400 memberPerDay,workingDays" "$status $(field '.errors // {} | keys | join(",")')"
}

speed() {
    local count=$1 i
    new_admin
    echo "Adding $count overdue todos..."
    for i in $(seq "$count"); do todo "$admin" "$(ago $((i % 300 + 1)))"; done
    echo "Previewing three times (the first one also warms up):"
    for i in 1 2 3; do
        curl -s -o /dev/null -w '    %{http_code} in %{time_total} s\n' -X POST -H "Authorization: Bearer $admin" -H "Content-Type: application/json" \
            -d '{"preview":true,"memberPerDay":50,"organizationPerDay":1000,"workingDays":60,"limit":500}' "$api/organizations/$org/rescue-plan"
    done
}

if [ "${1:-}" = speed ]; then
    speed "${2:-500}"
    exit 0
fi

[ $# -gt 0 ] || set -- 1 2 3 4 5 6 7 8 9 10 11 12
for number in "$@"; do "case_$number"; done

echo
echo "$passed passed, $failed failed"
[ "$failed" = 0 ]
