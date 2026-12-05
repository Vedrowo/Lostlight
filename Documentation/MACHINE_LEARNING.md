# Machine Learning

Status labels are defined in [PROJECT_OVERVIEW.md](PROJECT_OVERVIEW.md).

## Approach

- **DECIDED**: the Stalker's decision layer is trained with **reinforcement learning**.
- **DECIDED**: the base (pipeline, first trained policy, baseline comparison) is due in about two months; reward tuning and refinement follow.
- **DECIDED** (D12): the policy chooses an action type and a target zone about once a second (see [ENEMY_AI_DESIGN.md](ENEMY_AI_DESIGN.md)); it does not control movement.
- **DECIDED** (D11): the opponent during training is the rule-based bot (see [PLAYER_AI_DESIGN.md](PLAYER_AI_DESIGN.md)), not a second learning agent.
- **DECIDED** (D13): training runs in a separate scene on a carved region of the terrain.
- **OPEN**: the specific algorithm and network settings. Start from the tooling defaults and decide after the first training runs.

Alternatives considered and why they were not chosen are in [DECISIONS.md](DECISIONS.md).

## Tooling

| Item | Value | Status |
|---|---|---|
| Unity package | `com.unity.ml-agents` **4.1.0** (July 2026), in `Packages/manifest.json`. Pulls in `com.unity.ai.inference` 2.6.1. 4.2.0 (2026-10-30) exists but was too new to adopt. | VERIFIED 2026-11-12: resolves, imports and compiles on Unity 6000.3.2f1 in batch mode |
| Python | **Python 3.10.11** (installed per-user, not on PATH), virtual environment `ml/.venv`, `mlagents` 1.1.0, PyTorch 2.2 with CUDA 12.1 | `mlagents` 1.1.0 requires Python 3.10.1 to 3.10.12 exactly (PyPI metadata). It is still the latest Python release. |
| Inference in game | `com.unity.ai.inference` (Sentis). No Python at play time. | VERIFIED as installed; not yet used |
| Maintenance | ML-Agents is still released (4.2.0 in October 2026), but the Python package has not changed since 1.1.0 | Risk |

## How to run (stage 0 tooling)

Unity menu **Lostlight > ML** (from `Assets/Scripts/Sim/Editor/SimToolsMenu.cs`):

| Menu item | Purpose |
|---|---|
| Build Smoke Test Scene | Regenerates `Assets/ML/Smoke/SmokeTest.unity`: 8 arenas, each with a `SmokeRollerAgent` that learns to reach a target |
| Build Smoke Test Player | Standalone build of that scene into `ml/builds/SmokeTest/` |
| Build MainGame Player (for speed probe) | Standalone build of `MainGame.unity` into `ml/builds/MainGameProbe/` |
| Add Sim Speed Probe (Play Mode) | In play mode, adds `SimSpeedProbe`, which raises the time scale and logs the achieved speed to the Console |

**These commands are for tooling checks only. Do not start any training of the real enemy AI without the owner's explicit approval (D17).**

Re-run the toolchain check against the built smoke-test player, headless (from the repository root, PowerShell):

```
ml\.venv\Scripts\mlagents-learn.exe ml\config\smoke_test.yaml --env=ml\builds\SmokeTest\SmokeTest.exe --run-id=smoke --no-graphics --num-envs=2 --results-dir=ml\results --force
```

Without `--results-dir` the trainer writes to `results/` at the repository root, which git does not ignore.

Or train inside the Editor: run the same command without `--env`, `--no-graphics` and `--num-envs`, then press Play in `SmokeTest.unity` when prompted.

Watch progress with `ml\.venv\Scripts\tensorboard.exe --logdir ml\results`.

Speed probe on a built player: `MainGameProbe.exe -batchmode -nographics -simSpeedProbe -simSpeedProbeSeconds 60 -logFile probe.log`. The probe has no effect unless `-simSpeedProbe` is passed.

## Stage 0 results (tooling verification, 2026-11-12)

Stage 0 tested the **tools only**. It says nothing about whether the game is ready for training; it is not.

| Check | Result |
|---|---|
| ML-Agents 4.1.0 on Unity 6000.3.2f1 | Package resolves, imports and compiles in batch mode with no errors |
| Standalone Windows builds | Both the smoke-test scene and `MainGame.unity` build with no errors (batch mode, scene list passed explicitly). The Build Settings scene list is unchanged. Correction found in stage 1: importing ML-Agents also pulled in `com.unity.dt.app-ui`, which registered a config object in `ProjectSettings/EditorBuildSettings.asset` and added the scripting define `APP_UI_EDITOR_ONLY` in `ProjectSettings/ProjectSettings.asset`. |
| Unity to Python communication | Trainer connected to both instances: "package version 4.1.0 and communication version 1.5.0". No version warnings. |
| PyTorch and GPU | PyTorch 2.2.2 with CUDA 12.1 detects the RTX 4070 Laptop GPU |
| Minimal training session | 150,000 steps of the throwaway `SmokeRollerAgent`, 2 headless instances, 250 s wall time. Mean reward rose from -0.91 to 0.93; model exported as ONNX to `ml/results/smoke/`. |
| `MainGame` headless speed | Requested 20x, 50x and 100x real time; all three achieved (5,000 physics steps per second at 100x). |

### Limits of the speed measurement

- The scene was **idle**: no input, Stalker dormant, no ML-Agents agent or trainer connection. Real training adds AI logic, raycasts, a moving player and communication overhead.
- The upper limit was not found; 100x was reached with headroom. Re-measured in stage 5e (2026-12-04) with the real map, the Stalker and a moving player: see [STAGE5_PLAN.md](STAGE5_PLAN.md) section 7 (time scale up to 50x kept up, 100x reached 93x; with the repeatable frame step about 36x for one instance and 208x in total for 16 instances).
- Headless only (`-nographics`); rendered speed was not measured.
- Scaling to many parallel instances: measured in stage 5e with the training scene (16 instances, see above).

### Not tested

- Running a trained model inside the game through `com.unity.ai.inference`.
- Training inside the Editor (only standalone builds were used).
- The real Stalker as an agent, its observations, actions, rewards, or episode resets in `MainGame`.
- Per-frame console logging during long runs: resolved 2026-11-29 (`SunlightControl` logs only with `debugLog`; `PlayerMapMarker` is switched off).

## Reward (first draft, PROPOSED)

| Signal | Sign |
|---|---|
| Hit on the player | Positive |
| Catch (player defeated) | Large positive |
| Stalker stunned | Negative |
| Player completes an objective step | Negative |
| Player escapes | Large negative |
| Each second elapsed | Small negative |

- The reward may use true game state. Observations may not.
- Objective positions are randomised per run so that guarding one spot does not pay.
- **Known weakness**: this rewards efficiency, not tension or believability. The owner's ideal is tension and believability, with catching as the practical first measure. Pacing terms are post-base work.

## Training setup (PROPOSED)

- Separate training scene on a carved region of the terrain, with rendering extras and audio removed.
- Several headless instances running faster than real time.
- Episodes start as short chase-and-search scenarios and lengthen as the policy improves.
- Configuration, results and analysis live in `ml/` at the repository root; trained models are copied to `Assets/ML/Models/`.

## Evaluation (PROPOSED)

- Compare the scripted brain and the RL brain against the same bot personas and random seeds, including one persona never used in training.
- Metrics:
  - catches and hits per run;
  - time to first detection;
  - time to find the player again after losing them;
  - times stunned;
  - how far the player was pushed off their route;
  - share of runs the player wins.
- The last two reflect the owner's request for measures beyond catching.
- A small number of human runs as a final check.
- Every Stalker decision is logged so behaviour can be explained in the thesis (see [DATA_COLLECTION.md](DATA_COLLECTION.md)).

## Risks

| Risk | Mitigation |
|---|---|
| Training speed with the trainer connected is unknown | Without a trainer it is measured (stage 5e: about 208x game time per real second with 16 instances); measure again in stage 7 with ML-Agents connected |
| Long episodes with rare rewards learn slowly | Short scenarios first; intermediate rewards |
| The policy fits the bot, not people | Persona variety, held-out persona, human check |
| The policy camps the objective or the exit | Randomised objectives; inspect logged behaviour |
| A neural policy is hard to explain | Decision logging; comparison against the readable scripted brain |
| Deadline | The scripted brain on the new layers is a usable fallback if training does not converge in time |
