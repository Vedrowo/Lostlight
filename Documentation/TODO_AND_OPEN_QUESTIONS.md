# TODO and Open Questions

Last updated: 2026-11-12. Move an item to [DECISIONS.md](DECISIONS.md) when the owner answers it, and remove it from here.

## Waiting on the owner

0. **Stalker size (D38):** scale the Stalker object in `MainGame 1` to the size wanted (try about 0.65 in Play mode first). Then set Project Settings > Navigation > Agents > `Stalker` to height 3.5 times that scale and radius 0.8 times it, re-bake the Stalker surface, and run Check Navigation.

0. **Stalker modes** (D34, before stage 5): agreed; built in steps M1 to M4 ([STALKER_MODES_PLAN.md](STALKER_MODES_PLAN.md)), the owner play-tests between steps.

0. **Rocks as cover (D33):** set the layer of `SM_Rocks_03` (79, -357), `SM_Rocks_07` (79, -375) and `SM_Rocks_03 (2)` (359, -170) in `MainGame 1` to VisionObstacle (they are on Default, so they block nothing). New rocks need VisionObstacle too; the rock prefabs default to Default. Then play-test hiding behind rocks.

1. **Map remake in progress** (owner, 2026-11-17); debug flight added for testing it. Zones come after the new map. Note: in the remade map the player's spawn at the origin currently ends up below the ground surface (seen in a headless run); expected to be resolved by the remake.
   - **Stalker body risk (watch in play):** while the player's controller is disabled (journal open, cutscenes, death), a charging Stalker can shove the player through sloped terrain. Seen once in a trace before the re-bake, not since. Possible fixes: stop the Stalker short of the player, or keep the controller active while the journal is open. Owner to decide if it shows up in play.
   - Pre-existing: during the capture cutscene's drag the player's body sinks below the terrain before the teleport (seen in traces with and without the body). Hidden by the black screen; not investigated.
2. **Decide on the preserved behaviour quirks** in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md): keep, or fix (each fix changes gameplay and belongs in its own small change):
   - GameState quirks around `ChaseLost` and the remembered previous state (found in stage 1).
   - Resolved by D18: the chase can now be lost. Still open: with hearing at 50 m regardless of noise and chase speed 27 m/s, escaping is very hard in practice. Tuning is the owner's call; noise-based hearing is planned for stage 4.
   - `searchDuration` default (10 s) needs the owner's play-test judgement.
   - `stunAngle` and `stunBuildTime` are unused; the stun rule also runs while the Stalker is dormant.
3. **Approval for any enemy AI training** (D17). None may start without it.

## Game design questions still unanswered

- Bad endings: two in total, one per non-search mode?
- Daylight: what does "avoidable" mean, and does daylight restrict the Stalker to passive behaviour?
- Search mode: is "vague awareness" a deliberate hint about the player's position, or should it come only from senses?
- Sister and truck: is the sister the lost hiker; is the truck ending "leave without her"; does the ritual save her, bind the monster, or both?
- Hiding: specific objects, or simply being out of sight?
- Juke: the Stalker faking a direction, or dodging the flashlight?
- Scoring: purpose and audience.
- Intended length of a full playthrough.
- Does the Stalker only get stunned by light, or also avoid lit areas?

## AI and thesis questions

- Should the shipped game use the RL Stalker, or is comparison in a test environment enough? Owner unsure. Recommendation: the swappable brain makes either possible at no extra cost.
- Should the bot play the full game or short scenarios? Owner unsure. Recommendation: short scenarios with objectives.
- Has the supervisor accepted the planned method and evaluation as sufficient for the thesis?
- Which passive-mode actions from the notes (make noise, scare, trick) belong in the base, if any?
- Reinforcement-learning algorithm and settings.
- Log file format.

## Technical TODO before implementation

- Untested after stage 0: running a trained model in game through `com.unity.ai.inference`; training from the Editor; simulation speed under real load (stage 5).
- `SunlightControl` logs every second and `PlayerMapMarker` logs every frame; both will slow long runs and flood training logs.
- `com.unity.dt.app-ui` came in with ML-Agents and added the scripting define `APP_UI_EDITOR_ONLY` and a config entry in `EditorBuildSettings.asset`. Harmless so far; not investigated further.
- Run log limits: random seed not controlled, git commit not recorded (see [DATA_COLLECTION.md](DATA_COLLECTION.md)).
- `GameManager.stalkerPreviousState` assumes one Stalker, as the old code did.
- Remaining legacy input (pause, map, map screenshot, intro click) and the unused project-wide actions template `InputSystem_Actions.inputactions`. Moving fully to the Input System also means replacing the UI input modules; not needed for the research.
- Noise detail (4c): a footstep made while coming out of a crouch and still coasting counts as a walk step (15 m). This follows the stance rule; change it only if it feels unfair in play.
- Stalker noise radii (footsteps 20 m, 35 m when chasing; scream 100 m) are PROPOSED; they matter once the Player AI listens (stage 6).
- Look speed is mouse delta times frame time (kept from the original), so it depends on frame rate. Changing it is a gameplay decision.
- Stage 4 should introduce one interaction system on the player (hiding spots and ritual items need it). Today `Book` and `EscapeCar` each check range and view themselves, and both can trigger on the same press.
- The `input` trace shows the player stopping after 1.7 m when walking forward from the spawn; it is most likely an object in front of the spawn. Not investigated.
- Decide whether `Documentation/` and `AGENTS.md` should be committed (both are currently untracked in git).

## Risks

| Risk | Where discussed |
|---|---|
| Scope: a game, a bot and an RL enemy in two months | [IMPLEMENTATION_ROADMAP.md](IMPLEMENTATION_ROADMAP.md) |
| Training may not converge in time | [MACHINE_LEARNING.md](MACHINE_LEARNING.md), fallback is the scripted brain |
| The trained Stalker fits the bot, not people | [PLAYER_AI_DESIGN.md](PLAYER_AI_DESIGN.md) |
| Reward favours efficient killing over tension | [MACHINE_LEARNING.md](MACHINE_LEARNING.md) |
| Refactoring `StalkerMove` breaks the existing game | [PLANNED_ARCHITECTURE.md](PLANNED_ARCHITECTURE.md) |
| No automated tests; all verification is manual play-testing | [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md) |
| Open terrain may offer too few meaningful player choices | Needs level work in the training area |
| ML-Agents receives infrequent updates | [MACHINE_LEARNING.md](MACHINE_LEARNING.md) |
