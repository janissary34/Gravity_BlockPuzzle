#!/usr/bin/env bash
set -uo pipefail

# Usage: run_unity_tests.sh [EditMode|PlayMode] [NUnit -testFilter]
# With no arguments both suites run unfiltered.
ONLY_PLATFORM="${1:-}"
TEST_FILTER="${2:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents/MacOS/Unity}"
ARTIFACT_DIR="${UNITY_TEST_ARTIFACT_DIR:-/tmp/gravity_unity_tests}"
KNOWN_FAILURES_FILE="${UNITY_KNOWN_FAILURES:-$SCRIPT_DIR/known_failures.txt}"
mkdir -p "$ARTIFACT_DIR"

# Batchmode cannot open the project while the desktop Editor holds its lock.
if pgrep -f "Unity.app/Contents/MacOS/Unity" >/dev/null 2>&1; then
  echo "ERROR: A Unity process is running. Close the Unity Editor before running batchmode tests." >&2
  exit 1
fi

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
    ${TEST_FILTER:+-testFilter "$TEST_FILTER"} \
    -testResults "$xml_file" \
    -logFile "$log_file"
  local exit_code=$?

  if [[ ! -f "$xml_file" ]]; then
    echo "ERROR: $platform did not produce test results (exit $exit_code). Possible compile or license/lock error." >&2
    grep -E "error CS|Scripts have compiler errors|Another Unity instance|IPC channel" "$log_file" | head -n 30 >&2 || true
    return 1
  fi

  python3 - "$platform" "$xml_file" "$KNOWN_FAILURES_FILE" <<'PY'
import os, sys, xml.etree.ElementTree as ET
platform, path, known_path = sys.argv[1], sys.argv[2], sys.argv[3]

# known_failures.txt: one test fullname per line; a trailing '*' matches a prefix.
exact, prefixes = set(), []
if os.path.isfile(known_path):
    for line in open(known_path, encoding="utf-8"):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        if line.endswith("*"):
            prefixes.append(line[:-1])
        else:
            exact.add(line)

def is_known(name):
    return name in exact or any(name.startswith(p) for p in prefixes)

root = ET.parse(path).getroot()
total = root.attrib.get("total", "0")
passed = root.attrib.get("passed", "0")
failed = root.attrib.get("failed", "0")
skipped = root.attrib.get("skipped", "0")
print(f"{platform}: total={total}, passed={passed}, failed={failed}, skipped={skipped}")
unexpected = 0
for tc in root.iter("test-case"):
    if tc.attrib.get("result") != "Failed":
        continue
    fn = tc.attrib.get("fullname", "")
    msg = (tc.findtext("./failure/message") or "").strip().replace("\n", " | ")[:300]
    if is_known(fn):
        print(f"  [KNOWN] {fn}")
    else:
        unexpected += 1
        print(f"  [FAIL] {fn}: {msg}")
print(f"{platform}: unexpected failures={unexpected}")
sys.exit(0 if unexpected == 0 else 2)
PY
}

overall_status=0
for platform in EditMode PlayMode; do
  if [[ -n "$ONLY_PLATFORM" && "$platform" != "$ONLY_PLATFORM" ]]; then
    continue
  fi
  if ! run_suite "$platform"; then
    overall_status=1
  fi
done

exit "$overall_status"
