# TODO and Open Questions

Last updated: 2026-11-12. Move an item to [DECISIONS.md](DECISIONS.md) when the owner answers it, and remove it from here.

## Waiting on the owner

0. **Candle lamps (D47, 2026-12-05):** the owner hangs lamps in the trees near the candle spots, lit only near the candles in the run. Add `GuideLamp` to each lamp object (it links the nearest candle by itself; check the yellow gizmo line points at the right candle). In Play mode the lamps near candles that are not in the run stay dark, and a lamp goes out when its candle is picked up. Tell the agent when the lamps are in the scene.
0. **Zones were switched off in `MainGame 1` (found 2026-12-04):** the parent object `Zones` had been inactive since it was added (commit a528745), so no zone existed at runtime and the Stalker's zone patrol (D27) fell back to its patrol points. DONE: switched on by the owner 2026-12-04. VERIFIED the same day in a build of the owner's scene: the samples carry `p_zone` and the Stalker patrols by zone (`camp_tunnel`, `central_woods`, ...). The Stalker's patrol in the game changes with this, so trace baselines recorded before it no longer apply.
0. **Stalker size (D38):** done by the owner 2026-11-27 (scale 0.65, `Stalker` agent type resized, re-baked). Play-tested by the owner 2026-11-28 and working: blinding it up close (D38 amendments), the footsteps (D35), the candle pings and endgame hunt (D39), creeping and its sounds, passing-spot checks, the hit pause and the flashlight beam (D40). Follow-up from that play-test: it could be blinded from behind, so since 2026-11-28 it must face the light (D38).

0. **Investigate and Search on patrol (D43, 2026-11-29):** built; waiting for the owner's play-test (make a noise far from a patrolling Stalker without being seen: it should walk to the spot, search around it for about 15 s, then patrol on).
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

- **Creeping sounds (2026-11-27):** DONE. The owner added two clips to `StalkerMove.creepSounds` in `MainGame 1` (2026-11-29).

- **Navigation after a fresh bake (2026-11-27):** DONE. The owner fixed the Check Navigation problems (`Point22`, `Point27`, `candle_1`, the point inside a trunk after the tree scaling) on 2026-11-29.

- **Day and night transition (2026-11-28):** DONE. L1 to L5 finished and closed by the owner 2026-11-29 (D44).

- **Horror atmosphere and later start (owner's request, 2026-12-10):** waiting for the owner's check. Add an empty object with `HorrorAtmosphere` and `GroundMist` to `MainGame 1`, set `GameManager.explorationStartTime` to 17 there, then check the Console and tune in Play mode (see CURRENT_ARCHITECTURE.md, Scripts). OPEN: the later start leaves about 40 in-game minutes instead of about 4 hours 40 minutes before the sight ranges start to fall towards the night range (35 m, from about 17:40, BotSight), so bot and Stalker runs recorded with a 13:00 start are not comparable with new ones.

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
- Should the bot play the full game or short scenarios? DECIDED (D47, 2026-12-05): the full game; scenario presets in stage 7 if needed.
- Has the supervisor accepted the planned method and evaluation as sufficient for the thesis?
- Which passive-mode actions from the notes (make noise, scare, trick) belong in the base, if any?
- Reinforcement-learning algorithm and settings.
- Log file format.

## Technical TODO before implementation

- Untested after stage 0: running a trained model in game through `com.unity.ai.inference`; training from the Editor; simulation speed under real load (stage 5).
- Console logging during long runs: DONE. `SunlightControl` only logs when `debugLog` is ticked (since L2); `PlayerMapMarker` is switched off (2026-11-29, owner: the map is still the old map; reworked after the ML stages).
- `com.unity.dt.app-ui` came in with ML-Agents and added the scripting define `APP_UI_EDITOR_ONLY` and a config entry in `EditorBuildSettings.asset`. Harmless so far; not investigated further.
- Run log limits: random seed not controlled in the game (training episodes are seeded since 5b), git commit not recorded (see [DATA_COLLECTION.md](DATA_COLLECTION.md)).
- DECIDED (D46, 2026-12-04): the PhysX difference between a reset and a fresh load is accepted; Enhanced Determinism is not used.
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
