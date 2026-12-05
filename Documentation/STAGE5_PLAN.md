# Stage 5 Plan: Training Scene and Episode Manager

Status: **DECIDED** (D45, 2026-12-02): the owner chose the recommended answer to every question in section 6. **Stage 5 done, closed by the owner 2026-12-05** (results in section 7). Values marked PROPOSED stay tunable. Roadmap entry: [IMPLEMENTATION_ROADMAP.md](IMPLEMENTATION_ROADMAP.md), stage 5.

## 1. Goal

Runs of the game repeat by themselves, without a human, faster than real time, each one logged, so that stage 6 (player bot) and stage 7 (RL Stalker) have an environment to run in. No learning happens in this stage and nothing connects to ML-Agents yet (D17).

Done when (roadmap "Verify"): several hundred consecutive episodes with the scripted Stalker and a simple player run without errors, one run log per episode; the achievable speed is measured under this real load; `MainGame 1` still plays exactly as before.

## 2. What exists today (VERIFIED, 2026-12-02)

- A run starts in `GameManager.Start` (`RunLog.BeginRun`) and ends only when the scene unloads or the game quits (DATA_COLLECTION.md).
- A **catch** (`StalkerSignal.PlayerCaught`) plays `CaptureSequence`: a coroutine of several seconds (fade, drag to a wake point, the clock set to 20:00). Hits after that cost health (`PlayerHealth`, 3); at 0 the player dies and a death screen offers Try again (scene reload).
- **Escape** (`EscapeCar`, after the ritual) fades to credits and calls `Application.Quit`.
- `PauseMenu` sets `Time.timeScale` to 0 and 1, which would fight a training time scale.
- `GameManager.Start` sets the clock to `explorationStartTime` and caps it at `explorationMaxTime` until the first catch.
- The ritual draws its candles from a seed (`-ritualSeed`); `StalkerTraceHarness` already runs `MainGame 1` headless and deterministically (fixed frame time, fixed `Random` seed) from the command line, and `SimSpeedProbe` measures the time scale (stage 0: 100x reached in an idle scene).
- Nothing in the game can be reset in place: every system sets itself up in `Awake`/`Start`.

## 3. Proposed design

### 3.1 The training scene (owner's choice needed, Q1)

D13 decided a separate scene on a carved region of the terrain. Since then the owner remade the map, the play area is already the ~200 × 200 m core (D26), and the map keeps changing. A carved copy would go stale with every map edit and would need its own NavMesh, zones, hiding spots and ritual spots.

**Recommended (amends D13):** `Assets/Scenes/TrainingArena.unity` is a small scene that holds only the training setup (episode manager, training settings, a camera for watching) and loads `MainGame 1` additively with the training mode on. The Stalker trains on the real map, always matching the owner's latest edits, and the evaluation (stage 8) runs on the same map players see. Audio, post-processing, volumetric clouds and fog, and the night sky are switched off in training mode (headless runs render nothing anyway). If the full map proves too slow, a bounding area (a `Zone` set marked "training") can keep starts and objectives inside the core without copying the map.

**Alternative (D13 as written):** a carved copy of the core region as its own scene, maintained by the owner.

### 3.2 Training mode

A single switch, `TrainingMode.IsOn` (set by the training scene or the `-training` command-line flag), checked in the few places where the game flow must differ. With it off, nothing changes; this is verified with the Stalker traces (byte-identical).

| Where | Game | Training mode |
|---|---|---|
| `CaptureSequence` | Cutscene: fade, drag, wake at the wake point, clock 20:00 | Same effects applied instantly (teleport to the wake point, clock, state), no fade or drag (D45: play continues) |
| `PlayerHealth.Die` | Death screen, Try again reloads the scene | Reports the death to the episode manager; no screen |
| `EscapeCar` | Credits, then `Application.Quit` | Reports the escape to the episode manager; no credits, no quit |
| `PauseMenu` | Esc pauses (time scale 0) | Inert; the episode manager owns `Time.timeScale` |
| Audio | On | Paused (`AudioListener.pause`) |
| Post-processing, sky extras | On | Unchanged (5a, 2026-12-02): headless runs render nothing, so they cost nothing there, and they help when watching in the Editor |
| Debug `Debug.Log` spam (stun, hits) | On | Off (`Debug.unityLogger.filterLogType` Warning: warnings and errors stay) |

### 3.3 Episodes and resets (owner's choice needed, Q2)

`Assets/Scripts/Sim/EpisodeManager.cs` runs the loop: **reset → run → end (reason) → log → reset**.

**Recommended: reset in place.** Each system that keeps state gets a `ResetForEpisode()` (through a small interface, `IEpisodeReset`), called in a fixed order: noise events, ritual (new seed: candles, site, pings), hiding spots, flashlight battery, player (position, velocity, stamina, health, hiding, carried candles, input), Stalker (memory, state and mode, perception, actions, agent warp, animator, timers, its own random generators), game manager (state, caught flag, clock), run log (`EndRun` with the outcome, `BeginRun` with the episode number and seed). A reset costs one frame. Correctness check: an episode after a reset must give the same trace as the first episode after a fresh load with the same seed (a new trace scenario).

**Alternative: reload the scene each episode.** Simple and always clean, but the map takes seconds to load, which at a 20x time scale costs about a minute of game time per episode.

### 3.4 What an episode is (owner's choice needed, Q3)

Ends with one of: `stalker_win`, `player_win`, `timeout`.

- **Recommended:** full game rules. A catch applies the capture instantly (3.2) and play continues; the episode ends when the player dies (`stalker_win`), escapes after the ritual (`player_win`), or after a time limit (`timeout`, PROPOSED 10 game minutes). Stage 7 can then use shorter scenario starts (3.5) for a curriculum without changing the rules.
- **Alternative:** the first catch ends the episode (`stalker_win`). Shorter episodes, but the post-capture game (night, hits, the endgame hunt) is never trained.

### 3.5 Starts and randomisation (owner's choice needed, Q4)

Every episode has a seed (logged); the same seed gives the same episode, which stage 8 needs for repeatable comparisons. From the seed:

- the ritual candles (already seeded);
- **start positions**: recommended, random points on the Humanoid NavMesh inside the zones for the player, and for the Stalker a random point at least 60 m away on its own NavMesh (no new objects in the scene); alternatively, spawn points the owner places;
- the starting clock: recommended as in the game (`explorationStartTime`), so the day and night rules stay the game's own;
- a **start preset** chosen by the episode manager: `game` (the above) and later short scenario presets for stage 7 (for example "Stalker hunting, player 30 m away"), added when stage 7 needs them.

### 3.6 Who plays the player in stage 5

The bot is stage 6. For stage 5 two throwaway input sources (through `IPlayerInputSource`, as D19 and the architecture rules require): `IdleInputSource` (stands still, the roadmap's verification case) and `WanderInputSource` (walks between random NavMesh points, sprints when it hears the Stalker close; not a bot, just enough to make episodes vary and end in different ways).

### 3.7 Running it

- `SimToolsMenu` gets a build target for the training scene; `ml/run_training_env.sh` starts N headless instances with `-training -episodes <n> -timeScale <x> -seed <s> -player idle|wander` and collects their run logs in `ml/runs/training/<date-time>/`.
- The run log gains `episode`, `seed`, `preset` and `end_reason` (DATA_COLLECTION.md, already planned there for stage 5).
- ML-Agents is not connected in this stage; stage 7 adds the agent on top of the same episode manager.

## 4. Steps (one at a time, the owner checks between them)

| Step | Work | Owner checks |
|---|---|---|
| 5a | Training mode switch and the game-flow changes in 3.2. Traces show the game unchanged with it off. **Built 2026-12-02** (see CURRENT_ARCHITECTURE.md). VERIFIED on a copy: 72 EditMode tests pass; all 12 trace scenarios byte-identical with and without 5a (training mode off); with `-training` the `default` scenario applies the capture in the frame of the catch (game state straight to EscapeSequence, play continues, the Stalker finds the player again 2 s later) and ends with the death after three hits, no errors. Checked by the owner 2026-12-02 (`MainGame 1` plays as before). | `MainGame 1` plays as before (catch cutscene, death screen, escape). |
| 5b | In-place reset (`IEpisodeReset` on every system in 3.3) and the episode manager loop, outcomes and the run log per episode; the "reset equals fresh load" trace check. **Built 2026-12-02** (see CURRENT_ARCHITECTURE.md). VERIFIED on a copy: 78 EditMode tests pass; all 12 trace scenarios byte-identical with the 5a set; reset check: the trace harness's `reset` scenario runs the `default` script as three episodes with the same seed, reset in place between them (1500 frames each; with `-training` they end at the death). VERIFIED 2026-12-02: episodes 2 and 3 are byte-identical, so a reset is exact and repeatable. Episode 1 (fresh load) against episode 2: without training mode the same signals, modes and game states on every frame, positions within 1.1 mm; with `-training` the same signals at the same frames, the death 2 frames (0.04 s) later. The first difference is the player's position in the last float bit after a physics step (frame 34): PhysX keeps internal state (contact and solver caches, actor order) that a reset cannot recreate. Clearing the player's contacts (colliders off and on) made no difference and was left out. Accepted by the owner 2026-12-04 (D46: the PhysX difference is accepted). | Nothing in game; the check's result. |
| 5c | Seeds, start positions and presets (3.5); the idle and wander input sources (3.6). **Built 2026-12-04** (see CURRENT_ARCHITECTURE.md: `EpisodeStarts`, `TrainingSession`, `IdleInputSource`, `WanderInputSource`). Until the training scene exists (5d), episodes run in `MainGame 1` through the Editor menu Lostlight > Training > Play Episodes. VERIFIED 2026-12-04 on a copy: 82 EditMode tests pass; all 15 trace runs (12 scenarios, `reset`, and `default` and `reset` with `-training`) byte-identical with the code before 5c (the harness uses the `scene` preset); headless with the owner's scene (zones on), `-training -seed 1 -episodes 6 -player wander -timeScale 10 -episodeSeconds 120`, run twice: one log per episode, no exceptions, the same seeds and the same start zones and positions in both runs (players in `ritual_site`, `central_woods`, `south_woods`, `north_west`; Stalkers 68 to 442 m away), the wander player moved 60 to 240 m, the Stalker detected and attacked it in 4 of 6 episodes, one episode ended `stalker_win`; idle player, seed 2, 3 episodes: the Stalker found it in 2. The two runs differ after the start (for example episode 2 ended `stalker_win` in one and `timeout` in the other) because at time scale 10 the frame time follows the real frame rate; repeatable runs at speed need a fixed frame step (`Time.captureDeltaTime`), OPEN for the 5e speed check. | Watch a few episodes at normal speed in the Editor (Lostlight > Training > Play Episodes with `MainGame 1` open). |
| 5d | Training scene, build target, launch script, several instances (3.7). **Built 2026-12-04** (see CURRENT_ARCHITECTURE.md: the training scene). VERIFIED on a copy with the owner's scene (zones on): `ml/run_training_env.sh --instances 4 --episodes 3 --episode-seconds 120` built the player and ran 12 episodes in 15 to 16 s real time (frame step 0.02), 12 run logs, scene `MainGame 1`, no exceptions, 2 `stalker_win` and 10 `timeout`; run twice, all 12 episodes identical line for line apart from the run id and real-time fields. (Before the frame step was set from the first frame and the episode clock started at a fixed time, the two runs drifted apart within a second of game time.) 82 EditMode tests pass. New trace baselines `ml/runs/trace/s5d/` (git-ignored, local) recorded with the owner's scene, zones on (the old baselines are void: the Stalker now patrols by zone); in the `reset` scenario, with and without `-training`, episodes 2 and 3 are identical. | Runs it once: Lostlight > Training > Create Training Scene, then `ml/run_training_env.sh` (with the Editor closed, or `TRAINING_PROJECT` pointing at a synced copy); or open `TrainingArena` and press Play. |
| 5e | Verification: several hundred episodes (idle and wander), no errors, one log each; speed at 1x, 10x, 20x, 50x and 100x with the real map and Stalker; then the documentation. **Done 2026-12-04**, results in section 7. Stage 5 closed by the owner 2026-12-05. | The numbers; stage 5 closed. |

## 5. Risks

| Risk | Mitigation |
|---|---|
| A system keeps hidden state across resets (a coroutine, a static, a cached timer) and episodes drift | The "reset equals fresh load" trace check in 5b; resets stop all coroutines on the reset objects. Result (5b): resets are exact among themselves; against a fresh load only PhysX's internal state differs (accepted, D46) |
| Physics and NavMesh agents at high time scale (tunnelling through terrain, missed triggers) | Measure in 5e; a fixed `captureDeltaTime` as in the trace harness instead of only `timeScale` if needed |
| The full map is slow headless | Measure first; then a training bounding area, fewer trees' colliders, or several instances |
| Training mode leaks into the game | One switch, off by default; traces byte-identical with it off |
| The owner edits `MainGame 1` while it is loaded additively by training builds | Training uses builds, never the open Editor scene |

## 6. Questions for the owner

- **Q1 Scene:** training scene loading the real map in training mode (recommended; amends D13), or a carved copy of the core region?
- **Q2 Reset:** reset in place (recommended), or reload the scene each episode?
- **Q3 Episode end:** full rules with the capture applied instantly, ending on death, escape or 10-minute timeout (recommended), or end at the first catch?
- **Q4 Starts:** random NavMesh points in the zones (recommended), or spawn points placed by the owner?

## 7. Verification results (step 5e)

VERIFIED 2026-12-04 on a copy with the owner's `MainGame 1` (zones on), training build, `-nographics`, frame step 0.02 unless stated:

| Check | Result |
|---|---|
| Wander player, `ml/run_training_env.sh --instances 16 --episodes 16 --player wander --seed 101` | 256 episodes, 256 run logs, each with exactly one `run.start`, `episode.start`, `episode.end` and `run.end`, episodes 1 to 16 in every instance with no gaps; 0 exceptions, 0 error lines, 0 start fallbacks; 147 `stalker_win`, 109 `timeout` (10 game minutes); the Stalker detected the player in 235; mean episode 435 game s (64 to 600); 30.9 game hours in 498 s real time |
| Idle player, `--instances 16 --episodes 13 --player idle --seed 201` | 208 episodes, 208 complete run logs, no gaps, 0 exceptions, 0 errors; 141 `stalker_win`, 67 `timeout`; detected in 195; mean 451 game s; 26.1 game hours in 347 s |
| Slowdown over a run | None: real seconds per game second in each instance's last quarter of episodes were 0.82 and 0.85 times those of the first quarter (faster, as finished instances free the CPU); no sign of leaks over 13 to 16 consecutive episodes |
| Speed, real-time mode (`-frameStep 0 -timeScale x`, 1 instance, wander, 20 real s) | 1x: 1.0x; 10x: 10.1x; 20x: 20.2x; 50x: 50.5x; 100x: 92.9x (slightly behind) |
| Speed, frame step 0.02 (as fast as possible, full-length episode) | 1 instance 35.8x; 8 instances 25.5x to 30.5x each, 138x together; 16 instances 17.2x to 20.8x each, 208x together (Intel i7-14700HX, 20 cores, 28 threads) |

Reading: the time scale runs faster per instance because each frame then covers several physics steps (about 16 at 100x), so per-frame logic (AI, input, sensing) runs much more coarsely than in the game, and runs do not repeat. The frame step runs the game exactly as at 50 frames per second and repeats; for training, many instances with the frame step are recommended (PROPOSED). Neither throwaway player ever escapes (no `player_win`): they do not do the ritual. With a trainer connected (stage 7) the speed must be measured again.
