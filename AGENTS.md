# Lostlight - Project Instructions

This file is the entry point for any coding agent. Read it first, then follow the reading order below. Do not rely on earlier conversations; everything needed is in the repository.

## What this project is
- A first-person 3D horror game in Unity, and the practical part of a diploma thesis on intelligent enemy AI.
- The enemy is "the Stalker". Its perception and decision-making are the research subject.
- Unity version: 6000.3.2f1 (Unity 6.3).
- Render pipeline: Universal Render Pipeline (URP) 17.3.0.
- Main game scripts are in Assets/Scripts. Other project scripts exist in Assets/Scenes.
- Packages include Input System, AI Navigation, Timeline, TextMesh Pro, and Unity Test Framework.

## Current objectives
- Build, in about two months from 2026-11-12, a working base: a restructured Stalker, an autonomous player bot, run logging, a reinforcement-learning Stalker brain, and a comparison against the scripted Stalker.
- **Current phase: stage 5 (training scene and episode manager) is done (closed by the owner 2026-12-05); stage 6 (player bot) is in progress: steps 6a (senses and memory), 6b (objective loop and driver, reworked 2026-12-06 into a first-time player, D48) and 6c (reactions to the Stalker) are done (the owner called the base done 2026-12-08); step 6d (personas) is built and waits for the owner's check; later steps start on the owner's instruction (Documentation/STAGE6_PLAN.md). Open from stage 4: the owner's play-test of D43 (Investigate and Search on patrol). The owner edits the map and scene; agents implement systems, state exact map requirements, and do not edit the main scene while the owner may have it open.**
- **Never start training of the enemy AI without the owner's explicit approval** (Documentation/DECISIONS.md, D17). Real training belongs to roadmap stage 7, after the game, Player AI and training environment are complete. Tooling checks with the throwaway smoke-test agent are not enemy AI training.

## Documentation
All documentation is in `Documentation/`. Read in this order:
1. `Documentation/PROJECT_OVERVIEW.md` - purpose, constraints, status labels, file map.
2. `Documentation/DECISIONS.md` - what has actually been decided, and why.
3. `Documentation/TODO_AND_OPEN_QUESTIONS.md` - what is unresolved, and the risks.
4. `Documentation/CURRENT_ARCHITECTURE.md` - what exists in the code today.
5. `Documentation/PLANNED_ARCHITECTURE.md` - the proposed design and affected files.

Read when relevant to the task:
- `Documentation/ENEMY_AI_DESIGN.md`, `PLAYER_AI_DESIGN.md`, `MACHINE_LEARNING.md`, `DATA_COLLECTION.md`
- `Documentation/IMPLEMENTATION_ROADMAP.md` - stages and dependencies (draft).
- `Documentation/GAME_DESIGN_NOTES.md` - the owner's original design ideas.

## Architectural constraints
- The Stalker's decision step must stay swappable: scripted and learned brains share identical senses, memory and actions.
- Neither the Stalker nor the player bot may read the other's true state for decisions. Both perceive through the shared sensing rules. Rewards and logs may use true state.
- The player bot must drive the same player controller a human uses.
- The real game (Assets/Scenes/MainGame 1.unity, the main scene since 2026-11-17; MainGame.unity is the old map) must remain playable after every change. Training-only behaviour belongs behind a training mode or in the training scene.
- Game mechanics must not be compromised to make the AI easier to build.

## Current priorities
1. Resolve the items under "Waiting on the owner" in `Documentation/TODO_AND_OPEN_QUESTIONS.md`.
2. Then follow `Documentation/IMPLEMENTATION_ROADMAP.md` in order, from stage 1, one stage at a time on the owner's instruction.

## Documentation rules
- Update the documentation in the same change as the code or decision it describes.
- Mark every statement with its status: VERIFIED, DECIDED, PROPOSED or OPEN (defined in PROJECT_OVERVIEW.md).
- Never record an assumption or a proposal as a fact or a decision.
- Only the owner's agreement moves an item into DECISIONS.md.
- Keep each fact in one file and link to it; do not duplicate.
- When code changes, update CURRENT_ARCHITECTURE.md and the Status column of the roadmap.

## How to work
- Before changing code, inspect the relevant scripts and their callers.
- Understand existing behavior before proposing a rewrite.
- Prefer small, focused changes over broad refactors.
- Follow the project's existing naming, formatting, and coding conventions.
- Check for existing systems before creating duplicate managers or components.
- When changing a method or class, check for references elsewhere in the project.
- Explain which files you intend to change and why.

## Unity-specific rules
- Preserve existing .meta files and asset GUIDs.
- Do not rename, move, or delete assets unless explicitly requested.
- Do not edit Library, Temp, Obj, or other generated Unity folders.
- Do not modify package files or third-party asset code unless explicitly requested.
- Respect assembly definition boundaries.
- Preserve serialized fields and public APIs where possible to avoid breaking Inspector references.
- Check scene, prefab, and Inspector dependencies before changing serialized data.
- Player character input goes through `PlayerInputRouter` (Assets/Scripts/Player/Input). Do not read keys, the mouse or gamepads for character actions anywhere else; add new actions to `PlayerInputFrame` and to every source. Human bindings are Input System actions defined in `KeyboardMouseInputSource` (D19). New input code uses the Input System, not the legacy `Input` class.
- Input System actions do not run outside Play mode, so test human input with the `keys` trace scenario (`TRACE_SCENARIO=keys ml/run_stalker_trace.sh`), not EditMode tests.
- The Player AI must control the player only through an `IPlayerInputSource`, never by moving the player or calling player scripts directly.
- Anything the player can use goes through the interaction system: derive from `Interactable` (Assets/Scripts/Interaction); do not read the Interact action directly.
- Anything that should be audible to the AIs is emitted with `NoiseSystem.Emit` (Assets/Scripts/Noise); anything that hears uses `NoiseHearing`. Never let an AI hear by reading distances or another character's state (D22).
- Map areas are labelled with `Zone` components (Assets/Scripts/Zones); look them up with `ZoneRegistry`. Zones never reveal where the other character is. After zone edits run `Lostlight > Map > Check Zones`. Places a new player would want to look at (bridges, tunnel mouths, buildings) carry a `Landmark` component (Assets/Scripts/Zones), which only the player bot reads. Tick `lit` on a landmark that is a light staying on (seen from lantern range); a lamp that marks a candle is a `GuideLamp` instead.
- Sight looks at the player's body points (`PlayerMovement.SightEyePoint`, `SightTorsoPoint`, D33); obstacles that should give cover go on layer VisionObstacle.
- Hiding goes through `HidingSpot` and `PlayerHiding` (Assets/Scripts/Hiding, D31). The Stalker learns about hiding only through `StalkerPerception` (hiding is a sight rule); never let a brain read `PlayerHiding` directly.
- The ritual goes through `RitualSite` and `RitualCandle` (Assets/Scripts/Ritual, D32). The exorcism is a game rule applied with `StalkerMove.Exorcise`; brains never call it.
- Painted terrain trees are not in the NavMesh bake by themselves: after painting trees run `Lostlight > Map > Create Tree NavMesh Blockers`, then re-bake both surfaces. Hand-placed trees block through a NavMeshModifierVolume in their prefabs (the LOD billboards are ignored); a new tree prefab needs the same.
- After map or NavMesh changes, run `Lostlight > Map > Check Navigation`; new Stalker destinations (hiding-spot search points, ritual spawns) must be added to that check.
- Keep solutions compatible with URP.
- Keep all scripts UTF-8.
- The main scene is `Assets/Scenes/MainGame 1.unity` (owner's remade map, 2026-11-17); the menu loads it and it replaces `MainGame.unity` in the build list. Its NavMesh is baked by the owner (expected in `Assets/Scenes/MainGame 1/`, one surface per agent type: Humanoid and `Stalker`). The old `MainGame.unity` keeps its NavMesh in `Assets/Scenes/MainGame/`. `Assets/_Recovery/` holds old recovered scenes only; leave it to the owner.
- Walkable surfaces must be on layer WhatIsGround: the player's ground check (and so walking, jumping and slopes) only counts that layer.
- Log important gameplay events through `RunLog` (Assets/Scripts/Sim/RunLog.cs); add new event types to the catalogue in Documentation/DATA_COLLECTION.md.
- The Stalker must not write `GameState` directly; `StalkerState` raises a `StalkerSignal` and `GameManager` decides.
- Stalker code is layered in Assets/Scripts/AI/Stalker (perception, memory, state, brain, actions; see Documentation/CURRENT_ARCHITECTURE.md). Keep each responsibility in its layer, and keep the serialized fields on `StalkerMove`.
- After any change that should not alter Stalker behaviour, record a trace with `ml/run_stalker_trace.sh` and compare it byte-for-byte with one recorded before the change.
- Run the EditMode tests in Assets/Tests/Editor after changing Stalker signals, GameManager state handling or the run log.
- Training environment runs (scripted Stalker against a throwaway player, stage 5d): `ml/run_training_env.sh`; logs go to `ml/runs/training/`. With the Editor open, set `TRAINING_PROJECT` to a synced copy.
- Gameplay timers use `EpisodeClock.Now`, not `Time.time` (stage 5b). A component that keeps state during a run implements `IEpisodeReset` (Assets/Scripts/Sim) so training episodes can reset in place; after such changes run the `reset` trace scenario (`TRACE_SCENARIO=reset`) and check that its episodes 2 and 3 are identical.

## Testing and verification
- After code changes, check for compile errors and obvious missing references.
- Use Unity Test Framework tests when relevant.
- Do not claim that a change works in Unity until it has actually been tested.
- If Unity Editor testing is needed, explain exactly what I should verify.

## Communication
- Ask before making destructive or large-scale changes.
- State assumptions when project behavior is unclear.
- For multi-file changes, explain the role of each changed file.
- Do not invent project architecture or assume a system exists without inspecting it.
