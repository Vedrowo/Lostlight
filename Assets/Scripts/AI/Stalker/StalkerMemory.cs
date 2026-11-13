using UnityEngine;

// Memory layer: what the Stalker knows or remembers about the player beyond the current frame.
public class StalkerMemory
{
    // Where and when the player was last confirmed (by sight, or continuously while chasing).
    public Vector3 LastSeenPosition;
    public float LastSeenTime;

    // The player while the Stalker is tracking them; null when not tracking.
    public Transform CurrentTarget;

    // Dormant activation bookkeeping: has the player looked at the Stalker, and for how long.
    public bool HasBeenSeenByPlayer;
    public float PlayerSeeTimer;
    public float PlayerLookAwayTimer;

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
