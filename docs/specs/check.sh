#!/usr/bin/env bash
# Checks every TLA+ model under docs/specs with TLC.
#
# A model is a <Module>.<Name>.cfg file beside <Module>.tla. A model named *.fails.cfg must break an invariant: it
# shows the bug the spec guards against. Every other model must pass. Needs Java 11 or later; downloads TLC once.
#
#   bash docs/specs/check.sh
set -euo pipefail

version="v1.7.4"
cache="${XDG_CACHE_HOME:-$HOME/.cache}/tlaplus/$version"
jar="$cache/tla2tools.jar"
if [ ! -f "$jar" ]; then
  mkdir -p "$cache"
  curl -fsSL -o "$jar" "https://github.com/tlaplus/tlaplus/releases/download/$version/tla2tools.jar"
fi

root="$(cd "$(dirname "$0")" && pwd)"
meta="$(mktemp -d)"
trap 'rm -rf "$meta"' EXIT

failed=0
while IFS= read -r cfg; do
  dir="$(dirname "$cfg")"
  name="$(basename "$cfg")"
  module="${name%%.*}"

  set +e
  output="$(cd "$dir" && java -XX:+UseParallelGC -cp "$jar" tlc2.TLC \
    -workers auto -metadir "$meta/$name" -config "$name" "$module.tla" 2>&1)"
  code=$?
  set -e

  # TLC exits 0 when every check passes, and 12 when an invariant is broken.
  if [[ "$name" == *.fails.cfg ]]; then
    if [ "$code" -eq 12 ]; then
      echo "ok    ${cfg#"$root/"} breaks an invariant, as expected"
    else
      echo "FAIL  ${cfg#"$root/"} was expected to break an invariant (TLC exit $code)"
      echo "$output" | tail -40
      failed=1
    fi
  else
    if [ "$code" -eq 0 ]; then
      echo "ok    ${cfg#"$root/"}"
    else
      echo "FAIL  ${cfg#"$root/"} (TLC exit $code)"
      echo "$output" | tail -60
      failed=1
    fi
  fi
done < <(find "$root" -name '*.cfg' | sort)

exit "$failed"
