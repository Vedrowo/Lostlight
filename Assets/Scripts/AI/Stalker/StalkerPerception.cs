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
        public HidingSpot SawHideIn;    // the player hid in this spot while being watched (this frame only)
        public bool RevealedHidden;     // seen although hidden, because the Stalker is right next to them
        // Known only while it sees the player (D34): whether they look at it, which way they face, their light.
        public bool PlayerLooking;
        public Vector3 PlayerFacing;
        public bool LightOn;
        // The player's beam is on it, at any distance (it sees the light pointed at it; same test as the stun, 2026-11-28).
        public bool BeamOnMe;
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
            () => EyePosition(),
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

    // ---------- Sight on the player's body (D33) ----------

    PlayerMovement bodyCached;
    Transform bodyOwner;

    // The two points sight looks at: the player's camera and torso (PlayerMovement.SightEyePoint and
    // SightTorsoPoint). Without a PlayerMovement (tests), 0.7 m above and at the target's position.
    void BodyPointsOf(Transform target, out Vector3 eye, out Vector3 torso)
    {
        if (target != bodyOwner)
        {
            bodyOwner = target;
            bodyCached = target != null ? target.GetComponent<PlayerMovement>() : null;
        }
        if (bodyCached != null)
        {
            eye = bodyCached.SightEyePoint;
            torso = bodyCached.SightTorsoPoint;
        }
        else
        {
            eye = target.position + Vector3.up * 0.7f;
            torso = target.position;
        }
    }

    // Which part of its view a point at this horizontal angle off its facing, and this distance, is in (D35).
    // Central: seen. Peripheral: seen only while the player moves. None: not seen (too far, or behind it).
    public enum ViewZone { None, Central, Peripheral }
    public static ViewZone ViewZoneOf(float angle, float distance, float centralAngle, float centralRange, float peripheralAngle, float peripheralRange)
    {
        if (angle <= centralAngle * 0.5f && distance <= centralRange) return ViewZone.Central;
        if (angle <= peripheralAngle * 0.5f && distance <= peripheralRange) return ViewZone.Peripheral;
        return ViewZone.None;
    }

    // Angle between two directions seen from above (height ignored), in degrees.
    public static float FlatAngle(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return 0f;
        return Vector3.Angle(a, b);
    }

    // Seen when the line from the Stalker's eye to either body point is clear of obstacles.
    public static bool BodyVisible(Vector3 from, Vector3 bodyEye, Vector3 bodyTorso, LayerMask obstacles)
    {
        return Clear(from, bodyEye, obstacles) || Clear(from, bodyTorso, obstacles);
    }

    static bool Clear(Vector3 from, Vector3 to, LayerMask obstacles)
    {
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 0.001f) return true;
        return !Physics.Raycast(from, d / dist, dist, obstacles);
    }

    // The player's hiding state (concealment, a sight rule), looked up once per player object.
    PlayerHiding hidingCached;
    Transform hidingOwner;
    PlayerHiding HidingOf(Transform target)
    {
        if (target != hidingOwner)
        {
            hidingOwner = target;
            hidingCached = target != null ? target.GetComponent<PlayerHiding>() : null;
        }
        return hidingCached;
    }

    // The Stalker's eye under low ceilings (tunnels): eyeHeight above its feet, but never higher than just
    // under a ceiling above it. In the open nothing is above, so this is base + eyeHeight.
    const float CeilingProbeStart = 0.2f;
    const float CeilingMargin = 0.3f;
    public Vector3 LookPoint(Vector3 basePosition)
    {
        float h = owner.EyeHeightWorld;
        Vector3 start = basePosition + Vector3.up * CeilingProbeStart;
        if (Physics.Raycast(start, Vector3.up, out RaycastHit hit, h, owner.obstacleMask, QueryTriggerInteraction.Ignore))
            h = Mathf.Min(h, Mathf.Max(CeilingProbeStart, CeilingProbeStart + hit.distance - CeilingMargin));
        return basePosition + Vector3.up * h;
    }
    public Vector3 EyePosition() => LookPoint(owner.transform.position);

    float lastSightCheckAt = float.NegativeInfinity, lastSpottedAt = float.NegativeInfinity, spotProgress;

    public float DistanceTo(Transform target) => Vector3.Distance(owner.transform.position, target.position);

    // Sight (cone + line of sight) and hearing (noise events, D22).
    public PlayerPercept SensePlayer(Transform target)
    {
        var p = new PlayerPercept();
        Transform self = owner.transform;
        p.Distance = Vector3.Distance(self.position, target.position);

        SightRanges(out float centralRange, out float peripheralRange);
        // A crouching player is a smaller, lower shape: seen less far, and moving in the peripheral view noticed
        // only nearer (owner, 2026-12-09). Not with the flashlight on: the light gives them away.
        BodyPointsOf(target, out Vector3 bodyEye, out Vector3 bodyTorso);
        if (bodyCached != null && bodyCached.IsCrouching)
        {
            if (flashlightCached == null) flashlightCached = Object.FindAnyObjectByType<FlashlightController>();
            if (flashlightCached == null || !flashlightCached.IsOn)
            {
                centralRange *= owner.crouchSightFactor;
                peripheralRange *= owner.crouchPeripheralFactor;
            }
        }
        bool inSight = false;
        float seenSpeed = 0f;
        if (p.Distance <= Mathf.Max(centralRange, peripheralRange))
        {
            // Since D33 the Stalker looks at the player's body (camera and torso points), not at a point
            // eyeHeight above them, so rocks, logs and ridges give cover.
            // Since D35: a central cone seen far; a wide peripheral view, nearer, that only notices movement;
            // only behind it is blind.
            Vector3 eyePos = EyePosition();
            float angle = FlatAngle(self.forward, bodyEye - self.position);
            Vector3 v = TargetVelocity(target);
            float flatSpeed = new Vector2(v.x, v.z).magnitude;

            var zone = ViewZoneOf(angle, p.Distance, owner.fieldOfViewAngle, centralRange, owner.peripheralViewAngle, peripheralRange);
            bool noticeable = zone == ViewZone.Central || (zone == ViewZone.Peripheral && flatSpeed > owner.peripheralMotionSpeed);
            if (noticeable)
            {
                if (BodyVisible(eyePos, bodyEye, bodyTorso, owner.obstacleMask))
                {
                    inSight = true;
                    seenSpeed = flatSpeed;
                }
            }
        }

        // Spotting takes time (owner, 2026-12-09): a player it has not had in sight lately must stay in view for
        // (distance - spotInstantRange) / spotMetresPerSecond seconds (about 1 s at 50 m, 2 s at 100 m) before it
        // is seen; and beyond stillUnseenBeyond a player standing still is not noticed at all. Once seen, sight is
        // immediate again for spotMemoryTime seconds after it last had them in sight.
        float now = EpisodeClock.Now;
        float sdt = float.IsNegativeInfinity(lastSightCheckAt) ? 0f : Mathf.Clamp(now - lastSightCheckAt, 0f, 0.5f);
        lastSightCheckAt = now;
        bool knownNow = now - lastSpottedAt <= owner.spotMemoryTime;
        if (inSight && !knownNow && p.Distance > owner.stillUnseenBeyond && seenSpeed <= owner.peripheralMotionSpeed) inSight = false;
        if (inSight)
        {
            spotProgress += sdt;
            float need = knownNow ? 0f : Mathf.Max(0f, (p.Distance - owner.spotInstantRange) / Mathf.Max(0.01f, owner.spotMetresPerSecond));
            if (spotProgress >= need)
            {
                p.CanSee = true;
                lastSpottedAt = now;
            }
        }
        else spotProgress = Mathf.Max(0f, spotProgress - sdt);

        if (p.CanSee)
        {
            var gaze = ObservePlayerGaze(target, p.Distance);
            p.PlayerLooking = gaze.FacingStalker && gaze.CanSeeStalker;
            p.PlayerFacing = PlayerViewForward(target);
            if (flashlightCached == null) flashlightCached = Object.FindAnyObjectByType<FlashlightController>();
            p.LightOn = flashlightCached != null && flashlightCached.IsOn;
            p.BeamOnMe = p.LightOn && owner.flashlightSpotlight != null && IsInFlashlightBeam(owner.flashlightSpotlight.range);
        }

        // Hiding (stage 4e, D24/D31) is a sight rule, like walls: a hidden player cannot be seen. If the
        // Stalker was watching as they hid, it knows the spot. Right next to them, or standing at their
        // spot (checking it), it sees them anyway.
        var hiding = HidingOf(target);
        if (hiding != null && hiding.IsHidden && hiding.CurrentSpot != null)
        {
            if (p.CanSee && LastPercept.CanSee && !LastPercept.RevealedHidden)
                p.SawHideIn = hiding.CurrentSpot;
            p.CanSee = false;

            Vector3 flat = target.position - self.position;
            flat.y = 0f;
            bool close = flat.magnitude <= owner.hiddenRevealDistance
                         || hiding.CurrentSpot.FlatDistance(self.position) <= 1f;
            if (close)
            {
                if (BodyVisible(EyePosition(), bodyEye, bodyTorso, owner.obstacleMask))
                {
                    p.CanSee = true;
                    p.RevealedHidden = true;
                }
            }
        }

        if (hearing.TryConsume(EpisodeClock.Now, MaxNoiseAge, out NoiseHearing.Heard heard))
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

    FlashlightController flashlightCached;
    SunlightControl sunCached;
    bool sunLooked;

    // How far it sees now (owner, 2026-12-08): the day ranges by day, the night ranges at night, blended over dusk
    // with the same sun elevations as the player bot's daylight (BotSight); by day also with no sun in the scene.
    // A player with the flashlight on is seen as far as by day (flashlightRevealsAtNight).
    void SightRanges(out float central, out float peripheral)
    {
        if (!sunLooked) { sunCached = Object.FindAnyObjectByType<SunlightControl>(); sunLooked = true; }
        float night = sunCached != null ? NightFraction(SunlightControl.SunElevation(sunCached.timeOfDay / 24f)) : 0f;
        if (night > 0f && owner.flashlightRevealsAtNight)
        {
            if (flashlightCached == null) flashlightCached = Object.FindAnyObjectByType<FlashlightController>();
            if (flashlightCached != null && flashlightCached.IsOn) night = 0f;
        }
        central = Mathf.Lerp(owner.sightRange, Mathf.Min(owner.nightSightRange, owner.sightRange), night);
        peripheral = Mathf.Lerp(owner.peripheralSightRange, Mathf.Min(owner.nightPeripheralSightRange, owner.peripheralSightRange), night);
    }

    // 0 by day, 1 at night, smoothly between (BotSight.DaylightRange's blend).
    public static float NightFraction(float sunElevation)
    {
        float t = Mathf.InverseLerp(BotSight.NightElevation, BotSight.DuskStartElevation, sunElevation);
        return 1f - t * t * (3f - 2f * t);
    }

    // The player's view: their camera (PlayerMovement.cameraTransform), not Camera.main, so the debug
    // camera does not change it.
    Transform PlayerViewTransform(Transform playerTransform)
    {
        BodyPointsOf(playerTransform, out _, out _);   // caches the PlayerMovement
        if (bodyCached != null && bodyCached.cameraTransform != null) return bodyCached.cameraTransform;
        return Camera.main != null ? Camera.main.transform : playerTransform;
    }

    public Vector3 PlayerViewForward(Transform playerTransform) => PlayerViewTransform(playerTransform).forward;

    // Is the player looking at the Stalker with a clear line of sight? Since D34 used by Passive mode
    // (only while the Stalker sees the player), formerly for dormant activation.
    public PlayerGaze ObservePlayerGaze(Transform playerTransform, float playerDist)
    {
        Transform cam = PlayerViewTransform(playerTransform);
        Vector3 camPos = cam.position;
        Vector3 stalkerCenter = EyePosition();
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
    // Uses the light's own spot angle (the stunAngle field is not used), and the Stalker must face the light.
    public bool IsInFlashlightBeam() => IsInFlashlightBeam(owner.stunMaxDistance);

    // The same test at any distance up to maxDistance (the evade percept uses the light's range).
    public bool IsInFlashlightBeam(float maxDistance)
    {
        Light flashlight = owner.flashlightSpotlight;
        if (!flashlight.enabled) return false;

        // Since D38 the beam counts on any part of its body, including the body's width, so it can be blinded
        // up close too. The body is the visible model (modelHeight), not the eye height: the model is about
        // 6.5 m tall, its eye point 2.6 m, and up close the player aims at the face it sees (owner's run log
        // 20261127-183915: 26 to 65 degrees up at 2 to 5 m never counted against points up to 2.6 m).
        // Since 2026-11-28 (owner's play-test: blinded from behind) only while it faces the light.
        if (!FacesLight(owner.transform.position, owner.transform.forward, flashlight.transform.position, owner.stunFacingAngle))
            return false;
        return BeamOnBody(flashlight.transform.position, flashlight.transform.forward, flashlight.spotAngle,
            maxDistance, owner.transform.position, owner.ModelHeightWorld,
            owner.bodyRadius * owner.SizeScale, owner.obstacleMask);
    }

    // Is the light within facingAngle (full width, degrees) of the body's facing, measured flat?
    public static bool FacesLight(Vector3 bodyPosition, Vector3 bodyForward, Vector3 lightPosition, float facingAngle)
    {
        Vector3 toLight = lightPosition - bodyPosition; toLight.y = 0f;
        Vector3 forward = bodyForward; forward.y = 0f;
        if (toLight.sqrMagnitude < 1e-4f || forward.sqrMagnitude < 1e-6f) return true;
        return Vector3.Angle(forward, toLight) <= facingAngle * 0.5f;
    }

    // Body points the beam can land on, as fractions of the model height, from the knees to the top of the head.
    static readonly float[] BodyPointHeights = { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f };

    // Does the beam reach any point of a body standing at `feet`, `height` tall and `radius` wide?
    public static bool BeamOnBody(Vector3 origin, Vector3 forward, float spotAngle, float maxDistance,
                                  Vector3 feet, float height, float radius, LayerMask obstacles)
    {
        for (int i = 0; i < BodyPointHeights.Length; i++)
            if (BeamOn(origin, forward, spotAngle, maxDistance, feet + Vector3.up * (height * BodyPointHeights[i]), obstacles, radius))
                return true;
        return false;
    }

    // Flat distance from the flashlight to the Stalker (for the close-range stun time).
    public float FlashlightDistance()
    {
        Light flashlight = owner.flashlightSpotlight;
        if (flashlight == null) return float.PositiveInfinity;
        Vector3 d = owner.transform.position - flashlight.transform.position; d.y = 0f;
        return d.magnitude;
    }

    // Is a point inside a light cone (full spot angle) within range, with nothing in between?
    // With a radius, the point is the centre of a body part that wide: the beam counts if it reaches its edge.
    public static bool BeamOn(Vector3 origin, Vector3 forward, float spotAngle, float maxDistance, Vector3 point, LayerMask obstacles, float radius = 0f)
    {
        Vector3 d = point - origin;
        float distance = d.magnitude;
        if (distance < 0.001f || distance > maxDistance) return distance < 0.001f;
        float edge = radius > 0f ? Mathf.Atan2(radius, distance) * Mathf.Rad2Deg : 0f;
        if (Vector3.Angle(forward, d) - edge >= spotAngle * 0.5f) return false;
        return !Physics.Raycast(origin, d / distance, distance, obstacles);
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
