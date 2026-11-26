# Current Architecture

Everything here is **VERIFIED**: read in the code and scene files on 2026-11-12 (commit `15b4fda` plus uncommitted changes), and updated after roadmap stages 0 and 1. If the code changes, update this file.

## Project facts

- Unity 6000.3.2f1, URP 17.3.0.
- Game scripts live in `Assets/Scripts` and `Assets/Scenes`, all in the default `Assembly-CSharp` assembly. There is no assembly definition for game code.
- EditMode tests live in `Assets/Tests/Editor/` (compiled into the default editor assembly; no assembly definition). Run them from the Test Runner window or headless with `-runTests -testPlatform EditMode`. Added in stage 1.
- `com.unity.inputsystem` 1.17.0 is installed. Since stage 3 (2026-11-13) **all player character input uses the Input System**, through actions defined in code in `KeyboardMouseInputSource` (see "Player input"). The template `Assets/InputSystem_Actions.inputactions` is registered as the project-wide actions asset but is not used by any script. Active input handling is "Both", because the pause, map and intro keys and the UI event system still use the legacy Input Manager.
- `com.unity.ml-agents` 4.1.0 is installed (stage 0, 2026-11-12), with `com.unity.ai.inference` 2.6.1. Only the throwaway smoke-test agent in `Assets/ML/Smoke/` uses it; no game script does.
- Stage 0 tooling (not gameplay): `Assets/Scripts/Sim/SimSpeedProbe.cs` (inactive unless added at runtime or the `-simSpeedProbe` argument is passed) and `Assets/Scripts/Sim/Editor/SimToolsMenu.cs` (menu **Lostlight > ML**). Python environment in `ml/.venv`; see [MACHINE_LEARNING.md](MACHINE_LEARNING.md).
- Scenes: `Assets/Scenes/Menu.unity`, `Assets/Scenes/MainGame 1.unity` (the main scene since 2026-11-17: the owner's remade map; the menu's `IntroPanel.gameSceneName` loads it and it replaces `MainGame.unity` in the build list), and the old `Assets/Scenes/MainGame.unity`. Other scenes belong to imported asset packs.
- All game scripts are UTF-8. Four were converted from Windows-1252 in stage 1 (`StalkerMove.cs`, `GameManager.cs`, `PlayerMovement.cs`, `SunlightControl.cs`); only five em-dash characters changed.
- Structured gameplay logging: `RunLog` and `RunLogSampler` in `Assets/Scripts/Sim/`. See [DATA_COLLECTION.md](DATA_COLLECTION.md).

## Game flow

1. `menuScript` shows the menu; `IntroPanel` plays click-through story text, then loads the game scene.
2. `GameManager` starts in `GameState.Exploration` at 13:00. Time advances at 0.02 hours per second (scene value), reaching the 24:00 cap in about 9 minutes.
3. `Book` (the journal): reading it once triggers a scream, a monster sound and the text "I need to help them...".
4. The Stalker is active from the start of the run (D34, step M2, 2026-11-26): it starts in Neutral in the den and patrols at once. Until M2 it was dormant until the player looked at it and then looked away, or came within 30 m.
5. The first catch runs `CaptureSequence`: fade, drag animation, blackout, teleport to a fixed wake position, time set to night, state `EscapeSequence`.
6. Later hits call `PlayerHealth.TakeDamage(1)`; health is 3. At zero a death screen appears; `TryAgain` reloads the scene.
7. `EscapeCar`: pressing E at the truck sets `Escaped`, shows credits and **quits the application**. With a `RitualSite` in the scene (stage 4f) the truck is usable only once the ritual is complete; without one (old `MainGame`) only once the Stalker is activated.
8. Ritual (stage 4f, D32, see "Ritual"): collect three candles, place them on the circle; they light, the Stalker is exorcised (`GameState.StalkerExorcised`) and the truck unlocks.

## Scripts

| Script | Role | Notes |
|---|---|---|
| `Assets/Scripts/StalkerMove.cs` | The Stalker component: tuning values and frame order; logic lives in `Assets/Scripts/AI/Stalker/` | See below |
| `Assets/Scripts/GameManager.cs` | Singleton; holds `GameState`; turns Stalker signals into state; drives day/night and ambience; starts and ends the run log | `hasBeenCaught` flag gates the capture cutscene |
| `Assets/Scripts/PlayerMovement.cs` | Rigidbody movement, sprint, stamina, crouch, jump, footsteps; reads `PlayerInputRouter` | Exposes `CurrentVelocity`, `IsCrouching`, `IsSprinting`, `NoiseLevel`, `InputRouter`. Key binding fields removed in stage 3. Emits footstep and landing noise events (stage 4c; radii are Inspector fields). `NoiseLevel` is the old speed-based value, still logged as `p_noise` but no longer used for hearing. **Debug flight** (2026-11-17, owner request, Editor and development builds only): double-tap Jump toggles it; Jump rises, Crouch descends, Sprint flies faster (`flySpeed` 10, `flySprintMultiplier` 3, `flyDoubleTapWindow` 0.3 s, `allowDebugFlight`); gravity off but the rigidbody stays non-kinematic, so all colliders still block; no footsteps, landing noise or stamina use while flying; switched off whenever the script is disabled; logged as `debug.fly`. Verified by the owner in the Editor. **Movement model (2026-11-17, owner request: no sideways slipping on slopes, smoother and more realistic):** velocity-based. A sphere cast (radius 0.3 m) finds the ground on layer WhatIsGround. On ground up to `maxSlopeAngle` (50) gravity is off and velocity is steered along the ground surface to the wanted speed with `acceleration` 50 and `deceleration` 60 (m/s²); uphill is slower by `uphillSlowdown` (0.4 × sine of the climb); while moving, `groundSnapSpeed` (1.5 m/s) keeps contact; standing still on a slope does not slide. In the air or on steeper ground, gravity applies and steering is limited to `acceleration` × `airMultiplier`. Jumps ignore the ground rules for `jumpGroundIgnoreTime` (0.2 s). Rigidbody drag is set to 0. Removed fields: `groundDrag`, `slopeDownForce`, `stopDamping`. Play-tested by the owner. **Rough-ground and responsiveness update (2026-11-19, owner request: smoother on terrain seams, running less heavy):**
- The ground check adds a centre ray, uses the flatter of the ray and sphere normals (seam edges no longer count as steep), and smooths the normal (`groundNormalSmoothing` 12).
- Ground control continues for `groundGraceTime` (0.15 s) after losing contact; jumping is also allowed in that window.
- Ledges up to `stepHeight` (0.45 m) are climbed at `stepUpSpeed` (4 m/s).
- Sideways speed is removed at `turnGrip` (120 m/s²) when changing direction, and moving against the wanted direction brakes at the same rate.
- The body capsule gets a frictionless physics material at start if it has none (`frictionlessBody`).
- **Body fit (2026-11-19, owner request):** the camera sits about 1.3 m above the top of the scene's body capsule, so it clipped through low ceilings. With `fitBodyToCamera` the capsule is stretched at runtime (feet fixed) so its top stays `headClearance` 0.35 m above the camera; it shrinks while crouching. Under a ceiling too low to stand up in, the player stays crouched until there is room (sphere cast up, ignoring the player's own body). The ground check and step-up now find the feet from the real capsule (scale included) instead of `playerHeight`, which is only a fallback. The scene file is unchanged. Not yet play-tested.
- While `PlayerMovement` is disabled (journal open, capture cutscene, escape, death), the body is stopped if it is on the ground and that material is swapped for a high-friction one, so it does not drift down slopes; it falls normally in the air. The frictionless material comes back when the script is enabled again.

**Slide (2026-11-19, owner request):**
- Crouching and sliding work only on the ground; Crouch does nothing in the air.
- Starts when Crouch is pressed on the ground (or the player lands with Crouch held) at `slideStartSpeed` (10 m/s) or more, or at any walking speed of at least `slopeSlideMinSpeed` (2 m/s) when moving downhill (within about 60° of straight down) on a slope of at least `slopeSlideMinAngle` (12°). A slide start adds `slideStartBoost` (2 m/s), but only if the previous slide ended at least `slideBoostCooldown` (1.5 s) ago, so slide-jump chains cannot stack it.
- Jumping out of a slide is possible only after the slide has lasted `slideJumpMinTime` (0.3 s). It adds up to `slideJumpBoost` (2.5 m/s) of forward speed, up to `slideMaxSpeed`, scaled by two factors (rebalance, 2026-11-19, owner request): slope along the slide (full at `slideJumpFullBoostAngle` 15° downhill, `slideJumpFlatShare` 35 % on flat ground, none at `slideJumpNoBoostUphillAngle` 5° uphill or steeper) and speed (full up to `slideJumpBoostFadeStart` 16 m/s, none at `slideJumpBoostFadeEnd` 24 m/s). So chains build speed downhill but not uphill or endlessly. It costs `slideJumpStaminaCost` (10 % of `maxStamina`); without that much stamina the slide cannot be jumped out of. Stamina does not regenerate while sliding or in the air.
- Ends when Crouch is released, below `slideEndSpeed` (3 m/s), on a jump (slide-jump keeps momentum), or on leaving the ground.
- While sliding: speed follows the slope (gravity × `slideGravity` 2 along the ground, minus `slideFriction` 5 m/s²) up to `slideMaxSpeed` 40 m/s; the direction turns towards input at `slideSteering` 60°/s.
- No footsteps while sliding; instead a `slide` noise every `slideNoiseInterval` 0.4 s at `slideNoise` 18 m, plus `slideNoisePerSpeed` 1 m per m/s above `slideNoiseSpeedStart` 8 m/s, at most `slideNoiseMax` 36 m (PROPOSED values).
- Fast landings are louder: `landingNoise` 24 m plus `landingNoisePerSpeed` 1.5 m per m/s of horizontal speed above `loudSpeedStart` 16 m/s, at most `landingNoiseMax` 48 m (PROPOSED values).
- **Momentum (updated 2026-11-19, owner request):** on the ground, any speed above the current target (Sprint released, after a slide) bleeds off at `overspeedDeceleration` 12 m/s² while there is movement input, which leaves time to start a slide without holding Sprint; with no input the player still stops at `deceleration`. In the air, steering turns the momentum but never reduces it (the air speed clamp now only applies to debug flight), so releasing Sprint mid-air takes effect only after landing. Releasing Sprint during a slide has no effect on the slide.
- `IsSliding` is exposed; logged as `player.slide`.

**Movement is complete for now (2026-11-19):** marked complete by the owner after play-testing the ground movement and slide. The hold-still fix for the journal was not play-tested before this. The trace baselines no longer apply (new map and new movement). |
| `Assets/Scripts/PlayerCam.cs` | View rotation from `PlayerInputRouter` look (degrees) | Sensitivity is applied in `KeyboardMouseInputSource` |
| `Assets/Scripts/MoveCamera.cs` | Camera holder follows the camera anchor in `LateUpdate` (2026-11-19, owner requests). Horizontal follow is exact. **Bump smoothing** on the ground only: the camera may trail the anchor height by at most `maxBumpLag` (0.12 m) and settles within about `bumpSmoothTime` (0.06 s); in the air and while flying it follows exactly. **Walk wobble** (`walkWobble`): head bob `bobHeight` 0.035 m per step, sway `swayWidth` 0.02 m and roll `rollDegrees` 0.7° per stride (`strideLength` 2.4 m), plus slow irregular roll `unevenRoll` 0.35°. It scales with speed (full at `fullWobbleSpeed` 8 m/s), fades with `wobbleFade`, and is ground only; roll is only applied while `PlayerCam` is enabled. Snaps on jumps over `snapDistance` (2 m) and when re-enabled. **Slide tilt:** while sliding the view rolls `slideStraightTilt` 2° plus up to `slideSideTilt` 8° away from the sideways drift relative to the view (drifting right tilts left; smoothed by `slideSideResponse`), easing in and out at `slideTiltSpeed`; the walk wobble pauses during a slide. Uses `PlayerMovement.IsGrounded` and `IsSliding`. | Disabled by `CaptureSequence` and on death |
| `Assets/Scripts/FlashlightController.cs` | Toggles a spot `Light` on the flashlight press, subject to the battery (since stage 4b; see "Flashlight battery") | Exposes `IsOn`, `BatteryPercent`, `CanTurnOn` |
| `Assets/Scripts/PlayerHealth.cs` | Health, hit vignette, death screen | Debug key K deals 1 damage in the Editor and development builds only (since stage 3) |
| `Assets/Scripts/CaptureSequence.cs` | First-catch cutscene (singleton) | Roughly 15 s of scaled time; disables player and camera scripts |
| `Assets/Scripts/EscapeCar.cs` | Win condition at the truck; an `Interactable` (usable once the ritual is complete; on a map without a ritual, once the Stalker is active, which since D34 is from the start) | Calls `Application.Quit()` |
| `Assets/Scripts/Book.cs` | The journal; an `Interactable` | Opening it disables `PlayerMovement` and `PlayerCam` until closed |
| `Assets/Scripts/SunlightControl.cs` | Day/night: sun, moon, fog, skybox | Logs to the console every second |
| `Assets/Scripts/AudioManager.cs` | Ambience per `GameState` (singleton) | |
| `Assets/Scripts/PauseMenu.cs` | Pause, settings, restart | Sets `Time.timeScale` to 0 and 1 |
| `Assets/Scripts/MapToggle.cs`, `PlayerMapMarker.cs`, `MapPhoto.cs` | Map UI | `PlayerMapMarker` logs every frame |
| `Assets/Scenes/GameSettings.cs` | Persistent settings singleton (`DontDestroyOnLoad`) | |
| `Assets/Scenes/menuScript.cs`, `IntroPanel.cs` | Menu and intro | |

Scripts that still read the legacy `Input` class: `PauseMenu` (Esc), `MapToggle` (M), `MapPhoto` (P), `IntroPanel` (click). `PlayerHealth` reads K through the Input System in the Editor and development builds only.

## Map (old `Assets/Scenes/MainGame.unity`)

**Superseded (2026-11-17):** the owner is remaking the map in `MainGame 1.unity`. The facts below describe the old map and are kept for reference until the new map is surveyed.

VERIFIED from the scene file on 2026-11-13 (before stage 4 map work). World coordinates in metres.

**Extent and terrain.** Two terrains: `Terrain` at (-36.7, 0, -459.3), layer WhatIsGround, with the `NavMeshSurface`; and a larger backdrop `Terrain (1)` at (-811, -7, -736). Four `BoundingPlanes` wall off a playable area of about x -31 to 455 and z -451 to 30, roughly **485 × 480 m**. The ground is hilly (heights about 0 to 80). Terrain data is binary, so the exact size and painted trees were not read.

**Key locations.**

| What | Where (x, z) | Notes |
|---|---|---|
| Player spawn, camp (`camping.fbx`), truck (`EscapeCar`) | (0, 0), (-4.5, 2.2), (1.9, 3.7) | North-west corner. The truck stands about 3.7 m in front of the spawn. |
| Stalker spawn and lair (`Bones`: 11 skeletons) | (36, -418), (28, -412) | South-west corner, about 420 m from the spawn |
| Capture wake point / Stalker post-capture point | (30, -416) / (133, -229) | `CaptureSequence` destinations |
| Journal (`Book` on `book_0001a`) | (385, -29) | North-east |
| Scream audio sources (girl, monster) | (403, -313) | South-east |
| Patrol points (`Points`, 13 plus the two above) | Spread over the whole area | Used by the zone patrol (stage 4g) |

**Props in the scene:** 22 rocks (PolyOne, layer VisionObstacle), 23 wooden fences and a gate (Polytope), 6 prefab trees and bushes (more may be painted on the terrain), a poster board, the tent, the truck. There are no buildings and no interiors.

**Navigation.** One `NavMeshSurface` (collect all objects, render meshes, agent type 0 "Humanoid": radius 0.5, height 2, slope 45°, step 0.75). The Stalker uses the same humanoid agent although its eye height is 4 m. **The baked NavMesh is stored in `Assets/_Recovery/0/NavMesh-Terrain 1.asset`**, a crash-recovery folder; deleting `_Recovery` would break navigation. **Check (2026-11-13, `Lostlight > Map > Check Navigation`):** 6 of the 13 patrol points (Point1, 2, 4, 5, 6, 7) have no NavMesh within 2 m, so either the NavMesh (baked 30 March) is stale or those points float above the ground. The Stalker had no collider; since 2026-11-13 it gets one at runtime (see "The Stalker"). **Re-baked by the owner 2026-11-13 19:46:** two surfaces (Humanoid and `Stalker` agent), data in `Assets/Scenes/MainGame/NavMesh-Terrain.asset` and `NavMesh-Terrain 1.asset`; the old `_Recovery` data was deleted by the bake. Scene and project saved 20:12; `Lostlight > Map > Check Navigation` reports OK (both agent types found, all 14 Stalker destinations on its NavMesh and reachable). The 6 patrol points reported off the NavMesh before were caused by the stale March bake.

**Layers that matter.**
- Stalker sight and the flashlight-stun ray are blocked by layers 6 WhatIsGround and 7 VisionObstacle (`obstacleMask`). Rocks (7) and the terrain (6) block sight; trees, bushes, fences, the tent and the truck (layer 0) do not.
- The player's ground check uses WhatIsGround only.

**Audio assets.** All 13 clips in `Assets/Audio` are used, including `StalkerStep1-3` (Stalker footsteps) and `heartbeat`.

**Other asset packs available for reuse:** Polytope (fences, gate, wooden bridge, pine and fruit trees in green, dead, cut, stump and log variants, shrubs, a standing stone `PT_Menhir_Rock_02`, rock piles, grass), PolyOne (11 rock types, 19 skeleton pieces), books (4 variants), the poster board, `MiniCargoTruck`. There are no lantern, battery, closet or building assets.

## Player input

Added in roadmap stage 3 (2026-11-13). Every action the player character can take goes through one layer, so a human and the Player AI play through exactly the same mechanics. Files are in `Assets/Scripts/Player/Input/`.

| Piece | Role |
|---|---|
| `PlayerInputFrame` | One frame of player actions. Held: `Move` (strafe, forward; -1..1, relative to facing), `Look` (degrees: yaw right, pitch up), `Sprint`, `Crouch`, `Jump`. Presses (true for one frame): `FlashlightPressed`, `InteractPressed`. Actions only, no game information. |
| `IPlayerInputSource` | Produces a frame; `Kind` names who plays (`human`, `bot:...`) |
| `KeyboardMouseInputSource` | Human input through the **Input System**: an action map built in code (Move, Look, Sprint, Crouch, Jump, Flashlight, Interact), the only reader of character controls. Reproduces the previous legacy setup: WASD and arrows as raw -1/0/1 per axis (2DVector composite, digital mode), gamepad left stick with a 0.19 dead zone, mouse delta × 0.1 × frame time × `GameSettings` sensitivity (`ToLookDegrees`), Space/LeftShift/LeftCtrl held, F/E on press. Binding paths are public fields for later rebinding. |
| `ScriptedInputSource` | Input set by code (Player AI, tests, harness). Held inputs persist; `PressFlashlight`, `PressInteract` and `AddLook` apply to the next frame only. Move axes are clamped to -1..1 like the keyboard axes. |
| `PlayerInputRouter` | Component on the Player (added at runtime by `PlayerMovement.Awake` if absent, so scenes are unchanged). Reads the active source once per frame in `Update` with execution order -100, before every reader. `Current` is the frame; `SetSource(source)` hands control to code, `SetSource(null)` back to the keyboard. `PlayerMovement.InputRouter` exposes it. |

Readers: `PlayerMovement` (move, sprint, crouch, jump), `PlayerCam` (look), `FlashlightController` (flashlight), `PlayerInteractor` (interact; see "Interaction").

**How the Player AI connects (stage 6):**
- It creates a `ScriptedInputSource("bot:<persona>")` and calls `router.SetSource(...)`.
- Every frame (or at its own decision rate) it sets the held inputs and presses.
- To move somewhere it must turn the view with `AddLook` and press forward, like a person.
- Its knowledge must come from its own senses, which are separate from this layer.
- Human-like limits (turn speed, reaction time) belong in the bot or in a wrapper around a source.
- Player code has no ML-Agents dependency; an ML agent would be one more source.

**Not character actions, still on the legacy Input Manager:** pause (`PauseMenu`, Esc), map (`MapToggle`, M), map screenshot (`MapPhoto`, P), intro click (`IntroPanel`). Moving them, and switching active input handling to "Input System" only, would also need the UI event systems changed to `InputSystemUIInputModule`; not needed now. The Stalker camera (`Sim/StalkerDebugCamera.cs`, backquote key, D35 request) also exists only in the Editor and development builds: it switches the view to a camera following the Stalker and shows its mode, move, patrol zone, senses, NavMesh path and destination, and a line to the player (green sees, yellow hears, red neither); the player keeps their controls. Not play-tested. The debug damage key (K) in `PlayerHealth` exists only in the Editor and development builds and logs `debug.damage_key`.

**Mouse scale (OPEN, needs a real mouse):** the legacy "Mouse X/Y" axes were mouse movement × 0.1 (`ProjectSettings/InputManager.asset`); the Input System delta is in pixels, and Unity documents no conversion. The code uses 0.1 (`KeyboardMouseInputSource.LegacyMouseAxisScale`). **Lostlight > Input > Measure Legacy Mouse Scale** (Play mode) measures the real ratio on a given machine. Existing behaviour kept: look speed is mouse delta × frame time, so it depends on frame rate.

Testing note: the Input System does not run actions outside Play mode (checked with a diagnostic test), so keyboard and mouse handling is tested in the built game instead (`keys` trace scenario below).

## Flashlight battery

Added in stage 4b (2026-11-15, D23).
- `FlashlightBattery` (`Assets/Scripts/Player/FlashlightBattery.cs`) holds the rules as a plain serializable class, tunable in the Inspector on `FlashlightController`:
  - `secondsOfLight` 30: a full charge lasts 30 s while on;
  - `rechargePercentPerSecond` 3: recharges while off;
  - `minPercentToTurnOn` 20.
- `FlashlightController`:
  - refuses to switch on below 20 %;
  - forces the light off when the charge runs out;
  - otherwise only changes the `Light` when toggled, as before. The Stalker's stun check still reads `Light.enabled`, and a stun costs nothing extra.
- HUD: `FlashlightController.batteryBar` (optional Slider). If unassigned, a copy of the stamina bar named `BatterySlider` is created at runtime 8 px below it, in amber; red while too low to switch on. The scene file is unchanged.
- Logged: `player.flashlight` (now with `battery`), `player.flashlight_refused`, `player.battery_empty`, `player.battery_usable`, and `p_battery` in samples.
- Verified by 6 EditMode tests and the `battery` trace scenario:
  - on at 1 s;
  - empty and forced off at about 31 s;
  - a switch-on at 33 s (5.9 %) is refused;
  - a switch-on at 40 s (26.9 %) works.

## Noise and hearing

Added in stage 4c (2026-11-15, D22), files in `Assets/Scripts/Noise/`.

| Piece | Role |
|---|---|
| `NoiseSystem` | `Emit(position, radius, source, kind)` publishes a `NoiseEvent` and logs `noise`. Audibility rule: distance ≤ radius × (0.5 if covered) × listener sensitivity. Cover = `Physics.Linecast` from 0.5 m above the noise to the listener's ear against the listener's occluder layers. |
| `NoiseHearing` | A listener's ears (plain class). Judges each noise at the moment it is made, keeps the latest audible one, and hands it over once (`TryConsume`, maximum age 0.5 s). Filters by source, so the Stalker hears only the player. The Player AI can use it to hear the Stalker. |

Sources:
- **Player:** footsteps on each step sound (`PlayerMovement.HandleFootsteps`: crouch 6 m, walk 18 m, sprint 42 m by code default; `MainGame 1` has crouch 5, walk 15, sprint 35; since D35 walking and sprinting are multiplied by `footstepNoiseMultiplier` 1.5, so 22.5 m and 52.5 m in `MainGame 1`, crouching unchanged; using the same stance rule as the step rhythm) and landing after at least 0.25 s in the air (24 m); values from D29 (D22 raised about 20 %).
- **Stalker:** footsteps (20 m walking, 35 m chasing) and the scream (100 m). These Stalker radii are PROPOSED; nothing listens to them until the Player AI exists.
- **Later:** interactions (hiding 8 m, pickup 10 m, ritual lighting 40 m) come with steps 4e and 4f.

**Stalker:**
- Ears are at eye height, occluders are its `obstacleMask` (WhatIsGround, VisionObstacle), and `StalkerMove.hearingSensitivity` replaces the removed `hearingRadius` and `loudHearingMultiplier`.
- A heard noise keeps a chase alive and sets the last known position to the noise's position.
- Leading the target with its velocity now happens only while the player is seen; otherwise the Stalker runs to the last known position.

Unchanged: sight and the 30 m proximity wake-up. Patrol near the player's true position was replaced by the zone patrol in 4g (D27).

**Verified:**
- 6 EditMode tests: audibility, cover with a real collider, sensitivity, source filter, read-once, age limit, emit-to-listener.
- The `noise` trace: crouch-walking from 32 m to 12.8 m behind the Stalker is not heard, and standing still is not heard.
- An earlier run of the same scenario: one walk step (made while coming out of a crouch and still coasting) was heard at 12.7 m and started the chase.

## Zones

Added in stage 4d (2026-11-15), files in `Assets/Scripts/Zones/` and `Assets/Scripts/Sim/Editor/ZoneTools.cs`. **No zones are placed in `MainGame` yet**; the owner places them.

| Piece | Role |
|---|---|
| `Zone` | Component on an empty GameObject. Position, rotation around Y and scale X/Z give a box seen from above. Height is ignored, so a zone is a vertical column over the terrain. Fields: `zoneId` (unique, used in logs and by the AI), `displayName`, `tags` (`ZoneTags`: Open, Forest, Camp, Lair, Ritual, HidingCluster, Path, Edge), `gizmoColor`. No collider: a trigger would be hit by the unmasked ground rays in `CaptureSequence` and the trace harness. `[ExecuteAlways]` so it registers in the Editor too. |
| `ZoneRegistry` | All enabled zones. `ZoneAt(point)` (smallest containing zone if they overlap, null outside all), `Nearest(point)`, `IdAt(point)` ("none" outside). |
| `Lostlight > Map > Create Zone` | Adds a 60 × 60 m zone under a `Zones` parent at the Scene view centre, with a unique id and colour, and selects it. |
| `Lostlight > Map > Create Suggested Zones (MainGame 1)` | Creates a PROPOSED 12-zone layout for `MainGame 1` (table in [STAGE4_PLAN.md](STAGE4_PLAN.md), "Unity setup for step 4d") when the scene has no zones yet. |
| `Lostlight > Map > Create Suggested Patrol Points (MainGame 1)` | Adds 18 PROPOSED patrol points under `Points` and to `StalkerMove.patrolPoints`, snapped to the Stalker NavMesh; skips points off it, unreachable, or within 15 m of an existing one (details in [STAGE4_PLAN.md](STAGE4_PLAN.md), "Unity setup for step 4d"). |
| `Lostlight > Map > Create Tree NavMesh Blockers` | Terrain-painted trees are not GameObjects, so the NavMesh bake ignored them: on 2026-11-24 the Stalker NavMesh ran through 369 of the 772 trunks in `MainGame 1` (the same with render-mesh and collider geometry; the tree prefabs' colliders and NavMeshObstacles do not reach the bake). The tool puts one invisible Not Walkable `NavMeshModifierVolume` per trunk (trunk radius = the prefab collider's radius times prefab and instance width scale, 6 m tall) under `_TreeNavBlockers` (tag EditorOnly, left out of builds) and replaces any earlier set. Re-run after painting trees, then re-bake both surfaces. Tried on a copy: after the bake no NavMesh inside any trunk for either agent. `Check Navigation` notes when the blocker count does not match the trees. **Hand-placed trees** (2026-11-26): the bake took only the lowest detail level of each tree's LOD group, a billboard of two crossed vertical planes 15 to 24 m wide, so it cut an X out of the NavMesh while the trunk itself did not block (the plain `Trunk` prefab blocked nothing). Fixed in the prefabs: the billboards `tree1LOD`, `tree2LOD`, `tree3LOD` have a NavMeshModifier with Ignore From Build, and `Tree01`, `Tree02`, `Tree03` and `Trunk` have a Not Walkable NavMeshModifierVolume on the root sized to their trunk collider (about 1.4 m wide, 6 m tall). Checked on a copy: no X cut, and no NavMesh within 1 m of any trunk. Terrain-painted trees ignore these components and still need the blocker tool. |
| `Lostlight > Map > Check Zones` | Read-only report. Missing or duplicate ids, empty zones, overlaps, the share of walkable NavMesh ground inside the zoned rectangle covered by zones (problem below 95 %, with the largest uncovered spots), patrol points outside zones, zones without a patrol point. |

**Uses so far:**
- Logging: `p_zone` and `s_zone` in samples, and a `zone.change` event when the player or the Stalker enters another zone.
- Used by the Stalker's zone patrol and its per-zone memory since step 4g (D27, see "The Stalker"); RL action targets come in stage 7 (D12).

**Verified:**
- 7 EditMode tests: height ignored, rotation, distance, smallest wins, nearest, overlap share, registration.
- Both tools tried on a copy of `MainGame` with two test zones: 100 % coverage between them, patrol points listed.

## Hiding

Added in stage 4e (2026-11-23, D31), files in `Assets/Scripts/Hiding/` and `Assets/Scripts/Sim/Editor/HidingSpotTools.cs`. Set up on six bushes in `MainGame 1` and **play-tested by the owner (2026-11-23): works** (VERIFIED).

| Piece | Role |
|---|---|
| `HidingSpot` | Component on a bush. Its footprint is the box around its renderers, width and depth scaled by `footprintScale` (0.8); the player's feet must be inside (up to 1 m below the renderers). No collider, for the same reason as zones. Optional `searchPoint`. `[ExecuteAlways]`, green gizmo. `HidingSpotRegistry.SpotAt(feet)`. |
| `PlayerHiding` | Added to the Player at runtime by `PlayerMovement.Awake`. Hidden = in a spot, crouching, flashlight off, movement enabled and not flying (`ComputeHidden`). Moving while crouched in the spot stays hidden. Entering a new spot emits a `hide` noise of 8 m (D22). Logs `player.hidden`. |
| `HiddenEffect` | Runtime overlay canvas (sorting order -100, below the HUD): a dark green vignette that fades in while hidden (`maxAlpha` 0.85, `fadeSpeed` 4). |
| `PlayerMovement.FeetPosition` | Bottom of the body capsule, used for the spot test. |

**The Stalker side** (hiding is a sight rule, like walls, so both brains get it through perception):
- `StalkerPerception.SensePlayer`: a hidden player is not seen. If the Stalker was seeing the player in the frame before they became hidden, the percept carries `SawHideIn` (the spot). A hidden player is seen anyway (`RevealedHidden`) when the Stalker is within `hiddenRevealDistance` (3.5 m, horizontal) of them or within 1 m of their spot, with nothing on `obstacleMask` in between. Hearing is unchanged.
- `StalkerMemory`: `SuspectedSpot` (the spot to check now), `SpotsSeenUsed` (every spot it watched the player hide in, kept for the run, D24), `CheckedRememberedSpots`.
- `ScriptedStalkerBrain`: while chasing without sight, it runs to the suspected spot's search point instead of the last seen position. When a search starts, it first checks the nearest remembered spot within `rememberedSpotRadius` (25 m) of where the player was lost. Arriving within `hidingSpotCheckDistance` (2 m) of the search point without finding anyone crosses the spot off; finding the player there is a normal sighting (chase, attack).
- `StalkerActions.SearchPointFor(spot)`: `searchPoint`, or the nearest point on the Stalker's NavMesh to the footprint centre (cached).
- New `StalkerMove` fields: `hiddenRevealDistance`, `hidingSpotCheckDistance`, `rememberedSpotRadius` (PROPOSED values).

**Tools:** `Lostlight > Map > Make Hiding Spots From Selection`, `Lostlight > Map > Check Hiding Spots` (sizes, duplicate ids, spacing below 25 m); `Check Navigation` also checks every spot's search point.

**Verified:** compiles; 4 EditMode tests (`HidingTests`: hiding rule, footprint, flat distance, registry); all 39 EditMode tests pass.

## Ritual

Added in stage 4f (2026-11-24, D32), files in `Assets/Scripts/Ritual/` and `Assets/Scripts/Sim/Editor/RitualTools.cs`. Set up in `MainGame 1` by the owner and **play-tested 2026-11-24: works** (VERIFIED). Fixed after that test and re-tested by the owner (works): the circle can be aimed at anywhere, and the player could not move after the exorcism.

| Piece | Role |
|---|---|
| `RitualSite` | `Interactable` on the ritual circle (`ritual_site`), `RitualSite.Current`. At `Start` it sorts the scene's `RitualCandle`s by id, keeps `activeCandleCount` (3) chosen by `PickActive(total, count, seed)` (`System.Random`, so `UnityEngine.Random` and the Stalker traces are unaffected) and switches the rest off. Seed: command line `-ritualSeed N`, else `fixedSeed` if 0 or more, else a new one; logged in `ritual.setup`. Holds the carried and placed candles. It is in reach when the player stands within `edgeReach` (2.5 m) of the circle's outline and the look ray (up to `aimReach`, 7 m, ignoring the player's own colliders) lands anywhere inside it (outline = the circle's own renderers, measured at `Start`). Using it places one carried candle on the next of `candleSlots` (emits a `ritual` noise of `placeNoise` 20 m, PROPOSED). Usable only in normal play (`PlayerCanAct`: Exploration, Chased, StalkerSearching, EscapeSequence). When every slot is filled the ceremony runs: the Stalker is stopped at once (`StalkerMove.Exorcise`), the candles light `lightInterval` (0.5 s) apart, after `appearDelay` (0.8 s) the Stalker is moved to `stalkerPoint` and `StalkerExorcismEffect` plays (`holdTime` 1.5 s, `fadeTime` 3 s); then `Complete`. Gizmos: orange slots, blue Stalker point. |
| `RitualCandle` | `Interactable` (`candle`) with a `candleId`. Using it hides it and adds it to the carried list. On placing, the same object is parented to the slot with the bottom of its mesh on the slot point. |
| `CandleFlame` | Placeholder flame built at runtime at the top of the candle mesh: an additive particle flame (URP Particles/Unlit; `RitualSite.flameMaterial` keeps the shader in builds, a soft texture is generated) and a flickering warm point light without shadows. |
| `RitualHud` | Runtime canvas: one candle icon per slot in the bottom-right corner after the first candle is found (dim = missing, bright = carried, faint flame = placed, bright flame = lit), and a prompt ("[E] Pick up candle", "[E] Place candle (n carried)") for ritual objects without their own `promptUI`. |
| `StalkerExorcismEffect` | Placeholder exorcism look: agent and colliders off, faces the player, cold light from above, trembles, rises 0.8 m, shrinks to 70 % and fades (materials switched to transparent), then renderers and audio off. |

**Player:** `PlayerMovement.IsMovementState` lists the states with player control: Exploration, Chased, EscapeSequence and, since 2026-11-24, StalkerExorcised (without it the player froze and slid after the ritual).

**The Stalker side:** `StalkerState.Exorcise` (a game rule from outside, like the stun; brains never call it) stops routines and movement, clears all modes, stops hearing, sets `killOnAttack` false, logs `stalker.exorcised` and raises `StalkerSignal.Exorcised`; `GameManager` sets the new `GameState.StalkerExorcised` (exploration ambience). `StalkerMove.Update` returns early while exorcised (mode `exorcised`, stun pose). `PlaceForExorcism` warps it.

**Tools:** `Lostlight > Ritual > Set Up Ritual Site (Selected Circle)` (adds `RitualSite` with interaction range 4.5 m and angle 60 degrees, three `CandleSlot` markers and a `StalkerPoint`, and creates `Assets/Models/Candle/CandleFlame.mat`), `Make Ritual Candles From Selection` (ids `candle_N`, look angle 35 degrees), `Check Ritual` (one site, filled slots, candle count and spacing). `Check Navigation` also checks the Stalker point (2 m) and every candle (4 m) on the Stalker NavMesh.

**Verified:** compiles; 5 EditMode tests (`RitualTests`: seeded choice, spread over seeds, pick-up and placing, aiming at the circle, exorcism signal); all 44 EditMode tests pass.

## Interaction

Added in stage 4a (2026-11-13), files in `Assets/Scripts/Interaction/`.

| Piece | Role |
|---|---|
| `Interactable` | Base class for anything used with the Interact action. Serialized `promptUI`, `maxInteractDistance` (3 m) and `lookAngle` (30°), the same field names `Book` and `EscapeCar` had, so scene values carried over. `CanInteract` (usable now?), `InteractionKind` (log label), `Interact(...)`. Keeps a list of all enabled interactables. |
| `PlayerInteractor` | On the Player (added at runtime by `PlayerMovement.Awake`). Each frame it picks the single usable interactable in reach (distance from the player's body, angle from the camera) with the smallest view angle, shows only its prompt, and calls `Interact` on the Interact press. `Focused` is what a human sees as the on-screen prompt, so the Player AI may use it. Logs `interact`. |

Current interactables: `Book` (journal), `EscapeCar` (truck). Hiding spots, ritual items and the ritual site will be added the same way. Behaviour change against before: only one object reacts to a press; before, two in range at once both reacted (the journal and the truck are 385 m apart, so this never happened).

`Lostlight > Map > Check Navigation` (`Assets/Scripts/Sim/Editor/MapCheck.cs`) reports NavMesh storage, the Stalker agent type, and whether every Stalker destination is on its NavMesh and reachable. It is read-only; run it after every bake. Agent type IDs are arbitrary integers (Humanoid is 0, added types often negative), so the check tracks "found" with a flag; a first version wrongly treated a negative ID as "not found" (fixed 2026-11-13). The report includes diagnostic lines with each agent's name, name length and ID.

## The Stalker

Restructured in roadmap stage 2 (2026-11-12) into layers. **Behaviour is unchanged**: a deterministic trace of 3,000 frames of `MainGame` is byte-identical before and after (see "Equivalence harness" below).

`StalkerMove` (`Assets/Scripts/StalkerMove.cs`) is still the only component on the Stalker. It keeps every serialized field unchanged, so the prefab `Assets/Models/Stalker.prefab` and the scenes are untouched. It creates five plain C# objects (not components) and runs them in a fixed order each frame.

| Layer | Class (`Assets/Scripts/AI/Stalker/`) | Responsibility |
|---|---|---|
| Perception | `StalkerPerception` | Finds the player by tag. Senses sight and hearing (`SensePlayer`), whether the player is looking at it (`ObservePlayerGaze`), the flashlight beam (`IsInFlashlightBeam`), and the target's velocity. Reads only; logs `stalker.senses`. |
| Memory | `StalkerMemory` | Last seen position and time, current target, hiding-spot and zone memory (the activation timers were removed in D34 M2) |
| State management | `StalkerState` | Mode flags (chasing, searching, stunned, attacking, exorcised), the D34 mode and move, attack and start timers, `ModeName`. Applies the game rules that run before any brain: dormant activation and the flashlight stun. Owns every transition: activate, enter chase, lose player, end search, capture, return to patrol, stun, recover. The only place that raises `StalkerSignal` and logs transitions. |
| Decision | `IStalkerBrain` with `ScriptedStalkerBrain` | Runs only while active and not stunned. The scripted brain is the original decision logic: detect or lose the player, chase or search or patrol, when to attack, search timeout. |
| Modes and moves (D34, steps M1 and M3, 2026-11-26) | `StalkerModes.cs` (`StalkerMode`, `StalkerActionKind`, `StalkerActionCatalogue`), `StalkerState.Mode`, `CurrentAction`, `SetAction`, `ScriptedStalkerBrain` | Three modes, each with its allowed moves (catalogue; `SetAction` refuses a move outside its mode); changes logged (`stalker.mode`, `stalker.move`). The scripted brain is organised by mode: **Neutral** = zone patrol; perceiving the player starts a hunt if they are seen within `huntRange` (25 m) or heard within `closeHearRange` (15 m), stalking otherwise. **Active** = the original chase and search (Chase, Attack, CheckSpot, SearchLastKnown); after only hearing the player from farther than `huntRange` for `heardOnlyToPassiveTime` (5 s) it goes back to stalking (`HuntToStalk`, raises `SearchEnded` so `GameManager` restores the state from before the hunt). **Passive** (step M3, `StalkerState.IsStalking`, mode name `stalking`; no signal, so no chase music): see "Passive mode" below. After a flashlight stun it stalks (`RecoverFromStun`, D34). All distances are to where it believes the player is (memory), never the true position. |
| Actions | `StalkerActions` | NavMeshAgent setup and movement (chase, search, patrol, warp), the attack coroutine and damage, animator, footsteps, scream, activation prompt |

**Size** (D38, 2026-11-26): `StalkerMove.SizeScale` is the Stalker object's scale; `EyeHeightWorld` = `eyeHeight` (4) times it, used for sight, hearing, the stun, cover peeking, the debug camera and the trace harness; the runtime body (`bodyRadius` 0.6, `bodyHeight` 3.5) scales with it too. At scale 1 nothing changed. The NavMeshAgent scales by itself; the `Stalker` agent type (radius 0.8, height 3.5) is a project setting and needs changing and a re-bake to match a new size. The model's real standing height could not be measured offline (the rest pose differs from the animated pose).

**Passive mode** (D34 step M3, 2026-11-26; values on `StalkerMove`, headers "Modes" and "Stalking", all PROPOSED; not yet play-tested):
- **Cover** (`StalkerCover`, built once per scene): terrain-painted trees with a collider, hand-placed trees (vertical capsule colliders at least 4 m tall), and rocks on VisionObstacle at least 2 m tall and at most 15 m wide. Map knowledge only.
- **Follow**: walks (`stalkSpeed` 7 m/s since D36, was 4, quiet footsteps: `stalkFootstepNoise` 8 m, volume times `stalkFootstepVolume` 0.35) to a **peek point** at a cover's edge, 35 degrees around from straight behind it, 20 to 35 m from the believed player position, preferring short hops (`followMaxHop` 25 m) and points outside the player's view cone when it knows their facing. A peek point keeps about a third of its body behind the trunk and must have a clear line of sight to the player (checked with a ray), because watching from fully behind a trunk blocked its own view (found in the `stalk` trace). Without cover in range it keeps the distance in the open.
- **Watch**: holds still at the peek point facing the player for 4 to 8 s, then follows again (or sooner if the player leaves the 15 to 40 m band).
- **Make noise**: while watching, seeing the player, not looked at, within 40 m, every 25 to 40 s: a `stalker_snap` noise of 30 m (`NoiseSource.Stalker`) and a sound (`stalkNoiseClip`, or a low-pitched footstep clip as a placeholder).
- **Withdraw**: looked at (`ObservePlayerGaze`, only while it sees the player; uses the player's own camera, not `Camera.main`) for 0.5 s: it moves fully behind cover about 45 m from the player at `withdrawSpeed` 12 m/s (8 before D36). Looked at again within 20 s: 40 % chance it strikes instead.
- **Strike** (to Active, with the scream and `PlayerDetected` as before): the player within 4 m; seen running away (D37); within 15 m, not looking at it, with a NavMesh path; in the open (no cover or hiding spot within 8 m), flashlight off, within 35 m; patience run out (45 to 75 s, random per stalk) while it saw or heard the player in the last 5 s; or a candle was placed on the ritual circle. Logged as `stalker.strike` with the reason.
- **Tracking** (D37): seen running away (faster than `fleeSpeed` 11 m/s, moving away, within `fleeStrikeDistance` 40 m) is a strike (`fleeing`). Only heard and farther than 35 m: it hurries after the sound at `trackSpeed` 12 m/s. Neither seen nor heard for `trackDelay` 1.5 s: it hurries to where the player was heading (last seen position plus last seen velocity times `trackLeadTime` 3 s, at most `trackMaxLead` 30 m, snapped to its NavMesh) and then searches around that point (`SearchStep(centre)`). Logged as `stalker.track`. Verified in the `flee` trace: it hunts a player sprinting away and catches them.
- **Give up**: `stalkLoseTime` 30 s (15 s before D37) without seeing or hearing the player: patrol, starting with the zone where it lost them.
- Verified in the `stalk` trace (D34 M3): it closes in to about 28 m and watches with the player in sight, withdraws to about 49 m when looked at, comes back, watches, and strikes when its patience runs out, then catches the player.

Frame order (`StalkerMove.Update`): refresh player; if exorcised, animate only; then the stun rule; if stunned, animate; (the activation rule and the dormant hold were removed in D34 M2) otherwise brain, then animation and footsteps.

Dependencies: Perception and Memory depend on nothing else. State uses Perception, Memory and Actions (for side effects of transitions). Actions uses Perception, Memory and State flags. The brain uses all four. Public API kept: `Activate()`, `ReturnToPatrol()`, `activated`, `SignalRaised`, `IsChasing`, `IsSearching`, `IsStunned`, `IsAttacking`, `ModeName`.

**The Stalker does not write `GameState`** (since stage 1). `StalkerState` raises `StalkerMove.SignalRaised` with a `StalkerSignal`; `GameManager.HandleStalkerSignal` applies the state change. `StalkerActions.TryKillTarget` still reads `GameManager.Instance` (`GetState`, `hasBeenCaught`).

### Behaviour, with the values set in `MainGame.unity`

The scene overrides most script defaults; these are the values that apply in play (VERIFIED from the scene file).

| Concern | Where | Behaviour |
|---|---|---|
| Start | `StalkerState.StartActive` (from `StalkerMove.Start`) | Since D34 step M2 (2026-11-26): active from the start in Neutral; logs `stalker.activated` with `reason` `start` and sets the animator's `isTriggered` pose; no on-screen prompt. Removed: dormancy, the 30 m proximity wake-up and the look-then-look-away wake-up (`UpdateActivation`, `WhileDormant`, the activation prompt and the memory timers). Their `StalkerMove` fields stay serialized and are marked unused, except `playerSeeAngle` and `activationMaxDistance`, still used by `ObservePlayerGaze` (kept for Passive mode, M3). |
| Vision | `StalkerPerception.SensePlayer` | Since D35 (2026-11-26): a central cone of `fieldOfViewAngle` (120 degrees in the scene) out to `sightRange` (100 m), and a peripheral view of `peripheralViewAngle` (240 degrees) out to `peripheralSightRange` (60 m) in which it only notices the player while their horizontal speed is above `peripheralMotionSpeed` (0.5 m/s); only the 120 degrees behind it are blind (`ViewZoneOf`; angles measured from above, `FlatAngle`). First values 150 m and 70 m saw too far (owner play-test). `detectionRadius` (60 m in the scene) is no longer used. Since D33 it looks at the player's body: rays from its eye to `PlayerMovement.SightEyePoint` (the camera) and `SightTorsoPoint` (55 % of the way from the feet to the camera, on the same axis) against WhatIsGround and VisionObstacle; seen if either is clear (`StalkerPerception.BodyVisible`; the hidden-player reveal uses the same test). Crouching lowers both points. The Stalker's eye is 4 m up, dropping under ceilings (`LookPoint`). Rocks on VisionObstacle are cover (owner play-test 2026-11-26: losing it behind a rock works). The 100 m and 60 m ranges and the movement rule are not yet play-tested. |
| Hearing | `StalkerPerception.SensePlayer` with `NoiseHearing` | **Since stage 4c (D22): noise events only.** A player noise is heard if within its radius × `hearingSensitivity` (1), halved when the line from noise to the Stalker's head crosses layers 6 or 7. Footsteps: crouch 6 m, walk 18 m, sprint 42 m; landing 24 m (D29). Silence is never heard. The Stalker remembers where the noise came from, not where the player is. |
| Detection result | `StalkerState.EnterChase` | Starts tracking the player; their exact position is used only while they are sensed |
| Chase | `ScriptedStalkerBrain`, `StalkerActions.ChaseStep`, `RunTo` | Since D36 (2026-11-26): `chaseSpeed` 17 m/s (was 27, `speed` 9 times `chaseSpeedMultiplier` 3; both fields now unused) with `chaseAcceleration` 30 m/s^2, `chaseTurnSpeed` 720 degrees/s and braking (`HuntSteering`; patrol, search and stalking use the original 8 m/s^2 and 300 degrees/s). Within `closePursuitRange` (6 m) it runs straight at the player; farther away it leads them by at most `maxLeadTime` (0.6 s, was 1 s). While a swing is under way the chase does not steer. Patrol `patrolSpeed` 7 m/s and search `searchSpeed` 8 m/s (both were 9). |
| Losing the player | `ScriptedStalkerBrain` | Changed 2026-11-12 (D18); before, a chase could never be lost. The last known position is recorded only when the player is seen or heard. While chasing an unsensed player the Stalker runs to that position (`StalkerActions.RunTo`), not to the true one. After `chasePersistence` (2.5 s) without sensing, the chase is lost (`ChaseLost`) and a search starts. With the scene values (hearing 50 m regardless of noise, sight 60 m, chase 27 m/s) this requires the player to get out of both ranges. |
| Search | `StalkerActions.SearchStep`, `ScriptedStalkerBrain` | Random points within 6 m of the last known position (since 2026-11-23 only points on the Stalker's own NavMesh with a complete path; chase targets are also sampled on its NavMesh, not play-tested) for `searchDuration` (new field, default 10 s), then `SearchEnded` and patrol. Seeing or hearing the player during the search resumes the chase (`stalker.reacquired`). |
| Patrol | `ScriptedStalkerBrain.Patrol`, `StalkerActions` patrol visit, `StalkerPatrol` | Since 2026-11-24 (stage 4g, D27) by zone, never using the player's position. `StalkerPatrol.BuildAreas`: each zone is an area with the patrol points inside it (a point outside every zone joins the nearest zone); without zones (old map) each point is an area. The brain picks the next area with `ChooseNext`: never checked first (equally old ones nearest first), then least recently checked; among the `patrolZoneChoices` (3) oldest it picks at random, weighted by 1 / (distance + 20 m). A visit walks `maxPointsPerZoneVisit` (2) of the zone's points in random order, or `randomSpotsPerZone` (2) random reachable Stalker-NavMesh spots in a zone without points; a stop counts as reached within max(`waypointTolerance`, stopping distance + 0.25 m), and is skipped if unreachable or after twice its walking time plus 10 s. Finishing a visit marks the zone checked (`StalkerMemory.MarkAreaChecked`); so does the end of a search, for the zone where the player was lost; a zone with nothing to walk to is marked at once. After a chase the visit resumes at its current stop. All values PROPOSED. `patrolRadiusAroundPlayer` is unused (kept as a serialized field). The dormant Stalker with `patrolWhenUnactivated` uses the same rule. Not play-tested yet. |
| Attack | `StalkerActions.AttackRoutine`, `TryKillTarget` | Between swings, while `attackCooldown` runs and the player is closer than `standoffDistance` (3.2 m), it backs off to that distance at `backoffSpeed` 6 m/s facing them (`KeepDistance`, D38) instead of pressing into them; in traces the share of time within 1.8 m after waking fell from 58 % to 29 % (standing still) and 29 % to 15 % (strafing). Since D36: starts within `attackTriggerRange` (2.6 m, centre to centre; was 1.6 m), `attackCooldown` 2 s. Wind-up `attackWindup` 0.3 s: it stops and turns towards the player at `attackTurnSpeed` 400 degrees/s; lunge `attackLungeDistance` 1.5 m over `attackLungeTime` 0.15 s along its facing (not through the player); the hit lands if the player is within `attackReach` 2.8 m and within `attackHitAngle` 100 degrees of its facing; then `attackRecovery` 0.35 s. `stalker.attack_end` logs `connected`, `dist`, `angle`. The old lock, snap and buffered-hit fields are unused. First hit starts `CaptureSequence` and, since D37, is an instant grab (`instantFirstGrab`) when the player is already within `attackReach` and the hit angle, with no wind-up (in the `contact` trace the capture now lands 0.48 s earlier); later hits deal 1 damage. In the `strafe` trace (walking sideways, switching every 1.5 s) 4 of 5 swings connect; standing still 4 of 4. |
| Flashlight stun | `StalkerState.UpdateStun`, `StalkerPerception.IsInFlashlightBeam` | Beam within the light's own spot angle and 25 m for 0.8 s stuns it for 8 s. `stunAngle` and `stunBuildTime` are not used by the code. The stun rule also runs while dormant. Since D38 the beam counts on its head (eye point) or its chest (55 % of the eye height), checked by `StalkerPerception.BeamOn`, so it can be blinded up close. |
| Presentation | `StalkerActions.UpdateAnimation`, `UpdateFootsteps` | Animator bools `isWalking`, `isRunning`, `isAttacking`, `isTriggered`, `isStunned`; trigger `stunned`. Three footstep clips (StalkerStep1-3) are assigned in the scene. |

The scene contains one `StalkerMove` instance with `requireActivation` and `killOnAttack` enabled.

**Body (since 2026-11-13, owner request).** If the Stalker has no collider, `StalkerActions.EnsureBody` adds at startup:
- a `CapsuleCollider` sized from `StalkerMove.bodyRadius` (0.6 m) and `bodyHeight` (3.5 m), in world metres, corrected for the Stalker's scale;
- a kinematic `Rigidbody`.

The radius is capped at `attackStartRange` - 0.5 - 0.2 (0.9 m), so the player's capsule pressed against it is still within attack range. It stays on layer Default, which no sight, flashlight or ground ray tests. The player can no longer walk through the Stalker. Verified by the `contact` trace (real player controller): catch, three hits and death still happen, with contact at about 1.5 to 3 m. **Known risk:** when the player's controller is disabled (journal open, cutscenes, death), a charging Stalker can shove the body and, on a slope, push it through the terrain. Seen once in the `default` trace (where the harness disables the controller) before the 2026-11-13 re-bake; with the new NavMesh that route no longer causes it.

### Equivalence harness

`Assets/Scripts/Sim/StalkerTraceHarness.cs` (inert unless a build is started with `-stalkerTrace <file>`) runs `MainGame` with a fixed frame time and random seed and a scripted player:
- proximity activation, detection, chase and the first catch with the full capture cutscene;
- a second detection, a flashlight stun and recovery;
- three hits and death.

Each frame it writes the Stalker's position, rotation, flags, NavMesh agent, animator, `GameState` and player health. Run it with `ml/run_stalker_trace.sh <output>` and compare outputs with `cmp`. A second scenario (`TRACE_SCENARIO=lose`) moves the player out of sight and hearing range right after detection, covering losing the player, the search and the return to patrol. A third (`TRACE_SCENARIO=input`, stage 3) drives the real player controller only through `ScriptedInputSource` (walk, sprint until stamina runs out, crouch, jump, flashlight on and off, turn, look up, strafe) and traces the player instead. A fourth (`TRACE_SCENARIO=keys`, stage 3) plays the same script by pressing keys and moving the mouse on virtual Input System devices, through the human `KeyboardMouseInputSource`; its trace is byte-identical to the `input` trace (verified 2026-11-13), so human and bot input reach the controller identically. Further scenarios: `fly` (debug flight; only meaningful in a development build, made with `Lostlight > ML > Build MainGame Development Player`, since normal builds compile flight out), `battery`, `noise`. A fifth (`TRACE_SCENARIO=contact`, 2026-11-13) keeps the real player controller standing still while the Stalker catches and later hits the player. **Current baselines**: `ml/runs/trace/d38/` (2026-11-26, git-ignored, local only), recorded from the owner's current `MainGame 1` (its first patrol destination and some stalking spots differ from earlier baselines because the scene changed): D38 stand-off and stun points; the cover list is now sorted, because Unity's object order is not guaranteed and made `default` differ between runs; `default`, `stalk`, `flee` and `contact` re-recorded byte-identical. In `default` the Stalker now stalks from cover after the stun instead of striking at once, so that scenario no longer ends in death; `contact` and `strafe` still cover hits until death. `d38_small/` has `default`, `contact`, `strafe` and `stalk` with the Stalker scaled to 0.65 in the copy's scene: all work (chase, grab, hits, stun, stalking). `track/`: D37 tracking and the instant first grab, with a new `flee` scenario (stand 45 m in front of the Stalker while it stalks, then sprint away from 6 s to 12 s); `default`, `flee` and `strafe` re-recorded byte-identical. `d36/`: the D36 chase and aimed attack, with a new `strafe` scenario (the player walks sideways in front of the Stalker, switching direction every 1.5 s, through the catch and the hits); `default`, `strafe` and `noise` re-recorded byte-identical; `input`, `keys` and `battery` identical to `m3/`. The `noise` scenario was rewritten for a Stalker that patrols from the start: the player is placed once 30 m behind it, follows it crouched (not heard), stands still, then sprints (heard; it stalks, turns, sees and catches the player); walking does not close the gap on a 7 m/s patrol, and every placement is a loud landing. For comparison `d36_old/` has `strafe` and `contact` with the code before D36. `m3/`: Passive mode (D34 M3), with a new `stalk` scenario (stand 45 m in front of the Stalker, look at it from 8 s to 10 s, then look away); `default` and `stalk` re-recorded byte-identical; `input`, `keys` and `battery` identical to `d35b/`. In `noise` it now stalks before it strikes; in `default` it stalks for one frame after the stun and strikes at once (the player is in the open with the light off). `d35b/`: D35 with the 100 m and 60 m ranges and the peripheral movement rule (`d35/` had 150 m and 70 m); every scenario still covers chase, catch and death, `default` re-recorded byte-identical, `input`, `keys` and `battery` identical. `d35/`: the first D35 vision and footsteps on top of `m2/`; every scenario still covers chase, catch, stun, search and death, `default` re-recorded byte-identical, `input`, `keys` and `battery` identical to `m2/`. `m2/`: no dormancy (D34 M2), zone patrol and body-aimed sight; every scenario starts with the Stalker patrolling, `default` re-recorded byte-identical, `input`, `keys` and `battery` identical to before. `m1/` is byte-identical to `d33/` (modes as labels); `d33/`: zone patrol and body-aimed sight (D33); `s4g/` (2026-11-24) has the same scenarios before D33, the first on `MainGame 1`; earlier ones (`s4d/` and before) are from the old map. Since stage 4g the scripted player steps into the Stalker's view (18 m in front of it, every 2 s until it chases) after activation, after the stun and after waking, because the zone patrol no longer walks towards the player (`StalkerTraceHarness.StepIntoView`). The trace script passes `-ritualSeed 0`, so the ritual's candles are the same every run. Results: default: activation, chase, catch, capture, chase, stun, chase, search, hits until death; contact: catch, then hits until death; lose: chase, lost, 10 s search, zone patrol; noise: heard, chase, catch, hits. `default` re-recorded byte-identical; `input` and `keys` identical. The player log shows harmless "Failed to create agent" warnings at start (the agent is enabled before the NavMesh data is added in a build); the Stalker moves normally afterwards. The default scenario switches the flashlight `Light` directly, bypassing the battery. Default: catch at frame 815, stun, three hits, death. Contact: catch, three hits, death. Lose: lost at 2.5 s, 10 s search. Input and keys unchanged since stage 3. Not covered: sight activation (line of sight was blocked by terrain in the scripted spot) and finding the player again during a search. Batch mode cannot open the project while the Editor has it open; the script then builds from a synced copy (`TRACE_PROJECT`).

## Couplings and limitations relevant to the planned work

- **`GameState` mixes concerns**: Stalker behaviour (`Chased`), cutscene steps (`Caught`, `Dragging`, `Blackout`, `GettingUp`) and game flow (`Exploration`, `EscapeSequence`, `Escaped`). `StalkerSearching` is never set. Writers: `GameManager` (on Stalker signals), `CaptureSequence`, `EscapeCar`. The state drives player input, ambience and the day/night cycle.
- **State quirks preserved as found** (stage 1 kept them on purpose; locked in by `Assets/Tests/Editor/StalkerSignalStateTests.cs`):
  - `ChaseLost` restores the previous state only if the state is *not* `Chased`. During a normal chase it is `Chased`, so the state stays `Chased` through the whole search until `SearchEnded`.
  - The remembered previous state starts as `Exploration` and is only updated on detection. A stun that ends before the Stalker has detected the player again (for example right after the capture sequence, when the prompt tells the player to blind it) sets the state to `Exploration` while the player is in `EscapeSequence`. Likely an existing bug; not yet confirmed in play.
  - Recovering from a stun always calls `SetState`, even during the capture sequence.
- **Single-Stalker assumption**: global state, `FindObjectOfType` lookups and singletons.
- **The player can be driven by code** since stage 3 (`PlayerInputRouter.SetSource`).
- **Episodes cannot reset cleanly**: winning quits the application, losing shows UI, the first catch plays a cutscene, and pausing writes `Time.timeScale`.
- **One objective location** (the truck).
- **Not implemented**: sanity, collectibles other than the ritual candles, a stalk/passive mode, any player-behaviour tracking.
- **Timing uses scaled time** (`Time.time`, `Time.deltaTime`, `WaitForSeconds`) throughout the gameplay scripts, so running faster than real time is possible in principle. Not tested.
