using System;
using UnityEngine;
using UnityEngine.AI;

// The player bot's reactions to the Stalker (stage 6c, STAGE6_PLAN.md 3.4): stun, flee, hide and sneak, scored
// over the objectives (BotObjectives). It reads only what the bot perceived (BotMemory: where the Stalker was seen
// or heard, how it moved between sightings, what it sounded like; the hiding spots it has seen) and its own HUD
// state; never the Stalker's mode, target or memory.
//
// Imperfection (PROPOSED): a new sighting or sound changes what it does only after a reaction delay (0.2 to 0.6 s,
// drawn per percept), and the stun's aim wanders a little around the chest. The random draws come from the
// episode's seed, so episodes stay repeatable.
public class BotThreat
{
    // PROPOSED values.
    public float reactionMin = 0.2f, reactionMax = 0.6f;
    public float alertMin = 0.05f, alertMax = 0.15f;   // the delay when it already knows the Stalker is near (sensed
    public float alertTime = 3f;                       // within this many seconds): it is expecting it (2026-12-07)
    public float engageRange = 25f;            // hunting or coming this close, with battery: stand, light on, stun
    public float stunCloseRange = 10f;         // sensed this close (within closeAge): stun whatever it is doing
    public float closeAge = 4f;
    public float stunMinBattery = 25f;         // percent to try it with the light off (it switches on from 20 %)
    public float beamRange = 15f;              // how far the light stuns (the scene's stunMaxDistance)
    public float stunHoldTime = 1.0f;          // seconds of beam on it in view within beamRange: counted as stunned
    public float stunHoldClose = 0.5f;         // the same within stunCloseRange (the stun builds faster up close)
    public float stunCloseDistance = 6f;
    public float stunMargin = 0.2f;            // held this much longer than the game needs (UseStunRules)
    public float stunRetryTime = 6f;           // seconds after a stun before it stands to stun again
    public float fleeSeenRange = 30f;          // seen this close and coming, or hunting: run
    public float fleeSightRange = 40f;         // seen this close at all (in view now): run out of its sight (owner, 2026-12-06)
    public float fleeHeardRange = 25f;         // heard running this close: run
    public float fleeAfterStun = 9f;           // seconds it runs after a stun (the stun lasts about 7 s; 2026-12-07)
    public float avoidTime = 40f;              // seconds it keeps its objectives (and their way) away from where it
    public float avoidRadius = 60f;            // last sensed the Stalker: this far after a stun,
    public float dangerRadius = 50f;           // this far otherwise (BotObjectives.Avoid; owner, 2026-12-07)
    public float fleeClearDistance = 60f;      // after a stun it runs on until this far from the stun spot,
    public float fleeAfterStunMax = 16f;       // for at most this many seconds
    public float fleeTurnWeight = 6f;          // points per 45 degrees a flee point lies off the way it is running
    public float fleeCalmTime = 4f;            // seconds without seeing it or hearing it run before it stops running
    public float fleeDistance = 30f;           // how far ahead each flee leg goes
    // Breaking sight (runner, owner 2026-12-09): it cannot outrun the Stalker, so it loses it behind cover. Seen
    // within breakSightRange it walks (sprinting away in its sight makes it charge) to the nearest point a trunk or
    // rock hides from it; out of its sight it sprints on to the next such point away, again and again.
    public bool breakSight;
    public float breakSightRange = 40f;
    public float breakSightSearch = 25f;       // how far it looks for such a point
    public LayerMask Occluders;                 // set by PlayerBot
    public float approachSpeed = 3f;           // m/s towards the bot to count as coming
    public float huntingSpeed = 10f;           // m/s towards the bot: hunting
    public float hideSearchRange = 35f;        // hiding spots within this are considered
    public float hideMargin = 10f;             // the spot must be this much nearer to the bot than to the Stalker
    public float hideCalmTime = 20f;           // seconds hidden without a new percept before it comes out
    public float sneakSeenTime = 20f;          // seen within this many seconds: sneak (crouch, no sprint)
    public float sneakHeardTime = 12f;
    public float sneakRange = 60f;
    public float aimNoise = 0.4f;              // metres around the chest (less up close: scaled by distance / beamRange)
    public float backStep = 4f;                // stunning, it backs away this far at a time, eyes and light on it
    public float aimNoPredict = 8f;            // nearer than this it aims at where it is, not where it is going
    public bool useHiding = true;              // hides when out of its sight (off: runs instead; personas, stage 6d)
    public bool hideOnSense = false;
    // Seen stalking it within this range (m): it runs, breaking sight, instead of heading for a bush or sneaking on
    // (owner, 2026-12-12: going to a bush will not help once it watches). 0: off.
    public float runWhenSeenRange = 0f;
    // Hidden, and its last percept a sound this near (m): it stays this many seconds longer (owner, 2026-12-12).
    public float hideHeardNearRange = 30f, hideHeardNearExtra = 0f;           // hides at the first sign of it, where it would sneak (hider persona)
    // Every candle found (the endgame: the candles pulse and the Stalker hunts): no hiding or sneaking, and instead
    // of fleeing it sprints on to the circle or the truck; it still stuns (owner, 2026-12-09). Set by PlayerBot.
    public bool Endgame;
    // In the endgame it engages and stuns from at least this far (0: as usual; runner, owner 2026-12-09).
    public float endgameEngageRange, endgameStunCloseRange;
    public bool noHideWhenCharged = false;     // never hides while it comes at the bot or hunts it (hider; owner, 2026-12-08)
    public float crossingEscapeRange = 30f;    // fleeing, an uncrossed bridge or tunnel this close is used to escape

    public enum Kind { None, Sneak, Flee, Hide, Stun, Face }

    // The threat as the bot has taken it in (after the reaction delay).
    public struct Picture
    {
        public bool Known;
        public Vector3 Position;    // last seen or heard
        public float Age;
        public float Distance;
        public bool InView;
        public bool WasSeen;        // the newest percept is a sighting (else a sound)
        public bool Coming;         // seen moving towards the bot
        public bool Hunting;        // seen coming fast, or heard running or screaming
        public Vector3 Velocity;    // as last seen (zero if the newest percept is a sound)
    }

    public Picture Now { get; private set; }
    // The danger area: where it last sensed the Stalker, for avoidTime after that (wider just after a stun).
    public Vector3 AvoidPoint => avoidPoint;
    public float AvoidUntil => avoidUntil;
    public float AvoidRadius => avoidUntil - lastStunAt <= avoidTime + 0.01f ? avoidRadius : dangerRadius;
    // The way it is running (zero when not fleeing).
    public Vector3 FleeDirection => fleeDir;
    public float LastStunAt => lastStunAt;   // when it counted the Stalker as stunned (-infinity: never)

    System.Random rng = new System.Random(0);
    float acceptedSeenAt = float.NegativeInfinity, acceptedHeardAt = float.NegativeInfinity;
    float pendingSeenAt = float.NegativeInfinity, pendingHeardAt = float.NegativeInfinity;
    float seenUsableAt, heardUsableAt;
    bool viewAccepted;
    Vector3 seenPosition, seenVelocity, heardPosition;
    string heardKind = "";
    float heardDistance;

    float lastStunAt = float.NegativeInfinity;
    float fleeUntil = float.NegativeInfinity;
    float stunFleeUntil = float.NegativeInfinity;
    float beamTime, lastChooseAt = float.NegativeInfinity;
    Vector3 avoidPoint;
    float avoidUntil = float.NegativeInfinity;
    Vector3 fleeGoal;
    float fleeGoalAt = float.NegativeInfinity;
    Vector3 fleeDir, stunPoint;
    float lastFleeAt = float.NegativeInfinity;
    int hideSpot = -1;
    float hiddenSince = float.NegativeInfinity;
    Vector3 aimOffset;
    float aimAt = float.NegativeInfinity;

    public void Reset(int seed)
    {
        rng = new System.Random(unchecked(seed * 92821 + 7));
        acceptedSeenAt = acceptedHeardAt = pendingSeenAt = pendingHeardAt = float.NegativeInfinity;
        viewAccepted = false;
        heardKind = "";
        lastStunAt = fleeUntil = stunFleeUntil = fleeGoalAt = hiddenSince = aimAt = lastChooseAt = avoidUntil = lastFleeAt = float.NegativeInfinity;
        fleeDir = Vector3.zero;
        beamTime = 0f;
        hideSpot = -1;
        Now = default;
    }

    // The stun's rules as the player knows them (BotSenses: the light's reach, the beam time needed, faster up
    // close), plus a margin since the bot cannot read the stun meter (2026-12-07: the stun time became a setting
    // the owner tunes).
    public void UseStunRules(float reach, float time, float closeRange, float closeTime)
    {
        beamRange = reach;
        stunHoldTime = time + stunMargin;
        stunCloseDistance = closeRange;
        stunHoldClose = closeTime + stunMargin * 0.5f;
    }

    float Draw(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // The reaction delay: shorter when it sensed the Stalker a moment ago and is expecting it.
    float Delay(float now)
    {
        bool alert = now - Mathf.Max(acceptedSeenAt, acceptedHeardAt) < alertTime;
        return alert ? Draw(alertMin, alertMax) : Draw(reactionMin, reactionMax);
    }

    // Where the Stalker went after its last sighting (for aiming the light).
    static Vector3 Predict(Picture t) => t.Position + t.Velocity * Mathf.Min(t.Age, 0.5f);

    // Takes in what memory says, each new sighting or sound only after a reaction delay.
    public void Perceive(BotMemory m, Vector3 self, float now)
    {
        // A new sighting (after a gap) or a new sound starts a reaction delay; once it is over, every later update
        // of the same sighting is taken in at once (the bot is already looking at it).
        if (m.StalkerSeenAt > acceptedSeenAt)
        {
            if (viewAccepted && m.StalkerInView) Accept(m, now);
            else if (pendingSeenAt <= acceptedSeenAt) { pendingSeenAt = m.StalkerSeenAt; seenUsableAt = now + Delay(now); }
            else if (now >= seenUsableAt) Accept(m, now);
        }
        if (!m.StalkerInView) viewAccepted = false;
        if (m.StalkerHeardAt > acceptedHeardAt)
        {
            if (pendingHeardAt <= acceptedHeardAt) { pendingHeardAt = m.StalkerHeardAt; heardUsableAt = now + Delay(now); }
            if (now >= heardUsableAt)
            {
                acceptedHeardAt = m.StalkerHeardAt;
                heardPosition = m.StalkerHeardPosition;
                heardKind = m.StalkerHeardKind;
                heardDistance = m.StalkerHeardDistance;
            }
        }

        var p = new Picture();
        bool seen = !float.IsNegativeInfinity(acceptedSeenAt), heard = !float.IsNegativeInfinity(acceptedHeardAt);
        p.Known = seen || heard;
        if (p.Known)
        {
            bool useSeen = seen && (!heard || acceptedSeenAt >= acceptedHeardAt);
            p.Position = useSeen ? seenPosition : heardPosition;
            p.Age = now - (useSeen ? acceptedSeenAt : acceptedHeardAt);
            p.Distance = Flat(p.Position - self);
            p.InView = viewAccepted && m.StalkerInView;
            p.WasSeen = useSeen;
            Vector3 toSelf = self - seenPosition;
            toSelf.y = 0f;
            float closing = seen && now - acceptedSeenAt < 1.5f && toSelf.sqrMagnitude > 0.01f
                ? Vector3.Dot(seenVelocity, toSelf.normalized) : 0f;
            p.Coming = closing > approachSpeed;
            bool heardHunt = heard && now - acceptedHeardAt < 3f && (heardKind == "stalker_footstep_run" || heardKind == "stalker_scream");
            p.Hunting = closing > huntingSpeed || heardHunt;
            p.Velocity = useSeen && p.Age < 1.5f ? seenVelocity : Vector3.zero;
            // The danger area follows what it last sensed (a stun spot stays until something newer is sensed).
            float sensedAt = now - p.Age;
            if (sensedAt >= lastStunAt)
            {
                avoidPoint = p.Position;
                avoidUntil = Mathf.Max(sensedAt + avoidTime, lastStunAt + avoidTime);
            }
        }
        Now = p;
    }

    void Accept(BotMemory m, float now)
    {
        acceptedSeenAt = m.StalkerSeenAt;
        seenPosition = m.StalkerSeenPosition;
        seenVelocity = m.StalkerSeenVelocity;
        viewAccepted = m.StalkerInView;
    }

    // The reaction that overrides the objective now, if any. `objective` is what the objectives chose; Sneak only
    // modifies it (crouch, no sprint, light off by day). `findFlee` picks a flee point (NavMesh; null in tests).
    public Kind Choose(ref BotObjectives.Plan plan, BotMemory m, BotSenses.Self self, Vector3 position, float chestHeight, float daylightRange, float now, Func<Vector3, Vector3, Vector3, Vector3> findFlee)
    {
        var t = Now;
        bool ritualDone = self.RitualComplete;   // the Stalker is gone after the exorcism
        if (!t.Known || ritualDone) { hideSpot = -1; return Kind.None; }

        float dt = float.IsNegativeInfinity(lastChooseAt) ? 0f : Mathf.Clamp(now - lastChooseAt, 0f, 0.5f);
        lastChooseAt = now;

        // Just stunned it: run, and keep the objectives away from that spot for a while (owner, 2026-12-07: it
        // stayed near the stunned Stalker and was stalked to death).
        // It runs on until well clear of where it stunned it (2026-12-07: stopping 30 m on, the next goal took it back).
        // With every candle in hand (to the circle) or the ceremony over (to the truck) it uses the stun to sprint
        // there instead, past the Stalker if need be (2026-12-07: in the endgame each flight took it 60 m from the
        // circle and the next attack came before it got back).
        bool afterStun = now < stunFleeUntil || (now < lastStunAt + fleeAfterStunMax && Flat(position - stunPoint) < fleeClearDistance);
        // In the endgame only while the stun can still hold it: after that, close again, it must be able to stun
        // again (owner's replay 2026-12-09: it walked on with the Stalker recovered at its back and was caught).
        bool runOnAfterStun = Endgame ? now < lastStunAt + 5f
                                      : plan.Option == BotObjectives.Option.Place || plan.Option == BotObjectives.Option.Escape;
        if (afterStun && runOnAfterStun)
        {
            plan.Sprint = plan.SprintAlways = true;
            return Kind.None;
        }
        if (afterStun && !Endgame) return Flee(ref plan, m, position, t, daylightRange, now, findFlee, true);

        // On its way to a spot and the Stalker comes at it: hiding now would only corner it (owner, 2026-12-08).
        if (hideSpot >= 0 && (Endgame || !self.Hidden) && !HideAllowed(t)) { hideSpot = -1; hiddenSince = float.NegativeInfinity; }

        // Stand and stun: it is hunting or coming close, or it is right here, and the light can be used. Running
        // from a hunting Stalker fails (it is faster), so the bot turns, light on, and holds the beam on it (owner,
        // 2026-12-07: it took a hit before every stun).
        bool canLight = self.FlashlightOn ? self.Battery > 3f : self.Battery >= stunMinBattery;
        float closeRange = Endgame ? Mathf.Max(stunCloseRange, endgameStunCloseRange) : stunCloseRange;
        float engage = Endgame ? Mathf.Max(engageRange, endgameEngageRange) : engageRange;
        bool close = t.Distance <= closeRange && t.Age < closeAge;
        bool charging = (t.Hunting || t.Coming) && t.Age < 2.5f && t.Distance <= engage;
        // (Out of its view with a good hiding spot and it not yet close: slip away and hide instead.)
        bool hideFirst = HideAllowed(t) && !t.InView && t.Distance > 12f && PickHidingSpot(m, position, t.Position) >= 0;
        if (canLight && now - lastStunAt > stunRetryTime && (close || charging) && !hideFirst && hideSpot < 0)
        {
            // Up close it aims at where the Stalker is: the prediction (up to 0.5 s of a charge) overshot past the
            // bot and pulled the aim down to the ground (owner, 2026-12-08).
            Vector3 at = t.Distance < aimNoPredict ? t.Position : Predict(t);
            float d = Flat(at - position);
            bool beamOn = t.InView && d <= beamRange;
            beamTime = beamOn ? beamTime + dt : Mathf.Max(0f, beamTime - dt);
            if (beamTime >= (d <= stunCloseDistance ? stunHoldClose : stunHoldTime))
            {
                // Long enough in the beam: it is stunned. Run while it is.
                beamTime = 0f;
                lastStunAt = now;
                stunFleeUntil = now + fleeAfterStun;
                stunPoint = avoidPoint = t.Position;
                avoidUntil = now + avoidTime;
                if (plan.Option == BotObjectives.Option.Place || plan.Option == BotObjectives.Option.Escape)
                {
                    plan.Sprint = plan.SprintAlways = true;
                    return Kind.None;
                }
                return Flee(ref plan, m, position, t, daylightRange, now, findFlee, true);
            }
            if (now >= aimAt)
            {
                aimAt = now + 0.5f;
                aimOffset = new Vector3(Draw(-aimNoise, aimNoise), Draw(-aimNoise, aimNoise), Draw(-aimNoise, aimNoise));
            }
            // It backs away while it stuns, eyes and light on the Stalker (the driver walks relative to the view), so
            // it keeps it in view and in the beam instead of letting it close in (owner, 2026-12-08: standing still,
            // the Stalker got on top of it, out of its view, and hit it three times).
            plan = Hold(position);
            Vector3? back = BackStep(position, t.Position, backStep);
            if (back.HasValue) { plan.Goal = back.Value; plan.Arrive = 0.5f; }
            plan.Option = BotObjectives.Option.Stun;
            plan.HasLook = true;
            // Eyes and light on its chest all the way in, so the beam is on it the moment it comes in reach (the
            // stun needs 0.8 s of beam, 0.35 s within 6 m, and a charge covers 15 m in under a second). Tried and
            // dropped (2026-12-07, 32 episodes each): the beam kept low until in reach (it then saw the Stalker
            // late) and the light kept off by day until near reach (fewer stuns, more hits).
            plan.LookAt = at + Vector3.up * chestHeight + aimOffset * Mathf.Clamp(d / beamRange, 0.25f, 1f);
            plan.Light = BotObjectives.LightWish.On;
            return t.InView ? Kind.Stun : Kind.Face;
        }
        beamTime = 0f;

        // Hidden in a spot: stay still until nothing has been sensed for a while; bolt if it is on top of it.
        if (hideSpot >= 0)
        {
            var spot = FindSpot(m, hideSpot);
            bool bolt = t.InView && t.Distance < 6f && t.Coming;
            float calm = hideCalmTime + (!t.WasSeen && t.Distance <= hideHeardNearRange ? hideHeardNearExtra : 0f);
            if (spot != null && !bolt && !(self.Hidden && t.Age > calm && now - hiddenSince > calm))
            {
                if (self.Hidden && float.IsNegativeInfinity(hiddenSince)) hiddenSince = now;
                plan = GoHide(spot, position);
                return Kind.Hide;
            }
            hideSpot = -1;
            hiddenSince = float.NegativeInfinity;
            if (bolt) fleeUntil = now + fleeCalmTime;
        }

        // Flee: it is coming or hunting nearby, or it was just stunned.
        bool threatNear = (t.InView && t.Distance <= Mathf.Max(fleeSightRange, runWhenSeenRange)) ||
                          (t.Age < 1.5f && t.Distance <= fleeSeenRange && (t.Coming || t.Hunting)) ||
                          (t.Hunting && !t.InView && t.Age < 2f && t.Distance <= fleeHeardRange);
        if (threatNear) fleeUntil = Mathf.Max(fleeUntil, now + fleeCalmTime);
        if (Endgame && (now < fleeUntil || threatNear || (t.InView || t.Age < sneakSeenTime)))
        {
            plan.Sprint = true;
            plan.SprintAlways = threatNear;
            plan.Crouch = false;
            return Kind.None;
        }
        if (now < fleeUntil) return Flee(ref plan, m, position, t, daylightRange, now, findFlee, false);

        // Sneak: sensed recently and not far: carry on with the objective, crouched and quiet.
        bool recent = (t.InView || t.Age < (t.WasSeen ? sneakSeenTime : sneakHeardTime)) && t.Distance <= sneakRange;
        if (recent && plan.Option != BotObjectives.Option.Escape && plan.Option != BotObjectives.Option.Wait)
        {
            if (hideOnSense && HideAllowed(t))
            {
                int h = PickHidingSpot(m, position, t.Position);
                if (h >= 0)
                {
                    hideSpot = h;
                    plan = GoHide(FindSpot(m, h), position);
                    return Kind.Hide;
                }
            }
            plan.Crouch = true;
            plan.Sprint = false;
            // (Never dark with it close by: the light is its only defence.)
            if (daylightRange >= 40f && t.Distance > beamRange * 1.5f) plan.Light = BotObjectives.LightWish.Off;
            return Kind.Sneak;
        }
        return Kind.None;
    }

    // Run: hide if out of its sight with a good spot (not straight after a stun, when it is on top of it), else
    // through a crossing leading away, else to a flee point away from it.
    Kind Flee(ref BotObjectives.Plan plan, BotMemory m, Vector3 position, Picture t, float daylightRange, float now,
              Func<Vector3, Vector3, Vector3, Vector3> findFlee, bool afterStun)
    {
        if (HideAllowed(t) && !t.InView && !afterStun)
        {
            int h = PickHidingSpot(m, position, t.Position);
            if (h >= 0)
            {
                hideSpot = h;
                plan = GoHide(FindSpot(m, h), position);
                return Kind.Hide;
            }
        }
        if (breakSight && !afterStun && BreakSight(ref plan, position, t, daylightRange, now)) return Kind.Flee;

        // One way to run: kept for the whole flight, so it does not turn back over a rise (owner, 2026-12-07);
        // a new flight, or the Stalker now ahead, starts it again from straight away.
        Vector3 away = Away(position, t.Position);
        if (now - lastFleeAt > 3f || fleeDir == Vector3.zero || Vector3.Dot(fleeDir, away) < -0.2f) fleeDir = away;
        lastFleeAt = now;
        Vector3? crossing = CrossingEscape(m, position, t.Position);
        if (crossing.HasValue) fleeGoal = crossing.Value;
        else if (now - fleeGoalAt > 1.5f || Flat(fleeGoal - position) < 4f)
        {
            fleeGoal = findFlee != null ? findFlee(position, t.Position, fleeDir) : position + fleeDir * fleeDistance;
            fleeGoalAt = now;
            Vector3 way = fleeGoal - position; way.y = 0f;
            if (way.sqrMagnitude > 1f) fleeDir = Vector3.Slerp(fleeDir, way.normalized, 0.5f).normalized;
        }
        plan = new BotObjectives.Plan
        {
            Option = BotObjectives.Option.Flee, Target = -1, Goal = fleeGoal, Arrive = 2f, Sprint = true,
            SprintAlways = true, Light = daylightRange < 40f ? BotObjectives.LightWish.Auto : BotObjectives.LightWish.Off
        };
        return Kind.Flee;
    }

    bool SeenStalking(Picture t) => runWhenSeenRange > 0f && t.WasSeen && t.Age < 3f && t.Distance <= runWhenSeenRange;

    Vector3 sightBreakGoal;
    float sightBreakAt = float.NegativeInfinity;
    bool sightBreakSeen;

    // A leg of breaking sight; false (flee as usual) when there is no hidden point near.
    bool BreakSight(ref BotObjectives.Plan plan, Vector3 position, Picture t, float daylightRange, float now)
    {
        // It may see the bot while the bot does not see it (behind, or past a trunk): "seen" lasts 3 s.
        bool seenNear = (t.InView || t.Age < 3f) && t.Distance <= breakSightRange;
        bool arrived = Flat(sightBreakGoal - position) < 2.5f;
        if (now - sightBreakAt > 1f || arrived || seenNear != sightBreakSeen)
        {
            Vector3 away = Away(position, t.Position);
            if (!SightBreakPoint(position, t.Position, away, seenNear ? breakSightSearch * 0.6f : breakSightSearch, Occluders, out Vector3 p))
                return false;
            sightBreakGoal = p;
            sightBreakAt = now;
            sightBreakSeen = seenNear;
        }
        plan = new BotObjectives.Plan
        {
            Option = BotObjectives.Option.Flee, Target = -1, Goal = sightBreakGoal, Arrive = 1.5f,
            // Sprints only once a trunk or rock is between them (its eye to the bot's head), else walks.
            Sprint = !seenNear || Hidden(position, t.Position, Occluders),
            SprintAlways = !seenNear || Hidden(position, t.Position, Occluders),
            Light = daylightRange < 40f ? BotObjectives.LightWish.Auto : BotObjectives.LightWish.Off
        };
        return true;
    }

    static bool Hidden(Vector3 p, Vector3 threat, LayerMask occluders) =>
        Physics.Linecast(threat + Vector3.up * 3f, p + Vector3.up * 1.6f, occluders, QueryTriggerInteraction.Ignore);

    // The best nearby point the threat cannot see (eye height to the body, through occluders), not towards it,
    // reachable by a short path: nearer is better, farther from the threat and less of a turn too.
    public static bool SightBreakPoint(Vector3 from, Vector3 threat, Vector3 preferred, float search, LayerMask occluders, out Vector3 point)
    {
        point = default;
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, 3f, filter)) return false;
        var path = new NavMeshPath();
        float bestScore = float.MinValue;
        float fromThreat = Flat(from - threat);
        for (int ring = 1; ring <= 3; ring++)
        {
            float r = search * ring / 3f;
            for (int i = 0; i < 16; i++)
            {
                Vector3 dir = Quaternion.AngleAxis(i * 22.5f, Vector3.up) * preferred;
                if (!NavMesh.SamplePosition(from + dir * r, out NavMeshHit hit, 3f, filter)) continue;
                Vector3 p = hit.position;
                if (Flat(p - threat) < fromThreat - 2f) continue;           // not towards it
                Vector3 eye = threat + Vector3.up * 3f;
                if (!Physics.Linecast(eye, p + Vector3.up * 1.6f, occluders, QueryTriggerInteraction.Ignore)
                    || !Physics.Linecast(eye, p + Vector3.up * 0.9f, occluders, QueryTriggerInteraction.Ignore)) continue;
                if (!NavMesh.CalculatePath(start.position, p, filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                float length = 0f;
                for (int c = 1; c < path.corners.Length; c++) length += Vector3.Distance(path.corners[c - 1], path.corners[c]);
                if (length > r * 1.6f + 4f) continue;
                float score = -length + 0.5f * (Flat(p - threat) - fromThreat) - 4f * Vector3.Angle(dir, preferred) / 45f;
                if (score > bestScore) { bestScore = score; point = p; }
            }
        }
        return bestScore > float.MinValue;
    }

    // Fleeing by a crossing: on one already (stage 1), keep going to its far side unless the Stalker is nearer to
    // that side than the bot is; else an uncrossed one within crossingEscapeRange whose entrance is nearer to the
    // bot than to the Stalker and whose way leads away from it. Null if none.
    public Vector3? CrossingEscape(BotMemory m, Vector3 position, Vector3 threat)
    {
        foreach (var l in m.Landmarks)
            if (l.Crossed && l.Stage == 1 && !l.Visited && Flat(threat - l.FarSide) > Flat(position - l.FarSide)) return l.FarSide;
        Vector3? best = null;
        float bestDistance = crossingEscapeRange;
        Vector3 away = Away(position, threat);
        foreach (var l in m.Landmarks)
        {
            if (!l.Crossed || l.Visited || l.Stage != 0) continue;
            float d = Flat(l.Position - position);
            if (d > bestDistance || d + 5f > Flat(l.Position - threat)) continue;
            Vector3 beyond = l.HasPartner ? l.PartnerPosition : l.Position + (l.Position - position).normalized * 30f;
            Vector3 way = beyond - position; way.y = 0f;
            if (Vector3.Dot(way.normalized, away) < 0f) continue;
            best = l.Position;
            bestDistance = d;
        }
        return best;
    }

    // The nearest known hiding spot within hideSearchRange that is clearly nearer to the bot than to the threat.
    public int PickHidingSpot(BotMemory m, Vector3 position, Vector3 threat)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        foreach (var h in m.HidingSpots)
        {
            float d = Flat(h.Centre - position);
            if (d > hideSearchRange || d + hideMargin > Flat(h.Centre - threat)) continue;
            if (d < bestDistance) { bestDistance = d; best = h.Id; }
        }
        return best;
    }

    static BotMemory.SeenHidingSpot FindSpot(BotMemory m, int id)
    {
        foreach (var h in m.HidingSpots) if (h.Id == id) return h;
        return null;
    }

    BotObjectives.Plan GoHide(BotMemory.SeenHidingSpot spot, Vector3 position)
    {
        float d = Flat(spot.Centre - position);
        return new BotObjectives.Plan
        {
            Option = BotObjectives.Option.Hide, Target = spot.Id, Goal = spot.Centre, Arrive = 0.4f,
            Sprint = d > 10f, SprintAlways = d > 10f, Crouch = d < 4f, Light = BotObjectives.LightWish.Off
        };
    }

    bool HideAllowed(Picture t) => useHiding && !Endgame && !SeenStalking(t) && !(noHideWhenCharged && t.Age < 2f && (t.Coming || t.Hunting));

    static BotObjectives.Plan Hold(Vector3 position) =>
        new BotObjectives.Plan { Target = -1, Goal = position, Arrive = 100f };

    // A point `step` straight away from the threat, or up to 70 degrees to either side, that it can walk to in a
    // straight line on the NavMesh; null if none (or no NavMesh, as in the tests).
    static Vector3? BackStep(Vector3 position, Vector3 threat, float step)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        if (!NavMesh.SamplePosition(position, out NavMeshHit start, 2f, filter)) return null;
        Vector3 away = Away(position, threat);
        foreach (float angle in BackAngles)
        {
            Vector3 dir = Quaternion.AngleAxis(angle, Vector3.up) * away;
            if (!NavMesh.Raycast(start.position, start.position + dir * step, out _, filter)) return start.position + dir * step;
        }
        return null;
    }

    static readonly float[] BackAngles = { 0f, 35f, -35f, 70f, -70f };

    static Vector3 Away(Vector3 from, Vector3 threat)
    {
        Vector3 d = from - threat;
        d.y = 0f;
        return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // A point about `distance` away on the Humanoid NavMesh, away from the threat, preferring points the threat's
    // position has no clear line to (behind trees and rocks: the bot sees the cover, it does not know the Stalker's
    // sight). Only where a path really gets to: for a point it cannot reach, the end of the partial path counts instead
    // (2026-12-07: next to the Stalker's tunnel the point straight away lay beyond the tunnel mouth, the bot ran into a
    // pocket between two rocks and stayed there for 270 s, stunning the Stalker every 10 s). Directions round to the
    // side and back are tried too, with a penalty, so a cornered bot runs past the threat rather than into the wall.
    // `preferred`: the way it is already running; points off it score lower (fleeTurnWeight). Used by PlayerBot.
    public const float deadEndPenalty = 40f;

    // Whether from `p` it can go on about `distance` further roughly along `dir` (straight on, or 40 degrees
    // either side) by a walking path not much longer than the straight line.
    static bool WayOn(Vector3 p, Vector3 dir, float distance, NavMeshQueryFilter filter, NavMeshPath path)
    {
        for (int k = -1; k <= 1; k++)
        {
            Vector3 d = Quaternion.AngleAxis(k * 40f, Vector3.up) * dir;
            if (!NavMesh.SamplePosition(p + d * distance, out NavMeshHit on, 4f, filter)) continue;
            if (!NavMesh.CalculatePath(p, on.position, filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            float length = 0f;
            var c = path.corners;
            for (int j = 1; j < c.Length; j++) length += Vector3.Distance(c[j - 1], c[j]);
            if (length <= Vector3.Distance(p, on.position) * 2f + 5f) return true;
        }
        return false;
    }

    public static Vector3 FleePoint(Vector3 from, Vector3 threat, Vector3 preferred, float distance, float turnWeight, LayerMask occluders)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        Vector3 away = Away(from, threat);
        Vector3 best = from + away * distance;
        float bestScore = float.MinValue;
        bool onMesh = NavMesh.SamplePosition(from, out NavMeshHit start, 3f, filter)
                      || NavMesh.SamplePosition(from, out start, 12f, filter);
        var path = new NavMeshPath();
        for (int i = -7; i <= 7; i++)
        {
            Vector3 dir = Quaternion.AngleAxis(i * 25f, Vector3.up) * away;
            if (!NavMesh.SamplePosition(from + dir * distance, out NavMeshHit hit, 6f, filter)) continue;
            Vector3 p = hit.position;
            if (onMesh)
            {
                if (!NavMesh.CalculatePath(start.position, p, filter, path) || path.status == NavMeshPathStatus.PathInvalid
                    || path.corners.Length == 0) continue;
                if (path.status == NavMeshPathStatus.PathPartial) p = path.corners[path.corners.Length - 1];
            }
            float score = Flat(p - threat) - Mathf.Abs(i) * 2f;
            if (Flat(p - from) < distance * 0.5f) score -= 20f;
            // A dead end (the Stalker's cave, a rock pocket): no way on from there in the same direction.
            // (Owner's replay 2026-12-09: after a stun it fled into the den tunnel and was caught at the cave's end.)
            if (onMesh && !WayOn(p, dir, distance, filter, path)) score -= deadEndPenalty;
            Vector3 way = p - from; way.y = 0f;
            if (preferred.sqrMagnitude > 0.01f && way.sqrMagnitude > 1f) score -= turnWeight * Vector3.Angle(way, preferred) / 45f;
            Vector3 eyeThreat = threat + Vector3.up * 2f, eyeP = p + Vector3.up * 1.5f;
            if (Physics.Linecast(eyeThreat, eyeP, occluders, QueryTriggerInteraction.Ignore)) score += 15f;
            if (score > bestScore) { bestScore = score; best = p; }
        }
        return best;
    }
}
