# TODO and Open Questions

Last updated: 2026-11-12. Move an item to [DECISIONS.md](DECISIONS.md) when the owner answers it, and remove it from here.

## Waiting on the owner

0. **Stalker size (D38):** done by the owner 2026-11-27 (scale 0.65, `Stalker` agent type resized, re-baked). Play-tested by the owner 2026-11-28 and working: blinding it up close (D38 amendments), the footsteps (D35), the candle pings and endgame hunt (D39), creeping and its sounds, passing-spot checks, the hit pause and the flashlight beam (D40). Follow-up from that play-test: it could be blinded from behind, so since 2026-11-28 it must face the light (D38).

0. **Stun evade (D42, 2026-11-28):** DONE, play-tested by the owner 2026-11-29 (they set `stunMaxDistance` to 15 m in the scene).
0. **Stalker modes** (D34, before stage 5): agreed; built in steps M1 to M4 ([STALKER_MODES_PLAN.md](STALKER_MODES_PLAN.md)), the owner play-tests between steps.


1. **Map remake in progress** (owner, 2026-11-17); debug flight added for testing it. Zones come after the new map. Note: in the remade map the player's spawn at the origin currently ends up below the ground surface (seen in a headless run); expected to be resolved by the remake.
   - **Stalker body risk (watch in play):** while the player's controller is disabled (journal open, cutscenes, death), a charging Stalker can shove the player through sloped terrain. Seen once in a trace before the re-bake, not since. Possible fixes: stop the Stalker short of the player, or keep the controller active while the journal is open. Owner to decide if it shows up in play.
   - Pre-existing: during the capture cutscene's drag the player's body sinks below the terrain before the teleport (seen in traces with and without the body). Hidden by the black screen; not investigated.
2. **Decide on the preserved behaviour quirks** in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md): keep, or fix (each fix changes gameplay and belongs in its own small change):
   - GameState quirks around `ChaseLost` and the remembered previous state (found in stage 1).
   - Resolved by D18: the chase can now be lost. Still open: with hearing at 50 m regardless of noise and chase speed 27 m/s, escaping is very hard in practice. Tuning is the owner's call; noise-based hearing is planned for stage 4.
   - `searchDuration` default (10 s) needs the owner's play-test judgement.
   - `stunAngle` and `stunBuildTime` are unused; the stun rule also runs while the Stalker is dormant.
3. **Approval for any enemy AI training** (D17). None may start without it.

- **Flashlight up close, still failing (owner play-test 2026-11-27):** DONE (play-tested 2026-11-28). VERIFIED from run `20261127-183915`: after the first hit the owner aimed 26 to 65 degrees up at 2 to 5 m, while the beam only tests body points up to `EyeHeightWorld` (2.6 m); the model is about 6.4 to 6.7 m tall in its animations (baked mesh, `MainGame 1`). With points up to 6.6 m, 10 of 11 of those samples would have been lit. Fixed (D38 second amendment: the whole model counts, and a 1 s pause after a hit); waiting for the owner's play-test.
- **Scripted Stalker checks nearby bushes (owner's to-do, 2026-11-27):** DONE (play-tested 2026-11-28). Give the current (scripted) Stalker a chance to check a hiding spot it passes close to, even without a reason to suspect it. Implemented 2026-11-27 (patrol and search, 12 m, 30 %, once per spot per 120 s; PROPOSED values, see CURRENT_ARCHITECTURE.md); waiting for the owner's play-test.

- **Creeping sounds (2026-11-27):** OPEN. `StalkerMove.creepSounds` is empty: branch-snap and leaf-rustle clips are needed (there are none in Assets/Audio); until then a low-pitched footstep clip stands in.

- **Navigation after a fresh bake (2026-11-27):** OPEN. Re-baking the current `MainGame 1` on a copy (before any tree scaling) gives three Check Navigation problems: `Point22` not on the Stalker NavMesh, `Point27` and `candle_1` not reachable from the Stalker's start. Run Check Navigation on the owner's own bake to see whether they are real. After Scale Trees Up, `Point19` also needs moving off a trunk.

- **Day and night transition (2026-11-28):** OPEN. Target look decided (D41); L1 to L4 done 2026-11-28 and waiting for the owner's check; L5 (tuning) in [DAY_NIGHT_PLAN.md](DAY_NIGHT_PLAN.md) wait for the go-ahead.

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
