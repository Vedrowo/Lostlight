#!/usr/bin/env bash
# Records a deterministic Stalker trace from a MainGame build (roadmap stage 2 equivalence check).
# Usage: ml/run_stalker_trace.sh <output-trace-file> [--no-build]
# Environment: TRACE_SCENARIO = default | lose | input | keys | contact | battery | noise | fly (see StalkerTraceHarness.cs).
# Environment: TRACE_ARGS = extra player arguments, for example -training (stage 5).
# Environment: TRACE_PROJECT = project folder to build from (default: this repository).
#   Batch mode cannot open a project the Unity Editor already has open; in that case point
#   TRACE_PROJECT at a copy kept in sync with: robocopy Assets/Packages/ProjectSettings /MIR.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJ="${TRACE_PROJECT:-$ROOT}"
OUT="$1"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.3.2f1/Editor/Unity.exe"
if [ "${2:-}" != "--no-build" ]; then
  "$UNITY" -batchmode -quit -projectPath "$PROJ" -executeMethod SimToolsMenu.BuildMainGameProbePlayer -logFile "$PROJ/trace_build.log" || true
  grep -q "Build ml/builds/MainGameProbe/MainGameProbe.exe: Succeeded" "$PROJ/trace_build.log" || { echo "BUILD FAILED"; grep -E "error CS|fatal|Aborting" "$PROJ/trace_build.log" | head; exit 1; }
fi
"$PROJ/ml/builds/MainGameProbe/MainGameProbe.exe" -batchmode -nographics -noRunLog -stalkerTrace "$OUT" -stalkerTraceScenario "${TRACE_SCENARIO:-default}" -ritualSeed 0 ${TRACE_ARGS:-} -logFile "$OUT.player.log"
tail -1 "$OUT"; wc -l < "$OUT"
