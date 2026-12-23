#!/usr/bin/env bash
# send-branch.sh: pushes the current feature branch to this project on GitHub, and nothing else.
#
# The maintainer approved pushes of finished feature branches without a question each time (2026-12-23). This script is the
# only push that may run so, because text patterns can't tell a plain push from a forced one. It takes no arguments. It
# never forces, deletes, or pushes a tag, main, or a tree without a passed full check.
# Its name doesn't hold "push", because every git command with that word in it asks the maintainer.
#
# It stops mistakes, not a hostile caller, who could edit it. The check's record covers the newest tree only: what an
# earlier commit of the branch added and a later one removed is still sent, and only the commit hooks looked at it.
set -euo pipefail

# A replacement would make the check's record belong to another tree than the one that is sent.
export GIT_NO_REPLACE_OBJECTS=1

refuse() {
  echo "send-branch: refused: $1" >&2
  exit 1
}

[ $# -eq 0 ] || refuse "it takes no arguments"

branch="$(git symbolic-ref --quiet --short HEAD)" || refuse "no branch is checked out"
[[ $branch =~ ^(feat|fix|docs|chore)/[a-z0-9]+(-[a-z0-9]+)*$ ]] || refuse "'$branch' isn't a feature branch"

project="https://github.com/Sour-Dev-Home/umbrapen.git"
[ "$(git remote get-url --push --all origin)" = "$project" ] || refuse "origin isn't this project"

# Git looks the address up in its settings again: "url.*" rewrites it, and a remote can have an address as its name.
found=0
git config --name-only --get-regexp '^(url\.|remote\..*[:/])' || found=$?
[ "$found" -eq 1 ] || refuse "a git setting can redirect the address"

# From the branch's own name, so that a switch of branches in between can't mix two of them.
commit="$(git rev-parse --verify "refs/heads/$branch")"
record="$(git rev-parse --git-path check-full)/$(git rev-parse --verify "$commit^{tree}")"
[ -f "$record" ] && grep -qx "check full: PASSED" "$record" || refuse "no passed full check for this commit's tree"

# The address instead of "origin", so that no setting of the remote adds a refspec.
git -c push.followTags=false -c push.recurseSubmodules=no push --quiet "$project" "$commit:refs/heads/$branch"
echo "sent $branch at $commit"
