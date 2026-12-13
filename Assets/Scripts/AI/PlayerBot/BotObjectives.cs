using System;
using System.Collections.Generic;
using UnityEngine;

// The player bot's objective loop (stage 6b, STAGE6_PLAN.md 3.4; reworked 2026-12-06, D48). A first-time player:
// it walks around the map looking, picks up the candles it sees, goes to lit lamps it sees and searches around
// them, places the candles once it has found the circle and as many as the circle takes, waits for the ceremony
// and drives off in the truck (a player would know to go to the truck after the ritual; it goes to the one it has
// seen). No reactions to the Stalker yet (step 6c adds sneak, flee, hide and stun as options scored against these).
//
// It reads only what the bot knows: its memory (what it has seen, where it has looked) and what the HUD shows
// (BotSenses.Self). Never where anything is that it has not seen, never the Stalker.
public class BotObjectives
{
    public enum Option { None, Explore, Lamp, Landmark, Collect, Place, Wait, Escape, Flee, Hide, Stun, LookAround, Check, Cover }
    public enum LightWish { Auto, On, Off }   // Auto: on in the dark, off by day (PlayerBot)

    // What to do now: the driver's goal and how to use it.
    public struct Plan
    {
        public Option Option;
        public int Target;            // the candle, lamp or explore cell, else -1
        public Vector3 Goal;
        public float Arrive;          // metres
        public bool HasLook;
        public Vector3 LookAt;
        public bool Scan;             // look around while walking (exploring)
        public bool Sprint;           // may sprint on long legs
        public bool SprintAlways;     // sprint whatever the distance (flee)
        public bool Crouch;           // hold Crouch (sneak, hide)
        public LightWish Light;
        public string Interact;       // the prompt to use, or null
        public bool Ahead;            // exploring toward open ground in sight (look-ahead), else a cell on the map
    }

    // PROPOSED values.
    public float checkTime = 2.5f;        // seconds close to a candle without the prompt before giving up on it
    public float checkDistance = 3f;
    public float giveUpTime = 90f;        // seconds an unreachable candle is skipped
    public float wideAfterExplored = 0.8f; // past this share of the map seen, search wide for the last unseen ground
    public float placeDistance = 2f;      // how close to the circle's centre to stand when placing
    public float lookNear = 8f;           // look at a candle, the circle or the truck from this close
    public float lookAroundTime = 4f;     // at the start: seconds to turn once on the spot, looking around
    // Look-ahead exploring (owner, 2026-12-07: "humans look ahead, turn left, see an open space and go there").
    public float aheadNear = 22f, aheadFar = 35f;   // how far ahead it looks for ground to walk to
    public float aheadCone = 60f;         // first within this of the way it is heading; then to the sides and back
    public float aheadStep = 15f;         // degrees between the directions it considers
    public float gainRadius = 25f;        // unseen ground counted around a point it could walk to
    public int minGain = 2;               // cells of unseen ground that make a point worth walking to
    public float turnCost = 3f;           // cells of unseen ground a 45-degree turn must win
    public float climbCost = 0.3f;        // cells per metre up
    public float lampGain = 6f;           // cells added around a lamp it reached (candles are near lamps)
    public float aheadHold = 5f;          // seconds a look-ahead point is kept before looking again
    public float detourFactor = 1.5f;     // a path longer than this times the straight distance (+5 m) is a detour
    // Its trail: points every trailStep metres along where it walked, the last trailLength of them; ground near
    // the trail it walked more than trailAge seconds ago counts as trailCost cells less.
    public float trailStep = 8f;
    public int trailLength = 60;
    public float trailRadius = 15f;
    public float trailAge = 15f;
    public float trailCost = 10f;
    public float checkGlimpseTime = 6f;   // seconds it spends lighting up a shape glimpsed in the dark
    public float glimpseIgnoreTime = 60f; // then, if still not made out, it leaves glimpses alone this long
    public float pocketRange = 40f;       // around a lit lamp it reached, an unseen spot this close, ahead or to the
    public float pocketAngle = 100f;      // side (degrees off the way it is heading), is looked behind first
    public float pathMargin = 10f;        // a way passing this much closer to the danger than it is now is blocked

    // The world, for look-ahead exploring (set by PlayerBot; null in tests: everything visible, straight paths).
    public Func<Vector3, Vector3, bool> SeesGround;       // from its position: is that ground in clear view
    public Func<Vector3, Vector3, float> PathLength;      // walking distance, or -1 if it cannot get there

    readonly Dictionary<int, float> skipCandleUntil = new Dictionary<int, float>();
    readonly HashSet<int> skipCells = new HashSet<int>();
    readonly List<Vector3> lampsReached = new List<Vector3>();
    float closeSince = -1f;
    int closeCandle = -1;
    int exploreCell = -1;
    Vector3 heading;
    Vector3 lastPosition;
    bool hasLastPosition;
    float lookAroundStart = -1f;
    bool lookedAround;
    Option lastOption = Option.None;
    Vector3 avoidPoint;
    float avoidRadius, avoidUntil = float.NegativeInfinity;
    float now;
    bool lastWide;
    bool exploreAhead;
    float aheadUntil, aheadRetryAt;
    readonly List<Vector3> trail = new List<Vector3>();
    readonly List<float> trailAt = new List<float>();
    float checkSince = -1f, glimpseIgnoreUntil;
    BotExploreMap walkMap;

    // After being dragged off and waking somewhere else: turn on the spot again, as at the start (owner, 2026-12-08).
    public void LookAroundAgain()
    {
        lookAroundStart = -1f;
        lookedAround = false;
    }

    public void Reset()
    {
        lookAroundStart = -1f;
        lookedAround = false;
        lastOption = Option.None;
        avoidUntil = float.NegativeInfinity;
        lastWide = false;
        skipCandleUntil.Clear();
        skipCells.Clear();
        closeSince = -1f;
        closeCandle = -1;
        exploreCell = -1;
        heading = Vector3.zero;
        hasLastPosition = false;
        exploreAhead = false;
        aheadUntil = aheadRetryAt = 0f;
        trail.Clear();
        trailAt.Clear();
        checkSince = -1f;
        glimpseIgnoreUntil = 0f;
    }

    public IReadOnlyList<Vector3> Trail => trail;

    // `facing`: the flat direction the player faces, used as the way ahead until it has walked somewhere (so at the
    // start it sets off the way it spawned looking, not back into the hills behind; owner, 2026-12-06).
    // The danger area: `radius` around `point` until `until` (where it last sensed the Stalker, wider after a stun;
    // BotThreat). Candles, lamps, landmarks and ground there wait, unless reaching them takes it farther from the
    // danger, and so does anything whose way passes closer to it than it is now (owner, 2026-12-07: after each stun
    // it ran 100 m, then explored ground 180 m off on the far side of the Stalker, and met it again, five times).
    public void Avoid(Vector3 point, float radius, float until)
    {
        avoidPoint = point;
        avoidRadius = radius;
        avoidUntil = until;
    }

    // For the debug view (PlayerBot.OnDrawGizmos).
    public Vector3 AvoidPoint => avoidPoint;
    public float AvoidRadiusNow => avoidRadius;
    public bool AvoidActive(float now) => now < avoidUntil;
    public IEnumerable<int> SkippedCells => skipCells;

    int NextAnywhere(BotExploreMap map, Vector3 position, Vector3 heading, IList<Vector3> lamps, bool wide)
    {
        int c = map.Next(position, heading, lamps, i => Blocked(position, map.Cells[i]), wide);
        return c >= 0 ? c : map.Next(position, heading, lamps, null, wide);
    }

    public bool Blocked(Vector3 from, Vector3 goal)
    {
        if (now >= avoidUntil) return false;
        float here = Flat(from - avoidPoint), there = Flat(goal - avoidPoint);
        if (there < avoidRadius && there < here + pathMargin) return true;
        return SegmentDistance(from, goal, avoidPoint) < Mathf.Min(avoidRadius, here - pathMargin);
    }

    static float SegmentDistance(Vector3 a, Vector3 b, Vector3 p)
    {
        a.y = b.y = p.y = 0f;
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(a + ab * t, p);
    }

    public Plan Choose(BotMemory memory, BotSenses.Self self, Vector3 position, float now, Vector3 facing = default)
    {
        this.now = now;
        // Back to exploring after anything else (a landmark, a candle, a lamp): pick the next ground from here, not
        // the target chosen before the detour (owner, 2026-12-06: over the bridge it went straight back to a cell
        // 300 m behind it).
        if (lastOption != Option.Explore) exploreCell = -1;
        var chosen = ChooseFrom(memory, self, position, now, facing);
        lastOption = chosen.Option;
        return chosen;
    }

    Plan ChooseFrom(BotMemory memory, BotSenses.Self self, Vector3 position, float now, Vector3 facing)
    {
        var plan = new Plan { Option = Option.None, Target = -1 };
        walkMap = memory.Explored;
        UpdateHeading(position);
        if (heading == Vector3.zero)
        {
            facing.y = 0f;
            if (facing.sqrMagnitude > 1e-4f) heading = facing.normalized;
        }

        // At the start: one turn on the spot, looking around, as a new player gets their bearings (owner,
        // 2026-12-06: it saw only what was ahead, so the nearest ground it had not seen was behind it and it walked
        // back into the hills). Only when the caller gives the way it faces (the bot does; tests mostly do not).
        if (!lookedAround && facing != default && heading != Vector3.zero)
        {
            if (lookAroundStart < 0f) lookAroundStart = now;
            float f = (now - lookAroundStart) / lookAroundTime;
            if (f < 1f)
            {
                plan.Option = Option.LookAround;
                plan.Goal = position;
                plan.Arrive = 100f;
                plan.HasLook = true;
                // Ahead a quarter turn further each quarter of the time, ending facing ahead again.
                plan.LookAt = position + Vector3.up * 1.5f + Quaternion.AngleAxis(360f * Mathf.Min(1f, f + 0.25f), Vector3.up) * heading * 20f;
                return plan;
            }
            lookedAround = true;
        }

        // Ceremony over: drive off in the truck it has seen (else look for it).
        if (self.RitualComplete && memory.TruckSeen)
        {
            plan.Option = Option.Escape;
            plan.Goal = memory.TruckPosition;
            plan.Arrive = 0.5f;   // keep closing in until the prompt shows
            plan.Sprint = true;
            plan.Interact = "truck";
            LookIfNear(ref plan, memory.TruckPosition + Vector3.up, position);
            return plan;
        }

        // Every candle on the circle: the ceremony runs; wait by it.
        if (!self.RitualComplete && memory.RitualSeen && memory.RitualSlots > 0 && self.CandlesPlaced >= memory.RitualSlots)
        {
            plan.Option = Option.Wait;
            plan.Goal = position;
            plan.Arrive = 100f;
            plan.HasLook = true;
            plan.LookAt = memory.RitualPosition + Vector3.up * 1.5f;
            return plan;
        }

        // A big shape glimpsed in the dark (the truck): stop, light on, look at it; if the light does not reach,
        // walk towards it while looking (owner, 2026-12-07: "if it sees something in the dark it shines its
        // flashlight on it"). Given up after checkGlimpseTime.
        if (!memory.TruckSeen && memory.HasGlimpse && now >= glimpseIgnoreUntil && now - memory.GlimpseAt < checkGlimpseTime)
        {
            if (checkSince < 0f) checkSince = now;
            if (now - checkSince < checkGlimpseTime)
            {
                Vector3 g = memory.GlimpsePosition;
                plan.Option = Option.Check;
                plan.Goal = g;
                plan.Arrive = now - checkSince < 1.5f ? 100f : BotSenses.LandmarkNearRange * 0.8f;   // look first, then go
                plan.HasLook = true;
                plan.LookAt = g + Vector3.up;
                plan.Light = LightWish.On;
                return plan;
            }
            glimpseIgnoreUntil = now + glimpseIgnoreTime;
        }
        checkSince = -1f;

        if (!self.RitualComplete)
        {
            int collect = NearestCandle(memory, position, now);
            if (collect >= 0 && WatchCheck(collect, Flat(memory.FindCandle(collect).Position - position), now))
                collect = NearestCandle(memory, position, now);

            // Carrying as many as the circle takes (or with nothing left to look over): to the circle.
            bool allFound = memory.RitualSlots > 0 && self.CandlesCarried + self.CandlesPlaced >= memory.RitualSlots;
            bool nothingLeft = collect < 0 && memory.Explored != null && memory.Explored.CoveredFraction >= 0.999f;
            if (memory.RitualSeen && self.CandlesCarried > 0 && (allFound || nothingLeft))
            {
                plan.Option = Option.Place;
                plan.Goal = memory.RitualPosition;
                plan.Arrive = placeDistance;
                plan.Sprint = true;
                plan.Interact = "ritual_site";
                LookIfNear(ref plan, memory.RitualPosition, position);
                return plan;
            }

            if (collect >= 0)
            {
                Vector3 p = memory.FindCandle(collect).Position;
                plan.Option = Option.Collect;
                plan.Target = collect;
                plan.Goal = p;
                plan.Arrive = 0.6f;
                plan.Sprint = true;   // the driver sprints only on long legs (BotDriver.sprintMinDistance)
                plan.Interact = "candle";
                LookIfNear(ref plan, p + Vector3.up * BotSenses.CandleLookHeight, position);
                return plan;
            }

            // Halfway over a bridge or through a tunnel it has not crossed before: finish crossing before anything
            // but a candle it has seen or the circle (owner, 2026-12-06; the candle first since 2026-12-07: in the
            // Stalker's tunnel it stood by a candle without picking it up, set on getting through).
            foreach (var l in memory.Landmarks)
                if (l.Crossed && l.Stage == 1 && !l.Visited)
                {
                    plan.Option = Option.Landmark;
                    plan.Target = l.Id;
                    plan.Goal = l.FarSide;
                    plan.Arrive = BotSenses.LandmarkCrossReach * 0.5f;
                    plan.Sprint = true;
                    return plan;
                }

            // A lit lamp it has seen and not been under yet: go and look around it.
            var lamp = NearestLamp(memory, position);
            if (lamp != null)
            {
                plan.Option = Option.Lamp;
                plan.Target = lamp.Id;
                plan.Goal = lamp.Position;
                plan.Arrive = BotSenses.LampReachRange * 0.5f;
                plan.Scan = true;
                plan.Sprint = true;
                return plan;
            }
        }

        // A landmark it has seen and not been to (a bridge, a tunnel...): a new player goes to look (owner, 2026-12-06).
        if (!self.RitualComplete)
        {
            BotMemory.SeenLandmark mark = null;
            float best = float.MaxValue;
            foreach (var l in memory.Landmarks)
            {
                if (l.Visited || Blocked(position, l.Position)) continue;
                float d = Flat(l.Position - position);
                if (d < best) { best = d; mark = l; }
            }
            if (mark != null)
            {
                // Bridges and tunnels: to it, then through to the far side. Anything else: pass close by, looking at it.
                plan.Option = Option.Landmark;
                plan.Target = mark.Id;
                plan.Sprint = true;
                if (mark.Crossed)
                {
                    plan.Goal = mark.Stage == 0 ? mark.Position : mark.FarSide;
                    plan.Arrive = BotSenses.LandmarkCrossReach * 0.5f;
                    plan.Scan = mark.Stage == 0;
                }
                else if (Flat(mark.SightPoint - mark.Position) > 5f)
                {
                    // A visit point away from the landmark (into a cave, round a building): walk right up to it,
                    // looking ahead and around, not back at the landmark (owner, 2026-12-09: it walked into the den
                    // cave staring back at the mouth and stopped 11 m short of the candle at the back).
                    plan.Goal = mark.Position;
                    plan.Arrive = 3f;
                    plan.Scan = true;
                }
                else
                {
                    plan.Goal = mark.Position;
                    plan.Arrive = BotSenses.LandmarkPassRange * 0.6f;
                    plan.HasLook = best <= BotSenses.LandmarkPassRange * 2f;
                    plan.LookAt = mark.SightPoint;
                    plan.Scan = !plan.HasLook;
                }
                return plan;
            }
        }

        // The ceremony is over and it has not seen the truck: first to a light it has seen and not been to (a lamp
        // at the end of the road; owner, 2026-12-07: it had seen that lamp before the ritual and then searched
        // 100 s elsewhere, since landmarks were left alone after the ritual).
        if (self.RitualComplete && !memory.TruckSeen)
        {
            BotMemory.SeenLandmark light = null;
            float best = float.MaxValue;
            foreach (var l in memory.Landmarks)
            {
                if (!l.Lit || l.Visited) continue;
                float d = Flat(l.Position - position);
                if (d < best) { best = d; light = l; }
            }
            if (light != null)
            {
                plan.Option = Option.Landmark;
                plan.Target = light.Id;
                plan.Goal = light.Position;
                plan.Arrive = BotSenses.LandmarkPassRange * 0.6f;
                plan.Sprint = true;
                plan.Scan = true;
                return plan;
            }
        }

        // Walk on to ground it has not looked over.
        var map = memory.Explored;
        if (map == null || map.Cells.Count == 0) return plan;
        // The ceremony is over and it has not seen the truck: search wide for the way out (owner, 2026-12-07).
        // Most of the map seen and still searching: head for the largest unseen stretch, not the nearest gap (80%, owner 2026-12-08:
        // at 92% seen it wandered known zones for 16 minutes while the last candle lay in the one corner it skipped).
        bool wide = (self.RitualComplete && !memory.TruckSeen) || map.CoveredFraction >= wideAfterExplored;
        if (wide != lastWide) { exploreCell = -1; lastWide = wide; }
        if (exploreCell >= 0 && Blocked(position, map.Cells[exploreCell])) exploreCell = -1;
        var lamps = memory.LampsReached(lampsReached);

        // Look ahead: open ground in sight, ahead first, with unseen ground around it (not in a wide search).
        if (!wide)
        {
            // Around a lit lamp it reached (candles lie near lamps), an unseen spot right by it, ahead or to the side
            // (behind a building, a rock, a hollow): it goes and looks (2026-12-07: walking only to ground in sight it
            // passed 10 m from a candle tucked away and never saw it; owner: only around the lit lanterns).
            bool pocketNow = exploreCell >= 0 && !exploreAhead && IsPocket(map, exploreCell, position, lamps);
            if (!pocketNow)
            {
                int pocket = NearPocket(map, position, lamps);
                if (pocket >= 0) { exploreCell = pocket; exploreAhead = false; pocketNow = true; }
            }
            bool keep = pocketNow || (exploreCell >= 0 && exploreAhead && now < aheadUntil && Flat(map.Cells[exploreCell] - position) > 5f
                        && map.UncoveredNear(map.Cells[exploreCell], gainRadius) >= minGain);
            if (!keep && (exploreAhead || now >= aheadRetryAt))
            {
                if (exploreAhead) exploreCell = -1;
                int c = LookAhead(map, position, lamps);
                if (c >= 0) { exploreCell = c; exploreAhead = true; aheadUntil = now + aheadHold; }
                else { exploreAhead = false; aheadRetryAt = now + 1f; }   // nothing in sight: a map cell, look again soon
            }
        }
        else exploreAhead = false;

        // Else a cell on the map: the nearest unseen ground, ahead and low preferred.
        if (!exploreAhead)
        {
            if (exploreCell < 0 || map.IsCovered(exploreCell) || (wide && map.IsWalked(exploreCell)) || skipCells.Contains(exploreCell))
                exploreCell = map.Next(position, heading, lamps, c => skipCells.Contains(c) || Blocked(position, map.Cells[c]), wide);
            if (exploreCell < 0)   // nothing outside the danger: it still has to go somewhere
                exploreCell = map.Next(position, heading, lamps, c => skipCells.Contains(c), wide);
            if (exploreCell < 0)
            {
                // Everything looked over that it can reach. First try again the ground it gave up on, then look again
                // at what it saw only from afar, and only then at everything (owner, 2026-12-09: forgetting it all at
                // 84 % cost it the last 7 minutes).
                skipCells.Clear();
                exploreCell = NextAnywhere(map, position, heading, lamps, wide);
                if (exploreCell < 0 && map.ForgetFar() > 0) exploreCell = NextAnywhere(map, position, heading, lamps, wide);
                if (exploreCell < 0)
                {
                    map.ForgetAll();
                    exploreCell = NextAnywhere(map, position, heading, lamps, wide);
                }
                if (exploreCell < 0) return plan;
            }
        }
        plan.Option = Option.Explore;
        plan.Target = exploreCell;
        plan.Goal = map.Cells[exploreCell];
        plan.Ahead = exploreAhead;
        plan.Arrive = exploreAhead ? 4f : 2f;
        plan.Scan = true;
        // Walking while it searches; crossing to new ground far away it may sprint (owner, 2026-12-06).
        plan.Sprint = true;
        return plan;
    }

    // Look-ahead exploring: the point 22 or 35 m off, within 60 degrees of the way it is heading (else to the sides
    // and back), that it can see and walk to without a detour, with the most unseen ground around it, less for
    // turning, climbing and ground by its own trail. -1 if none is worth it.
    int LookAhead(BotExploreMap map, Vector3 position, IList<Vector3> lamps)
    {
        Vector3 fwd = heading == Vector3.zero ? Vector3.forward : heading;
        int best = -1;
        float bestScore = float.MinValue;
        for (int pass = 0; pass < 2 && best < 0; pass++)
            for (float a = -180f + aheadStep; a <= 180f; a += aheadStep)
            {
                bool inCone = Mathf.Abs(a) <= aheadCone + 0.01f;
                if (inCone != (pass == 0)) continue;
                Vector3 dir = Quaternion.AngleAxis(a, Vector3.up) * fwd;
                foreach (float d in new[] { aheadFar, aheadNear })
                {
                    int c = map.CellAt(position + dir * d);
                    if (c < 0 || skipCells.Contains(c)) continue;
                    Vector3 p = map.Cells[c];
                    float straight = Flat(p - position);
                    if (straight < aheadNear * 0.6f || Blocked(position, p)) continue;
                    float gain = map.UncoveredNear(p, gainRadius);
                    if (gain < minGain) continue;   // (the lamp bonus only adds to real unseen ground: 2026-12-07,
                                                    // without this it circled a camp lantern for 100 s)
                    if (lamps != null)
                        foreach (var lamp in lamps)
                            if (Flat(p - lamp) <= map.lampSearchRadius) { gain += lampGain; break; }
                    float score = gain - turnCost * Mathf.Abs(a) / 45f - climbCost * Mathf.Max(0f, p.y - position.y);
                    if (NearTrail(p)) score -= trailCost;
                    if (score <= bestScore) continue;
                    if (SeesGround != null && !SeesGround(position, p)) continue;
                    if (PathLength != null)
                    {
                        float walk = PathLength(position, p);
                        if (walk < 0f || walk > straight * detourFactor + 5f) continue;
                    }
                    best = c;
                    bestScore = score;
                }
            }
        return best;
    }

    readonly List<int> pocketScratch = new List<int>();

    // An unseen cell within pocketRange and pocketAngle of the way it is heading, near a lamp it reached.
    bool IsPocket(BotExploreMap map, int c, Vector3 position, IList<Vector3> lamps)
    {
        if (map.IsCovered(c) || skipCells.Contains(c) || lamps == null) return false;
        Vector3 p = map.Cells[c], d = p - position;
        d.y = 0f;
        if (d.magnitude > pocketRange) return false;
        if (heading != Vector3.zero && d.sqrMagnitude > 0.01f && Vector3.Angle(heading, d) > pocketAngle) return false;
        foreach (var lamp in lamps)
            if (Flat(p - lamp) <= map.lampSearchRadius) return true;
        return false;
    }

    // The nearest such cell that it can walk to without a detour, or -1.
    int NearPocket(BotExploreMap map, Vector3 position, IList<Vector3> lamps)
    {
        if (lamps == null || lamps.Count == 0) return -1;
        map.CellsNear(position, pocketRange, pocketScratch);
        int best = -1;
        float bestScore = float.MaxValue;
        foreach (int c in pocketScratch)
        {
            if (!IsPocket(map, c, position, lamps)) continue;
            Vector3 d = map.Cells[c] - position;
            d.y = 0f;
            float angle = heading == Vector3.zero || d.sqrMagnitude < 0.01f ? 0f : Vector3.Angle(heading, d);
            float score = d.magnitude * (1f + angle / 180f) + map.climbWeight * Mathf.Max(0f, map.Cells[c].y - position.y);
            if (score >= bestScore || Blocked(position, map.Cells[c])) continue;
            if (PathLength != null)
            {
                float walk = PathLength(position, map.Cells[c]);
                if (walk < 0f || walk > d.magnitude * detourFactor + 5f) continue;
            }
            best = c;
            bestScore = score;
        }
        return best;
    }

    bool NearTrail(Vector3 p)
    {
        for (int i = 0; i < trail.Count; i++)
            if (now - trailAt[i] > trailAge && Flat(p - trail[i]) < trailRadius) return true;
        return false;
    }

    // The driver could not reach the target: skip it (a candle for a while, an explore cell for good, a lamp is
    // treated as reached).
    public void GiveUp(BotMemory memory, Option option, int target, float now)
    {
        if (target < 0) return;
        if (option == Option.Collect) skipCandleUntil[target] = now + giveUpTime;
        else if (option == Option.Explore) { skipCells.Add(target); if (exploreCell == target) exploreCell = -1; }
        else if (option == Option.Lamp) memory.GiveUpLamp(target);
        else if (option == Option.Landmark) memory.GiveUpLandmark(target);
    }

    // Exploring that got nowhere for long (2026-12-12: a Sneaker climbed and slid back on a steep hill west of the
    // camp for 13 minutes, each new look-ahead point a little different, so the driver never gave up): every cell
    // within `radius` of the goal is skipped, as given-up cells are. Returns how many.
    public int SkipAround(BotExploreMap map, Vector3 goal, float radius)
    {
        int n = 0;
        for (int c = 0; c < map.Cells.Count; c++)
            if (Flat(map.Cells[c] - goal) <= radius && skipCells.Add(c)) n++;
        exploreCell = -1;
        exploreAhead = false;
        return n;
    }

    void LookIfNear(ref Plan plan, Vector3 point, Vector3 position)
    {
        plan.HasLook = Flat(point - position) <= lookNear;
        plan.LookAt = point;
    }

    // The direction it has been walking (for exploring ahead rather than back).
    void UpdateHeading(Vector3 position)
    {
        if (hasLastPosition)
        {
            Vector3 d = position - lastPosition;
            d.y = 0f;
            if (d.magnitude < 0.5f) return;
            heading = d.normalized;
        }
        lastPosition = position;
        hasLastPosition = true;
        if (trail.Count == 0 || Flat(position - trail[trail.Count - 1]) >= trailStep)
        {
            walkMap?.Walk(position);
            trail.Add(position);
            trailAt.Add(now);
            if (trail.Count > trailLength) { trail.RemoveAt(0); trailAt.RemoveAt(0); }
        }
    }

    // Close to a candle for checkTime without being able to pick it up: skip it for a while. Returns true when it
    // gave up on it now.
    bool WatchCheck(int candle, float distance, float now)
    {
        if (distance > checkDistance) { if (closeCandle == candle) closeSince = -1f; return false; }
        if (closeCandle != candle || closeSince < 0f) { closeCandle = candle; closeSince = now; return false; }
        if (now - closeSince < checkTime) return false;
        skipCandleUntil[candle] = now + giveUpTime;
        closeSince = -1f;
        return true;
    }

    int NearestCandle(BotMemory memory, Vector3 position, float now)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        foreach (var c in memory.Candles)
        {
            if (c.Gone || (skipCandleUntil.TryGetValue(c.Id, out float until) && now < until) || Blocked(position, c.Position)) continue;
            float d = Flat(c.Position - position);
            if (d < bestDistance) { best = c.Id; bestDistance = d; }
        }
        return best;
    }

    BotMemory.SeenLamp NearestLamp(BotMemory memory, Vector3 position)
    {
        BotMemory.SeenLamp best = null;
        float bestDistance = float.MaxValue;
        foreach (var l in memory.Lamps)
        {
            if (l.Reached || Blocked(position, l.Position)) continue;
            float d = Flat(l.Position - position);
            if (d < bestDistance) { best = l; bestDistance = d; }
        }
        return best;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
}
