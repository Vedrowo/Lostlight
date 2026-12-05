using UnityEngine;

// Keeps the camera holder on the player's camera anchor, with two touches:
// 1. Bump smoothing: on the ground, the small automatic height corrections of the movement (stepping over
//    ledges, sticking to rough ground) are absorbed: the camera may trail the anchor by at most
//    maxBumpLag and catches up within about bumpSmoothTime. In the air (jumps, falls) and while flying it
//    follows exactly, so jumps never feel floaty.
// 2. Walk wobble: a subtle head bob, sway and roll while walking on the ground, with a little irregular
//    drift for an uneasy, horror feel. It scales with speed and fades in and out (paused while sliding).
// 3. Slide tilt: the view rolls a little while sliding.
// Horizontal position always follows the anchor exactly. Large jumps (teleports, cutscene wake-up) snap.
public class MoveCamera : MonoBehaviour, IEpisodeReset
{
    public Transform cameraPosition;

    [Header("Bump smoothing (ground only)")]
    [Tooltip("Seconds the camera height takes to settle after a bump. 0 = no smoothing.")]
    public float bumpSmoothTime = 0.06f;
    [Tooltip("The most the camera may trail the anchor's height on the ground (metres).")]
    public float maxBumpLag = 0.12f;
    [Tooltip("If the anchor moves further than this in one frame (metres), the camera snaps to it.")]
    public float snapDistance = 2f;

    [Header("Walk wobble")]
    public bool walkWobble = true;
    [Tooltip("Head bob height per step (metres).")]
    public float bobHeight = 0.035f;
    [Tooltip("Side-to-side sway per stride (metres).")]
    public float swayWidth = 0.02f;
    [Tooltip("Side-to-side roll per stride (degrees).")]
    public float rollDegrees = 0.7f;
    [Tooltip("Extra slow, irregular roll (degrees) for an uneasy feel.")]
    public float unevenRoll = 0.35f;
    [Tooltip("Distance covered by one left-right stride (metres); smaller = faster wobble.")]
    public float strideLength = 2.4f;
    [Tooltip("Walking speed (m/s) at which the wobble is at full strength; sprinting goes slightly beyond.")]
    public float fullWobbleSpeed = 8f;
    [Tooltip("How quickly the wobble fades in and out (per second).")]
    public float wobbleFade = 6f;

    [Header("Slide tilt")]
    [Tooltip("Camera roll while sliding straight ahead (degrees). Keep it small.")]
    public float slideStraightTilt = 2f;
    [Tooltip("Extra roll when sliding sideways relative to the view (degrees). The view tilts away from the drift: " +
             "drifting right tilts left.")]
    public float slideSideTilt = 8f;
    [Tooltip("How quickly the slide tilt comes in and goes out (per second).")]
    public float slideTiltSpeed = 6f;
    [Tooltip("How quickly the tilt follows changes in the sideways drift (per second).")]
    public float slideSideResponse = 5f;
    float slideTilt;
    float slideSide;

    PlayerMovement player;
    Transform cameraTransform;

    float heightOffset;      // camera height minus anchor height
    float heightVelocity;
    Vector3 lastAnchor;
    bool initialised;

    float stridePhase;
    float wobbleStrength;

    void Start()
    {
        if (cameraPosition != null) player = cameraPosition.GetComponentInParent<PlayerMovement>();
        var cam = GetComponentInChildren<Camera>();
        if (cam != null)
        {
            cameraTransform = cam.transform;
            playerCam = cam.GetComponent<PlayerCam>();
        }
    }

    PlayerCam playerCam;

    void OnEnable()
    {
        // CaptureSequence disables this script and places the camera itself; start from the anchor again.
        initialised = false;
    }

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.PlayerParts;
    EpisodeSnapshot episodeStart;
    Vector3 startPosition;
    Quaternion startRotation;

    public void CaptureEpisodeStart()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;
        // Last, so the start values above are part of the snapshot.
        episodeStart = EpisodeSnapshot.Take(this, nameof(episodeStart));
    }

    public void ResetForEpisode(EpisodeInfo episode)
    {
        enabled = true;   // capture and death switch it off
        episodeStart.Restore(this);
        transform.SetPositionAndRotation(startPosition, startRotation);
    }

    void LateUpdate()
    {
        if (cameraPosition == null) return;
        Vector3 anchor = cameraPosition.position;
        float dt = Time.deltaTime;
        bool onGround = player != null && player.IsGrounded;

        if (!initialised || (anchor - lastAnchor).sqrMagnitude > snapDistance * snapDistance)
        {
            heightOffset = 0f;
            heightVelocity = 0f;
            initialised = true;
        }
        else if (onGround && bumpSmoothTime > 0f)
        {
            // Absorb this frame's height change into the offset, then let the offset settle back to zero.
            heightOffset -= anchor.y - lastAnchor.y;
            heightOffset = Mathf.SmoothDamp(heightOffset, 0f, ref heightVelocity, bumpSmoothTime);
            heightOffset = Mathf.Clamp(heightOffset, -maxBumpLag, maxBumpLag);
        }
        else
        {
            // Jumping, falling, flying: follow exactly (any leftover offset is gone within a few frames).
            heightOffset = Mathf.MoveTowards(heightOffset, 0f, 4f * dt);
            heightVelocity = 0f;
        }
        lastAnchor = anchor;

        Vector3 position = anchor + Vector3.up * heightOffset;
        float roll = 0f;

        if (walkWobble && player != null)
        {
            Vector3 v = player.CurrentVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            bool sliding = player.IsSliding;
            float wanted = onGround && !sliding && speed > 0.2f ? Mathf.Clamp(speed / Mathf.Max(0.1f, fullWobbleSpeed), 0f, 1.3f) : 0f;
            wobbleStrength = Mathf.MoveTowards(wobbleStrength, wanted, wobbleFade * dt);

            if (wobbleStrength > 0.0001f)
            {
                if (onGround) stridePhase += speed * dt / Mathf.Max(0.1f, strideLength) * Mathf.PI * 2f;
                float s = wobbleStrength;
                float bob = (1f - Mathf.Cos(stridePhase * 2f)) * 0.5f * bobHeight; // dips on each step
                float sway = Mathf.Sin(stridePhase) * swayWidth;
                float drift = (Mathf.PerlinNoise(EpisodeClock.Now * 0.35f, 0.5f) - 0.5f) * 2f * unevenRoll;
                roll = (Mathf.Sin(stridePhase) * rollDegrees + drift) * s;

                Vector3 right = cameraTransform != null ? cameraTransform.right : transform.right;
                right.y = 0f;
                position += Vector3.down * (bob * s) + right.normalized * (sway * s);
            }
        }

        if (player != null)
        {
            // Tilt while sliding, away from the sideways drift (positive roll tilts the view to the left).
            slideTilt = Mathf.MoveTowards(slideTilt, player.IsSliding ? 1f : 0f, slideTiltSpeed * dt);
            if (player.IsSliding)
            {
                Vector3 vel = player.CurrentVelocity;
                vel.y = 0f;
                Vector3 camRight = cameraTransform != null ? cameraTransform.right : transform.right;
                camRight.y = 0f;
                float drift = vel.sqrMagnitude > 0.01f && camRight.sqrMagnitude > 0.0001f
                    ? Mathf.Clamp(Vector3.Dot(vel.normalized, camRight.normalized), -1f, 1f) : 0f;
                slideSide = Mathf.MoveTowards(slideSide, drift, slideSideResponse * dt);
            }
            roll += (slideStraightTilt + slideSideTilt * slideSide) * Mathf.SmoothStep(0f, 1f, slideTilt);
        }

        transform.position = position;

        // PlayerCam sets the camera's rotation from scratch every Update, so this roll never accumulates.
        // When PlayerCam is disabled (journal open, cutscenes) nothing resets it, so no roll is added then.
        if (cameraTransform != null && playerCam != null && playerCam.enabled && Mathf.Abs(roll) > 0.0001f)
            cameraTransform.rotation *= Quaternion.Euler(0f, 0f, roll);
    }
}
