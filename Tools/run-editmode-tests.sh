#!/usr/bin/env bash
#
# Behavioural tests (Unity EditMode) in batchmode. Slow; run on request and before committing.
#
#   Tools/run-editmode-tests.sh                   all EditMode tests
#   Tools/run-editmode-tests.sh "Holostudio.Avatar.Core.Tests"   filter (Unity -testFilter syntax)
#
# Unity refuses to open a project that another editor instance holds. Close the editor first,
# or run the tests from the Test Runner window inside the open editor.
#
# Exit codes: 0 passed, 1 tests failed, 2 could not run (editor open, compile error, missing editor).
set -uo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
version="$(sed -n 's/^m_EditorVersion: //p' "$repo_root/ProjectSettings/ProjectVersion.txt")"
unity="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/$version/Editor/Unity}"
out="$repo_root/Artifacts/editmode"
results="$out/results.xml"
log="$out/editor.log"

if [[ ! -x "$unity" ]]; then
  echo "run-editmode-tests: Unity $version not found at $unity (set UNITY_EDITOR)" >&2
  exit 2
fi

# An editor started from the Hub or the command line carries the project path in its arguments.
if pgrep -af '[U]nity' 2>/dev/null | grep -F -- "$repo_root" | grep -vq 'run-editmode-tests'; then
  echo "run-editmode-tests: the project is open in another Unity instance; close it or use the Test Runner" >&2
  exit 2
fi

mkdir -p "$out"
rm -f "$results"

# Unity's .NET helpers (IL post-processing) watch files through inotify. On a desktop where IDEs and file
# indexers hold most of the per-user inotify instances (default limit 128) they crash with IOException and the
# run aborts as "Scripts have compiler errors". Polling avoids inotify for those processes.
export DOTNET_USE_POLLING_FILE_WATCHER=1

args=(-batchmode -nographics -projectPath "$repo_root" -runTests -testPlatform EditMode
      -testResults "$results" -logFile "$log")
[[ -n "${1:-}" ]] && args+=(-testFilter "$1")

# Launched from inside the project, the Linux editor resolved -projectPath against the working directory and
# doubled it; a neutral working directory avoids that.
(cd / && "$unity" "${args[@]}")
code=$?

if [[ ! -f "$results" ]]; then
  echo "run-editmode-tests: no results (exit $code). Compile errors or startup failure; see $log:" >&2
  grep -E "error CS|Scripts have compiler errors|Aborting batchmode" "$log" | head -40 >&2
  exit 2
fi

summary="$(grep -m1 -o '<test-run[^>]*>' "$results")"
attr() { sed -n "s/.* $1=\"\([^\"]*\)\".*/\1/p" <<<"$summary"; }
echo "EditMode: result=$(attr result) total=$(attr total) passed=$(attr passed) failed=$(attr failed) skipped=$(attr skipped)"

if [[ "$(attr failed)" != "0" ]]; then
  grep -o '<test-case [^>]*result="Failed"[^>]*>' "$results" | sed -n 's/.* fullname="\([^"]*\)".*/  FAILED \1/p'
  exit 1
fi

[[ $code -eq 0 ]] && exit 0 || exit 2
