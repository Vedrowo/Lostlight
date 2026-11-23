# Data Collection

Status: the logging **foundation is implemented** (roadmap stage 1, 2026-11-12) and VERIFIED by EditMode tests and a headless run of `MainGame`. It has **not** been checked in an interactive play session yet. Items marked PROPOSED are future extensions.

## Purpose

- Evaluate and compare Stalker brains ([MACHINE_LEARNING.md](MACHINE_LEARNING.md)).
- Provide evidence, figures and explanations for the thesis.
- Record human runs and, later, bot runs in the same format.

Reinforcement learning trains through the ML-Agents connection, not from these files. The log is for measurement, analysis and possibly offline datasets later.

## Implementation

| File | Role |
|---|---|
| `Assets/Scripts/Sim/RunLog.cs` | Static API: `BeginRun`, `Event(...).Field(...).Send()`, `SetOutcome`, `EndRun`. Writes the file. |
| `Assets/Scripts/Sim/RunLogSampler.cs` | Created per run; writes a `sample` line every `RunLog.SampleInterval` game seconds (0.5). Read-only. |
| `Assets/Tests/Editor/RunLogTests.cs` | Checks every line is valid JSON with consecutive sequence numbers and correct string escaping |

- **Run boundaries**: `GameManager.Start` begins a run. A run ends when the `GameManager` is destroyed (scene reload or change, reason `scene_unloaded`) or the application quits (reason `quit`). The planned episode manager (stage 5) will call `BeginRun` and `EndRun` directly.
- **Outcome**: set by `PlayerHealth.Die` (`died`) and `EscapeCar.TriggerEscape` (`escaped`); otherwise `none`.
- **Location**: Editor: `ml/runs/gameplay/` (ignored by git). Builds: `<persistentDataPath>/runs/`. Override with `-runLogDir <path>`; disable with `-noRunLog`.
- **Cost when idle**: calls are no-ops when no run is active.
- **Rule for code that logs**: build and send one line in a single expression. Starting a second `RunLog.Event` before the first is sent corrupts the first, because both share one buffer.

## Format (schema version 1)

JSON Lines: one JSON object per line, one file per run, named `<run id>.jsonl`. Python: `pandas.read_json(path, lines=True)`.

Fields on every line:

| Field | Meaning |
|---|---|
| `run` | Run id: `yyyyMMdd-HHmmss-xxxxxx` |
| `seq` | Line number in the run, from 0 |
| `t` | Game seconds since run start (scaled time; stops while paused) |
| `rt` | Real seconds since run start |
| `frame` | Unity frame count |
| `type` | Event type, below |
| `gs` | `GameState` at the moment the line was written (before the change, for `game.state`) |

Positions are `[x, y, z]` arrays; numbers are rounded to 3 decimals.

## Event catalogue

| Type | Source | Fields |
|---|---|---|
| `run.start` | `RunLog` | `schema`, `scene`, `app_version`, `unity`, `platform`, `editor`, `started_at`, `time_scale`, `fixed_dt`, `sample_interval`, `seed` (always null for now), `player_type` (`Kind` of the active input source: `human`, `bot:...`, or `none`) |
| `run.end` | `RunLog` | `reason`, `outcome`, `duration`, `duration_real`, `lines` |
| `sample` | `RunLogSampler` | `p_pos`, `p_speed`, `p_crouch`, `p_sprint`, `p_stamina`, `p_noise` (speed-based value from before stage 4c; not what the Stalker hears), `p_yaw`, `p_health`, `p_light`, `p_battery` (since stage 4b), `s_pos`, `s_yaw`, `s_mode`, `dist`, `time_of_day`, `p_zone`, `s_zone` (zone ids, only when zones exist, since 4d) |
| `game.state` | `GameManager.SetState` | `from`, `to` (logged on every call, also when unchanged) |
| `stalker.activated` | `StalkerState.Activate` | `s_pos`, `dist` |
| `stalker.senses` | `StalkerPerception.LogSensesIfChanged` | `see`, `dist`; written when sight is gained or lost (since stage 4c hearing has its own event) |
| `stalker.heard` | `StalkerPerception.LogSensesIfChanged` | `kind`, `radius`, `cover`, `dist`, `noise_pos`; each player noise the Stalker heard (stage 4c) |
| `zone.change` | `RunLogSampler` | `who` (`player`, `stalker`), `from`, `to` (zone ids, `none` outside all), `pos`; only when zones exist (stage 4d) |
| `noise` | `NoiseSystem.Emit` | `source` (`player`, `stalker`), `kind`, `radius`, `pos`; every noise event, heard or not (stage 4c) |
| `stalker.detected` | `StalkerState.EnterChase` | `sense` (`sight`, `hearing`, `both`), `dist`, `s_pos`, `p_pos`; start of a chase |
| `stalker.lost_player` | `StalkerState.LosePlayer` | `last_seen`, `dist`; start of a search |
| `stalker.reacquired` | `StalkerState.EnterChase` | `sense`, `dist`, `searched_for`; found again during a search (no signal; GameState is still Chased) |
| `stalker.search_ended` | `StalkerState.EndSearch` | `s_pos` |
| `stalker.attack_start` / `stalker.attack_end` | `StalkerActions.AttackRoutine` | `dist` / `connected`, `buffered` |
| `stalker.capture` | `StalkerState.ReportCapture` | `s_pos`; first catch, cutscene follows |
| `stalker.hit` | `StalkerActions.TryKillTarget` | `s_pos`; later hits, 1 damage |
| `stalker.stunned` / `stalker.stun_recovered` | `StalkerState` | `was`, `s_pos` / none |
| `stalker.returned_to_patrol` | `StalkerState.ReturnToPatrol` | `s_pos` |
| `player.slide` | `PlayerMovement` | `on`, `speed`; `p_pos` at the start, `reason` (`released`, `slow`, `jump`, `airborne`) at the end |
| `player.stance` | `PlayerMovement` | `crouch`, `sprint`, `stamina`, `p_pos`; on change |
| `player.flashlight` | `FlashlightController` | `on`, `battery` (percent) |
| `player.flashlight_refused` | `FlashlightController` | `battery`; switch-on pressed below 20 % |
| `player.battery_empty` | `FlashlightController` | none; charge ran out, light forced off |
| `player.battery_usable` | `FlashlightController` | `battery`; charge climbed back to the switch-on minimum |
| `player.input_source` | `PlayerInputRouter.SetSource` | `kind`; control handed to a different input source |
| `player.damaged` | `PlayerHealth.TakeDamage` | `amount`, `health` (also fires for the K debug key, which exists only in the Editor and development builds) |
| `debug.fly` | `PlayerMovement` | `on`, `p_pos`; debug flight switched (Editor and development builds only). Filter these runs out of analysis. |
| `debug.damage_key` | `PlayerHealth` | none; the K debug key was pressed (Editor and development builds only). Filter these runs out of analysis. |
| `player.died` | `PlayerHealth.Die` | `p_pos` |
| `player.escaped` | `EscapeCar.TriggerEscape` | `p_pos` |
| `interact` | `PlayerInteractor` | `kind` (`journal`, `truck`, ...), `object`, `pos`; any interaction, logged before its own event |
| `interact.journal` | `Book` | `open`, `first_close` |

`s_mode` values: `dormant`, `patrolling`, `chasing`, `searching`, `attacking`, `stunned` (from `StalkerState.ModeName`, exposed as `StalkerMove.ModeName`).

## Planned extensions (PROPOSED)

These fit the existing format without redesign:

| Extension | When |
|---|---|
| Brain decisions (`stalker.decision` with chosen action, target zone, available actions) | Stage 7, when the decision interface is designed. Not added in stage 2: the scripted brain has no discrete decisions to log beyond the existing transitions. |
| Zones in samples and events; hiding spots; ritual items; noise events | Stage 4 |
| `seed` filled in, episode boundaries from the episode manager, bot persona names in `player_type` | Stages 5 and 6 |
| Player input in samples (move, look, buttons), for imitation or analysis of player behaviour | When needed; the input frame is available from `PlayerInputRouter.Current` |
| Analysis scripts in `ml/` that read `.jsonl` into tables | Stage 8 or earlier as needed |
| Schema version bump when a field changes meaning | Any stage |

## Limits

- The random seed is not controlled, so runs cannot yet be reproduced.
- The git commit is not recorded; `app_version` is the Unity Player Settings version (`0.1.0`).
- Logs are written on any machine that runs a build, including testers'. They contain gameplay data only, no personal data.
