#!/usr/bin/env bash
# Fast gate (no Docker): build with warnings as errors + architecture and domain tests.
# Used by the Claude Code Stop hook so an agent cannot finish a turn on a red build.
set -euo pipefail
cd "$(dirname "$0")/.."

if ! out=$(dotnet build Scheduler.slnx -v q -nologo 2>&1); then
  echo "$out" | grep -E "error" | sort -u | head -20 >&2
  echo "verify-fast: build failed. Fix the errors before finishing." >&2
  exit 2
fi

for project in tests/Scheduler.ArchitectureTests tests/Scheduler.Domain.Tests; do
  if ! out=$(dotnet test --project "$project" --no-build 2>&1); then
    echo "$out" | tail -40 >&2
    echo "verify-fast: tests failed in $project. Fix the code, not the test." >&2
    exit 2
  fi
done
echo "verify-fast: OK"
