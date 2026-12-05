using UnityEngine;

// Game time since the current episode started (roadmap stage 5b, D45). Gameplay timers read EpisodeClock.Now
// instead of Time.time, so an episode that starts after an in-place reset sees exactly the times the first
// episode after loading the scene saw.
//
// Until the first reset this is Time.time, so the game (one episode, never reset) is unchanged.
// After a reset it starts again from the values the first frame had and adds each frame's and each physics
// step's time, as Unity's own clock does: subtracting a start time instead gives different float roundings,
// and those alone made a reset episode drift from a freshly loaded one (5b check, 2026-12-02).
// Like Time.time, it reads the fixed time inside FixedUpdate and the frame time elsewhere.
public static class EpisodeClock
{
    static bool restarted;
    static double frameNow, fixedNow;
    static int frameOf;            // the frame frameNow belongs to
    static double frameRawOf;      // Time.timeAsDouble of that frame
    static double fixedRawOf;      // Time.fixedTimeAsDouble that fixedNow belongs to
    static bool holding;
    static double heldValue;

    public static float Now
    {
        get
        {
            if (holding) return (float)heldValue;
            if (!restarted) return Time.time;
            return Time.inFixedTimeStep ? (float)FixedNow() : (float)FrameNow();
        }
    }

    // The time Unity would give in the current context (for recording the first frame's values).
    public static double RawNow => Time.inFixedTimeStep ? Time.fixedTimeAsDouble : Time.timeAsDouble;

    // Restarts the clock in the current frame: frame-time readings give `frameTime`, fixed-time readings give
    // `fixedTime` (both as the first frame had them); from the next frame and physics step on they advance.
    public static void Restart(double frameTime, double fixedTime)
    {
        restarted = true;
        frameNow = frameTime;
        frameOf = Time.frameCount;
        frameRawOf = Time.inFixedTimeStep ? double.NaN : Time.timeAsDouble;   // known at the first frame-time reading
        fixedNow = fixedTime;
        fixedRawOf = Time.fixedTimeAsDouble;
    }

    // While held, Now reads `value` everywhere (the resets read the time the Start methods read).
    public static void Hold(double value) { holding = true; heldValue = value; }
    public static void Release() => holding = false;

    static double FrameNow()
    {
        int f = Time.frameCount;
        double raw = Time.timeAsDouble;
        if (double.IsNaN(frameRawOf))
        {
            // Restarted inside FixedUpdate: this frame's frame time is first seen now.
            frameRawOf = f == frameOf ? raw : raw - Time.deltaTime;
        }
        if (f != frameOf)
        {
            // The double step Unity added (Time.deltaTime is only its float rounding).
            frameNow += raw - frameRawOf;
            frameOf = f;
            frameRawOf = raw;
        }
        return frameNow;
    }

    static double FixedNow()
    {
        double raw = Time.fixedTimeAsDouble;
        if (raw != fixedRawOf)
        {
            fixedNow += raw - fixedRawOf;
            fixedRawOf = raw;
        }
        return fixedNow;
    }

    // Back to plain Time.time (a new scene load, and EditMode tests).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear()
    {
        restarted = false;
        holding = false;
        frameNow = fixedNow = 0d;
    }
}
