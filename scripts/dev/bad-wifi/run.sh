#!/usr/bin/env bash
# run.sh [RUNS]: TCP against UDP for pen frames on links made worse on purpose, and prints the table.
#
# Needs Docker. Two containers on a network of their own; only inside them is anything about a network changed.
# It removes its containers, network and image. The base image and Docker's build cache stay.
# About 2 minutes for each run; 5 runs without an argument. See docs/reference/tcp-and-udp-for-the-pen.md.
set -euo pipefail

runs="${1:-5}"
if ! [[ "$runs" =~ ^[1-9][0-9]?$ ]]; then
  echo "RUNS must be a number from 1 to 99, not '$runs'." >&2
  exit 2
fi
name="umbrapen-bad-wifi-$$"
here="$(cd "$(dirname "$0")" && pwd)"
results="$(mktemp)"

clean() {
  docker rm -f "$name-pc" "$name-ipad" >/dev/null 2>&1 || true  # Usually gone already
  docker network rm "$name" >/dev/null || true
  docker image rm "$name" >/dev/null || true
  rm -f "$results"
}
trap clean EXIT

docker build -q -t "$name" "$here" >/dev/null
docker network create --internal "$name" >/dev/null
limits=(--rm --pull never --network "$name" --cap-drop ALL --cap-add NET_ADMIN --memory 256m)

docker version --format 'Docker {{.Server.Version}}'
docker run --rm --pull never --network none "$name" versions
for seed in $(seq 1 "$runs"); do
  for group in wires pictures; do
    docker run "${limits[@]}" --name "$name-pc" "$name" pc "$group" "$seed" >>"$results" &
    pc=$!
    docker run "${limits[@]}" --name "$name-ipad" "$name" ipad "$group" "$seed" "$name-pc"
    wait "$pc"
  done
done

docker run -i --rm --pull never --network none "$name" table /dev/stdin <"$results"
