#!/usr/bin/env bash
# run.sh: what the container of scripts/fuzz.sh runs. Its working folder is the only one it can write to.
#   run.sh fuzz TARGET SECONDS     fuzzes from the starting inputs, and judges the run
#   run.sh replay TARGET FILE      runs one input
#   run.sh reduce TARGET FILE      looks for a smaller input that also fails, for 60 seconds
# Exit code 0: fuzz found nothing and did test something, replay didn't fail, reduce made a smaller input.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
app="$here/app/Umbrapen.Fuzz"
way="$1" target="$2"

fail() {
  echo "FAILED  $target: $1"
  exit 1
}

# An input of 4096 bytes holds a few messages of the largest size. 10 seconds is hundreds of times what one takes.
driver() {
  "$here/libfuzzer-dotnet" --target_path="$app" --target_arg="$target" -max_len=4096 -timeout=10 "$@"
}

# The features of our code (edges, and roughly how often each ran) in the last line of this kind. "ft:" also counts the
# driver's own few places, which "cov:" gives.
features() {
  local cov ft
  read -r cov ft < <(sed -n "s/^#[0-9]*[[:space:]]*$1 .*cov: \([0-9]*\) ft: \([0-9]*\).*/\1 \2/p" log.txt | tail -n 1) \
    || return 0
  echo "$((ft - cov))"
}

fuzz() {
  local seconds="$1" first last before after code=0 runs
  mkdir corpus
  # Also runs every starting input once, so a finding in one of them stops here.
  before="$("$app" edges "$target" "$here/seeds/$target")" || fail "a starting input fails"
  [ "$before" -gt 0 ] || fail "nothing was instrumented"

  driver -max_total_time="$seconds" -print_final_stats=1 -artifact_prefix=./ corpus "$here/seeds/$target" \
    > log.txt 2>&1 || code=$?
  if [ "$code" -ne 0 ]; then
    tail -n 40 log.txt
    ls -l crash-* timeout-* oom-* 2>/dev/null || echo "(no input was saved)"
    fail "a finding, or the fuzzer broke (exit code $code)"
  fi

  runs="$(sed -n 's/^stat::number_of_executed_units: *//p' log.txt)"
  first="$(features INITED)" last="$(features DONE)"
  [ -n "$runs" ] && [ -n "$first" ] && [ -n "$last" ] || fail "the log has no figures"
  # The starting inputs are read again: the corpus holds only what was added to them.
  cp "$here/seeds/$target"/* corpus/
  after="$("$app" edges "$target" "$PWD/corpus")" || fail "an input fails when it runs again"
  echo "$target: $runs runs in $seconds s, edges $before to $after, features $first to $last"
  [ "$last" -gt "$first" ] || fail "the coverage didn't grow"
  echo "ok    $target"
}

case "$way" in
  fuzz) fuzz "$3" ;;
  replay) "$app" replay "$target" "$3" ;;
  reduce)
    # Always ends with an error code, because its result is an input that fails.
    driver -minimize_crash=1 -max_total_time=60 -artifact_prefix=./ "$3" > log.txt 2>&1 || true
    smallest="$(find . -name 'minimized-from-*' -printf '%s bytes: %f\n' | sort -n | head -n 1)" || true
    [ -n "$smallest" ] || fail "no smaller input was found"
    echo "$smallest"
    ;;
  *) echo "usage: run.sh fuzz|replay|reduce TARGET ..." >&2; exit 2 ;;
esac
