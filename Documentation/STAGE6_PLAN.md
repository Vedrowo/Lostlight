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

- **Static map knowledge (Q2)**: ~~the 5 possible candle spots, like a returning player~~ **replaced by D48 (2026-12-06): a first-time player.** It knows the shape of the walkable land (the Humanoid NavMesh inside the zones, as a person sees the terrain), and nothing about where the candles, lamps, circle or truck are until it has seen them. It is assumed to connect the candles with the circle and to know the truck is the way out (D48).
- **Memory**: last seen and last heard Stalker position with time (fading), the candles, lit lamps, circle and truck it has seen, which ground it has looked over (a grid of 10 m cells, PROPOSED), candles carried, zones visited, the last hiding spot used.

### 3.3 Seeing in the dark (Q3)

A simple light model, not a render: a visibility range from the sun's elevation (the same elevation `SunlightControl` uses for its looks), from about 120 m by day down to about 15 m at night, and inside the flashlight beam about 40 m. All values PROPOSED and tuned by watching. This makes the flashlight matter for the bot as it does for a person, at the cost of being louder in a way: a lit player is not hidden (D31).

### 3.4 Decisions

Scored options, re-scored every 0.25 s, with a short commitment so the bot does not dither:

| Option | When it scores high |
|---|---|
| Explore | Nothing better known: walks (no sprint) to ground it has not looked over, near and ahead of where it was going rather than back (D48), looking left and right as it goes. Ground counts as looked over within 6 m, or in clear view within 30 m (PROPOSED) |
| Lamp | A lit lamp seen and not yet reached: walks to it, then searches the ground within 40 m of it first (PROPOSED; D48) |
| Collect | A seen candle not yet picked up |
| Place | The circle found and carrying as many candles as it takes (or nothing left to look over); goes to the circle and places them |
| Escape | Ritual done; goes to the truck it has seen (else explores until it sees it) |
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

**Status of the steps.** 6a: built and verified headless on a copy 2026-12-05 (section 7); the lamps checked by the owner 2026-12-05; the Show Bot Senses check in the Editor still open. 6b: built and verified headless on a copy 2026-12-06 (section 7); reworked after the owner's check (D48, 2026-12-06) into a first-time player, waiting for the owner's next check. 6c: built and verified headless on a copy 2026-12-06 (section 7), waiting for the owner's check. 6a to 6c: the owner called the bot's base done on 2026-12-08 and started 6d. 6d: built 2026-12-08, not tested (the owner asked for no runs): `BotPersona` (Assets/Scripts/AI/PlayerBot) sets each persona's values on `BotThreat`, `BotDriver` and `PlayerBot` (all PROPOSED; balanced is the bot as tuned so far); new `BotThreat` switches `useHiding` (off for runner and fighter) and `hideOnSense` (hider: hides where it would sneak); `-persona` (or `-player bot:<persona>`), `--persona` in `ml/run_training_env.sh`, the `bot.persona` event, and Editor menu entries Play Episodes (Bot: Runner / Sneaker / Hider / Fighter). Not done: routes through cover for the sneaker (there is no cover-aware routing); the owner's check (one run per persona).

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

### 6b (VERIFIED 2026-12-06, headless, on a copy with the owner's scene of 2026-12-06: Stalker `chaseSpeed` 20)

The code is described in CURRENT_ARCHITECTURE.md (Player bot: `BotObjectives`, `BotDriver`, `PlayerBot` playing). EditMode tests: 100 of 100 pass (6 new in `PlayerBotObjectiveTests`). 32 episodes (8 instances, seeds 301 to 308, 4 episodes each, `game` preset, `-player bot`, frame step 0.02 s), the bot not yet reacting to the Stalker:

- 24 won (all three candles, the ceremony, the truck), 8 lost to the Stalker, no timeouts, no exceptions. Of the 8 deaths, 6 came after the third candle (the endgame hunt, D39), one before any candle and one after the first.
- All three candles collected in 30 of 32 episodes: the first after a median 20 s, the third after 99 s; ritual complete after a median 141 s; escaped after a median 179 s (game time).
- Repeatable: the same seeds give the same episodes (every event identical but the wall-clock duration; checked for 8 episodes).
- The game is unchanged: the Stalker traces are byte-identical with and without the 6b code (`ml/runs/trace/s6b/`, the new baselines).
- Observation for 6c: a bot that only does the objectives already wins three episodes in four. Most deaths come in the endgame hunt, when the bot walks to the circle or the truck without regard for the Stalker.

### 6b reworked as a first-time player (D48; VERIFIED 2026-12-06, headless, on a copy with the owner's scene of 2026-12-06)

After the owner watched 6b: the bot no longer knows the candle spots or the ritual; it walks the map looking around (BotExploreMap), goes to lit lamps it sees, and finds the candles, circle and truck by seeing them; training episodes start the player at the game's start (`game` preset; the old random start is the `random` preset). Also fixed: it looked at the ground when walking towards a spot (now along the way, 6 degrees down, unless within 8 m of what it wants to use), and it pressed the flashlight switch every 0.5 s while the battery was below the relight level (3,489 refused presses in 32 episodes; now none). EditMode tests: 101 of 101 pass. 32 episodes (8 instances, seeds 1 to 8, 4 episodes each, `game` preset, `-player bot`, frame step 0.02 s):

- All 32 lost to the Stalker; no timeouts, no exceptions. The first catch (the capture) came after a median of about 90 s (9 s to 470 s), death after a median of about 250 s.
- A candle was picked up in 5 episodes (after a median 238 s); the circle was seen in 1, the truck in 1. By the end of an episode the bot had looked over at most about a third of the play area (0.32 after 578 s).
- Repeatable: seed 1 run twice gave 4 identical episodes (every event but the wall-clock fields).
- The game is unchanged: all 15 Stalker traces are byte-identical with `ml/runs/trace/s6b/`.
- Reading (OPEN, for the owner): a first-time player who walks and never reacts to the Stalker does not survive long enough to find the candles. Exploring at walking pace covers the play area slowly (a full sweep would take roughly half an hour), well beyond the 10-minute episode limit (D45). Step 6c (reacting to the Stalker) and the exploration pace both bear on this.

### 6c (VERIFIED 2026-12-06, headless, on a copy with the owner's scene of 2026-12-06)

The code is described in CURRENT_ARCHITECTURE.md (`BotThreat`, and the hiding spots, light reserve and crouch in the other bot parts). EditMode tests: 109 of 109 pass (7 new in `PlayerBotThreatTests`). Built in three rounds of 32 episodes each (seeds 1 to 8, 4 episodes each, `game` preset, `-player bot`, frame step 0.02 s); what each round changed:

1. Stun, Flee, Hide, Sneak. The capture still came about 1.5 s after the Stalker spotted the bot: it charges from about 28 m at 20 m/s, and the bot's reaction delay (0.2 to 0.6 s) plus a decision step use half of that; running away cannot outpace it (sprint 16 m/s). 13 stuns landed.
2. Face (turn to running steps heard close behind, light on), since a person hearing it charge would turn with the light rather than run. Also seen: at night the light stayed on until the battery was flat, so there was rarely a stun left (several detections at under 1 %).
3. A night battery reserve (off below 30 %, on from 50 %) and a good hiding spot preferred to facing.

Final round: 30 lost to the Stalker, 2 timeouts, no exceptions; the capture after a median 90 s, death after a median 222 s; 24 stuns landed in 15 episodes (13 in round 1); a candle picked up in 2 episodes; on average hidden 5 % of the time, crouched 8 %, sprinting 5 %. Repeatable: seed 1 twice gave 4 identical episodes. The game is unchanged: the 15 Stalker traces recorded with the first 6c round (the later rounds changed only bot code, which the traces do not run) are byte-identical with `ml/runs/trace/s6b/`.

Not done from section 3.4: the small random term in the scores ("occasional poor choices"); the reaction delay and aim noise are in. OPEN, for the owner: the reactions fire as intended, but they barely change the outcome. A first-time player who walks the map is found by the Stalker within about a minute and a half and dies within about four, whatever it does; with chase 20 m/s against sprint 16 m/s, detection from about 30 m and the grab landing about 1.5 s later, a reaction can only work if it starts before the charge. Whether a person fares better is for the owner's play-test to show.

### 6c after the owner's look (2026-12-06; VERIFIED headless, same setup, 32 episodes per row)

The owner watched the bot and found it looked straight down the whole time. Cause: the driver read the view's pitch from the body's orientation, which only turns left and right, so it never saw its own pitch change and tilted down to the limit; logged camera pitch was about 89 degrees down in every episode since 6b. Every bot result above that was recorded after 6b (and in 6b itself) was measured with a bot looking at the ground and is superseded. Fixed by driving the look with the camera; the analysis now checks the logged pitch (median 6.5 degrees down after the fix, 0.5 % of samples over 45).

Further changes on the owner's instructions: it sprints on long legs to new ground, lanterns and far candles (walking while it searches); it runs from any sighting within 40 m; lit lanterns are seen up to 150 m at night (60 m by day); and it notices `Landmark`s it sees and goes to look (none are placed yet).

| Version | Lost / timeout | A candle found | All three | First candle (median) | Stuns landed | Death (median) |
|---|---|---|---|---|---|---|
| 6c, looking down | 30 / 2 | 2 | 0 | 384 s | 24 | 222 s |
| camera fixed | 29 / 3 | 22 | 1 | 168 s | 65 | 292 s |
| + sprint on long legs, run from sightings | 30 / 2 | 23 | 2 | 136 s | 46 | 295 s |
| + lanterns farther at night, landmarks | 31 / 1 | 26 | 2 | 136 s | 36 | 285 s |

EditMode tests: 112 of 112 pass. The last version is repeatable (seed 1 twice: 4 identical episodes). Game code is unchanged except the new `Landmark` component, which is in no scene; the Stalker traces were last checked with the first 6c round (identical with `ml/runs/trace/s6b/`). The reading in the 6c section stands: the bot now finds candles, but the capture comes after a median of about 2 minutes and death after about 5, and no episode has reached the ritual.

### After the owner's second play-test (2026-12-06; VERIFIED headless 2026-12-07, same setup, 32 episodes per row)

The owner saw the bot walk halfway onto the bridge and turn back, miss the circle from the middle of the bridge, climb hills too much, and at the start walk backwards into the mountains. Changes:
- A crossing's far side came from the camera's direction (which swings while it scans), so a single bridge landmark could be counted as crossed, or set its far side behind it. Now it comes from the way it is walking. The exact fix needs the owner's part: two `Bridge` landmarks, one at each end, under the same parent, so the far side is the other end (OPEN: the bridge has one landmark in the middle).
- The circle: a probe from the bridge's middle (83 m away) found its middle blocked by rocks and terrain at every height up to 4 m, so a higher point would not help; it is now seen when its middle or any of 8 points on its edge is in view.
- Hills: each metre a cell lies above the bot counts as 4 m farther when choosing where to explore.
- Start: until it has walked, the way ahead is the way it faces, so it sets off forwards.

The first run with these showed two more causes, fixed in the same round:
- The start: at spawn it saw only the ground in front of it, so the nearest ground it had not seen was right behind it, and it still turned back in 31 of 32 episodes. Now it first turns once on the spot (4 s, `lookaround`), as a new player gets their bearings.
- The bridge: it came at the bridge at an angle, so "on the way it was walking" led off the side of the deck; it stepped off at the middle and got stuck at the edge (the turn-back the owner saw). A lone bridge or tunnel landmark is now crossed along its own forward axis (the bridge's runs along the deck). Then, at the far end, it went straight back over the bridge to an explore target picked before the detour, 300 m behind it, although 92 cells beyond the bridge were unexplored; the explore target is now chosen afresh after any detour.

| Version | Lost / timeout / won | A candle found | All three | First candle (median) | Sets off ahead | Bridge: crossed / stepped off midway | Explore targets over 150 m | Death (median) |
|---|---|---|---|---|---|---|---|---|
| movement heading, hills, circle edge | 26 / 5 / 1 | 30 | 10 | 42 s | 1 of 32 | 9 / about 10 | 18 | 213 s |
| + look-around, bridge axis | 19 / 12 / 1 | 25 | 3 | 60 s | 32 of 32 | 7 / 0 | 18 | 404 s |
| + explore target afresh after detours | 19 / 12 / 1 | 26 | 4 | 60 s | 32 of 32 | 9 / 0 (it now looks around beyond the bridge for 15 to 25 s) | 5 | 404 s |

Climbing (metres up per 100 m walked, outside chases): 7.9 before the hill weight, 4.2 after. The circle is now seen in 11 episodes (median 103 s, from about 82 m, for example from the bridge) against 2 before the edge points. Every episode starts from the same spot, so the routes are much alike; the drop in candles found between the first and second rows comes from the changed route, not from finding worse. One episode in each row is won (ritual done, truck reached), the first wins of the bot. EditMode tests: 118 of 118 pass. Repeatable (seed 1 twice: 4 identical episodes); the Stalker traces are identical with `ml/runs/trace/s6b/` (game code changed only in the `Landmark` component). OPEN: the bridge has one landmark; two, one at each end, would make the far side exact.

### After the owner's third play-test (2026-12-07; VERIFIED headless, same setup, 32 episodes)

The owner saw the bot, after being caught (the game drops the player in the Stalker's den), walk into the Stalker's tunnel to `candle_1`, not pick it up, and turn on the spot in the tunnel unable to leave (their log `ml/runs/gameplay/20261207-010755-f542fd.jsonl`). Causes: it had seen the `stalkerTnl` landmark on waking and entered it as a crossing; finishing a crossing came before collecting, so it stood 2 m from the candle without using it; the far side (30 m along the landmark's axis, north into the tunnel) is only partly reachable on the NavMesh from the den (`PathPartial`), and the driver's sidesteps moved it enough that it was never judged stuck. Fixed: a seen candle (and placing) now come before finishing a crossing; a goal it gets no closer to by 1 m in 12 s is given up.

| Version | Lost / timeout / won | All three candles | Ritual done | Stuck 30 s on one spot after a capture | Never left the den | `candle_1` picked | Bridge crossed | Circle seen |
|---|---|---|---|---|---|---|---|---|
| before | 19 / 12 / 1 | 4 | 1 | 24 episodes | 13 of 31 captures | 0 | 9 | 11 |
| after | 27 / 1 / 4 | 18 | 5 | 0 | 0 of 29 (median 22 s to leave) | 20 | 21 | 21 |

More episodes now end in death because the bot no longer sits stuck in the den (where the Stalker does not come) until the timeout. EditMode tests: 119 of 119 pass. Repeatable (seed 1 twice: 4 identical episodes); the Stalker traces are identical with `ml/runs/trace/s6b/`. OPEN for the owner: whether the Stalker's tunnel should be walkable through from the den (from the den, the NavMesh 30 m north into the tunnel is reachable only in part).

The one timeout in that run: the ritual was done at 101 s, but the bot had not seen the truck, explored the rest of the map gap by gap for 500 s and never came closer than 86 m to it (the truck's area is in the explore map: 56 cells, the nearest 5 m from the truck). On the owner's instruction (2026-12-07), after the ritual and until it has seen the truck it now searches wide: the middle of the largest stretch of ground it has not seen comes first, even far away (`BotExploreMap.Next`, `wide`). Same setup, 32 episodes:

| Version | Lost / timeout / won | Rituals done | Truck found after the ritual (seconds after; known before) | Escaped after the ritual |
|---|---|---|---|---|
| before | 27 / 1 / 4 | 5 | 38, 69, 80; known before 1; never 1 | 4 of 5 |
| wide search | 27 / 0 / 5 | 5 | 29, 32, 41, 61; known before 1 | 5 of 5 (38 to 69 s after) |

EditMode tests: 120 of 120 pass. Repeatable (seed 1 twice); the Stalker traces are identical with `ml/runs/trace/s6b/`.

### Stunning and running after the owner's fourth play-test (2026-12-07; VERIFIED headless, same setup, 32 episodes per row)

The owner saw the bot take a hit before every stun, then walk around near the stunned Stalker and be stalked to death (their log `ml/runs/gameplay/20261207-164227-98b802.jsonl`). In it: charged from behind, the bot only sprinted (the Stalker is faster) because turning to face was blocked while fleeing; facing a scream, each new glimpse of the Stalker coming in from the side cost another 0.2 to 0.6 s reaction delay, so the stun landed 1 s after it was first seen, after the hit; with the Stalker 2 m away just outside its view it switched to sneaking with the light off; after a stun it ran for only 4 s of the 7 s stun. Changes: it stands to stun whenever the Stalker hunts or comes within 25 m or is sensed within 10 m, eyes and light on its chest where it is heading; reactions are faster once it is expecting the Stalker; it never sneaks dark with the Stalker close; after a stun it sprints away for 9 s and keeps its goals 60 m from that spot for 40 s. Two other ways of aiming were tried and dropped:

| Version | Lost / timeout / won | Stuns (without a hit in the 3 s before) | Hits and captures | Distance 10 s after a stun (median) | Hit or caught within 30 s after a stun | Ritual done / escaped |
|---|---|---|---|---|---|---|
| before | 27 / 0 / 5 | 52 (47) | 111 | 29 m | 15 | 5 / 5 |
| stand to stun, beam kept low until in reach | 20 / 5 / 7 | 93 (86) | 96 | 99 m | 15 | 7 / 7 |
| eyes on its chest, light on only near reach by day | 22 / 3 / 7 | 79 (73) | 101 | 107 m | 22 | 7 / 7 |
| **eyes and light on its chest (kept)** | 19 / 2 / 11 | 102 (92) | 96 | 110 m | 21 | 12 / 11 |

With the beam kept low it looked 33 degrees down and saw a charging Stalker only at 8 to 12 m. Captures are about the same in every row (29 to 30), 14 of them now while standing to stun: a Stalker charging at 20 m/s crosses the light's 15 m reach in under a second, and the stun needs 0.8 s of beam (0.35 s within 6 m), so a head-on charge is mostly stopped only at the last metres or not at all. That is the balance question already OPEN (capture about 1.5 s after detection). EditMode tests: 124 of 124 pass. Repeatable (seed 1 twice); the Stalker traces are identical with `ml/runs/trace/s6b/`.

### Lanterns by day and a shorter stun time (2026-12-07; VERIFIED headless, same setup, 32 episodes per row)

The owner saw the bot pass the camp with its lantern lit and plainly on screen, and never go to it (their log `ml/runs/gameplay/20261207-183826-2c6aa0.jsonl`). A probe along its path: the lantern (`lantern1 (3)`) was in clear view only from 80 to 101 m, beyond the 60 m a lit lamp was seen by day; it now counts as seen up to 120 m by day. The owner also asked for a much shorter stun time (the stun's build-up, a Stalker setting in the scene; the owner set 0.4 s and 0.2 s up close in `MainGame 1` the same day). The bot now takes the stun's reach and times from the Stalker's settings. The halved times were tried on the build copy only (`stunDurationRequired` 0.8 to 0.4 s, `closeStunTime` 0.35 to 0.2 s); the main scene is unchanged.

| Version | Lost / timeout / won | Lamps noticed (mean distance) | Stuns (without a hit in the 3 s before) | Hits and captures | Captured while standing to stun | Deaths (median) |
|---|---|---|---|---|---|---|
| before | 19 / 2 / 11 | 69 (75 m) | 102 (92) | 96 | 14 | 19 (427 s) |
| lanterns seen to 120 m by day | 22 / 0 / 10 | 82 (90 m) | 89 (74) | 102 | 12 | 22 (400 s) |
| + stun time 0.4 s, 0.2 s up close (copy only) | 12 / 7 / 13 | 84 (85 m) | 134 (126) | 72 | 1 | 12 (403 s) |

With the shorter stun time a charge is stopped almost every time the bot stands to face it (1 capture while standing to stun, against 12 to 14); the captures left (28) come while it is running or turned the wrong way. The 7 timeouts are episodes it survived without finishing. EditMode tests: 124 of 124 pass. Both rows repeatable (seed 1 twice); the Stalker traces of the second row are identical with `ml/runs/trace/s6b/` (the third row has a different scene, so its traces were not compared).

### Circling and spinning after a stun (owner's run `20261207-190748`, 2026-12-07; VERIFIED headless, same setup with the owner's stun times, 32 episodes per row)

The owner saw the bot go between the camp and the den about three times, and after a stun run away, turn, run at the Stalker, turn and so on until the stun wore off. Causes found in the log:
- **Spinning:** the bot stood on a hillside 4 to 9 m above the NavMesh; paths started only from NavMesh within 3 m, so none was found and it walked straight at a slope too steep to climb, slid back towards the Stalker and turned again. Paths now start from NavMesh within 3 m, else within 12 m (`BotDriver`).
- **Circling:** candle_1 in the den was out of reach from where it was dropped (the den NavMesh is only partly connected there, OPEN for the owner), so it was given up for 90 s and fetched again later from 390 m away; and the keep-away after a stun replaced goals near the stun spot with legs away from it, which sent it off and back. The keep-away now only makes the objectives skip things within 60 m of the stun spot for 40 s (`BotObjectives.Avoid`).
- **Trapped at the tunnel mouth** (found in the first round below): fleeing from the Stalker's tunnel, the point straight away lay beyond the tunnel mouth; the bot ran into a pocket between two rocks (`StalkerTunnel/SM_Rocks_07 (2)` and `SM_Rocks_09 (3)`, near x 228, z 25) and in one episode stayed there 270 s, stunning the Stalker every 10 s. Flee points now count only where a path gets to (the end of a partial path otherwise), and all directions are tried, sideways and back with a penalty (`BotThreat.FleePoint`). The owner is filling that pocket with terrain (2026-12-07).

| Version | Lost / timeout / won | Stuns | Hits and captures | Did not get 5 m from where it stood within 6 s of a stun | Back within 6 m of the stunned Stalker | Distance 10 s after a stun (median) |
|---|---|---|---|---|---|---|
| before (stun 0.4 s, 0.2 s up close) | 12 / 7 / 13 | 134 | 72 | 24 | 31 | 77 m |
| paths from 12 m, keep-away in the objectives | 9 / 9 / 14 | 191 | 68 | 39 | 46 | 69 m |
| + reachable flee points | 9 / 5 / 18 | 156 | 62 | 2 | 6 | 93 m |

Left (OPEN): it still turns back more than once while running after 11 of 156 stuns, mostly at the same tunnel mouth (between z 2 and 16 by x 222), where the owner is changing the map; to be measured again after that edit. Whether the camp to den circling is gone was not measured directly (decisions with a goal over 250 m rose from 64 to 98, but that count also includes the longer walks to the truck in the extra wins). EditMode tests: 124 of 124 pass. Repeatable (seed 1 twice: 4 identical episodes). Stalker traces: identical between the last two rows; 5 of 15 (`blind`, `default`, `default_training`, `reset`, `reset_training`) differ from `ml/runs/trace/s6b/` because of the owner's stun times, so the new reference is `ml/runs/trace/s6c/` (recorded with the owner's scene of 2026-12-07).

### Looking ahead instead of walking to the nearest unseen cell (owner, 2026-12-07; VERIFIED headless, same setup, 32 episodes per row)

The owner's run `20261207-194535`: from 228 s on, five times in 90 s, the bot stunned the Stalker, ran about 100 m, then explored ground 165 to 185 m off on the far side of the Stalker and met it again. The owner asked for the bot to walk as a person does ("look ahead, turn left, see an open space and go there") and agreed to four changes (PROPOSED values, see `CURRENT_ARCHITECTURE.md`, `BotObjectives` and `BotThreat`):
1. **Look-ahead exploring**: points 22 and 35 m off, ahead first, that it can see and walk to without a detour, scored by the unseen ground around them; a cell on the map only when nothing in sight is worth it. Around a lit lamp it reached it also looks behind unseen spots close by, ahead or to the side (the owner: only around the lit lanterns).
2. **Its trail**: ground by where it walked before counts less.
3. **Danger area**: where it last sensed the Stalker, for 40 s, 50 m (60 m after a stun); goals there and goals whose way passes closer to it wait.
4. **One way to run**: a flight keeps its direction; after a stun it runs until 60 m from the spot (at most 16 s), except that with every candle in hand or the ceremony over it sprints on to the circle or the truck.

| Version | Lost / timeout / won | All three candles | Turn-backs over 120 degrees per km walked (no threat) | Steps by its own trail from over 60 s before | Stuns | Walked back nearer the stun spot | Hits and captures |
|---|---|---|---|---|---|---|---|
| before | 9 / 5 / 18 | 25 | 2.1 | 3 % | 156 | 44 (28 %) | 62 |
| 1 to 4, first version | 10 / 12 / 10 | 20 | 2.0 | 16 % | 108 | 18 (17 %) | 64 |
| lamp bonus only on real unseen ground, trail cost 6 to 10 | 11 / 12 / 9 | 21 | 1.6 | 6 % | 120 | 26 (22 %) | 65 |
| + looking behind spots close by around lit lamps | 10 / 9 / 13 | 29 | 1.3 | 3 % | 158 | 34 (22 %) | 76 |
| + after a stun with every candle: on to the circle | 5 / 6 / 21 | 29 | 1.4 | 3 % | 118 | 21 (18 %) | 53 |

Timeouts left: 3 with two candles after 400 s or more of exploring, 2 carrying three, 1 with all three placed. Most attacks that still follow a stun within a minute are the Stalker's endgame hunt after the third candle (33 of 67), which no path choice avoids. EditMode tests: 131 of 131 pass. Repeatable (seed 1 twice: 4 identical episodes). The Stalker traces are identical with `ml/runs/trace/s6c/`. Not yet play-tested by the owner.

### Lighting up a shape in the dark (owner's play-test `20261207-205345`, 2026-12-07; VERIFIED headless, same setup, 32 episodes per row)

The owner found the walking good; the main issue left was the truck. At night, just after picking up candle_5, the bot faced the truck 33 to 36 m away with its light off (saving battery, 30 to 38 %) and walked past: its night sight is 15 m. Agreed with the owner: when it glimpses something big in the dark it shines its light on it. The truck, in view within 50 m on a clear line but too dark to make out, is now glimpsed; the bot stops with the light on, looks at it for 1.5 s, then walks towards it while looking until it makes it out (at most 6 s, then it leaves glimpses alone for 60 s). Values PROPOSED.

| Version | Lost / timeout / won | Truck known before the ritual ended | Searched for it after the ritual (seconds) | Glimpses (made out within 8 s) |
|---|---|---|---|---|
| before | 5 / 6 / 21 | 17 of 22 | 60, 105, 178, 198, 340 | - |
| glimpse and light it up | 6 / 6 / 20 | 17 of 23 | 25, 33, 58, 104, 172, 197 | 12 (12) |

Every glimpse was made out. In 5 of the 6 episodes that still searched after the ritual the bot never came within 128 m of the truck before it (nothing to see), in the sixth to 55 m. The difference in wins is within the spread between rounds. Walking unchanged (1.4 turn-backs per km, 3 % by its own trail). EditMode tests: 132 of 132 pass. Repeatable (seed 1 twice: 4 identical episodes). The Stalker traces are identical with `ml/runs/trace/s6c/`.

### A lit landmark (owner, 2026-12-07)

The owner will put a lamp at the end of the road, lit the whole time, as a landmark seen from as far as a lantern. `Landmark` has a new `lit` tick box for this (see `CURRENT_ARCHITECTURE.md`, `Landmark`). It is not a `GuideLamp`, so the bot does not search around it for candles. EditMode tests: 133 of 133 pass (`ALitLandmark_IsLitWhileItsLightIsOn_AndLightsWhatIsByIt`). The owner placed it the same day (`truckLantern`, a lantern with a Point Light about 11 m from the truck). After the ritual, while it has not seen the truck, the bot now goes first to a lit landmark it has seen and not been to (in the first round below it had seen the lamp before the ritual and then searched 100 s elsewhere, since landmarks were left alone after the ritual). VERIFIED headless, 32 episodes per row, with the owner's scene of 2026-12-07:

| Version | Lost / timeout / won | Lamp noticed (distance) | Truck known before the ritual ended | Searched for it after the ritual (seconds) |
|---|---|---|---|---|
| before the lamp | 6 / 6 / 20 | - | 17 of 23 | 25, 33, 58, 104, 172, 197 |
| lamp placed | 6 / 8 / 18 | 28 episodes (50 to 149 m) | 12 of 19 | 25, 33, 34, 36, 58, 103, 188 |
| + to a seen light after the ritual | 7 / 7 / 18 | 28 episodes | 12 of 19 | 25, 29, 31, 38, 44, 101, 184 |

Every visit to the lamp found the truck. The two long searches left noticed the lamp only during the search, at night, and found the truck 9 s later: the time goes on getting within sight of the lamp. Wins and timeouts are within the spread between rounds. EditMode tests: 134 of 134 pass. Repeatable (seed 1 twice). Stalker traces identical with `ml/runs/trace/s6c/`.

### The search for the truck after the ritual (owner's question, 2026-12-07; VERIFIED headless, 32 episodes per row)

The owner asked why, coming out of the ritual, the bot did not search the open ground on the other side from where it came. In the two long searches it walked back west through the woods it had come down, to the camp, and only then turned north-east to the lamp and the truck. Causes: the wide search after the ritual used neither the look-ahead nor the trail, and at night ground it walks through counts as seen only within 15 m, so woods it walked in the dark still counted as unseen. Now cells within 30 m of anywhere it walked this episode count as been to (`BotExploreMap.Walk`), and the wide search leaves them out. (A trail cost on the wide search was tried first: it kept the first leg only just outside the trail, parallel to it.) The east side between the ritual site and the truck has no walkable ground (`CellsProbe`, 40 m blocks with no NavMesh cells around x 360 to 440, z -190 to -310), so the way north-east is back through the corridor it came by.

| Version | Lost / timeout / won | Searched for the truck after the ritual (seconds) |
|---|---|---|
| before (lamp placed, to a seen light after the ritual) | 7 / 7 / 18 | 25, 29, 31, 38, 44, 101, 184 |
| + walked ground left out of the wide search | 7 / 7 / 18 | 30, 30, 32, 34, 44, 90, 117 |

Up to the ritual the two rounds are identical; only the searches after it differ. The two long ones still went to the camp first: in both the camp was not walked either, and nearer (about 295 against 325 m); the bot cannot know which side the truck is on until it sees the lamp, which it first saw about 180 m from it. EditMode tests: 135 of 135 pass. Repeatable; Stalker traces identical with `ml/runs/trace/s6c/`.

### Longer episodes and a wide search late in the game (owner, 2026-12-08; VERIFIED headless at 90%, 4 x 10 episodes, bot player, game preset)

The episode time limit is now 1200 game seconds (`EpisodeManager.maxEpisodeSeconds`, was 600; PROPOSED). With it: 32 bot wins, 7 Stalker wins, 1 timeout (run `20261208-162447`); 5 of the wins took over 600 s. The timeout was not a stuck bot: with two candles by 172 s it explored known zones until 1110 s at 92% seen, while the third candle lay in the one corner it had skipped (north_central, by the Stalker den tunnel). Since then the bot switches to the wide search once it has seen `wideAfterExplored` of the map: at 0.9 (run `20261208-190448`) 33 wins, 7 Stalker wins, no timeouts; the other 39 episodes ended as before within 10 s, the old timeout became a win at 1111 s. The owner then set it to 0.8 (2026-12-08); not tested at 0.8.

The same day the owner added lamps to the ritual area (one a landmark). With them the first replay of Play Episodes (Bot Player, Loss) ended in a bot win (owner, Editor), so that menu's loss seeds (from run `20261208-190448`) are out of date: record new ones from the next headless run. Not tested headless since the lamps and the 0.8 setting.

### Stunning while backing away (owner, 2026-12-08; not tested)

After watching a Runner episode (the Stalker got on top of the bot, out of its view, and hit it three times; up close the aim often dropped to the ground) the owner asked for stunning on the move. `BotThreat` now gives the stun (and facing) plan a goal `backStep` (4 m) away from the Stalker, straight back or up to 70 degrees to either side where the NavMesh allows a straight walk; the driver walks relative to the view, so the bot backs away with eyes and light on the Stalker. Nearer than `aimNoPredict` (8 m) it aims at where the Stalker is instead of where it is going (the up to 0.5 s prediction overshot past the bot), and the aim's wander shrinks with distance (`aimNoise` x distance / beam range, at least a quarter). All PROPOSED.

### Looking around after a capture (owner, 2026-12-08; not tested)

After being dragged off and put down elsewhere (a jump of more than 10 m between two decisions) the bot turns on the spot again, as at the start (`BotObjectives.LookAroundAgain`). PROPOSED. (An 80 m limit on landmarks tried the same day was undone by the owner.)

### The hider reworked (owner, 2026-12-08; not tested)

The owner's rules for the hider: it sprints only when fleeing, taking the candles to the circle or going to the truck (`PlayerBot.sprintOnlyUrgent`); walking into ground mostly unseen (60 % or more of the cells within 30 m) it crouches (`sneakUnexploredShare`, `sneakUnexploredRadius`); it looks left and right on every walk, wider and faster (`scanAlways`, scan 70 degrees every 4 s); it never hides while the Stalker is coming at it or hunting it, and gives up a hiding spot it is on its way to when that happens (`BotThreat.noHideWhenCharged`). PROPOSED values.

### Debug view for play-testing (owner, 2026-12-08; not tested)

`PlayerBot.OnDrawGizmos` (toggles `showGizmos`, `showExploreCells` under Debug view) draws, while it runs: the explore cells (grey unseen, green looked over, blue walked, magenta given up on), the NavMesh path (white) and goal (cyan, red when fleeing) with its option, target and reaction written above the bot, the deliberate look line (yellow), its trail (pale blue), the danger ring it avoids (red), the Stalker seen (red) or last sensed (orange) and last heard (purple), candles, lamps, landmarks and the hiding spots it knows (the one it goes to bright). Read-only accessors added for it: `BotObjectives.AvoidPoint`, `AvoidRadiusNow`, `AvoidActive`, `SkippedCells`; `BotDriver.PathCorners`.

### Ground looked over as far as it sees (owner, 2026-12-08; not tested)

In the owner's run `ml/runs/gameplay/20261209-001715-fb624b.jsonl` (day) the hider zig-zagged 110 s around the start: it could see a candle up to 120 m but counted ground as looked over only within 30 m (`BotExploreMap.lookCover`). Each look now covers ground out to the range it sees now (the daylight range, or the beam's reach with the light on, at least `lookCover`), at most `lookCoverMax` (80 m); `BotSenses.CanSee` still decides each cell (view cone, light, clear line). At night nothing changes (the daylight range is 15 m). PROPOSED.

### The third candle in the timeouts (owner, 2026-12-09; not tested)

In the five timeouts of the 2026-12-09 persona round the bot held two candles. Four missed `candle_1` at the back of the den cave: with the owner's visit point it walked in looking back at the landmark at the mouth and counted the landmark visited from 15 m (9 m for the goal), so it turned round about 11 m short. Now a landmark whose visit point lies more than 5 m from it is walked to within 3 m, looking ahead and around, and counts as visited only within 4 m of that point (`BotObjectives`, `BotMemory.VisitLandmarks`). One missed `candle_5`: at dusk it passed within 2 m of it looking sideways, and the ground within `nearCover` (6 m) counted as looked over whichever way it faced; now only the ground in front of it does (`BotExploreMap.Look`'s `facing`, `BotSenses.FacingFlat`). PROPOSED.
When everything it can reach is looked over it no longer forgets the whole map at once (in that timeout it did so at 84 % and explored from scratch for its last 7 minutes): it first tries the ground it gave up on again, then forgets only the ground it looked over from farther than `BotExploreMap.closeLook` (15 m; `ForgetFar`), and only then everything. PROPOSED.

### Personas visible on every walk (owner, 2026-12-09; not tested)

In the persona round of 2026-12-09 the personas acted differently only after a sign of the Stalker, so they looked alike (owner): the sneaker crouched on 14 % of its moving time and the hider was hidden 7 % of the time; the gap in win rates came mostly from stunning (the fighter reacts fastest and engages from 35 m). The owner asked for the style to apply all the time:
- Sneaker: crouches on every walk from dusk on (daylight range below 60 m, `PlayerBot.crouchBelowRange`) and in ground mostly unseen (40 % of the cells within 30 m, `sneakUnexploredShare`), without sprinting; its light comes on only in deep night (`lightBelowRange` 20 m; the night daylight range is 15 m).
- Hider: on its way it slips into a known hiding spot within 25 m that adds at most 12 m to the walk, stays 3 s looking around, and goes on (`coverHopRange`, `coverHopDetour`, `coverPause`; the same spot again only after 90 s, `coverRevisit`; given up after 20 s or when unreachable); logged as the `bot.decision` option `cover`. Seen farther than 20 m (`fleeSightRange` 20) it hides instead of running.
PROPOSED values.

### Fleeing into the den tunnel (owner's replay, 2026-12-09; not tested)

In the owner's Editor replay of Fighter seed 2054520419 (log `ml/runs/gameplay/20261209-202922-7ee2aa.jsonl`) the bot stunned the Stalker at about (217, -43) and fled north into the tunnel to the back of the Stalker's cave (around x 228, z 24), a dead end. There it stood 11 s and later 13 s with an explore goal 105 m off: the goal lay on the ground above the cave, its path was partial and ended at the cave's back wall, and it walked into the wall until the stuck checks gave up. Its flee and explore choices also alternated every 0.25 to 0.5 s at about 60 m from the stun spot (`fleeClearDistance`). The Stalker was not stuck: it crept in along the tunnel (creep, 3 m/s) and struck within 15 m.
- Flee points with no way on (no walking path about `fleeDistance` further on in the same direction, within 40 degrees, at most twice the straight line plus 5 m) lose 40 points (`BotThreat.WayOn`, `deadEndPenalty`).
- At the end of a partial path 6 m or more from the goal, the goal counts as unreachable at once (`BotDriver.partialGiveUpDistance`).
PROPOSED values.

### Rougher candle pings, and going quiet after a pickup (owner, 2026-12-09; not tested)

With the crouch buff (quieter crouched and walking steps, crouching at 0.6 of walking speed, a crouching player seen at 0.6 of the central range and noticed in the peripheral view within half its range) the hider won 3 of 10 and the sneaker 1 of 10: they were found by candle pings, sprint steps while fleeing, and the open-ground strike, rarely by crouched steps. The owner then asked for:
- A rougher candle ping: the pickup noise lands farther from the player (`RitualSite.pickupPingOffset`, scene values; tried at 60, 45 and 30 m instead of 25, 15 and 5 m in the training copy).
- After a pickup the hider hides in the nearest known spot within 60 m for 20 s (`PlayerBot.hideAfterPickupRange`, `coverPauseAfterPickup`), and the sneaker walks crouched, without sprinting and with the light off for 30 s (`sneakAfterPickup`).
PROPOSED values.

With those (hider 2 of 10, sneaker 2 of 10; runs `20261209-210538`, `20261209-210629`) both still lost mostly before the last candle (5 each) and in the endgame (3 each). The owner then decided (2026-12-09; not tested) that in the endgame every persona runs for the circle: no hiding or sneaking, and instead of fleeing it sprints on to its objective; it still stuns (`BotThreat.Endgame`, set by `PlayerBot` once the candles carried and placed reach the circle's slots).

With spotting taking time, standing still beyond 50 m unseen, the front view at 120 m and the endgame run (runs `20261209-211727` to `20261209-212151`): balanced 9 of 10, fighter 8, hider 4, sneaker 4, runner 1 (5 of its 9 losses in the endgame, where it only stunned when cornered). The owner then had the runner stun earlier in the endgame (`BotThreat.endgameEngageRange` 30 m, `endgameStunCloseRange` 12 m; not tested).

With the runner stunning earlier in the endgame it won 5 of 10 (run `20261209-212702`; 10 endgame stuns, was 1). The owner then raised the bot's night sight (2026-12-09; not tested): a player sees fairly far at night, and the objectives are near lit lanterns anyway. `BotSight.NightRange` 15 -> 35 m (the Stalker's night range); the fighter's `lightBelowRange` 30 -> 38 m so it still uses its light at night; the sneaker (20 m) now walks dark at night.

With the bot's night sight at 35 m (runs `20261209-213346` to `20261209-213744`): fighter 9, balanced 8, sneaker 7 (all candles in 9 games, was 4), runner 4, hider 3. The runner's losses came from the Stalker's `fleeing` strike (seen sprinting away within 40 m: 19 strikes before the endgame in 20 games). The owner then decided (2026-12-09; not tested) that the runner breaks sight instead of outrunning it, again and again: seen within `breakSightRange` (40 m) it walks to the nearest point a trunk or rock hides from the Stalker, and out of its sight it sprints on to the next such point (`BotThreat.breakSight`, `SightBreakPoint`); and on walks it sprints only when it knows the Stalker is more than 80 m away (`PlayerBot.sprintOnlyWhenSafe`).

With the owner's new bushes and a 17:00 start (20 games each, runs `20261210-230156` to `20261210-230828`): fighter 19, balanced 16, runner 13, hider 7, sneaker 5. The hider mostly lost in the endgame (12 of 15 reached it unhurt); the sneaker crouched 69% of the time it moved and was still caught in the open 17 times. The owner then decided (2026-12-12; not tested): `crouchSpeedMultiplier` 0.6 -> 0.68 in MainGame 1; hider and sneaker stun their way through the endgame (`endgameEngageRange` 30 m, `endgameStunCloseRange` 12 m); seeing the Stalker within 60 m they run, breaking sight, instead of making for a bush or sneaking on (`BotThreat.runWhenSeenRange`, with `breakSight`); the hider stays hidden 20 s longer when its last percept was a sound within 30 m (`hideHeardNearExtra`); the sneaker crouches only with no cover within 8 m (`PlayerBot.crouchOnlyInOpen`) and routes from cover to cover within 20 m of the way (`coverRouteRange`).
