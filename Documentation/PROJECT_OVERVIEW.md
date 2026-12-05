# Project Overview

Last updated: 2026-11-12. Status of the project: **planning only, no implementation of the new systems has started.**

## Status labels used in all documentation

| Label | Meaning |
|---|---|
| **VERIFIED** | Read directly in the code or scene files on the date given. |
| **DECIDED** | Agreed with the project owner. Recorded in [DECISIONS.md](DECISIONS.md). |
| **PROPOSED** | Suggested during planning, not yet agreed. Do not treat as a requirement. |
| **OPEN** | Unresolved. Listed in [TODO_AND_OPEN_QUESTIONS.md](TODO_AND_OPEN_QUESTIONS.md). |

## What Lostlight is

- A first-person 3D horror game in Unity 6000.3.2f1 with URP 17.3.0. (VERIFIED)
- The player is alone on an outdoor terrain with a single enemy, **the Stalker**. (VERIFIED)
- The game is also the practical part of the owner's **diploma thesis** on intelligent enemy AI, inspired by the enemy AI in Alien: Isolation. (DECIDED)

## Three areas of work

1. **The game**: mechanics, level, player systems, objectives.
2. **Simulation and data generation**: an autonomous Player AI ("the bot") that plays the game in place of human testers, plus logging of every run.
3. **Enemy AI and machine learning**: the Stalker's perception, memory, decision-making and actions, with a reinforcement-learning decision layer compared against a scripted baseline.

## Constraints

| Constraint | Value | Status |
|---|---|---|
| Deadline for the base | About two months from 2026-11-12. "Base" means the full pipeline working end to end, a first trained Stalker, and comparison numbers. Fine-tuning happens after. | DECIDED |
| Human testers | Fewer than five | Stated by owner |
| Training hardware | RTX 4070 (8 GB as stated by the owner), 32 GB RAM | Stated by owner |
| Gameplay priority | Mechanics must support the research but must not be compromised to make the AI easier | DECIDED |
| Thesis topic | Open; all choices so far are the owner's | Stated by owner |

## Documentation map

| File | Contents |
|---|---|
| [GAME_DESIGN_NOTES.md](GAME_DESIGN_NOTES.md) | The owner's original design notes, transcribed |
| [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md) | What exists in the code today (verified) |
| [PLANNED_ARCHITECTURE.md](PLANNED_ARCHITECTURE.md) | Proposed system layout and affected files |
| [ENEMY_AI_DESIGN.md](ENEMY_AI_DESIGN.md) | Stalker layers, actions, observations |
| [PLAYER_AI_DESIGN.md](PLAYER_AI_DESIGN.md) | The player bot |
| [MACHINE_LEARNING.md](MACHINE_LEARNING.md) | Approach, tooling, reward, training, evaluation |
| [DATA_COLLECTION.md](DATA_COLLECTION.md) | Run logging |
| [STAGE4_PLAN.md](STAGE4_PLAN.md) | Stage 4 plan: mechanics, map requirements for the owner, open decisions |
| [STAGE5_PLAN.md](STAGE5_PLAN.md) | Stage 5 plan: training mode, episode manager, resets, starts (D45); done, with the verification results |
| [STAGE6_PLAN.md](STAGE6_PLAN.md) | Stage 6 plan: the player bot's senses, memory, decisions, driver and personas (D47) |
| [DAY_NIGHT_PLAN.md](DAY_NIGHT_PLAN.md) | Day and night transition: what goes wrong today and the proposed rework (PROPOSED, 2026-11-28) |
| [STALKER_MODES_PLAN.md](STALKER_MODES_PLAN.md) | Stalker modes plan (Neutral, Passive, Active and their moves), proposed for before stage 5 |
| [IMPLEMENTATION_ROADMAP.md](IMPLEMENTATION_ROADMAP.md) | Draft stages and dependencies |
| [DECISIONS.md](DECISIONS.md) | Decision log with reasoning |
| [TODO_AND_OPEN_QUESTIONS.md](TODO_AND_OPEN_QUESTIONS.md) | Open questions and risks |
