#!/usr/bin/env bash
# PreToolUse hook (Bash and PowerShell): refuses a loop that sleeps while it waits on a log file, such as
# `until grep -q '^real' run.log; do sleep 10; done`. Each such loop holds a shell while the real command runs; agents
# once stacked about ten. Polling GitHub with gh stays allowed: that is a remote state the harness can't report.
# From the maintainer's metaphor-accessibility project (.claude/hooks/refuse-log-polling.sh, GPL-3.0).
# Claude Code passes the tool call as JSON on stdin; exit 2 refuses it and shows stderr to the agent.
input="$(cat)"
case "$input" in
  *sleep* | *Start-Sleep*) ;;
  *) exit 0 ;;
esac
case "$input" in
  *until* | *while*) ;;
  *) exit 0 ;;
esac
case "$input" in
  *.log*) ;;
  *) exit 0 ;;
esac
echo "Refused: a sleep loop that waits on a log file. Run the command itself, alone in its own call, and read" \
  "its output when it returns or its completion notification arrives." >&2
exit 2
