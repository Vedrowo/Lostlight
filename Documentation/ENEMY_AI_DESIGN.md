# Enemy AI Design (the Stalker)

Status: the layer structure, swappable brain and decision granularity are **DECIDED** (D11, D12). The exact action list, observations and other details are **PROPOSED**. The current implementation is described in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md). Design intent comes from [GAME_DESIGN_NOTES.md](GAME_DESIGN_NOTES.md).

## Layers

**Stage 2 status (VERIFIED 2026-11-12):** the layer split exists in code with the original behaviour unchanged; see the Stalker section of [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md). The "Planned change" column is still PROPOSED and belongs to later stages.

| Layer | Implemented as (stage 2) | Planned change |
|---|---|---|
| **Perception** | `StalkerPerception`: sight cone, hearing of noise events (`NoiseHearing`, since stage 4c), player gaze, flashlight beam | Done in 4c: silence is not heard (D22) |
| **Memory** | `StalkerMemory`: last seen position and time, current target, activation timers | Velocity, time since heard, per-zone check times, player habits, game hint (stages 4 and 7) |
| **State management** | `StalkerState`: modes, transitions, signals, activation and stun rules | Flashlight battery cost (stage 4); training-mode resets (stage 5) |
| **Brain** | `IStalkerBrain.Think(player)`, called every frame while active; `ScriptedStalkerBrain` is the original logic | Decision every ~1 s choosing action type plus target zone (D12); RL brain (stage 7). The interface will change then. |
| **Actions** | `StalkerActions`: chase, search, patrol, attack, presentation | Actions for the new action set below (stages 4 and 7) |

The flashlight stun and the exorcism are rules in `StalkerState` that run before any brain, so a learned brain cannot bypass them. Dormancy and activation were removed in D34 (step M2): the Stalker is active from the start. Modes and moves: [STALKER_MODES_PLAN.md](STALKER_MODES_PLAN.md).

### Brains

- **Scripted brain** (`ScriptedStalkerBrain`, implemented in stage 2): the original logic, plus a losable chase (D18). This is the baseline for the thesis.
- **RL brain**: a trained policy. See [MACHINE_LEARNING.md](MACHINE_LEARNING.md). DECIDED that the learned approach is reinforcement learning.

Both must use identical senses, memory and actions.

## Action set (draft)

| Action | Target | Available when |
|---|---|---|
| Patrol | Zone | Always |
| Investigate last known position | None | A last known position exists |
| Search zone | Zone | Always |
| Check hiding spot | Hiding spot in a zone | Known hiding spots in that zone |
| Stalk (follow out of sight) | None | Player recently perceived |
| Chase | None | Player currently or very recently perceived |
| Attack | None | Player within attack range |
| Back off | None | Recently stunned or in the flashlight beam |

- The policy outputs an action type and a target zone. Unavailable actions are masked.
- Movement stays with the NavMesh; the policy does not control steering.
- Mapping to the owner's three modes: Search covers patrol, investigate, search, check; Passive covers stalk; Active covers chase, attack, back off.
- Not in the draft: make noise, scare, juke, hallucinations. OPEN whether any belong in the base.

## Observations (draft)

Only what senses and memory contain. **Never the true player position.**

- Own position and current zone.
- Whether the player is seen or heard now; time since last seen and last heard.
- Last known player position and velocity, relative to the Stalker.
- Per zone: time since last checked; how often the player was found or hid there.
- Whether the flashlight is on and pointed at the Stalker; stun status.
- Visible objective progress (for example, lit ritual items).

## The "vague awareness" hint

The current patrol uses the player's true position. The proposal makes this an explicit, tunable hint (for example, the player's zone, updated at intervals, with adjustable accuracy), available equally to both brains, and able to be switched off. This mirrors the director idea from Alien: Isolation. OPEN: whether the owner wants it at all.

## Player-habit tracking

Simple running statistics in memory, such as which hiding spots and zones the player uses, how often they run and how often they use the flashlight. These are observations for both brains and realise the "learns about player behaviour" note within a single session.

## Open design points

- Flashlight: is the Stalker only stunned by it, or does it also avoid lit areas?
- Whether daylight restricts the Stalker to passive behaviour.
- Whether the scripted first catch stays in the real game (proposal: yes, bypassed in training). The dormant-until-seen activation was removed (D34).
