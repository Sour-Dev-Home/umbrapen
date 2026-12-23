#!/usr/bin/env bash
# The one check command, for people, agents and CI (harness plan, item 1).
#   public  needs no secrets: script tests, source headers and protocol vectors. CI's `tests` job runs this.
#   agent   the Windows agent only: locked restore, format, build, tests. CI's `agent` job runs this.
#   web     the Safari prototype page only: frozen install without install scripts, type check, tests, build.
#   swift   the Swift core only: format, build, tests, in a container without a network. Not in CI yet.
#   fast    public, agent and web, plus the installed hooks, personal information and signing material (needs the
#           private list).
#   full    fast and swift, plus gitleaks over the staged changes and the full history. Records the pass for the staged
#           tree. Only that record is a passed full check, not the exit code: when Docker doesn't answer, swift is
#           skipped and nothing is recorded, but the code is 0, for PCs without Docker. The last line says so.
# Every step runs even after a failure; the last line is the verdict.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

stage="${1:-}"
case "$stage" in
  public | agent | web | swift | fast | full) ;;
  *) echo "usage: check.sh public|agent|web|swift|fast|full" >&2; exit 2 ;;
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
trap 'rm -f "$file_list"' EXIT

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
agent_steps() {
  step "agent: no screen capture in tests" guard check_capture.py agent/tests
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  agent: every other step"
    return
  fi
  step "agent: lock files" agent_lock_files
  if [ "$last_failed" -eq 0 ]; then
    step "agent: locked restore" agent_dotnet restore Umbrapen.slnx --locked-mode
  fi
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  agent: format, build and tests"
    return
  fi
  step "agent: format" agent_dotnet format Umbrapen.slnx --no-restore --verify-no-changes
  # At most 4 build processes, none left running: the PC once froze under parallel builds.
  step "agent: build" agent_dotnet build Umbrapen.slnx --no-restore -m:4 -nodeReuse:false
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  agent: tests (they would run the previous build)"
    return
  fi
  step "agent: tests" agent_dotnet test --solution Umbrapen.slnx --no-build
  # A release is built and searched: mirroring is for development builds only so far (ADR 0016).
  step "agent: release build" agent_dotnet build src/App/Umbrapen.App.csproj -c Release --no-restore -m:4 -nodeReuse:false
  if [ "$last_failed" -eq 0 ]; then
    step "agent: no mirroring in the release" "$py" scripts/guards/check_release.py
  fi
}

web_pnpm() { (cd web && pnpm "$@"); }

# Without a tracked lockfile there is nothing to freeze the install to.
web_lock_file() {
  local lock=web/pnpm-lock.yaml
  if [ ! -f "$lock" ] || ! git ls-files --error-unmatch -- "$lock" >/dev/null 2>&1; then
    echo "no tracked $lock. Run pnpm install in web/ and stage the file"
    return 1
  fi
}

# Stops after a failed lock file check or install, as the agent's steps do.
web_steps() {
  step "web: lock file" web_lock_file
  if [ "$last_failed" -eq 0 ]; then
    step "web: frozen install" web_pnpm install --frozen-lockfile --ignore-scripts
  fi
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  web: type check, tests and build"
    return
  fi
  step "web: type check" web_pnpm run typecheck
  step "web: tests" web_pnpm run test
  step "web: build" web_pnpm run build
}

# The official image, tag 6.3.3-noble (DEPENDENCIES.md). The digest covers amd64 and arm64.
swift_image="swift@sha256:d537278870c89bf370127584b7953f11885b9255b64970e681f7473a7cebfbc6"

# Runs swift with only the files it needs, never .git, whose hooks run on this PC. It can write to .build/ alone, which
# git ignores and nothing outside the container runs.
swift_in_container() {
  local folder
  mkdir -p .build || return 1
  # Docker Desktop wants a Windows path, which only Git Bash's pwd can give.
  folder="$(pwd -W 2>/dev/null || pwd)"
  # MSYS_NO_PATHCONV: Git Bash would turn /src into a Windows path. As this user, who owns .build/.
  MSYS_NO_PATHCONV=1 docker run --rm --pull never --network none --memory 4g --memory-swap 4g --cpus 4 \
    --cap-drop ALL --security-opt no-new-privileges --user "$(id -u):$(id -g)" -e HOME=/tmp \
    -v "$folder/Package.swift:/src/Package.swift:ro" -v "$folder/swift:/src/swift:ro" \
    -v "$folder/docs/protocol/vectors:/src/docs/protocol/vectors:ro" -v "$folder/.build:/src/.build" \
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
  step "swift: image" swift_image_present
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  swift: format, build and tests"
    return
  fi
  step "swift: format" swift_in_container format lint --strict --recursive --configuration swift/.swift-format \
    Package.swift swift
  step "swift: build" swift_in_container build --build-tests
  if [ "$last_failed" -ne 0 ]; then
    echo "skip  swift: tests (they would run the previous build)"
    return
  fi
  step "swift: tests" swift_in_container test --skip-build --quiet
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
  step "source headers" guard check_sources.py docs/raw-sources
  # The agent's own steps ask it again, because they alone run the tests.
  if [ "$stage" = public ]; then
    step "agent: no screen capture in tests" guard check_capture.py agent/tests
  fi
  step "protocol vectors" "$py" docs/protocol/vectors/make_vectors.py --check
  step "session vectors" "$py" docs/protocol/vectors/noise/make_session_vectors.py --check
fi
if [ "$stage" = agent ] || [ "$local_stage" -eq 1 ]; then agent_steps; fi
if [ "$stage" = web ] || [ "$local_stage" -eq 1 ]; then web_steps; fi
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
