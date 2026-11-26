# Stage 4 Plan: Mechanics and Environment

Status: **AGREED** 2026-11-13 (D21 to D27; the owner accepted all proposed defaults). Progress is in "Step status" below. Decision markers **[DECISION n]** refer to D21 to D27 in [DECISIONS.md](DECISIONS.md). The current map is described in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md) ("Map").

Split of work:
- **The owner** edits the map, places assets, designs the atmosphere and play-tests for tension.
- **The coding agent** implements systems, states exactly what the map needs, and checks the map technically.

## Guiding rules for every mechanic

1. **Fair information.** Each AI senses through the same rules a human is subject to. The Stalker hears noise events, not the player's position; the bot sees through its own view cone.
2. **Discrete, logged events.** Every mechanic writes `RunLog` events, so runs can be measured and both AIs' behaviour explained.
3. **Data on components, not in scripts.** Zones, hiding spots, ritual spawn points and noise values live on scene components the owner places and tunes in the Inspector.
4. **No ML-Agents in gameplay code.** The future RL brain reads the same perception and memory as the scripted brain.
5. **Testable headless.** Each mechanic gets a deterministic trace scenario or EditMode test, as in stages 1 to 3.

## Mechanics: current state and proposal

### 1. Interaction (prerequisite)

- **Now:** `Book` and `EscapeCar` each check distance (3 m) and view angle (30°) themselves, and both react to the same E press.
- **Proposal:** one `PlayerInteractor` on the player picks the single best `Interactable` in range (in view, closest to the screen centre). It shows one prompt and triggers it on the Interact action.
  - `Book` and `EscapeCar` become interactables with the same range and angle.
  - Hiding spots, ritual items and the ritual site use the same system, and so will the bot.
  - Behaviour change: only one object can trigger per press. Today the two objects are 385 m apart, so this never matters in practice.

### 2. Noise

- **Now:** `PlayerMovement.NoiseLevel` is speed (times 0.6 when crouched). Stalker "hearing" is a distance check: within 50 m the player is heard even standing still (65 m if noise is above 3, times 0.45 if crouched). Footstep audio already varies by stance.
- **Proposal:** a `NoiseEvent` (position, loudness as an audible radius in metres, source, kind) published on a scene `NoiseSystem`.
  - **Sources, in order of priority:**
    1. Player footsteps, using the existing step timer in `PlayerMovement.HandleFootsteps`: crouch, walk and sprint radii.
    2. Jump landing.
    3. Interactions: entering or leaving a hiding spot, picking up an item, lighting the ritual site.
    4. Stalker footsteps and scream, so the player and the bot can hear the Stalker.
  - **Propagation:** heard if distance is within the radius times an occlusion factor. A cheap raycast against the vision-obstacle layers reduces the radius when something solid is in between.
  - **Stalker:** `StalkerPerception` hearing uses noise events instead of distance. A heard noise updates the last known position, at the noise's position. Standing still or hiding makes no noise.
  - **Gameplay impact:** this is the biggest gameplay change in stage 4. It makes stealth possible and gives the Stalker something real to investigate. **[DECISION 1]**

### 3. Zones

- **Now:** none. The 13 patrol points are scattered, and patrol picks points within 200 m of the player's true position.
- **Proposal:** a `Zone` component on a trigger volume (id, display name, type tags such as open, forest, camp, lair, ritual, hiding cluster). A `ZoneRegistry` answers "which zone is this point in" and "what is in this zone" (patrol points, hiding spots, spawn points).
  - Zones are used for:
    - logging (the zone of player and Stalker in samples and events);
    - Stalker memory (when each zone was last checked, where the player was last seen);
    - action targets for the future RL brain (D12: action type plus target zone);
    - the bot's map knowledge.
  - The Stalker never learns which zone the player is in from the zone system; only from its senses.
  - Recommended size: 10 to 14 hand-placed zones covering all walkable ground with no overlaps. **[DECISION 6]**

### 4. Hiding spots

> **Changed by D31 (2026-11-23):** hiding is crouching inside a bush with the flashlight off, without interaction, entry or exit points. What is built is in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md), "Hiding". The original proposal below is kept for the record.

- **Now:** none.
- **Proposal:** a `HidingSpot` interactable with these placed points:
  - an *entry* point where the player stands to enter;
  - a *hidden* camera position with a limited look-around angle;
  - an *exit* point;
  - a *search* point where the Stalker stands to check the spot, which must be on the NavMesh.
- **While hidden:**
  - movement is disabled and footsteps stop (no noise);
  - the flashlight is forced off;
  - the player is invisible to Stalker sight;
  - heartbeat audio can play (`heartbeat.wav` exists).
- **The Stalker side:**
  - If it sees the player enter, it remembers which spot.
  - A new `CheckHidingSpot` action makes it walk to the search point and search for a moment. If the player is inside, they are found.
  - The scripted brain uses this when it lost the player near spots it saw used, or that the player used before (the "learns hiding spots" note).
- The bot uses the same interaction. **[DECISION 3]**

### 5. Ritual (D15)

- **Now:** none. The truck becomes usable once the Stalker is activated. The journal starts the story only.
- **Proposal:**
  - `RitualItemSpawn` markers: the owner places 6.
  - `RitualItem` pickups: 3 are spawned at random markers, chosen from the run's random seed so runs can be reproduced.
  - `RitualSite`: the owner places it; it lights items one at a time or all at once.
  - `RitualManager`: tracks progress, writes log events, and unlocks the truck when the ritual is complete (D15).
  - Lighting adds a visible light and makes a loud noise, so it is a risk the player chooses when to take.
  - Visual suggestion: a ring of the existing `PT_Menhir_Rock_02` standing stones.
- **Needs the owner:** what the items are, and how lighting works. **[DECISION 4]**
- **Decided 2026-11-24 (D32):** the items are the owner's candles; they are placed on the circle's three spots, light together once all are placed, and the Stalker is then exorcised in the circle. This replaces lighting one at a time (D25).

### 6. Flashlight battery (D14)

- **Now:** on/off toggle with no cost. Stun needs about 0.8 s of beam within 25 m and lasts 8 s.
- **Proposal:** a `FlashlightBattery` on the flashlight.
  - The charge drains while the light is on and recharges slowly while it is off.
  - At zero the light shuts off and won't turn on until a minimum charge is back.
  - A battery bar next to the stamina bar; the human sees it, so the bot may know it too.
  - Logged: on and off, empty, recharged.
- This turns the stun into a resource decision. **[DECISION 2]**

### 7. Navigation

- **Now:** one humanoid NavMesh (radius 0.5, height 2) for everything, stored in the `_Recovery` folder.
- **Proposal:**
  - **Move the baked NavMesh into the project properly.** A menu item will bake and save to `Assets/Scenes/MainGame/`. Re-bake after every map edit.
  - **Give the Stalker its own agent type** sized to its body, so it can't squeeze through gaps meant for the player. Hiding spots can then rely on that. **[DECISION 5]**
  - **Keep the humanoid agent for the bot's path planning** (stage 6). It matches the player capsule.
  - **Check for disconnected NavMesh islands and unreachable points.** An editor check will report patrol points, hiding-spot search points and item spawns that are off the NavMesh.

### 8. Stalker patrol (affects both brains)

- **Now:** patrol picks points within 200 m of the player's **true** position, a hidden cheat. For a fair thesis comparison, both brains should get the same, explicit information. **[DECISION 7]**

## Implementation order

Each step ends with tests, a play-testable build and updated docs. Map work runs in parallel.

| Step | Content | Needs from the owner |
|---|---|---|
| 4a | Navigation housekeeping (bake menu, NavMesh in `Assets/Scenes/MainGame/`, map check tool); interaction system with `Book` and `EscapeCar` moved onto it | Decision 5 |
| 4b | Flashlight battery and HUD bar | Decision 2 |
| 4c | Noise system; player and Stalker footsteps emit noise; Stalker hearing switched to noise events | Decision 1 |
| 4d | Zones: component, registry, gizmos, logging | Zone volumes placed (Decision 6) |
| 4e | Hiding spots: player side, then the Stalker's check action | Spots placed (Decision 3) |
| 4f | Ritual: items, spawn markers, site, manager, truck unlock | Site and markers placed (Decision 4) |
| 4g | Patrol rework if decided; re-record trace baselines; full play-test | Decision 7 |

Why this order:
- 4a removes a fragile dependency, and everything after it needs interaction.
- 4b is small and self-contained.
- 4c changes the core Stalker feel early, so tuning time is longest.
- 4d to 4f need the owner's map work and benefit from zones already existing.

## Map requirements for the owner

Concrete rules, so nothing has to be rebuilt for the AI later.

**A. Play area.** Today's area is about 485 × 480 m, with the key places in three far corners (spawn and truck NW, lair SW, journal NE). At 27 m/s chase speed, 60 m sight and 50 m hearing, most of it is empty running. **[DECISION 6]** Recommendation: keep the map, but concentrate the playable loop in a core of about 200 × 200 m that holds the ritual, the spawns, the hiding spots and the escape; the rest is approach and backdrop. Stage 5 needs a compact training region anyway, and this core can be it.

**B. Line of sight.**
- Anything that should block the Stalker's sight (and the flashlight stun) must be on layer **7 VisionObstacle**, or on **6 WhatIsGround** if the player should also be able to stand on it.
- Today trees, bushes, fences, the tent and the truck do not block sight.
- Aim for no open sightline longer than about 60 m through the core without some cover in between, so the player can break line of sight.

**C. Hiding spots.**
- About 8 to 12 in the core, at least 25 to 30 m apart, not all visible from one place.
- Each needs a model the player plausibly fits in or behind, for example bush clusters, fallen logs (`PT_*_logs`), the tent, or a rock crevice.
- Each needs about 1.5 m of flat NavMesh ground in front of it for the Stalker's search point.
- Place them as empty objects first; I'll give you the component and its gizmos.

**D. Ritual.**
- One site, reachable from several directions, in the open enough that lighting it feels exposed.
- Six item spawn markers, each at least about 50 m from the site and from each other, with mixed risk: some near cover, some exposed.

**E. Zones.** 10 to 14 box volumes covering all walkable ground of the core with no overlaps, each with a meaningful name (Camp, Ritual Circle, North Woods...). I'll provide the component, coloured gizmos and a coverage check.

**F. Navigation.**
- After each map edit, bake (menu provided in step 4a).
- Then check the coverage report: every patrol point, search point and spawn marker must be on the NavMesh and reachable from the Stalker's spawn.
- Avoid gaps narrower than the Stalker's agent unless the gap is meant to be player-only.
- Keep slopes the player can climb (≤ 45°) where the Stalker should follow.

**G. Patrol points.** Reuse the 13 existing points, moved into the core so each zone has at least one.

**H. Keep as is:** the bounding planes, the `CaptureSequence` destination points (move them into the core if the lair moves), and the existing UI canvases.

## Decisions needed

1. **Hearing model.**
   - Proposed: silence is not heard.
   - Proposed footstep radii: crouch 5 m, walk 15 m, sprint 35 m, landing 20 m.
   - Proposed interaction radii: hiding 8 m, pickup 10 m, ritual lighting 40 m.
   - Proposed occlusion: halves the radius.
   - All are starting values for play-testing.
2. **Battery.**
   - Proposed: 100 % lasts 30 s of light; recharge 3 %/s when off; usable again from 20 %; no extra cost for a stun.
   - Alternative: each stun costs a chunk, for example 25 %.
3. **Hiding rules.**
   - Proposed: the Stalker finds you if it checks your spot, and that counts as a catch or hit as usual.
   - Proposed: seeing you enter makes it remember the spot.
   - Proposed: no time limit while hidden.
   - Proposed: limited look-around while hidden.
4. **Ritual items and lighting.** What the items are in the story and which model to use (none exists; placeholders until chosen). Lighting one at a time or all at once (proposed: one at a time, each a loud event).
5. **Stalker NavMesh size.** Proposed radius about 0.8 m and height 3.5 m, after checking the model's real size in the scene.
6. **Play area.** Keep the full 485 × 480 m map active, or concentrate play in a core of about 200 × 200 m (recommended).
7. **Patrol near the player's true position.**
   - Proposed: remove it. Patrol becomes zone-based (least recently checked zones first).
   - Proposed: any later "director" hint is an explicit, logged input given to both brains equally.
   - This makes the Stalker easier until noise hearing finds the player.

## Step status

| Step | Status |
|---|---|
| 4a | **Done 2026-11-13.** Interaction system; navigation check (bug with negative agent IDs fixed); Stalker body (D28); owner created the `Stalker` agent type and second surface, re-baked, saved; check reports OK; trace baselines re-recorded (`ml/runs/trace/baseline_4a/`). |
| 4b | **Done 2026-11-15** (play-tested): flashlight battery (D23), HUD bar, logging; 22 EditMode tests pass; Stalker traces unchanged; `battery` trace verifies drain, empty, refusal and recharge. |
| 4c | **Done 2026-11-15** (play-tested; radii raised about 20 %, D29): noise events and noise-based Stalker hearing (D22); player footsteps and landing, Stalker footsteps and scream emit noise; 28 EditMode tests pass; new `noise` trace scenario; Stalker trace baselines re-recorded (`ml/runs/trace/s4c/`). |
| 4d | **Done 2026-11-24** (owner accepted it for the current state of the game). Code 2026-11-15: `Zone`, `ZoneRegistry`, Create Zone and Check Zones tools, zone logging. Map 2026-11-23/24: 12 suggested zones placed in `MainGame 1` and the patrol points extended to every zone (Create Suggested Patrol Points), tunnel entrance rocks excluded from the NavMesh bake; Stalker sight under ceilings and Stalker-NavMesh search points fixed for the tunnels (not yet play-tested). Zones may be revised as the map grows. |
| 4e | **Done 2026-11-23** (play-tested by the owner on six bushes in `MainGame 1`; D31): `HidingSpot`, `PlayerHiding`, `HiddenEffect`, Stalker sight rule and spot checking in the scripted brain, editor tools, logging; 39 EditMode tests pass. Traces not re-recorded (new map; behaviour only changes when the player hides). |
| 4f | **Code done 2026-11-24** (D32): `RitualSite`, `RitualCandle`, `CandleFlame`, `RitualHud`, `StalkerExorcismEffect`, Stalker exorcism and `GameState.StalkerExorcised`, truck unlock, editor tools, navigation check, logging; 44 EditMode tests pass. Set up and play-tested by the owner 2026-11-24 (works); fixes for aiming anywhere on the circle and for player movement after the exorcism play-tested by the owner the same day (works). |
| 4g | **Code done 2026-11-24** (D27): zone patrol (`StalkerPatrol`, area visits in `StalkerActions`, the choice in `ScriptedStalkerBrain.Patrol`, per-zone memory), Check Zones notes zones without points instead of failing; trace harness adapted and baselines re-recorded on `MainGame 1` (`ml/runs/trace/s4g/`); 47 EditMode tests pass. **Waiting for the owner's full play-test** (see "Play-test for step 4g"). |

## Unity setup for step 4a (owner)

Do these in the Editor; each is a few clicks. Save the scene afterwards.

1. **Add the Stalker agent type.**
   - Open Window > AI > Navigation, Agents tab, and add an agent named exactly `Stalker`.
   - Use radius 0.8, height 3.5, step height 0.75, max slope 45.
   - Then select the Stalker in the scene: the NavMeshAgent gizmo cylinder shows the size. If it clearly doesn't match the body, adjust radius and height on the agent type (D26).
2. **Give the Stalker its own NavMesh.** Two different components are called NavMeshSurface in this project, so copy rather than add.
   - On `Terrain`, right-click the existing NavMeshSurface header > Copy Component, then right-click any component header > Paste Component As New.
   - On the new copy, set Agent Type to `Stalker`.
3. **Switch the Stalker to it.** Stalker > NavMeshAgent: set Agent Type to `Stalker` and set its Radius and Height to the same values.
4. **Bake both surfaces** (Bake button on each). New NavMesh files are saved in `Assets/Scenes/MainGame/` instead of `_Recovery`.
5. **Run `Lostlight > Map > Check Navigation`** and read the Console.
   - Fix any patrol point it reports as off the NavMesh: move the point to the ground, or tell me if the ground there should be walkable.
   - Before this step the report listed 6 of 13 points off the NavMesh.
6. **Play once.** The journal and the truck should behave as before. Only one prompt shows at a time.
7. Once the check passes, `Assets/_Recovery/` is no longer needed for navigation. Delete it only if you don't need the recovered scenes in it.

Expected effect: with a larger agent the Stalker keeps a little more distance from obstacles and can't pass gaps narrower than about 1.6 m. That's intended; it is what lets player-only gaps exist.

## Unity setup for step 4d (owner)

Zones are part of your map design; these are the technical rules (map requirement E).

**Shortcut for `MainGame 1` (PROPOSED layout, 2026-11-23):** **Lostlight > Map > Create Suggested Zones (MainGame 1)** creates 12 zones in four rows (south to north), worked out from the landmarks, patrol points, tunnels and bushes. Adjust them, then follow steps 5 to 7. In this layout three zones have no patrol point yet: `central_woods`, `stalker_den`, `truck`.

**Patrol points for `MainGame 1` (PROPOSED positions, 2026-11-23):** the owner chose to keep patrol points and aim for 2 to 3 per zone. **Lostlight > Map > Create Suggested Patrol Points (MainGame 1)** adds 18 points (positions in `ZoneTools.SuggestedPatrolMainGame1`) under `Points`, named on from the existing `PointN`, and appends them to the Stalker's `patrolPoints`. Each is snapped to the Stalker NavMesh (up to 10 m) and skipped if off it, unreachable from the Stalker, or within 15 m of an existing point; the Console lists what was added or skipped. Undo reverts it. Check each point in the Scene view, then run Check Zones and Check Navigation. Note: until step 4g, patrol still picks points near the player's true position, so more points change how closely the patrol follows the player.

| Zone | Centre (x, z) | Size (x × z) | Contains |
|---|---|---|---|
| `camp` | 85, -370 | 130 × 140 | journal, a bush, patrol 0 and 1, the capture wake point |
| `south_woods` | 185, -370 | 70 × 140 | patrol 3 |
| `camp_tunnel` | 255, -370 | 70 × 140 | the camp tunnel, patrol 4 |
| `ritual_site` | 360, -370 | 140 × 140 | player spawn, ritual circle, bridge, a bush, patrol 5 |
| `west_tunnel` | 90, -225 | 140 × 150 | the third tunnel, a bush, patrol 2 (also the capture Stalker destination) |
| `central_woods` | 220, -225 | 120 × 150 | a bush |
| `east_woods` | 355, -225 | 150 × 150 | a bush, patrol 6 |
| `north_west` | 90, -45 | 140 × 210 | wooden board, patrol 11 and 12 |
| `north_central` | 220, -95 | 120 × 110 | patrol 10 |
| `north_east` | 355, -95 | 150 × 110 | patrol 7, 8 and 9 |
| `stalker_den` | 220, 25 | 120 × 130 | the den tunnel, the Stalker's start |
| `truck` | 355, 10 | 150 × 100 | the truck, a bush |

1. **Decide the core first** (D26: about 200 × 200 m). Zones only need to cover the core and the routes into it. Areas outside all zones are logged as `none`.
2. **Create each zone** with **Lostlight > Map > Create Zone**. A 60 × 60 m box appears under a `Zones` object at the centre of your Scene view.
   - Move it, and rotate it around Y if useful.
   - Size it with **Scale X and Z**, which are metres. Scale Y only sets how tall the gizmo is drawn; height is ignored.
   - Tunnels are always under non-walkable terrain (D30), so a tunnel can be its own zone: the flat box may cover the hill above it.
3. **Fill in the Zone component:**
   - `zoneId`: short, unique, lower case, no spaces, for example `camp`, `north_woods`, `ritual_circle`. It appears in every log, so don't rename it later without a reason.
   - `displayName`.
   - `tags`: what kind of place it is; several are allowed.
4. **Size them sensibly:**
   - 10 to 14 zones;
   - each roughly 40 to 80 m across, so the Stalker can search one in a few seconds;
   - borders along natural edges (tree lines, ridges, paths);
   - no overlaps; edges touching is fine.
5. **Each zone needs at least one patrol point.** Move existing `Points` children into zones, or duplicate one.
6. **Run Lostlight > Map > Check Zones until it reports OK.** That means no overlaps, at least 95 % of walkable ground covered, and every zone has a patrol point.
7. Save the scene.

## Play-test for step 4g (owner)

First, so the Stalker stops walking through painted trees: run **Lostlight > Map > Create Tree NavMesh Blockers**, press **Bake** on both NavMesh surfaces, run **Lostlight > Map > Check Navigation**, and save. The zones and patrol points from 4d are used as they are. Then play `MainGame 1` and check:
1. Patrol: with the Stalker awake and you hidden or far away, it walks zone to zone (two points per zone, then on), not towards you. The run log's `stalker.patrol_zone` lines name each zone it picks.
2. It covers the map over time and does not keep returning to the same zone; zones it searched recently come later.
3. After losing you it searches, then patrols on from there; it does not head straight back to you.
4. Tunnels, the den and the truck zone: it walks through them without getting stuck.
5. The whole game in one go: journal, candles, ritual, truck; and a run where you get caught, wake up and finish.
6. Feel: if patrol now feels too empty (the Stalker too rarely nearby), the knobs are `patrolZoneChoices`, `maxPointsPerZoneVisit` and `randomSpotsPerZone` on the Stalker, or a later explicit "director" hint shared by both brains (D27).

## Unity setup for step 4f (owner)

1. Place the candles: five spots (D32), spread over different zones, at least 25 m apart, all reachable on foot and on the Stalker's NavMesh. Keep them under `Candles`.
2. Select all candles and run **Lostlight > Ritual > Make Ritual Candles From Selection** (ids `candle_1` to `candle_5`; they appear in the logs).
3. Select `RitualCircle` and run **Lostlight > Ritual > Set Up Ritual Site (Selected Circle)**. It adds `RitualSite`, three `CandleSlot` children (orange gizmos) laid out on the circle, a `StalkerPoint` (blue) in the middle, and the flame material.
4. Move `CandleSlot1` to `CandleSlot3` onto the circle's three candle spots (the candle's bottom is placed on the slot point, so put each slot on the surface), and `StalkerPoint` to where the Stalker should stand.
5. Run **Lostlight > Ritual > Check Ritual** and **Lostlight > Map > Check Navigation**, then save.
6. Play-test: three candles are in the run (the Console says which); pick them up (icons bottom right); place them on the circle; they light, the Stalker appears in the circle and fades out; the truck then works. For a repeatable set of candles while testing, set `fixedSeed` on `RitualSite` to 0 or more (set it back to -1 after).
7. Tune if needed: ceremony timing and `placeNoise` on `RitualSite`; flame size and light are the defaults in `CandleFlame` (the component is added when a candle lights); the fade in `StalkerExorcismEffect`.

## Unity setup for step 4e (owner)

1. In `MainGame 1`, select the six bushes under `Bushes` and run **Lostlight > Map > Make Hiding Spots From Selection**. Each gets a `HidingSpot` with an id made from its name; rename the ids if you like (they appear in logs).
2. Run **Lostlight > Map > Check Hiding Spots**: it lists each spot's footprint (the green box gizmo) and notes spots closer than 25 m to each other or too small to fit the player.
3. Run **Lostlight > Map > Check Navigation**: every spot needs Stalker NavMesh near it (its search point).
4. If a bush's green box is too big or too small, change `footprintScale` (share of the bush's width that counts as inside, default 0.8). For an exact place where the Stalker checks, assign `searchPoint` (an empty child).
5. Save the scene and play-test: crouch inside a bush with the flashlight off (dark vignette fades in); switch the light on (it fades out); let the Stalker watch you hide (it comes to check and finds you); hide out of its sight (it should lose you).

