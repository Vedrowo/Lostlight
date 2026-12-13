using UnityEngine;

// Player bot personas (stage 6d, STAGE6_PLAN.md 3.6): parameter sets over the same rules, so each persona senses,
// remembers and decides the same way and only weighs things differently. "balanced" is the bot as tuned up to
// 2026-12-08 and is held out of training, for evaluation only (PLAYER_AI_DESIGN.md). All values are PROPOSED.
public static class BotPersona
{
    public const string Balanced = "balanced";
    public static readonly string[] Names = { "runner", "sneaker", "hider", "fighter", Balanced };

    public static bool IsKnown(string name) => System.Array.IndexOf(Names, name) >= 0;

    // Sets the persona's values on the bot's parts (after PlayerBot.Start has made them). False: unknown name,
    // nothing changed.
    public static bool Apply(PlayerBot bot, string name)
    {
        var t = bot.Threat;
        var d = bot.Driver;
        switch (name)
        {
            case Balanced:
                return true;

            case "runner":   // sprints, direct routes, flees rather than hides
                d.sprintAbove = 0.35f; d.sprintBelow = 0.1f; d.sprintMinDistance = 15f;
                t.useHiding = false;
                t.engageRange = 12f; t.stunCloseRange = 7f;            // stuns only when cornered
                t.endgameEngageRange = 30f; t.endgameStunCloseRange = 12f;   // but in the endgame it fights its way to the circle (owner, 2026-12-09)
                t.fleeSightRange = 50f; t.fleeCalmTime = 6f;
                t.breakSight = true;              // loses it behind cover, again and again (owner, 2026-12-09)
                bot.sprintOnlyWhenSafe = true;    // sprints on walks only when it knows the Stalker is far
                t.sneakSeenTime = 8f; t.sneakHeardTime = 5f; t.sneakRange = 25f;
                t.reactionMin = 0.15f; t.reactionMax = 0.4f;
                return true;

            case "sneaker":  // crouches near danger for long, rarely sprints, light off when it can
                d.sprintAbove = 0.8f; d.sprintMinDistance = 120f;
                t.sneakSeenTime = 45f; t.sneakHeardTime = 30f; t.sneakRange = 120f;
                t.engageRange = 18f; t.fleeSightRange = 30f;
                t.reactionMin = 0.3f; t.reactionMax = 0.7f;
                // On every walk too (owner, 2026-12-09): crouched from dusk on and in unexplored ground, light only
                // in deep night (the night daylight range is 15 m).
                bot.crouchBelowRange = 60f;
                bot.sneakAfterPickup = 30f;       // after a pickup, 30 s crouched and dark (owner, 2026-12-09)
                bot.sneakUnexploredShare = 0.4f;
                bot.lightBelowRange = 20f; bot.lightReserve = 40f;
                // Owner, 2026-12-12: crouches only in the open, routes along cover, runs (breaking sight) once
                // it sees the Stalker stalking it, and fights its way through the endgame.
                bot.crouchOnlyInOpen = true;
                bot.coverRouteRange = 20f;
                t.runWhenSeenRange = 60f; t.breakSight = true;
                t.endgameEngageRange = 30f; t.endgameStunCloseRange = 12f;
                return true;

            case "hider":    // goes for a hiding spot at the first sign of the Stalker (owner, 2026-12-08: never
                             // when it is coming at it; sprints only to flee, to the circle or to the truck; creeps
                             // into ground it has not seen; looks around more)
                t.hideOnSense = true;
                t.noHideWhenCharged = true;
                bot.sprintOnlyUrgent = true;
                bot.sneakUnexploredShare = 0.6f;
                bot.scanAlways = true;
                d.scanAngle = 70f; d.scanPeriod = 4f;
                t.hideSearchRange = 60f; t.hideMargin = 5f; t.hideCalmTime = 35f;
                t.engageRange = 15f;
                // From hiding spot to hiding spot on every walk, and seen farther than 20 m it hides instead of
                // running (owner, 2026-12-09: hide before the Stalker gets close).
                bot.coverHopRange = 25f;
                bot.hideAfterPickupRange = 60f;   // after a pickup it hides 20 s (owner, 2026-12-09)
                t.fleeSightRange = 20f;
                // Owner, 2026-12-12: runs (breaking sight) once it sees the Stalker stalking it instead of making
                // for a bush, stays hidden longer when it hears it near, and fights its way through the endgame.
                t.runWhenSeenRange = 60f; t.breakSight = true;
                t.hideHeardNearExtra = 20f;
                t.endgameEngageRange = 30f; t.endgameStunCloseRange = 12f;
                return true;

            case "fighter":  // keeps the battery up and stuns when the Stalker comes close
                t.useHiding = false;
                t.engageRange = 35f; t.stunCloseRange = 14f; t.stunMinBattery = 15f; t.stunRetryTime = 3f;
                t.fleeSightRange = 25f; t.sneakRange = 30f;
                t.reactionMin = 0.1f; t.reactionMax = 0.35f;
                bot.lightBelowRange = 38f; bot.lightReserve = 45f;   // walks darker to keep charge for stuns
                return true;
        }
        Debug.LogWarning($"BotPersona: unknown persona \"{name}\"; known: {string.Join(", ", Names)}.");
        return false;
    }
}
