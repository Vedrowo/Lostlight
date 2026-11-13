# Planned Architecture

Status: **DECIDED** at the level of components and their responsibilities (D11 to D15 in [DECISIONS.md](DECISIONS.md), 2026-11-12). Folder paths and per-file changes below are PROPOSED details. Nothing here is implemented yet. Current state is in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md).

## Guiding rules

1. **The decision step is swappable.** A scripted Stalker and a learned Stalker share the same senses, memory and actions and differ only in the brain. This is what makes the thesis comparison fair. (Core of the design.)
2. **Neither AI reads the other's true state.** Both perceive through the same sensing rules.
3. **The real game keeps working.** Training-only behaviour lives behind an explicit training mode and in a separate scene.
4. **Reuse before rewrite.** Existing patrol, chase, search, attack and stun code is kept and reorganised.

## System map

```
Keyboard/mouse ──┐
                 ├─► Input source ─► PlayerMovement / PlayerCam / Flashlight
Player bot ──────┘                          │
                                            ▼
                          Noise events, vision, zones, hiding spots, ritual items
                                            │
                                            ▼
Stalker:  Senses ─► Memory ─► Brain (Scripted | RL) ─► Actions ─► NavMeshAgent
                                            │
                                            ▼
                    Stalker events ─► GameManager (state, audio, day/night)
                                            │
Episode manager (training scene only) ◄─────┤
Run logger ◄────────────────────────────────┘
```

## Components

| Component | Responsibility | Details |
|---|---|---|
| Stalker senses, memory, brain, actions | The enemy AI | [ENEMY_AI_DESIGN.md](ENEMY_AI_DESIGN.md) |
| Input source | One interface for player input, with a keyboard implementation and a bot implementation | **Implemented in stage 3** (`Assets/Scripts/Player/Input/`); [PLAYER_AI_DESIGN.md](PLAYER_AI_DESIGN.md) |
| Noise events | Sounds published with a position and loudness; both AIs hear through this | Replaces the distance-only hearing check |
| Zones | Named trigger volumes over the play area | Used by memory, action targets and logging |
| Hiding spots | Queryable objects the player can enter | New mechanic |
| Ritual items and site | Collect items, light them at a site | New mechanic; gives several objective locations |
| Flashlight cost | Slowly recharging battery (D14) | Without it the stun is a dominant strategy |
| Stalker events | The Stalker raises events; `GameManager` listens and sets state | **Implemented in stage 1** (`StalkerSignal`) |
| Episode manager | Reset, randomise, terminate runs; skip cutscene, death UI and quit | Training scene only |
| Run logger | One record per run | **Foundation implemented in stage 1**; [DATA_COLLECTION.md](DATA_COLLECTION.md) |
| Training scene | Stripped scene over a carved region of the terrain | [MACHINE_LEARNING.md](MACHINE_LEARNING.md) |

## Existing files expected to change

| File | Change | Risk to existing behaviour |
|---|---|---|
| `Assets/Scripts/StalkerMove.cs` | **Done in stage 2**: split into layers, class name and serialized fields kept. | Behaviour parity verified by trace (see CURRENT_ARCHITECTURE.md) |
| `Assets/Scripts/PlayerMovement.cs`, `PlayerCam.cs`, `FlashlightController.cs` | Read from the input source | Medium |
| `Assets/Scripts/GameManager.cs` | Subscribe to Stalker events; add a training-mode flag | Medium; audio and day/night depend on state changes |
| `Assets/Scripts/CaptureSequence.cs` | Skippable in training mode | Low |
| `Assets/Scripts/EscapeCar.cs` | Report the outcome without quitting in training mode | Low |
| `Assets/Scripts/PlayerHealth.cs` | Report death as an event; remove or guard the K debug key | Low |
| `Assets/Scripts/PauseMenu.cs` | Must not fight the training time scale | Low |

All scripts are UTF-8 since stage 1.

## Proposed new locations

| Path | Contents |
|---|---|
| `Assets/Scripts/AI/Stalker/` | Stalker layers and brains (created in stage 2) |
| `Assets/Scripts/AI/PlayerBot/` | The bot |
| `Assets/Scripts/Sim/` | Episode manager, run logger, zones |
| `Assets/Scripts/Mechanics/` | Hiding spots, ritual, noise events |
| `Assets/Scenes/TrainingArena.unity` | Training scene |
| `Assets/ML/Models/` | Trained model files |
| `ml/` (repository root) | Training configuration, results, analysis scripts |

## Known conflicts

- `AGENTS.md` says to use the Input System, but the code uses legacy input. The proposal wraps legacy input and does not migrate. OPEN.
- Adding an assembly definition for game code would enable proper tests but touches every script reference. Not proposed for the base.
