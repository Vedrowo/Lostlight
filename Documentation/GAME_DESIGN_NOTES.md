# Game Design Notes

Source: the owner's handwritten notes, transcribed on 2026-11-12. These are **design intent, not requirements**. Items marked with "?" were uncertain in the original. See [DECISIONS.md](DECISIONS.md) for what has actually been decided, and [PROJECT_OVERVIEW.md](PROJECT_OVERVIEW.md) for status labels.

## Stalker modes

| Passive (stalk) | Search (default?) | Active (hunt) |
|---|---|---|
| Learns about player behaviour | Traverses the map with some vague awareness of where the player is | Essentially battle mode |
| Waits for the right moment to change mode | | Vulnerable to flashlight attacks |
| Tries to trick the player | | Avoids light? |

- The game starts with the Stalker in search mode.
- It spots the player more easily by hearing and usually enters stalk mode first.
- It gathers information on the player and uses that to decide what to do next.
- Maybe during daylight only passive mode is possible, "and avoidable?"
- The Stalker can have an alternative way to win by mind games, so it can stay passive if active is not going well.
- Active is a mechanics check; passive is more of a brain play. How to do that was left open.

## Actions per mode

| Passive | Active |
|---|---|
| Follow | Approach (walk/run) |
| Make noise | Attack |
| Learn | Juke |
| Give hallucinations?? (noted as hard) | Switch to passive/search |
| Switch to active/search | |
| Scare the player to find out which hiding spots they use, then check those more often in search mode | |

## Player actions

Walk, run, crouch, hide, blind (with the flashlight).

## Sanity

- Passive actions reduce the player's sanity, which acts as a time limit.
- This needs a counter, otherwise the Stalker might never leave passive mode. Or maybe not, since the player completes the goal faster without hunt mode.

## Premise, goal and endings

- Goal: make the player's objective understandable without much text.
- Idea: the player went on a hike with someone who got lost and is looking for them. It becomes clear they must leave, so the player gets to the truck.
- Multiple endings: two bad endings (one per non-search Stalker mode), a truck/escape ending, and a good ending for saving the sister.
- A ritual for binding the monster, done with lights (hence "Lostlight").
- The owner rejected "extinguish lanterns" because the Stalker hates light. Preferred: collect something and light it on fire in a circle.
- Scoring could be based on the ending.

## Scope status of these ideas (PROPOSED)

Proposed for the two-month base: three-mode behaviour in a minimal form, hiding spots, the collect-and-light ritual, flashlight vulnerability with a cost.

Proposed to defer until after the base: sanity, hallucinations, the sister ending, multiple endings, daylight gating, scoring.

The owner has not confirmed this split. See [TODO_AND_OPEN_QUESTIONS.md](TODO_AND_OPEN_QUESTIONS.md).
