#!/usr/bin/env bash
# day.sh: made-up days with the Windows program (agent/tests/Day.Tests), on a clock of their own.
#   day.sh [--minutes N]            days that nobody has seen before, for 5 minutes or N
#   day.sh --seed S [--steps N]     that day again, as a failure prints it
#   day.sh --seed S --only 3,8,21   only these steps of that day
# No check runs new days, so that a rare false alarm stops nobody: run this by hand after a change to the connection, the
# session, the stores or the window. When it finds something, first replay the short list of steps that it prints:
#   - a mistake in the program: write a test of what happened in agent/tests/App.Tests or Session.Tests, see it fail,
#     then mend the program. If no such test can show it, add the seed to the fixed days in DayTests.cs: it means the
#     same day only until a step changes.
#   - a mistake in the test: mend what it believes (Truth.cs) or lets the user do (Day.*.cs).
# It moves no pen, opens no window and no port, and keeps its files in a temporary folder of its own.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../../agent"

usage() {
  echo "usage: day.sh [--minutes N] | --seed S [--steps N | --only A,B,C]" >&2
  exit 2
}

seed="" steps="" only="" minutes=5
while [ $# -gt 0 ]; do
  case "$1" in
    --seed) [[ "${2:-}" =~ ^-?[0-9]{1,10}$ ]] || usage; seed="$2" ;;
    --steps) [[ "${2:-}" =~ ^[1-9][0-9]{0,5}$ ]] || usage; steps="$2" ;;
    --only) [[ "${2:-}" =~ ^[0-9]+(,[0-9]+)*$ ]] || usage; only="$2" ;;
    --minutes) [[ "${2:-}" =~ ^[1-9][0-9]{0,2}$ ]] || usage; minutes="$2" ;;
    *) usage ;;
  esac
  shift 2
done
[ -n "$seed" ] || [ -z "$steps$only" ] || usage

test="As_many_days_as_fit"
[ -z "$seed" ] || test="The_day_that_was_asked_for"
export UMBRAPEN_DAY_SEED="$seed" UMBRAPEN_DAY_STEPS="$steps" UMBRAPEN_DAY_ONLY="$only" UMBRAPEN_DAY_MINUTES="$minutes"
dotnet build tests/Day.Tests/Umbrapen.Day.Tests.csproj -v q
exec dotnet tests/Day.Tests/bin/Debug/net10.0-windows/Umbrapen.Day.Tests.dll \
  -method "*.$test" -explicit only -showLiveOutput
