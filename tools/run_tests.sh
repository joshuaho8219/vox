#!/usr/bin/env bash
# Runs the unit tests and the in-engine acceptance tests.
# Usage: tools/run_tests.sh [path-to-godot-mono-binary]
# On a headless Linux machine the engine tests run under xvfb-run (software Vulkan via Mesa lavapipe).
set -euo pipefail
cd "$(dirname "$0")/.."
GODOT="${1:-${GODOT:-godot}}"
OUT="${OUT:-$(pwd)/autotest_output}"
mkdir -p "$OUT"

echo "== Unit tests"
dotnet test tests/PrimalFrontier.Tests

echo "== Building game assembly"
dotnet build PrimalFrontier.csproj -c Debug

RUN=()
if [ -z "${DISPLAY:-}" ] && command -v xvfb-run >/dev/null; then RUN=(xvfb-run -a -s "-screen 0 1600x900x24"); fi

echo "== Importing project"
"$GODOT" --headless --editor --quit --path . >/dev/null 2>&1 || true

echo "== Gameplay acceptance test"
set +e
"${RUN[@]}" "$GODOT" --path . --resolution 1280x720 -- --autotest --seed=primal --duration=45 --render-distance=8 --out="$OUT/gameplay"
code=$?
set -e
# The verdict comes from the report: with Mesa lavapipe the engine can crash *after* the test has
# finished (see KNOWN_ISSUES.md), which must not hide a real pass or fail.
if ! grep -q '"passed": true' "$OUT/gameplay/report.json"; then
  echo "Gameplay acceptance test FAILED (exit $code)"; exit 1
fi
[ "$code" -ne 0 ] && echo "warning: engine exited with code $code after a passing test (shutdown crash)"

echo "== Menu walkthrough test"
set +e
"${RUN[@]}" "$GODOT" --path . --resolution 1280x720 -- --menutest --out="$OUT/menus"
code=$?
set -e
if ! grep -q '^PASSED' "$OUT/menus/result.txt" 2>/dev/null; then
  echo "Menu walkthrough test FAILED (exit $code)"; exit 1
fi
[ "$code" -ne 0 ] && echo "warning: engine exited with code $code after a passing test (shutdown crash)"

echo "All tests passed. Screenshots and report.json are in $OUT"
