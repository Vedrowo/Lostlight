using UnityEngine;
using UnityEngine.AI;

// The player bot (stage 6, D3, D11, D47; Documentation/STAGE6_PLAN.md). On the Player, added at runtime.
// Layers like the Stalker's: senses (BotSenses, BotSight), memory (BotMemory), and from step 6b on, decisions and
// the driver that turns them into input. The bot only ever plays through an IPlayerInputSource.
//
// Step 6a: senses and memory, with a debug overlay and gizmos, so what the bot perceives can be checked against
// what a person sees. Observing only, it changes nothing in the game: it only looks (raycasts) and listens.
// Lostlight > Player Bot > Show Bot Senses adds it to the player in Play mode while you play yourself.
// Step 6b: with `drive` on it plays: it is the player's input source (PlayerInputRouter.SetSource), and each frame
// it senses (every senseInterval), chooses an objective (BotObjectives, every decideInterval) and drives
// (BotDriver), all inside ReadFrame, so the frame's input follows from what it perceived that frame.
// Reworked 2026-12-06 (D48): it plays as a first-time player, knowing nothing of where things are; it walks the
// map looking around and finds the candles, lamps, circle and truck by seeing them.
// Step 6c: reactions to the Stalker (BotThreat: stun, flee, hide, sneak) override or modify the objective, after a
// human reaction delay.
[DisallowMultipleComponent]
public class PlayerBot : MonoBehaviour, IEpisodeReset, IPlayerInputSource
{
    [Tooltip("Seconds between looks and listens (PROPOSED).")]
    public float senseInterval = 0.1f;
    [Tooltip("Seconds between choices of what to do (PROPOSED).")]
    public float decideInterval = 0.25f;
    [Tooltip("Play the game (the player's input source); off: observe only.")]
    public bool drive;
    [Tooltip("Draw what the bot perceives on screen (Editor and development builds).")]
    public bool showOverlay = true;
    [Tooltip("Daylight range (m) below which the bot wants its flashlight on (PROPOSED).")]
    public float lightBelowRange = 40f;
    [Tooltip("Battery percent above which the bot switches the light on (the battery's relight level is 20 %).")]
    public float lightOnAbove = 21f;
    [Tooltip("In the dark it keeps this much battery for a stun: off below it, on again from lightReserve + 20 (PROPOSED).")]
    public float lightReserve = 30f;
    [Tooltip("Persona applied at start (BotPersona, stage 6d): runner, sneaker, hider, fighter or balanced.")]
    public string persona = BotPersona.Balanced;
    [Tooltip("Sprint only fleeing, taking the candles to the circle or going to the truck (hider persona).")]
    public bool sprintOnlyUrgent;
    // On walks it sprints only when it knows the Stalker is far (sensed within the last sprintSafeAge seconds,
    // more than sprintSafeRange away); else it walks, to keep quiet (runner, owner 2026-12-09).
    public bool sprintOnlyWhenSafe;
    // Crouches (for its sneak rules) only with no cover within crouchCoverRange; near cover it walks upright, still
    // quiet (sneaker, owner 2026-12-12).
    public bool crouchOnlyInOpen;
    public float crouchCoverRange = 8f;
    // On walks it goes from tree to rock to bush along the way instead of straight lines, without stopping
    // (sneaker, owner 2026-12-12): each leg to cover within coverRouteRange that brings it nearer the goal.
    public float coverRouteRange = 0f, coverRouteDetour = 8f;
    Vector3 routePoint, routeGoal; bool hasRoutePoint; float routeSince;
    public float sprintSafeRange = 80f, sprintSafeAge = 60f;
    [Tooltip("Walking with this share or more of the ground within sneakUnexploredRadius unseen, it crouches (0: never).")]
    public float sneakUnexploredShare;
    public float sneakUnexploredRadius = 30f;
    [Tooltip("Looks left and right on every walk with nothing to look at, not only while exploring.")]
    public bool scanAlways;
    [Tooltip("Walking with daylight range below this (m), it crouches, also with no sign of the Stalker (0: never; sneaker).")]
    public float crouchBelowRange;
    [Tooltip("Walking, it goes from hiding spot to hiding spot within this range (m) and pauses in each (0: never; hider).")]
    public float coverHopRange;
    [Tooltip("A hiding spot is taken on the way only if it adds at most this much (m) to the walk.")]
    public float coverHopDetour = 12f;
    [Tooltip("Seconds it stays in a hiding spot on the way, looking around.")]
    public float coverPause = 3f;
    [Tooltip("Seconds before it stops again in the same hiding spot on the way.")]
    public float coverRevisit = 90f;

    [Tooltip("After picking up a candle (the pickup is heard), it hides in the nearest known spot within this range (m) and stays coverPauseAfterPickup seconds (0: never; hider).")]
    public float hideAfterPickupRange;
    public float coverPauseAfterPickup = 20f;
    [Tooltip("After picking up a candle, it walks crouched, without sprinting and with the light off, for this many seconds (0: never; sneaker).")]
    public float sneakAfterPickup;

    int coverSpot = -1;
    float coverPauseUntil = -1f, coverSince, coverPauseLength = -1f;
    int lastCandleCount;
    float pickedUpAt = float.NegativeInfinity;
    bool hideForPickup;
    readonly System.Collections.Generic.Dictionary<int, float> coverLeftAt = new System.Collections.Generic.Dictionary<int, float>();

    public BotMemory Memory { get; } = new BotMemory();
    public BotSenses Senses { get; private set; }
    public BotObjectives Objectives { get; } = new BotObjectives();
    public BotDriver Driver { get; private set; }
    public BotObjectives.Plan CurrentPlan { get; private set; }
    public BotThreat Threat { get; private set; } = new BotThreat();
    public BotThreat.Kind CurrentThreat { get; private set; }

    public string Kind => "bot";

    float nextSense, nextDecide, nextLightPress;
    Vector3 lastDecidePosition;
    bool hasDecidePosition;
    bool started;

    void Start()
    {
        var body = GetComponent<PlayerMovement>();
        if (body == null) { Debug.LogWarning("PlayerBot: not on the player; switched off.", this); enabled = false; return; }
        Senses = new BotSenses(body);
        // The camera, not the body's orientation: the orientation only turns left and right, so a driver reading its
        // pitch from it kept tilting down to the ground (fixed 2026-12-06).
        Driver = new BotDriver(body, Senses.View);
        Memory.Reset(BotExploreMap.Build(transform.position));
        // Look-ahead exploring sees ground as the bot does and walks the NavMesh (BotObjectives.LookAhead).
        Objectives.SeesGround = (from, p) => BotSight.ClearLine(Senses.Eye, p + Vector3.up * 0.5f, Senses.Occluders);
        Objectives.PathLength = WalkDistance;
        Threat.Reset(0);
        Threat.UseStunRules(Senses.StunReach, Senses.StunTime, Senses.StunCloseRange, Senses.StunCloseTime);
        defaultsJson = JsonUtility.ToJson(this);
        if (!BotPersona.Apply(this, persona)) persona = BotPersona.Balanced;
        Senses.StartListening();
        started = true;
    }

    string defaultsJson;

    [Tooltip("Exploring without getting farther than exploreStallRadius (metres) from one place for exploreStallTime (seconds) skips the ground within exploreStallSkipRadius of its goal.")]
    public float exploreStallTime = 45f;
    public float exploreStallRadius = 12f;
    public float exploreStallSkipRadius = 25f;
    Vector3 exploreStallAnchor;
    float exploreStallSince = float.NegativeInfinity;

    // Another persona from the next episode on (a playlist of episodes with different personas, owner 2026-12-12):
    // the bot's own fields back to their defaults, a fresh threat and driver, then the persona. Call it before the
    // episode's reset.
    public void SwitchPersona(string name)
    {
        persona = name;
        if (!started) return;
        bool wasDriving = drive;
        JsonUtility.FromJsonOverwrite(defaultsJson, this);
        drive = wasDriving;
        persona = name;
        Driver = new BotDriver(GetComponent<PlayerMovement>(), Senses.View);
        Threat = new BotThreat();
        Threat.Reset(0);
        Threat.UseStunRules(Senses.StunReach, Senses.StunTime, Senses.StunCloseRange, Senses.StunCloseTime);
        if (!BotPersona.Apply(this, persona)) persona = BotPersona.Balanced;
    }

    void OnEnable() { if (started) Senses.StartListening(); }
    void OnDisable() { if (Senses != null) Senses.StopListening(); }

    void Update()
    {
        if (!started || drive) return;   // driving: ReadFrame senses
        SenseIfDue(EpisodeClock.Now);
    }

    void SenseIfDue(float now)
    {
        if (now < nextSense) return;
        nextSense = now + senseInterval;
        Senses.Sense(Memory, now);
        LogChanges(now);
    }

    // ---------- Playing (stage 6b) ----------

    public PlayerInputFrame ReadFrame()
    {
        if (!started || !drive) return default;
        float now = EpisodeClock.Now;
        SenseIfDue(now);
        if (now >= nextDecide)
        {
            Decide(now);
            // Reacting to the Stalker it decides more often (what it does next depends on where it is now).
            // So does it when it sensed the Stalker a moment ago (2026-12-07: every 0.25 s was too slow to turn and stun).
            bool alert = Threat.Now.Known && Threat.Now.Age < Threat.alertTime;
            nextDecide = now + ((CurrentThreat == BotThreat.Kind.None || CurrentThreat == BotThreat.Kind.Sneak) && !alert ? decideInterval : 0.1f);
        }

        var plan = CurrentPlan;
        var frame = Driver.Drive(now, Time.deltaTime, plan.HasLook ? plan.LookAt : (Vector3?)null, plan.Scan, plan.Interact,
                                 Senses.State.Prompt, allowSprint: plan.Sprint, sprintAlways: plan.SprintAlways, crouch: plan.Crouch);
        if (plan.Option == BotObjectives.Option.None || plan.Option == BotObjectives.Option.Wait || plan.Option == BotObjectives.Option.Stun
            || plan.Option == BotObjectives.Option.LookAround)
            frame.Move = Vector2.zero;

        // The flashlight: as the plan wishes (on to stun, off to hide or sneak by day), else on in the dark and
        // off in daylight. Switching on needs the battery back above the relight level shown on the HUD
        // (FlashlightBattery, D23), so it does not keep pressing a refused switch.
        bool wantLight = WantsLight(plan.Light, Senses.DaylightRange < lightBelowRange, Senses.State.FlashlightOn,
                                    Senses.State.Battery, lightOnAbove, lightReserve);
        if (wantLight != Senses.State.FlashlightOn && now >= nextLightPress)
        {
            frame.FlashlightPressed = true;
            nextLightPress = now + 0.5f;
        }
        return frame;
    }

    NavMeshPath walkPath;

    // Walking distance on the Humanoid NavMesh, or -1 if there is no complete path.
    float WalkDistance(Vector3 from, Vector3 to)
    {
        if (walkPath == null) walkPath = new NavMeshPath();
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        if (!(NavMesh.SamplePosition(from, out NavMeshHit a, 3f, filter) || NavMesh.SamplePosition(from, out a, 12f, filter))) return -1f;
        if (!NavMesh.SamplePosition(to, out NavMeshHit b, 4f, filter)) return -1f;
        if (!NavMesh.CalculatePath(a.position, b.position, filter, walkPath) || walkPath.status != NavMeshPathStatus.PathComplete) return -1f;
        var c = walkPath.corners;
        float length = 0f;
        for (int i = 1; i < c.Length; i++) length += Vector3.Distance(c[i - 1], c[i]);
        return length;
    }

    // Whether it wants the light on. A stun (On) uses whatever there is; in the dark (Auto) it keeps a reserve,
    // switching off below `reserve` and on again from `reserve + 20`; by day, or hiding or sneaking (Off), off.
    // Switching on needs the battery above the relight level the HUD shows (`onAbove`, D23).
    // The persona's way of walking on top of the plan (stage 6d; hider, owner 2026-12-08). Since 2026-12-09 the
    // style applies on every walk, not only after a sign of the Stalker (owner: the personas looked the same):
    // the sneaker crouches in the dark and in unexplored ground, the hider goes from hiding spot to hiding spot.
    void ApplyStyle(ref BotObjectives.Plan plan, BotThreat.Kind kind, float now)
    {
        var o = plan.Option;
        bool urgent = kind == BotThreat.Kind.Flee || o == BotObjectives.Option.Flee
                      || o == BotObjectives.Option.Place || o == BotObjectives.Option.Escape;
        if (sprintOnlyUrgent && !urgent) { plan.Sprint = false; plan.SprintAlways = false; }
        if (sprintOnlyWhenSafe && !urgent && kind == BotThreat.Kind.None)
        {
            var t = Threat.Now;
            if (!(t.Known && t.Age <= sprintSafeAge && t.Distance > sprintSafeRange)) { plan.Sprint = false; plan.SprintAlways = false; }
        }
        // The endgame (owner, 2026-12-09): every persona runs for the circle, no style on top. It sprints the long
        // legs but keeps a reserve (not all the way: it ran at empty stamina for a minute and could not get away).
        if (Threat.Endgame && kind == BotThreat.Kind.None)
        {
            plan.Sprint = true; plan.SprintAlways = false;
            plan.Crouch = false;
            coverSpot = -1; coverPauseUntil = -1f; coverPauseLength = -1f; hideForPickup = false;
            return;
        }
        bool walking = o == BotObjectives.Option.Explore || o == BotObjectives.Option.Lamp || o == BotObjectives.Option.Landmark
                       || o == BotObjectives.Option.Collect || o == BotObjectives.Option.Check;
        if (!walking || kind != BotThreat.Kind.None) { coverSpot = -1; coverPauseUntil = -1f; coverPauseLength = -1f; hideForPickup = false; return; }
        if (scanAlways && !plan.HasLook) plan.Scan = true;
        bool sneak = (sneakUnexploredShare > 0f && Memory.Explored != null
                      && Memory.Explored.UnseenShareNear(transform.position, sneakUnexploredRadius) >= sneakUnexploredShare)
                     || (crouchBelowRange > 0f && Senses.DaylightRange < crouchBelowRange);
        bool upright = crouchOnlyInOpen && StalkerCover.AnyCoverNear(transform.position, crouchCoverRange);
        if (sneak) { plan.Crouch = !upright; plan.Sprint = false; plan.SprintAlways = false; }
        // After a pickup (owner, 2026-12-09): the sneaker slips away quietly, the hider goes to ground.
        if (sneakAfterPickup > 0f && now - pickedUpAt < sneakAfterPickup)
        {
            plan.Crouch = !upright; plan.Sprint = false; plan.SprintAlways = false;
            plan.Light = BotObjectives.LightWish.Off;
        }
        if (hideForPickup && hideAfterPickupRange > 0f)
        {
            hideForPickup = false;
            BotMemory.SeenHidingSpot nearest = null;
            float best = hideAfterPickupRange;
            foreach (var h in Memory.HidingSpots)
            {
                float d = FlatDistance(h.Centre, transform.position);
                if (d < best) { best = d; nearest = h; }
            }
            if (nearest != null)
            {
                coverSpot = nearest.Id;
                coverSince = now;
                coverPauseUntil = -1f;
                coverPauseLength = coverPauseAfterPickup;
            }
        }
        if (coverHopRange > 0f) CoverHop(ref plan, now);
        // Not while exploring: its goals there are short and change as it looks, and switching between them and
        // cover points made it walk back and forth on one spot (2026-12-12 run, 11 of 20 timed out).
        else if (coverRouteRange > 0f && o != BotObjectives.Option.Explore) CoverRoute(ref plan, now);
        else hasRoutePoint = false;
    }

    void CoverRoute(ref BotObjectives.Plan plan, float now)
    {
        Vector3 pos = transform.position;
        float toGoal = FlatDistance(plan.Goal, pos);
        if (toGoal < coverRouteRange) { hasRoutePoint = false; return; }
        if (hasRoutePoint && (FlatDistance(routePoint, pos) < 2f || now - routeSince > 12f || FlatDistance(plan.Goal, routeGoal) > 5f
                              || FlatDistance(plan.Goal, routePoint) >= toGoal || Driver.Unreachable))
            hasRoutePoint = false;
        if (!hasRoutePoint)
        {
            Vector3 toward = plan.Goal - pos; toward.y = 0f; toward.Normalize();
            float best = float.MaxValue;
            foreach (var c in StalkerCover.All)
            {
                float d = FlatDistance(c.Position, pos);
                if (d < 5f || d > coverRouteRange) continue;
                Vector3 p = c.Position + toward * (c.Radius + 1f);   // its far side, on the way on
                float rest = FlatDistance(plan.Goal, p);
                if (rest >= toGoal - 3f || d + rest - toGoal > coverRouteDetour) continue;
                float score = d + rest;
                if (score < best && NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) { best = score; routePoint = hit.position; }
            }
            if (best == float.MaxValue) return;
            hasRoutePoint = true;
            routeSince = now;
            routeGoal = plan.Goal;
        }
        plan.Goal = routePoint;
        plan.Arrive = 1.5f;
    }

    // Hider: on the way to its goal it slips into a known hiding spot that is near and little out of the way,
    // stays there coverPause seconds looking around, and goes on (owner, 2026-12-09: "cover to cover").
    void CoverHop(ref BotObjectives.Plan plan, float now)
    {
        Vector3 pos = transform.position;
        BotMemory.SeenHidingSpot spot = null;
        if (coverSpot >= 0)
        {
            foreach (var h in Memory.HidingSpots) if (h.Id == coverSpot) spot = h;
            if (spot != null && coverPauseUntil < 0f && FlatDistance(spot.Centre, pos) <= 1f)
                coverPauseUntil = now + (coverPauseLength > 0f ? coverPauseLength : coverPause);
            // (Cannot get in, or too long on the way: on without it.)
            bool stuck = coverPauseUntil < 0f && (now - coverSince > (coverPauseLength > 0f ? 40f : 20f) || (CurrentPlan.Option == BotObjectives.Option.Cover && Driver.Unreachable));
            if (spot == null || stuck || (coverPauseUntil >= 0f && now >= coverPauseUntil))
            {
                coverLeftAt[coverSpot] = now;
                coverSpot = -1;
                coverPauseUntil = -1f;
                coverPauseLength = -1f;
                spot = null;
            }
        }
        if (spot == null)
        {
            float toGoal = FlatDistance(plan.Goal, pos), best = float.MaxValue;
            foreach (var h in Memory.HidingSpots)
            {
                float d = FlatDistance(h.Centre, pos);
                if (d < 4f || d > coverHopRange || d >= toGoal) continue;
                if (coverLeftAt.TryGetValue(h.Id, out float left) && now - left < coverRevisit) continue;
                if (d + FlatDistance(plan.Goal, h.Centre) - toGoal > coverHopDetour) continue;
                if (d < best) { best = d; spot = h; }
            }
            if (spot == null) return;
            coverSpot = spot.Id;
            coverSince = now;
        }
        plan.Option = BotObjectives.Option.Cover;
        plan.Target = spot.Id;
        plan.Goal = spot.Centre;
        plan.Arrive = 0.4f;
        plan.Sprint = plan.SprintAlways = false;
        plan.Crouch = FlatDistance(spot.Centre, pos) < 4f;
        plan.Light = BotObjectives.LightWish.Off;
        plan.HasLook = false;
        plan.Scan = true;
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    public static bool WantsLight(BotObjectives.LightWish wish, bool dark, bool on, float battery, float onAbove, float reserve)
    {
        if (wish == BotObjectives.LightWish.Off || (wish == BotObjectives.LightWish.Auto && !dark)) return false;
        if (wish == BotObjectives.LightWish.On) return on ? battery > 1f : battery > onAbove;
        return on ? battery > reserve : battery >= Mathf.Max(onAbove, reserve + 20f);
    }

    void Decide(float now)
    {
        // Moved farther than it can walk between two decisions: dragged off and woken elsewhere (the screen goes
        // black and it is put down; CaptureSequence). It looks around again, as at the start (owner, 2026-12-08).
        Vector3 jump = transform.position - lastDecidePosition;
        jump.y = 0f;
        if (hasDecidePosition && jump.magnitude > 10f) Objectives.LookAroundAgain();
        lastDecidePosition = transform.position;
        hasDecidePosition = true;
        Objectives.Avoid(Threat.AvoidPoint, Threat.AvoidRadius, Threat.AvoidUntil);
        var plan = Objectives.Choose(Memory, Senses.State, transform.position, now, Senses.Forward);
        if (Driver.Unreachable && CurrentPlan.Target >= 0 && plan.Option == CurrentPlan.Option && plan.Target == CurrentPlan.Target)
        {
            Objectives.GiveUp(Memory, plan.Option, plan.Target, now);
            Driver.ClearGoal();
            plan = Objectives.Choose(Memory, Senses.State, transform.position, now, Senses.Forward);
        }
        // Exploring within exploreStallRadius of one place for exploreStallTime: that ground is skipped (2026-12-12).
        if (plan.Option == BotObjectives.Option.Explore && Memory.Explored != null)
        {
            Vector3 off = transform.position - exploreStallAnchor; off.y = 0f;
            if (float.IsNegativeInfinity(exploreStallSince) || off.magnitude > exploreStallRadius)
            {
                exploreStallAnchor = transform.position;
                exploreStallSince = now;
            }
            else if (now - exploreStallSince > exploreStallTime)
            {
                int skipped = Objectives.SkipAround(Memory.Explored, plan.Goal, exploreStallSkipRadius);
                RunLog.Event("bot.explore_stall").Vec("pos", transform.position).Vec("goal", plan.Goal).Num("skipped", skipped).Send();
                exploreStallSince = float.NegativeInfinity;
                Driver.ClearGoal();
                plan = Objectives.Choose(Memory, Senses.State, transform.position, now, Senses.Forward);
            }
        }
        else exploreStallSince = float.NegativeInfinity;

        // The Stalker: a reaction may replace the objective (stun, flee, hide) or change how it is done (sneak).
        Threat.Perceive(Memory, transform.position, now);
        Threat.Endgame = Senses.RitualSlots > 0 && Senses.State.CandlesCarried + Senses.State.CandlesPlaced >= Senses.RitualSlots
                         && !Senses.State.RitualComplete;
        Threat.Occluders = Senses.Occluders;
        var kind = Threat.Choose(ref plan, Memory, Senses.State, transform.position, Senses.StalkerChestHeight,
                                 Senses.DaylightRange, now, (from, threat, way) => BotThreat.FleePoint(from, threat, way, Threat.fleeDistance, Threat.fleeTurnWeight, Senses.Occluders));
        if (kind != CurrentThreat)
        {
            var t = Threat.Now;
            RunLog.Event("bot.threat").Str("reaction", kind.ToString().ToLowerInvariant())
                .Num("dist", t.Distance).Num("age", t.Age).Bool("in_view", t.InView).Bool("coming", t.Coming)
                .Bool("hunting", t.Hunting).Int("battery", Mathf.RoundToInt(Senses.State.Battery)).Send();
            CurrentThreat = kind;
        }
        int candles = Senses.State.CandlesCarried + Senses.State.CandlesPlaced;
        if (candles > lastCandleCount) { pickedUpAt = now; hideForPickup = true; }
        lastCandleCount = candles;
        ApplyStyle(ref plan, kind, now);

        if (plan.Option == BotObjectives.Option.None) Driver.ClearGoal();
        else Driver.SetGoal(plan.Goal, plan.Arrive, now);

        // Logged when the option changes, or the candle or lamp it goes for (not every explore cell).
        bool newTarget = plan.Target != CurrentPlan.Target && plan.Option != BotObjectives.Option.Explore;
        bool newWay = plan.Option == BotObjectives.Option.Explore && plan.Ahead != CurrentPlan.Ahead;
        if (plan.Option != CurrentPlan.Option || newTarget || newWay)
            RunLog.Event("bot.decision").Str("option", plan.Option.ToString().ToLowerInvariant())
                .Str("target", TargetName(plan)).Bool("ahead", plan.Ahead)
                .Num("dist", Vector3.Distance(transform.position, plan.Goal))
                .Num("explored", Memory.Explored != null ? Memory.Explored.CoveredFraction : 0f)
                .Int("carried", Senses.State.CandlesCarried).Int("placed", Senses.State.CandlesPlaced).Send();
        CurrentPlan = plan;
    }

    string TargetName(BotObjectives.Plan plan)
    {
        if (plan.Target < 0) return "";
        if (plan.Option == BotObjectives.Option.Collect) return Senses.CandleId(plan.Target);
        if (plan.Option == BotObjectives.Option.Landmark)
            foreach (var l in Memory.Landmarks) if (l.Id == plan.Target) return l.Name;
        if (plan.Option == BotObjectives.Option.Hide || plan.Option == BotObjectives.Option.Cover)
            foreach (var h in Memory.HidingSpots) if (h.Id == plan.Target) return h.Name;
        if (plan.Option == BotObjectives.Option.Lamp) return GuideLamp.All.Count > plan.Target && GuideLamp.All[plan.Target] != null ? GuideLamp.All[plan.Target].name : "?";
        return "";
    }

    // ---------- Log (what the bot believed; the true state is in the samples) ----------

    bool loggedInView;
    float loggedHeardAt = float.NegativeInfinity;

    void LogChanges(float now)
    {
        if (Memory.StalkerInView != loggedInView)
        {
            loggedInView = Memory.StalkerInView;
            RunLog.Event("bot.percept").Str("what", loggedInView ? "stalker_seen" : "stalker_lost")
                .Num("dist", Vector3.Distance(transform.position, Memory.StalkerSeenPosition))
                .Num("sun", Senses.SunElevation).Bool("light", Senses.State.FlashlightOn).Send();
        }
        if (Memory.StalkerHeardAt > loggedHeardAt + 1f)   // at most one a second
        {
            loggedHeardAt = Memory.StalkerHeardAt;
            RunLog.Event("bot.percept").Str("what", "stalker_heard").Str("kind", Memory.StalkerHeardKind)
                .Num("dist", Memory.StalkerHeardDistance).Send();
        }
        foreach (var f in Senses.Found)
            RunLog.Event("bot.found").Str("what", f.what).Str("id", f.id)
                .Num("dist", Vector3.Distance(transform.position, f.position))
                .Num("explored", Memory.Explored != null ? Memory.Explored.CoveredFraction : 0f).Send();
        Senses.Found.Clear();
    }

    void ResetLogged()
    {
        loggedInView = false;
        loggedHeardAt = float.NegativeInfinity;
    }

    // ---------- Episode reset (stage 5b) ----------

    public int ResetOrder => EpisodeResetOrder.Camera + 10;   // after the ritual has put the candles back
    public void CaptureEpisodeStart() { }
    public void ResetForEpisode(EpisodeInfo episode)
    {
        if (!started) return;
        hasDecidePosition = false;
        exploreStallSince = float.NegativeInfinity;
        coverSpot = -1;
        coverPauseUntil = -1f;
        coverPauseLength = -1f;
        coverLeftAt.Clear();
        hasRoutePoint = false;
        lastCandleCount = 0;
        pickedUpAt = float.NegativeInfinity;
        hideForPickup = false;
        Senses.StopListening();
        Senses.FindWorld();
        Memory.Reset(BotExploreMap.Build(transform.position));
        ResetLogged();
        Senses.StartListening();
        Objectives.Reset();
        Driver.Reset();
        Threat.Reset(episode.Seed);
        Threat.UseStunRules(Senses.StunReach, Senses.StunTime, Senses.StunCloseRange, Senses.StunCloseTime);
        CurrentPlan = default;
        CurrentThreat = BotThreat.Kind.None;
        nextSense = nextDecide = nextLightPress = 0f;
    }

    // ---------- Debug view ----------

    GUIStyle style;

    void OnGUI()
    {
        if (!showOverlay || !started || Application.isBatchMode || !(Application.isEditor || Debug.isDebugBuild)) return;
        if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = true };
        GUI.Box(new Rect(10, 10, 430, 370), Describe(EpisodeClock.Now), style);
    }

    public string Describe(float now)
    {
        var s = Senses.State;
        var sb = new System.Text.StringBuilder();
        // The persona first, so a playlist of personas shows whose episode it is (owner, 2026-12-12).
        string personaName = string.IsNullOrEmpty(persona) ? "?" : char.ToUpperInvariant(persona[0]) + persona.Substring(1);
        sb.Append("<b>Player bot</b> <color=yellow>").Append(personaName).Append("</color>, ").Append(drive ? $"playing: {CurrentPlan.Option} {TargetName(CurrentPlan)}" : "observing").Append('\n');
        sb.Append($"Sun {Senses.SunElevation:F0}°, daylight range {Senses.DaylightRange:F0} m, view ±{Senses.ViewHalfAngle:F0}°\n");
        sb.Append("Stalker: ").Append(Senses.StalkerVisibleNow ? "<color=red>IN VIEW</color>" : "not in view");
        if (Memory.LastStalkerPosition(now, out Vector3 p, out float age))
            sb.Append($", last sensed {age:F1} s ago, {Vector3.Distance(transform.position, p):F0} m away");
        sb.Append('\n');
        if (!float.IsNegativeInfinity(Memory.StalkerHeardAt))
            sb.Append($"Heard: {Memory.StalkerHeardKind} {Memory.SinceHeard(now):F1} s ago, {Memory.StalkerHeardDistance:F0} m\n");
        int lampsReached = 0;
        foreach (var l in Memory.Lamps) if (l.Reached) lampsReached++;
        sb.Append($"Explored {(Memory.Explored != null ? Memory.Explored.CoveredFraction : 0f):P0}, candles known {Memory.CandlesKnown()}, ");
        sb.Append($"lamps seen {Memory.Lamps.Count} (reached {lampsReached})\n");
        int marksVisited = 0;
        foreach (var l in Memory.Landmarks) if (l.Visited) marksVisited++;
        sb.Append($"Landmarks seen {Memory.Landmarks.Count} (visited {marksVisited}). ");
        sb.Append($"Circle {(Memory.RitualSeen ? "<color=lime>found</color>" : "not found")}, truck {(Memory.TruckSeen ? "<color=lime>found</color>" : "not found")}\n");
        sb.Append($"Candles in view {Senses.CandlesInView.Count}, lit lamps in view {Senses.LampsInView}\n");
        var tp = Threat.Now;
        sb.Append($"Reaction: {CurrentThreat}");
        if (tp.Known) sb.Append($" (believes it {tp.Distance:F0} m away, {tp.Age:F1} s ago{(tp.Coming ? ", coming" : "")}{(tp.Hunting ? ", hunting" : "")})");
        sb.Append($", hiding spots known {Memory.HidingSpots.Count}\n");
        sb.Append($"Health {s.Health}, stamina {s.Stamina01:P0}, light {(s.FlashlightOn ? "on" : "off")} {s.Battery:F0} %\n");
        sb.Append($"Hidden {s.Hidden}, crouching {s.Crouching}, zone {s.Zone}\n");
        sb.Append($"Candles carried {s.CandlesCarried}, placed {s.CandlesPlaced}, ritual done {s.RitualComplete}\n");
        sb.Append($"Prompt: {(string.IsNullOrEmpty(s.Prompt) ? "-" : s.Prompt)}");
        return sb.ToString();
    }

    // Scene view (and the Game view with Gizmos on), while it runs (owner, 2026-12-08: playtesting):
    //   ground cells: grey unseen, green looked over, blue walked, magenta given up on;
    //   white line: the path it follows, cyan sphere: its goal, with its option, target and reaction written above it;
    //   yellow line: where it is looking on purpose (a candle, the Stalker, a hiding spot);
    //   pale blue line: its trail (ground near it counts as less worth exploring);
    //   red ring: the danger area it keeps away from (where it last sensed the Stalker), while it lasts;
    //   red / orange: the Stalker seen now / last sensed, purple: where it last heard it;
    //   green spheres: candles (grey when gone), yellow: lamps (faded when reached), orange boxes: landmarks
    //   (faded when visited), teal boxes: hiding spots it knows (bright: the one it is going to).
    [Header("Debug view")]
    [Tooltip("Draw what the bot knows and plans in the Scene view (and the Game view with Gizmos on).")]
    public bool showGizmos = true;
    [Tooltip("Also draw the explore map's ground cells (many boxes).")]
    public bool showExploreCells = true;

    void OnDrawGizmos()
    {
        if (!started || !showGizmos) return;
        float now = EpisodeClock.Now;
        var map = Memory.Explored;
        if (map != null && showExploreCells)
            for (int i = 0; i < map.Cells.Count; i++)
            {
                Gizmos.color = map.IsWalked(i) ? new Color(0.2f, 0.5f, 1f, 0.5f)
                             : map.IsCovered(i) ? new Color(0.2f, 0.9f, 0.3f, 0.4f) : new Color(0.6f, 0.6f, 0.6f, 0.3f);
                Gizmos.DrawCube(map.Cells[i] + Vector3.up * 0.2f, new Vector3(1.5f, 0.2f, 1.5f));
            }
        if (map != null)
        {
            Gizmos.color = Color.magenta;
            foreach (int c in Objectives.SkippedCells)
                if (c >= 0 && c < map.Cells.Count) Gizmos.DrawWireCube(map.Cells[c] + Vector3.up, new Vector3(3f, 2f, 3f));
        }
        foreach (var c in Memory.Candles)
        {
            Gizmos.color = c.Gone ? Color.grey : Color.green;
            Gizmos.DrawWireSphere(c.Position, 1.5f);
        }
        foreach (var l in Memory.Landmarks)
        {
            Gizmos.color = l.Visited ? new Color(1f, 0.55f, 0.1f, 0.4f) : new Color(1f, 0.55f, 0.1f, 1f);
            Gizmos.DrawWireCube(l.Position + Vector3.up, Vector3.one * 2f);
        }
        foreach (var l in Memory.Lamps)
        {
            Gizmos.color = l.Reached ? new Color(1f, 0.8f, 0.2f, 0.4f) : Color.yellow;
            Gizmos.DrawWireSphere(l.Position, 1f);
        }
        bool hiding = CurrentPlan.Option == BotObjectives.Option.Hide || CurrentPlan.Option == BotObjectives.Option.Cover;
        foreach (var h in Memory.HidingSpots)
        {
            bool target = hiding && CurrentPlan.Target == h.Id;
            Gizmos.color = target ? new Color(0f, 1f, 0.9f, 1f) : new Color(0f, 0.7f, 0.7f, 0.4f);
            Gizmos.DrawWireCube(h.Footprint.center, h.Footprint.size + (target ? Vector3.one * 0.5f : Vector3.zero));
        }

        // Its trail.
        var trail = Objectives.Trail;
        Gizmos.color = new Color(0.6f, 0.8f, 1f, 0.7f);
        for (int i = 1; i < trail.Count; i++) Gizmos.DrawLine(trail[i - 1] + Vector3.up * 0.5f, trail[i] + Vector3.up * 0.5f);

        // The danger area it keeps away from.
        if (Objectives.AvoidActive(now)) DrawRing(Objectives.AvoidPoint, Objectives.AvoidRadiusNow, new Color(1f, 0.15f, 0.1f, 0.9f));

        if (drive && CurrentPlan.Option != BotObjectives.Option.None)
        {
            // The path, then the goal.
            var corners = Driver.PathCorners;
            Gizmos.color = Color.white;
            Vector3 from = transform.position + Vector3.up * 0.3f;
            foreach (var c in corners) { Gizmos.DrawLine(from, c + Vector3.up * 0.3f); from = c + Vector3.up * 0.3f; }
            bool flee = CurrentPlan.Option == BotObjectives.Option.Flee;
            Gizmos.color = flee ? Color.red : Color.cyan;
            Gizmos.DrawLine(transform.position + Vector3.up, CurrentPlan.Goal + Vector3.up);
            Gizmos.DrawWireSphere(CurrentPlan.Goal + Vector3.up * 0.5f, Mathf.Clamp(CurrentPlan.Arrive, 0.5f, 3f));
            if (CurrentPlan.HasLook)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(Senses.Eye, CurrentPlan.LookAt);
            }
#if UNITY_EDITOR
            string label = $"{CurrentPlan.Option} {TargetName(CurrentPlan)}" + (CurrentThreat != BotThreat.Kind.None ? $"\n{CurrentThreat}" : "")
                           + (CurrentPlan.Crouch ? " (crouch)" : "") + (CurrentPlan.Sprint ? " (may sprint)" : "");
            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.6f, label);
#endif
        }
        if (Memory.LastStalkerPosition(now, out Vector3 p, out float age))
        {
            Gizmos.color = Senses.StalkerVisibleNow ? Color.red : new Color(1f, 0.5f, 0f, Mathf.Clamp01(1f - age / 30f));
            Gizmos.DrawLine(Senses.Eye, p + Vector3.up);
            Gizmos.DrawWireSphere(p + Vector3.up, 1f);
        }
        if (!float.IsNegativeInfinity(Memory.StalkerHeardAt) && Memory.SinceHeard(now) < 15f)
        {
            Gizmos.color = new Color(0.7f, 0.3f, 1f, 1f - Memory.SinceHeard(now) / 15f);
            Gizmos.DrawWireSphere(Memory.StalkerHeardPosition + Vector3.up, 1.5f);
        }
        // The view cone's edges at the daylight range.
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        Vector3 f = Senses.Forward;
        Vector3 left = Quaternion.AngleAxis(-Senses.ViewHalfAngle, Vector3.up) * f;
        Vector3 right = Quaternion.AngleAxis(Senses.ViewHalfAngle, Vector3.up) * f;
        Gizmos.DrawLine(Senses.Eye, Senses.Eye + left * Senses.DaylightRange);
        Gizmos.DrawLine(Senses.Eye, Senses.Eye + right * Senses.DaylightRange);
    }

    static void DrawRing(Vector3 centre, float radius, Color color)
    {
        Gizmos.color = color;
        const int steps = 48;
        Vector3 prev = centre + new Vector3(radius, 1f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(a) * radius, 1f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
