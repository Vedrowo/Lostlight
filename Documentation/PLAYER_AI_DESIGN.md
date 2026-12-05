# Player AI Design (the bot)

Status: a rule-based bot driving the real player controller through the input source is **DECIDED** (D3, D11). The personas (Runner, Sneaker, Hider, Fighter, and Balanced held out) and the full-game episodes are **DECIDED** (D47); other details are **PROPOSED**. Nothing here exists in the code yet. The build plan is [STAGE6_PLAN.md](STAGE6_PLAN.md).

## Purpose (DECIDED)

- The owner cannot collect enough data from human players (fewer than five testers).
- The bot simulates a person playing the game, so that runs can be generated for training and evaluating the Stalker.
- It must not use information a real player would not have.

## Design

| Part | Description |
|---|---|
| **Control** | **Interface implemented in stage 3** (see "Player input" in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md)). The bot drives a `ScriptedInputSource` installed with `PlayerInputRouter.SetSource`. It produces the same actions as keyboard and mouse (move relative to facing, look in degrees, sprint, crouch, jump, flashlight, interact) and drives the real `PlayerMovement`, so speeds, stamina and noise are identical to a human's. Verified headless by the `input` trace scenario. |
| **Own state** | What the HUD shows a human: stamina, health, flashlight on/off and battery percent (`FlashlightController.BatteryPercent`, `CanTurnOn`). |
| **Senses** | A view cone from the camera with line of sight, and hearing through the shared noise events: a `NoiseHearing` listening for `NoiseSource.Stalker` (Stalker footsteps 20 m / 35 m when chasing, scream 100 m; implemented in stage 4c, radii PROPOSED). |
| **Knowledge** | Knows the static map layout, as a returning player would. Learns item, hiding-spot contents and Stalker positions only by seeing or hearing them. |
| **Memory** | Last known Stalker position, items found, zones explored. |
| **Decisions** | Rule-based with scored options: explore, go to objective, sneak, flee, hide, use flashlight, wait. Not machine-learned. |
| **Navigation** | Paths from the NavMesh, converted into movement and look input. |

### Personas

Parameter sets that change how options are scored, with added randomness and imperfect reactions:

| Persona | Tendency |
|---|---|
| Runner | Sprints, takes direct routes |
| Sneaker | Crouches, takes long routes |
| Hider | Uses hiding spots at the first sign of the Stalker |
| Fighter | Relies on the flashlight |

One persona is held back from training and used only for evaluation.

## Why rule-based

- Two learning agents at once make training unstable and the results hard to explain.
- The research contribution is the Stalker; the bot is test equipment.
- Time: about a week and a half is budgeted.

## Limitations to state in the thesis

- The Stalker will fit the bot's habits. Persona variety and a held-out persona reduce this but do not remove it.
- The small set of human runs is the only check against real behaviour.

## Open points

- Whether the bot plays the full game or short scenarios. First recommendation (2026-11-12): short scenarios of 2 to 4 minutes; the owner was unsure. Since D45 training episodes follow the full rules, so [STAGE6_PLAN.md](STAGE6_PLAN.md) Q1 recommended the full game, with scenario presets in stage 7 if needed. DECIDED (D47, 2026-12-05): the full game.
- Whether mechanics the bot cannot experience (fear, sanity, hallucinations) need mechanical consequences. Currently proposed to defer those mechanics.
