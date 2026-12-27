#!/usr/bin/env bash
# fuzz.sh: the coverage-guided fuzzer for what reads messages from strangers (agent/tests/Fuzz/README.md), in a container.
#   fuzz.sh [--seconds N] [--release] [TARGET...]   every target for 60 seconds each, or those named
#   fuzz.sh [--release] --replay TARGET FILE        runs one saved input and shows what fails
#   fuzz.sh [--release] --reduce TARGET FILE        looks for a smaller input that also fails
# --release fuzzes the release build; without it the development build, which also has what a release leaves out.
# Fails when a target finds something, when nothing was instrumented and when the coverage doesn't grow. Not part of
# check.sh. Results are in .build/fuzz/. The network is used only while the image is built.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

all=(message envelope picture handshake pairing session)
usage() {
  echo "usage: fuzz.sh [--seconds N] [--release] [--replay|--reduce TARGET FILE | TARGET...]" >&2
  echo "targets: ${all[*]}, and without --release: tiles" >&2
  exit 2
}

seconds=60 configuration=Debug way=fuzz
while [ $# -gt 0 ]; do
  case "$1" in
    --seconds) [[ "${2:-}" =~ ^[1-9][0-9]{0,5}$ ]] || usage; seconds="$2"; shift 2 ;;
    --release) configuration=Release; shift ;;
    --replay | --reduce) way="${1#--}"; shift; break ;;
    -*) usage ;;
    *) break ;;
  esac
done
# Only the development build has the tiles.
targets=("${all[@]}")
if [ "$configuration" = Debug ]; then targets+=(tiles); fi
input=""
if [ "$way" != fuzz ]; then
  [ $# -eq 2 ] && [ -f "$2" ] || usage
  input="$2"
  set -- "$1"
fi
[ $# -gt 0 ] || set -- "${targets[@]}"
for target in "$@"; do
  [[ " ${targets[*]} " == *" $target "* ]] || usage
done
[ "$(id -u)" -ne 0 ] || { echo "Run it as an ordinary user: the container runs as you" >&2; exit 1; }

# By its id, so that a build in another worktree can't change which image runs.
if [ -L .build ] || [ -L .build/fuzz ]; then
  echo ".build is a link. Remove it" >&2
  exit 1
fi
out=".build/fuzz/$(date +%Y%m%d-%H%M%S)-$$"
mkdir -p "$out"
# Docker gets nothing but these: the repository's folder also holds local files that no image may have. An ignore file
# isn't enough: Docker still walks through the whole folder, and fails on the link that check.sh leaves in .build.
tar --create --exclude=bin --exclude=obj agent/.editorconfig agent/global.json agent/nuget.config agent/Directory.* \
  agent/src/Core agent/src/Session agent/tests/Fuzz agent/tests/Session.Tests/Rough/RoughAgent.cs \
  agent/tests/Session.Tests/Sessions/CountingKeyboard.cs agent/tests/Session.Tests/Sessions/TestClient.cs \
  docs/protocol/vectors |
  docker build --file agent/tests/Fuzz/Dockerfile --build-arg "CONFIGURATION=$configuration" --tag umbrapen-fuzz \
    --iidfile "$out/image.txt" -
image="$(cat "$out/image.txt")"

# The sources were copied into the build and none is mounted; the target's own folder is all that a run can write to.
# --init, because libFuzzer's signals need a parent that isn't process 1. .NET's memory stays under the container's, so
# that running out of it is an exception with a stack.
in_container() {
  local folder="$1" limit="$2"
  shift 2
  # Docker Desktop wants a Windows path, which only Git Bash's pwd can give.
  folder="$(pwd -W 2>/dev/null || pwd)/$folder"
  MSYS_NO_PATHCONV=1 docker run --rm --init --pull never --network none --read-only --tmpfs /tmp:size=64m \
    --memory 2g --memory-swap 2g --cpus 2 --pids-limit 128 --cap-drop ALL --security-opt no-new-privileges \
    --user "$(id -u):$(id -g)" -e HOME=/tmp -e DOTNET_EnableDiagnostics=0 -e DOTNET_GCHeapHardLimit=0x40000000 \
    -v "$folder:/out" -w /out --entrypoint timeout "$image" --kill-after=10 "$limit" bash /fuzz/run.sh "$@"
}

failed=0
for target in "$@"; do
  mkdir "$out/$target"
  if [ "$way" = fuzz ]; then
    in_container "$out/$target" "$((seconds + 300))" fuzz "$target" "$seconds" || failed=1
  else
    cp -- "$input" "$out/$target/input"
    in_container "$out/$target" 300 "$way" "$target" input || failed=1
  fi
done
echo "results: $out"
if [ "$failed" -ne 0 ]; then
  echo "fuzz: FAILED"
  exit 1
fi
case "$way" in
  fuzz) echo "fuzz: PASSED, which means: nothing found in $seconds seconds for each target" ;;
  replay) echo "fuzz: this input didn't fail. With the random keys of pairing and session, try it a few times" ;;
  reduce) echo "fuzz: a smaller input that still fails" ;;
esac
