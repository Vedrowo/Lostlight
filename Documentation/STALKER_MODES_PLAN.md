# Stalker Modes Plan

Status: **AGREED** 2026-11-26 (D34): the owner accepted every proposal in this plan and added the cover rule (section 2). Numbers marked as defaults stay PROPOSED until play-tested. Progress is in section 10. Design intent: [GAME_DESIGN_NOTES.md](GAME_DESIGN_NOTES.md), "Stalker modes" and "Actions per mode". The current Stalker is described in [CURRENT_ARCHITECTURE.md](CURRENT_ARCHITECTURE.md), "The Stalker".

## 1. The idea

- **Mode** = what the Stalker is trying to do: find the player (Neutral), study and unsettle them (Passive), or catch them (Active).
- **Move** = the concrete thing it is doing right now, for example "follow at a distance" or "chase".
- Each mode allows a fixed set of moves. Switching mode is itself a move, so the brain decides it.
- The scripted brain picks moves by rules (below). The learned brain (stage 7) picks from the same moves, with moves outside the current mode masked out. This is D12's "action type plus target zone", with the modes giving the structure.
- In code the moves are called "actions" (for example `StalkerActionKind`), because `StalkerMove` is already the Stalker component's name.

## 2. Modes and moves (PROPOSED base set)

| Mode | Moves | Exits |
|---|---|---|
| **Neutral** (patrol) | Patrol a zone (today's zone patrol); Investigate (go to a heard noise or last known position); Search around it; Check a hiding spot | to Passive, to Active |
| **Passive** (stalk) | Follow (keep 20 to 35 m from the player, behind them and out of their view, moving from cover to cover); Watch (hold still behind a tree or rock, facing the player); Make noise (a deliberate sound near the player, such as a branch snapping; the player hears it, cooldown); Withdraw (back off to cover out of sight when looked at or lit) | to Active, to Neutral |
| **Active** (hunt) | Chase; Attack; Search the last known position (short) | to Passive, to Neutral |

**Cover rule (owner, D34):** in Passive the Stalker always keeps to cover, as if trying to hide. It moves between tree trunks and rocks rather than across open ground, and every Follow or Watch position is right behind a trunk or rock, on the far side from where it believes the player is. It is a tall figure behind a narrower trunk, so it can be glimpsed at the edges: that is intended.

Today's behaviour maps cleanly: patrol, search and spot checks are Neutral moves; chase and attack are Active moves. Passive is new.

Left for after the base (OPEN): juke, hallucinations, scaring the player to learn their hiding spots, sanity.

## 3. Rules outside the modes

These stay game rules in `StalkerState` that run before any brain, so neither brain can bypass them:
- **No dormancy any more.** The Stalker starts in Neutral in the den when the run begins. The "look, then look away" activation and its on-screen prompt are removed.
- **Flashlight stun** works in every mode. Proposal: after recovering from a stun it goes to Passive, not back to the chase.
- **Exorcism** (D32) and the **capture sequence** stay as they are. The first catch still starts the cutscene.

## 4. Transitions in the scripted brain (PROPOSED defaults, all tunable)

| From | To | When |
|---|---|---|
| Neutral | Passive | It perceives the player (usually by hearing) farther than `huntRange` (25 m) |
| Neutral | Active | It sees the player within `huntRange`, or hears a loud noise within 15 m |
| Passive | Active | "The right moment": the player is within 15 m, not looking at it, with a clear path; or the player is in the open, far from cover, with the flashlight off; or its patience runs out (`stalkPatience`, about 60 s, randomised); or the player places a candle (ritual progress) |
| Passive | Neutral | It has lost track of the player for 15 s; patrol starts with the zone where it lost them |
| Active | Passive | After a stun; or the chase is lost but it still hears the player now and then |
| Active | Neutral | The search ends without finding the player (today's rule) |

Inside Passive: when the player looks at it for about 0.5 s, it Withdraws. If that happens again soon after, it sometimes switches to Active instead (randomised, so it is not predictable).

## 5. What the player notices

- **Active**: chase music and `GameState.Chased`, as now.
- **Passive**: no state or music change. The player only notices it through what it does: quiet footsteps, glimpses at the edge of view, deliberate noises, a figure that withdraws when looked at.
- **Neutral**: Exploration, as now.
- Every mode change and move is logged (new events `stalker.mode` and `stalker.move`), for play-tests and the thesis.

## 6. Senses the modes need (shared by both brains)

- Sight and hearing: as now (D22, D33).
- **Is the player looking at me?** Only while it sees the player (it can see where they face). Built on today's player-gaze check, but gated by sight, so it is not a hidden advantage.
- **Cover points**: tree trunks (painted terrain trees and hand-placed tree prefabs, from their trunk colliders) and rocks on VisionObstacle. For a cover object and a believed player position (memory, not the true position), the stand point is just behind it on the far side: trunk centre plus the trunk radius, the Stalker's radius and a small gap, away from the player, snapped to its NavMesh. Follow and Watch choose among such points 20 to 35 m from the believed player position, preferring ones whose line to the player's eye height is blocked; Follow moves along a chain of them.
- Ritual progress the player can see (placed candles) is world state, so both brains may know it.

## 7. Code changes (PROPOSED)

- `StalkerState`: `Mode` (Neutral, Passive, Active) and the current move; mode changes logged and raised as a signal, so `GameManager` keeps deciding `GameState` (Active is Chased, the others are not). Dormancy and activation removed. `IsChasing` and `IsSearching` become Active and Neutral moves.
- `StalkerActions`: new move steps Follow, Watch, MakeNoise and Withdraw, next to today's Patrol, Search, Chase, Attack and CheckSpot. A move catalogue lists each move and its mode.
- `StalkerPerception`: "player is looking at me" (sight-gated) and a cover-point query.
- `ScriptedStalkerBrain`: rewritten around modes; today's rules become its Neutral and Active parts.
- `StalkerMove`: new tuning fields (ranges, patience, noise cooldown, follow distance). The serialized fields it has today stay; the activation ones become unused.
- Trace harness: scenarios no longer wait for activation. Baselines recorded again.
- Stage 7 impact: the learned brain's actions are these moves; mode masks keep its choices meaningful.
- Endgame (D39): `StalkerState.InEndgame` is a game-phase fact given to both brains. PROPOSED for stage 7: an observation for the learned brain, and while it is set the Neutral and Passive moves are masked out, so it can only hunt.

## 8. Steps (each ends with tests, traces and docs; the owner play-tests between steps)

| Step | Content | Check |
|---|---|---|
| M1 | Modes and the move catalogue added as labels on today's behaviour, no behaviour change | Traces byte-identical to `ml/runs/trace/d33/` |
| M2 | Dormancy and activation removed; starts in Neutral | New traces; owner play-test of the start |
| M3 | Passive mode: Follow, Watch, Withdraw, Make noise, its transitions and logging | Unit tests for the rules; owner play-test |
| M4 | Tuning and a full play-test | Owner |

## 9. Decisions (answered 2026-11-26, D34)

The owner accepted the proposal for each:

1. Remove dormancy completely, so the Stalker starts in Neutral in the den? **Yes.**
2. The Passive moves for the base: Follow, Watch, Withdraw and Make noise? **Yes**, with the cover rule.
3. When should Passive turn into Active? **The four triggers in section 4.**
4. After a flashlight stun, does it go to Passive or straight back to hunting? **Passive.**
5. Should the player get any direct sign of Passive mode? **No, only what the Stalker does.**
6. Daylight rules? **Deferred.**

## 10. Progress

| Step | Status |
|---|---|
| M1 | **Done 2026-11-26**: `StalkerModes.cs` (modes, moves, catalogue), `StalkerState.SetAction`, labels in the scripted brain, logging; 54 EditMode tests pass; all 7 traces byte-identical to `d33/` |
| M2 | **Done 2026-11-26**: dormancy and the activation rules removed; `StalkerState.StartActive` at the start; traces recorded again (`ml/runs/trace/m2/`); 54 EditMode tests pass. **Waiting for the owner's play-test** of the start of a run |
| M3 | **Done 2026-11-26**: Passive mode (cover from trees and rocks, peek points, Follow, Watch, Make noise, Withdraw, the strike rules, giving up), the brain organised by mode, stun to Passive, quiet stalking footsteps, logging, `stalk` trace scenario; 59 EditMode tests pass. **Waiting for the owner's play-test** (with M2) |
| M4 | Not started |
