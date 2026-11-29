using System.Collections.Generic;

// Stalker modes and their moves (D34, Documentation/STALKER_MODES_PLAN.md).
// A mode is what the Stalker is trying to do; a move ("action" in code, since StalkerMove is the component's
// name) is what it is doing right now. Each mode allows a fixed set of moves. The scripted brain picks moves
// by rules; a learned brain (stage 7) will pick from the same catalogue, with the other modes' moves masked.
public enum StalkerMode
{
    Neutral,   // patrol: find the player
    Passive,   // stalk: study and unsettle the player, keeping to cover
    Active     // hunt: catch the player
}

public enum StalkerActionKind
{
    None,
    // Neutral
    Patrol,
    Investigate,
    Search,
    // Neutral and Active
    CheckSpot,
    // Passive (step M3)
    Follow,
    Watch,
    MakeNoise,
    Withdraw,
    // Active
    Chase,
    Attack,
    SearchLastKnown,
    Evade      // 2026-11-28: lit from beyond stun range, it cuts to the side and comes in from the flank
}

public static class StalkerActionCatalogue
{
    static readonly Dictionary<StalkerMode, StalkerActionKind[]> allowed = new Dictionary<StalkerMode, StalkerActionKind[]>
    {
        { StalkerMode.Neutral, new[] { StalkerActionKind.Patrol, StalkerActionKind.Investigate, StalkerActionKind.Search, StalkerActionKind.CheckSpot } },
        { StalkerMode.Passive, new[] { StalkerActionKind.Follow, StalkerActionKind.Watch, StalkerActionKind.MakeNoise, StalkerActionKind.Withdraw } },
        { StalkerMode.Active,  new[] { StalkerActionKind.Chase, StalkerActionKind.Attack, StalkerActionKind.SearchLastKnown, StalkerActionKind.CheckSpot, StalkerActionKind.Evade } },
    };

    // The moves a brain may choose in this mode.
    public static IReadOnlyList<StalkerActionKind> AllowedIn(StalkerMode mode) => allowed[mode];

    // None (no move, for example while stunned) is allowed in every mode.
    public static bool IsAllowed(StalkerMode mode, StalkerActionKind action) =>
        action == StalkerActionKind.None || System.Array.IndexOf(allowed[mode], action) >= 0;

    // Log names, for example "check_spot".
    public static string LogName(StalkerActionKind action)
    {
        switch (action)
        {
            case StalkerActionKind.CheckSpot: return "check_spot";
            case StalkerActionKind.MakeNoise: return "make_noise";
            case StalkerActionKind.SearchLastKnown: return "search_last_known";
            default: return action.ToString().ToLowerInvariant();
        }
    }

    public static string LogName(StalkerMode mode) => mode.ToString().ToLowerInvariant();
}
