using UnityEngine;

// Perception layer: what the Stalker can sense right now. Reads the world, never changes the Stalker.
// All tuning values come from the serialized fields on StalkerMove.
public class StalkerPerception
{
    public struct PlayerPercept
    {
        public float Distance;
        public bool CanSee;
        public bool CanHear;
        public float EffectiveHearing;
        public float Noise;
    }

    public struct PlayerGaze
    {
        public bool FacingStalker;
        public bool CanSeeStalker;
    }

    readonly StalkerMove owner;
    Transform playerCached;
    bool loggedCanSee;
    bool loggedCanHear;

    public StalkerPerception(StalkerMove owner)
    {
        this.owner = owner;
    }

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

    // Sight (cone + line of sight) and hearing (distance against a noise-scaled radius).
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

        float moveNoise = 0f;
        var pm = target.GetComponent<PlayerMovement>();
        if (pm != null)
            moveNoise = pm.NoiseLevel;
        else
        {
            var rb = target.GetComponent<Rigidbody>();
            if (rb != null)
                moveNoise = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude;
        }

        float effectiveHearing = owner.hearingRadius;
        if (moveNoise > 3f) effectiveHearing *= owner.loudHearingMultiplier;
        if (pm != null && pm.IsCrouching) effectiveHearing *= 0.45f;

        p.Noise = moveNoise;
        p.EffectiveHearing = effectiveHearing;
        // Existing behaviour: hearing is a distance check; a silent player inside the radius is still heard.
        p.CanHear = p.Distance <= effectiveHearing;
        return p;
    }

    // Writes "stalker.senses" whenever the see/hear result changes.
    public void LogSensesIfChanged(PlayerPercept p)
    {
        if (p.CanSee == loggedCanSee && p.CanHear == loggedCanHear) return;
        loggedCanSee = p.CanSee;
        loggedCanHear = p.CanHear;
        RunLog.Event("stalker.senses")
            .Bool("see", p.CanSee)
            .Bool("hear", p.CanHear)
            .Num("dist", p.Distance)
            .Num("hearing_radius", p.EffectiveHearing)
            .Num("p_noise", p.Noise)
            .Send();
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
