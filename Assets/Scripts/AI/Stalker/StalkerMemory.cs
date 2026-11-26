using UnityEngine;

// Memory layer: what the Stalker knows or remembers about the player beyond the current frame.
public class StalkerMemory
{
    // Where and when the player was last confirmed (by sight, or continuously while chasing).
    public Vector3 LastSeenPosition;
    public float LastSeenTime;

    // The player while the Stalker is tracking them; null when not tracking.
    public Transform CurrentTarget;

    // Hiding (stage 4e, D24/D31): the spot the Stalker is about to check, and every spot it has watched
    // the player hide in (remembered for the rest of the run).
    public HidingSpot SuspectedSpot;
    public readonly System.Collections.Generic.List<HidingSpot> SpotsSeenUsed = new System.Collections.Generic.List<HidingSpot>();
    // Remembered spots are tried once per search.
    public bool CheckedRememberedSpots;

    public void SawPlayerHide(HidingSpot spot)
    {
        SuspectedSpot = spot;
        if (spot != null && !SpotsSeenUsed.Contains(spot)) SpotsSeenUsed.Add(spot);
    }

    // Patrol (stage 4g, D27): when each patrol area (zone) was last checked, in game time. Knowledge of
    // its own movements only; nothing here comes from the player's position.
    readonly System.Collections.Generic.Dictionary<string, float> areaChecked = new System.Collections.Generic.Dictionary<string, float>();
    public float AreaLastChecked(string areaId) =>
        areaId != null && areaChecked.TryGetValue(areaId, out float t) ? t : float.NegativeInfinity;
    public void MarkAreaChecked(string areaId, float time)
    {
        if (areaId != null) areaChecked[areaId] = time;
    }

    // Passive mode (D34): which way the player was facing the last time the Stalker saw them.
    public Vector3 LastSeenFacing;
    public float LastSeenFacingTime = -999f;
    // How the player was moving the last time it saw them (for tracking a player who ran off).
    public Vector3 LastSeenVelocity;

    public void RecordSighting(Vector3 position, float time)
    {
        LastSeenPosition = position;
        LastSeenTime = time;
    }

    // Value used by the original code to mean "never seen".
    public void ForgetSighting()
    {
        LastSeenTime = -999f;
    }
}
