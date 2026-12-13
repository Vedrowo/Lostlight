# Implementation Roadmap

Status: **APPROVED** (D16). Stages 0 to 4 are done (stage 4, with 4h Stalker modes and the day and night rework, closed by the owner 2026-11-29). Next: stage 5, on the owner's instruction. Wait for the owner's instruction before starting each stage.

Update the Status line of each stage as work progresses. New file names below are suggestions; paths follow [PLANNED_ARCHITECTURE.md](PLANNED_ARCHITECTURE.md).

## Development order (D17)

| Phase | Stages | Content |
|---|---|---|
| Tooling check | 0 | Prove the ML tools work. **No AI training.** |
| 1. Game | 1 to 4 | Mechanics, environment, Stalker architecture, player interaction |
| 2. Simulation | 5, 6 | Training environment and Player AI |
| 3. Enemy AI design | Start of 7 | Final observations, actions, decision architecture, training configuration |
| 4. Training | Rest of 7, then 8 | **First real enemy AI training. Requires the owner's explicit approval.** |

**No enemy AI training happens before stage 7, and stage 7 training starts only on the owner's explicit approval.** The stage 0 smoke test shows that the tools work, not that the game is ready.

## Dependency overview

```
0 Tooling test ───────────────────────────────────────┐
1 Foundations ─► 2 Stalker layers ─┐                  │
3 Input source ────────────────────┼─► 4 Mechanics ─► 5 Training scene ─► 6 Bot ─► 7 RL brain ─► 8 Evaluation
                                   └──────────────────────────────────────┘
```

Stages 0, 1 and 3 have no dependencies and can be done in any order. Stages 0 to 8 are the two-month base.

## Stage 0: Tooling feasibility test (tooling only, no AI training)

- **Purpose**: confirm the ML tools work with this project. It does **not** train the Stalker or any game AI.
- **Work**: add `com.unity.ml-agents` to `Packages/manifest.json`; set up Python 3.10 with `mlagents` 1.1.0; run one short session of a throwaway agent to confirm Unity and Python communicate; measure how fast a headless `MainGame` build can simulate.
- **Files**: `Packages/manifest.json`, `Packages/packages-lock.json`, `.gitignore`, `Assets/ML/Smoke/` (throwaway agent and scene), `Assets/Scripts/Sim/SimSpeedProbe.cs`, `Assets/Scripts/Sim/Editor/SimToolsMenu.cs`, `ml/config/smoke_test.yaml`.
- **Depends on**: nothing.
- **Result**: see "Stage 0 results" in [MACHINE_LEARNING.md](MACHINE_LEARNING.md).
- **Status**: **Done 2026-11-12**, as a tooling check. Compatibility, communication, a minimal session and idle-scene speed are confirmed. Still untested: in-game inference, Editor training, speed under real load. Not yet checked by the owner: that `MainGame` still opens and plays normally in the Editor with the package added.

## Stage 1: Foundations

- **Work**:
  - Convert the four non-UTF-8 scripts to UTF-8.
  - Add the run logger.
  - Make the Stalker raise events (spotted player, lost player, stunned, recovered, hit, caught); `GameManager` subscribes and sets `GameState` as before.
- **Files changed**: `StalkerMove.cs`, `GameManager.cs`, `PlayerMovement.cs`, `PlayerHealth.cs`, `FlashlightController.cs`, `EscapeCar.cs`, `Book.cs`, `SunlightControl.cs` (encoding only). **New**: `Assets/Scripts/Sim/RunLog.cs`, `Assets/Scripts/Sim/RunLogSampler.cs`, `Assets/Tests/Editor/StalkerSignalStateTests.cs`, `Assets/Tests/Editor/RunLogTests.cs`.
- **Depends on**: nothing.
- **Result**: identical gameplay; each play session produces a log file ([DATA_COLLECTION.md](DATA_COLLECTION.md)).
- **Verify**: play the game from menu to escape and to death. Ambience changes, the day/night shift and the capture cutscene behave as before. The log contains the expected events.
- **Status**: **Done 2026-11-12, approved by the owner.**
  - Done: compiles with no errors.
  - Done: 4 EditMode tests pass, including a comparison of the moved state logic against the old logic over 15,000 random steps.
  - Done: a headless `MainGame` build ran and wrote a valid log, with no exceptions.
  - Not done: an interactive play-through. The headless run had no player input, so chase, capture, stun, death and escape have not been exercised in the real scene.

## Stage 2: Stalker layers

- **Work**: split `StalkerMove` into perception, memory, state management, a brain interface and actions. Port today's logic into the scripted brain. Keep the `StalkerMove` class and its serialized fields.
- **Files changed**: `Assets/Scripts/StalkerMove.cs`. **New**: `Assets/Scripts/AI/Stalker/StalkerPerception.cs`, `StalkerMemory.cs`, `StalkerState.cs`, `StalkerActions.cs`, `IStalkerBrain.cs`, `ScriptedStalkerBrain.cs`; equivalence harness `Assets/Scripts/Sim/StalkerTraceHarness.cs` and `ml/run_stalker_trace.sh`.
- **Depends on**: 1.
- **Result**: same behaviour, new structure. (The earlier plan to log brain decisions moved to stage 7: the scripted brain makes no discrete decisions beyond the transitions already logged.)
- **Verify**: deterministic trace before and after; play-test checklist covering dormant activation, patrol, chase, attack, first-catch cutscene, later hits, stun and recovery.
- **Status**: **Done 2026-11-12, play-tested by the owner** (catch animation and recovery, damage and death confirmed working).
  - Done: compiles; the 4 EditMode tests pass.
  - Done: a 3,000-frame deterministic `MainGame` trace (activation, chase, catch and cutscene, stun, recovery, hits, death) is byte-identical to the stage-1 baseline.
  - Not done: interactive play. Sight activation was not exercised.
  - Follow-up (D18, owner request): the chase can now be lost. The default trace is still byte-identical to the baseline; a new "lose" trace shows detection, `ChaseLost` after 2.5 s, a 10 s search, `SearchEnded` and return to patrol, with `GameState` back to Exploration.

## Stage 3: Input source

- **Work**: an input layer every player script reads from, with a human source on the Input System (D19, reproducing the previous legacy controls) and a code-driven source for the Player AI. K debug key limited to development builds (D20).
- **Files changed**:
  - `PlayerMovement.cs`: reads the router and adds it at runtime; key-binding fields removed.
  - `PlayerCam.cs`, `FlashlightController.cs`.
  - `Book.cs` and `EscapeCar.cs`: interact; binding fields and the unused `exitKey` removed.
  - `PlayerHealth.cs`: K via the Input System, Editor and development builds only.
  - `Sim/RunLog.cs`: `player_type` from the source.
  - `Sim/Editor/SimToolsMenu.cs`: mouse-scale menu item.
- **New files**:
  - `Assets/Scripts/Player/Input/` (`PlayerInputFrame`, `IPlayerInputSource`, `KeyboardMouseInputSource`, `ScriptedInputSource`, `PlayerInputRouter`).
  - `Sim/MouseScaleProbe.cs`.
  - `Assets/Tests/Editor/PlayerInputTests.cs`.
  - The `input` and `keys` scenarios in `Sim/StalkerTraceHarness.cs`.
- **Depends on**: nothing.
- **Result**: the game plays as before with keyboard and mouse; code can play through the same controller.
- **Verify**: play-test movement, sprint and stamina, crouch, jump, mouse look and sensitivity sliders, flashlight, journal, truck, pause; K only in the Editor.
- **Status**: **Done 2026-11-13, play-tested and confirmed by the owner.**
  - Done: compiles; 10 EditMode tests pass.
  - Done: the default and lose Stalker traces are byte-identical to before.
  - Done: the `keys` trace (virtual keyboard and mouse through the Input System) is byte-identical to the `input` trace (scripted source) over 1,000 frames.
  - Not done: real keyboard, mouse and gamepad hardware; mouse sensitivity scale versus legacy unconfirmed (measuring tool provided).

## Stage 4: Mechanics

- **Work**:
  - Noise events; Stalker hearing uses them, so a silent player is no longer detected by distance alone.
  - Zones over the play area.
  - Hiding spots.
  - Ritual: three items from six spawn points, one site, unlocking the truck (D15).
  - Flashlight battery (D14).
- **Files**: new files under `Assets/Scripts/Mechanics/` and `Assets/Scripts/Sim/`; `FlashlightController.cs`, `PlayerMovement.cs` (footstep noise), `EscapeCar.cs` (unlock condition), Stalker senses; `MainGame.unity` for placed objects and UI.
- **Depends on**: 2, 3.
- **Result**: the new mechanics are playable by a human and visible in the log.
- **Verify**: play-test each mechanic. Stand still near the Stalker out of sight and confirm no detection. Confirm the stun can no longer be repeated without limit.
- **Risk**: this is the largest design stage and the one most likely to overrun. The hearing change alters the feel of the existing game and needs tuning.
- **Detailed plan**: [STAGE4_PLAN.md](STAGE4_PLAN.md). It adds an interaction system, navigation housekeeping, a Stalker agent size and a patrol rework, splits the work into steps 4a to 4g, and lists the map work for the owner.
- **Status**: **Done 2026-11-29, closed by the owner.** Plan agreed (D21 to D27). Steps 4a to 4g done 2026-11-13 to 2026-11-24 (4g play-tested 2026-11-27); then the Stalker modes (4h, below), the day and night rework (DAY_NIGHT_PLAN.md, D41, D44) and the play-test follow-ups (D38 to D40, D42, D43). The owner fixed the navigation problems after the last re-bake (2026-11-29). Open: the owner's play-test of D43.

## Stage 4h: Stalker modes (D34, before stage 5)

- **Plan**: [STALKER_MODES_PLAN.md](STALKER_MODES_PLAN.md). Neutral, Passive and Active modes with their own moves; active from the start.
- **Status**: **Done 2026-11-29, closed by the owner.** Plan agreed 2026-11-26 (D34); steps M1 (modes as labels), M2 (no dormancy) and M3 (Passive mode) done 2026-11-26; M4 (tuning and a full play-test) done 2026-11-28, play-tested by the owner. Later additions: the stun evade (D42, play-tested 2026-11-29) and Investigate and Search on patrol (D43, waiting for the owner's play-test).

## Stage 5: Training scene and episode manager

- **Plan**: [STAGE5_PLAN.md](STAGE5_PLAN.md) (D45: the training scene loads the real map in training mode; in-place resets; full rules).
- **Work**: create `Assets/Scenes/TrainingArena.unity` (since D45 it loads `MainGame 1` instead of a carved region); the episode manager resets and randomises runs and ends them on catch, escape or timeout; training mode skips `CaptureSequence`, the death screen and the quit in `EscapeCar`, and keeps `PauseMenu` from changing the time scale.
- **Files**: new scene; new `Assets/Scripts/Sim/EpisodeManager.cs`; `GameManager.cs`, `CaptureSequence.cs`, `EscapeCar.cs`, `PlayerHealth.cs`, `PauseMenu.cs`.
- **Depends on**: 2, 4.
- **Result**: runs repeat automatically without input, at accelerated speed.
- **Verify**: several hundred consecutive runs with the scripted Stalker and a stationary player, with no errors and one log per run. Re-measure simulation speed under this real load (stage 0 measured an idle scene only). `MainGame` still plays normally.
- **Status**: **Done, closed by the owner 2026-12-05.** Plan agreed 2026-12-02 (D45); step 5a (training mode) done and verified on a copy 2026-12-02, checked by the owner 2026-12-02; step 5b (in-place reset, episode manager) done and verified on a copy 2026-12-02, accepted by the owner 2026-12-04 (D46); step 5c (starts, presets, idle and wander players) done and verified on a copy 2026-12-04, checked by the owner 2026-12-04; step 5d (training scene, build, launch script) done and verified on a copy 2026-12-04, checked by the owner 2026-12-04; step 5e (verification: 464 episodes, idle and wander, no errors, one log each; speed measured) done 2026-12-04, results in STAGE5_PLAN.md section 7. Closed by the owner 2026-12-05.

## Stage 6: Player bot

- **Plan**: [STAGE6_PLAN.md](STAGE6_PLAN.md) (D47, 2026-12-05: accepted with the recommended answers).
- **Work**: bot senses, memory, rule-based decisions, navigation to input, and the personas.
- **Files**: new files under `Assets/Scripts/AI/PlayerBot/`.
- **Depends on**: 3, 4, 5.
- **Result**: the bot completes and fails runs against the scripted Stalker in a believable way.
- **Verify**: watch runs of each persona; logs show measurably different behaviour per persona; win rate is neither near 0% nor near 100%.
- **Status**: In progress. Planned 2026-12-05 (D47); step 6a (senses, memory, overlay) done and verified headless on a copy 2026-12-05 (STAGE6_PLAN.md section 7); step 6b (objective loop and driver) done and verified headless on a copy 2026-12-06; reworked after the owner's check into a first-time player (D48, 2026-12-06), verified headless, waiting for the owner's next check; step 6c (reactions to the Stalker) done and verified headless on a copy 2026-12-06, waiting for the owner's check.

## Stage 7: RL brain and first real enemy AI training

- **Gate**: the design half (observations, actions, rewards, configuration) can proceed once stages 1 to 6 are done. **Training runs start only on the owner's explicit approval (D17).**
- **Work**: the RL brain (observations, action masking, rewards); training configuration; first training runs; import the trained model.
- **Files**: new files under `Assets/Scripts/AI/Stalker/`; `ml/` configuration; `Assets/ML/Models/`.
- **Depends on**: 0, 5, 6.
- **Result**: a trained model that plays without obviously degenerate behaviour such as standing still or guarding one spot.
- **Verify**: training curves improve; watch the model play in the training scene and in `MainGame`.
- **Fallback**: if training does not converge in time, the scripted brain on the new layers remains the playable Stalker and tuning continues after the base.
- **Status**: Not started.

## Stage 8: Evaluation

- **Work**: batch-run both brains against all personas, including the held-out one, on fixed seeds; analysis scripts producing the metrics in [MACHINE_LEARNING.md](MACHINE_LEARNING.md).
- **Files**: `ml/` analysis scripts; small additions to the episode manager for batch runs.
- **Depends on**: 7.
- **Result**: comparison tables and figures for the thesis.
- **Verify**: re-running the same seeds reproduces the same numbers for the scripted brain.
- **Status**: Not started.

## After the base

- Reward tuning for tension and believability.
- Human test runs.
- Deferred design ideas: sanity, hallucinations, endings, daylight gating, scoring (see [GAME_DESIGN_NOTES.md](GAME_DESIGN_NOTES.md)).

## Rough time split

| Weeks | Stages |
|---|---|
| 1 to 2 | 0, 1, 2, 3 |
| 3 to 4 | 4, 5 |
| 5 to 6 | 6, start of 7 |
| 7 | 7, 8 |
| 8 | Buffer and writing |

## Rules for every stage

- `Assets/Scenes/MainGame.unity` must remain playable at the end of each stage.
- Nothing is reported as working until tested in the Unity Editor. There are no automated tests; verification is manual unless tests are added.
- Update [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md) and the stage Status when a stage lands.
