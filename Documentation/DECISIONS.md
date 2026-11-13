# Decision Log

Only decisions agreed with the project owner belong here. Proposals live in the design files. Add new entries at the bottom; do not rewrite old ones, supersede them.

| # | Date | Decision | Reasoning |
|---|---|---|---|
| D1 | 2026-11-12 | The game is the practical basis of a diploma thesis on intelligent enemy AI, inspired by Alien: Isolation. The Stalker's perception and decision-making are the core subject. | Owner's stated purpose. |
| D2 | 2026-11-12 | The enemy architecture separates perception, internal state, decision-making and action execution. | Owner's requirement. It also allows a scripted and a learned decision step to be compared on equal terms. |
| D3 | 2026-11-12 | A Player AI (bot) will be built to simulate a human player and generate runs. It must not use information a real player would not have. | No budget for enough human testers (fewer than five available). Privileged information would make the data unrealistic. |
| D4 | 2026-11-12 | The Stalker's learned decision-making uses **reinforcement learning**, choosing among a set of authored actions. | Owner's choice. See "Alternatives" below. The owner accepts the higher cost because there is ample time for tuning after the base. |
| D5 | 2026-11-12 | The base must be done in about two months: pipeline end to end, a first trained policy, baseline comparison. Fine-tuning follows without a hard deadline. | Owner's schedule. |
| D6 | 2026-11-12 | Primary evaluation is how well the enemy does at catching the player, with additional measures such as hits and how far the player is pushed off their route. Tension and believability are the ideal but are harder to measure. | Owner's view that catching is the easiest thing to evaluate. |
| D7 | 2026-11-12 | Game mechanics must support the AI research but gameplay must not be compromised to make the AI easier to build. | Owner's requirement. |
| D8 | 2026-11-12 | The ritual, if built, is "collect and light", not "extinguish". | Owner's own reasoning: the Stalker hates light, so turning lights off makes no sense. |
| D9 | 2026-11-12 | All analysis, architecture and planning are documented in `Documentation/`, with `AGENTS.md` as the entry point. Documentation is updated as decisions and implementation change. | Different models and agents will work on the project and must not depend on conversation history. |
| D10 | 2026-11-12 | Planning phase: no implementation and no changes to existing game systems until the architecture is agreed. | Owner's instruction. |
| D11 | 2026-11-12 | The architecture in [PLANNED_ARCHITECTURE.md](PLANNED_ARCHITECTURE.md) is accepted: four Stalker layers with a swappable brain, an input source for the player, shared noise events, zones, hiding spots, ritual items, Stalker events in place of direct `GameState` writes, an episode manager, a run logger, and a rule-based player bot. | Owner reviewed the proposal and had no changes. Reasoning for each part is in the design files. |
| D12 | 2026-11-12 | The RL policy chooses an action type plus a target zone, about once a second. Movement stays with the NavMesh. | Keeps the learning problem small enough for the schedule and the behaviour explainable. |
| D13 | 2026-11-12 | Training happens in a separate scene on a carved region of the terrain, not on the full map. | Faster runs, clean resets, and a bounded area where the player has meaningful choices. |
| D14 | 2026-11-12 | The flashlight stun gets a cost: a slowly recharging battery. | The stun currently has no cost and would be a dominant strategy. A battery is visible to the player; a cooldown is not. |
| D15 | 2026-11-12 | Ritual: three items, drawn from six possible spawn points, are collected and lit at one site, which then unlocks the truck. Numbers may be tuned in play-testing. | Gives several randomised objective locations, so guarding one spot does not pay. |
| D16 | 2026-11-12 | The implementation roadmap is approved, including the scope split (sanity, hallucinations, endings, daylight gating and scoring wait until after the base). Implementation starts with stage 0. D10 (planning only) is superseded. | Owner approved the roadmap. |
| D17 | 2026-11-12 | **No training of the enemy AI starts without the owner's explicit approval.** Stage 0 is a tooling-only feasibility test. Development order: (1) game mechanics, environment, Stalker architecture and player interaction; (2) Player AI and training environment; (3) final observations, actions, decision architecture and training configuration; (4) only then real enemy AI training, which begins in stage 7. A successful tooling test is not evidence that the game is ready for training. | Owner's clarification after stage 0. The game, map, hiding spots, Stalker restructuring, player mechanics and bot are all unfinished. |
| D18 | 2026-11-12 | The Stalker must be able to lose the player: if the player gets far enough away or otherwise escapes its senses, the chase ends. Implemented as: last known position updated only when the player is seen or heard; an unsensed player is pursued to that position; the chase is lost after `chasePersistence`; then a search of `searchDuration` (new Inspector field, default 10 s, value PROPOSED) before returning to patrol. | Owner's request after stage 2 revealed that a chase could never end except by stun or catch. |
| D19 | 2026-11-13 | Player character input uses Unity's **Input System** (actions defined in code in `KeyboardMouseInputSource`), with the previous controls reproduced. The input abstraction stays independent of ML-Agents. UI and menu keys stay on the legacy Input Manager for now (active input handling "Both"). | Owner preferred migrating now rather than later, provided there was no meaningful reason to stay. Advantages found: device independence and rebinding without touching player scripts, gamepad through the same actions, and simulated-device testing of the real human path. No blocking compatibility issue. |
| D20 | 2026-11-13 | The K debug-damage key works only in the Editor and development builds. | Accidental presses in normal builds would contaminate gameplay data. |
| D21 | 2026-11-13 | Stage 4 plan ([STAGE4_PLAN.md](STAGE4_PLAN.md)) accepted, steps 4a to 4g in that order. | Owner accepted the proposed plan and all proposed defaults below. |
| D22 | 2026-11-13 | Hearing: silence is not heard; the Stalker hears noise events only. Starting radii: footsteps crouch 5 m, walk 15 m, sprint 35 m, landing 20 m; hiding 8 m, pickup 10 m, ritual lighting 40 m; cover halves the radius. Values are tunable starting points. | Makes stealth possible and gives the Stalker real information to act on. |
| D23 | 2026-11-13 | Battery: full charge gives 30 s of light; recharges 3 %/s while off; the light can be switched on again from 20 %; a stun costs nothing extra. | Turns the stun into a resource decision (D14). |
| D24 | 2026-11-13 | Hiding: a Stalker that checks the player's spot always finds them (then a catch or hit as usual); it remembers spots it saw the player enter; no time limit; limited look-around while hidden. | Clear, learnable rules for players and both AIs. |
| D25 | 2026-11-13 | Ritual items are lit one at a time, each a loud event. Placeholder models until the owner chooses what the items are. | Each lighting is a risk the player chooses to take. The item identity is still OPEN. |
| D26 | 2026-11-13 | The Stalker gets its own NavMesh agent type, sized to its model (proposed about radius 0.8 m, height 3.5 m, confirmed by measuring the model). Play is concentrated in a core of about 200 × 200 m of the existing map. | The agent stops the Stalker squeezing through player-sized gaps. A compact core avoids empty running and doubles as the stage 5 training region. |
| D27 | 2026-11-13 | Patrol no longer uses the player's true position; it becomes zone-based (least recently checked zones first). Any later "director" hint is an explicit, logged input given equally to both brains. | Removes a hidden cheat so the scripted and learned brains compete on equal information. |
| D28 | 2026-11-13 | The Stalker gets a solid body so the player cannot walk through it. | Owner approved after stage 4a showed the Stalker had no collider. Implemented as a runtime capsule (see CURRENT_ARCHITECTURE.md, "The Stalker"). |

## Alternatives considered for D4

| Option | Summary | Why not chosen |
|---|---|---|
| A. Authored decisions plus a learned player-prediction model | Supervised learning on logged runs; cheap and explainable | Recommended by the planning assistant for the two-month limit; the owner preferred reinforcement learning |
| C. Imitation learning | Copy demonstrated Stalker play | Needs expert demonstrations; copying the scripted Stalker only reproduces the baseline |
| D. Authored decisions with automatically tuned weights | Cheap, readable | Remains a possible fallback |
| E. In-session adaptation by simple statistics | Tracks the individual player's habits | Proposed as an addition (player-habit tracking in [ENEMY_AI_DESIGN.md](ENEMY_AI_DESIGN.md)), not as the main method |

## Not yet decided

Detail-level items still marked PROPOSED or OPEN in the design files (exact action list, observations, reward values, personas, log format), and everything in [TODO_AND_OPEN_QUESTIONS.md](TODO_AND_OPEN_QUESTIONS.md).
