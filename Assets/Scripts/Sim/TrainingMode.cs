using UnityEngine;

// Training mode (roadmap stage 5, D45, Documentation/STAGE5_PLAN.md step 5a).
// One switch for the few places where the game flow differs while episodes run by themselves:
//   - a catch applies the capture instantly (no fade, drag or getting up), and play continues;
//   - death and escape report the end of the episode instead of showing the death screen or the credits and quitting;
//   - the pause menu is inert (the episode manager owns the time scale);
//   - audio is paused and plain Debug.Log messages are dropped (warnings and errors are kept).
// Off by default, so the game is unchanged. It is switched on by the -training command-line flag, or by the
// training scene through Enable().
public static class TrainingMode
{
    public static bool IsOn { get; private set; }

    // Raised when the player dies ("died") or escapes ("escaped"); the episode manager (step 5b) listens.
    public static event System.Action<string> EpisodeEnded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ReadCommandLine()
    {
        IsOn = false;
        EpisodeEnded = null;
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-training") >= 0)
            Enable();
    }

    public static void Enable()
    {
        if (IsOn) return;
        IsOn = true;
        AudioListener.pause = true;
        Debug.unityLogger.filterLogType = LogType.Warning;   // keeps warnings, errors and exceptions
        RunLog.Event("training.mode_on").Send();
    }

    // For EditMode tests only.
    public static void SetForTests(bool on)
    {
        IsOn = on;
        if (!on) EpisodeEnded = null;
    }

    public static void ReportEnd(string reason)
    {
        RunLog.Event("training.end_signal").Str("reason", reason).Send();
        EpisodeEnded?.Invoke(reason);
    }
}
