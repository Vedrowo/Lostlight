using UnityEngine;

// Moments in the Stalker's behaviour that other systems react to.
// GameManager turns these into GameState changes; the Stalker no longer writes GameState itself.
public enum StalkerSignal
{
    PlayerDetected,   // started chasing after seeing or hearing the player
    ChaseLost,        // lost the player and started searching
    SearchEnded,      // gave up searching
    StunRecovered,    // recovered from a flashlight stun
    PlayerCaught,     // first catch, before the capture sequence starts
    Exorcised         // removed by the ritual (stage 4f, D32)
}

// The Stalker component. Since roadmap stage 2 it only holds the tuning values (serialized fields,
// unchanged) and wires four layers together each frame:
//   StalkerPerception - what it senses        (Assets/Scripts/AI/Stalker/StalkerPerception.cs)
//   StalkerMemory     - what it remembers     (StalkerMemory.cs)
//   StalkerState      - modes, transitions, signals, activation and stun rules (StalkerState.cs)
//   IStalkerBrain     - what it decides to do (ScriptedStalkerBrain.cs is the original logic)
//   StalkerActions    - how it does it        (StalkerActions.cs)
// See Documentation/ENEMY_AI_DESIGN.md and CURRENT_ARCHITECTURE.md.
public class StalkerMove : MonoBehaviour
{
    // Raised synchronously, at the exact points where the Stalker used to change GameState.
    public static event System.Action<StalkerMove, StalkerSignal> SignalRaised;

    // Only StalkerState raises signals.
    internal void RaiseSignal(StalkerSignal signal) => SignalRaised?.Invoke(this, signal);

    // Read-only view of the current behaviour, for logging and debugging.
    public bool IsChasing => State.IsChasing;
    public bool IsSearching => State.IsSearching;
    public bool IsStunned => State.IsStunned;
    public bool IsAttacking => State.IsAttacking;
    public bool IsExorcised => State.IsExorcised;
    // For the debug camera: the zone its patrol is visiting, or "" when not patrolling a zone.
    public string PatrolZoneId => actions != null && actions.CurrentPatrolArea != null ? actions.CurrentPatrolArea.Id : "";
    public StalkerMode Mode => State.Mode;                      // D34
    public StalkerActionKind CurrentAction => State.CurrentAction;
    public string ModeName => State.ModeName;

    [Header("Body")]
    [Tooltip("Radius (world metres) of the solid body added at runtime when the Stalker has no collider. " +
             "Must stay well below attackStartRange minus the player's radius (0.5), or attacks can never start.")]
    public float bodyRadius = 0.6f;
    [Tooltip("Height (world metres) of that body, from the feet.")]
    public float bodyHeight = 3.5f;

    [Header("Movement")]
    [Tooltip("Unused since D36; kept for the serialized value. Replaced by patrolSpeed, searchSpeed and chaseSpeed.")]
    public float speed = 3.5f;

    [Header("Speeds (D36, PROPOSED values; the player walks 8 m/s and sprints 16 m/s)")]
    [Tooltip("Walking speed on patrol (m/s).")]
    public float patrolSpeed = 7f;
    [Tooltip("Speed while searching around the last known position (m/s).")]
    public float searchSpeed = 8f;
    [Tooltip("Running speed in a hunt (m/s). A little faster than the player's sprint, so stamina and cover decide the escape.")]
    public float chaseSpeed = 17f;
    [Tooltip("Acceleration and braking in a hunt (m/s^2), so it can turn and stop instead of overshooting.")]
    public float chaseAcceleration = 30f;
    [Tooltip("Turning speed in a hunt (degrees per second).")]
    public float chaseTurnSpeed = 720f;
    [Tooltip("Within this distance (metres) it runs straight at the player instead of leading their movement.")]
    public float closePursuitRange = 6f;
    [Tooltip("At most this much lead (seconds) when running at where the player is going.")]
    public float maxLeadTime = 0.6f;

    [Header("Detection")]
    public string targetTag = "Player";
    [Tooltip("Unused since D35: replaced by sightRange and peripheralSightRange. Kept for the serialized value.")]
    public float detectionRadius = 40f;
    public bool constantlySearchForTarget = true;

    [Header("Vision")]
    [Tooltip("Full width (degrees) of the central view cone, seen out to sightRange.")]
    public float fieldOfViewAngle = 90f;
    [Tooltip("Eye height (metres) at scale 1. Scales with the Stalker's transform (EyeHeightWorld), like its body.")]
    public float eyeHeight = 1.6f;

    // D38: size follows the Stalker's scale. Scale the Stalker object to resize it; eyes and body follow.
    public float SizeScale => Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
    public float EyeHeightWorld => eyeHeight * SizeScale;
    public LayerMask obstacleMask;

    [Header("Vision range (D35, PROPOSED values)")]
    [Tooltip("How far it sees inside the central cone (metres).")]
    public float sightRange = 100f;
    [Tooltip("Full width (degrees) of the peripheral view, centred on its facing. Only the area behind it is blind.")]
    public float peripheralViewAngle = 240f;
    [Tooltip("How far it sees in the peripheral part of the view (metres). There it only notices a moving player.")]
    public float peripheralSightRange = 60f;
    [Tooltip("In the peripheral view the player is noticed only when moving faster than this (metres per second, horizontal).")]
    public float peripheralMotionSpeed = 0.5f;

    [Header("Hearing")]
    // Since stage 4c the Stalker hears noise events only (D22): each noise carries its own audible radius.
    // (Replaced hearingRadius and loudHearingMultiplier, the old distance-only hearing.)
    [Tooltip("Multiplier on every noise's audible radius for this listener. 1 = radii as emitted.")]
    public float hearingSensitivity = 1f;

    [Header("Noise made by the Stalker (heard by the player and the Player AI)")]
    public float footstepNoise = 20f;
    public float chaseFootstepNoise = 35f;
    public float screamNoise = 100f;

    [Header("Memory")]
    public float chasePersistence = 2.5f;


    [Header("Modes (D34, PROPOSED values)")]
    [Tooltip("Neutral: a player seen closer than this (metres) is hunted at once; farther away it starts stalking.")]
    public float huntRange = 25f;
    [Tooltip("Neutral: a player heard closer than this (metres) is hunted at once.")]
    public float closeHearRange = 15f;
    [Tooltip("Passive: strikes when the player is this close (metres), not looking at it, with a clear path.")]
    public float strikeRange = 15f;
    [Tooltip("Passive: always strikes when the player comes this close (metres).")]
    public float panicRange = 4f;
    [Tooltip("Passive: strikes when the player is in the open (no cover within openGroundRadius), the flashlight is off and they are within followMaxDistance.")]
    public float openGroundRadius = 8f;
    [Tooltip("Passive: strikes after stalking this long (seconds, random between the two), if it knows where the player is.")]
    public float stalkPatienceMin = 45f;
    public float stalkPatienceMax = 75f;
    [Tooltip("Passive: gives up and patrols after this long (seconds) without seeing or hearing the player.")]
    public float stalkLoseTime = 30f;
    [Tooltip("Passive: hunts a player it sees running away faster than this (m/s; the player walks 8, sprints 16)...")]
    public float fleeSpeed = 11f;
    [Tooltip("...within this distance (metres).")]
    public float fleeStrikeDistance = 40f;
    [Tooltip("Passive: after this long (seconds) without seeing or hearing the player it tracks them: it hurries to where they were heading, then searches there.")]
    public float trackDelay = 1.5f;
    [Tooltip("Tracking speed (m/s).")]
    public float trackSpeed = 12f;
    [Tooltip("Tracking aims at where the player would be after this long (seconds) at their last seen speed, at most trackMaxLead metres ahead.")]
    public float trackLeadTime = 3f;
    public float trackMaxLead = 30f;
    [Tooltip("Active: goes back to stalking after only hearing (not seeing) the player, farther than huntRange, for this long (seconds).")]
    public float heardOnlyToPassiveTime = 5f;

    [Header("Stalking (Passive mode, D34, PROPOSED values)")]
    [Tooltip("Keeps this far from where it believes the player is (metres), behind cover.")]
    public float followMinDistance = 20f;
    public float followMaxDistance = 35f;
    [Tooltip("Prefers hops between cover no longer than this (metres).")]
    public float followMaxHop = 25f;
    [Tooltip("Walking speed while stalking (m/s).")]
    public float stalkSpeed = 7f;
    [Tooltip("Watches from cover this long (seconds, random between the two) before moving on.")]
    public float watchTimeMin = 4f;
    public float watchTimeMax = 8f;
    [Tooltip("Withdraws when the player looks at it for this long (seconds).")]
    public float lookedAtTime = 0.5f;
    [Tooltip("Withdraws to cover about this far from the player (metres), at this speed (m/s).")]
    public float withdrawDistance = 45f;
    public float withdrawSpeed = 12f;
    [Tooltip("Looked at again within this time after withdrawing (seconds): it may strike instead.")]
    public float lookedAgainWindow = 20f;
    [Range(0f, 1f)] public float lookedAgainStrikeChance = 0.4f;
    [Tooltip("Deliberate noise (a branch snapping) while watching: radius (metres) and the time between noises (seconds).")]
    public float stalkNoiseRadius = 30f;
    public float stalkNoiseCooldownMin = 25f;
    public float stalkNoiseCooldownMax = 40f;
    [Tooltip("Only makes the noise when the player is within this distance (metres).")]
    public float stalkNoiseMaxDistance = 40f;
    [Tooltip("Sound for the deliberate noise. Empty: a footstep clip played low and loud as a placeholder.")]
    public AudioClip stalkNoiseClip;
    [Tooltip("Footsteps while stalking: noise radius (metres) and volume multiplier.")]
    public float stalkFootstepNoise = 8f;
    [Range(0f, 1f)] public float stalkFootstepVolume = 0.35f;

    [Header("Search")]
    [Tooltip("When player is lost, pick random points within this radius around last seen position.")]
    public float searchRadius = 6f;
    public float searchPointInterval = 1.2f;
    [Tooltip("How long the stalker searches around the last known position before giving up and patrolling again.")]
    public float searchDuration = 10f;

    [Header("Hiding spots (stage 4e)")]
    [Tooltip("A hidden player is still seen when this close (metres, horizontal), or when the Stalker stands at their spot.")]
    public float hiddenRevealDistance = 3.5f;
    [Tooltip("How close to a spot's search point (metres) counts as having checked it.")]
    public float hidingSpotCheckDistance = 2f;
    [Tooltip("When a search starts, remembered spots (seen used before) within this distance of the last known position are checked first.")]
    public float rememberedSpotRadius = 25f;

    [Header("Patrol (dynamic around player)")]
    [Tooltip("All global candidate patrol points.")]
    public Transform[] patrolPoints;
    [Tooltip("Unused since stage 4g (D27): patrol no longer uses the player's position. Kept for the scene's serialized value.")]
    public float patrolRadiusAroundPlayer = 30f;
    public float waypointTolerance = 0.5f;

    [Header("Patrol by zone (stage 4g, D27; PROPOSED values)")]
    [Tooltip("The next zone is chosen at random among this many least recently checked zones, nearer ones more likely.")]
    public int patrolZoneChoices = 3;
    [Tooltip("Patrol points visited per zone visit, in random order.")]
    public int maxPointsPerZoneVisit = 2;
    [Tooltip("Random reachable spots visited in a zone that has no patrol points.")]
    public int randomSpotsPerZone = 2;

    [Header("Chase")]
    [Tooltip("Unused since D36; kept for the serialized value. Replaced by chaseSpeed.")]
    public float chaseSpeedMultiplier = 1.5f;
    public float attackCooldown = 0.8f;

    [Header("Attack Tuning")]
    [Tooltip("Unused since D36; kept for the serialized value.")]
    public float attackStartRange = 1.6f;
    [Tooltip("Unused since D36; kept for the serialized value.")]
    public float attackRangeBuffered = 2.5f;
    [Tooltip("Unused since D36; kept for the serialized value.")]
    public float attackLockDuration = 0.45f;
    [Tooltip("Unused since D36; kept for the serialized value.")]
    public float attackSnapSpeed = 14f;

    [Header("Aimed attack (D36, PROPOSED values)")]
    [Tooltip("Starts a swing when the player is this close (metres, centre to centre).")]
    public float attackTriggerRange = 2.6f;
    [Tooltip("Wind-up before the hit (seconds): it stops and turns to face the player.")]
    public float attackWindup = 0.3f;
    [Tooltip("Turning speed while winding up (degrees per second). A fast sideways sprint at the right moment can still beat it.")]
    public float attackTurnSpeed = 400f;
    [Tooltip("Lunge forward at the hit (metres, over attackLungeTime seconds).")]
    public float attackLungeDistance = 1.5f;
    public float attackLungeTime = 0.15f;
    [Tooltip("The hit lands when the player is this close at the end of the lunge (metres, centre to centre)...")]
    public float attackReach = 2.8f;
    [Tooltip("...and within this angle of its facing (degrees, full width).")]
    public float attackHitAngle = 100f;
    [Tooltip("Pause after the swing (seconds) before it moves again.")]
    public float attackRecovery = 0.35f;
    [Tooltip("Between swings, while the attack recharges, it keeps at least this far from the player (metres) instead of pressing into them (D38).")]
    public float standoffDistance = 3.2f;
    [Tooltip("Speed when backing off to that distance (m/s).")]
    public float backoffSpeed = 6f;
    [Tooltip("The first catch (the capture) is a grab: no wind-up when the player is already in reach and in front of it.")]
    public bool instantFirstGrab = true;

    [Header("Animator")]
    public Animator animator;
    public string walkParamName = "isWalking";
    public string runParamName = "isRunning";
    public string attackBoolName = "isAttacking";
    public string triggeredBoolName = "isTriggered";

    [Header("Damage")]
    public bool killOnAttack = true;

    [Header("Activation")]
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public bool requireActivation = true;
    public bool activated = false;

    [Header("Flashlight")]
    public Light flashlightSpotlight;

    [Header("Flashlight Stun")]
    public bool canBeStunned = true;
    public float stunBuildTime = 0.8f;
    public float stunDecayTime = 1.2f;
    public float stunDuration = 2.5f;
    public float stunAngle = 25f;
    public float stunMaxDistance = 20f;
    public float stunDurationRequired = 0.8f;


    [Header("Player-activation options")]
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public bool autoActivateByPlayerSight = true;
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public float activationProximity = 3f;
    [Tooltip("Half-angle (degrees) of the player's view for \"is the player looking at the Stalker\" (StalkerPerception.ObservePlayerGaze; Passive mode, D34).")]
    public float playerSeeAngle = 40f;
    [Tooltip("LayerMask used when testing line-of-sight from player/camera to the stalker. If zero, uses default Raycast (no mask).")]
    public LayerMask playerVisionMask;

    [Header("Player-activation timing (debounce)")]
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public float requiredSightTime = 0.35f;
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public float requiredLookAwayTime = 0.18f;

    [Header("Activation distance")]
    [Tooltip("Maximum distance for the \"is the player looking at the Stalker\" check (ObservePlayerGaze).")]
    public float activationMaxDistance = 100f;

    [Header("Unactivated behavior")]
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public bool patrolWhenUnactivated = false;

    [Header("Activation Prompt")]
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public GameObject activationPromptUI;
    [Tooltip("Unused since D34 (no dormancy); kept for the serialized value.")]
    public float promptDuration = 3f;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioSource scream;
    public AudioClip[] footstepSounds;
    public float stepInterval = 0.5f;
    [Range(0f, 1f)] public float footstepVolume = 0.8f;

    // ---------- Layers ----------

    StalkerPerception perception;
    StalkerMemory memory;
    StalkerState state;
    StalkerActions actions;
    IStalkerBrain brain;

    StalkerState State { get { EnsureLayers(); return state; } }

    // Created on first use, so the read-only properties also work on a component that has not run Awake.
    void EnsureLayers()
    {
        if (state != null) return;
        memory = new StalkerMemory();
        perception = new StalkerPerception(this);
        state = new StalkerState(this, perception, memory);
        actions = new StalkerActions(this, perception, memory, state);
        state.Bind(actions);
        brain = new ScriptedStalkerBrain(this, perception, memory, state, actions);
    }

    // The latest sensing result (sight and hearing), for logging and the trace harness.
    public StalkerPerception.PlayerPercept LastPercept => perception != null ? perception.LastPercept : default;

    void Awake()
    {
        EnsureLayers();
        perception.FindPlayerByTag();
    }

    void OnEnable()
    {
        EnsureLayers();
        perception.StartListening();
    }

    void OnDisable()
    {
        perception?.StopListening();
    }

    void Start()
    {
        actions.Initialize();
        state.StartActive();   // D34: no dormancy, the Stalker starts in Neutral
    }

    // Frame order is the same as before stage 2.
    void Update()
    {
        Transform player = perception.RefreshPlayer();

        // Exorcised by the ritual (stage 4f): no senses, rules or decisions any more.
        if (state.IsExorcised)
        {
            actions.UpdateAnimation();
            return;
        }

        state.UpdateStun(player);

        if (state.IsStunned)
        {
            actions.UpdateAnimation();
            return;
        }

        brain.Think(player);

        actions.UpdateAnimation();
        actions.UpdateFootsteps();
    }

    // Kept for existing callers: the Stalker is active from the start since D34, so this only makes
    // sure it is (for example if Start has not run yet).
    public void Activate()
    {
        State.StartActive();
    }

    public void ReturnToPatrol(Vector3 worldPosition)
    {
        State.ReturnToPatrol(worldPosition);
    }

    // Ritual (stage 4f, D32): stop the Stalker for good, then move it into the circle.
    public void Exorcise() => State.Exorcise();
    public void PlaceForExorcism(Vector3 worldPosition) => State.PlaceForExorcism(worldPosition);
}
