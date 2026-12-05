using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

public class PlayerMovement : MonoBehaviour, IEpisodeReset
{
    [Header("Movement")]
    public float moveSpeed;
    public float jumpForce;
    public float jumpCooldown;
    [Tooltip("Share of ground acceleration available for steering in the air (0..1).")]
    public float airMultiplier;
    public float sprintMultiplier;
    bool readyToJump = true;

    // Velocity-based ground movement (2026-11-17, replaces force + ground drag + stop damping).
    [Header("Ground movement")]
    [Tooltip("How fast the player reaches the wanted speed on the ground (m/s per second).")]
    public float acceleration = 50f;
    [Tooltip("How fast the player stops on the ground when there is no movement input (m/s per second).")]
    public float deceleration = 60f;
    [Tooltip("Speed lost walking uphill: 0 = none, 0.4 = 40 % slower on a 90 degree climb (about 20 % at 30 degrees).")]
    [Range(0f, 1f)] public float uphillSlowdown = 0.4f;
    [Tooltip("Speed (m/s) pressing the player into the ground while moving, so it follows bumps and down slopes.")]
    public float groundSnapSpeed = 1.5f;
    [Tooltip("Seconds after a jump during which the ground rules do not apply, so the jump is not cancelled.")]
    public float jumpGroundIgnoreTime = 0.2f;
    float lastJumpTime = -10f;

    // Responsiveness and rough ground (2026-11-19).
    [Header("Responsiveness and rough ground")]
    [Tooltip("How fast sideways speed is removed when changing direction on the ground (m/s per second). " +
             "Higher = sharper turns; this is what stops running from feeling heavy.")]
    public float turnGrip = 120f;
    [Tooltip("Seconds the player keeps ground control after losing contact (small gaps, bumps, terrain seams).")]
    public float groundGraceTime = 0.15f;
    [Tooltip("Ledges up to this height (metres) are stepped over automatically.")]
    public float stepHeight = 0.45f;
    [Tooltip("Upward speed (m/s) while stepping over a ledge.")]
    public float stepUpSpeed = 4f;
    [Tooltip("How quickly the ground direction follows the terrain; lower = smoother on rough ground.")]
    public float groundNormalSmoothing = 12f;
    [Tooltip("Give the body a frictionless physics material at start (only if it has none), so it slides along " +
             "seams and walls instead of catching on them.")]
    public bool frictionlessBody = true;
    float lastGroundedTime = -10f;
    float bodyRadius = 0.5f;

    // Slide (2026-11-19, owner request): press Crouch while moving fast on the ground.
    [Header("Slide")]
    public bool slideEnabled = true;
    [Tooltip("Ground speed (m/s) needed when Crouch is pressed to start a slide (walk 8, sprint 16 with the scene values).")]
    public float slideStartSpeed = 10f;
    [Tooltip("The slide ends below this speed (m/s); with Crouch still held the player is then just crouching.")]
    public float slideEndSpeed = 3f;
    [Tooltip("On a downhill slope at least this steep (degrees), a slide starts at any walking speed when moving downhill.")]
    public float slopeSlideMinAngle = 12f;
    [Tooltip("Least ground speed (m/s) for a slope-start slide, so standing still and pressing Crouch only crouches.")]
    public float slopeSlideMinSpeed = 2f;
    [Tooltip("Speed (m/s) added when a slide starts.")]
    public float slideStartBoost = 2f;
    [Tooltip("The start boost is only given if the previous slide ended at least this long ago (seconds), " +
             "so chaining slide-jumps cannot stack it.")]
    public float slideBoostCooldown = 1.5f;
    [Tooltip("Stamina cost of jumping out of a slide, as a share of maxStamina (0.1 = 10 %). " +
             "Without enough stamina the slide cannot be jumped out of.")]
    [Range(0f, 1f)] public float slideJumpStaminaCost = 0.1f;
    [Tooltip("Forward speed (m/s) added when jumping out of a slide, up to slideMaxSpeed. Chained slide-jumps build " +
             "speed this way; the stamina cost limits how long the chain can go.")]
    public float slideJumpBoost = 2.5f;
    [Tooltip("Share of slideJumpBoost given on flat ground (0..1).")]
    [Range(0f, 1f)] public float slideJumpFlatShare = 0.35f;
    [Tooltip("Sliding downhill at least this steeply (degrees) gives the full slideJumpBoost.")]
    public float slideJumpFullBoostAngle = 15f;
    [Tooltip("Sliding uphill at least this steeply (degrees) gives no slideJumpBoost; the jump only keeps the speed.")]
    public float slideJumpNoBoostUphillAngle = 5f;
    [Tooltip("Up to this speed (m/s) the slide-jump boost is full (sprint speed is 16 with the scene values).")]
    public float slideJumpBoostFadeStart = 16f;
    [Tooltip("At this speed (m/s) and above, a slide-jump gives no boost.")]
    public float slideJumpBoostFadeEnd = 24f;
    [Tooltip("A slide must have lasted this long (seconds) before it can be jumped out of.")]
    public float slideJumpMinTime = 0.3f;

    [Header("Speed noise (PROPOSED values)")]
    [Tooltip("Landing and slide noise grow above this horizontal speed (m/s).")]
    public float loudSpeedStart = 16f;
    [Tooltip("Extra landing noise radius (m) per m/s above loudSpeedStart.")]
    public float landingNoisePerSpeed = 1.5f;
    [Tooltip("Largest landing noise radius (m).")]
    public float landingNoiseMax = 48f;
    [Tooltip("Extra slide noise radius (m) per m/s above slideNoiseSpeedStart.")]
    public float slideNoisePerSpeed = 1f;
    [Tooltip("Slide noise grows above this speed (m/s).")]
    public float slideNoiseSpeedStart = 8f;
    [Tooltip("Largest slide noise radius (m).")]
    public float slideNoiseMax = 36f;
    [Tooltip("Speed lost per second while sliding on flat ground (m/s per second).")]
    public float slideFriction = 5f;
    [Tooltip("Share of gravity that speeds the slide up downhill (and slows it uphill). 1 = full gravity along the slope.")]
    public float slideGravity = 2f;
    [Tooltip("Top slide speed (m/s); may be faster than sprinting.")]
    public float slideMaxSpeed = 40f;
    [Tooltip("How fast the slide direction turns towards the movement input (degrees per second).")]
    public float slideSteering = 60f;
    [Tooltip("On the ground, how fast speed above the current target bleeds off while still moving (m/s per second), " +
             "for example after releasing Sprint or after a slide. Gives time to start a slide without holding Sprint.")]
    public float overspeedDeceleration = 12f;
    [Tooltip("Audible radius (m) of the slide scraping sound, emitted every slideNoiseInterval seconds (PROPOSED value).")]
    public float slideNoise = 18f;
    public float slideNoiseInterval = 0.4f;

    bool isSliding;
    bool lastCrouchHeld;
    bool wasSupported;
    float slideNoiseTimer;
    float lastSlideEndTime = -10f;
    float slideStartTime = -10f;

    public bool IsSliding => isSliding;

    // Key bindings moved to KeyboardMouseInputSource (roadmap stage 3); this script reads PlayerInputRouter.
    PlayerInputRouter input;

    [Header("Ground check")]
    [Tooltip("Only used when the player has no capsule collider; otherwise the feet are found from the capsule.")]
    public float playerHeight;

    // Body fit (2026-11-19, owner request): the camera sits well above the body's original top, so it clipped
    // through low ceilings. The capsule's top is kept headClearance above the camera; the feet stay where they are.
    [Header("Body fit")]
    [Tooltip("Stretch the body capsule so its top is always above the camera (standing and crouching).")]
    public bool fitBodyToCamera = true;
    [Tooltip("How far above the camera the body's top is (metres). At least the camera's near clip plane (0.3).")]
    public float headClearance = 0.35f;

    CapsuleCollider capsule;
    Transform eyeAnchor;
    float footDepth = -1f;     // from transform.position down to the bottom of the capsule
    bool standBlocked;          // a ceiling is too low to stand up: stay crouched

    float FootDepth => footDepth > 0f ? footDepth : playerHeight * 0.5f;

    // The bottom of the body, for hiding spots and other checks at the feet.
    public Vector3 FeetPosition => transform.position + Vector3.down * FootDepth;

    // Where other characters' sight looks at the body (D33): the camera, which is the highest point that
    // counts (the capsule's headClearance above it never gives the player away), and the torso, both on the
    // body's axis. Crouching lowers both, since the camera drops. Being out of view from the camera's spot
    // therefore means being hidden.
    public Vector3 SightEyePoint => cameraTransform != null ? cameraTransform.position : transform.position + Vector3.up * 0.7f;
    public Vector3 SightTorsoPoint
    {
        get
        {
            Vector3 eye = SightEyePoint;
            return new Vector3(eye.x, Mathf.Lerp(FeetPosition.y, eye.y, 0.55f), eye.z);
        }
    }
    public LayerMask whatIsGround;
    bool grounded;

    [Header("Slope Handling")]
    [Tooltip("Steepest slope (degrees) the player can walk on. Steeper ground is slid down, with gravity.")]
    public float maxSlopeAngle = 50f;

    [Header("Stamina")]
    [Tooltip("Maximum stamina available to the player.")]
    public float maxStamina = 100f;
    [Tooltip("Stamina drained per second while sprinting.")]
    public float staminaDrainRate = 18f;
    [Tooltip("Stamina regenerated per second when not sprinting.")]
    public float staminaRegenRate = 12f;
    [Tooltip("Minimum stamina required to start/keep sprinting.")]
    public float minSprintStamina = 8f;
    [Tooltip("Cooldown time (seconds) after stamina fully depletes before regeneration starts.")]
    public float staminaCooldown = 0.5f;
    public float currentStamina;

    [Header("Crouch")]
    [Tooltip("Multiplier to movement speed while crouching.")]
    public float crouchSpeedMultiplier = 0.45f;
    [Tooltip("Multiplier applied to player height/raycast when crouching (for ground check).")]
    public float crouchHeightMultiplier = 0.6f;
    [Tooltip("The camera or eye transform to lower when crouching. Assign your Camera transform here.")]
    public Transform cameraTransform;
    [Tooltip("Local Y position of the camera when standing.")]
    public float standingCameraY = 0.7f;
    [Tooltip("Local Y position of the camera when crouching.")]
    public float crouchingCameraY = 0.1f;
    [Tooltip("How fast the camera lerps between standing and crouching positions.")]
    public float crouchCameraSpeed = 10f;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip[] footstepSounds;

    [Tooltip("Base time between footsteps")]
    public float stepInterval = 0.5f;

    [Tooltip("Sprint step speed multiplier")]
    public float sprintStepMultiplier = 0.6f;

    [Tooltip("Crouch step speed multiplier")]
    public float crouchStepMultiplier = 1.5f;

    [Tooltip("Crouch noise multiplier")]
    public float crouchNoiseMultiplier = 0.6f;

    [Tooltip("Base volume")]
    [Range(0f, 1f)] public float baseVolume = 0.7f;

    [Header("Noise (D22, raised about 20 % by D29)")]
    [Tooltip("Audible radius in metres of one footstep while crouching.")]
    public float crouchStepNoise = 6f;
    [Tooltip("Audible radius in metres of one footstep while walking.")]
    public float walkStepNoise = 18f;
    [Tooltip("Audible radius in metres of one footstep while sprinting.")]
    public float sprintStepNoise = 42f;
    [Tooltip("Multiplier on the walking and sprinting footstep radii (not crouching). D35, PROPOSED value.")]
    public float footstepNoiseMultiplier = 1.5f;
    [Tooltip("Audible radius in metres of landing after a jump or fall.")]
    public float landingNoise = 24f;
    [Tooltip("Seconds in the air before touching down counts as a landing.")]
    public float minAirTimeForLanding = 0.25f;

    bool wasGrounded = true;
    float airTime;

    [Header("Debug flight (Editor and development builds only)")]
    [Tooltip("Double-tap Jump to fly: Jump rises, Crouch descends, Sprint flies faster. Collisions still apply. " +
             "For testing the map; not available in normal builds.")]
    public bool allowDebugFlight = true;
    public float flySpeed = 10f;
    public float flySprintMultiplier = 3f;
    [Tooltip("Maximum seconds between the two Jump presses of a double-tap.")]
    public float flyDoubleTapWindow = 0.3f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    static readonly bool debugFlightAvailable = true;
#else
    static readonly bool debugFlightAvailable = false;
#endif

    bool isFlying;
    bool lastJumpHeld;
    float lastJumpPressTime = -10f;
    float flyVertical;

    public bool IsFlying => isFlying;

    // On walkable ground right now (not flying). Used by the camera for bump smoothing and the walk wobble.
    public bool IsGrounded => grounded && !isFlying;

    [Header("UI")]
    public UnityEngine.UI.Slider staminaBar;

    float stepTimer;

    public Transform orientation;

    float horizontalInput;
    float verticalInput;

    Vector3 moveDirection;
    Rigidbody rb;

    bool isSprinting;
    bool sprintDisabledByStamina;
    float currentMoveSpeed;

    // ground check internals
    const float GroundProbeRadius = 0.3f;
    Vector3 groundNormal = Vector3.up;
    float groundAngle;

    private float staminaDepletedTime = -999f;

    // Expose current velocity so other systems (e.g. AI) can query player motion without CharacterController
    public Vector3 CurrentVelocity => rb != null ? rb.linearVelocity : Vector3.zero;

    // Crouch state exposed for AI
    bool isCrouching;
    public bool IsCrouching => isCrouching;

    public bool IsSprinting => isSprinting;

    // Last logged stance, so stance changes are logged once per change.
    bool loggedCrouch;
    bool loggedSprint;

    // Exposed noise level for AI hearing (simple approximation)
    public float NoiseLevel => rb != null ? rb.linearVelocity.magnitude * (isCrouching ? crouchNoiseMultiplier : 1f) : 0f;

    void Awake()
    {
        input = GetComponent<PlayerInputRouter>();
        if (input == null)
            input = gameObject.AddComponent<PlayerInputRouter>();

        // One interaction system for the player (stage 4); added here so scenes need no change.
        if (GetComponent<PlayerInteractor>() == null)
            gameObject.AddComponent<PlayerInteractor>();

        // Hiding in bushes (stage 4e), added the same way.
        if (GetComponent<PlayerHiding>() == null)
            gameObject.AddComponent<PlayerHiding>();
    }

    // The input router of this player (human or Player AI). Use its SetSource to change who plays.
    public PlayerInputRouter InputRouter => input;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;
        rb.linearDamping = 0f; // movement sets velocity directly; drag would fight it

        var body = GetComponentInChildren<CapsuleCollider>();
        if (body != null)
        {
            bodyRadius = body.radius * Mathf.Max(Mathf.Abs(body.transform.lossyScale.x), Mathf.Abs(body.transform.lossyScale.z));
            if (frictionlessBody && body.sharedMaterial == null)
            {
                frictionlessMaterial = new PhysicsMaterial("PlayerFrictionless")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
                body.sharedMaterial = frictionlessMaterial;
                bodyCollider = body;
            }

            // Where the feet are, from the real capsule (its scale included), so the ground check matches the body.
            capsule = body;
            float scaleY = Mathf.Abs(body.transform.lossyScale.y);
            float centreOffset = body.transform.TransformPoint(body.center).y - transform.position.y;
            footDepth = body.height * 0.5f * scaleY - centreOffset;
        }

        // The camera anchor (MoveCamera.cameraPosition), for fitting the body to the eye height.
        if (cameraTransform != null)
        {
            var follow = cameraTransform.GetComponentInParent<MoveCamera>();
            if (follow != null) eyeAnchor = follow.cameraPosition;
        }
        currentMoveSpeed = moveSpeed;
        currentStamina = maxStamina;
        if (staminaBar != null)
        {
            staminaBar.maxValue = maxStamina;
            staminaBar.value = currentStamina;
        }
    }

    // Game states in which the player controls the character. StalkerExorcised (stage 4f): after the
    // ritual the player walks to the truck.
    public static bool IsMovementState(GameState state) =>
        state == GameState.Exploration || state == GameState.EscapeSequence ||
        state == GameState.Chased || state == GameState.StalkerExorcised;

    void Update()
    {
        // Prevent player input and player-driven movement when the game is not in a playable movement state
        if (GameManager.Instance != null && !IsMovementState(GameManager.Instance.currentState))
        {
            horizontalInput = 0f;
            verticalInput = 0f;
            isSprinting = false;
            return;
            
        }

        CheckGround();
        HandleLandingNoise();

        MyInput();
        SpeedControl();
        FitBodyToCamera();
        HandleCrouchCamera();

        HandleStamina();
        HandleFootsteps();
        LogStanceChanges();
    }

    private void LogStanceChanges()
    {
        if (isCrouching == loggedCrouch && isSprinting == loggedSprint) return;
        loggedCrouch = isCrouching;
        loggedSprint = isSprinting;
        RunLog.Event("player.stance")
            .Bool("crouch", isCrouching)
            .Bool("sprint", isSprinting)
            .Num("stamina", currentStamina)
            .Vec("p_pos", transform.position)
            .Send();
    }

    private void FixedUpdate()
    {
        if (GameManager.Instance != null && !IsMovementState(GameManager.Instance.currentState))
        {
            if (rb != null && !isFlying) rb.useGravity = true;
            return;
        }

        if (isFlying)
        {
            FlyMove();
            return;
        }

        CheckGround();
        MovePlayer();
    }

    // ---------- Debug flight ----------

    // A second Jump press within flyDoubleTapWindow toggles flight (Editor and development builds only).
    private void HandleFlightToggle(PlayerInputFrame frame)
    {
        bool pressed = frame.Jump && !lastJumpHeld;
        lastJumpHeld = frame.Jump;
        if (!pressed || !debugFlightAvailable || !allowDebugFlight) return;

        if (Time.unscaledTime - lastJumpPressTime <= flyDoubleTapWindow)
        {
            SetFlying(!isFlying);
            lastJumpPressTime = -10f;
        }
        else
        {
            lastJumpPressTime = Time.unscaledTime;
        }
    }

    private void SetFlying(bool on)
    {
        if (isFlying == on || rb == null) return;
        isFlying = on;
        rb.useGravity = !on;
        if (on)
        {
            Vector3 v = rb.linearVelocity;
            rb.linearVelocity = new Vector3(v.x, 0f, v.z);
        }
        RunLog.Event("debug.fly").Bool("on", on).Vec("p_pos", transform.position).Send();
        Debug.Log(on ? "[PlayerMovement] Debug flight ON" : "[PlayerMovement] Debug flight OFF");
    }

    // The body stays a normal (non-kinematic) rigidbody, so every collider still blocks it.
    private void FlyMove()
    {
        Vector3 dir = orientation.forward * verticalInput + orientation.right * horizontalInput;
        if (dir.sqrMagnitude > 1f) dir.Normalize();
        rb.linearVelocity = dir * currentMoveSpeed + Vector3.up * (flyVertical * currentMoveSpeed);
    }

    void OnDisable()
    {
        // Journal, cutscenes and death disable this script; never leave the body without gravity.
        SetFlying(false);
        isSliding = false;
        if (rb != null)
        {
            rb.useGravity = true;
            // Nothing keeps the body planted while this script is off (journal, cutscenes, death), and the body
            // is frictionless, so on the ground stop it and give it grip; otherwise it drifts down any slope.
            // In the air it keeps falling normally.
            if (grounded)
                rb.linearVelocity = new Vector3(0f, Mathf.Min(0f, rb.linearVelocity.y), 0f);
        }
        if (bodyCollider != null && bodyCollider.sharedMaterial == frictionlessMaterial)
        {
            if (gripMaterial == null)
                gripMaterial = new PhysicsMaterial("PlayerGrip")
                {
                    dynamicFriction = 1f,
                    staticFriction = 1f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Maximum,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            bodyCollider.sharedMaterial = gripMaterial;
        }
    }

    void OnEnable()
    {
        // Back to the frictionless body the movement needs.
        if (bodyCollider != null && gripMaterial != null && bodyCollider.sharedMaterial == gripMaterial)
            bodyCollider.sharedMaterial = frictionlessMaterial;
    }

    CapsuleCollider bodyCollider;          // only set when this script gave it the frictionless material
    PhysicsMaterial frictionlessMaterial;
    PhysicsMaterial gripMaterial;           // used while this script is disabled

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.Player;

    EpisodeSnapshot episodeStart;
    Vector3 startPosition;
    Quaternion startRotation;
    RigidbodyConstraints startConstraints;
    bool startUseGravity;
    bool startKinematic;
    float startCapsuleHeight;
    Vector3 startCapsuleCentre;
    Vector3 startCameraLocalPosition;

    public void CaptureEpisodeStart()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;
        if (rb != null)
        {
            startConstraints = rb.constraints;
            startUseGravity = rb.useGravity;
            startKinematic = rb.isKinematic;
        }
        if (capsule != null) { startCapsuleHeight = capsule.height; startCapsuleCentre = capsule.center; }
        if (cameraTransform != null) startCameraLocalPosition = cameraTransform.localPosition;
        // Last, so the start values above are part of the snapshot.
        episodeStart = EpisodeSnapshot.Take(this, nameof(episodeStart), nameof(gripMaterial));
    }

    // Back where the scene put the player, standing still, with full stamina and the movement switched on.
    public void ResetForEpisode(EpisodeInfo episode)
    {
        StopAllCoroutines();
        enabled = true;   // OnEnable gives the body its frictionless material back (death and cutscenes disable it)
        episodeStart.Restore(this);

        // The episode's start (stage 5c, EpisodeStarts), or where the scene placed the player. The facing is the camera's (PlayerCam).
        Vector3 position = EpisodeStarts.Player.IsSet ? EpisodeStarts.Player.Position : startPosition;
        transform.SetPositionAndRotation(position, startRotation);
        if (rb != null)
        {
            rb.isKinematic = startKinematic;
            rb.constraints = startConstraints;
            rb.useGravity = startUseGravity;
            rb.position = position;
            rb.rotation = startRotation;
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }
        if (capsule != null) { capsule.height = startCapsuleHeight; capsule.center = startCapsuleCentre; }
        if (cameraTransform != null) cameraTransform.localPosition = startCameraLocalPosition;
        if (staminaBar != null) staminaBar.value = currentStamina;

    }

    private void MyInput()
    {
        PlayerInputFrame frame = input.Current;

        horizontalInput = frame.Move.x;
        verticalInput = frame.Move.y;

        HandleFlightToggle(frame);
        if (isFlying)
        {
            // Debug flight: no crouch, no stamina use; Jump rises, Crouch descends, Sprint is faster.
            isCrouching = false;
            isSprinting = false;
            flyVertical = (frame.Jump ? 1f : 0f) - (frame.Crouch ? 1f : 0f);
            currentMoveSpeed = flySpeed * (frame.Sprint ? flySprintMultiplier : 1f);
            return;
        }

        // Hold to crouch, only on the ground (no crouching in the air) — cannot sprint while crouching
        bool supported = IsSupported;
        bool landed = supported && !wasSupported;
        wasSupported = supported;
        // Under a ceiling too low to stand up in, the player stays crouched even without Crouch held.
        bool wantsCrouch = frame.Crouch && supported;
        standBlocked = !wantsCrouch && !HasRoomToStand();
        isCrouching = wantsCrouch || standBlocked;

        // Slide, only on the ground: pressing Crouch (or landing with Crouch held) while moving fast enough,
        // or while walking downhill on a slope of at least slopeSlideMinAngle. Ends when Crouch is released.
        bool crouchPressed = frame.Crouch && !lastCrouchHeld;
        lastCrouchHeld = frame.Crouch;
        if (!isSliding && slideEnabled && frame.Crouch && (crouchPressed || landed) && supported && rb != null
            && groundAngle <= maxSlopeAngle && CanStartSlide())
        {
            StartSlide();
        }
        else if (isSliding && !frame.Crouch)
        {
            EndSlide("released");
        }

        // Sprinting requires: key held, forward input, not crouching, stamina available
        bool wantsToSprint = frame.Sprint && verticalInput > 0f && !isCrouching;
        isSprinting = wantsToSprint && !sprintDisabledByStamina && currentStamina > minSprintStamina;

        // Determine effective move speed
        if (isCrouching)
        {
            // Crouching: reduced speed, no sprint
            currentMoveSpeed = moveSpeed * crouchSpeedMultiplier;
        }
        else if (isSprinting)
        {
            currentMoveSpeed = moveSpeed * sprintMultiplier;
        }
        else
        {
            currentMoveSpeed = moveSpeed;
        }

        // Jumping disabled while crouching
        // A slide-jump costs stamina (share of the maximum); without enough stamina it is not possible.
        float slideJumpCost = slideJumpStaminaCost * maxStamina;
        // A slide must also have lasted slideJumpMinTime, so every landing in a chain slides a moment first.
        bool canJump = !isCrouching
            || (isSliding && currentStamina >= slideJumpCost && EpisodeClock.Now - slideStartTime >= slideJumpMinTime);
        if (frame.Jump && readyToJump && IsSupported && canJump)
        {
            if (isSliding)
            {
                currentStamina = Mathf.Max(0f, currentStamina - slideJumpCost);
                float boost = slideJumpBoost * SlideJumpBoostFactor();
                EndSlide("jump"); // slide-jump keeps the momentum

                // ...and pushes a little further forward along the slide (see SlideJumpBoostFactor).
                Vector3 sv = rb.linearVelocity;
                Vector3 flat = new Vector3(sv.x, 0f, sv.z);
                if (boost > 0f && flat.sqrMagnitude > 0.0001f && flat.magnitude < slideMaxSpeed)
                {
                    flat = flat.normalized * Mathf.Min(flat.magnitude + boost, slideMaxSpeed);
                    rb.linearVelocity = new Vector3(flat.x, sv.y, flat.z);
                }
            }
            readyToJump = false;
            Jump();
            Invoke(nameof(ResetJump), jumpCooldown);
        }
    }

    // Height of the body's top above transform.position for a camera at the given local height.
    float BodyTopFor(float cameraLocalY)
    {
        return (eyeAnchor.position.y - transform.position.y) + cameraLocalY + headClearance;
    }

    float CurrentBodyTop()
    {
        float scaleY = Mathf.Abs(capsule.transform.lossyScale.y);
        return capsule.transform.TransformPoint(capsule.center).y - transform.position.y + capsule.height * 0.5f * scaleY;
    }

    bool BodyFitActive => fitBodyToCamera && capsule != null && eyeAnchor != null && cameraTransform != null;

    // True if nothing solid is between the body's current top and its standing top.
    private bool HasRoomToStand()
    {
        if (!BodyFitActive) return true;
        float current = CurrentBodyTop();
        float standing = BodyTopFor(standingCameraY);
        if (current >= standing - 0.01f) return true;

        float r = bodyRadius * 0.95f;
        Vector3 origin = transform.position + Vector3.up * (current - r);
        var hits = Physics.SphereCastAll(origin, r, Vector3.up, standing - current + 0.02f,
                                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
            if (h.collider.attachedRigidbody != rb) return false;
        return true;
    }

    // Keeps the capsule's top headClearance above the camera, feet fixed. Crouching shrinks it as the camera
    // lowers; standing up grows it at once (MyInput has already checked there is room).
    private void FitBodyToCamera()
    {
        if (!BodyFitActive || isFlying) return;

        float targetY = isCrouching ? crouchingCameraY : standingCameraY;
        float camY = Mathf.Max(cameraTransform.localPosition.y, targetY);
        float top = BodyTopFor(camY);
        float scaleY = Mathf.Max(0.0001f, Mathf.Abs(capsule.transform.lossyScale.y));
        float worldHeight = Mathf.Max(top + footDepth, bodyRadius * 2f + 0.01f);

        float localHeight = worldHeight / scaleY;
        Vector3 centreWorld = transform.position + Vector3.up * (worldHeight * 0.5f - footDepth);
        Vector3 centre = capsule.center;
        centre.y = capsule.transform.InverseTransformPoint(centreWorld).y;

        if (Mathf.Abs(capsule.height - localHeight) > 0.001f || Mathf.Abs(capsule.center.y - centre.y) > 0.001f)
        {
            capsule.height = localHeight;
            capsule.center = centre;
        }
    }

    private void HandleCrouchCamera()
    {
        if (cameraTransform == null) return;

        float targetY = isCrouching ? crouchingCameraY : standingCameraY;
        Vector3 localPos = cameraTransform.localPosition;
        localPos.y = Mathf.Lerp(localPos.y, targetY, Time.deltaTime * crouchCameraSpeed);
        cameraTransform.localPosition = localPos;
    }

    // Ground state from a short sphere cast below the capsule (steadier than one ray on edges and bumps).
    // Ground state from a short sphere cast plus a centre ray. On rough ground (terrain seams, small ledges)
    // the sphere can touch an edge and report a steep normal; the flatter of the two normals is used, and the
    // normal is smoothed over time so the ground direction does not jitter.
    private void CheckGround()
    {
        float half = FootDepth;
        bool sphere = Physics.SphereCast(transform.position, GroundProbeRadius, Vector3.down, out RaycastHit sphereHit,
                                         half - GroundProbeRadius + 0.25f, whatIsGround, QueryTriggerInteraction.Ignore);
        bool ray = Physics.Raycast(transform.position, Vector3.down, out RaycastHit rayHit, half + 0.5f,
                                   whatIsGround, QueryTriggerInteraction.Ignore);

        grounded = sphere || (ray && rayHit.distance <= half + 0.25f);
        if (!grounded) return; // keep the last ground direction for the grace period

        Vector3 n;
        if (sphere && ray)
            n = Vector3.Angle(Vector3.up, rayHit.normal) <= Vector3.Angle(Vector3.up, sphereHit.normal) ? rayHit.normal : sphereHit.normal;
        else
            n = sphere ? sphereHit.normal : rayHit.normal;

        float t = 1f - Mathf.Exp(-groundNormalSmoothing * Time.deltaTime);
        groundNormal = Vector3.Slerp(groundNormal, n, t).normalized;
        groundAngle = Vector3.Angle(Vector3.up, groundNormal);
        lastGroundedTime = EpisodeClock.Now;
    }

    // On the ground, or left it less than groundGraceTime ago (and did not jump).
    bool IsSupported => grounded || (EpisodeClock.Now - lastGroundedTime < groundGraceTime && EpisodeClock.Now - lastJumpTime >= jumpGroundIgnoreTime);

    // A ledge lower than stepHeight directly ahead with free space above it.
    private bool StepAhead(Vector3 flatDir)
    {
        if (stepHeight <= 0f || flatDir.sqrMagnitude < 0.0001f) return false;
        Vector3 foot = transform.position + Vector3.down * FootDepth;
        float reach = bodyRadius + 0.2f;

        // Something at ankle height that is not a walkable slope...
        if (!Physics.Raycast(foot + Vector3.up * 0.05f, flatDir, out RaycastHit low, reach, whatIsGround, QueryTriggerInteraction.Ignore))
            return false;
        if (Vector3.Angle(Vector3.up, low.normal) <= maxSlopeAngle) return false;

        // ...but nothing just above the step height...
        Vector3 high = foot + Vector3.up * (stepHeight + 0.05f);
        if (Physics.Raycast(high, flatDir, reach, whatIsGround, QueryTriggerInteraction.Ignore))
            return false;

        // ...and a top surface to stand on.
        return Physics.Raycast(high + flatDir * reach, Vector3.down, out RaycastHit top, stepHeight + 0.05f,
                               whatIsGround, QueryTriggerInteraction.Ignore)
               && top.point.y - foot.y > 0.02f;
    }

    // Velocity-based movement. On walkable ground gravity is off and the velocity is steered along the
    // ground surface towards the wanted speed, so slopes cannot push the player sideways and standing still
    // on a slope does not slide. In the air, or on ground steeper than maxSlopeAngle, gravity applies and
    // horizontal steering is limited by airMultiplier.
    private void MovePlayer()
    {
        moveDirection = orientation.forward * verticalInput + orientation.right * horizontalInput;
        Vector3 wish = moveDirection.sqrMagnitude > 1f ? moveDirection.normalized : moveDirection;
        float dt = Time.fixedDeltaTime;

        bool justJumped = EpisodeClock.Now - lastJumpTime < jumpGroundIgnoreTime;
        bool walkable = IsSupported && !justJumped && groundAngle <= maxSlopeAngle;

        if (walkable && isSliding)
        {
            rb.useGravity = false;
            SlideMove(wish, dt);
            return;
        }
        if (isSliding && !IsSupported)
            EndSlide("airborne"); // momentum carries on in the air

        if (walkable)
        {
            rb.useGravity = false;

            Vector3 target = Vector3.zero;
            if (wish.sqrMagnitude > 0.0001f)
            {
                Vector3 along = Vector3.ProjectOnPlane(wish, groundNormal).normalized;
                float uphill = Mathf.Max(0f, along.y); // sine of the climb angle
                target = along * (wish.magnitude * currentMoveSpeed * (1f - uphillSlowdown * uphill));
            }

            Vector3 current = Vector3.ProjectOnPlane(rb.linearVelocity, groundNormal);
            Vector3 next;
            if (target.sqrMagnitude > 0f)
            {
                // Split the current velocity into "along the wanted direction" and "sideways". Sideways speed is
                // removed quickly (turnGrip), so turns are sharp; speed along the direction ramps with
                // acceleration, and moving the wrong way brakes as hard as a turn.
                Vector3 dir = target.normalized;
                float alongSpeed = Vector3.Dot(current, dir);
                Vector3 side = Vector3.MoveTowards(current - dir * alongSpeed, Vector3.zero, turnGrip * dt);
                float rate;
                if (alongSpeed < 0f) rate = turnGrip;
                else if (alongSpeed < target.magnitude) rate = acceleration;
                else rate = overspeedDeceleration; // faster than wanted (Sprint released, after a slide): ease down
                alongSpeed = Mathf.MoveTowards(alongSpeed, target.magnitude, rate * dt);
                next = dir * alongSpeed + side;
            }
            else
            {
                next = Vector3.MoveTowards(current, Vector3.zero, deceleration * dt);
            }

            Vector3 flatDir = new Vector3(wish.x, 0f, wish.z);
            if (flatDir.sqrMagnitude > 0.0001f && StepAhead(flatDir.normalized))
            {
                // Climb the ledge instead of stopping at it.
                next.y = Mathf.Max(next.y, stepUpSpeed);
            }
            else if (next.sqrMagnitude > 0.01f && grounded)
            {
                // Keep contact while moving (bumps, crests, downhill); not while standing, so the player rests still.
                next -= groundNormal * groundSnapSpeed;
            }

            rb.linearVelocity = next;
        }
        else
        {
            rb.useGravity = true;

            Vector3 v = rb.linearVelocity;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            if (wish.sqrMagnitude > 0.0001f)
            {
                // Air steering turns the momentum but never removes it: the target speed is at least the current
                // speed, so releasing Sprint (or any other speed change) only takes effect after landing.
                float keepSpeed = Mathf.Max(currentMoveSpeed, flat.magnitude);
                Vector3 targetFlat = new Vector3(wish.x, 0f, wish.z).normalized * (keepSpeed * Mathf.Min(1f, wish.magnitude));
                float speedBefore = flat.magnitude;
                if (targetFlat.magnitude < speedBefore) targetFlat = targetFlat.normalized * speedBefore;
                flat = Vector3.MoveTowards(flat, targetFlat, acceleration * airMultiplier * dt);
                // Turning through a shorter vector would dip the speed mid-turn; keep at least the speed we had.
                if (flat.magnitude < speedBefore && flat.sqrMagnitude > 0.0001f) flat = flat.normalized * speedBefore;
            }
            rb.linearVelocity = new Vector3(flat.x, v.y, flat.z);
        }
    }

    // Sliding: the speed follows the slope (gravity along the ground, minus friction), the direction turns
    // slowly towards the movement input, and the speed may exceed the sprint speed up to slideMaxSpeed.
    private void SlideMove(Vector3 wish, float dt)
    {
        Vector3 n = groundNormal;
        Vector3 v = Vector3.ProjectOnPlane(rb.linearVelocity, n);
        float speed = v.magnitude;
        Vector3 dir = speed > 0.01f ? v / speed : Vector3.ProjectOnPlane(orientation.forward, n).normalized;

        if (wish.sqrMagnitude > 0.0001f)
        {
            Vector3 wanted = Vector3.ProjectOnPlane(wish, n).normalized;
            dir = Vector3.RotateTowards(dir, wanted, slideSteering * Mathf.Deg2Rad * dt, 0f).normalized;
        }

        // Down the slope along the ground: its length is the sine of the slope angle.
        Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, n);
        float slopeAccel = Vector3.Dot(downhill, dir) * Physics.gravity.magnitude * slideGravity;

        speed = Mathf.Clamp(speed + (slopeAccel - slideFriction) * dt, 0f, slideMaxSpeed);
        rb.linearVelocity = dir * speed - n * groundSnapSpeed;

        if (speed < slideEndSpeed) EndSlide("slow");
    }

    // Share of slideJumpBoost a slide-jump gets right now (0..1), from two things multiplied:
    // - Slope along the slide direction: full when sliding at least slideJumpFullBoostAngle downhill,
    //   slideJumpFlatShare on flat ground, none when sliding slideJumpNoBoostUphillAngle or more uphill.
    // - Speed: full up to slideJumpBoostFadeStart, fading to none at slideJumpBoostFadeEnd.
    private float SlideJumpBoostFactor()
    {
        Vector3 v = Vector3.ProjectOnPlane(rb.linearVelocity, groundNormal);
        if (v.sqrMagnitude < 0.0001f) return 0f;

        // Positive downhill, negative uphill: the sine of the slope angle along the slide direction.
        float along = Vector3.Dot(Vector3.ProjectOnPlane(Vector3.down, groundNormal), v.normalized);
        float slope;
        if (along >= 0f)
            slope = Mathf.Lerp(slideJumpFlatShare, 1f, along / Mathf.Max(0.001f, Mathf.Sin(slideJumpFullBoostAngle * Mathf.Deg2Rad)));
        else
            slope = Mathf.Lerp(slideJumpFlatShare, 0f, -along / Mathf.Max(0.001f, Mathf.Sin(slideJumpNoBoostUphillAngle * Mathf.Deg2Rad)));

        float flatSpeed = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        float speed = 1f - Mathf.InverseLerp(slideJumpBoostFadeStart, Mathf.Max(slideJumpBoostFadeStart + 0.01f, slideJumpBoostFadeEnd), flatSpeed);
        return Mathf.Clamp01(slope) * speed;
    }

    // Fast enough anywhere, or walking downhill on a steep enough slope at any walking speed.
    private bool CanStartSlide()
    {
        Vector3 v = rb.linearVelocity;
        float flatSpeed = new Vector2(v.x, v.z).magnitude;
        if (flatSpeed >= slideStartSpeed) return true;
        if (groundAngle < slopeSlideMinAngle || flatSpeed < slopeSlideMinSpeed) return false;

        // The ground normal leans towards the downhill side.
        Vector3 downhill = new Vector3(groundNormal.x, 0f, groundNormal.z);
        Vector3 moving = orientation.forward * verticalInput + orientation.right * horizontalInput;
        moving.y = 0f;
        if (downhill.sqrMagnitude < 0.0001f || moving.sqrMagnitude < 0.0001f) return false;
        return Vector3.Dot(downhill.normalized, moving.normalized) >= 0.5f; // within about 60 degrees of straight down
    }

    private void StartSlide()
    {
        isSliding = true;
        slideStartTime = EpisodeClock.Now;
        isSprinting = false;
        slideNoiseTimer = 0f;
        Vector3 v = rb.linearVelocity;
        float startSpeed = new Vector2(v.x, v.z).magnitude;

        // A small push when the slide starts, along the current movement.
        Vector3 flat = new Vector3(v.x, 0f, v.z);
        if (slideStartBoost > 0f && flat.sqrMagnitude > 0.0001f && EpisodeClock.Now - lastSlideEndTime >= slideBoostCooldown)
        {
            float boosted = Mathf.Min(flat.magnitude + slideStartBoost, Mathf.Max(slideMaxSpeed, flat.magnitude));
            flat = flat.normalized * boosted;
            rb.linearVelocity = new Vector3(flat.x, v.y, flat.z);
        }
        RunLog.Event("player.slide").Bool("on", true).Num("speed", startSpeed).Vec("p_pos", transform.position).Send();
    }

    private void EndSlide(string reason)
    {
        if (!isSliding) return;
        isSliding = false;
        lastSlideEndTime = EpisodeClock.Now;
        Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
        float speed = new Vector2(v.x, v.z).magnitude;
        RunLog.Event("player.slide").Bool("on", false).Str("reason", reason).Num("speed", speed).Send();
    }

    private void SpeedControl()
    {
        // Ground and air speed are handled by MovePlayer (air keeps its momentum); this only limits debug flight.
        if (!isFlying) return;

        Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

        if (flatVel.magnitude > currentMoveSpeed)
        {
            Vector3 limitedVel = flatVel.normalized * currentMoveSpeed;
            rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
        }
    }

    private void Jump()
    {
        lastJumpTime = EpisodeClock.Now;
        lastGroundedTime = -10f; // no second jump from the grace period
        rb.useGravity = true;
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
    }

    private void ResetJump()
    {
        readyToJump = true;
    }

    private void HandleStamina()
    {
        if (isSprinting && verticalInput > 0f)
        {
            currentStamina -= staminaDrainRate * Time.deltaTime;
            if (currentStamina <= 0f)
            {
                currentStamina = 0f;
                sprintDisabledByStamina = true;
                staminaDepletedTime = EpisodeClock.Now;
                isSprinting = false;
                currentMoveSpeed = moveSpeed;
            }
        }
        else
        {
            if (sprintDisabledByStamina)
            {
                if (EpisodeClock.Now >= staminaDepletedTime + staminaCooldown)
                    sprintDisabledByStamina = false;
            }

            // No regeneration while sliding or in the air, so chaining slide-jumps cannot refill stamina.
            if (!sprintDisabledByStamina && !isSliding && IsSupported)
            {
                currentStamina += staminaRegenRate * Time.deltaTime;
                currentStamina = Mathf.Clamp(currentStamina, 0f, maxStamina);
            }
        }
        if (staminaBar != null)
        {
            staminaBar.value = Mathf.Lerp(staminaBar.value, currentStamina, Time.deltaTime * 10f);
        }
    }

    // Touching down after a jump or a fall is a noise event.
    private void HandleLandingNoise()
    {
        if (isFlying)
        {
            airTime = 0f;
            wasGrounded = grounded;
            return;
        }
        if (!grounded)
        {
            airTime += Time.deltaTime;
        }
        else
        {
            if (!wasGrounded && airTime >= minAirTimeForLanding)
            {
                // Fast landings are louder.
                Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
                float extra = Mathf.Max(0f, new Vector2(v.x, v.z).magnitude - loudSpeedStart) * landingNoisePerSpeed;
                float radius = Mathf.Min(landingNoise + extra, Mathf.Max(landingNoise, landingNoiseMax));
                NoiseSystem.Emit(transform.position, radius, NoiseSource.Player, "landing");
            }
            airTime = 0f;
        }
        wasGrounded = grounded;
    }

    private void HandleFootsteps()
    {
        if (isFlying)
        {
            stepTimer = 0f;
            return;
        }
        if (isSliding)
        {
            // A slide makes no footsteps; it scrapes.
            stepTimer = 0f;
            slideNoiseTimer -= Time.deltaTime;
            if (slideNoiseTimer <= 0f)
            {
                // Fast slides scrape louder.
                Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
                float extra = Mathf.Max(0f, new Vector2(v.x, v.z).magnitude - slideNoiseSpeedStart) * slideNoisePerSpeed;
                float radius = Mathf.Min(slideNoise + extra, Mathf.Max(slideNoise, slideNoiseMax));
                NoiseSystem.Emit(transform.position, radius, NoiseSource.Player, "slide");
                slideNoiseTimer = slideNoiseInterval;
            }
            return;
        }
        Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        bool isMoving = flatVel.magnitude > 0.1f;

        if (!grounded || !isMoving)
        {
            stepTimer = 0f;
            return;
        }

        float currentStepInterval = stepInterval;

        if (isSprinting && currentStamina > 1)
            currentStepInterval *= sprintStepMultiplier;
        else if (isCrouching)
            currentStepInterval *= crouchStepMultiplier;

        stepTimer += Time.deltaTime;

        if (stepTimer >= currentStepInterval)
        {
            float volume = baseVolume;

            if (isSprinting)
                volume *= 1.2f;
            else if (isCrouching)
                volume *= crouchNoiseMultiplier;

            // Every footstep is a noise event; the stance sets how far it carries (same rule as the step rhythm).
            if (isSprinting && currentStamina > 1)
                NoiseSystem.Emit(transform.position, sprintStepNoise * footstepNoiseMultiplier, NoiseSource.Player, "footstep_sprint");
            else if (isCrouching)
                NoiseSystem.Emit(transform.position, crouchStepNoise, NoiseSource.Player, "footstep_crouch");
            else
                NoiseSystem.Emit(transform.position, walkStepNoise * footstepNoiseMultiplier, NoiseSource.Player, "footstep_walk");

            if (footstepSounds.Length == 0) { stepTimer = 0f; return; }

            AudioClip clip = footstepSounds[Random.Range(0, footstepSounds.Length)];
            audioSource.PlayOneShot(clip, volume);

            stepTimer = 0f;
        }
    }
}