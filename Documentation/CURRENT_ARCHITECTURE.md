# Current Architecture

Everything here is **VERIFIED**: read in the code and scene files on 2026-11-12 (commit `15b4fda` plus uncommitted changes), and updated after roadmap stages 0 and 1. If the code changes, update this file.

## Project facts

- Unity 6000.3.2f1, URP 17.3.0.
- Game scripts live in `Assets/Scripts` and `Assets/Scenes`, all in the default `Assembly-CSharp` assembly. There is no assembly definition for game code.
- EditMode tests live in `Assets/Tests/Editor/` (compiled into the default editor assembly; no assembly definition). Run them from the Test Runner window or headless with `-runTests -testPlatform EditMode`. Added in stage 1.
- `com.unity.inputsystem` 1.17.0 is installed. Since stage 3 (2026-11-13) **all player character input uses the Input System**, through actions defined in code in `KeyboardMouseInputSource` (see "Player input"). The template `Assets/InputSystem_Actions.inputactions` is registered as the project-wide actions asset but is not used by any script. Active input handling is "Both", because the pause, map and intro keys and the UI event system still use the legacy Input Manager.
- `com.unity.ml-agents` 4.1.0 is installed (stage 0, 2026-11-12), with `com.unity.ai.inference` 2.6.1. Only the throwaway smoke-test agent in `Assets/ML/Smoke/` uses it; no game script does.
- Stage 0 tooling (not gameplay): `Assets/Scripts/Sim/SimSpeedProbe.cs` (inactive unless added at runtime or the `-simSpeedProbe` argument is passed) and `Assets/Scripts/Sim/Editor/SimToolsMenu.cs` (menu **Lostlight > ML**). Python environment in `ml/.venv`; see [MACHINE_LEARNING.md](MACHINE_LEARNING.md).
- Scenes: `Assets/Scenes/Menu.unity`, `Assets/Scenes/MainGame.unity`. Other scenes belong to imported asset packs.
- All game scripts are UTF-8. Four were converted from Windows-1252 in stage 1 (`StalkerMove.cs`, `GameManager.cs`, `PlayerMovement.cs`, `SunlightControl.cs`); only five em-dash characters changed.
- Structured gameplay logging: `RunLog` and `RunLogSampler` in `Assets/Scripts/Sim/`. See [DATA_COLLECTION.md](DATA_COLLECTION.md).

## Game flow

1. `menuScript` shows the menu; `IntroPanel` plays click-through story text, then loads the game scene.
2. `GameManager` starts in `GameState.Exploration` at 13:00. Time advances at 0.02 hours per second (scene value), reaching the 24:00 cap in about 9 minutes.
3. `Book` (the journal): reading it once triggers a scream, a monster sound and the text "I need to help them...".
4. The Stalker is dormant until activated: the player sees it and then looks away, or comes within 30 m (scene value).
5. The first catch runs `CaptureSequence`: fade, drag animation, blackout, teleport to a fixed wake position, time set to night, state `EscapeSequence`.
6. Later hits call `PlayerHealth.TakeDamage(1)`; health is 3. At zero a death screen appears; `TryAgain` reloads the scene.
7. `EscapeCar`: pressing E at the truck (only once the Stalker is activated) sets `Escaped`, shows credits and **quits the application**.

## Scripts

| Script | Role | Notes |
|---|---|---|
| `Assets/Scripts/StalkerMove.cs` | The Stalker component: tuning values and frame order; logic lives in `Assets/Scripts/AI/Stalker/` | See below |
| `Assets/Scripts/GameManager.cs` | Singleton; holds `GameState`; turns Stalker signals into state; drives day/night and ambience; starts and ends the run log | `hasBeenCaught` flag gates the capture cutscene |
| `Assets/Scripts/PlayerMovement.cs` | Rigidbody movement, sprint, stamina, crouch, jump, footsteps; reads `PlayerInputRouter` | Exposes `CurrentVelocity`, `IsCrouching`, `IsSprinting`, `NoiseLevel`, `InputRouter`. Key binding fields removed in stage 3. |
| `Assets/Scripts/PlayerCam.cs` | View rotation from `PlayerInputRouter` look (degrees) | Sensitivity is applied in `KeyboardMouseInputSource` |
| `Assets/Scripts/MoveCamera.cs` | Camera holder follows a transform | |
| `Assets/Scripts/FlashlightController.cs` | Toggles a spot `Light` on the flashlight press | No battery or cooldown |
| `Assets/Scripts/PlayerHealth.cs` | Health, hit vignette, death screen | Debug key K deals 1 damage in the Editor and development builds only (since stage 3) |
| `Assets/Scripts/CaptureSequence.cs` | First-catch cutscene (singleton) | Roughly 15 s of scaled time; disables player and camera scripts |
| `Assets/Scripts/EscapeCar.cs` | Win condition at the truck; an `Interactable` (usable once the Stalker is activated) | Calls `Application.Quit()` |
| `Assets/Scripts/Book.cs` | The journal; an `Interactable` | Opening it disables `PlayerMovement` and `PlayerCam` until closed |
| `Assets/Scripts/SunlightControl.cs` | Day/night: sun, moon, fog, skybox | Logs to the console every second |
| `Assets/Scripts/AudioManager.cs` | Ambience per `GameState` (singleton) | |
| `Assets/Scripts/PauseMenu.cs` | Pause, settings, restart | Sets `Time.timeScale` to 0 and 1 |
| `Assets/Scripts/MapToggle.cs`, `PlayerMapMarker.cs`, `MapPhoto.cs` | Map UI | `PlayerMapMarker` logs every frame |
| `Assets/Scenes/GameSettings.cs` | Persistent settings singleton (`DontDestroyOnLoad`) | |
| `Assets/Scenes/menuScript.cs`, `IntroPanel.cs` | Menu and intro | |

Scripts that still read the legacy `Input` class: `PauseMenu` (Esc), `MapToggle` (M), `MapPhoto` (P), `IntroPanel` (click). `PlayerHealth` reads K through the Input System in the Editor and development builds only.

## Map (`Assets/Scenes/MainGame.unity`)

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
| Patrol points (`Points`, 13 plus the two above) | Spread over the whole area | Used by `StalkerActions.PatrolStep` |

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

**Not character actions, still on the legacy Input Manager:** pause (`PauseMenu`, Esc), map (`MapToggle`, M), map screenshot (`MapPhoto`, P), intro click (`IntroPanel`). Moving them, and switching active input handling to "Input System" only, would also need the UI event systems changed to `InputSystemUIInputModule`; not needed now. The debug damage key (K) in `PlayerHealth` exists only in the Editor and development builds and logs `debug.damage_key`.

**Mouse scale (OPEN, needs a real mouse):** the legacy "Mouse X/Y" axes were mouse movement × 0.1 (`ProjectSettings/InputManager.asset`); the Input System delta is in pixels, and Unity documents no conversion. The code uses 0.1 (`KeyboardMouseInputSource.LegacyMouseAxisScale`). **Lostlight > Input > Measure Legacy Mouse Scale** (Play mode) measures the real ratio on a given machine. Existing behaviour kept: look speed is mouse delta × frame time, so it depends on frame rate.

Testing note: the Input System does not run actions outside Play mode (checked with a diagnostic test), so keyboard and mouse handling is tested in the built game instead (`keys` trace scenario below).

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
| Memory | `StalkerMemory` | Last seen position and time, current target, seen-by-player timers for activation |
| State management | `StalkerState` | Mode flags (chasing, searching, stunned, attacking, dormant), attack and activation timers, `ModeName`. Applies the game rules that run before any brain: dormant activation and the flashlight stun. Owns every transition: activate, enter chase, lose player, end search, capture, return to patrol, stun, recover. The only place that raises `StalkerSignal` and logs transitions. |
| Decision | `IStalkerBrain` with `ScriptedStalkerBrain` | Runs only while active and not stunned. The scripted brain is the original decision logic: detect or lose the player, chase or search or patrol, when to attack, search timeout. |
| Actions | `StalkerActions` | NavMeshAgent setup and movement (chase, search, patrol, dormant hold, warp), the attack coroutine and damage, animator, footsteps, scream, activation prompt |

Frame order (`StalkerMove.Update`): refresh player, then stun rule, then activation rule; if dormant, hold and animate; if stunned, animate; otherwise brain, then animation and footsteps.

Dependencies: Perception and Memory depend on nothing else. State uses Perception, Memory and Actions (for side effects of transitions). Actions uses Perception, Memory and State flags. The brain uses all four. Public API kept: `Activate()`, `ReturnToPatrol()`, `activated`, `SignalRaised`, `IsChasing`, `IsSearching`, `IsStunned`, `IsAttacking`, `ModeName`.

**The Stalker does not write `GameState`** (since stage 1). `StalkerState` raises `StalkerMove.SignalRaised` with a `StalkerSignal`; `GameManager.HandleStalkerSignal` applies the state change. `StalkerActions.TryKillTarget` still reads `GameManager.Instance` (`GetState`, `hasBeenCaught`).

### Behaviour, with the values set in `MainGame.unity`

The scene overrides most script defaults; these are the values that apply in play (VERIFIED from the scene file).

| Concern | Where | Behaviour |
|---|---|---|
| Activation | `StalkerState.UpdateActivation` | Dormant until the player is within 30 m (`activationProximity`), or looks at it (50°, clear line of sight, within 100 m) for 0.35 s and then looks away for 0.18 s |
| Vision | `StalkerPerception.SensePlayer` | Within 60 m, inside a 120° cone, raycast from 4 m eye height against layers WhatIsGround and VisionObstacle |
| Hearing | `StalkerPerception.SensePlayer` | Distance only: within 50 m (65 m if noise above 3; times 0.45 if crouching). **A silent, motionless player inside the radius is still heard.** |
| Detection result | `StalkerState.EnterChase` | Starts tracking the player; their exact position is used only while they are sensed |
| Chase | `ScriptedStalkerBrain`, `StalkerActions.ChaseStep` | 27 m/s (speed 9 times 3), leading the target by its velocity |
| Losing the player | `ScriptedStalkerBrain` | Changed 2026-11-12 (D18); before, a chase could never be lost. The last known position is recorded only when the player is seen or heard. While chasing an unsensed player the Stalker runs to that position (`StalkerActions.RunTo`), not to the true one. After `chasePersistence` (2.5 s) without sensing, the chase is lost (`ChaseLost`) and a search starts. With the scene values (hearing 50 m regardless of noise, sight 60 m, chase 27 m/s) this requires the player to get out of both ranges. |
| Search | `StalkerActions.SearchStep`, `ScriptedStalkerBrain` | Random points within 6 m of the last known position for `searchDuration` (new field, default 10 s), then `SearchEnded` and patrol. Seeing or hearing the player during the search resumes the chase (`stalker.reacquired`). |
| Patrol | `StalkerActions.PatrolStep` | Random patrol points within 200 m of the **player's true position** (about 20 points in the scene) |
| Attack | `StalkerActions.AttackRoutine`, `TryKillTarget` | Starts within 1.6 m, 2 s cooldown; first hit starts `CaptureSequence`, later hits deal 1 damage |
| Flashlight stun | `StalkerState.UpdateStun`, `StalkerPerception.IsInFlashlightBeam` | Beam within the light's own spot angle and 25 m for 0.8 s stuns it for 8 s. `stunAngle` and `stunBuildTime` are not used by the code. The stun rule also runs while dormant. |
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

Each frame it writes the Stalker's position, rotation, flags, NavMesh agent, animator, `GameState` and player health. Run it with `ml/run_stalker_trace.sh <output>` and compare outputs with `cmp`. A second scenario (`TRACE_SCENARIO=lose`) moves the player out of sight and hearing range right after detection, covering losing the player, the search and the return to patrol. A third (`TRACE_SCENARIO=input`, stage 3) drives the real player controller only through `ScriptedInputSource` (walk, sprint until stamina runs out, crouch, jump, flashlight on and off, turn, look up, strafe) and traces the player instead. A fourth (`TRACE_SCENARIO=keys`, stage 3) plays the same script by pressing keys and moving the mouse on virtual Input System devices, through the human `KeyboardMouseInputSource`; its trace is byte-identical to the `input` trace (verified 2026-11-13), so human and bot input reach the controller identically. A fifth (`TRACE_SCENARIO=contact`, 2026-11-13) keeps the real player controller standing still while the Stalker catches and later hits the player. **Current baselines** (2026-11-13, after the Stalker body and the re-bake with the `Stalker` agent): `ml/runs/trace/baseline_4a/` (git-ignored, local only). Default: catch at frame 815, stun, three hits, death. Contact: catch, three hits, death. Lose: lost at 2.5 s, 10 s search. Input and keys unchanged since stage 3. Not covered: sight activation (line of sight was blocked by terrain in the scripted spot) and finding the player again during a search. Batch mode cannot open the project while the Editor has it open; the script then builds from a synced copy (`TRACE_PROJECT`).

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
- **Not implemented**: hiding, sanity, a ritual or collectibles, a stalk/passive mode, any player-behaviour tracking.
- **Timing uses scaled time** (`Time.time`, `Time.deltaTime`, `WaitForSeconds`) throughout the gameplay scripts, so running faster than real time is possible in principle. Not tested.
