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
        actions.Creeping = false;   // set again below while it creeps
        var percept = default(StalkerPerception.PlayerPercept);
        bool perceived = owner.constantlySearchForTarget && Sense(out percept);

        // Sensing the player ends a casual look at a passing spot (it now has something better to go on).
        if (perceived && passingSpot != null)
        {
            if (memory.SuspectedSpot == passingSpot) memory.SuspectedSpot = null;
            passingSpot = null;
        }

        // Endgame (D39): it hunts until the exorcism, towards what it last sensed, and never stalks or patrols.
        if (state.InEndgame && !state.IsChasing && RitualSite.PlayerCanAct())
        {
            if (state.IsStalking) { passiveMove = StalkerActionKind.None; actions.ReleaseHold(); }
            RunLog.Event("stalker.strike").Str("reason", "endgame").Num("dist", FlatDistanceTo(memory.LastSeenPosition)).Send();
            memory.CheckedRememberedSpots = false;
            var p = percept;
            if (!perceived) p.CanHear = true;
            state.EnterChase(perception.Player, p);
        }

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
        if (EpisodeClock.Now < state.ActivationTime + 0.1f) return false;

        percept = perception.SensePlayer(target);
        if (percept.CanSee)
        {
            // Seen: the Stalker knows exactly where the player is, and which way they face.
            memory.RecordSighting(target.position, EpisodeClock.Now);
            memory.LastSeenFacing = percept.PlayerFacing;
            memory.LastSeenFacingTime = EpisodeClock.Now;
            memory.LastSeenVelocity = perception.TargetVelocity(target);   // visible movement while seen
            sawThisFrame = true;
        }
        else if (percept.CanHear)
        {
            // Heard: it knows where the noise came from (D22).
            memory.RecordSighting(percept.HeardPosition, EpisodeClock.Now);

            // Endgame (D39): a candle pulse from a hiding spot gives the hiding player away.
            if (state.InEndgame && percept.HeardKind == "candle_pulse" && memory.SuspectedSpot == null)
            {
                HidingSpot spot = NearestSpot(percept.HeardPosition, owner.endgamePulseSpotRadius);
                if (spot != null)
                {
                    memory.SuspectedSpot = spot;
                    RunLog.Event("stalker.pulse_spot").Str("spot", spot.Id).Send();
                }
            }
        }

        perception.LogSensesIfChanged(percept);

        if (percept.SawHideIn != null)
        {
            memory.SawPlayerHide(percept.SawHideIn);
            passingSpot = null;   // now a real lead, not a casual look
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

    public enum NeutralReaction { None, Hunt, Stalk, Investigate }

    // What a Neutral Stalker does about what it sensed this frame (D43): seen or heard close, it hunts; seen far,
    // it stalks (sight is certain); only heard, from farther than closeHearRange, it goes to look (sound is not).
    // A candle ping (D39) is the exception: it is meant to draw it in to stalk, so it still stalks.
    public static NeutralReaction ReactionInNeutral(bool canSee, float seenDistance, bool canHear, float heardDistance,
                                                    bool heardCandlePing, float huntRange, float closeHearRange)
    {
        if (canSee) return seenDistance <= huntRange ? NeutralReaction.Hunt : NeutralReaction.Stalk;
        if (!canHear) return NeutralReaction.None;
        if (heardDistance <= closeHearRange) return NeutralReaction.Hunt;
        return heardCandlePing ? NeutralReaction.Stalk : NeutralReaction.Investigate;
    }

    void NeutralThink(StalkerPerception.PlayerPercept percept, bool perceived)
    {
        if (perceived)
        {
            var reaction = ReactionInNeutral(percept.CanSee, FlatDistanceTo(memory.LastSeenPosition),
                percept.CanHear, FlatDistanceTo(percept.HeardPosition), percept.HeardKind == "candle_ping",
                owner.huntRange, owner.closeHearRange);
            if (reaction == NeutralReaction.Hunt)
            {
                StartHunt(percept);
                ActiveThink(percept, perceived);
                return;
            }
            if (reaction == NeutralReaction.Stalk)
            {
                actions.ResetPatrolRoute();
                state.EnterStalk(percept.CanSee ? "seen_far" : "heard_far");
                BeginStalking();
                PassiveThink(percept, perceived);
                return;
            }
            if (reaction == NeutralReaction.Investigate) StartInvestigate(percept);
        }

        if (neutralLead == StalkerActionKind.Investigate)
        {
            state.SetAction(StalkerMode.Neutral, StalkerActionKind.Investigate);
            bool arrived = actions.WalkTo(leadPoint, owner.investigateSpeed);
            if (arrived || EpisodeClock.Now > leadUntil)
            {
                RunLog.Event("stalker.investigate_end").Str("reason", arrived ? "arrived" : "timeout").Send();
                StartNeutralSearch(leadPoint, "investigated");
            }
            return;
        }

        // A hiding spot it passes close to is sometimes checked on the way (owner's to-do, 2026-11-27).
        ConsiderPassingSpot();
        if (memory.SuspectedSpot != null)
        {
            state.SetAction(StalkerMode.Neutral, StalkerActionKind.CheckSpot);
            CheckSuspectedSpot();
            return;
        }

        if (neutralLead == StalkerActionKind.Search)
        {
            state.SetAction(StalkerMode.Neutral, StalkerActionKind.Search);
            actions.SearchStep(leadPoint, owner.neutralSearchRadius);
            if (EpisodeClock.Now > leadUntil)
            {
                neutralLead = StalkerActionKind.None;
                var searched = StalkerPatrol.AreaAt(actions.PatrolAreas, leadPoint);
                if (searched != null) MarkChecked(searched, "neutral_search");
                RunLog.Event("stalker.neutral_search_end").Send();
                actions.ResetPatrolRoute();
            }
            return;
        }

        state.SetAction(StalkerMode.Neutral, StalkerActionKind.Patrol);
        Patrol();
    }

    // ---------- Investigate and Search in Neutral (D43, 2026-11-29) ----------
    // A far noise it only heard is not certain: it walks to where it came from (Investigate), and if nothing is
    // there it searches around it for a while (Search), then patrols again. A stalk that loses the player ends
    // with the same search where it last believed the player to be.

    StalkerActionKind neutralLead;   // None, Investigate or Search
    Vector3 leadPoint;
    float leadUntil;

    void StartInvestigate(StalkerPerception.PlayerPercept percept)
    {
        Vector3 to = percept.HeardPosition;
        bool fresh = neutralLead != StalkerActionKind.Investigate;
        if (fresh || (to - leadPoint).sqrMagnitude > 25f)
            RunLog.Event("stalker.investigate").Str("kind", percept.HeardKind).Num("dist", FlatDistanceTo(to))
                .Vec("to", to).Bool("update", !fresh).Send();
        if (fresh) leadUntil = EpisodeClock.Now + owner.investigateMaxTime;
        neutralLead = StalkerActionKind.Investigate;
        leadPoint = to;
        // A fresh noise is a better lead than a casual look at a passing spot.
        if (passingSpot != null)
        {
            if (memory.SuspectedSpot == passingSpot) memory.SuspectedSpot = null;
            passingSpot = null;
        }
    }

    void StartNeutralSearch(Vector3 centre, string from)
    {
        neutralLead = StalkerActionKind.Search;
        leadPoint = centre;
        leadUntil = EpisodeClock.Now + owner.neutralSearchDuration;
        actions.ResetSearchTimer();
        RunLog.Event("stalker.neutral_search").Str("from", from).Vec("centre", centre).Send();
    }

    void StartHunt(StalkerPerception.PlayerPercept percept)
    {
        neutralLead = StalkerActionKind.None;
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
        else if (state.IsChasing && !state.IsSearching && EpisodeClock.Now > memory.LastSeenTime + ChasePersistence && ReachedLastKnownInEndgame())
        {
            state.LosePlayer(percept.Distance);
        }

        // Back to stalking when it only hears the player, from farther than huntRange, for a while.
        if (perceived && !sawThisFrame && FlatDistanceTo(percept.HeardPosition) > owner.huntRange && !state.IsAttacking && !state.InEndgame)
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
            bool recharging = EpisodeClock.Now < state.LastAttackTime + owner.attackCooldown;
            bool evading = UpdateEvade(percept);
            if (state.IsAttacking) { }
            else if (evading)
                actions.RunTo(evadePoint);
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
                : evading ? StalkerActionKind.Evade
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
            ConsiderPassingSpot();
            bool checkingSpot = memory.SuspectedSpot != null;
            if (checkingSpot)
                CheckSuspectedSpot();
            else
                actions.SearchStep();
            state.SetAction(StalkerMode.Active, checkingSpot ? StalkerActionKind.CheckSpot : StalkerActionKind.SearchLastKnown);
            if (EpisodeClock.Now > state.SearchStartTime + owner.searchDuration)
            {
                // The search covered the area where the player was lost (stage 4g).
                var searched = StalkerPatrol.AreaAt(actions.PatrolAreas, memory.LastSeenPosition);
                state.EndSearch();
                if (searched != null) MarkChecked(searched, "search");
            }
        }
    }

    // ---------- Stun evade (2026-11-28) ----------
    // While hunting, when the player's beam lands on it from farther than the stun reaches, it may cut to the
    // side and come in from the flank. Running side-on it does not face the light, so it cannot be blinded
    // (stunFacingAngle); it can again once it turns in. Rolled once each time the beam lands, at most once
    // per evadeCooldown. Uses only what it senses: the beam on it, the player's seen position and facing.

    readonly System.Random evadeRng = new System.Random(0x3e7a);   // own generator: other random choices are not shifted
    bool evadeActive;
    Vector3 evadePoint;
    float evadeUntil;
    float lastEvadeTime = -999f;
    bool beamWasOn;

    // Returns whether it is evading this frame.
    bool UpdateEvade(StalkerPerception.PlayerPercept percept)
    {
        bool beamOn = sawThisFrame && percept.BeamOnMe;
        bool beamLanded = beamOn && !beamWasOn;
        beamWasOn = beamOn;

        if (evadeActive)
        {
            string end = state.IsAttacking ? "attack"
                : FlatDistanceTo(evadePoint) < 2f ? "reached"
                : EpisodeClock.Now > evadeUntil ? "timeout" : null;
            if (end == null) return true;
            evadeActive = false;
            RunLog.Event("stalker.evade_end").Str("reason", end).Send();
            return false;
        }

        if (!owner.canEvade || !beamLanded || state.IsAttacking) return false;
        float dist = FlatDistanceTo(memory.LastSeenPosition);   // seen this frame, so exact
        if (dist <= owner.stunMaxDistance || EpisodeClock.Now < lastEvadeTime + owner.evadeCooldown) return false;
        if (evadeRng.NextDouble() >= owner.evadeChance) return false;

        float randomSide = evadeRng.NextDouble() < 0.5 ? -1f : 1f;
        Vector3 player = memory.LastSeenPosition;
        float side = FlankSide(player, owner.transform.position, percept.PlayerFacing, randomSide);
        if (!actions.TryNavPoint(FlankPoint(player, owner.transform.position, side, owner.evadeSideDistance, owner.evadeApproachFraction), out Vector3 point)
            && !actions.TryNavPoint(FlankPoint(player, owner.transform.position, -side, owner.evadeSideDistance, owner.evadeApproachFraction), out point))
            return false;
        evadeActive = true;
        evadePoint = point;
        evadeUntil = EpisodeClock.Now + owner.evadeMaxTime;
        lastEvadeTime = EpisodeClock.Now;
        RunLog.Event("stalker.evade").Num("dist", dist).Str("side", side > 0f ? "right" : "left").Vec("to", point).Send();
        return true;
    }

    // Which way to cut (+1: the player's right as they look at it, -1: their left): away from the beam's
    // centre line, so it leaves the cone sooner. Right on the line it picks randomSide.
    public static float FlankSide(Vector3 player, Vector3 stalker, Vector3 beamForward, float randomSide)
    {
        Vector3 toStalker = stalker - player; toStalker.y = 0f;
        beamForward.y = 0f;
        if (beamForward.sqrMagnitude < 1e-6f) return randomSide;
        float lateral = Vector3.Dot(toStalker, Vector3.Cross(Vector3.up, beamForward.normalized));
        if (Mathf.Abs(lateral) < 0.5f) return randomSide;
        return lateral > 0f ? 1f : -1f;
    }

    // The flank point: approachFraction of the way out from the player towards it, sideDistance to the side.
    public static Vector3 FlankPoint(Vector3 player, Vector3 stalker, float side, float sideDistance, float approachFraction)
    {
        Vector3 toStalker = stalker - player; toStalker.y = 0f;
        float d = toStalker.magnitude;
        Vector3 dir = d > 1e-3f ? toStalker / d : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        return player + dir * (d * approachFraction) + right * (side * sideDistance);
    }

    // ---------- Passive (stalking from cover) ----------

    StalkerActionKind passiveMove;
    bool hasStand;
    Vector3 standPoint;
    float watchUntil;
    bool watchAfterWithdraw;   // watching from where it withdrew to (owner, 2026-12-09)
    float nextReplanTime;
    float lookedAtTimer;
    float lastWithdrawTime = -999f;
    float nextNoiseTime;
    int knownCandlesPlaced;
    float stalkSession = -1f;   // StalkStartTime of the stalk this brain has set up
    bool tracking;              // lost sight and sound: hurrying to where the player was heading
    Vector3 trackPoint;
    bool trackArrived;
    float unawareTimer;         // seen, and the player not looking at it (creep, 2026-11-27)
    bool creeping;

    // Called whenever stalking starts.
    void BeginStalking()
    {
        stalkSession = state.StalkStartTime;
        passiveMove = StalkerActionKind.Follow;
        neutralLead = StalkerActionKind.None;
        tracking = false;
        hasStand = false;
        lookedAtTimer = 0f;
        unawareTimer = 0f;
        creeping = false;
        nextReplanTime = 0f;
        nextNoiseTime = EpisodeClock.Now + Random.Range(owner.stalkNoiseCooldownMin, owner.stalkNoiseCooldownMax) * 0.5f;
        knownCandlesPlaced = RitualSite.Current != null ? RitualSite.Current.PlacedCount : 0;
    }

    void PassiveThink(StalkerPerception.PlayerPercept percept, bool perceived)
    {
        // A new stalk (from Neutral, from Active, or after a stun) starts fresh.
        if (state.StalkStartTime != stalkSession || passiveMove == StalkerActionKind.None) BeginStalking();
        Vector3 believed = memory.LastSeenPosition;
        float dist = FlatDistanceTo(believed);

        // Lost track: give up, search where it believed the player to be (D43), then patrol.
        if (EpisodeClock.Now - memory.LastSeenTime > owner.stalkLoseTime)
        {
            state.EndStalk("lost");
            passiveMove = StalkerActionKind.None;
            actions.ReleaseHold();
            StartNeutralSearch(believed, "stalk_lost");
            state.SetAction(StalkerMode.Neutral, StalkerActionKind.Search);
            actions.SearchStep(leadPoint, owner.neutralSearchRadius);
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
            if (EpisodeClock.Now - lastWithdrawTime < owner.lookedAgainWindow && Random.value < owner.lookedAgainStrikeChance)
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
        else if (!tracking && passiveMove != StalkerActionKind.Withdraw && EpisodeClock.Now - memory.LastSeenTime >= owner.trackDelay)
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

        // Creep (owner's request, 2026-11-27): watching the player while they do not look its way, it creeps in
        // until the close_unaware strike can fire (strikeRange). Being looked at withdraws it as before (above);
        // losing sight of them ends the creep. Without this, the follow band (20 to 35 m) kept it outside
        // strikeRange (15 m), so an unaware player standing near cover was only struck on patience.
        if (sawThisFrame) unawareTimer = percept.PlayerLooking ? 0f : unawareTimer + Time.deltaTime;
        else if (EpisodeClock.Now - memory.LastSeenTime > 1f) unawareTimer = 0f;
        if (!creeping && sawThisFrame && passiveMove != StalkerActionKind.Withdraw
            && unawareTimer >= owner.creepDelay && dist > owner.strikeRange)
        {
            creeping = true;
            actions.ReleaseHold();
            RunLog.Event("stalker.creep").Num("dist", dist).Send();
        }
        if (creeping)
        {
            if (unawareTimer <= 0f || passiveMove == StalkerActionKind.Withdraw)
                creeping = false;
            else
            {
                actions.WalkTo(believed, owner.creepSpeed);
                actions.Creeping = true;
                passiveMove = StalkerActionKind.Follow;
                state.SetAction(StalkerMode.Passive, passiveMove);
                return;
            }
        }

        switch (passiveMove)
        {
            case StalkerActionKind.Withdraw:
                if (!hasStand || actions.WalkTo(standPoint, owner.withdrawSpeed))
                {
                    // There: it stands and watches the player from its cover for a while instead of walking
                    // straight back in (owner, 2026-12-09: it looked like it spun around; scarier to watch).
                    passiveMove = StalkerActionKind.Watch;
                    watchUntil = EpisodeClock.Now + Random.Range(owner.watchTimeMin, owner.watchTimeMax);
                    watchAfterWithdraw = true;
                    hasStand = false;
                }
                break;

            case StalkerActionKind.Watch:
            case StalkerActionKind.MakeNoise:
                actions.HoldAndFace(believed);
                passiveMove = StalkerActionKind.Watch;
                if (EpisodeClock.Now >= nextNoiseTime && sawThisFrame && !percept.PlayerLooking && dist <= owner.stalkNoiseMaxDistance)
                {
                    actions.MakeStalkNoise();
                    RunLog.Event("stalker.stalk_noise").Num("dist", dist).Send();
                    nextNoiseTime = EpisodeClock.Now + Random.Range(owner.stalkNoiseCooldownMin, owner.stalkNoiseCooldownMax);
                    passiveMove = StalkerActionKind.MakeNoise;
                }
                bool outOfBand = watchAfterWithdraw
                    ? dist < owner.followMinDistance - 5f || dist > owner.withdrawDistance + 25f
                    : dist < owner.followMinDistance - 5f || dist > owner.followMaxDistance + 5f;
                if (EpisodeClock.Now >= watchUntil || outOfBand)
                {
                    watchAfterWithdraw = false;
                    passiveMove = StalkerActionKind.Follow;
                    hasStand = false;
                    actions.ReleaseHold();
                }
                break;

            default: // Follow
                passiveMove = StalkerActionKind.Follow;
                if (!hasStand || EpisodeClock.Now >= nextReplanTime) PlanFollow(believed);
                if (hasStand && actions.WalkTo(standPoint, owner.stalkSpeed))
                {
                    passiveMove = StalkerActionKind.Watch;
                    watchUntil = EpisodeClock.Now + Random.Range(owner.watchTimeMin, owner.watchTimeMax);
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
        Vector3? facing = EpisodeClock.Now - memory.LastSeenFacingTime < 10f ? memory.LastSeenFacing : (Vector3?)null;
        // Peek points: at a trunk's edge, so it can see the player from cover (watching from fully behind a
        // trunk would block its own view).
        hasStand = StalkerCover.TryFindStandPoint(believed, owner.transform.position, owner.followMinDistance, owner.followMaxDistance,
                                                  owner.followMaxHop, facing, owner.playerSeeAngle + 20f, false,
                                                  BodyRadius, actions.NavFilter, actions.ScratchPath, out standPoint,
                                                  peek: true, sightMask: owner.obstacleMask, eyeHeight: owner.EyeHeightWorld);
        nextReplanTime = EpisodeClock.Now + 2f;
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
        Vector3? facing = EpisodeClock.Now - memory.LastSeenFacingTime < 10f ? memory.LastSeenFacing : (Vector3?)null;
        // Behind a trunk or rock it can peek past, so it can watch the player from there (owner, 2026-12-09);
        // else fully behind cover as before; else it backs off in the open.
        hasStand = StalkerCover.TryFindStandPoint(believed, owner.transform.position, owner.withdrawDistance - 10f, owner.withdrawDistance + 10f,
                                                  60f, facing, owner.playerSeeAngle + 20f, true,
                                                  BodyRadius, actions.NavFilter, actions.ScratchPath, out standPoint,
                                                  peek: true, sightMask: owner.obstacleMask, eyeHeight: owner.EyeHeightWorld)
                   || StalkerCover.TryFindStandPoint(believed, owner.transform.position, owner.withdrawDistance - 10f, owner.withdrawDistance + 10f,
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
        watchAfterWithdraw = false;
        creeping = false;
        unawareTimer = 0f;
        lastWithdrawTime = EpisodeClock.Now;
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
        if (EpisodeClock.Now >= state.StalkStartTime + state.StalkPatience && EpisodeClock.Now - memory.LastSeenTime < 5f) return "patience";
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
                    .Num("age", float.IsNegativeInfinity(last) ? -1f : EpisodeClock.Now - last)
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
        memory.MarkAreaChecked(area.Id, EpisodeClock.Now);
        RunLog.Event("stalker.zone_checked").Str("zone", area.Id).Str("how", how).Send();
    }

    // ---------- Hiding spots (stage 4e) ----------

    // Run to the suspected spot's search point. Arriving there reveals a player hiding in it (perception);
    // if nobody was found, the spot is crossed off.
    void CheckSuspectedSpot()
    {
        HidingSpot spot = memory.SuspectedSpot;
        Vector3 point = actions.SearchPointFor(spot);
        bool passing = spot == passingSpot;
        if (passing) actions.WalkTo(point, owner.searchSpeed);   // a casual look on the way: it walks
        else actions.RunTo(point);

        Vector3 flat = point - owner.transform.position;
        flat.y = 0f;
        bool arrived = flat.magnitude <= owner.hidingSpotCheckDistance;
        if (arrived || (passing && EpisodeClock.Now > passingDeadline))
        {
            RunLog.Event("stalker.spot_checked").Str("spot", spot.Id).Bool("found", false).Bool("reached", arrived).Send();
            memory.SuspectedSpot = null;
            passingSpot = null;
            actions.ResetSearchTimer();
        }
    }

    // On patrol or searching (owner's to-do, 2026-11-27): a hiding spot within passingSpotRadius is rolled once
    // per pass, and with passingSpotChance it goes to look. It uses only where the spots are (map knowledge),
    // never whether the player is in one: arriving reveals a hidden player like any other check.
    // Its own random generator, so the other random choices (patrol, search points) are not shifted.
    readonly System.Random passingRng = new System.Random(0x5107);
    readonly System.Collections.Generic.Dictionary<HidingSpot, float> passingRolled = new System.Collections.Generic.Dictionary<HidingSpot, float>();
    HidingSpot passingSpot;
    float passingDeadline;

    void ConsiderPassingSpot()
    {
        if (memory.SuspectedSpot != null) return;
        passingSpot = null;
        if (owner.passingSpotChance <= 0f) return;
        foreach (var spot in HidingSpotRegistry.All)
        {
            if (spot == null || spot.FlatDistance(owner.transform.position) > owner.passingSpotRadius) continue;
            if (passingRolled.TryGetValue(spot, out float last) && EpisodeClock.Now < last + owner.passingSpotCooldown) continue;
            passingRolled[spot] = EpisodeClock.Now;
            if (passingRng.NextDouble() >= owner.passingSpotChance) continue;

            memory.SuspectedSpot = spot;
            passingSpot = spot;
            float dist = FlatDistanceTo(actions.SearchPointFor(spot));
            passingDeadline = EpisodeClock.Now + dist / Mathf.Max(0.5f, owner.searchSpeed) * 2f + 5f;
            RunLog.Event("stalker.passing_spot").Str("spot", spot.Id).Num("dist", dist).Send();
            return;
        }
    }

    // Endgame (D39): it runs all the way to the last pulse (or sighting) at hunt speed before it starts searching
    // there; outside the endgame this is always true.
    bool ReachedLastKnownInEndgame() =>
        !state.InEndgame || FlatDistanceTo(memory.LastSeenPosition) <= owner.endgameArriveDistance
        || EpisodeClock.Now > memory.LastSeenTime + owner.endgamePulseChaseLimit;

    float ChasePersistence => state.InEndgame ? Mathf.Max(owner.chasePersistence, owner.endgameChasePersistence) : owner.chasePersistence;

    // The closest hiding spot within maxDistance of a position, or null.
    static HidingSpot NearestSpot(Vector3 position, float maxDistance)
    {
        HidingSpot best = null;
        float bestDistance = maxDistance;
        foreach (var spot in HidingSpotRegistry.All)
        {
            if (spot == null) continue;
            float d = spot.FlatDistance(position);
            if (d <= bestDistance) { best = spot; bestDistance = d; }
        }
        return best;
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
        if (target != null && EpisodeClock.Now >= state.LastAttackTime + owner.attackCooldown && !state.IsAttacking)
        {
            float dist = perception.DistanceTo(target);
            if (dist <= owner.attackTriggerRange)
            {
                actions.StartAttack(target);
                state.LastAttackTime = EpisodeClock.Now;
            }
        }
    }
}
