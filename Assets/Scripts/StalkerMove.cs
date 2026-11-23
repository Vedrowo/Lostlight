using UnityEngine;

// Moments in the Stalker's behaviour that other systems react to.
// GameManager turns these into GameState changes; the Stalker no longer writes GameState itself.
public enum StalkerSignal
{
    PlayerDetected,   // started chasing after seeing or hearing the player
    ChaseLost,        // lost the player and started searching
    SearchEnded,      // gave up searching
    StunRecovered,    // recovered from a flashlight stun
    PlayerCaught      // first catch, before the capture sequence starts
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
    public string ModeName => State.ModeName;

    [Header("Body")]
    [Tooltip("Radius (world metres) of the solid body added at runtime when the Stalker has no collider. " +
             "Must stay well below attackStartRange minus the player's radius (0.5), or attacks can never start.")]
    public float bodyRadius = 0.6f;
    [Tooltip("Height (world metres) of that body, from the feet.")]
    public float bodyHeight = 3.5f;

    [Header("Movement")]
    public float speed = 3.5f;

    [Header("Detection")]
    public string targetTag = "Player";
    public float detectionRadius = 40f;
    public bool constantlySearchForTarget = true;

    [Header("Vision")]
    public float fieldOfViewAngle = 90f;
    public float eyeHeight = 1.6f;
    public LayerMask obstacleMask;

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


    [Header("Search")]
    [Tooltip("When player is lost, pick random points within this radius around last seen position.")]
    public float searchRadius = 6f;
    public float searchPointInterval = 1.2f;
    [Tooltip("How long the stalker searches around the last known position before giving up and patrolling again.")]
    public float searchDuration = 10f;

    [Header("Patrol (dynamic around player)")]
    [Tooltip("All global candidate patrol points.")]
    public Transform[] patrolPoints;
    [Tooltip("When patrolling, only use patrol points within this radius of the player.")]
    public float patrolRadiusAroundPlayer = 30f;
    public float waypointTolerance = 0.5f;

    [Header("Chase")]
    public float chaseSpeedMultiplier = 1.5f;
    public float attackCooldown = 0.8f;

    [Header("Attack Tuning")]
    public float attackStartRange = 1.6f;
    public float attackRangeBuffered = 2.5f;
    public float attackLockDuration = 0.45f;
    public float attackSnapSpeed = 14f;

    [Header("Animator")]
    public Animator animator;
    public string walkParamName = "isWalking";
    public string runParamName = "isRunning";
    public string attackBoolName = "isAttacking";
    public string triggeredBoolName = "isTriggered";

    [Header("Damage")]
    public bool killOnAttack = true;

    [Header("Activation")]
    [Tooltip("If true, the stalker will only search for targets after Activate() is called.")]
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
    [Tooltip("If true the stalker will auto-activate when the player first sees it and then looks away.")]
    public bool autoActivateByPlayerSight = true;
    [Tooltip("If the player gets this close the stalker will activate immediately.")]
    public float activationProximity = 3f;
    [Tooltip("Half-angle (degrees) for player's look-to-see test.")]
    public float playerSeeAngle = 40f;
    [Tooltip("LayerMask used when testing line-of-sight from player/camera to the stalker. If zero, uses default Raycast (no mask).")]
    public LayerMask playerVisionMask;

    [Header("Player-activation timing (debounce)")]
    [Tooltip("How long the player must continuously see the stalker before it counts as 'seen'.")]
    public float requiredSightTime = 0.35f;
    [Tooltip("How long the player must continuously look away after seeing to trigger activation.")]
    public float requiredLookAwayTime = 0.18f;

    [Header("Activation distance")]
    [Tooltip("Maximum distance at which the 'saw then look away' activation is considered.")]
    public float activationMaxDistance = 100f;

    [Header("Unactivated behavior")]
    [Tooltip("If true the stalker will still patrol near player even when not activated.")]
    public bool patrolWhenUnactivated = false;

    [Header("Activation Prompt")]
    [Tooltip("UI Text object that shows when the stalker activates. Will auto-hide after a few seconds.")]
    public GameObject activationPromptUI;
    [Tooltip("How long the prompt stays on screen.")]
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
    }

    // Frame order is the same as before stage 2.
    void Update()
    {
        Transform player = perception.RefreshPlayer();

        state.UpdateStun(player);
        state.UpdateActivation(player);

        if (state.IsDormant)
        {
            actions.WhileDormant(player);
            actions.UpdateAnimation();
            return;
        }

        if (state.IsStunned)
        {
            actions.UpdateAnimation();
            return;
        }

        brain.Think(player);

        actions.UpdateAnimation();
        actions.UpdateFootsteps();
    }

    public void Activate()
    {
        State.Activate();
    }

    public void ReturnToPatrol(Vector3 worldPosition)
    {
        State.ReturnToPatrol(worldPosition);
    }
}
