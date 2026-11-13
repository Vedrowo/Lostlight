using UnityEngine;

// State-management layer: the Stalker's modes and every transition between them.
// - Owns the mode flags (chasing, searching, stunned, attacking) and the timers that gate them.
// - Applies the fixed game rules that run before any brain: dormant activation and the flashlight stun.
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

    public float ActivationTime;
    public float LastAttackTime;
    public float SearchStartTime;
    float stunBuildUp;
    float stunEndTime;

    public StalkerState(StalkerMove owner, StalkerPerception perception, StalkerMemory memory)
    {
        this.owner = owner;
        this.perception = perception;
        this.memory = memory;
    }

    public void Bind(StalkerActions actions) => this.actions = actions;

    public bool IsDormant => !owner.activated && owner.requireActivation;

    public string ModeName
    {
        get
        {
            if (IsDormant) return "dormant";
            if (IsStunned) return "stunned";
            if (IsAttacking) return "attacking";
            if (IsChasing && memory.CurrentTarget != null) return "chasing";
            if (IsChasing || IsSearching) return "searching";
            return "patrolling";
        }
    }

    // ---------- Activation (dormant -> active) ----------

    // The Stalker wakes when the player comes close, or looks at it and then looks away.
    public void UpdateActivation(Transform player)
    {
        if (owner.activated || !owner.requireActivation || player == null) return;

        float playerDist = perception.DistanceTo(player);

        if (playerDist <= owner.activationProximity)
        {
            Activate();
        }
        else if (owner.autoActivateByPlayerSight)
        {
            var gaze = perception.ObservePlayerGaze(player, playerDist);

            if (gaze.CanSeeStalker)
            {
                memory.PlayerSeeTimer += Time.deltaTime;
                memory.PlayerLookAwayTimer = 0f;
                if (memory.PlayerSeeTimer >= owner.requiredSightTime)
                {
                    memory.HasBeenSeenByPlayer = true;
                }
            }
            else
            {
                memory.PlayerSeeTimer = 0f;

                if (memory.HasBeenSeenByPlayer)
                {
                    bool walkedOutOfRange = playerDist > owner.activationMaxDistance;
                    bool lookedAway = !gaze.FacingStalker;

                    if (walkedOutOfRange || lookedAway)
                    {
                        memory.PlayerLookAwayTimer += Time.deltaTime;
                        if (memory.PlayerLookAwayTimer >= owner.requiredLookAwayTime)
                        {
                            Activate();
                        }
                    }
                    else
                    {
                        memory.PlayerLookAwayTimer = 0f;
                    }
                }
            }
        }
    }

    public void Activate()
    {
        Transform player = perception.Player;
        RunLog.Event("stalker.activated")
            .Vec("s_pos", owner.transform.position)
            .Num("dist", player != null ? perception.DistanceTo(player) : -1f)
            .Send();

        owner.activated = true;
        ActivationTime = Time.time;
        memory.HasBeenSeenByPlayer = true;

        actions.OnActivated();
    }

    // ---------- Chase and search ----------

    public void EnterChase(Transform target, StalkerPerception.PlayerPercept percept)
    {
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
                .Num("searched_for", Time.time - SearchStartTime)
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
        SearchStartTime = Time.time;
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
        memory.CurrentTarget = null;
        memory.HasBeenSeenByPlayer = false;
        memory.PlayerSeeTimer = 0f;
        memory.PlayerLookAwayTimer = 0f;
        owner.killOnAttack = true;

        actions.SetPatrolAnimation();

        RunLog.Event("stalker.returned_to_patrol").Vec("s_pos", worldPosition).Send();
        Debug.Log($"Stalker '{owner.gameObject.name}' returned to patrol at {worldPosition}");
    }

    // ---------- Flashlight stun (a reflex, not a brain decision) ----------

    public void UpdateStun(Transform player)
    {
        if (!owner.canBeStunned || player == null || owner.flashlightSpotlight == null) return;

        if (IsStunned)
        {
            if (Time.time >= stunEndTime)
                RecoverFromStun();
            return;
        }

        if (perception.IsInFlashlightBeam())
        {
            stunBuildUp += Time.deltaTime;

            if (stunBuildUp >= owner.stunDurationRequired)
            {
                TriggerStun();
                stunBuildUp = 0f;
            }
            return;
        }

        if (stunBuildUp > 0)
        {
            stunBuildUp -= Time.deltaTime * owner.stunDecayTime;
            stunBuildUp = Mathf.Max(stunBuildUp, 0);
        }
    }

    void TriggerStun()
    {
        RunLog.Event("stalker.stunned")
            .Str("was", ModeName)
            .Vec("s_pos", owner.transform.position)
            .Send();

        IsStunned = true;
        stunEndTime = Time.time + owner.stunDuration;

        // Stops the attack and the activation prompt coroutines (existing behaviour).
        actions.StopRoutines();

        IsChasing = false;
        IsSearching = false;
        IsAttacking = false;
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

        LastAttackTime = Time.time + 1.5f;

        actions.OnStunRecoveredAnimation();

        RunLog.Event("stalker.stun_recovered").Send();
        owner.RaiseSignal(StalkerSignal.StunRecovered);
        Debug.Log("Stalker recovered from stun.");
    }
}
