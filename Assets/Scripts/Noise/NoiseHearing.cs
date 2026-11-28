using UnityEngine;

// A listener's ears. Subscribes to NoiseSystem, decides at the moment of the noise whether it was
// audible (distance, cover, sensitivity), and keeps the most recent audible noise until the owner reads it.
// Used by the Stalker now; the Player AI can use the same class to hear the Stalker.
public class NoiseHearing
{
    public struct Heard
    {
        public NoiseEvent Noise;
        public float Distance;
        public bool Occluded;
    }

    readonly System.Func<Vector3> earPosition;
    readonly System.Func<LayerMask> occluders;
    readonly System.Func<float> sensitivity;
    readonly NoiseSource listenFor;

    bool hasPending;
    Heard pending;
    bool listening;

    public NoiseHearing(System.Func<Vector3> earPosition, System.Func<LayerMask> occluders,
                        System.Func<float> sensitivity, NoiseSource listenFor)
    {
        this.earPosition = earPosition;
        this.occluders = occluders;
        this.sensitivity = sensitivity;
        this.listenFor = listenFor;
    }

    public void StartListening()
    {
        if (listening) return;
        NoiseSystem.Emitted += OnNoise;
        listening = true;
    }

    public void StopListening()
    {
        if (!listening) return;
        NoiseSystem.Emitted -= OnNoise;
        listening = false;
        hasPending = false;
    }

    // Decides audibility at emission time; public so tests can feed noises directly.
    public void OnNoise(NoiseEvent e)
    {
        if (e.Source != listenFor) return;

        Vector3 ear = earPosition();
        float distance = Vector3.Distance(e.Position, ear);
        float sens = sensitivity();
        if (distance > NoiseSystem.AudibleDistance(e.Radius, false, sens)) return; // too far even in the open

        bool occluded = !e.IgnoresCover && NoiseSystem.IsOccluded(e.Position, ear, occluders());
        if (!NoiseSystem.IsAudible(e.Radius, distance, occluded, sens)) return;

        pending = new Heard { Noise = e, Distance = distance, Occluded = occluded };
        hasPending = true;
    }

    // The most recent audible noise not older than maxAge seconds, if any; reading clears it.
    public bool TryConsume(float now, float maxAge, out Heard heard)
    {
        heard = pending;
        if (!hasPending) return false;
        hasPending = false;
        return now - pending.Noise.Time <= maxAge;
    }
}
