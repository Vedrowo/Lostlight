using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// The ritual (roadmap stage 4f, D15 and D32), on the ritual circle.
// - At the start of a run it picks which candles exist: activeCandleCount of the scene's RitualCandles,
//   chosen from a seed (logged, so a run can be reproduced); the others are switched off.
// - The player picks candles up (RitualCandle) and carries them; RitualHud shows them.
// - Using the circle places one carried candle on the next free slot.
// - When every slot has a candle, the Stalker is stopped at once, the candles light one after another,
//   the Stalker is moved into the circle and exorcised (StalkerExorcismEffect), and the truck unlocks.
// - Each pickup makes a ritual sound the Stalker can hear (D39): louder and closer to the player with each candle.
// - The final pickup starts the endgame (D39): the Stalker hunts until the exorcism, and the candles the player
//   still carries pulse every few seconds, so it keeps finding them. It still only hears noises; it is never told
//   where the player is.
// Setup: Lostlight > Ritual > Set Up Ritual Site (on the circle) and Make Ritual Candles From Selection.
public class RitualSite : Interactable, IEpisodeReset
{
    public static RitualSite Current { get; private set; }

    [Header("Ritual (stage 4f)")]
    [Tooltip("Where the candles stand on the circle. One per candle needed.")]
    public Transform[] candleSlots = new Transform[3];
    [Tooltip("Where the Stalker is moved for the exorcism (on its NavMesh). Defaults to the circle's position.")]
    public Transform stalkerPoint;
    [Tooltip("How many of the scene's candles exist in a run. Normally the number of slots.")]
    public int activeCandleCount = 3;
    [Tooltip("Seed for choosing the candles. -1 = new seed every run. The command line -ritualSeed N overrides it.")]
    public int fixedSeed = -1;

    [Header("Aiming at the circle")]
    [Tooltip("How far outside the circle's edge the player may stand (metres, horizontal).")]
    public float edgeReach = 2.5f;
    [Tooltip("How far the look ray reaches (metres from the camera).")]
    public float aimReach = 7f;

    [Header("Ceremony")]
    [Tooltip("Seconds between the candles catching fire.")]
    public float lightInterval = 0.5f;
    [Tooltip("Seconds after the last candle lights before the Stalker appears in the circle.")]
    public float appearDelay = 0.8f;
    [Tooltip("Seconds the Stalker is held in the circle before it fades.")]
    public float holdTime = 1.5f;
    [Tooltip("Seconds the fade-out takes.")]
    public float fadeTime = 3f;
    [Tooltip("Noise radius (metres) when a candle is placed; 0 = silent. PROPOSED value.")]
    public float placeNoise = 20f;

    [Header("Candle ping (D39, PROPOSED values)")]
    [Tooltip("Noise radius (metres) of the 1st, 2nd and 3rd pickup. The Stalker hears it like any noise (half as far through terrain or obstacles).")]
    public float[] pickupPingRadius = { 300f, 450f, 800f };
    [Tooltip("How far (metres) from the player each pickup's noise is placed, in a random direction: the Stalker only learns roughly where.")]
    public float[] pickupPingOffset = { 25f, 15f, 5f };

    [Header("Endgame (D39, PROPOSED values)")]
    [Tooltip("After the final pickup, until the ritual starts: seconds between candle pulses.")]
    public float endgamePulseInterval = 10f;
    [Tooltip("Noise radius (metres) of a pulse.")]
    public float endgamePulseRadius = 800f;
    [Tooltip("How far (metres) from the player a pulse is placed, in a random direction.")]
    public float endgamePulseOffset = 3f;

    [Header("Flame look")]
    [Tooltip("Particle material for the flames (Lostlight > Ritual > Set Up Ritual Site creates one). Keeps the shader in builds.")]
    public Material flameMaterial;

    readonly List<RitualCandle> carried = new List<RitualCandle>();
    readonly List<RitualCandle> placed = new List<RitualCandle>();
    readonly List<RitualCandle> active = new List<RitualCandle>();

    public int SlotCount => candleSlots != null ? candleSlots.Length : 0;
    public int CarriedCount => carried.Count;
    public int PlacedCount => placed.Count;
    public int FoundCount => carried.Count + placed.Count;
    public int ActiveCount => active.Count;
    public int Seed { get; private set; }
    public bool Started { get; private set; }   // all candles placed; the ceremony runs
    public bool Lit { get; private set; }
    public bool Complete { get; private set; }  // the Stalker is gone; the truck is unlocked
    public bool Endgame { get; private set; }   // the final candle was picked up (D39)

    System.Random pingRng;      // own generator, so UnityEngine.Random (and the Stalker traces) is not affected
    float nextPulseTime;
    PlayerMovement player;

    public override string InteractionKind => "ritual_site";

    public override bool CanInteract => !Started && carried.Count > 0 && placed.Count < SlotCount && PlayerCanAct();

    protected override void OnEnable()
    {
        base.OnEnable();
        Current = this;
        EpisodeManager.EpisodeStarted += OnEpisodeStarted;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (Current == this) Current = null;
        EpisodeManager.EpisodeStarted -= OnEpisodeStarted;
    }

    void Start()
    {
        if (promptUI != null) promptUI.SetActive(false);
        EnsureArea();
        ChooseCandles(ResolveSeed(fixedSeed, System.Environment.TickCount & int.MaxValue));
        RitualHud.Ensure(this);
    }

    // ---------- Aiming: any part of the circle counts ----------

    bool areaKnown;
    Vector3 areaCentre;
    float areaRadius;
    Transform playerRoot;

    // The circle's outline: its own renderers (not the candles placed on it), measured once.
    void EnsureArea()
    {
        if (areaKnown) return;
        areaKnown = true;
        bool found = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r.GetComponentInParent<RitualCandle>() != null) continue;
            if (!found) { b = r.bounds; found = true; }
            else b.Encapsulate(r.bounds);
        }
        areaCentre = b.center;
        areaRadius = found ? Mathf.Max(0.5f, Mathf.Max(b.extents.x, b.extents.z)) : 1.5f;
    }

    // In reach when the player stands within edgeReach of the circle and the look ray lands inside it.
    public override bool IsInReach(Vector3 playerBody, Vector3 cameraPosition, Vector3 cameraForward, out float angle)
    {
        angle = 180f;
        EnsureArea();
        Vector2 centre = new Vector2(areaCentre.x, areaCentre.z);
        if (Vector2.Distance(new Vector2(playerBody.x, playerBody.z), centre) > areaRadius + edgeReach) return false;

        if (playerRoot == null)
        {
            var pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) playerRoot = pm.transform;
        }
        var hits = Physics.RaycastAll(cameraPosition, cameraForward, aimReach, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 aim = default;
        foreach (var h in hits)
        {
            if (playerRoot != null && h.collider.transform.IsChildOf(playerRoot)) continue;
            if (h.distance < best) { best = h.distance; aim = h.point; }
        }
        if (best == float.MaxValue) return false;
        if (Vector2.Distance(new Vector2(aim.x, aim.z), centre) > areaRadius) return false;

        angle = 0f;
        return true;
    }

    // ---------- Run setup ----------

    // `inEpisodeReset`: the episode's run log opens after the resets (EpisodeManager), so the setup is logged then.
    void ChooseCandles(int seed, bool inEpisodeReset = false)
    {
        var all = new List<RitualCandle>(FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        all.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        Seed = seed;
        int count = Mathf.Min(activeCandleCount, all.Count);
        if (all.Count < SlotCount)
            Debug.LogWarning($"[Ritual] Only {all.Count} candle(s) in the scene for {SlotCount} slots; the ritual cannot be completed.");

        var chosen = new HashSet<int>(PickActive(all.Count, count, Seed));
        var ids = new List<string>();
        for (int i = 0; i < all.Count; i++)
        {
            bool on = chosen.Contains(i);
            all[i].Bind(this);
            all[i].gameObject.SetActive(on);
            if (on) { active.Add(all[i]); ids.Add(all[i].Id); }
        }

        setupCandidates = all.Count;
        setupActive = string.Join(",", ids);
        setupLogPending = inEpisodeReset;
        if (!setupLogPending) LogSetup();
        Debug.Log($"[Ritual] Seed {Seed}: candles {string.Join(", ", ids)} are in this run.");
    }

    int setupCandidates;
    string setupActive = "";
    bool setupLogPending;

    void LogSetup()
    {
        setupLogPending = false;
        RunLog.Event("ritual.setup")
            .Int("seed", Seed)
            .Int("candidates", setupCandidates)
            .Int("slots", SlotCount)
            .Str("active", setupActive)
            .Vec("site_pos", transform.position)
            .Send();
    }

    void OnEpisodeStarted(EpisodeInfo episode)
    {
        if (setupLogPending) LogSetup();
    }

    // -ritualSeed wins, then the Inspector's fixed seed, then `otherwise` (a new run: the clock; an episode: its seed).
    static int ResolveSeed(int fixedSeed, int otherwise)
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-ritualSeed");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int fromArgs)) return fromArgs;
        if (fixedSeed >= 0) return fixedSeed;
        return otherwise;
    }

    // Which of `total` candidates are used: `count` distinct indices, the same for the same seed.
    // System.Random, so UnityEngine.Random (and with it the Stalker traces) is not affected.
    public static int[] PickActive(int total, int count, int seed)
    {
        count = Mathf.Clamp(count, 0, total);
        var order = new int[total];
        for (int i = 0; i < total; i++) order[i] = i;
        var rng = new System.Random(seed);
        for (int i = 0; i < count; i++)
        {
            int j = rng.Next(i, total);
            (order[i], order[j]) = (order[j], order[i]);
        }
        var result = new int[count];
        System.Array.Copy(order, result, count);
        System.Array.Sort(result);
        return result;
    }

    // ---------- Candles ----------

    // Whether the player is in normal play (not caught, dragged, dead or gone).
    public static bool PlayerCanAct()
    {
        if (GameManager.Instance == null) return true;
        switch (GameManager.Instance.currentState)
        {
            case GameState.Exploration:
            case GameState.Chased:
            case GameState.StalkerSearching:
            case GameState.EscapeSequence:
                return true;
            default:
                return false;
        }
    }

    public void PickUp(RitualCandle candle, Vector3 playerPosition)
    {
        if (candle == null || carried.Contains(candle) || placed.Contains(candle)) return;
        carried.Add(candle);
        candle.gameObject.SetActive(false);
        RunLog.Event("ritual.candle_picked")
            .Str("id", candle.Id)
            .Int("carried", carried.Count)
            .Int("found", FoundCount)
            .Vec("p_pos", playerPosition)
            .Send();

        // The pickup is heard (D39): louder and closer to the player with each candle.
        int i = Mathf.Max(FoundCount - 1, 0);
        float radius = PickFrom(pickupPingRadius, i);
        float offset = PickFrom(pickupPingOffset, i);
        Ping(playerPosition, radius, offset, "candle_ping");

        if (!Endgame && FoundCount >= SlotCount && SlotCount > 0)
            StartEndgame();
    }

    static float PickFrom(float[] values, int i) =>
        values != null && values.Length > 0 ? values[Mathf.Min(i, values.Length - 1)] : 0f;

    // ---------- Endgame (D39) ----------

    void StartEndgame()
    {
        Endgame = true;
        nextPulseTime = EpisodeClock.Now + endgamePulseInterval;
        RunLog.Event("ritual.endgame").Int("carried", carried.Count).Int("placed", placed.Count).Send();
        Debug.Log("[Ritual] Final candle taken: the Stalker hunts until the exorcism.");
        var stalker = FindAnyObjectByType<StalkerMove>();
        if (stalker != null) stalker.BeginRitualEndgame();
    }

    void Update()
    {
        if (!Endgame || Started || EpisodeClock.Now < nextPulseTime) return;
        nextPulseTime = EpisodeClock.Now + endgamePulseInterval;
        if (!PlayerCanAct()) return;
        if (player == null) player = FindAnyObjectByType<PlayerMovement>();
        if (player != null) Ping(player.transform.position, endgamePulseRadius, endgamePulseOffset, "candle_pulse");
    }

    // A ritual noise near the player: somewhere within `offset` metres of them, in a random direction.
    void Ping(Vector3 playerPosition, float radius, float offset, string kind)
    {
        if (radius <= 0f) return;
        if (pingRng == null) pingRng = new System.Random(Seed ^ 0x2a5f);
        float angle = (float)(pingRng.NextDouble() * System.Math.PI * 2.0);
        float dist = offset * Mathf.Sqrt((float)pingRng.NextDouble());
        Vector3 pos = playerPosition + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
        NoiseSystem.Emit(pos, radius, NoiseSource.Player, kind, ignoresCover: true);   // a ritual sound: hills do not halve it (2026-11-28)
    }

    public override void Interact(PlayerInteractor interactor)
    {
        if (!CanInteract) return;
        var candle = carried[0];
        carried.RemoveAt(0);
        Transform slot = candleSlots[placed.Count];
        placed.Add(candle);
        candle.PlaceOn(slot != null ? slot : transform);

        RunLog.Event("ritual.candle_placed")
            .Str("id", candle.Id)
            .Int("slot", placed.Count - 1)
            .Int("placed", placed.Count)
            .Send();
        if (placeNoise > 0f)
            NoiseSystem.Emit(candle.transform.position, placeNoise, NoiseSource.Player, "ritual");

        if (placed.Count >= SlotCount)
            StartCoroutine(Ceremony());
    }

    // ---------- Ceremony ----------

    IEnumerator Ceremony()
    {
        Started = true;
        RunLog.Event("ritual.started").Send();

        // The Stalker is stopped at once, so it cannot catch the player during the ceremony.
        var stalker = FindAnyObjectByType<StalkerMove>();
        if (stalker != null) stalker.Exorcise();

        foreach (var candle in placed)
        {
            candle.Ignite(flameMaterial);
            yield return new WaitForSeconds(lightInterval);
        }
        Lit = true;
        RunLog.Event("ritual.lit").Send();

        yield return new WaitForSeconds(appearDelay);

        if (stalker != null)
        {
            Vector3 point = stalkerPoint != null ? stalkerPoint.position : transform.position;
            stalker.PlaceForExorcism(point);
            var effect = stalker.gameObject.AddComponent<StalkerExorcismEffect>();
            yield return effect.Play(transform.position, holdTime, fadeTime);
        }

        Complete = true;
        RunLog.Event("ritual.complete").Send();
        Debug.Log("[Ritual] Complete: the Stalker is gone and the truck is unlocked.");
    }

    void OnDrawGizmos()
    {
        if (candleSlots != null)
        {
            Gizmos.color = new Color(1f, 0.6f, 0.2f);
            foreach (var s in candleSlots)
                if (s != null) Gizmos.DrawWireSphere(s.position, 0.15f);
        }
        if (stalkerPoint != null)
        {
            Gizmos.color = new Color(0.6f, 0.8f, 1f);
            Gizmos.DrawWireSphere(stalkerPoint.position, 0.6f);
        }
    }

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.Ritual;

    struct CandleStart
    {
        public RitualCandle Candle;
        public Transform Parent;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
    }
    readonly List<CandleStart> candleStarts = new List<CandleStart>();

    public void CaptureEpisodeStart()
    {
        candleStarts.Clear();
        foreach (var c in FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Transform tf = c.transform;
            candleStarts.Add(new CandleStart { Candle = c, Parent = tf.parent, LocalPosition = tf.localPosition, LocalRotation = tf.localRotation });
        }
    }

    // No candles found, placed or lit; the candles back where the owner put them; a new choice of candles
    // from the episode's seed (unless -ritualSeed or the fixed seed say otherwise).
    public void ResetForEpisode(EpisodeInfo episode)
    {
        StopAllCoroutines();   // a ceremony in progress
        carried.Clear();
        placed.Clear();
        active.Clear();
        Started = Lit = Complete = Endgame = false;
        pingRng = null;
        nextPulseTime = 0f;

        foreach (var s in candleStarts)
        {
            if (s.Candle == null) continue;
            s.Candle.ResetCandle();
            Transform tf = s.Candle.transform;
            tf.SetParent(s.Parent, false);
            tf.localPosition = s.LocalPosition;
            tf.localRotation = s.LocalRotation;
        }
        ChooseCandles(ResolveSeed(fixedSeed, episode.Seed & int.MaxValue), inEpisodeReset: true);
    }
}
