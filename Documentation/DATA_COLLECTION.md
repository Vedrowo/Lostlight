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
| `t` | Game seconds since run start (scaled time; stops while paused). Since stage 5d read from `EpisodeClock.Now`, which is `Time.time` in the game and the episode clock in training runs, so training runs with a frame step give the same `t` every time |
| `rt` | Real seconds since run start |
| `frame` | Unity frame count |
| `type` | Event type, below |
| `gs` | `GameState` at the moment the line was written (before the change, for `game.state`) |

Positions are `[x, y, z]` arrays; numbers are rounded to 3 decimals.

## Event catalogue

| Type | Source | Fields |
|---|---|---|
| `run.start` | `RunLog` | `schema`, `scene`, `app_version`, `unity`, `platform`, `editor`, `started_at`, `time_scale`, `fixed_dt`, `sample_interval`, `seed` (null in the game, which does not seed `Random`; the episode's seed in training runs, stage 5b), `episode` (training runs only), `preset` (training runs with a start preset other than `scene`, stage 5c), `player_type` (`Kind` of the active input source: `human`, `bot:...`, or `none`) |
| `run.end` | `RunLog` | `reason`, `outcome`, `duration`, `duration_real`, `lines` |
| `sample` | `RunLogSampler` | `p_pos`, `p_speed`, `p_crouch`, `p_sprint`, `p_stamina`, `p_noise` (speed-based value from before stage 4c; not what the Stalker hears), `p_yaw`, `p_health`, `p_light`, `p_battery` (since stage 4b), `s_pos`, `s_yaw`, `s_mode`, `dist`, `time_of_day`, `p_zone`, `s_zone` (zone ids, only when zones exist, since 4d), `p_hidden` (only when hiding spots exist, since 4e); `p_candles` (carried) and `r_placed` (on the circle) when the scene has a ritual site (stage 4f); `s_behaviour` (mode: `neutral`, `passive`, `active`) and `s_move` (current move) since D34; `p_pitch` (where the flashlight points up or down, degrees, positive is down), `s_lit` (the beam is on the Stalker) and `s_stun` (stun build-up, 0 to 1) since D38 |
| `game.state` | `GameManager.SetState` | `from`, `to` (logged on every call, also when unchanged) |
| `stalker.activated` | `StalkerState.StartActive` | `reason` (`start`), `s_pos`; since D34 M2 once at the start of the run (before: when the dormant Stalker woke) |
| `stalker.senses` | `StalkerPerception.LogSensesIfChanged` | `see`, `dist`; written when sight is gained or lost (since stage 4c hearing has its own event) |
| `stalker.heard` | `StalkerPerception.LogSensesIfChanged` | `kind`, `radius`, `cover`, `dist`, `noise_pos`; each player noise the Stalker heard (stage 4c) |
| `zone.change` | `RunLogSampler` | `who` (`player`, `stalker`), `from`, `to` (zone ids, `none` outside all), `pos`; only when zones exist (stage 4d) |
| `noise` | `NoiseSystem.Emit` | `source` (`player`, `stalker`), `kind`, `radius`, `pos`, and `ignores_cover` (true) for sounds that cover does not halve (the ritual's `candle_ping` and `candle_pulse`, since 2026-11-28); every noise event, heard or not (stage 4c) |
| `stalker.detected` | `StalkerState.EnterChase` | `sense` (`sight`, `hearing`, `both`), `dist`, `s_pos`, `p_pos`; start of a chase |
| `stalker.lost_player` | `StalkerState.LosePlayer` | `last_seen`, `dist`; start of a search |
| `stalker.reacquired` | `StalkerState.EnterChase` | `sense`, `dist`, `searched_for`; found again during a search (no signal; GameState is still Chased) |
| `stalker.search_ended` | `StalkerState.EndSearch` | `s_pos` |
| `stalker.attack_start` / `stalker.attack_end` | `StalkerActions.AttackRoutine` | `dist` / `connected`, `dist`, `angle` (since D36), `grab` (true for the instant first grab, D37) |
| `stalker.capture` | `StalkerState.ReportCapture` | `s_pos`; first catch, cutscene follows |
| `stalker.hit` | `StalkerActions.TryKillTarget` | `s_pos`; later hits, 1 damage |
| `stalker.stunned` / `stalker.stun_recovered` | `StalkerState` | `was`, `s_pos` / none |
| `stalker.returned_to_patrol` | `StalkerState.ReturnToPatrol` | `s_pos` |
| `stalker.stuck` | `StalkerActions.WatchStuck` | `move` (the current move, as `s_move`), `s_pos`, `destination`, `pending` (a path still being worked out), `path` (`pathcomplete`, `pathpartial`, `pathinvalid`), `remaining` (m, -1 while pending); it had somewhere to go but stayed within 1.5 m for 5 s, not counting time stunned or exorcised (2026-12-09, log only) |
| `stalker.unstick` | `StalkerActions.TryUnstick` | `move`, `why` (`still`: within 8 m of one place for 5 s; `no_progress`: within 16 m without getting 3 m closer to a fixed destination), `repeat` (unsticks in a row within 20 s each), `from`, `to`, `destination`, `stuck_for`; the Stalker was warped a short way to get it moving again (owner, 2026-12-12; see CURRENT_ARCHITECTURE.md, Actions) |
| `stalker.unstuck` | `StalkerActions.WatchStuck` | `s_pos`, `stuck_for` (s); it got away after a `stalker.stuck` |
| `player.hidden` | `PlayerHiding` | `on`; `spot`, `p_pos` when hiding; `reason` (`left_spot`, `stood_up`, `flashlight`, `disabled`), `p_pos` when not (stage 4e) |
| `stalker.saw_hide` | `ScriptedStalkerBrain.UpdateTarget` | `spot`, `dist`; the Stalker watched the player hide |
| `stalker.spot_checked` | `ScriptedStalkerBrain` | `spot`, `found`; a suspected hiding spot was checked. Since 2026-11-27 also `reached` when not found (false: a passing-spot check that ran out of time) |
| `stalker.passing_spot` | `ScriptedStalkerBrain` | `spot`, `dist`; on patrol or searching it passed this spot and goes to look (owner's to-do, 2026-11-27) |
| `ritual.setup` | `RitualSite` | `seed`, `candidates`, `slots`, `active` (comma-separated candle ids), `site_pos` (stage 4f). In a training episode it is logged right after `episode.start` (since 2026-12-05; before that it was lost, because the resets run before the episode's run log opens) |
| `ritual.candle_picked` | `RitualSite.PickUp` | `id`, `carried`, `found`, `p_pos` |
| `ritual.candle_placed` | `RitualSite.Interact` | `id`, `slot`, `placed` |
| `ritual.endgame` | `RitualSite` | `carried`, `placed`; the final candle was picked up (D39). Pickup and pulse noises are `noise` events of kind `candle_ping` and `candle_pulse` |
| `stalker.endgame` | `StalkerState.BeginEndgame` | `mode` (mode when the endgame began, D39) |
| `stalker.pulse_spot` | `ScriptedStalkerBrain` | `spot`; a candle pulse came from this hiding spot, so it checks it (D39) |
| `ritual.started` / `ritual.lit` / `ritual.complete` | `RitualSite` | none; all slots filled / every candle burning / Stalker gone, truck unlocked |
| `stalker.exorcised` | `StalkerState.Exorcise` | `was`, `s_pos` |
| `stalker.mode` | `StalkerState.SetAction` | `from`, `to` (`neutral`, `passive`, `active`), `s_pos`; mode change (D34) |
| `stalker.stalk_start` / `stalker.stalk_end` | `StalkerState.EnterStalk` / `EndStalk` | `reason` (start: `seen_far`, `heard_far`, `stun`; end: `strike`, `lost`), `s_pos`; Passive mode (D34 M3) |
| `stalker.hunt_to_stalk` | `StalkerState.HuntToStalk` | `reason` (`heard_far`), `s_pos`; Active back to Passive |
| `stalker.track` | `ScriptedStalkerBrain` | `to`, `lead` (metres ahead of the last seen position; 0 when following a sound); tracking a player it lost while stalking (D37) |
| `stalker.strike` | `ScriptedStalkerBrain` | `reason` (`too_close`, `fleeing`, `close_unaware`, `open_ground`, `patience`, `ritual`, `looked_at_again`, `endgame` since D39), `dist` (to the believed player position); Passive to Active |
| `stalker.withdraw` | `ScriptedStalkerBrain` | `to`; withdrawing after being looked at |
| `stalker.creep` | `ScriptedStalkerBrain` | `dist`; watching a player who does not look its way, it starts creeping in (2026-11-27). Its sounds are `noise` events of kind `stalker_footstep_creep` and `stalker_creep_snap` |
| `stalker.evade` | `ScriptedStalkerBrain` | `dist`, `side` (`left` or `right`, as the player looks at it), `to`; hunting, the beam landed on it from beyond the stun range and it cuts to the flank (D42, 2026-11-28) |
| `stalker.evade_end` | `ScriptedStalkerBrain` | `reason`: `reached` (the flank point), `timeout` (`evadeMaxTime`) or `attack`; back to the plain chase |
| `stalker.stalk_noise` | `ScriptedStalkerBrain` | `dist`; the deliberate noise (noise kind `stalker_snap`) |
| `stalker.move` | `StalkerState.SetAction` | `mode`, `from`, `to` (move names such as `patrol`, `chase`, `check_spot`, `search_last_known`, `none`); move change (D34) |
| `stalker.investigate` | `ScriptedStalkerBrain` | `kind` (the noise), `dist`, `to`, `update` (true when a newer noise moved the target more than 5 m); on patrol it walks to a far noise it only heard (D43, 2026-11-29) |
| `stalker.investigate_end` | `ScriptedStalkerBrain` | `reason`: `arrived` or `timeout` (`investigateMaxTime`); it then searches there |
| `stalker.neutral_search` / `stalker.neutral_search_end` | `ScriptedStalkerBrain` | start: `from` (`investigated` or `stalk_lost`), `centre`; the search on patrol (D43), `neutralSearchDuration` long |
| `stalker.patrol_zone` | `ScriptedStalkerBrain.Patrol` | `zone`, `from`, `age` (seconds since last checked, -1 if never); a new patrol visit (stage 4g) |
| `stalker.zone_checked` | `ScriptedStalkerBrain` | `zone`, `how` (`patrol`, `search`, `empty`) |
| `player.slide` | `PlayerMovement` | `on`, `speed`; `p_pos` at the start, `reason` (`released`, `slow`, `jump`, `airborne`) at the end |
| `player.stance` | `PlayerMovement` | `crouch`, `sprint`, `stamina`, `p_pos`; on change |
| `player.flashlight` | `FlashlightController` | `on`, `battery` (percent) |
| `player.flashlight_refused` | `FlashlightController` | `battery`; switch-on pressed below 20 % |
| `player.battery_empty` | `FlashlightController` | none; charge ran out, light forced off |
| `player.battery_usable` | `FlashlightController` | `battery`; charge climbed back to the switch-on minimum |
| `player.input_source` | `PlayerInputRouter.SetSource` | `kind`; control handed to a different input source |
| `player.damaged` | `PlayerHealth.TakeDamage` | `amount`, `health` (also fires for the K debug key, which exists only in the Editor and development builds) |
| `debug.fly` | `PlayerMovement` | `on`, `p_pos`; debug flight switched (Editor and development builds only). Filter these runs out of analysis. |
| `debug.stalker_camera` | `StalkerDebugCamera` | `on`; the Stalker camera was switched on or off (backquote key; Editor and development builds only) |
| `debug.damage_key` | `PlayerHealth` | none; the K debug key was pressed (Editor and development builds only). Filter these runs out of analysis. |
| `player.died` | `PlayerHealth.Die` | `p_pos` |
| `training.mode_on` | `TrainingMode.Enable` | none; the run is in training mode (stage 5a, D45) |
| `training.capture_instant` | `CaptureSequence` | `p_pos` (the wake position); training mode applied the capture in one frame |
| `training.end_signal` | `TrainingMode.ReportEnd` | `reason` (`died`, `escaped`); the end of an episode, raised for the episode manager |
| `episode.start` | `EpisodeManager` | `episode`, `seed`, `resettables` (number of reset components), `preset`; with a preset that places the characters also `player_zone`, `player_x`, `player_z`, `stalker_zone`, `stalker_x`, `stalker_z` (start positions, metres); stage 5b, start fields stage 5c |
| `episode.end` | `EpisodeManager` | `episode`, `seed`, `end_reason` (`stalker_win`, `player_win`, `timeout`, or the reason passed to `EndEpisode`), `duration` (game seconds); the run log is then closed with `end_reason` as its reason |
| `bot.percept` | `PlayerBot` | `what`: `stalker_seen` / `stalker_lost` with `dist` (to where it was last seen), `sun` (sun elevation, degrees), `light` (flashlight on); or `stalker_heard` with `kind` (noise kind) and `dist`, at most one a second. What the player bot perceived (stage 6a); only with `-botSenses` or the Show Bot Senses menu |
| `bot.decision` | `PlayerBot` | `option` (`lookaround` (the turn on the spot at the start, 2026-12-06), `explore`, `lamp`, `landmark`, `collect`, `place`, `wait`, `escape`, `flee`, `hide`, `stun`, `check` (lighting up a shape glimpsed in the dark, 2026-12-07), `cover` (the hider slipping into a hiding spot on its way, 2026-12-09), `none`; `stun` also while facing a sound, 6c), `target` (candle id for collect, lamp object name for lamp, hiding spot id for hide and cover, landmark id for landmark, else empty), `dist` (to the goal), `explored` (fraction of the play area looked over, 0 to 1), `carried`, `placed`, `ahead` (exploring toward open ground in sight, else a cell on the map; 2026-12-07); the playing bot changed what it does, the candle or lamp it goes for, or while exploring between look-ahead and a map cell (stage 6b; reworked 2026-12-06, D48: `spot` became `target`) |
| `bot.found` | `PlayerBot` | `what` (`candle`, `candle_gone`, `lamp`, `ritual`, `truck`, `hiding_spot` (6c), `landmark` (2026-12-06), `glimpse` (the truck made out only as a shape in the dark, 2026-12-07)), `id` (candle id or object name), `dist`, `explored`; the bot saw something new, or saw that a candle it remembered is gone (D48, 2026-12-06; replaces `bot.spot`, which was removed with the candle-spot knowledge) |
| `bot.explore_stall` | `PlayerBot` | `pos`, `goal`, `skipped` (cells now skipped); exploring stayed within 12 m of one place for 45 s, so the ground within 25 m of its goal is skipped (2026-12-12: a Sneaker climbed and slid on a steep hill west of the camp for 13 minutes) |
| `bot.persona` | `TrainingSession` | `persona` (`runner`, `sneaker`, `hider`, `fighter`, `balanced`); at the start of every episode the player bot plays (stage 6d, 2026-12-08) |
| `bot.threat` | `PlayerBot` | `reaction` (`none`, `sneak`, `flee`, `hide`, `stun`, `face`), `dist` and `age` (where and how long ago it believes the Stalker was), `in_view`, `coming`, `hunting`, `battery` (percent); the playing bot's reaction to the Stalker changed (stage 6c) |
| `player.escaped` | `EscapeCar.TriggerEscape` | `p_pos` |
| `interact` | `PlayerInteractor` | `kind` (`journal`, `truck`, ...), `object`, `pos`; any interaction, logged before its own event |
| `interact.journal` | `Book` | `open`, `first_close` |

`s_mode` values: (`dormant` before D34 M2), `stalking` (since D34 M3), `patrolling`, `chasing`, `searching`, `attacking`, `stunned` (from `StalkerState.ModeName`, exposed as `StalkerMove.ModeName`).

## Planned extensions (PROPOSED)

These fit the existing format without redesign:

| Extension | When |
|---|---|
| Brain decisions (`stalker.decision` with chosen action, target zone, available actions) | Stage 7, when the decision interface is designed. Not added in stage 2: the scripted brain has no discrete decisions to log beyond the existing transitions. |
| Zones in samples and events; hiding spots; ritual items; noise events | Stage 4 |
| `seed` and episode boundaries: done in training runs (stage 5b). Start presets (`preset`): done (stage 5c). Bot persona names in `player_type`: stage 6d (stage 5 uses `idle` and `wander`; the stage 6b bot is `bot`) | Stages 5 and 6 |
| Player input in samples (move, look, buttons), for imitation or analysis of player behaviour | When needed; the input frame is available from `PlayerInputRouter.Current` |
| Analysis scripts in `ml/` that read `.jsonl` into tables | Stage 8 or earlier as needed |
| Schema version bump when a field changes meaning | Any stage |

## Limits

- In the game the random seed is not controlled, so game runs cannot be reproduced. Training episodes are seeded (stage 5b); they repeat exactly from a reset, and match a fresh load up to physics rounding (see CURRENT_ARCHITECTURE.md, reset check).
- The git commit is not recorded; `app_version` is the Unity Player Settings version (`0.1.0`).
- Logs are written on any machine that runs a build, including testers'. They contain gameplay data only, no personal data.
