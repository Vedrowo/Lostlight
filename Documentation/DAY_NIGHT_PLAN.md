# Day and night transition: plan

Status: PROPOSED (2026-11-28), except the target look in section 5, which the owner decided (D41). Owner's report (2026-11-28): the evening and night transition looks very bad; the moon shines yellow for a while, then the sky is pure black for a period, and it gets very dark.

## 1. What happens today

All VERIFIED from `Assets/Scripts/SunlightControl.cs` and the values saved in `MainGame 1` unless marked otherwise.

| Time | What the code does | What the owner sees |
|---|---|---|
| 13:00 to 18:00 | Exploration starts at 13:00 (`GameManager.explorationStartTime`) and time runs at 0.02 hours per second (50 s per hour, so 13:00 to 24:00 takes about 9 minutes). The sun's intensity curve already falls from 1 at noon to 0.56 at 18:17. | A normal afternoon. |
| 18:00 | The sun goes below the horizon, the moon comes above it at the same moment (the moon is exactly opposite the sun). `RenderSettings.sun` is switched to the moon and `DynamicGI.UpdateEnvironment` takes one snapshot of the sky for the ambient light. | |
| 18:00 onwards | Every frame while the moon is above the horizon, `Update` forces the skybox exposure to 0.002 (`nightSkyExposure` 0.04 times 0.05), overriding the gradual fade written a moment earlier in `UpdateFogAndLighting`. | The sky turns black at once, with no dusk. |
| 18:00 onwards | The procedural skybox (`Assets/Skybox.mat`, Skybox/Procedural) draws its sun disk at `RenderSettings.sun`, which is now the moon, low on the horizon, so it is coloured like a setting sun. The disk is so bright that it still shows at exposure 0.002. | A yellow "moon" in a black sky. |
| 18:00 to about 21:15 | The sun light stays on below the horizon: its intensity curve reaches 0.12 only at 21:13, and its colour gradient is orange until 22:30 (keys at 0.94 and 1.0). It shines up from below the ground. | Orange light where there should be none. |
| Night | Ambient light (mode Skybox) comes from the one snapshot taken at 18:00, times `ambientIntensity` (about 0.18 at midnight, then halved by `nightDarkness`, D40). The moonlight is 0.3 at most (`moonIntensityMultiplier` 0.3 times the curve, here a flat 1), also halved by D40. Fog turns to a near-black colour (0.03, 0.04, 0.07) with density up to 1.5 times. | Very dark, with a black sky and black fog. |

Other things found: the night skybox is not a separate sky: there is no night sky, stars or moon disk; the debug line printed every second from `Update` costs a little and fills the console; several curves are keyed to clock time while others use the sun's height, so they drift apart.

## 2. What it should look like (PROPOSED, for the owner to confirm)

- Afternoon to evening: warmer, longer shadows, slowly dimmer.
- Sunset (about 17:30 to 18:30): orange sun low on the horizon, orange-pink sky near the sun.
- Blue hour (about 18:30 to 20:00): no sun, deep blue sky that slowly darkens, blue-grey fog, things still readable.
- Night (from about 20:00): dark blue-black sky (never pure black), a pale blue-white moon light, stars if wanted, shapes visible near the player only as silhouettes, so the flashlight is needed (D40).
- No sudden changes at any time, and a time jump (waking at 20:00 after the capture, the 3 s move to 24:00 when getting up) lands directly on the right look.

## 3. Proposed approach

One idea throughout: drive everything from the sun's height above the horizon (its elevation, from +90 at noon to -90 at midnight), not from clock time, through a small set of keyframes ("looks") that are blended.

1. **Keyframed looks by sun elevation.** Five keys, each a full set of values: Day (sun high), Golden (sun at about +10), Sunset (0), Blue hour (about -8), Night (below about -18). Each key holds sun colour and intensity, moon colour and intensity, ambient sky, horizon and ground colours, fog colour and density, and skybox exposure, tint and atmosphere. Between keys the values are blended smoothly. Tuning becomes "edit the Blue hour colours" instead of editing six unrelated curves. The keys live as serialized fields on `SunlightControl` (or a small ScriptableObject asset, so several looks can be tried).
2. **Lights.** The sun fades to 0 by the time it reaches the horizon and is switched off below it (no light from under the ground). The moon fades in during the blue hour, blue-white, and the scene's `RenderSettings.sun` changes to it only once the sun is fully off, so there is no frame where the skybox draws a sun at the moon's position.
3. **Ambient light without snapshots.** Switch the ambient mode to Gradient (sky, horizon, ground colours) set from the keys every time the time changes. This is cheap, changes smoothly, and does not depend on `DynamicGI.UpdateEnvironment` (which also costs a frame spike). The `nightDarkness` setting (D40) keeps its meaning and scales the night key.
4. **Sky.** Remove the per-frame exposure override in `Update`. Keep the procedural skybox for the day and the sunset, with its exposure, tint and atmosphere from the keys, and its sun disk turned off while the moon is the main light. For the night, either (a) keep the procedural sky at a low exposure with a dark blue tint (no new assets; no stars), or (b) add a night sky: a simple custom skybox shader that blends the procedural day sky into a dark gradient with procedural stars and a moon disk. Option (b) is one new shader and material; it needs no texture assets. Both work in URP. Recommended: (b), done after (a) works.
5. **Fog.** Fog colour follows the sky near the horizon (so distant trees fade into dark blue, not black), density rises slightly at night, from the keys.
6. **Keep what other code uses.** `SetTimeOfDay`, `ShiftTime`, `timeOfDay`, `autoCycle`, `hoursPerSecond` and `nightDarkness` stay as they are (used by `GameManager`, `CaptureSequence`, `RunLogSampler` and D40). The Stalker's and the Player AI's senses do not use light levels, so the AI is not affected; the traces must stay byte-identical.
7. **A way to look at it.** An editor tool `Lostlight > Lighting > Preview Time Of Day` (a slider window that sets the time in Edit and Play mode), and a batch tool that renders the same camera view at fixed hours (for example 15, 17, 17:30, 18, 18:30, 19, 20, 22 and 24:00) to PNG files. With the PNG set, the agent can look at the result itself on a copy of the project and compare before and after, instead of relying only on play-tests.

## 4. Steps (one at a time, owner checks between them)

| Step | Work | Owner checks |
|---|---|---|
| L1 | Preview window and the PNG render tool; render today's look as the "before" set. Done 2026-11-28 (see CURRENT_ARCHITECTURE.md). | The PNG set matches what they see in game. |
| L2 | Remove the exposure override and the per-second debug log; sun off below the horizon; moon becomes the main light only after the sun is off. Small, quick win. Done 2026-11-28, waiting for the owner's check. | The yellow moon and the sudden black sky are gone. |
| L3 | Keyframed looks by sun elevation, Gradient ambient, fog from the keys; the slower evening (section 5). First values chosen by the agent from the PNG sets. Done 2026-11-28, waiting for the owner's check (see CURRENT_ARCHITECTURE.md). | The whole transition, at normal speed and with the preview slider. |
| L4 | Night sky with stars and a moon disk (option b in 3.4, chosen by the owner). Done 2026-11-28 as an additive star and moon layer over the procedural sky (no separate night skybox needed, nothing to assign in the scene); waiting for the owner's check. | The night sky. |
| L5 | Tuning pass with the owner, then the documentation and a decision entry for what was agreed. Done 2026-11-29: cloud lighting follows day and night, cloud wind 25 km/h, sky tints near grey (no green horizon), thinner distance fog by day and thicker at night, dimmer moonlight; tuned by the owner in the scene and closed by them (D44). | Final look. |
| L6 | Dusk sky matches the world (owner's report 2026-12-12: the sky stayed brighter than the fogged forest and mountains). Done 2026-12-12: fog-coloured sky haze, sky exposure follows `nightDarkness`, a slightly greyer transition (`duskGrey`); 2026-12-13 the volumetric fog darker, bluer and lower at night (`driveNightFog`, the mountains were white); see CURRENT_ARCHITECTURE.md. Waiting for the owner's check. | The transition from about 17:30 to 20:00. |

Files: `Assets/Scripts/SunlightControl.cs` (internals rewritten, public members kept); new editor files under `Assets/Scripts/Sim/Editor/`; for L4 (b) a new shader and material. The scene only needs the owner to assign the night sky material in L4, if (b) is chosen. Agents do not edit `MainGame 1.unity`.

## 5. Owner's answers (2026-11-28, DECIDED; see D41 in DECISIONS.md)

1. Fully dark from 20:00: sunset around 18:00, blue hour until about 20:00, night after that. Waking after the capture (20:00) is the start of the night.
2. Midnight is dark blue: much darker than day, but sky and fog dark blue, never black, so silhouettes stay readable and the flashlight is still needed.
3. Night sky with stars and a visible moon (option b in 3.4).
4. Slower evening: the afternoon keeps today's speed; sunset and blue hour last longer so the transition can be seen.

For answer 4, PROPOSED: time runs at half speed from 17:00 to 20:00 (a `SunlightControl` speed curve over the hour, applied while `autoCycle` runs). With `hoursPerSecond` 0.02 that is 13:00 to 17:00 in 200 s, 17:00 to 20:00 in 300 s (was 150 s) and 20:00 to 24:00 in 200 s: about 11.7 minutes to midnight instead of 9.2. `SetTimeOfDay` jumps (waking at 20:00, getting up) are not slowed. Added to step L3.
