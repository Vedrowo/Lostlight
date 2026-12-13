using System.Collections.Generic;
using UnityEngine;

// The player bot's senses (stage 6a, D47, Documentation/STAGE6_PLAN.md 3.1; reworked 2026-12-06, D48): what a
// person at the screen could know, written into BotMemory. Sight of the Stalker, the candles, the guide lamps, the
// circle and the truck follows BotSight (view cone, light, line of sight); so does which ground it has looked over
// (BotExploreMap). Hearing is NoiseHearing for the Stalker's noises, the rules the Stalker hears the player by (D22);
// its own state is what the HUD shows.
//
// What it reads from the world is what is on the screen: where the Stalker's head and chest are when they are in
// view and visible (its renderers drawn), where a candle is when it is in view, whether a lamp is lit, where the
// circle and the truck are once in view. It never reads the Stalker's mode, target or memory, GameState, or where
// candles are that it has not seen.
// Occluders are the Stalker's own sight occluders (StalkerMove.obstacleMask), so the two see each other alike.
public class BotSenses
{
    // How close a remembered candle's place has to be to notice that it is gone (PROPOSED).
    public const float GoneCheckRange = 25f;
    public const float CandleLookHeight = 0.15f;
    // The circle and the truck are noticed within this distance even out of view (PROPOSED).
    public const float LandmarkNearRange = 12f;
    // Landmarks (PROPOSED): passed by within LandmarkPassRange; a bridge or tunnel entered and left within
    // LandmarkCrossReach of its ends, its far side LandmarkCrossDistance on when there is no other mouth.
    public const float LandmarkPassRange = 15f;
    public const float LandmarkCrossReach = 5f;
    public const float LandmarkCrossDistance = 30f;
    // Under a lamp within this (flat) distance: reached (PROPOSED).
    public const float LampReachRange = 10f;

    public struct Self
    {
        public int Health;
        public float Stamina01;
        public bool FlashlightOn;
        public float Battery;
        public bool Hidden;
        public bool Crouching;
        public int CandlesCarried;
        public int CandlesPlaced;
        public bool RitualComplete;
        public string Prompt;   // the interaction the prompt offers, or ""
        public string Zone;
    }

    public Self State;
    public float SunElevation { get; private set; }
    public float DaylightRange { get; private set; }
    public float ViewHalfAngle { get; private set; }
    public Vector3 Eye { get; private set; }
    public Vector3 Forward { get; private set; }
    // The flat direction it has been walking (zero until it has moved): which way it is going over a bridge or
    // through a tunnel, which the camera's direction is not (it looks around while it walks).
    public Vector3 MoveHeading { get; private set; }
    public bool StalkerVisibleNow { get; private set; }
    public int LampsInView { get; private set; }
    public LayerMask Occluders => occluders;
    public Transform View => view;   // the camera: where the bot looks, yaw and pitch
    public int RitualSlots => ritual != null ? ritual.SlotCount : 0;
    public readonly List<int> CandlesInView = new List<int>();

    readonly PlayerMovement body;
    readonly Transform view;
    readonly Camera camera;
    readonly FlashlightController flashlight;
    readonly PlayerHealth health;
    readonly PlayerHiding hiding;
    readonly PlayerInteractor interactor;
    readonly NoiseHearing hearing;
    LayerMask occluders;

    StalkerMove stalker;
    EscapeCar truck;
    Renderer[] stalkerRenderers;
    SunlightControl sun;
    RitualSite ritual;
    float ritualRadius;          // half the circle's flat size: it is seen by any part of its edge
    Vector3 lastMovePosition;
    bool hasMovePosition;
    readonly List<RitualCandle> candles = new List<RitualCandle>();   // every candle object, sorted by id

    public BotSenses(PlayerMovement body)
    {
        this.body = body;
        var cam = Object.FindAnyObjectByType<PlayerCam>();
        view = cam != null ? cam.transform : (body.orientation != null ? body.orientation : body.transform);
        camera = cam != null ? cam.GetComponent<Camera>() : Camera.main;
        flashlight = Object.FindAnyObjectByType<FlashlightController>();
        health = OnBodyOrScene<PlayerHealth>(body);
        hiding = OnBodyOrScene<PlayerHiding>(body);
        interactor = OnBodyOrScene<PlayerInteractor>(body);
        hearing = new NoiseHearing(() => body.SightEyePoint, () => occluders, () => 1f, NoiseSource.Stalker);
        FindWorld();
    }

    // (Not `??`: a missing Unity component compares equal to null without being null.)
    static T OnBodyOrScene<T>(Component body) where T : Component
    {
        var c = body.GetComponent<T>();
        return c != null ? c : Object.FindAnyObjectByType<T>();
    }

    // The scene's objects it may see: the Stalker, the sky, the circle, the truck, the candles. Found to be checked
    // against the view, never read for where they are until they are seen.
    public void FindWorld()
    {
        stalker = Object.FindAnyObjectByType<StalkerMove>();
        stalkerRenderers = stalker != null ? stalker.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        occluders = stalker != null && stalker.obstacleMask.value != 0 ? stalker.obstacleMask : (LayerMask)LayerMask.GetMask("WhatIsGround", "VisionObstacle");
        sun = Object.FindAnyObjectByType<SunlightControl>();
        ritual = RitualSite.Current != null ? RitualSite.Current : Object.FindAnyObjectByType<RitualSite>();
        truck = Object.FindAnyObjectByType<EscapeCar>();
        ritualRadius = 0f;
        if (ritual != null)
            foreach (var r in ritual.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<RitualCandle>() != null) continue;
                ritualRadius = Mathf.Max(ritualRadius, 0.5f * Mathf.Min(r.bounds.size.x, r.bounds.size.z));
            }
        MoveHeading = Vector3.zero;
        hasMovePosition = false;
        candles.Clear();
        candles.AddRange(Object.FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        candles.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    // The candle's name, for the log.
    public string CandleId(int id) => id >= 0 && id < candles.Count && candles[id] != null ? candles[id].Id : "?";

    public void StartListening() => hearing.StartListening();
    public void StopListening() => hearing.StopListening();

    // One look and listen; updates `memory`.
    public void Sense(BotMemory memory, float now)
    {
        Eye = body.SightEyePoint;
        Forward = view.forward;
        ViewHalfAngle = camera != null ? BotSight.HorizontalHalfAngle(camera.fieldOfView, Mathf.Clamp(camera.aspect, 1f, 2.4f)) : BotSight.DefaultViewHalfAngle;
        SunElevation = sun != null ? SunlightControl.SunElevation(sun.timeOfDay / 24f) : 60f;
        DaylightRange = BotSight.DaylightRange(SunElevation);

        UpdateMoveHeading(body.transform.position);
        ReadSelf();
        memory.Visited(State.Zone, now);
        SenseStalker(memory, now);
        SenseCandles(memory, now);
        SenseLamps(memory, now);
        SenseLandmarks(memory, now);
        SenseHidingSpots(memory, now);
        SenseMapLandmarks(memory, now);
        // Ground counts as looked over as far as it can see now (owner, 2026-12-08: it saw candles up to 120 m by day
        // but covered ground only within 30 m, and walked back and forth over ground it had seen): the daylight
        // range, or the beam's reach with the light on; CanSee still checks each point (cone, light, line).
        if (memory.Explored != null)
            memory.Explored.Look(body.transform.position, CanSee,
                                 Mathf.Max(DaylightRange, State.FlashlightOn ? BotSight.BeamRange : 0f, memory.Explored.lookCover),
                                 FacingFlat);
    }

    // What became known in the last Sense, for the log ("candle", "candle_gone", "lamp", "ritual", "truck").
    public readonly List<(string what, string id, Vector3 position)> Found = new List<(string, string, Vector3)>();

    void ReadSelf()
    {
        State.Health = health != null ? health.CurrentHealth : 0;
        State.Stamina01 = body.maxStamina > 0f ? body.currentStamina / body.maxStamina : 0f;
        State.FlashlightOn = flashlight != null && flashlight.IsOn;
        State.Battery = flashlight != null ? flashlight.BatteryPercent : 0f;
        State.Hidden = hiding != null && hiding.IsHidden;
        State.Crouching = body.IsCrouching;
        State.CandlesCarried = ritual != null ? ritual.CarriedCount : 0;
        State.CandlesPlaced = ritual != null ? ritual.PlacedCount : 0;
        State.RitualComplete = ritual != null && ritual.Complete;   // the exorcism is seen
        State.Prompt = interactor != null && interactor.Focused != null ? interactor.Focused.InteractionKind : "";
        State.Zone = ZoneRegistry.IdAt(body.transform.position);
    }

    // Can a point be seen now: in the view cone, within the range the light allows, and not blocked.
    public bool CanSee(Vector3 point)
    {
        if (!BotSight.InCone(Eye, Forward, point, ViewHalfAngle)) return false;
        float range = BotSight.VisibleRange(SunElevation, InBeam(point), NearLitLamp(point));
        if (Vector3.Distance(Eye, point) > range) return false;
        return BotSight.ClearLine(Eye, point, occluders);
    }

    // In front, left and right only (within the view's half-angle; up and down do not matter close by).
    bool FacingFlat(Vector3 point)
    {
        Vector3 to = point - Eye; to.y = 0f;
        Vector3 f = Forward; f.y = 0f;
        return to.sqrMagnitude < 1f || f.sqrMagnitude < 1e-4f || Vector3.Angle(f, to) <= ViewHalfAngle;
    }

    public bool InBeam(Vector3 point)
    {
        if (flashlight == null || !flashlight.IsOn || flashlight.flashlight == null) return false;
        Transform beam = flashlight.flashlight.transform;
        return BotSight.InCone(beam.position, beam.forward, point, flashlight.flashlight.spotAngle * 0.5f);
    }

    // A light source in view: within the cone and the range a lit lamp is seen from, on a clear line.
    bool CanSeeLight(Vector3 point) =>
        BotSight.InCone(Eye, Forward, point, ViewHalfAngle)
        && Vector3.Distance(Eye, point) <= BotSight.LampVisibleRange(SunElevation)
        && BotSight.ClearLine(Eye, point, occluders);

    public static bool NearLitLamp(Vector3 point)
    {
        var lamps = GuideLamp.All;
        for (int i = 0; i < lamps.Count; i++)
            if (lamps[i] != null && lamps[i].IsLit && Vector3.Distance(lamps[i].LightPosition, point) <= BotSight.LampLitRadius) return true;
        var marks = LandmarkRegistry.All;   // a lit landmark lights what is by it too (2026-12-07)
        for (int i = 0; i < marks.Count; i++)
            if (marks[i] != null && marks[i].IsLit && Vector3.Distance(marks[i].LightPoint, point) <= BotSight.LampLitRadius) return true;
        return false;
    }

    void SenseStalker(BotMemory memory, float now)
    {
        StalkerVisibleNow = false;
        if (stalker != null && Drawn())
        {
            Vector3 feet = stalker.transform.position;
            float h = stalker.EyeHeightWorld;
            Vector3 head = feet + Vector3.up * h;
            Vector3 chest = feet + Vector3.up * (h * 0.55f);   // the stun's points (D38)
            StalkerVisibleNow = CanSee(head) || CanSee(chest);
            if (StalkerVisibleNow) memory.SetStalkerInView(true, feet, now);
        }
        if (!StalkerVisibleNow) memory.SetStalkerInView(false, default, now);

        if (hearing.TryConsume(now, 0.5f, out NoiseHearing.Heard heard))
            memory.HeardStalker(heard.Noise.Position, heard.Noise.Kind, heard.Distance, now);
    }

    // Whether any of the Stalker's renderers is drawn (after the exorcism it fades out and is switched off).
    bool Drawn()
    {
        if (!stalker.gameObject.activeInHierarchy) return false;
        foreach (var r in stalkerRenderers)
            if (r != null && r.enabled && r.gameObject.activeInHierarchy) return true;
        return false;
    }

    void SenseCandles(BotMemory memory, float now)
    {
        Found.Clear();
        CandlesInView.Clear();
        for (int i = 0; i < candles.Count; i++)
        {
            var c = candles[i];
            bool waiting = c != null && c.gameObject.activeInHierarchy && !c.IsPlaced;   // drawn where it stands
            if (waiting && CanSee(c.transform.position + Vector3.up * CandleLookHeight))
            {
                CandlesInView.Add(i);
                if (memory.SawCandle(i, c.transform.position, now)) Found.Add(("candle", c.Id, c.transform.position));
                continue;
            }
            // Where it remembers one: is it still there?
            var seen = memory.FindCandle(i);
            if (seen == null || seen.Gone || waiting) continue;
            Vector3 p = seen.Position + Vector3.up * CandleLookHeight;
            if (Vector3.Distance(Eye, p) <= GoneCheckRange && CanSee(p) && memory.CandleGone(i))
                Found.Add(("candle_gone", CandleId(i), seen.Position));
        }
    }

    void SenseLamps(BotMemory memory, float now)
    {
        LampsInView = 0;
        var lamps = GuideLamp.All;
        for (int i = 0; i < lamps.Count; i++)
        {
            var lamp = lamps[i];
            if (lamp == null || !lamp.IsLit) continue;
            Vector3 p = lamp.LightPosition;
            if (Vector3.Distance(Eye, p) > BotSight.LampVisibleRange(SunElevation) || !BotSight.InCone(Eye, Forward, p, ViewHalfAngle)) continue;
            if (!BotSight.ClearLine(Eye, p, occluders)) continue;
            LampsInView++;
            if (memory.SawLamp(i, p, now)) Found.Add(("lamp", lamp.name, p));
        }
        memory.ReachLamps(body.transform.position, LampReachRange);
    }

    // The circle and the truck: seen in view, or noticed when close.
    void SenseLandmarks(BotMemory memory, float now)
    {
        Vector3 at = body.transform.position;
        if (ritual != null && !memory.RitualSeen)
        {
            Vector3 p = ritual.transform.position;
            if (Flat(p - at) <= LandmarkNearRange || CanSeeCircle(p))
                if (memory.SawRitual(p, ritual.SlotCount)) Found.Add(("ritual", ritual.name, p));
        }
        if (truck != null && !memory.TruckSeen)
        {
            Vector3 p = truck.transform.position;
            if (Flat(p - at) <= LandmarkNearRange || CanSee(p + Vector3.up * 1f))
            {
                if (memory.SawTruck(p)) Found.Add(("truck", truck.name, p));
            }
            // Too dark to make out but in view within GlimpseRange: a big shape there (the bot then lights it up).
            else if (BotSight.InCone(Eye, Forward, p + Vector3.up, ViewHalfAngle) && Vector3.Distance(Eye, p + Vector3.up) <= BotSight.GlimpseRange
                     && BotSight.ClearLine(Eye, p + Vector3.up, occluders))
            {
                if (memory.Glimpsed(p, now)) Found.Add(("glimpse", truck.name, p));
            }
        }
    }

    // The circle is flat and wide (about 30 m): any of its middle or 8 points on its edge in view will do, a little
    // above the ground so the grass does not hide it.
    bool CanSeeCircle(Vector3 centre)
    {
        if (CanSee(centre + Vector3.up * 0.5f)) return true;
        float r = ritualRadius * 0.8f;
        if (r < 1f) return false;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f;
            Vector3 edge = centre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (Physics.Raycast(edge + Vector3.up * 5f, Vector3.down, out var hit, 15f, LayerMask.GetMask("WhatIsGround"), QueryTriggerInteraction.Ignore))
                edge.y = hit.point.y;
            if (CanSee(edge + Vector3.up * 0.5f)) return true;
        }
        return false;
    }

    // Which way it has been walking: the flat change of position, taken once it has moved half a metre (a jump of
    // more than 20 m is an episode reset, not a step).
    void UpdateMoveHeading(Vector3 position)
    {
        if (!hasMovePosition) { lastMovePosition = position; hasMovePosition = true; return; }
        Vector3 d = position - lastMovePosition;
        d.y = 0f;
        float m = d.magnitude;
        if (m < 0.5f) return;
        MoveHeading = m > 20f ? Vector3.zero : d / m;
        lastMovePosition = position;
    }

    // Bushes and other hiding spots: remembered once their middle is in view, or within LandmarkNearRange (6c).
    void SenseHidingSpots(BotMemory memory, float now)
    {
        var spots = HidingSpotRegistry.All;
        Vector3 at = body.transform.position;
        for (int i = 0; i < spots.Count; i++)
        {
            var h = spots[i];
            if (h == null) continue;
            bool known = false;
            foreach (var k in memory.HidingSpots) if (k.Id == i) { known = true; break; }
            if (known) continue;
            Bounds b = h.Footprint;
            if (h.FlatDistance(at) <= LandmarkNearRange || CanSee(b.center))
                if (memory.SawHidingSpot(i, h.Id, b, now)) Found.Add(("hiding_spot", h.Id, b.center));
        }
    }

    // Landmarks (bridges, tunnels, buildings...): remembered once in view or within LandmarkNearRange; visited
    // within LandmarkVisitRange.
    void SenseMapLandmarks(BotMemory memory, float now)
    {
        var all = LandmarkRegistry.All;
        Vector3 at = body.transform.position;
        for (int i = 0; i < all.Count; i++)
        {
            var l = all[i];
            if (l == null) continue;
            bool known = false;
            foreach (var k in memory.Landmarks) if (k.Id == i) { known = true; break; }
            if (known) continue;
            // A lit one is a light in the dark: seen as far as a lit lamp (2026-12-07).
            bool inSight = l.IsLit ? CanSeeLight(l.LightPoint) : CanSee(l.SightPoint);
            if (Flat(l.VisitPosition - at) <= LandmarkNearRange || inSight)
            {
                var partner = l.Crossed ? l.Partner : null;
                Vector3? partnerGround = partner != null ? GroundBelow(partner.VisitPosition) : (Vector3?)null;
                Vector3? axis = l.Crossed && partner == null ? l.CrossAxis : (Vector3?)null;
                if (memory.SawLandmark(i, l.Id, l.kind.ToString().ToLowerInvariant(), GroundBelow(l.VisitPosition), now,
                                       l.SightPoint, l.Crossed, partnerGround, axis, l.IsLit))
                    Found.Add(("landmark", l.Id, l.transform.position));
            }
        }
        Vector3 going = MoveHeading.sqrMagnitude > 0.5f ? MoveHeading : Flat3(Forward);
        memory.VisitLandmarks(at, going, LandmarkPassRange, LandmarkCrossReach, LandmarkCrossDistance);
    }

    // The walkable ground below a point that may hang in the air (landmarks are placed up high to be seen).
    static Vector3 GroundBelow(Vector3 p)
    {
        int ground = LayerMask.GetMask("WhatIsGround");
        if (ground == 0) ground = Physics.DefaultRaycastLayers;
        if (Physics.Raycast(p, Vector3.down, out RaycastHit hit, 60f, ground, QueryTriggerInteraction.Ignore)) p = hit.point;
        var filter = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = 0, areaMask = UnityEngine.AI.NavMesh.AllAreas };
        return UnityEngine.AI.NavMesh.SamplePosition(p, out UnityEngine.AI.NavMeshHit onMesh, 6f, filter) ? onMesh.position : p;
    }

    // Where its chest is above its feet, as seen (the stun's aim point, D38).
    // The flashlight stun's rules as a player learns them by playing (how far the light stuns, how long to hold it,
    // how close it builds faster): the Stalker's settings, never its state. Defaults if there is no Stalker.
    public float StunReach => stalker != null ? stalker.stunMaxDistance : 15f;
    public float StunTime => stalker != null ? stalker.stunDurationRequired : 0.8f;
    public float StunCloseRange => stalker != null ? stalker.closeStunRange : 6f;
    public float StunCloseTime => stalker != null && stalker.closeStunTime > 0f ? Mathf.Min(stalker.closeStunTime, StunTime) : StunTime;

    public float StalkerChestHeight => stalker != null ? stalker.EyeHeightWorld * 0.55f : 1.5f;

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    static Vector3 Flat3(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero; }
}
