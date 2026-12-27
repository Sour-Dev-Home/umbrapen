#!/usr/bin/env bash
# The one check command, for people, agents and CI (harness plan, item 1).
#   public  needs no secrets: script tests, source headers, protocol vectors and icons. CI's `tests` job runs this.
#   agent   the Windows agent only: locked restore, format, build, tests. CI's `agent` job runs this.
#   package the self-contained release for x64 PCs, which brings its own .NET: built, then searched. By hand, before a
#           release: fast, full and CI leave it out because of its time and its downloads.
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
# Every step runs even after a failure; the last line is the verdict.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

stage="${1:-}"
case "$stage" in
  public | agent | package | web | site | swift | fast | full) ;;
  *) echo "usage: check.sh public|agent|package|web|site|swift|fast|full" >&2; exit 2 ;;
esac

# On Windows `python3` can be the Store's stub, which isn't Python. Not even tried: it can hang for good.
py=python3
case "$(command -v python3)" in
  */WindowsApps/*) py=python ;;
  *) "$py" -c '' >/dev/null 2>&1 || py=python ;;
esac

failed=0
step() {
  local name="$1"
  shift
  if "$@"; then
    echo "ok    $name"
    last_failed=0
  else
    echo "FAIL  $name"
    last_failed=1
    failed=1
  fi
}

file_list="$(mktemp)"
core_command="$(mktemp)"
core_client="" # The container of the core's test program, while it may exist.
clean_up() {
  rm -f "$file_list" "$core_command"
  if [ -n "$core_client" ]; then docker rm --force "$core_client" >/dev/null 2>&1 || true; fi
}
trap clean_up EXIT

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
  # A release is built and searched: mirroring is for development builds only so far (ADR 0016).
  step "agent: release build" agent_dotnet build src/App/Umbrapen.App.csproj -c Release --no-restore -m:4 -nodeReuse:false
  if [ "$last_failed" -eq 0 ]; then
    step "agent: what a release holds" "$py" scripts/guards/check_release.py
  fi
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
  agent_restore
  if [ "$last_failed" -eq 0 ]; then step "package: lock files" package_lock_files; fi
  # Before any build, because a package can bring code that runs in one.
  if [ "$last_failed" -eq 0 ]; then
    step "package: locked restore" agent_dotnet restore "$app" "$own" --locked-mode
  fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: the runtime packs are the pinned ones" "$py" scripts/guards/check_self_contained.py --packs \
      "$assets"
  fi
  if [ "$last_failed" -eq 0 ]; then
    step "package: Debug build, the control" agent_dotnet build "$app" --no-restore -m:4 -nodeReuse:false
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
    agent/src/App/bin/Debug/net10.0-windows "$published"
  step "package: what a clean PC needs" "$py" scripts/guards/check_self_contained.py "$published" "$assets"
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
  MSYS_NO_PATHCONV=1 docker run --rm --pull never --network bridge --memory 1g --memory-swap 1g --cpus 2 \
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
  # MSYS_NO_PATHCONV: Git Bash would turn /src into a Windows path. As this user, who owns .build/.
  # GIT_CONFIG: SwiftPM asks git for the packages' addresses, and git takes the fetched copies. Docker Desktop shows them
  # as another user's, which git refuses unless told otherwise.
  MSYS_NO_PATHCONV=1 docker run --rm --pull never --network none --memory 4g --memory-swap 4g --cpus 4 \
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
  step "swift: tests" swift_in_container test --skip-build --quiet --force-resolved-versions
  core_steps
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

core_tests() {
  local said left chance code=0
  # 128 random bits, so that the clean-up can only find this run's container: Git Bash and WSL can share one Docker, and
  # their shells can have the same number. Docker's filter finds parts of a name, so never an empty or short one.
  chance="$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n')" || return 1
  [ "${#chance}" -eq 32 ] || return 1
  core_client="umbrapen-core-client-$chance"
  core_client_command > "$core_command" || return 1
  # Without `dotnet test`, whose child processes would outlive the time limit.
  said="$(UMBRAPEN_CORE_CLIENT="$core_command" agent_in_time exec \
    tests/Network.Tests/bin/Debug/net10.0/Umbrapen.Network.Tests.dll \
    -explicit only -class Umbrapen.Network.Tests.SwiftCore.SwiftCoreTests -noLogo)" || code=1
  printf '%s\n' "$said"
  # Without a test of that name it says "Total: 0" and exits with 0.
  if ! grep -q 'Total: [1-9]' <<< "$said"; then
    echo "no test ran"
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

# The Swift core against the agent (docs/native-app-plan.md, step 4). In a full run the agent is built already.
core_steps() {
  if [ "$agent_built" -eq 0 ] && [ "$stage" = swift ]; then
    agent_restore
    if [ "$last_failed" -eq 0 ]; then
      step "agent: build for the core" agent_dotnet build tests/Network.Tests/Umbrapen.Network.Tests.csproj \
        --no-restore -m:4 -nodeReuse:false
    fi
    if [ "$last_failed" -eq 0 ]; then agent_built=1; fi
  fi
  if [ "$agent_built" -eq 0 ]; then
    echo "skip  swift: the core against the agent (the agent wasn't built)"
    return
  fi
  step "swift: the core against the agent" core_tests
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

# The old record goes first, so a failed or interrupted run never leaves one behind.
tree=""
record=""
clean=0
if [ "$stage" = full ]; then
  tree="$(git write-tree)"
  record="$(git rev-parse --git-path check-full)/$tree"
  rm -f "$record"
  if all_staged; then clean=1; fi
fi

local_stage=0
case "$stage" in fast | full) local_stage=1 ;; esac

if [ "$local_stage" -eq 1 ] && ! hooks_installed; then
  echo "check $stage: FAILED"
  exit 1
fi

if [ "$stage" = public ] || [ "$local_stage" -eq 1 ]; then
  step "guard tests" "$py" scripts/tests/test_guards.py
  step "check tests" "$py" scripts/tests/test_check.py
  step "package test: manifest and script" "$py" scripts/tests/test_store_package.py
  step "firewall test: manifest and script" "$py" scripts/tests/test_firewall_package.py
  step "source headers" guard check_sources.py docs/raw-sources
  # The agent's own steps ask it again, because they alone run the tests.
  if [ "$stage" = public ]; then
    step "agent: one open port" guard check_ports.py agent/src
    step "agent: no screen capture in tests" guard check_capture.py agent/tests
  fi
  step "protocol vectors" "$py" docs/protocol/vectors/make_vectors.py --check
  step "session vectors" "$py" docs/protocol/vectors/noise/make_session_vectors.py --check
  step "icons" "$py" agent/icons/make_icons.py --check
fi
if [ "$stage" = public ] || [ "$stage" = swift ] || [ "$local_stage" -eq 1 ]; then
  step "swift: one file imports the crypto library" guard check_crypto_import.py Package.swift \
    ':(icase)Package@swift-*.swift' swift
fi
if [ "$stage" = agent ] || [ "$local_stage" -eq 1 ]; then agent_steps; fi
if [ "$stage" = package ]; then package_steps; fi
if [ "$stage" = web ] || [ "$local_stage" -eq 1 ]; then pnpm_steps web; fi
if [ "$stage" = site ] || [ "$local_stage" -eq 1 ]; then
  pnpm_steps site
  pnpm_install site/publish # Wrangler alone. Only .github/workflows/website-release.yml runs it.
fi
if [ "$stage" = swift ] || [ "$stage" = full ]; then swift_steps; fi
if [ "$local_stage" -eq 1 ]; then
  step "personal information and local paths" guard check_private.py
  step "signing material and file size" guard check_files.py
fi
if [ "$stage" = full ]; then
  step "no gitleaks overrides" no_gitleaks_overrides
  step "gitleaks, staged changes" gitleaks git --pre-commit --staged --redact --no-banner --ignore-gitleaks-allow .
  step "gitleaks, full history" gitleaks git --redact --no-banner --ignore-gitleaks-allow .
fi

if [ "$failed" -ne 0 ]; then
  echo "check $stage: FAILED"
  exit 1
fi
if [ "$swift_skipped" -eq 1 ]; then
  if [ "$stage" = swift ]; then
    echo "check swift: NOT CHECKED (Docker didn't answer)"
    exit 1
  fi
  echo "check $stage: other steps passed, NOT RECORDED (swift was skipped: Docker didn't answer)"
  exit 0
fi
if [ "$stage" = full ]; then
  # Same tree before and after, or the pass would vouch for content the steps never read.
  if [ "$clean" -eq 1 ] && all_staged && [ "$(git write-tree)" = "$tree" ]; then
    mkdir -p "$(dirname "$record")"
    echo "check full: PASSED" > "$record"
  else
    # gitleaks never read the unstaged content, so this must not look like a full pass.
    echo "check full: steps passed, NOT RECORDED (unstaged changes, or files changed during the run)"
    exit 0
  fi
fi
echo "check $stage: PASSED"
