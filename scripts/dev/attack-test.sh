#!/usr/bin/env bash
# attack-test.sh: part A of the attack test (docs/own-network-check.md), between throwaway containers on this PC.
#   attack-test.sh                 the whole round on a release, about 17 minutes
#   attack-test.sh --short         short floods, over 6 minutes. For trying things out, NEVER A RESULT
#   attack-test.sh --breaks        takes one protection at a time out of a copy, and shows which row notices
#   attack-test.sh --break NAME    one of them
#   attack-test.sh --no-floods     only what comes without the floods, about 2 minutes. NEVER A RESULT either
#   --only-mirror                  only the rows about the PC's pictures. NEVER A RESULT. With any of the above
#   --development                  attacks a development build with its page. With any of the above
#   --keep                         leaves the three networks there, and uses them again the next time
#
# Needs Docker, the .NET SDK and the image below, which it never downloads. Nothing on this PC is changed: the networks
# have no way out, no port is published and no folder is mounted. The containers end by themselves, also when this script
# is killed. Results are in .build/attack/. Not part of check.sh, which only builds the program and tests its judge.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

usage() {
  sed -n '2,10s/^# \{0,1\}//p' "scripts/dev/attack-test.sh" >&2
  exit 2
}

# The SDK image that scripts/fuzz.sh uses (DEPENDENCIES.md).
image="mcr.microsoft.com/dotnet/sdk@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60"
length=long keep=no build=release rows=all every_break=no breaks=()
kinds=(outside-stay outside-reset stranger-missing stranger-pen own-one own-several)
mirror_kinds=(mirror-outside mirror-one mirror-messages mirror-several mirror-long)
# Those of agent/tests/Attack/Break.cs. A name becomes a folder's, so no other is taken.
all_breaks=(let-outside-in no-reset no-limit-per-address refuse-slowly close-after-an-error silent-may-stay
  no-look-needed stop-does-nothing wait-has-no-end)
# What only the rows about /mirror can notice.
mirror_breaks=(mirror-any-address mirror-taken-stays mirror-no-key mirror-no-look mirror-has-no-end mirror-goes-on)
is_break() {
  local one
  for one in "${all_breaks[@]}" "${mirror_breaks[@]}"; do [ "$one" != "$1" ] || return 0; done
  return 1
}
while [ $# -gt 0 ]; do
  case "$1" in
    --short) length=short; shift ;;
    --breaks) every_break=yes; shift ;;
    --break) { [ $# -ge 2 ] && is_break "$2"; } || usage; breaks+=("$2"); shift 2 ;;
    --development) build=development; shift ;;
    --keep) keep=yes; shift ;;
    --no-floods) length=short kinds=() mirror_kinds=(); shift ;;
    --only-mirror) rows=mirror; shift ;;
    *) usage ;;
  esac
done
[ "$rows" = all ] || kinds=() all_breaks=()
kinds+=("${mirror_kinds[@]}")
[ "$every_break" = no ] || breaks=("${all_breaks[@]}" "${mirror_breaks[@]}")
if [ -L .build ] || [ -L .build/attack ]; then
  echo ".build is a link. Remove it" >&2
  exit 1
fi
docker image inspect "$image" --format ok >/dev/null || { echo "The image isn't here. Run scripts/fuzz.sh once" >&2; exit 1; }

id="$(od -An -N4 -tx4 /dev/urandom | tr -d ' ')"
[[ "$id" =~ ^[0-9a-f]{8}$ ]] || { echo "No random name" >&2; exit 1; }
name="umbrapen-attack-$id" networks="umbrapen-attack-$id"
[ "$keep" = no ] || networks="umbrapen-attack-kept"
out=".build/attack/$(date +%Y%m%d-%H%M%S)-$id"
mkdir -p "$out"
declare -A subnets=([home]=198.18.1.0/24 [outside]=198.18.2.0/24 [second]=198.18.3.0/24)
roles=(pc router ipad stranger stranger2 stranger3 outside second)

# --- the networks and containers

# In a container of this round, by its role. Git Bash must not make Windows paths of the arguments.
inside() {
  local role="$1"
  shift
  MSYS_NO_PATHCONV=1 docker exec "$name-$role" "$@"
}

# Docker, for the clean-up: a call that hangs ends after 20 s, with 124 or 137.
soon() {
  MSYS_NO_PATHCONV=1 timeout --kill-after=2 20 docker "$@"
}
hung() {
  [ "$1" -eq 124 ] || [ "$1" -eq 137 ]
}

# Also in a file, because whoever read the output may be gone.
say() {
  echo "clean-up: $*" >>"$out/clean-up.txt"
  echo "clean-up: $*"
}

# Which of this round's eight containers are there, running or not. Fails when Docker doesn't answer, so that no answer
# is never taken for "none".
containers_left() {
  local all role
  all="$(soon ps --all --format '{{.Names}}')" || return 1
  for role in "${roles[@]}"; do
    if grep -qxF "$name-$role" <<<"$all"; then echo "$name-$role"; fi
  done
}

# Their main process waits for this file, and --rm takes them away when it ends.
end_containers() {
  local role container code left="" give_up
  for role in "${roles[@]}"; do
    code=0
    soon exec "$name-$role" touch /tmp/end >/dev/null 2>&1 || code=$? # Not there: nothing to end
    ! hung "$code" || break
  done
  give_up=$((SECONDS + 20))
  while [ "$SECONDS" -lt "$give_up" ]; do
    if left="$(containers_left)"; then
      [ -n "$left" ] || return 0
    else
      left="unknown, because Docker doesn't answer"
    fi
    sleep 0.25
  done
  if [ "$keep" = yes ]; then
    say "still there, and --keep removes nothing: $left"
    return 1
  fi
  # One that Docker made but couldn't start never ends by itself. Eight exact names, each with this run's random part.
  for role in "${roles[@]}"; do
    container="$name-$role"
    [[ "$container" =~ ^umbrapen-attack-[0-9a-f]{8}-(pc|router|ipad|stranger[23]?|outside|second)$ ]] || continue
    grep -qxF "$container" <<<"$left" || [[ "$left" == unknown* ]] || continue
    code=0
    soon rm --force "$container" >/dev/null 2>&1 || code=$?
    [ "$code" -ne 0 ] || say "container $container didn't end, removed"
    ! hung "$code" || break
  done
  if left="$(containers_left)" && [ -z "$left" ]; then return 0; fi
  return 1 # say_what_is_left says which
}

remove_networks() {
  local which network found code
  for which in "${!subnets[@]}"; do
    network="$name-$which"
    # Only what this very run made: its random name, and the label that it gave.
    [[ "$network" =~ ^umbrapen-attack-[0-9a-f]{8}-(home|outside|second)$ ]] || continue
    code=0
    found="$(soon network ls -q --filter "name=^$network\$" --filter "label=umbrapen-attack=$id")" || code=$?
    ! hung "$code" || break
    [ "$code" -eq 0 ] && [ -n "$found" ] && [ "$(wc -l <<<"$found")" -eq 1 ] || continue
    soon network rm "$network" >/dev/null || code=$?
    [ "$code" -ne 0 ] || say "network $network removed"
    ! hung "$code" || break
  done
}

# Looks again instead of trusting what was done.
say_what_is_left() {
  local containers all which left=""
  if ! containers="$(containers_left)" || ! all="$(soon network ls --format '{{.Name}}')"; then
    say "UNKNOWN what is left, because Docker doesn't answer. Look for names with $name" >&2
    return 1
  fi
  [ -n "$containers" ] || say "none of this run's containers is left"
  for which in "${!subnets[@]}"; do
    if grep -qxF "$networks-$which" <<<"$all"; then left+=" $networks-$which"; fi
  done
  left="${containers//$'\n'/ }$left"
  if [ -z "$left" ]; then
    say "LEFT IN DOCKER: nothing"
  elif [ "$keep" = yes ] && [ -z "$containers" ]; then
    say "LEFT IN DOCKER, as --keep wants:$left"
    say "to remove them:  docker network rm$left"
  else
    say "LEFT IN DOCKER: $left" >&2
    return 1
  fi
}

clean() {
  local code=$?
  # Nothing may leave half of it: no second Ctrl+C, no reader of the output that is gone, no command that fails.
  trap '' HUP INT TERM PIPE
  set +e
  trap - EXIT
  [ "$code" -lt 128 ] || say "interrupted, so there is no result"
  end_containers
  [ "$keep" = yes ] || remove_networks
  if [ "$code" -ge 128 ]; then
    # Docker finishes a run or a network that Ctrl+C cut off, and only then can anybody see it.
    sleep 2
    end_containers
    [ "$keep" = yes ] || remove_networks
  fi
  say_what_is_left || [ "$code" -ne 0 ] || code=1
  exit "$code"
}
stop() {
  trap '' HUP INT TERM PIPE
  exit 130
}
trap clean EXIT
trap stop HUP INT TERM PIPE

# Names every network that already has addresses of the test, because Docker's own message doesn't.
nothing_in_the_way() {
  local ids all line network clear=0
  ids="$(docker network ls --quiet)" || return 1
  # shellcheck disable=SC2086 # One word for each network
  all="$(docker network inspect $ids --format '{{.Name}} {{range .IPAM.Config}}{{.Subnet}} {{end}}')" || return 1
  while IFS= read -r line; do
    network="${line%% *}"
    [[ "$line" =~ \ 198\.1[89]\. ]] || continue
    if [ "$keep" = yes ] && [[ "$network" =~ ^umbrapen-attack-kept-(home|outside|second)$ ]]; then continue; fi
    clear=1
    echo "The network $network has addresses of this test, so nothing was started." >&2
    if [[ "$network" =~ ^umbrapen-attack-(kept|[0-9a-f]{8})-(home|outside|second)$ ]]; then
      echo "Is no other attack test running? Then remove it with:  docker network rm $network" >&2
    else
      echo "It isn't this test's. Whoever made it can remove it with:  docker network rm $network" >&2
    fi
  done <<<"$all"
  return "$clear"
}

# macvlan and not Docker's usual bridge: that one filters what goes between networks, also what our router passes on.
# Without a parent adapter such a network should lead nowhere; the program looks before it sends (TestNetwork.cs).
make_networks() {
  local which network
  nothing_in_the_way || return 1
  for which in "${!subnets[@]}"; do
    network="$networks-$which"
    if [ "$keep" = no ] || ! docker network inspect "$network" >/dev/null 2>&1; then
      docker network create --driver macvlan --internal --subnet "${subnets[$which]}" \
        --label "umbrapen-attack=$id" "$network" >/dev/null
    fi
    local seen
    seen="$(docker network inspect "$network" \
      --format '{{.Driver}} {{.Internal}} {{(index .IPAM.Config 0).Subnet}} {{len .Containers}} {{len .Options}}')"
    if [ "$seen" != "macvlan true ${subnets[$which]} 0 0" ]; then
      echo "The network $network isn't as it should be: $seen" >&2
      return 1
    fi
  done
}

# start ROLE CPU_PERCENT MEMORY OPTION...: a container that waits. Short periods, so that a container at its limit
# stands still for a few milliseconds and not for 50. All together: 5 CPUs and 5 GB.
start() {
  local role="$1" cpu="$2" memory="$3"
  shift 3
  MSYS_NO_PATHCONV=1 docker run --detach --rm --init --pull never --name "$name-$role" --read-only \
    --tmpfs /tmp:size=16m,mode=1777 --tmpfs /app:size=64m,mode=1777,exec --user 1654 --cap-drop ALL \
    --security-opt no-new-privileges --memory "$memory" --memory-swap "$memory" --pids-limit 128 \
    --cpu-period 10000 --cpu-quota "$((cpu * 100))" --ulimit nofile=1024:1024 \
    --sysctl net.ipv6.conf.all.disable_ipv6=1 --sysctl net.ipv6.conf.default.disable_ipv6=1 \
    -e HOME=/tmp -e DOTNET_EnableDiagnostics=0 "$@" --entrypoint timeout "$image" \
    --kill-after=5 1200 bash -c 'until [ -e /tmp/end ]; do sleep 0.5; done' >/dev/null
}

start_all() {
  local app="$1" role
  local home="name=$networks-home" outside="name=$networks-outside" second="name=$networks-second"
  # NET_ADMIN only where a route is set, by one call as root. The router needs only Linux' own forwarding.
  start pc 150 1536m --cap-add NET_ADMIN --network "$home,ip=198.18.1.10" --network "$second,ip=198.18.3.10" &&
    start router 25 512m --sysctl net.ipv4.ip_forward=1 --network "$home,ip=198.18.1.2" \
      --network "$outside,ip=198.18.2.2" &&
    start ipad 50 512m --network "$home,ip=198.18.1.20" &&
    start stranger 75 512m --network "$home,ip=198.18.1.40" &&
    start stranger2 50 512m --network "$home,ip=198.18.1.41" &&
    start stranger3 50 512m --network "$home,ip=198.18.1.42" &&
    start outside 75 512m --cap-add NET_ADMIN --network "$outside,ip=198.18.2.30" &&
    start second 25 512m --cap-add NET_ADMIN --network "$second,ip=198.18.3.50" || return 1
  for role in "${roles[@]}"; do
    MSYS_NO_PATHCONV=1 docker exec -i "$name-$role" tar -x -C /app <"$app" || return 1
  done
  for role in pc outside second; do
    MSYS_NO_PATHCONV=1 docker exec --user 0 "$name-$role" dotnet /app/Umbrapen.Attack.dll route "$role" || return 1
  done
}

# --- one round

# step FILE ROLE ARGUMENT...: what the program says in that container. A step that fails leaves no note, and its row is
# then "not tested".
step() {
  local file="$steps/$1" role="$2"
  shift 2
  inside "$role" dotnet /app/Umbrapen.Attack.dll "$@" >"$file.jsonl" 2>"$file.err" ||
    echo "  $role $1 ${2:-}: $(grep -m1 -E 'Exception|Error|run' "$file.err" | cut -c1-200)"
}

wait_for() {
  local file="$1" what="$2"
  for _ in $(seq 1 100); do
    ! grep -qs "$what" "$file" || return 0
    sleep 0.1
  done
  echo "  no '$what' in $file"
  return 1
}

# Whether the PC's process still runs: 1 or 0. The command that started it ends with it.
pc_runs() {
  if jobs -rp | grep -qx "$pc_run"; then echo 1; else echo 0; fi
}

# Around each flood. The click on "Connect iPad" gives the port another 10 minutes, as its user would.
before_flood() {
  local kind="$1"
  before="$(pc_runs)"
  step "click.$kind" pc ask click "click.$kind"
  step "discard.$kind" pc ask frames discard
  step "discard-peaks.$kind" pc ask peaks discard
  step "pc.$kind.before" pc ask status "pc.$kind.before"
}

after_flood() {
  local kind="$1"
  step "peaks.$kind" pc ask peaks "peaks.$kind"
  step "frames.$kind" pc ask frames "frames.$kind"
  step "open.$kind" ipad as ipad pen "open.$kind"
  step "pc.$kind.after" pc ask status "pc.$kind.after"
  # From here and not from the PC, which can't tell that it is gone.
  echo "{\"What\":\"pc.$kind.process\",\"Numbers\":{\"before\":$before,\"after\":$(pc_runs)}}" \
    >"$steps/pc.$kind.process.jsonl"
}

one_flood() {
  local kind="$1" draw=64 flood=76 join=7 drawing before
  [ "$length" = long ] || { draw=10 flood=19 join=3; }
  before_flood "$kind"
  step "draw.$kind" ipad as ipad draw "draw.$kind" "$draw" &
  drawing=$!
  sleep 3
  step "flood.$kind" "${kind%%-*}" flood "$kind" "$flood" &
  local flooding=$!
  wait "$drawing"
  step "join.$kind" ipad as ipad join "join.$kind" "$join"
  wait "$flooding"
  after_flood "$kind"
}

# A flood that wants every place and gives none back. It goes on after the iPad has drawn, while new iPads come, and
# they go on coming after its end. From several addresses it then leaves what it has open and says nothing more.
hold_flood() {
  local kind="$1" draw=26 flood=36 back=20 stay=0 before pids=() senders=(stranger) sender
  [ "$length" = long ] || { draw=10 flood=13 back=13; }
  [ "$kind" != own-several ] || { senders=(stranger stranger2 stranger3) stay=15 back=$((back + 8)); }
  before_flood "$kind"
  step "draw.$kind" ipad as ipad draw "draw.$kind" "$draw" &
  local drawing=$!
  sleep 3
  for sender in "${senders[@]}"; do
    step "hold.$kind.$sender" "$sender" hold "$kind" "$sender" "$flood" "$stay" &
    pids+=($!)
  done
  wait "$drawing"
  step "back.$kind" ipad as ipad back "back.$kind" "$back"
  wait "${pids[@]}"
  after_flood "$kind"
}

# --- the rows about /mirror, on ports of their own

# An iPad that draws and gets made-up pictures, and what the PC saw of it. It loses its connections once it has drawn.
mirror_show() {
  local kind="$1" draw="$2"
  step "discard.$kind" pc ask frames "discard.$kind"
  step "show.$kind" pc ask show "$kind"
  step "draw.$kind" ipad as ipad mirror-show "$kind" "$draw"
}

mirror_flood() {
  local kind="$1" draw=26 flood=36 stay=0 before pids=() sender
  [ "$kind" != mirror-one ] || { draw=64 flood=76; }
  [ "$length" = long ] || { draw=10 flood=16; }
  # Each try that the PC refuses costs the iPad 10 s, and it has to lose its connections twice in the flood.
  [ "$kind" != mirror-several ] || flood=$((draw + 34))
  before_flood "$kind"
  mirror_show "$kind" "$draw" &
  local showing=$!
  sleep 3
  case "$kind" in
    mirror-outside) step "flood.$kind" outside flood "$kind" "$flood" & pids+=($!) ;;
    mirror-one) step "flood.$kind" stranger flood "$kind" "$flood" & pids+=($!) ;;
    mirror-messages) step "flood.$kind" stranger messages "$kind" "$flood" & pids+=($!) ;;
    *)
      stay=15
      for sender in stranger stranger2 stranger3; do
        step "hold.$kind.$sender" "$sender" hold "$kind" "$sender" "$flood" "$stay" &
        pids+=($!)
      done
      ;;
  esac
  wait "$showing"
  wait "${pids[@]}"
  after_flood "$kind"
}

# The iPad loses its pictures while two addresses want every WebSocket for longer than the minute after which the PC
# gives up. Two are enough, because each may have 4 of the 8 WebSockets and the iPad's pen has one (spec-v0 §6). Right
# after the flood somebody on the PC says yes again. As long in a short round, because the minute is.
mirror_long() {
  local kind=mirror-long flood=105 before pids=() sender
  before_flood "$kind"
  step "show.$kind" pc ask show "$kind"
  step "draw.$kind" ipad as ipad mirror-long "$kind" 134 &
  pids+=($!)
  sleep 3
  for sender in stranger stranger2; do
    step "hold.$kind.$sender" "$sender" hold "$kind" "$sender" "$flood" 15 &
    pids+=($!)
  done
  sleep "$((flood + 1))"
  step "again.$kind" pc ask show-until-seen "$kind"
  wait "${pids[@]}"
  step "pc.$kind.yes" pc ask yes "pc.$kind.yes"
  after_flood "$kind"
}

# An altered iPad that takes offer after offer once somebody has said yes.
mirror_returns() {
  local kind=mirror-returns seconds=60 before
  [ "$length" = long ] || seconds=10
  before_flood "$kind"
  step "show.$kind" pc ask show "$kind"
  step "returns.$kind" ipad as ipad mirror-returns "$kind" "$seconds"
  after_flood "$kind"
}

# mirror_cycles SCRIPT ROLE=WHO...: these ask for /mirror until the iPad has gone through all cycles of the script. WHO is
# stranger, other (another paired iPad) or removed.
mirror_cycles() {
  local script="$1" asking=() one
  shift
  step "script.$script" pc ask script "$script"
  for one in "$@"; do
    step "tries.$script.${one#*=}" "${one%=*}" as "${one%=*}" "mirror-${one#*=}" "tries.$script.${one#*=}" 115 &
    asking+=($!)
  done
  step "cycles.$script" ipad as ipad mirror-cycles "$script"
  sleep 1
  for one in "$@"; do inside "${one%=*}" touch "/tmp/over.$script"; done
  wait "${asking[@]}"
  step "pc.$script" pc ask states "$script"
}

# Others behind the iPad's own address, who have no key.
mirror_own() {
  step script.own pc ask script mirror-own
  step own.mirror-own stranger3 as stranger3 mirror-own own.mirror-own
  step pc.mirror-own pc ask states mirror-own
}

mirror_slow() {
  step slow-mirror pc ask slow-mirror now
  step mirror-slow stranger2 as stranger2 mirror-slow mirror-slow 40 &
  local slow=$!
  sleep 5
  step slow-mirror-look pc ask slow-mirror-look now
  wait "$slow"
  step pc.mirror-slow.held pc ask held pc.mirror-slow.held
}

mirror_timed() {
  step start-mirror-timed pc ask start-mirror-timed now
  step hold.mirror-timed stranger2 hold mirror-timed stranger2 62 0 &
  local holding=$!
  step mirror-timed stranger as stranger mirror-left mirror-timed 110
  step pc.mirror-timed pc ask mirror-timed pc.mirror-timed
  wait "$holding"
}

mirror_beside() {
  local all=()
  mirror_cycles mirror-path stranger=stranger stranger2=other stranger3=removed &
  all+=($!)
  mirror_own &
  all+=($!)
  mirror_slow &
  all+=($!)
  mirror_timed &
  all+=($!)
  wait "${all[@]}"
}

# "Stop" and "Pause" for the pictures, while a stranger wants every place. Only one: two of them have all 8 WebSockets.
mirror_attacked() {
  step click.mirror-attacked pc ask click click.mirror-attacked
  step hold.mirror-attacked.stranger2 stranger2 hold mirror-attacked stranger2 12 0 &
  local holding=$!
  mirror_cycles mirror-attacked stranger3=stranger
  wait "$holding"
}

# "Stop waiting" while somebody holds places, and "Connect iPad" again to see that the way there still works.
stop_waiting() {
  step click.closing pc ask click click.closing
  step hold.closing stranger hold closing stranger 13 0 &
  local holding=$!
  step watch.closing ipad as ipad watch watch.closing 13 &
  local watching=$!
  sleep 5
  step pc.closing.stop pc ask stop pc.closing.stop
  sleep 3
  step pc.closing.left pc ask status pc.closing.left
  step pc.closing.click pc ask click pc.closing.click
  wait "$holding" "$watching"
}

# Two rows that take half a minute each, on ports of their own beside everything else.
rows_beside() {
  step hold.timed stranger2 hold timed stranger2 42 0 &
  local holding=$!
  step watch.timed stranger3 as stranger3 watch watch.timed 42 &
  local watching=$!
  # From two addresses, because each may have only 4 WebSockets.
  step slow.new stranger3 as stranger3 slow-new slow.new 28 &
  local slow=($!)
  step slow.early stranger as stranger slow-early slow.early 28 &
  slow+=($!)
  step start-timed pc ask start-timed now
  sleep 7
  step slow-look pc ask slow-look now
  wait "${slow[@]}"
  step pc.held pc ask held pc.held
  wait "$holding" "$watching"
  step pc.timed pc ask timed pc.timed
}

controls() {
  step control.pen ipad as ipad pen control.pen
  step control.build ipad as ipad build control.build
  step control.outside outside control
  local code
  code="$(inside pc dotnet /app/Umbrapen.Attack.dll ask code pairing)"
  # Made up for this round. Word by word on purpose: the key's id and the secret.
  # shellcheck disable=SC2086
  step control.pairing ipad as ipad pair control.pairing $code
  # The code took the place of the first click, and only the iPad that it paired is still expected.
  step click.small pc ask click click.small
}

small_rows() {
  # None of these takes long or gets in, so they may run together. The count is compared for all of them.
  step pc.small.before pc ask status pc.small.before
  step small.outside outside small outside &
  local first=$!
  step small.second second small second &
  local second=$!
  step small.self pc self
  wait "$first" "$second"
  step pc.small.after pc ask status pc.small.after

  step pc.crowd.before pc ask status pc.crowd.before
  step ipad.places ipad as ipad places ipad.places 6 &
  local places=$!
  sleep 1.5
  step outside.crowd outside crowd
  wait "$places"
  step pc.crowd.after pc ask status pc.crowd.after

  # Shorter than the 10 s after which the PC closes a connection that says nothing. Its note says until when it held all.
  step stranger.crowd stranger occupy 9 &
  local crowd=$!
  sleep 2
  step join.crowd ipad as ipad join join.crowd 3
  wait "$crowd"

  step relay router relay 15 &
  local relay=$!
  wait_for "$steps/relay.jsonl" ready || true
  step pc.hidden.before pc ask status pc.hidden.before
  step hidden outside hidden
  step pc.hidden.after pc ask status pc.hidden.after
  wait "$relay"
}

# Alone: without files the PC's process takes no connection on any port, the ones for /mirror among them.
no_files_left() {
  step pc.no-files.before pc ask status pc.no-files.before
  step knock ipad as ipad knock knock 5 &
  local knock=$!
  sleep 1
  step no-files pc ask no-files now
  wait "$knock"
  step join.no-files ipad as ipad join join.no-files 1
  step pc.no-files.after pc ask status pc.no-files.after
}

# round APP BROKEN FLOOD...: everything from new containers to the judge's answer.
round() {
  local folder="$1" broken="$2" kind started=$SECONDS
  shift 2
  steps="$folder/steps"
  mkdir "$steps"
  start_all "$folder/app.tar" || { echo "The containers didn't start: not tested" >&2; return 1; }
  inside pc dotnet /app/Umbrapen.Attack.dll pc >"$folder/pc.txt" 2>&1 &
  pc_run=$!
  for _ in $(seq 1 100); do
    ! inside pc test -S /tmp/pc.sock || break
    sleep 0.1
  done
  step pc.start pc ask status pc.start
  controls
  local beside=()
  if [ "$rows" = all ]; then
    rows_beside &
    beside+=($!)
  fi
  mirror_beside &
  beside+=($!)
  [ "$rows" != all ] || small_rows
  wait "${beside[@]}"
  [ "$rows" != all ] || no_files_left
  floods "$@"
  step pc.end pc ask status pc.end
  mirror_attacked &
  local attacked=$!
  [ "$rows" != all ] || stop_waiting
  wait "$attacked"
  step pc.mirror-end pc ask status pc.mirror-end
  end_containers || true # The clean-up at the end says what is left, and the notes are there
  cat "$steps"/*.jsonl >"$folder/notes.jsonl"
  echo "round: $((SECONDS - started)) s"
  echo "tested: $tested"
  dotnet "$out/plain/app/Umbrapen.Attack.dll" judge "$folder/notes.jsonl" "$length" "$broken" "$build" "$rows" |
    tee "$folder/judge.txt"
}

# Each after a while without one, for whichever port it goes against.
floods() {
  local kind has_quiet=no has_mirror_quiet=no
  for kind in "$@"; do
    if [[ "$kind" == mirror-* ]]; then
      if [ "$has_mirror_quiet" = no ]; then
        has_mirror_quiet=yes
        mirror_show mirror-quiet 10
        step frames.mirror-quiet pc ask frames frames.mirror-quiet
        mirror_returns
      fi
      case "$kind" in
        mirror-long) mirror_long ;;
        *) mirror_flood "$kind" ;;
      esac
      continue
    fi
    if [ "$has_quiet" = no ]; then
      has_quiet=yes
      step discard.quiet pc ask frames discard
      step draw.quiet ipad as ipad draw draw.quiet 10
      step frames.quiet pc ask frames frames.quiet
    fi
    case "$kind" in
      own-*) hold_flood "$kind" ;;
      *) one_flood "$kind" ;;
    esac
  done
}

# copy_and_build FOLDER BREAK: the product and the program in a folder of their own.
copy_and_build() {
  local folder="$1" broken="$2"
  mkdir "$folder"
  tar --create --exclude=bin --exclude=obj agent/.editorconfig agent/global.json agent/nuget.config agent/Directory.* \
    agent/src/App agent/src/Platform agent/src/Core agent/src/Session agent/src/Network agent/tests/Attack agent/tests/Fuzz \
    agent/tests/Session.Tests/Sessions/TestClient.cs | tar --extract --directory "$folder"
  # The one difference from the code that ships: without it no handshake works on Linux. The file says why.
  cp "$folder/agent/tests/Fuzz/LinuxOnly/HKDF.cs" "$folder/agent/src/Session/Noise/"
  [ "$broken" = nothing ] || dotnet "$out/plain/app/Umbrapen.Attack.dll" break "$broken" "$folder/agent"
  local options=(-c Release)
  # With the compiler's optimizations too, or its figures would say nothing.
  [ "$build" = release ] || options=(-c Debug -p:Optimize=true)
  (cd "$folder/agent" && dotnet build tests/Attack/Umbrapen.Attack.csproj "${options[@]}" -m:2 -nodeReuse:false \
    -p:RestoreLockedMode=true -p:NuGetAudit=false -v quiet -nologo -o ../app) || { echo "The copy doesn't build" >&2; return 1; }
  (cd "$folder/app" && tar --create --file ../app.tar --exclude='runtimes/win*' --exclude='runtimes/osx*' \
    --exclude='*.pdb' -- *)
}

# The copies are made from the files as they are now, committed or not.
tested="commit $(git rev-parse --short HEAD)"
changes="$(git status --porcelain -- agent)"
if [ -z "$changes" ]; then
  tested+=", agent/ as committed"
else
  tested+=", agent/ WITH CHANGES in $(wc -l <<<"$changes") files or folders"
fi
tested+=", a $build build"
printf '%s\n' "$tested" "$changes" >"$out/tested.txt"
echo "this run: $name, $tested"

make_networks
copy_and_build "$out/plain" nothing
failed=0
if [ "${#breaks[@]}" -eq 0 ]; then
  round "$out/plain" nothing "${kinds[@]}" || failed=1
else
  # Always short. The floods run only for the break that they have to notice.
  length=short
  for broken in "${breaks[@]}"; do
    copy_and_build "$out/$broken" "$broken"
    [[ "$broken" == mirror-* ]] && rows=mirror || rows=all
    case "$broken" in
      refuse-slowly) floods=(outside-stay outside-reset) ;;
      no-limit-per-address) floods=(own-one) ;;
      silent-may-stay) floods=(own-several) ;;
      *) floods=() ;;
    esac
    round "$out/$broken" "$broken" "${floods[@]}" || failed=1
  done
fi
echo "details: $out"
exit "$failed"
