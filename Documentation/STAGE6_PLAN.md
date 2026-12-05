# Stage 6 Plan: Player Bot

Status: **DECIDED** (D47, 2026-12-05): the owner chose the recommended answer to every question in section 6. Values marked PROPOSED stay tunable. Nothing here is built yet. Roadmap entry: [IMPLEMENTATION_ROADMAP.md](IMPLEMENTATION_ROADMAP.md), stage 6. Design basis: [PLAYER_AI_DESIGN.md](PLAYER_AI_DESIGN.md) (D3, D11 DECIDED; personas PROPOSED).

## 1. Goal

A rule-based bot that plays the real game through the player's own controls, so stage 7 can train the Stalker against runs that look like people playing, and stage 8 can compare the scripted and learned Stalkers on the same opponents.

Done means (roadmap): the bot completes and fails runs against the scripted Stalker in a believable way; runs of each persona can be watched; the logs show measurably different behaviour per persona; the bot's win rate is neither near 0 % nor near 100 %.

## 2. What exists today (VERIFIED, 2026-12-05)

| Piece | State |
|---|---|
| Control | `IPlayerInputSource` and `PlayerInputRouter` (stage 3, D19): move, look, sprint, crouch, jump, flashlight, interact, the same for a human and code |
| Training loop | Stage 5: training mode, in-place resets, `EpisodeManager`, seeded `game` starts, `TrainingArena`, `ml/run_training_env.sh`, one run log per episode, repeatable with the frame step |
| Throwaway players | `IdleInputSource`, `WanderInputSource` (walks to random NavMesh points, sprints away from a close Stalker noise). Against the scripted Stalker, 464 episodes: the Stalker won 62 %, the rest timed out; no escape, because neither does the ritual |
| Hearing | `NoiseHearing` can listen for `NoiseSource.Stalker` (footsteps, scream, D22); the wander player already uses it |
| Objectives | Ritual (D32): 3 of 5 candle spots are active per run (from the seed); pick candles up, place them on the circle's 3 spots, the Stalker is exorcised, then the truck works (D15) and escaping ends the episode as `player_win`. Picking up candles pings the Stalker, the last one starts the endgame hunt (D39) |
| Defence | Hiding in bushes (D31: crouch inside with the light off); flashlight stun (D38, head or chest within reach, 0.8 s); the Stalker can evade the beam while hunting (D42) |
| Day and night | Episodes start at 13:00; about 1.2 game hours pass per game minute, so a 10-minute episode runs into the night, when the flashlight is needed to see (D40, D44) |
| Map labels | 12 zones (switched on 2026-12-04), 6 hiding spots, the ritual site and the truck, all as components the bot can look up |

## 3. Proposed design

Everything lives in `Assets/Scripts/AI/PlayerBot/`, in layers like the Stalker's: senses, memory, decisions, driver. The bot's only output is a `PlayerInputFrame` through `IPlayerInputSource` (D3, D19, AGENTS.md); it never moves the player or calls player scripts.

### 3.1 Senses (what a human at the screen could know)

- **Sight of the Stalker**: a view cone from the camera (the game's field of view) with a line-of-sight test to the Stalker's head and chest points, the same kind of test the Stalker uses on the player (D33). Range depends on light (3.3), so at night the Stalker is seen only near, or in the flashlight beam.
- **Hearing**: `NoiseHearing` for `NoiseSource.Stalker`, as the wander player does (D22). Gives a direction and rough distance, never the true position.
- **Sight of objects**: candles, the ritual circle, the truck and bushes, seen with the same cone and light rule (a candle far away in the dark is not seen). A light source is seen farther than an unlit object: the lamps the owner will hang in the trees near the candle spots (D47) are seen from a distance with a clear line of sight (range PROPOSED, about 60 m). Seeing a lit lamp makes the bot go and check the candle spot near it (Explore scores that spot higher); it learns whether a candle is there only by seeing the candle. The bot finds lamps through `GuideLamp` (built 2026-12-05, see CURRENT_ARCHITECTURE.md), which the owner adds to each lamp; a lamp is lit only while its candle is in the run and still at its spot, so a lit lamp is a real clue.
- **Own state, as on the HUD**: health, stamina, flashlight on and battery percent, candles carried, the "hidden" screen effect (`PlayerHiding`), and the interaction prompt (`PlayerInteractor.Focused`).
- Never read: the Stalker's position, mode or target, `GameState` values a human cannot see, or which candle spots are active.

### 3.2 Knowledge and memory

- **Static map knowledge (Q2)**: zones, hiding spots, the ritual site, the truck, and (recommended) the 5 possible candle spots, like a returning player. Which 3 are active it learns only by seeing them.
- **Memory**: last seen and last heard Stalker position with time (fading), candle spots checked and their result, candles carried, zones explored, the last hiding spot used.

### 3.3 Seeing in the dark (Q3)

A simple light model, not a render: a visibility range from the sun's elevation (the same elevation `SunlightControl` uses for its looks), from about 120 m by day down to about 15 m at night, and inside the flashlight beam about 40 m. All values PROPOSED and tuned by watching. This makes the flashlight matter for the bot as it does for a person, at the cost of being louder in a way: a lit player is not hidden (D31).

### 3.4 Decisions

Scored options, re-scored every 0.25 s, with a short commitment so the bot does not dither:

| Option | When it scores high |
|---|---|
| Explore | No known active candle; goes to the nearest unchecked candle spot, then unexplored zones |
| Collect | A seen candle not yet picked up |
| Place | Carrying candles; goes to the circle and places them |
| Escape | Ritual done; goes to the truck |
| Sneak | The Stalker heard or seen recently and not close: crouch, slower, prefer cover |
| Flee | The Stalker close or hunting: sprint away along the NavMesh, break line of sight |
| Hide | A hiding spot closer than the Stalker; crouch inside with the light off and wait |
| Stun | The Stalker close and in front, battery enough: aim the beam at its head or chest |
| Light | Dark and moving: flashlight on; off to recharge or to hide |

**Imperfection**: a reaction delay (0.2 to 0.6 s) before a new percept changes the decision, aim noise on looks and stuns, a chance to miss a far sound, and occasional poor choices (a small random term in the scores). Values PROPOSED.

### 3.5 Driver (decisions to input)

The navigation from `WanderInputSource`, made sturdy: path following on the Humanoid NavMesh with repathing, a turn-rate-limited look, looking up and down at targets, aiming the view at an interactable and pressing Interact when the prompt shows, crouch and sprint as the decision says, jumps over small obstacles, and stuck recovery (sidestep, jump, new path).

### 3.6 Personas (Q4)

Parameter sets over the same rules: score weights, thresholds, reaction delay and randomness.

| Persona | Tendency |
|---|---|
| Runner | Sprints, direct routes, flees rather than hides |
| Sneaker | Crouches, long routes through cover, light off when it can |
| Hider | Goes for a hiding spot at the first sign of the Stalker |
| Fighter | Keeps the battery up and stuns when the Stalker comes close |
| Held out (recommended: Balanced) | A mix of the four, used only for evaluation (PLAYER_AI_DESIGN.md: one persona is held back from training) |

### 3.7 Running and logging

- `-player bot:<persona>` for `TrainingSession`, `TrainingArena` and `ml/run_training_env.sh --player bot:runner`; Editor menu Lostlight > Training > Play Episodes (Bot: ...).
- `player_type` in the run log is `bot:<persona>` (DATA_COLLECTION.md, planned there for stage 6). New events: `bot.decision` (option changes, with the top scores), `bot.percept` (Stalker seen or heard, as the bot believed it). They log what the bot believed; the true state stays in the samples.
- Editor only: a debug overlay (what the bot sees and remembers, its current option) so a run can be judged by watching.

## 4. Steps (one at a time, the owner checks between them)

| Step | Work | Owner checks |
|---|---|---|
| 6a | Senses (sight with the light model, hearing, objects, HUD state), knowledge and memory, the debug overlay. EditMode tests for the sight and light rules. No behaviour yet. | In the Editor, walk around yourself with the overlay on: what it says the bot would see and hear matches what you see and hear, day and night. |
| 6b | Driver and the objective loop without threat responses: explore, collect, place, escape. Measured headless: how often and how fast it completes the ritual when the Stalker happens not to catch it. | Watch a few runs: it finds candles, places them, drives off. |
| 6c | Threat options and scoring: sneak, flee, hide, stun, light, recharge; imperfection. | Watch runs: reactions look like a person's, not a robot's (no perfect turns, no mind reading). |
| 6d | Personas, the run options, logging, the Editor menu. | Watch one run per persona. |
| 6e | Verification: about 100 episodes per persona headless; per persona the win rate, death rate, timeouts, time to each candle, sprint, crouch, hide and light fractions, stuns; then the documentation. | The numbers; stage 6 closed. |

Budget: about a week and a half (PLAYER_AI_DESIGN.md).

**Status of the steps.** 6a: built and verified headless on a copy 2026-12-05 (section 7); waiting for the owner's check in the Editor. 6b to 6d: not started.

## 5. Risks

| Risk | Mitigation |
|---|---|
| The bot is too weak or too strong against the scripted Stalker | Tune the bot's skill (reaction delay, aim noise, randomness), never the game's mechanics (AGENTS.md). Target win rate 15 % to 70 % per persona (PROPOSED) |
| The ritual cannot be finished in 10 game minutes (D45, PROPOSED limit) | Measured in 6b; if needed, the owner decides on a longer limit |
| Perception that a person would not have slips in (reading true state) | Senses are one layer with its own tests; the decision layer reads only memory; reviewed in 6a |
| Navigation fails in tunnels, steep ground or around the truck and circle | Stuck recovery; the 6b runs count stuck events in the log |
| The Stalker fits the bot's habits (thesis limit) | Four personas plus a held-out one; stated as a limitation (PLAYER_AI_DESIGN.md) |
| Darkness makes the bot blind and the night unplayable for it | The light model's values are tuned in 6a against the owner's judgement |

## 6. Questions for the owner (answered 2026-12-05, D47: the recommended answers)

- **Q1 Episode:** the bot plays the full game in each episode (explore, three candles, ritual, truck), as the training episodes already follow the full rules (D45) (recommended); or short scenarios with a single objective? Short scenario presets can still be added in stage 7 if training needs them.
- **Q2 Map knowledge:** the bot knows the 5 possible candle spots, like a returning player, and learns which 3 are active by seeing them (recommended); or it does not know them and must search the map? **Answered (D47):** recommended; and the owner will hang lamps in the trees near the candle spots to guide players, which the bot treats as described in 3.1. Answered (owner, 2026-12-05): a lamp lights only near the candles that are in the run (`GuideLamp` links its candle and follows it).
- **Q3 Darkness:** the bot's sight range follows the light (far by day, short at night, longer in the flashlight beam) (recommended); or it sees equally well day and night?
- **Q4 Personas:** Runner, Sneaker, Hider and Fighter for training, and a fifth, Balanced, held out for evaluation (recommended); or hold out one of the four instead (which)?
- **Q5 Journal:** the bot ignores the journal, which has no effect on the objectives (recommended)?

## 7. Results

### 6a (VERIFIED 2026-12-05, headless, on a copy of the project before the owner's lamps were added)

The code is described in CURRENT_ARCHITECTURE.md (Player bot). EditMode tests: 93 of 93 pass (7 new in `PlayerBotSenseTests`, 4 in `GuideLampTests`). 32 episodes (8 instances, seeds 301 to 308, 4 episodes each, `game` preset, wander player, `-botSenses`, frame step 0.02 s): 32 logs, no exceptions, 83 s in all. Compared with the true state in the same logs:

- The Stalker was first seen 49 times by day (sun above 5°): median 56 m, at most 120 m (the day range). At night (sun -86° to -90°) 10 times, all within 15 m (the night range; the wander player never switches the flashlight on). In the dusk 5 times, 17 to 64 m.
- Heard: the Stalker's running footsteps (median 15 m, at most 49 m), screams, a creep snap and stalking footsteps, through `NoiseHearing`.
- Candle spots: no spot was believed empty while its candle waited there, and no candle was seen at a spot not in the run. The wander player walks without looking for candles, so it saw 15 of the 96 candles in the run; the bot's search is step 6b.
- The game is unchanged: all 15 Stalker traces (every scenario, and `default` and `reset` with `-training`) are byte-identical to the stage 5 baselines in `ml/runs/trace/s5d/`.
- Guide lamps (the owner's 7 lanterns in `MainGame 1`, 2026-12-05; same seeds, 32 episodes, no exceptions): the bot was hinted to a candle spot by a lit lamp 28 times, every time a spot whose candle was in the run and still there, never another; it was 20 to 115 m from the spot. Their flame spheres now go dark with the light (`GuideLamp` glowing parts).
- Not yet checked: the flashlight beam range (the wander player never uses the light).

Found and fixed on the way: in training episodes `ritual.setup` was lost (the resets run before the episode's run log opens), so logs did not say which candles were in the run. `RitualSite` now logs it after `episode.start` in an episode reset; the game's own run is unchanged (DATA_COLLECTION.md).
