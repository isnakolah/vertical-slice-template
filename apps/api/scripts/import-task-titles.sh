#!/bin/bash
# Rebuilds the to-do titles the seed command gives its todos, in src/VerticalSlice.Api/Common/Seeding/Data, from
# Microsoft's MS-LaTTE dataset (https://github.com/microsoft/MS-LaTTE): 10,101 to-do titles people wrote in a to-do
# app, with names and numbers already replaced by random ones. Its licenses (MIT, and CDLA-Permissive-2.0 for the
# data) are copied beside the titles, as both ask.
#
# Each title is kept once. Left out: titles that are mostly someone's name ("call srikumar", "email anele"), titles
# the dataset's number masking left odd ("0 cucumbers", "essay #0"), and titles of fewer than 4 characters.
#
# Usage: import-task-titles.sh   (needs curl and jq)

set -euo pipefail

# Pinned, so running it again gives the same file.
commit=78a8e8728e7ecc8173e69ab37ae0512f1cb8fa4a
source_url="https://raw.githubusercontent.com/microsoft/MS-LaTTE/$commit"

app_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
data_dir="$app_root/src/VerticalSlice.Api/Common/Seeding/Data"
download_dir=$(mktemp -d)
trap 'rm -rf "$download_dir"' EXIT

curl -fsSL -o "$download_dir/MS-LaTTE.json" "$source_url/MS-LaTTE.json"
curl -fsSL -o "$download_dir/LICENSE" "$source_url/LICENSE"
curl -fsSL -o "$download_dir/CDLA-Permissive-2.0.md" "$source_url/CDLA-Permissive-2.0.md"

mkdir -p "$data_dir"

# A verb that's mostly followed by a person's first name, then one word: that word is usually the name.
name_verbs='call|call back|text|txt|email|e-mail|respond to|reply to|contact|see|meet|meet with|ask|tell|message|msg|ping|visit|thank|follow up with|talk to|lunch with|dinner with|coffee with|facetime|invite|remind|pay|wish|help|hug|pick up'

jq -r '.[].TaskTitle' "$download_dir/MS-LaTTE.json" \
    | tr -d '\r' \
    | tr -s ' \t' ' ' \
    | sed -E 's/^ +| +$//g' \
    | grep -viE "^($name_verbs) [a-z]+\$" \
    | grep -vE '(^|[^0-9])0+([^0-9]|$)' \
    | awk 'length($0) >= 4' \
    | LC_ALL=C sort -u \
    > "$data_dir/task-titles.txt"

sed 's/^    //' "$download_dir/LICENSE" > "$data_dir/MS-LaTTE-LICENSE.txt"
cp "$download_dir/CDLA-Permissive-2.0.md" "$data_dir/MS-LaTTE-CDLA-Permissive-2.0.md"

echo "Wrote $(wc -l < "$data_dir/task-titles.txt" | tr -d ' ') titles to $data_dir/task-titles.txt" >&2
