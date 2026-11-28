using UnityEngine;

// Noise is the only way anything is heard (D22). A noise has a position and an audible radius in metres:
// a listener hears it when the distance is within the radius (halved if something solid is in between),
// times the listener's own sensitivity. Silence is never heard.
public enum NoiseSource
{
    Player,
    Stalker
}

public struct NoiseEvent
{
    public Vector3 Position;
    public float Radius;        // audible distance in metres, before cover
    public NoiseSource Source;
    public string Kind;         // "footstep_walk", "footstep_sprint", "landing", ...
    public float Time;
    public bool IgnoresCover;   // ritual sounds (2026-11-28): not halved by terrain or cover
}

public static class NoiseSystem
{
    // Applied to the radius when the straight line between noise and listener is blocked (D22: halves).
    public const float CoverFactor = 0.5f;

    public static event System.Action<NoiseEvent> Emitted;

    // ignoresCover: a sound that is not halved by cover (the ritual's candle sounds, 2026-11-28). Every listener
    // applies it the same way, so both Stalker brains and the Player AI still only learn of it by hearing it.
    public static void Emit(Vector3 position, float radius, NoiseSource source, string kind, bool ignoresCover = false)
    {
        if (radius <= 0f) return;

        var e = new NoiseEvent
        {
            Position = position,
            Radius = radius,
            Source = source,
            Kind = kind,
            Time = UnityEngine.Time.time,
            IgnoresCover = ignoresCover
        };

        var log = RunLog.Event("noise")
            .Str("source", source == NoiseSource.Player ? "player" : "stalker")
            .Str("kind", kind)
            .Num("radius", radius)
            .Vec("pos", position);
        if (ignoresCover) log = log.Bool("ignores_cover", true);
        log.Send();

        Emitted?.Invoke(e);
    }

    // The distance at which this listener still hears the noise.
    public static float AudibleDistance(float radius, bool occluded, float sensitivity) =>
        radius * (occluded ? CoverFactor : 1f) * sensitivity;

    public static bool IsAudible(float radius, float distance, bool occluded, float sensitivity) =>
        distance <= AudibleDistance(radius, occluded, sensitivity);

    // Is the straight line from the noise to the listener's ear blocked by anything on these layers?
    // The noise is raised 0.5 m so ground under a footstep does not count as cover.
    public static bool IsOccluded(Vector3 noisePosition, Vector3 ear, LayerMask occluders) =>
        Physics.Linecast(noisePosition + Vector3.up * 0.5f, ear, occluders, QueryTriggerInteraction.Ignore);
}
