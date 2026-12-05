using UnityEngine;

// State-management layer: the Stalker's modes and every transition between them.
// - Owns the mode flags (chasing, searching, stunned, attacking) and the timers that gate them.
// - Applies the fixed game rules that run before any brain: the flashlight stun and the exorcism.
// - Is the only place that raises StalkerSignal (GameManager turns those into GameState) and logs
//   transitions to the run log.
// The "activated" flag stays a serialized field on StalkerMove because the scene and EscapeCar use it.
public class StalkerState
{
    readonly StalkerMove owner;
    readonly StalkerPerception perception;
    readonly StalkerMemory memory;
    StalkerActions actions;

    public bool IsChasing;
    public bool IsSearching;
    public bool IsStunned;
    public bool IsAttacking;
    public bool IsExorcised;   // stage 4f (D32): the ritual removed it; nothing runs any more
    public bool IsStalking;    // Passive mode (D34): following and watching the player from cover
    public bool InEndgame;     // D39: the final ritual candle was taken; it hunts until the exorcism
    public float StalkStartTime;
    public float StalkPatience;

    // Mode and current move (D34). Set by the brain through SetAction; the rules above (stun, exorcism)
    // clear the move.
    public StalkerMode Mode { get; private set; } = StalkerMode.Neutral;
    public StalkerActionKind CurrentAction { get; private set; } = StalkerActionKind.None;

    public float ActivationTime;
    public float LastAttackTime;
    public float SearchStartTime;
    float stunBuildUp;
    // For the run log: is the beam on it this frame, and how far the stun has built up (0 to 1).
    public bool LitByFlashlight { get; private set; }
    public float StunProgress { get; private set; }
    float stunEndTime;

    public StalkerState(StalkerMove owner, StalkerPerception perception, StalkerMemory memory)
    {
        this.owner = owner;
        this.perception = perception;
        this.memory = memory;
    }

    public void Bind(StalkerActions actions) => this.actions = actions;


    public string ModeName
    {
        get
        {
            if (IsExorcised) return "exorcised";
            if (IsStalking && !IsStunned) return "stalking";
            if (IsStunned) return "stunned";
            if (IsAttacking) return "attacking";
            if (IsChasing && memory.CurrentTarget != null) return "chasing";
            if (IsChasing || IsSearching) return "searching";
            return "patrolling";
        }
    }

    // ---------- Modes and moves (D34) ----------

    // The brain reports the mode and the move it is carrying out. A move outside the mode is refused.
    // Changes are logged as stalker.mode and stalker.move.
    public bool SetAction(StalkerMode mode, StalkerActionKind action)
    {
        if (!StalkerActionCatalogue.IsAllowed(mode, action))
        {
            Debug.LogWarning($"[Stalker] Move {action} is not allowed in mode {mode}.");
            return false;
        }
        if (mode != Mode)
        {
            RunLog.Event("stalker.mode")
                .Str("from", StalkerActionCatalogue.LogName(Mode))
                .Str("to", StalkerActionCatalogue.LogName(mode))
                .Vec("s_pos", owner.transform.position)
                .Send();
            Mode = mode;
        }
        if (action != CurrentAction)
        {
            RunLog.Event("stalker.move")
                .Str("mode", StalkerActionCatalogue.LogName(mode))
                .Str("from", StalkerActionCatalogue.LogName(CurrentAction))
                .Str("to", StalkerActionCatalogue.LogName(action))
                .Send();
            CurrentAction = action;
        }
        return true;
    }

    // ---------- Start (D34, step M2: no dormancy) ----------

    // The Stalker is active from the start of the run, in Neutral. Called once from StalkerMove.Start.
    // (Until M2 it was dormant until the player came close or looked at it and then looked away.)
    public void StartActive()
    {
        if (owner.activated && ActivationTime > 0f) return;
        RunLog.Event("stalker.activated")
            .Str("reason", "start")
            .Vec("s_pos", owner.transform.position)
            .Send();
        owner.activated = true;
        ActivationTime = EpisodeClock.Now;
        actions.OnStartActive();
    }

    // ---------- Stalking (Passive mode, D34) ----------

    // Start stalking. No signal: the player gets no direct sign of Passive mode (D34).
    public void EnterStalk(string reason)
    {
        if (IsStalking) return;
        RunLog.Event("stalker.stalk_start").Str("reason", reason).Vec("s_pos", owner.transform.position).Send();
        IsStalking = true;
        IsChasing = false;
        IsSearching = false;
        StalkStartTime = EpisodeClock.Now;
        StalkPatience = Random.Range(owner.stalkPatienceMin, owner.stalkPatienceMax);
    }

    public void EndStalk(string reason)
    {
        if (!IsStalking) return;
        RunLog.Event("stalker.stalk_end").Str("reason", reason).Vec("s_pos", owner.transform.position).Send();
        IsStalking = false;
    }

    // Active to Passive (not after a stun): the hunt ends, so GameManager restores the state from before it.
    public void HuntToStalk(string reason)
    {
        if (IsChasing || IsSearching)
        {
            RunLog.Event("stalker.hunt_to_stalk").Str("reason", reason).Vec("s_pos", owner.transform.position).Send();
            owner.RaiseSignal(StalkerSignal.SearchEnded);
        }
        IsChasing = false;
        IsSearching = false;
        memory.CurrentTarget = null;
        EnterStalk(reason);
    }

    // ---------- Chase and search ----------

    public void EnterChase(Transform target, StalkerPerception.PlayerPercept percept)
    {
        if (IsStalking) EndStalk("strike");
        if (!IsChasing)
        {
            Debug.Log("Stalker spotted the player and screamed!");
            actions.Scream();

            RunLog.Event("stalker.detected")
                .Str("sense", percept.CanSee && percept.CanHear ? "both" : percept.CanSee ? "sight" : "hearing")
                .Num("dist", percept.Distance)
                .Vec("s_pos", owner.transform.position)
                .Vec("p_pos", target.position)
                .Send();

            owner.RaiseSignal(StalkerSignal.PlayerDetected);
        }
        else if (IsSearching)
        {
            // Found the player again while searching: back to the chase. GameState is still Chased,
            // so no signal is needed.
            RunLog.Event("stalker.reacquired")
                .Str("sense", percept.CanSee && percept.CanHear ? "both" : percept.CanSee ? "sight" : "hearing")
                .Num("dist", percept.Distance)
                .Num("searched_for", EpisodeClock.Now - SearchStartTime)
                .Send();
        }
        IsChasing = true;
        IsSearching = false;
        memory.CurrentTarget = target;
    }

    public void LosePlayer(float distance)
    {
        if (!IsSearching)
        {
            RunLog.Event("stalker.lost_player")
                .Vec("last_seen", memory.LastSeenPosition)
                .Num("dist", distance)
                .Send();

            owner.RaiseSignal(StalkerSignal.ChaseLost);
        }
        memory.CurrentTarget = null;
        IsSearching = true;
        actions.ResetSearchTimer();
        SearchStartTime = EpisodeClock.Now;
    }

    public void EndSearch()
    {
        if (IsChasing || IsSearching)
        {
            RunLog.Event("stalker.search_ended").Vec("s_pos", owner.transform.position).Send();
            owner.RaiseSignal(StalkerSignal.SearchEnded);
        }

        IsChasing = false;
        IsSearching = false;
        memory.CurrentTarget = null;
        memory.SuspectedSpot = null;            // spots seen used stay remembered (D24)
        memory.CheckedRememberedSpots = false;
        actions.ClearPath();
    }

    // ---------- Catching the player ----------

    // First catch: GameManager sets hasBeenCaught and GameState.Caught; the caller starts the cutscene.
    public void ReportCapture()
    {
        RunLog.Event("stalker.capture").Vec("s_pos", owner.transform.position).Send();
        owner.RaiseSignal(StalkerSignal.PlayerCaught);
    }

    // Called by CaptureSequence (through StalkerMove.ReturnToPatrol) to place the Stalker after the catch.
    public void ReturnToPatrol(Vector3 worldPosition)
    {
        actions.WarpTo(worldPosition);

        actions.ResetPatrolRoute();
        owner.activated = true;
        IsChasing = false;
        IsSearching = false;
        IsAttacking = false;
        IsStalking = false;
        memory.CurrentTarget = null;
        memory.SuspectedSpot = null;
        memory.CheckedRememberedSpots = false;
        owner.killOnAttack = true;

        actions.SetPatrolAnimation();

        RunLog.Event("stalker.returned_to_patrol").Vec("s_pos", worldPosition).Send();
        Debug.Log($"Stalker '{owner.gameObject.name}' returned to patrol at {worldPosition}");
    }

    // ---------- Exorcism (stage 4f, D32: a game rule applied from outside, not a brain decision) ----------

    // Called by RitualSite when the last candle is placed: the Stalker stops where it is, for good.
    // GameManager turns the signal into GameState.StalkerExorcised.
    // D39: a game rule from the ritual (the final candle was taken). Both brains are told the same.
    public void BeginEndgame()
    {
        if (InEndgame || IsExorcised) return;
        InEndgame = true;
        RunLog.Event("stalker.endgame").Str("mode", ModeName).Send();
    }

    public void Exorcise()
    {
        if (IsExorcised) return;
        RunLog.Event("stalker.exorcised")
            .Str("was", ModeName)
            .Vec("s_pos", owner.transform.position)
            .Send();

        IsExorcised = true;
        SetAction(Mode, StalkerActionKind.None);
        actions.StopRoutines();
        IsChasing = false;
        IsSearching = false;
        IsAttacking = false;
        IsStunned = false;
        IsStalking = false;
        memory.CurrentTarget = null;
        memory.SuspectedSpot = null;
        memory.ForgetSighting();
        owner.killOnAttack = false;
        perception.StopListening();
        actions.OnStunned();   // stops the agent and plays the stun reaction

        owner.RaiseSignal(StalkerSignal.Exorcised);
    }

    // Moves the exorcised Stalker into the circle (the ritual's "teleport").
    public void PlaceForExorcism(Vector3 worldPosition)
    {
        if (!IsExorcised) return;
        actions.WarpTo(worldPosition);
        actions.OnStunned();
    }

    // ---------- Flashlight stun (a reflex, not a brain decision) ----------

    public void UpdateStun(Transform player)
    {
        if (!owner.canBeStunned || player == null || owner.flashlightSpotlight == null) return;

        if (IsStunned)
        {
            LitByFlashlight = false;
            StunProgress = 0f;
            if (EpisodeClock.Now >= stunEndTime)
                RecoverFromStun();
            return;
        }

        LitByFlashlight = perception.IsInFlashlightBeam();
        if (LitByFlashlight)
        {
            // Up close (D38) the stun builds faster, so stunDurationRequired is reached in closeStunTime.
            float rate = 1f;
            if (perception.FlashlightDistance() <= owner.closeStunRange && owner.closeStunTime > 0f)
                rate = Mathf.Max(1f, owner.stunDurationRequired / owner.closeStunTime);
            stunBuildUp += Time.deltaTime * rate;

            if (stunBuildUp >= owner.stunDurationRequired)
            {
                TriggerStun();
                stunBuildUp = 0f;
                LitByFlashlight = false;
            }
            StunProgress = owner.stunDurationRequired > 0f ? Mathf.Clamp01(stunBuildUp / owner.stunDurationRequired) : 0f;
            return;
        }

        if (stunBuildUp > 0)
        {
            stunBuildUp -= Time.deltaTime * owner.stunDecayTime;
            stunBuildUp = Mathf.Max(stunBuildUp, 0);
        }
        StunProgress = owner.stunDurationRequired > 0f ? Mathf.Clamp01(stunBuildUp / owner.stunDurationRequired) : 0f;
    }

    void TriggerStun()
    {
        RunLog.Event("stalker.stunned")
            .Str("was", ModeName)
            .Vec("s_pos", owner.transform.position)
            .Send();

        IsStunned = true;
        stunEndTime = EpisodeClock.Now + owner.stunDuration;
        SetAction(Mode, StalkerActionKind.None);

        // Stops the attack and the activation prompt coroutines (existing behaviour).
        actions.StopRoutines();

        IsChasing = false;
        IsSearching = false;
        IsAttacking = false;
        IsStalking = false;
        memory.CurrentTarget = null;
        memory.ForgetSighting();

        actions.OnStunned();
    }

    void RecoverFromStun()
    {
        IsStunned = false;
        stunBuildUp = 0f;

        IsChasing = false;
        IsSearching = false;
        IsAttacking = false;
        memory.CurrentTarget = null;
        memory.ForgetSighting();

        actions.ResumeMovement();

        LastAttackTime = EpisodeClock.Now + 1.5f;

        // D34: after a stun it stalks the player (who just lit it up nearby) instead of patrolling.
        // It counts as a fresh sighting at the last known position, so Passive does not give up at once.
        memory.LastSeenTime = EpisodeClock.Now;
        IsStalking = false;
        EnterStalk("stun");

        actions.OnStunRecoveredAnimation();

        RunLog.Event("stalker.stun_recovered").Send();
        owner.RaiseSignal(StalkerSignal.StunRecovered);
        Debug.Log("Stalker recovered from stun.");
    }
}
