#!/usr/bin/env bash
# Runs the training environment headless (roadmap stage 5d, Documentation/STAGE5_PLAN.md 3.7): N instances of the
# training player (Assets/Scenes/TrainingArena.unity, which loads MainGame 1), each running episodes with its own
# seed, and collects their run logs (one per episode) in ml/runs/training/<date-time>/instance_<k>/.
# This runs the scripted Stalker against a throwaway player; it is not enemy AI training (D17).
#
# Usage: ml/run_training_env.sh [options]
#   --instances N        instances in parallel (default 4)
#   --episodes N         episodes per instance (default 10)
#   --seed S             run seed of instance 1; instance k uses S + k - 1 (default 1)
#   --player P           idle | wander | bot (default wander; bot: the player bot, stage 6b)
#   --persona P          runner | sneaker | hider | fighter | balanced (default balanced; with --player bot, stage 6d)
#   --preset P           game | random | scene (default game)
#   --frame-step S       game seconds per frame, as fast as the computer can (default 0.02: one physics step;
#                        repeatable); 0 = real time
#   --time-scale X       only with --frame-step 0 (default 1)
#   --episode-seconds S  time limit per episode (default 1200)
#   --no-build           use the existing build
# Environment: TRAINING_PROJECT = project folder to build from (default: this repository). Batch mode cannot open
#   a project the Unity Editor already has open; then point it at a copy kept in sync with:
#   robocopy Assets/Packages/ProjectSettings /MIR (as for ml/run_stalker_trace.sh).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJ="${TRAINING_PROJECT:-$ROOT}"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.3.2f1/Editor/Unity.exe"

INSTANCES=4; EPISODES=10; SEED=1; PLAYER=wander; PERSONA=balanced; PRESET=game; FRAME_STEP=0.02; TIME_SCALE=1; EPISODE_SECONDS=0; BUILD=1
while [ $# -gt 0 ]; do
  case "$1" in
    --instances) INSTANCES=$2; shift 2 ;;
    --episodes) EPISODES=$2; shift 2 ;;
    --seed) SEED=$2; shift 2 ;;
    --player) PLAYER=$2; shift 2 ;;
    --persona) PERSONA=$2; shift 2 ;;
    --preset) PRESET=$2; shift 2 ;;
    --frame-step) FRAME_STEP=$2; shift 2 ;;
    --time-scale) TIME_SCALE=$2; shift 2 ;;
    --episode-seconds) EPISODE_SECONDS=$2; shift 2 ;;
    --no-build) BUILD=0; shift ;;
    *) echo "Unknown option $1"; exit 2 ;;
  esac
done

if [ "$BUILD" = 1 ]; then
  echo "Building the training player from $PROJ ..."
  "$UNITY" -batchmode -quit -projectPath "$PROJ" -executeMethod SimToolsMenu.BuildTrainingPlayer -logFile "$PROJ/training_build.log" || true
  grep -q "Build ml/builds/Training/Training.exe: Succeeded" "$PROJ/training_build.log" || { echo "BUILD FAILED"; grep -E "error CS|fatal|Aborting" "$PROJ/training_build.log" | head; exit 1; }
fi
EXE="$PROJ/ml/builds/Training/Training.exe"
[ -f "$EXE" ] || { echo "No training player at $EXE (run without --no-build)"; exit 1; }

OUT="$ROOT/ml/runs/training/$(date +%Y%m%d-%H%M%S)"
mkdir -p "$OUT"
echo "Running $INSTANCES instances x $EPISODES episodes (player $PLAYER, persona $PERSONA, preset $PRESET, frame step $FRAME_STEP) -> $OUT"
START=$(date +%s)
pids=()
for k in $(seq 1 "$INSTANCES"); do
  dir="$OUT/instance_$k"
  mkdir -p "$dir"
  extra=()
  [ "$EPISODE_SECONDS" != 0 ] && extra+=(-episodeSeconds "$EPISODE_SECONDS")
  "$EXE" -batchmode -nographics -training \
    -seed $((SEED + k - 1)) -episodes "$EPISODES" -player "$PLAYER" -persona "$PERSONA" -preset "$PRESET" \
    -frameStep "$FRAME_STEP" -timeScale "$TIME_SCALE" "${extra[@]}" \
    -runLogDir "$dir" -logFile "$dir/player.log" >/dev/null 2>&1 &
  pids+=($!)
done
failed=0
for p in "${pids[@]}"; do wait "$p" || failed=$((failed + 1)); done
END=$(date +%s)

logs=$(find "$OUT" -name '*.jsonl' | wc -l)
echo "Done in $((END - START)) s real time; $failed instance(s) exited with an error."
echo "Run logs: $logs (expected $((INSTANCES * EPISODES)))"
echo "Episode ends:"
cat "$OUT"/instance_*/*.jsonl 2>/dev/null | grep '"type":"episode.end"' | grep -o '"end_reason":"[a-z_]*"' | sort | uniq -c || true
echo "Exceptions in player logs: $(cat "$OUT"/instance_*/player.log | grep -c 'Exception' || true)"
