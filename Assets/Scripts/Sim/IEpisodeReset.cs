// In-place episode reset (roadmap stage 5b, D45, Documentation/STAGE5_PLAN.md 3.3).
// Every component that keeps state across a run implements this. EpisodeManager calls CaptureEpisodeStart once,
// after every Start has run and before the first Update, then ResetForEpisode at the start of each later episode,
// in ResetOrder (lowest first). After the reset the component must behave exactly as it did right after Start.
public interface IEpisodeReset
{
    int ResetOrder { get; }
    void CaptureEpisodeStart();
    void ResetForEpisode(EpisodeInfo episode);
}

public struct EpisodeInfo
{
    public int Episode;     // 1 for the episode that starts with the scene load
    public int Seed;        // UnityEngine.Random is seeded with it before the resets run; the ritual draws its candles from it
}

// The fixed reset order (STAGE5_PLAN.md 3.3). The world first, then the player, then the Stalker (which reads
// where the player is), then the game manager (state and clock).
public static class EpisodeResetOrder
{
    public const int Ritual = 100;
    public const int Flashlight = 200;
    public const int Interaction = 250;   // journal, truck
    public const int Player = 300;
    public const int PlayerParts = 310;   // health, hiding, camera follow
    public const int Camera = 320;        // the look direction, after the camera holder
    public const int Capture = 400;
    public const int Stalker = 500;
    public const int Game = 600;
}
