#!/usr/bin/env bash
set -uo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents/MacOS/Unity}"
ARTIFACT_DIR="${UNITY_TEST_ARTIFACT_DIR:-/tmp/gravity_unity_tests}"
mkdir -p "$ARTIFACT_DIR"

export XDG_CACHE_HOME="${XDG_CACHE_HOME:-$HOME/Library/Caches}"

if [[ ! -x "$UNITY_BIN" ]]; then
  echo "ERROR: Unity binary not found or not executable at: $UNITY_BIN" >&2
  exit 1
fi

run_suite() {
  local platform="$1"
  local xml_file="$ARTIFACT_DIR/${platform}-results.xml"
  local log_file="$ARTIFACT_DIR/${platform}.log"
  rm -f "$xml_file"

  echo "=== Running Unity $platform tests ==="
  "$UNITY_BIN" \
    -batchmode \
    -nographics \
    -projectPath "$PROJECT_ROOT" \
    -runTests \
    -testPlatform "$platform" \
    -testResults "$xml_file" \
    -logFile "$log_file"
  local exit_code=$?

  if [[ ! -f "$xml_file" ]]; then
    echo "ERROR: $platform did not produce test results (exit $exit_code). Possible compile or license/lock error." >&2
    grep -E "error CS|Scripts have compiler errors|Another Unity instance|IPC channel" "$log_file" | head -n 30 >&2 || true
    return 1
  fi

  python3 - "$platform" "$xml_file" <<'PY'
import sys, xml.etree.ElementTree as ET
platform, path = sys.argv[1], sys.argv[2]
root = ET.parse(path).getroot()
total = root.attrib.get("total", "0")
passed = root.attrib.get("passed", "0")
failed = root.attrib.get("failed", "0")
skipped = root.attrib.get("skipped", "0")
print(f"{platform}: total={total}, passed={passed}, failed={failed}, skipped={skipped}")
for tc in root.iter("test-case"):
    if tc.attrib.get("result") != "Passed":
        fn = tc.attrib.get("fullname", "")
        msg = (tc.findtext("./failure/message") or "").strip().replace("\n", " | ")
        print(f"  [FAIL] {fn}: {msg}")
sys.exit(0 if int(failed) == 0 else 2)
PY
}

overall_status=0
if ! run_suite "EditMode"; then
  overall_status=1
fi
if ! run_suite "PlayMode"; then
  overall_status=1
fi

exit "$overall_status"
