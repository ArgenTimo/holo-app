#!/usr/bin/env bash
#
# Static contract checks (I1, I2, I10) — the fast local gate. Runs without Unity and with the editor open.
#
#   Tools/check-contracts.sh           run the checks against the repository
#   Tools/check-contracts.sh --self    also run the checker's own unit tests first
#
# Exit codes: 0 clean, 1 violations, 2 usage or configuration error.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
tool_dir="$repo_root/Tools/ContractChecks"

# No persistent MSBuild nodes or build servers: they inherit stdout, so a caller reading this script's
# output (a hook, CI, a pipe) would never see EOF and would hang after the checks finish.
build_flags=(--nologo -v quiet --disable-build-servers -nodeReuse:false)

if [[ "${1:-}" == "--self" ]]; then
  dotnet test "$tool_dir/ContractChecks.Tests" "${build_flags[@]}"
  shift
fi

dotnet build "$tool_dir/ContractChecks" "${build_flags[@]}" -c Release >/dev/null
exec dotnet "$tool_dir/ContractChecks/bin/Release/net8.0/ContractChecks.dll" --root "$repo_root" "$@"
