using UnityEngine;

// Perception layer: what the Stalker can sense right now. Reads the world, never changes the Stalker.
// All tuning values come from the serialized fields on StalkerMove.
public class StalkerPerception
{
    public struct PlayerPercept
    {
        public float Distance;          // true distance, for logging only
        public bool CanSee;
        public bool CanHear;            // an audible player noise arrived since the last sense (D22)
        public Vector3 HeardPosition;   // where that noise was made
        public float HeardRadius;
        public string HeardKind;
        public bool HeardThroughCover;
    }

    // Noises older than this when the brain reads them are ignored (for example while dormant).
    const float MaxNoiseAge = 0.5f;

    public struct PlayerGaze
    {
        public bool FacingStalker;
        public bool CanSeeStalker;
    }

    readonly StalkerMove owner;
    readonly NoiseHearing hearing;
    Transform playerCached;
    bool loggedCanSee;

    public StalkerPerception(StalkerMove owner)
    {
        this.owner = owner;
        hearing = new NoiseHearing(
            () => owner.transform.position + Vector3.up * owner.eyeHeight,
            () => owner.obstacleMask,
            () => owner.hearingSensitivity,
            NoiseSource.Player);
    }

    public void StartListening() => hearing.StartListening();
    public void StopListening() => hearing.StopListening();

    // The most recent sensing result, for logging, debugging and the trace harness.
    public PlayerPercept LastPercept { get; private set; }

    public Transform Player => playerCached;

    public void FindPlayerByTag()
    {
        var playerObj = GameObject.FindGameObjectWithTag(owner.targetTag);
        if (playerObj != null) playerCached = playerObj.transform;
    }

    // Called at the start of every frame; looks the player up again only if it was lost.
    public Transform RefreshPlayer()
    {
        if (playerCached == null)
        {
            var pgo = GameObject.FindGameObjectWithTag(owner.targetTag);
            if (pgo != null) playerCached = pgo.transform;
        }
        return playerCached;
    }

    public float DistanceTo(Transform target) => Vector3.Distance(owner.transform.position, target.position);

    // Sight (cone + line of sight) and hearing (noise events, D22).
    public PlayerPercept SensePlayer(Transform target)
    {
        var p = new PlayerPercept();
        Transform self = owner.transform;
        p.Distance = Vector3.Distance(self.position, target.position);

        if (p.Distance <= owner.detectionRadius)
        {
            Vector3 eyePos = self.position + Vector3.up * owner.eyeHeight;
            Vector3 dir = (target.position + Vector3.up * owner.eyeHeight - eyePos).normalized;
            float angle = Vector3.Angle(self.forward, dir);

            if (angle < owner.fieldOfViewAngle / 2f)
            {
                if (!Physics.Raycast(eyePos, dir, p.Distance, owner.obstacleMask))
                    p.CanSee = true;
            }
        }

        if (hearing.TryConsume(Time.time, MaxNoiseAge, out NoiseHearing.Heard heard))
        {
            p.CanHear = true;
            p.HeardPosition = heard.Noise.Position;
            p.HeardRadius = heard.Noise.Radius;
            p.HeardKind = heard.Noise.Kind;
            p.HeardThroughCover = heard.Occluded;
        }

        LastPercept = p;
        return p;
    }

    // Writes "stalker.senses" when sight is gained or lost, and "stalker.heard" for every noise heard.
    public void LogSensesIfChanged(PlayerPercept p)
    {
        if (p.CanSee != loggedCanSee)
        {
            loggedCanSee = p.CanSee;
            RunLog.Event("stalker.senses")
                .Bool("see", p.CanSee)
                .Num("dist", p.Distance)
                .Send();
        }

        if (p.CanHear)
        {
            RunLog.Event("stalker.heard")
                .Str("kind", p.HeardKind)
                .Num("radius", p.HeardRadius)
                .Bool("cover", p.HeardThroughCover)
                .Num("dist", Vector3.Distance(owner.transform.position, p.HeardPosition))
                .Vec("noise_pos", p.HeardPosition)
                .Send();
        }
    }

    // Is the player looking at the Stalker with a clear line of sight? Used for dormant activation.
    public PlayerGaze ObservePlayerGaze(Transform playerTransform, float playerDist)
    {
        Transform cam = Camera.main != null ? Camera.main.transform : playerTransform;
        Vector3 camPos = cam.position;
        Vector3 stalkerCenter = owner.transform.position + Vector3.up * owner.eyeHeight;
        Vector3 dirToStalker = stalkerCenter - camPos;
        float distToStalker = dirToStalker.magnitude;
        Vector3 dirNorm = dirToStalker.normalized;
        float angle = Vector3.Angle(cam.forward, dirNorm);

        var gaze = new PlayerGaze { FacingStalker = angle <= owner.playerSeeAngle };

        if (gaze.FacingStalker && playerDist <= owner.activationMaxDistance)
        {
            RaycastHit hit;
            bool blocked = (int)owner.playerVisionMask == 0
                ? Physics.Raycast(camPos, dirNorm, out hit, distToStalker)
                : Physics.Raycast(camPos, dirNorm, out hit, distToStalker, owner.playerVisionMask);

            gaze.CanSeeStalker = !blocked;
        }
        return gaze;
    }

    // Is the player's flashlight beam on the Stalker's eyes with nothing in between?
    // Existing behaviour: uses the light's own spot angle (the stunAngle field is not used).
    public bool IsInFlashlightBeam()
    {
        Light flashlight = owner.flashlightSpotlight;
        if (!flashlight.enabled) return false;

        Vector3 lightOrigin = flashlight.transform.position;
        Vector3 stalkerTarget = owner.transform.position + Vector3.up * owner.eyeHeight;
        Vector3 directionToStalker = (stalkerTarget - lightOrigin).normalized;
        float distance = Vector3.Distance(lightOrigin, stalkerTarget);
        float angleToStalker = Vector3.Angle(flashlight.transform.forward, directionToStalker);

        if (angleToStalker < flashlight.spotAngle / 2f && distance <= owner.stunMaxDistance)
            return !Physics.Raycast(lightOrigin, directionToStalker, distance, owner.obstacleMask);
        return false;
    }

    // The target's velocity, for leading it during a chase.
    public Vector3 TargetVelocity(Transform target)
    {
        var rb = target.GetComponent<Rigidbody>();
        if (rb != null)
            return rb.linearVelocity;

        var pm = target.GetComponent<PlayerMovement>();
        if (pm != null)
            return pm.CurrentVelocity;

        var controller = target.GetComponent<CharacterController>();
        if (controller != null)
            return controller.velocity;

        return Vector3.zero;
    }
}
