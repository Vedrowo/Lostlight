using System.Collections.Generic;
using UnityEngine;

// The player bot's senses (stage 6a, D47, Documentation/STAGE6_PLAN.md 3.1): what a person at the screen could
// know, written into BotMemory. Sight of the Stalker, the candles, the candle spots and the guide lamps follows
// BotSight (view cone, light, line of sight); hearing is NoiseHearing for the Stalker's noises, the rules the
// Stalker hears the player by (D22); its own state is what the HUD shows.
//
// What it reads from the world is what is on the screen: where the Stalker's head and chest are when they are in
// view and visible (its renderers drawn), whether a candle object is there to be drawn, whether a lamp is lit.
// It never reads the Stalker's mode, target or memory, GameState, or which candle spots are in the run.
// Occluders are the Stalker's own sight occluders (StalkerMove.obstacleMask), so the two see each other alike.
public class BotSenses
{
    // How close a spot has to be to notice that no candle is there (PROPOSED).
    public const float EmptyCheckRange = 25f;
    // How far from a lit lamp the candle spot it guides to may be (PROPOSED). The owner's lamps hang 8 to 62 m from
    // their spot (2026-12-05); the nearest two spots are about 90 m apart, so a lamp never hints the wrong one.
    public const float LampToSpotRange = 70f;
    public const float CandleLookHeight = 0.15f;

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
    public bool StalkerVisibleNow { get; private set; }
    public int LampsInView { get; private set; }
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
    Renderer[] stalkerRenderers;
    SunlightControl sun;
    RitualSite ritual;
    readonly List<RitualCandle> candles = new List<RitualCandle>();   // one per possible spot, sorted by id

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

    // The scene's Stalker, sky, ritual and the possible candle spots (static map knowledge, D47).
    public void FindWorld()
    {
        stalker = Object.FindAnyObjectByType<StalkerMove>();
        stalkerRenderers = stalker != null ? stalker.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        occluders = stalker != null && stalker.obstacleMask.value != 0 ? stalker.obstacleMask : (LayerMask)LayerMask.GetMask("WhatIsGround", "VisionObstacle");
        sun = Object.FindAnyObjectByType<SunlightControl>();
        ritual = RitualSite.Current != null ? RitualSite.Current : Object.FindAnyObjectByType<RitualSite>();
        candles.Clear();
        candles.AddRange(Object.FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        candles.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    // The candle id of each spot, for the log (spots are named after the candle that stands there in the scene).
    public string SpotId(int spot) => spot >= 0 && spot < candles.Count && candles[spot] != null ? candles[spot].Id : "?";

    // Where the candle spots are: where the candles stand before anything is picked up. Read at an episode start.
    public List<Vector3> CandleSpotPositions()
    {
        var list = new List<Vector3>();
        foreach (var c in candles) list.Add(c.transform.position);
        return list;
    }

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

        ReadSelf();
        memory.Visited(State.Zone, now);
        SenseStalker(memory, now);
        SenseCandles(memory, now);
        SenseLamps(memory, now);
    }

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

    public bool InBeam(Vector3 point)
    {
        if (flashlight == null || !flashlight.IsOn || flashlight.flashlight == null) return false;
        Transform beam = flashlight.flashlight.transform;
        return BotSight.InCone(beam.position, beam.forward, point, flashlight.flashlight.spotAngle * 0.5f);
    }

    public static bool NearLitLamp(Vector3 point)
    {
        var lamps = GuideLamp.All;
        for (int i = 0; i < lamps.Count; i++)
            if (lamps[i] != null && lamps[i].IsLit && Vector3.Distance(lamps[i].LightPosition, point) <= BotSight.LampLitRadius) return true;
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
        CandlesInView.Clear();
        for (int i = 0; i < candles.Count && i < memory.Spots.Count; i++)
        {
            var c = candles[i];
            bool waiting = c != null && c.gameObject.activeInHierarchy && !c.IsPlaced;   // drawn at its spot
            Vector3 spot = memory.Spots[i].Position + Vector3.up * CandleLookHeight;
            if (waiting)
            {
                if (CanSee(c.transform.position + Vector3.up * CandleLookHeight))
                {
                    CandlesInView.Add(i);
                    memory.SawCandleAt(i, now);
                }
            }
            else if (Vector3.Distance(Eye, spot) <= EmptyCheckRange && CanSee(spot))
            {
                memory.SawSpotEmpty(i, now);
            }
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
            if (Vector3.Distance(Eye, p) > BotSight.LampRange || !BotSight.InCone(Eye, Forward, p, ViewHalfAngle)) continue;
            if (!BotSight.ClearLine(Eye, p, occluders)) continue;
            LampsInView++;
            memory.SawLampNear(memory.NearestSpot(p, LampToSpotRange), now);
        }
    }
}
