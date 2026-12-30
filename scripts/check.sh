#!/usr/bin/env bash
# The one check command, for people, agents and CI (harness plan, item 1).
#   public  needs no secrets: script tests, source headers, protocol vectors and icons. CI's `tests` job runs this.
#   agent   the Windows agent only: locked restore, format, build, tests, then a release: what it holds, and the tests
#           of Core, Session, Network and App again, on its code. CI's `agent` job runs this.
#   package the self-contained release for x64 PCs, which brings its own .NET: built, searched, packed as an .msix with a
#           made-up identity, and that searched too. Nothing is signed, installed or uploaded. By hand, before a
#           release: fast, full and CI leave it out because of its time and its downloads.
#   package store   the same with the real identity, from a file that git ignores (agent/packaging/release/README.md).
#           Only for a clean worktree whose full check passed.
#   web     the Safari prototype page only: frozen install without install scripts, type check, tests, build.
#           CI's `web` job runs this.
#   site    the website umbrapen.com only: the same steps as web, and whether what publishes it can be
#           installed. CI's `web` job runs this too.
#   swift   the Swift core only: which file imports the crypto library, then format, build and tests in a container
#           without a network. Another one fetches the pinned packages first, when they changed. Then the core against
#           the agent, whose tests are built for it (locked restore). Not in CI yet.
#   fast    public, agent, web and site, plus the installed hooks, personal information and signing material (needs the
#           private list).
#   full    fast and swift, plus gitleaks over the staged changes and the full history. Records the pass for the staged
#           tree. Only that record is a passed full check, not the exit code: when Docker doesn't answer, swift is
#           skipped and nothing is recorded, but the code is 0, for PCs without Docker. The last line says so.
# Every step runs even after a failure; the last line is the verdict. The seconds after a step's name are its own time.
#
# A full check runs two sides at once: what is built and tested on this PC (agent, web, site), and beside it the script
# tests and then Swift in its container. Never more than two: the PC once froze under parallel test runs. The first
# side's output is shown as it comes, the second one's as a block after it. What needs both sides comes after them.
# So run one full check at a time on one PC, through a gate for heavy commands if there is one.
# After an outright kill of this script (kill -9), wait for the step still under way, or stop it, before starting again.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

stage="${1:-}"
case "$stage" in
  public | agent | package | web | site | swift | fast | full) ;;
  *) echo "usage: check.sh public|agent|package [store]|web|site|swift|fast|full" >&2; exit 2 ;;
esac
# A misspelt word must not quietly make the other kind of package.
package_kind=test
if [ "$stage" = package ] && [ "$#" -gt 1 ]; then
  if [ "$#" -ne 2 ] || [ "$2" != store ]; then echo "usage: check.sh package [store]" >&2; exit 2; fi
  package_kind=store
fi

# On Windows `python3` can be the Store's stub, which isn't Python. Not even tried: it can hang for good.
py=python3
case "$(command -v python3)" in
  */WindowsApps/*) py=python ;;
  *) "$py" -c '' >/dev/null 2>&1 || py=python ;;
esac

scratch="$(mktemp -d)"
mkdir "$scratch/containers"
file_list="$scratch/files"
core_command="$scratch/core-command"
step_now="$scratch/step" # The step under way, for a side that ends in the middle of one.
core_client="" # The container of the core's test program, while it may exist.
sides=()       # The process groups of the sides that may still run.
record=""      # Where a full check records its pass.
verdict_given=0
packing=0      # While a package is there that no guard has passed.

remove_record() {
  if [ -n "$record" ]; then rm -f "$record"; fi
}

# Also after Ctrl+C or a kill, but for one that no program can catch. It stops only what this run started: the sides,
# whose groups hold the programs that they started, and the containers that this run noted.
clean_up() {
  local code=$? side note
  trap '' INT TERM HUP
  for side in ${sides[@]+"${sides[@]}"}; do kill -TERM -- "-$side" 2>/dev/null || true; done
  for side in ${sides[@]+"${sides[@]}"}; do wait "$side" 2>/dev/null || true; done
  if [ -n "$core_client" ]; then docker rm --force "$core_client" >/dev/null 2>&1 || true; fi
  for note in "$scratch"/containers/*; do
    if [ -e "$note" ]; then timeout 30 docker rm --force "${note##*/}" >/dev/null 2>&1 || true; fi
  done
  if [ "$packing" -eq 1 ] && ! rm -rf agent/artifacts/package; then
    echo "delete agent/artifacts/package by hand: it holds a package that no guard has passed"
  fi
  # A folder that can't be removed changes neither the exit code nor the last line.
  rm -rf "$scratch" 2>/dev/null || true
  if [ "$verdict_given" -eq 0 ]; then
    remove_record || true
    echo "check $stage: FAILED (it ended early)"
  fi
  exit "$code"
}
trap clean_up EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP

# The last line of every run. clean_up says it when the script ends without one.
verdict() {
  echo "check $stage: $1"
  verdict_given=1
}

failed=0
step() {
  local name="$1" start=$SECONDS
  shift
  # A side whose main script was killed outright starts nothing more.
  kill -0 "$$" 2>/dev/null || exit 1
  printf '%s\n' "$name" > "$step_now"
  if "$@"; then
    echo "ok    $name ($((SECONDS - start)) s)"
    last_failed=0
  else
    echo "FAIL  $name ($((SECONDS - start)) s)"
    printf '%s\n' "$name" >> "$scratch/failed"
    last_failed=1
    failed=1
  fi
}

# start_side NAME FUNCTION: runs the function beside this script, as a process group of its own so that clean_up can stop
# all of it. It hands back what the steps after it need to know, in a last line that only a side that got to its end writes.
start_side() {
  set -m
  (
    set +m
    file_list="$scratch/$1.files"
    step_now="$scratch/$1.step"
    "$2"
    echo "ended failed=$failed agent_built=$agent_built swift_built=$swift_built swift_skipped=$swift_skipped" \
      > "$scratch/$1.end"
  ) < /dev/null &
  sides+=("$!")
  set +m
}

# end_side NAME PROCESS: waits for a side and takes over what it found. A side that was killed, never started or ended
# anywhere but at its end is a failure, whatever it printed.
end_side() {
  local code=0 end=""
  wait "$2" || code=$?
  if [ -f "$scratch/$1.end" ]; then end="$(< "$scratch/$1.end")"; fi
  if [ "$code" -ne 0 ] ||
    ! [[ $end =~ ^ended\ failed=([01])\ agent_built=([01])\ swift_built=([01])\ swift_skipped=([01])$ ]]; then
    side_problems+=("the $1 side ended early (code $code), in: $(cat "$scratch/$1.step" 2>/dev/null || echo "no step")")
    failed=1
    # What it had started may still run.
    kill -TERM -- "-$2" 2>/dev/null || true
    return
  fi
  if [ "${BASH_REMATCH[1]}" -eq 1 ]; then failed=1; fi
  if [ "${BASH_REMATCH[2]}" -eq 1 ]; then agent_built=1; fi
  if [ "${BASH_REMATCH[3]}" -eq 1 ]; then swift_built=1; fi
  if [ "${BASH_REMATCH[4]}" -eq 1 ]; then swift_skipped=1; fi
}
side_problems=()

# guard SCRIPT [PATH...]: runs a guard on tracked and new files, so a file is checked before it is staged.
# No files at all means a wrong path, not a pass.
guard() {
  local script="$1"
  shift
  git ls-files -z --cached --others --exclude-standard --deduplicate -- "$@" > "$file_list" || return 1
  if [ ! -s "$file_list" ]; then
    echo "$script: no files to check"
    return 1
  fi
  xargs -0 "$py" "scripts/guards/$script" < "$file_list"
}

# From agent/, where global.json pins the SDK and picks the test runner.
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
agent_dotnet() { (cd agent && dotnet "$@"); }

# A locked restore fails on a changed lock file but quietly writes a missing one, which would unpin everything.
agent_lock_files() {
  local projects project lock ok=0
  projects="$(git ls-files --cached --others --exclude-standard -- 'agent/*.csproj')" || return 1
  if [ -z "$projects" ]; then
    echo "no projects found under agent/"
    return 1
  fi
  while IFS= read -r project; do
    lock="${project%/*}/packages.lock.json"
    if [ ! -f "$lock" ] || ! git ls-files --error-unmatch -- "$lock" >/dev/null 2>&1; then
      echo "$project: no tracked packages.lock.json beside it. Run dotnet restore in agent/ and stage the file"
      ok=1
    fi
  done <<< "$projects"
  return "$ok"
}

# Stops after a failed lock file check or restore: a package that failed its hash check must not run build code.
# And before anything if a test names the calls that read the screen: it would capture this PC's.
agent_restore() {
  step "agent: one open port" guard check_ports.py agent/src
  step "agent: no screen capture in tests" guard check_capture.py agent/tests
  if [ "$last_failed" -eq 0 ]; then step "agent: lock files" agent_lock_files; fi
  if [ "$last_failed" -eq 0 ]; then
    step "agent: locked restore" agent_dotnet restore Umbrapen.slnx --locked-mode
  fi
}

agent_built=0
agent_steps() {
  agent_restore
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  agent: every other step"
    return
  fi
  step "agent: format" agent_dotnet format Umbrapen.slnx --no-restore --verify-no-changes
  # At most 4 build processes, none left running: the PC once froze under parallel builds.
  step "agent: build" agent_dotnet build Umbrapen.slnx --no-restore -m:4 -nodeReuse:false
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  agent: tests (they would run the previous build)"
    return
  fi
  agent_built=1
  step "agent: tests" agent_dotnet test --solution Umbrapen.slnx --no-build
  # A release is built and searched: it may offer mirroring only with the question, the sign and the rest of it (ADR 0016).
  step "agent: release build" agent_dotnet build src/App/Umbrapen.App.csproj -c Release --no-restore -m:4 -nodeReuse:false
  if [ "$last_failed" -eq 0 ]; then
    step "agent: what a release holds" "$py" scripts/guards/check_release.py
  fi
  release_tests
}

# What people get is tested as they get it, not only as DEBUG builds it: the same tests, against what `#if DEBUG` leaves in
# a release. They run the test programs, never Umbrapen itself. Each has a number of tests that must run at least, a little
# below today's: tests that moved behind `#if DEBUG` would vanish from here unseen. Raise it with the tests, and lower it
# only for tests that were removed on purpose.
release_tests() {
  local name project least
  for name in Core Session Network App; do
    case "$name" in Core) least=940 ;; Session) least=950 ;; Network) least=550 ;; App) least=970 ;; esac
    project="tests/$name.Tests/Umbrapen.$name.Tests.csproj"
    step "agent: a release's tests built, $name" agent_dotnet build "$project" -c Release --no-restore -m:4 -nodeReuse:false
    if [ "$last_failed" -eq 0 ]; then
      step "agent: a release's tests, $name" agent_dotnet test --project "$project" -c Release --no-build \
        --minimum-expected-tests "$least"
    fi
  done
}

# A locked restore writes a missing lock file, as above. NuGet's list doesn't name the packs of .NET itself, so they
# have one of their own.
package_lock_files() {
  local lock ok=0
  for lock in agent/src/App/packages.win-x64.lock.json agent/src/App/runtime-packs.lock.json; do
    if [ ! -f "$lock" ] || ! git ls-files --error-unmatch -- "$lock" >/dev/null 2>&1; then
      echo "no tracked $lock. agent/AGENTS.md says how to make it"
      ok=1
    fi
  done
  return "$ok"
}

# The self-contained release (agent/src/App/SelfContained.props). It builds in agent/artifacts/ and leaves the daily
# build alone.
package_steps() {
  local app=src/App/Umbrapen.App.csproj own=-p:SelfContainedRelease=true
  local published=agent/artifacts/publish/Umbrapen.App/release_win-x64
  local assets=agent/artifacts/obj/Umbrapen.App/project.assets.json
  local msix="agent/artifacts/package/Umbrapen-$package_kind.msix" unchecked=agent/artifacts/package/unchecked.msix
  # First of all, so that no older package is left for somebody to upload after a failure.
  # Nor an older list of what the guards read. It lies outside the release's folder, or it would be a file too many there.
  local list=agent/artifacts/release-list.json
  # The one DLL with the attack test's switch (rule F6 of docs/own-network-check.md), in a folder of its own. Only the
  # package's guard reads it, as its control.
  local attack=src/Platform/Umbrapen.Platform.csproj switch=-p:UmbrapenAttackTest=true
  local control=agent/artifacts/attack-test/bin/Umbrapen.Platform/release/Umbrapen.Platform.dll
  step "package: no older package" rm -rf agent/artifacts/package "$list"
  # Asked again on the finished package. Here it only saves a long build.
  if [ "$last_failed" -eq 0 ] && [ "$package_kind" = store ]; then
    step "package: the full check of this tree" "$py" scripts/guards/check_package.py --tree
  fi
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  package: every other step"
    return
  fi
  agent_restore
  if [ "$last_failed" -eq 0 ]; then step "package: lock files" package_lock_files; fi
  # Before any build, because a package can bring code that runs in one.
  if [ "$last_failed" -eq 0 ]; then
    step "package: locked restore" agent_dotnet restore "$app" "$own" --locked-mode
  fi
  # An older one would be a control of other sources.
  if [ "$last_failed" -eq 0 ]; then step "package: no older attack test" rm -rf agent/artifacts/attack-test; fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: locked restore, the attack test" agent_dotnet restore "$attack" "$switch" --locked-mode
  fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: the runtime packs are the pinned ones" "$py" scripts/guards/check_self_contained.py --packs \
      "$assets"
  fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: Debug build, the control" agent_dotnet build "$app" --no-restore -m:4 -nodeReuse:false
  fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: the attack test's switch, the control" \
      agent_dotnet build "$attack" "$switch" -c Release --no-restore -m:4 -nodeReuse:false
  fi
  # Publishing never deletes, so files of an older build would stay.
  if [ "$last_failed" -eq 0 ]; then step "package: empty folder" rm -rf agent/artifacts/publish; fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: self-contained build" \
      agent_dotnet publish "$app" -c Release "$own" --no-restore -m:4 -nodeReuse:false
  fi
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  package: every other step"
    return
  fi
  step "package: what a release holds" "$py" scripts/guards/check_release.py \
    agent/src/App/bin/Debug/net10.0-windows "$published" --list "$list"
  step "package: what a clean PC needs" "$py" scripts/guards/check_self_contained.py "$published" "$assets" \
    --list "$list"
  # Any failure so far, not only the last step's.
  if [ "$failed" -ne 0 ]; then
    echo "skip  package: the .msix"
    return
  fi
  # From here on clean_up deletes the folder, whatever ends the script. It holds a package that nobody checked, and while it
  # is made a manifest with the identity too. After a kill -9, its name still says that it is unchecked.
  packing=1
  step "package: the .msix" "$py" agent/packaging/release/make_package.py "$published" "$unchecked" "--$package_kind"
  if [ "$last_failed" -eq 0 ]; then
    step "package: what the .msix holds" "$py" scripts/guards/check_package.py "$unchecked" "$list" "$control" \
      "--$package_kind"
  fi
  if [ "$last_failed" -eq 0 ]; then step "package: its final name" mv "$unchecked" "$msix"; fi
  if [ "$last_failed" -eq 0 ]; then packing=0; fi
}

# pnpm_in FOLDER ARGUMENT...: from the folder itself, whose package.json pins pnpm.
pnpm_in() { (cd "$1" && shift && pnpm "$@"); }

# Without a tracked lockfile there is nothing to freeze the install to.
pnpm_lock_file() {
  local lock="$1/pnpm-lock.yaml"
  if [ ! -f "$lock" ] || ! git ls-files --error-unmatch -- "$lock" >/dev/null 2>&1; then
    echo "no tracked $lock. Run pnpm install in $1/ and stage the file"
    return 1
  fi
}

pnpm_install() {
  step "$1: lock file" pnpm_lock_file "$1"
  if [ "$last_failed" -eq 0 ]; then
    step "$1: frozen install" pnpm_in "$1" install --frozen-lockfile --ignore-scripts
  fi
}

# pnpm_steps FOLDER, for web and site. Stops after a failed lock file check or install, as the agent's steps do.
pnpm_steps() {
  pnpm_install "$1"
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  $1: type check, tests and build"
    return
  fi
  step "$1: type check" pnpm_in "$1" run typecheck
  step "$1: tests" pnpm_in "$1" run test
  step "$1: build" pnpm_in "$1" run build
}

# The official image, tag 6.3.3-noble (DEPENDENCIES.md). The digest covers amd64 and arm64.
swift_image="swift@sha256:d537278870c89bf370127584b7953f11885b9255b64970e681f7473a7cebfbc6"

# Through a link, the containers would write to a folder outside the repository.
swift_build_folder() {
  if [ -L .build ]; then
    echo ".build is a link. Remove it"
    return 1
  fi
  mkdir -p .build
}

swift_lock_file() {
  if [ ! -f Package.resolved ] || ! git ls-files --error-unmatch -- Package.resolved >/dev/null 2>&1; then
    echo "no tracked Package.resolved. swift/AGENTS.md says how to make it"
    return 1
  fi
}

# Docker Desktop wants a Windows path, which only Git Bash's pwd can give.
swift_folder() { pwd -W 2>/dev/null || pwd; }

# 128 random bits for a container's name, so that the clean-up can only find this run's: Git Bash and WSL can share one
# Docker, and their shells can have the same number. Docker's filter finds parts of a name, so never an empty or short one.
random_name() {
  local chance
  chance="$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n')" || return 1
  [ "${#chance}" -eq 32 ] || return 1
  printf '%s-%s\n' "$1" "$chance"
}

# run_container ARGUMENT...: `docker run --rm` with a name that is noted while it may exist. A container goes on when the
# docker command that started it is killed, so clean_up removes what is noted. MSYS_NO_PATHCONV: Git Bash would turn a
# path in the container, such as /src, into a Windows path.
run_container() {
  local name code=0
  name="$(random_name umbrapen-check)" || return 1
  : > "$scratch/containers/$name" || return 1
  MSYS_NO_PATHCONV=1 docker run --rm --name "$name" "$@" || code=$?
  rm -f "$scratch/containers/$name"
  return "$code"
}

# What runs inside: git alone. A tag can be moved, so its commit must be the pinned one.
# shellcheck disable=SC2016 # the container's shell expands it
swift_clone_pinned='while [ $# -gt 0 ]; do
  git clone -q --bare --depth 1 --branch "$2" -- "$1"
  if [ "$(git --git-dir "${1##*/}" rev-parse "$2^{commit}")" != "$3" ]; then
    echo "$1: tag $2 isn'\''t the pinned commit"
    exit 1
  fi
  shift 3
done'

# The one Swift step with a network, and only when the pins changed or .build/ is new. It clones the pinned packages and
# runs neither Swift nor anything from this repository or the packages: SwiftPM runs their manifests, which are
# programs, later and without a network. The container gets one empty folder and no other file.
swift_fetch_packages() {
  local pins pinned=()
  # Named after the pins, so other pins are fetched again.
  swift_packages=".build/packages/$(git hash-object Package.resolved)" || return 1
  if [ ! -L .build/packages ] && [ -d "$swift_packages" ]; then return 0; fi
  pins="$("$py" scripts/guards/swift_pins.py Package.resolved)" || return 1
  read -r -d '' -a pinned <<< "$pins" || true
  # First, because code in the closed container could have left a link here. And SwiftPM's own clones of the old pins,
  # in which it doesn't find the new commits.
  rm -rf .build/packages .build/repositories .build/checkouts .build/workspace-state.json || return 1
  mkdir -p .build/packages/new || return 1
  run_container --pull never --network bridge --memory 1g --memory-swap 1g --cpus 2 \
    --cap-drop ALL --security-opt no-new-privileges --user "$(id -u):$(id -g)" -e HOME=/tmp -e GIT_TERMINAL_PROMPT=0 \
    -v "$(swift_folder)/.build/packages/new:/packages" -w /packages \
    "$swift_image" sh -euc "$swift_clone_pinned" sh "${pinned[@]}" || return 1
  mv .build/packages/new "$swift_packages"
}

# Runs swift with only the files it needs, never .git, whose hooks run on this PC. It can write to .build/ alone, which
# git ignores and nothing outside the container runs; but not to the fetched packages in it, which later runs trust.
swift_in_container() {
  local folder
  folder="$(swift_folder)"
  # As this user, who owns .build/.
  # GIT_CONFIG: SwiftPM asks git for the packages' addresses, and git takes the fetched copies. Docker Desktop shows them
  # as another user's, which git refuses unless told otherwise.
  run_container --pull never --network none --memory 4g --memory-swap 4g --cpus 4 \
    --cap-drop ALL --security-opt no-new-privileges --user "$(id -u):$(id -g)" -e HOME=/tmp \
    -e GIT_CONFIG_COUNT=2 -e "GIT_CONFIG_KEY_0=url./src/$swift_packages/.insteadOf" \
    -e GIT_CONFIG_VALUE_0=https://github.com/apple/ -e GIT_CONFIG_KEY_1=safe.directory -e 'GIT_CONFIG_VALUE_1=*' \
    -v "$folder/Package.swift:/src/Package.swift:ro" -v "$folder/Package.resolved:/src/Package.resolved:ro" \
    -v "$folder/swift:/src/swift:ro" \
    -v "$folder/docs/protocol/vectors:/src/docs/protocol/vectors:ro" \
    -v "$folder/docs/reference/connection-states.md:/src/docs/reference/connection-states.md:ro" \
    -e UMBRAPEN_WALKS -v "$folder/.build:/src/.build" \
    -v "$folder/.build/packages:/src/.build/packages:ro" \
    -w /src "$swift_image" swift "$@"
}

swift_image_present() {
  docker image inspect "$swift_image" >/dev/null 2>&1 || docker pull -q "$swift_image"
}

# Docker can hang while it starts, so it gets a few seconds to answer.
docker_runs() { timeout 15 docker version --format '{{.Server.Version}}' >/dev/null 2>&1; }

swift_skipped=0
swift_built=0
swift_steps() {
  if ! docker_runs; then
    echo "skip  swift: every step (Docker didn't answer)"
    swift_skipped=1
    return
  fi
  step "swift: lock file" swift_lock_file
  if [ "$last_failed" -eq 0 ]; then step "swift: build folder" swift_build_folder; fi
  if [ "$last_failed" -eq 0 ]; then step "swift: image" swift_image_present; fi
  if [ "$last_failed" -eq 0 ]; then step "swift: packages" swift_fetch_packages; fi
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  swift: format, build and tests"
    return
  fi
  step "swift: format" swift_in_container format lint --strict --recursive --configuration swift/.swift-format \
    Package.swift swift
  # Exactly the versions of Package.resolved, or a failure when it doesn't fit Package.swift.
  step "swift: build" swift_in_container build --build-tests --force-resolved-versions
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  swift: tests (they would run the previous build)"
    return
  fi
  swift_built=1
  step "swift: tests" swift_in_container test --skip-build --quiet --force-resolved-versions
}

# The container of the Swift test program, one argument to a line. The C# test starts it and is its whole network: it
# carries what the program writes to the agent's listener on the loopback address. The program can change nothing, sees
# the build output alone, and ends by itself after a while, also when nobody is left to stop it.
core_client_command() {
  printf '%s\n' docker run --rm --interactive --name "$core_client" --pull never --network none --read-only \
    --memory 256m --memory-swap 256m --cpus 1 --pids-limit 64 --cap-drop ALL --security-opt no-new-privileges \
    --user "$(id -u):$(id -g)" -v "$(swift_folder)/.build:/build:ro" \
    "$swift_image" timeout --signal=KILL 180 /build/debug/CoreClient
}

# The argument is the kind of build of the agent: Debug or Release. Both have the same tests, and each must run them all:
# raise the number with the tests, and lower it only for tests that were removed on purpose.
core_tests() {
  local said left ran least=19 code=0
  core_client="$(random_name umbrapen-core-client)" || return 1
  core_client_command > "$core_command" || return 1
  # Without `dotnet test`, whose child processes would outlive the time limit.
  said="$(UMBRAPEN_CORE_CLIENT="$core_command" agent_in_time exec \
    "tests/Network.Tests/bin/$1/net10.0/Umbrapen.Network.Tests.dll" \
    -explicit only -class Umbrapen.Network.Tests.SwiftCore.SwiftCoreTests -noLogo)" || code=1
  printf '%s\n' "$said"
  # Without a test of that name it says "Total: 0" and exits with 0.
  ran=0
  # The total also counts those that were skipped or didn't run, so none may be.
  if [[ $said =~ Total:\ ([0-9]+),.*Skipped:\ 0,\ Not\ Run:\ 0, ]]; then ran="${BASH_REMATCH[1]}"; fi
  if [ "$ran" -lt "$least" ]; then
    echo "too few tests ran, or one was left out: $ran of $least"
    code=1
  fi
  left="$(docker ps --all --quiet --filter "name=$core_client")" || return 1
  if [ -n "$left" ]; then
    echo "the Swift program's container was still there"
    docker rm --force "$core_client" >/dev/null || return 1
    code=1
  fi
  core_client=""
  return "$code"
}

# The variable is for this script's own tests.
agent_in_time() { (cd agent && timeout --kill-after=10 "${UMBRAPEN_CORE_SECONDS:-240}" dotnet "$@"); }

# The Swift core against the agent (docs/native-app-plan.md, step 4), and against what a release has of it
# (docs/release-listener-plan.md, step 17). In a full run the agent is built already.
core_steps() {
  local project=tests/Network.Tests/Umbrapen.Network.Tests.csproj
  # Without a build of the core there is nothing to run, and its failed or skipped step has said so.
  if [ "$swift_built" -eq 0 ]; then return; fi
  if [ "$agent_built" -eq 0 ] && [ "$stage" = swift ]; then
    agent_restore
    if [ "$last_failed" -eq 0 ]; then
      step "agent: build for the core" agent_dotnet build "$project" --no-restore -m:4 -nodeReuse:false
    fi
    if [ "$last_failed" -eq 0 ]; then agent_built=1; fi
  fi
  if [ "$agent_built" -eq 0 ]; then
    echo "skip  swift: the core against the agent (the agent wasn't built)"
    return
  fi
  step "swift: the core against the agent" core_tests Debug
  # After a full run's own build there is nothing left to do here. It makes sure that no older build is met.
  step "agent: a release's build for the core" agent_dotnet build "$project" -c Release --no-restore -m:4 -nodeReuse:false
  if [ "$last_failed" -eq 0 ]; then step "swift: the core against a release's agent" core_tests Release; fi
}

hooks_installed() {
  local hook path
  for hook in pre-commit commit-msg; do
    path="$(git rev-parse --git-path "hooks/$hook")"
    if [ ! -f "$path" ]; then
      echo "The $hook hook is missing. Run: pre-commit install"
      return 1
    fi
  done
}

# gitleaks reads its rules from these variables, or from the files below in the scanned tree. Use its defaults only.
unset GITLEAKS_CONFIG GITLEAKS_CONFIG_TOML
no_gitleaks_overrides() {
  local name
  for name in .gitleaks.toml .gitleaksignore; do
    if [ -e "$name" ]; then
      echo "$name would change what gitleaks reports"
      return 1
    fi
  done
}

# True when the files on disk are exactly the index: nothing unstaged or untracked, and no file whose changes git
# was told to hide (`git ls-files -v` marks an ordinary file with H).
all_staged() {
  local changes flags
  changes="$(git ls-files --modified --others --exclude-standard)" || return 1
  flags="$(git ls-files -v)" || return 1
  [ -z "$changes" ] && ! grep -q '^[^H]' <<< "$flags"
}

# The old record goes first, so a failed or interrupted run never leaves one behind. Both remove it at their end too:
# another run of the same tree may have written it meanwhile.
tree=""
clean=0
if [ "$stage" = full ]; then
  tree="$(git write-tree)"
  record="$(git rev-parse --git-path check-full)/$tree"
  remove_record
  if all_staged; then clean=1; fi
fi

local_stage=0
case "$stage" in fast | full) local_stage=1 ;; esac

if [ "$local_stage" -eq 1 ] && ! hooks_installed; then
  verdict FAILED
  exit 1
fi

script_steps() {
  step "guard tests" "$py" scripts/tests/test_guards.py
  step "check tests" "$py" scripts/tests/test_check.py
  step "package guard tests" "$py" scripts/tests/test_package.py
  step "sandbox kit tests" "$py" scripts/tests/test_sandbox_kit.py
  step "package test: manifest and script" "$py" scripts/tests/test_store_package.py
  step "firewall test: manifest and script" "$py" scripts/tests/test_firewall_package.py
  # The tests only: the look itself uses the network, and is run by hand (docs/when-a-fix-comes-out.md).
  step "fix watch tests" "$py" scripts/tests/test_fixes.py
  step "source headers" guard check_sources.py docs/raw-sources
  step "instructions name only files that exist" "$py" scripts/guards/check_instructions.py
  # The agent's own steps ask it again, because they alone run the tests.
  if [ "$stage" = public ]; then
    step "agent: one open port" guard check_ports.py agent/src
    step "agent: no screen capture in tests" guard check_capture.py agent/tests
  fi
  step "protocol vectors" "$py" docs/protocol/vectors/make_vectors.py --check
  step "session vectors" "$py" docs/protocol/vectors/noise/make_session_vectors.py --check
  step "icons" "$py" agent/icons/make_icons.py --check
}
crypto_import_step() {
  step "swift: one file imports the crypto library" guard check_crypto_import.py Package.swift \
    ':(icase)Package@swift-*.swift' swift
}
site_steps() {
  pnpm_steps site
  pnpm_install site/publish # Wrangler alone. Only .github/workflows/website-release.yml runs it.
}

# The two sides of a full check. The script tests, which are light, come before Swift, so that the .NET tests that measure
# time or memory run beside them and not beside Swift's build, which takes 4 processors for minutes when nothing is built.
pc_side() {
  agent_steps
  pnpm_steps web
  site_steps
}
scripts_and_swift_side() {
  script_steps
  crypto_import_step
  swift_steps
}

case "$stage" in
  public)
    script_steps
    crypto_import_step
    ;;
  agent) agent_steps ;;
  package) package_steps ;;
  web) pnpm_steps web ;;
  site) site_steps ;;
  swift)
    crypto_import_step
    swift_steps
    core_steps
    ;;
  fast)
    script_steps
    crypto_import_step
    pc_side
    ;;
  full)
    start_side "scripts and swift" scripts_and_swift_side > "$scratch/second" 2>&1
    second=$!
    start_side "agent, web and site" pc_side
    end_side "agent, web and site" "$!"
    echo "----- what ran beside it: scripts and swift"
    end_side "scripts and swift" "$second"
    cat "$scratch/second"
    echo "----- after both"
    sides=()
    core_steps
    ;;
esac
if [ "$local_stage" -eq 1 ]; then
  step "personal information and local paths" guard check_private.py
  step "signing material and file size" guard check_files.py
fi
if [ "$stage" = full ]; then
  step "no gitleaks overrides" no_gitleaks_overrides
  step "gitleaks, staged changes" gitleaks git --pre-commit --staged --redact --no-banner --ignore-gitleaks-allow .
  step "gitleaks, full history" gitleaks git --redact --no-banner --ignore-gitleaks-allow .
fi

# A failed step leaves its name in the file too, so a pass needs both the file and the variable to say so.
if [ "$failed" -ne 0 ] || [ -e "$scratch/failed" ]; then
  if [ -e "$scratch/failed" ]; then sed 's/^/failed: /' "$scratch/failed"; fi
  if [ "${#side_problems[@]}" -gt 0 ]; then printf 'failed: %s\n' "${side_problems[@]}"; fi
  remove_record
  verdict FAILED
  exit 1
fi
if [ "$swift_skipped" -eq 1 ]; then
  if [ "$stage" = swift ]; then
    verdict "NOT CHECKED (Docker didn't answer)"
    exit 1
  fi
  verdict "other steps passed, NOT RECORDED (swift was skipped: Docker didn't answer)"
  exit 0
fi
if [ "$stage" = full ]; then
  # Same tree before and after, or the pass would vouch for content the steps never read.
  if [ "$clean" -eq 1 ] && all_staged && [ "$(git write-tree)" = "$tree" ]; then
    mkdir -p "$(dirname "$record")"
    echo "check full: PASSED" > "$record"
  else
    # gitleaks never read the unstaged content, so this must not look like a full pass.
    verdict "steps passed, NOT RECORDED (unstaged changes, or files changed during the run)"
    exit 0
  fi
fi
verdict PASSED
