using UnityEngine;

// The hand-written Stalker logic: the baseline a learned brain will be compared against.
// Since D34 it is organised in three modes (Documentation/STALKER_MODES_PLAN.md):
// - Neutral: zone patrol (D27). Perceiving the player starts a hunt when they are close, stalking otherwise.
// - Passive: stalks from cover (Follow, Watch, Make noise, Withdraw) and strikes at "the right moment".
// - Active: the original chase and search (stage 2, with the losable chase of D18 and the hiding-spot
//   checks of stage 4e). It goes back to stalking when it only hears the player from far away.
// Decisions use what the Stalker senses and remembers, never the player's true position.
public class ScriptedStalkerBrain : IStalkerBrain
{
    readonly StalkerMove owner;
    readonly StalkerPerception perception;
    readonly StalkerMemory memory;
    readonly StalkerState state;
    readonly StalkerActions actions;

    public ScriptedStalkerBrain(StalkerMove owner, StalkerPerception perception, StalkerMemory memory,
                                StalkerState state, StalkerActions actions)
    {
        this.owner = owner;
        this.perception = perception;
        this.memory = memory;
        this.state = state;
        this.actions = actions;
    }

    // Whether the player was seen this frame (sight gives the exact position and movement).
    bool sawThisFrame;

    public void Think(Transform player)
    {
        sawThisFrame = false;
        var percept = default(StalkerPerception.PlayerPercept);
        bool perceived = owner.constantlySearchForTarget && Sense(out percept);

        if (state.IsStalking) PassiveThink(percept, perceived);
        else if (state.IsChasing) ActiveThink(percept, perceived);
        else NeutralThink(percept, perceived);
    }

    // ---------- Senses ----------

    // Senses the player and updates memory. Returns whether they were seen or heard.
    bool Sense(out StalkerPerception.PlayerPercept percept)
    {
        percept = default;
        Transform target = perception.Player;
        if (target == null) return false;
        if (Time.time < state.ActivationTime + 0.1f) return false;

        percept = perception.SensePlayer(target);
        if (percept.CanSee)
        {
            // Seen: the Stalker knows exactly where the player is, and which way they face.
            memory.RecordSighting(target.position, Time.time);
            memory.LastSeenFacing = percept.PlayerFacing;
            memory.LastSeenFacingTime = Time.time;
            memory.LastSeenVelocity = perception.TargetVelocity(target);   // visible movement while seen
            sawThisFrame = true;
        }
        else if (percept.CanHear)
        {
            // Heard: it knows where the noise came from (D22).
            memory.RecordSighting(percept.HeardPosition, Time.time);
        }

        perception.LogSensesIfChanged(percept);

        if (percept.SawHideIn != null)
        {
            memory.SawPlayerHide(percept.SawHideIn);
            RunLog.Event("stalker.saw_hide").Str("spot", percept.SawHideIn.Id).Num("dist", percept.Distance).Send();
        }
        if (percept.RevealedHidden && memory.SuspectedSpot != null)
        {
            RunLog.Event("stalker.spot_checked").Str("spot", memory.SuspectedSpot.Id).Bool("found", true).Send();
            memory.SuspectedSpot = null;
        }
        return percept.CanSee || percept.CanHear;
    }

    // Horizontal distance from the Stalker to a believed position.
    float FlatDistanceTo(Vector3 p)
    {
        Vector3 d = p - owner.transform.position; d.y = 0f;
        return d.magnitude;
    }

    // ---------- Neutral ----------

    void NeutralThink(StalkerPerception.PlayerPercept percept, bool perceived)
    {
        if (perceived)
        {
            bool close = (percept.CanSee && FlatDistanceTo(memory.LastSeenPosition) <= owner.huntRange)
                      || (!percept.CanSee && percept.CanHear && FlatDistanceTo(percept.HeardPosition) <= owner.closeHearRange);
            if (close)
            {
                StartHunt(percept);
                ActiveThink(percept, perceived);
            }
            else
            {
                actions.ResetPatrolRoute();
                state.EnterStalk(percept.CanSee ? "seen_far" : "heard_far");
                BeginStalking();
                PassiveThink(percept, perceived);
            }
            return;
        }

        state.SetAction(StalkerMode.Neutral, StalkerActionKind.Patrol);
        Patrol();
    }

    void StartHunt(StalkerPerception.PlayerPercept percept)
    {
        memory.CheckedRememberedSpots = false;
        state.EnterChase(perception.Player, percept);
        heardOnlyTimer = 0f;
    }

    // ---------- Active (the original chase and search) ----------

    float heardOnlyTimer;

    void ActiveThink(StalkerPerception.PlayerPercept percept, bool perceived)
    {
        if (perceived)
        {
            memory.CheckedRememberedSpots = false;
            state.EnterChase(perception.Player, percept);
        }
        else if (state.IsChasing && !state.IsSearching && Time.time > memory.LastSeenTime + owner.chasePersistence)
        {
            state.LosePlayer(percept.Distance);
        }

        // Back to stalking when it only hears the player, from farther than huntRange, for a while.
        if (perceived && !sawThisFrame && FlatDistanceTo(percept.HeardPosition) > owner.huntRange && !state.IsAttacking)
            heardOnlyTimer += Time.deltaTime;
        else if (sawThisFrame)
            heardOnlyTimer = 0f;
        if (heardOnlyTimer >= owner.heardOnlyToPassiveTime)
        {
            heardOnlyTimer = 0f;
            state.HuntToStalk("heard_far");
            BeginStalking();
            PassiveThink(percept, perceived);
            return;
        }

        if (state.IsChasing && memory.CurrentTarget != null)
        {
            // While the player is seen, run at them (leading their movement). Otherwise run to the last
            // known position: where they were last seen, or where the last heard noise came from.
            // After chasePersistence seconds without seeing or hearing them, the chase is lost.
            // If it watched the player hide, it goes straight to that spot (stage 4e).
            // While a swing is under way (D36) the attack moves the Stalker; the chase waits. Between swings,
            // while the attack recharges, it keeps a striking distance instead of pressing into the player (D38).
            bool recharging = Time.time < state.LastAttackTime + owner.attackCooldown;
            if (state.IsAttacking) { }
            else if (sawThisFrame && recharging && FlatDistanceTo(memory.LastSeenPosition) < owner.standoffDistance)
                actions.KeepDistance(memory.LastSeenPosition, owner.standoffDistance);
            else if (sawThisFrame)
                actions.ChaseStep(memory.CurrentTarget);
            else if (memory.SuspectedSpot != null)
                CheckSuspectedSpot();
            else
                actions.RunTo(memory.LastSeenPosition);

            TryStartAttack();

            StalkerActionKind move = state.IsAttacking ? StalkerActionKind.Attack
                : (!sawThisFrame && memory.SuspectedSpot != null) ? StalkerActionKind.CheckSpot
                : StalkerActionKind.Chase;
            state.SetAction(StalkerMode.Active, move);
        }
        else if (state.IsChasing)
        {
            // Searching: first any spot it watched the player hide in, then spots it has seen used before
            // near where the player was lost (D24), then random points around that position.
            if (memory.SuspectedSpot == null && !memory.CheckedRememberedSpots)
            {
                memory.CheckedRememberedSpots = true;
                memory.SuspectedSpot = NearestRememberedSpot(memory.LastSeenPosition);
            }
            bool checkingSpot = memory.SuspectedSpot != null;
            if (checkingSpot)
                CheckSuspectedSpot();
            else
                actions.SearchStep();
            state.SetAction(StalkerMode.Active, checkingSpot ? StalkerActionKind.CheckSpot : StalkerActionKind.SearchLastKnown);
            if (Time.time > state.SearchStartTime + owner.searchDuration)
            {
                // The search covered the area where the player was lost (stage 4g).
                var searched = StalkerPatrol.AreaAt(actions.PatrolAreas, memory.LastSeenPosition);
                state.EndSearch();
                if (searched != null) MarkChecked(searched, "search");
            }
        }
    }

    // ---------- Passive (stalking from cover) ----------

    StalkerActionKind passiveMove;
    bool hasStand;
    Vector3 standPoint;
    float watchUntil;
    float nextReplanTime;
    float lookedAtTimer;
    float lastWithdrawTime = -999f;
    float nextNoiseTime;
    int knownCandlesPlaced;
    float stalkSession = -1f;   // StalkStartTime of the stalk this brain has set up
    bool tracking;              // lost sight and sound: hurrying to where the player was heading
    Vector3 trackPoint;
    bool trackArrived;

    // Called whenever stalking starts.
    void BeginStalking()
    {
        stalkSession = state.StalkStartTime;
        passiveMove = StalkerActionKind.Follow;
        tracking = false;
        hasStand = false;
        lookedAtTimer = 0f;
        nextReplanTime = 0f;
        nextNoiseTime = Time.time + Random.Range(owner.stalkNoiseCooldownMin, owner.stalkNoiseCooldownMax) * 0.5f;
        knownCandlesPlaced = RitualSite.Current != null ? RitualSite.Current.PlacedCount : 0;
    }

    void PassiveThink(StalkerPerception.PlayerPercept percept, bool perceived)
    {
        // A new stalk (from Neutral, from Active, or after a stun) starts fresh.
        if (state.StalkStartTime != stalkSession || passiveMove == StalkerActionKind.None) BeginStalking();
        Vector3 believed = memory.LastSeenPosition;
        float dist = FlatDistanceTo(believed);

        // Lost track: give up and patrol, starting with the zone where it lost the player.
        if (Time.time - memory.LastSeenTime > owner.stalkLoseTime)
        {
            state.EndStalk("lost");
            passiveMove = StalkerActionKind.None;
            actions.ReleaseHold();
            var area = StalkerPatrol.AreaAt(actions.PatrolAreas, believed);
            actions.BeginPatrolVisit(area);
            if (area != null)
                RunLog.Event("stalker.patrol_zone").Str("zone", area.Id).Str("from", "stalk_lost").Num("age", -1f).Send();
            state.SetAction(StalkerMode.Neutral, StalkerActionKind.Patrol);
            Patrol();
            return;
        }

        // "The right moment" (D34): strike.
        string strike = StrikeReason(percept, dist);
        if (strike != null)
        {
            RunLog.Event("stalker.strike").Str("reason", strike).Num("dist", dist).Send();
            passiveMove = StalkerActionKind.None;
            actions.ReleaseHold();
            if (perceived) StartHunt(percept);
            else
            {
                // Not perceived this frame (patience, ritual): hunt towards the last known position.
                memory.CheckedRememberedSpots = false;
                var p = percept; p.CanHear = true;
                state.EnterChase(perception.Player, p);
            }
            ActiveThink(percept, perceived);
            return;
        }

        // Looked at: withdraw, or (looked at again soon after) sometimes strike.
        if (sawThisFrame && percept.PlayerLooking) lookedAtTimer += Time.deltaTime;
        else lookedAtTimer = 0f;
        if (lookedAtTimer >= owner.lookedAtTime && passiveMove != StalkerActionKind.Withdraw)
        {
            lookedAtTimer = 0f;
            if (Time.time - lastWithdrawTime < owner.lookedAgainWindow && Random.value < owner.lookedAgainStrikeChance)
            {
                RunLog.Event("stalker.strike").Str("reason", "looked_at_again").Num("dist", dist).Send();
                passiveMove = StalkerActionKind.None;
                actions.ReleaseHold();
                StartHunt(percept);
                ActiveThink(percept, perceived);
                return;
            }
            StartWithdraw(believed);
        }

        // Tracking: out of sight and earshot for a moment, it hurries after the player instead of waiting.
        if (perceived && !sawThisFrame && percept.CanHear && FlatDistanceTo(percept.HeardPosition) > owner.followMaxDistance)
        {
            // Only heard, and getting away (for example sprinting off out of sight): hurry after the sound.
            if (!tracking) RunLog.Event("stalker.track").Vec("to", percept.HeardPosition).Num("lead", 0f).Send();
            tracking = true;
            trackArrived = false;
            trackPoint = percept.HeardPosition;
            hasStand = false;
        }
        else if (perceived) tracking = false;
        else if (!tracking && passiveMove != StalkerActionKind.Withdraw && Time.time - memory.LastSeenTime >= owner.trackDelay)
            StartTracking();
        if (tracking)
        {
            actions.ReleaseHold();
            if (!trackArrived && actions.WalkTo(trackPoint, owner.trackSpeed)) trackArrived = true;
            if (trackArrived) actions.SearchStep(trackPoint);
            passiveMove = StalkerActionKind.Follow;
            state.SetAction(StalkerMode.Passive, passiveMove);
            return;
        }

        switch (passiveMove)
        {
            case StalkerActionKind.Withdraw:
                if (!hasStand || actions.WalkTo(standPoint, owner.withdrawSpeed))
                {
                    passiveMove = StalkerActionKind.Follow;
                    hasStand = false;
                }
                break;

            case StalkerActionKind.Watch:
            case StalkerActionKind.MakeNoise:
                actions.HoldAndFace(believed);
                passiveMove = StalkerActionKind.Watch;
                if (Time.time >= nextNoiseTime && sawThisFrame && !percept.PlayerLooking && dist <= owner.stalkNoiseMaxDistance)
                {
                    actions.MakeStalkNoise();
                    RunLog.Event("stalker.stalk_noise").Num("dist", dist).Send();
                    nextNoiseTime = Time.time + Random.Range(owner.stalkNoiseCooldownMin, owner.stalkNoiseCooldownMax);
                    passiveMove = StalkerActionKind.MakeNoise;
                }
                bool outOfBand = dist < owner.followMinDistance - 5f || dist > owner.followMaxDistance + 5f;
                if (Time.time >= watchUntil || outOfBand)
                {
                    passiveMove = StalkerActionKind.Follow;
                    hasStand = false;
                    actions.ReleaseHold();
                }
                break;

            default: // Follow
                passiveMove = StalkerActionKind.Follow;
                if (!hasStand || Time.time >= nextReplanTime) PlanFollow(believed);
                if (hasStand && actions.WalkTo(standPoint, owner.stalkSpeed))
                {
                    passiveMove = StalkerActionKind.Watch;
                    watchUntil = Time.time + Random.Range(owner.watchTimeMin, owner.watchTimeMax);
                }
                else if (!hasStand)
                {
                    // No cover in range: keep the distance by walking towards the band edge in the open.
                    Vector3 away = owner.transform.position - believed; away.y = 0f;
                    if (away.sqrMagnitude < 0.01f) away = -owner.transform.forward;
                    Vector3 target = believed + away.normalized * (0.5f * (owner.followMinDistance + owner.followMaxDistance));
                    actions.WalkTo(target, owner.stalkSpeed);
                }
                break;
        }

        state.SetAction(StalkerMode.Passive, passiveMove);
    }

    void PlanFollow(Vector3 believed)
    {
        Vector3? facing = Time.time - memory.LastSeenFacingTime < 10f ? memory.LastSeenFacing : (Vector3?)null;
        // Peek points: at a trunk's edge, so it can see the player from cover (watching from fully behind a
        // trunk would block its own view).
        hasStand = StalkerCover.TryFindStandPoint(believed, owner.transform.position, owner.followMinDistance, owner.followMaxDistance,
                                                  owner.followMaxHop, facing, owner.playerSeeAngle + 20f, false,
                                                  BodyRadius, actions.NavFilter, actions.ScratchPath, out standPoint,
                                                  peek: true, sightMask: owner.obstacleMask, eyeHeight: owner.EyeHeightWorld);
        nextReplanTime = Time.time + 2f;
    }

    // Where the player would be now if they kept moving as when last seen (capped), on the Stalker's NavMesh.
    void StartTracking()
    {
        Vector3 v = memory.LastSeenVelocity; v.y = 0f;
        Vector3 lead = Vector3.ClampMagnitude(v * owner.trackLeadTime, owner.trackMaxLead);
        Vector3 guess = memory.LastSeenPosition + lead;
        if (UnityEngine.AI.NavMesh.SamplePosition(guess, out UnityEngine.AI.NavMeshHit hit, 6f, actions.NavFilter)) guess = hit.position;
        else guess = memory.LastSeenPosition;
        tracking = true;
        trackArrived = false;
        trackPoint = guess;
        hasStand = false;
        RunLog.Event("stalker.track").Vec("to", trackPoint).Num("lead", lead.magnitude).Send();
    }

    void StartWithdraw(Vector3 believed)
    {
        Vector3? facing = Time.time - memory.LastSeenFacingTime < 10f ? memory.LastSeenFacing : (Vector3?)null;
        hasStand = StalkerCover.TryFindStandPoint(believed, owner.transform.position, owner.withdrawDistance - 10f, owner.withdrawDistance + 10f,
                                                  60f, facing, owner.playerSeeAngle + 20f, true,
                                                  BodyRadius, actions.NavFilter, actions.ScratchPath, out standPoint);
        if (!hasStand)
        {
            // No cover there: just back off, away from the player.
            Vector3 away = owner.transform.position - believed; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -owner.transform.forward;
            standPoint = owner.transform.position + away.normalized * 15f;
            hasStand = true;
        }
        passiveMove = StalkerActionKind.Withdraw;
        lastWithdrawTime = Time.time;
        actions.ReleaseHold();
        RunLog.Event("stalker.withdraw").Vec("to", standPoint).Send();
    }

    float BodyRadius => Mathf.Max(owner.bodyRadius, 0.8f);

    // Which of the D34 strike rules applies now, or null.
    string StrikeReason(StalkerPerception.PlayerPercept percept, float dist)
    {
        if (sawThisFrame && dist <= owner.panicRange) return "too_close";
        if (sawThisFrame && dist <= owner.fleeStrikeDistance)
        {
            // Seen running away: it hunts instead of letting the player go.
            Vector3 v = memory.LastSeenVelocity; v.y = 0f;
            Vector3 away = memory.LastSeenPosition - owner.transform.position; away.y = 0f;
            if (v.magnitude >= owner.fleeSpeed && Vector3.Dot(v, away) > 0f) return "fleeing";
        }
        if (sawThisFrame && dist <= owner.strikeRange && !percept.PlayerLooking && PathClear(memory.LastSeenPosition)) return "close_unaware";
        if (sawThisFrame && !percept.LightOn && dist <= owner.followMaxDistance
            && !StalkerCover.AnyCoverNear(memory.LastSeenPosition, owner.openGroundRadius)) return "open_ground";
        if (Time.time >= state.StalkStartTime + state.StalkPatience && Time.time - memory.LastSeenTime < 5f) return "patience";
        int placed = RitualSite.Current != null ? RitualSite.Current.PlacedCount : 0;
        if (placed > knownCandlesPlaced) { knownCandlesPlaced = placed; return "ritual"; }
        return null;
    }

    bool PathClear(Vector3 to)
    {
        var path = actions.ScratchPath;
        return UnityEngine.AI.NavMesh.CalculatePath(owner.transform.position, to, actions.NavFilter, path)
               && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
    }

    // ---------- Patrol by zone (stage 4g, D27) ----------
    // The least recently checked zones first (never checked ones nearest first); among the
    // patrolZoneChoices oldest, a random one, nearer ones more likely. Uses only the Stalker's own
    // memory of where it has been, never the player's position.
    void Patrol()
    {
        if (actions.PatrolVisitDone)
        {
            var previous = actions.CurrentPatrolArea;
            var next = StalkerPatrol.ChooseNext(actions.PatrolAreas, memory.AreaLastChecked, owner.transform.position,
                                                previous, owner.patrolZoneChoices, () => Random.value);
            actions.BeginPatrolVisit(next);
            if (next != null)
            {
                float last = memory.AreaLastChecked(next.Id);
                RunLog.Event("stalker.patrol_zone")
                    .Str("zone", next.Id)
                    .Str("from", previous != null ? previous.Id : "none")
                    .Num("age", float.IsNegativeInfinity(last) ? -1f : Time.time - last)
                    .Send();
                // A zone with nothing reachable to walk to counts as checked, so it is not chosen again at once.
                if (actions.PatrolVisitDone) MarkChecked(next, "empty");
            }
        }
        if (actions.PatrolVisitStep() && actions.CurrentPatrolArea != null)
            MarkChecked(actions.CurrentPatrolArea, "patrol");
        if (actions.CurrentPatrolArea == null)
            actions.ClearPath();
    }

    void MarkChecked(PatrolArea area, string how)
    {
        memory.MarkAreaChecked(area.Id, Time.time);
        RunLog.Event("stalker.zone_checked").Str("zone", area.Id).Str("how", how).Send();
    }

    // ---------- Hiding spots (stage 4e) ----------

    // Run to the suspected spot's search point. Arriving there reveals a player hiding in it (perception);
    // if nobody was found, the spot is crossed off.
    void CheckSuspectedSpot()
    {
        HidingSpot spot = memory.SuspectedSpot;
        Vector3 point = actions.SearchPointFor(spot);
        actions.RunTo(point);

        Vector3 flat = point - owner.transform.position;
        flat.y = 0f;
        if (flat.magnitude <= owner.hidingSpotCheckDistance)
        {
            RunLog.Event("stalker.spot_checked").Str("spot", spot.Id).Bool("found", false).Send();
            memory.SuspectedSpot = null;
            actions.ResetSearchTimer();
        }
    }

    // The closest spot the player was seen using before, within rememberedSpotRadius of the position.
    HidingSpot NearestRememberedSpot(Vector3 position)
    {
        HidingSpot best = null;
        float bestDistance = owner.rememberedSpotRadius;
        foreach (var spot in memory.SpotsSeenUsed)
        {
            if (spot == null) continue;
            float d = spot.FlatDistance(position);
            if (d <= bestDistance) { best = spot; bestDistance = d; }
        }
        return best;
    }

    void TryStartAttack()
    {
        Transform target = memory.CurrentTarget;
        if (target != null && Time.time >= state.LastAttackTime + owner.attackCooldown && !state.IsAttacking)
        {
            float dist = perception.DistanceTo(target);
            if (dist <= owner.attackTriggerRange)
            {
                actions.StartAttack(target);
                state.LastAttackTime = Time.time;
            }
        }
    }
}
