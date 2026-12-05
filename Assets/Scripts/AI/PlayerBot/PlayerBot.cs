using UnityEngine;

// The player bot (stage 6, D3, D11, D47; Documentation/STAGE6_PLAN.md). On the Player, added at runtime.
// Layers like the Stalker's: senses (BotSenses, BotSight), memory (BotMemory), and from step 6b on, decisions and
// the driver that turns them into input. The bot only ever plays through an IPlayerInputSource.
//
// Step 6a: senses and memory only, with a debug overlay and gizmos, so what the bot perceives can be checked
// against what a person sees. It changes nothing in the game: it only looks (raycasts) and listens.
// Lostlight > Player Bot > Show Bot Senses adds it to the player in Play mode while you play yourself.
[DisallowMultipleComponent]
public class PlayerBot : MonoBehaviour, IEpisodeReset
{
    [Tooltip("Seconds between looks and listens (PROPOSED).")]
    public float senseInterval = 0.1f;
    [Tooltip("Draw what the bot perceives on screen (Editor and development builds).")]
    public bool showOverlay = true;

    public BotMemory Memory { get; } = new BotMemory();
    public BotSenses Senses { get; private set; }

    float nextSense;
    bool started;

    void Start()
    {
        var body = GetComponent<PlayerMovement>();
        if (body == null) { Debug.LogWarning("PlayerBot: not on the player; switched off.", this); enabled = false; return; }
        Senses = new BotSenses(body);
        Memory.Reset(Senses.CandleSpotPositions());
        Senses.StartListening();
        started = true;
    }

    void OnEnable() { if (started) Senses.StartListening(); }
    void OnDisable() { if (Senses != null) Senses.StopListening(); }

    void Update()
    {
        if (!started) return;
        float now = EpisodeClock.Now;
        if (now < nextSense) return;
        nextSense = now + senseInterval;
        Senses.Sense(Memory, now);
        LogChanges(now);
    }

    // ---------- Log (what the bot believed; the true state is in the samples) ----------

    bool loggedInView;
    float loggedHeardAt = float.NegativeInfinity;
    BotMemory.SpotState[] loggedSpots = new BotMemory.SpotState[0];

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
        if (loggedSpots.Length != Memory.Spots.Count) ResetLoggedSpots();
        for (int i = 0; i < Memory.Spots.Count; i++)
        {
            if (Memory.Spots[i].State == loggedSpots[i]) continue;
            loggedSpots[i] = Memory.Spots[i].State;
            RunLog.Event("bot.spot").Str("spot", Senses.SpotId(i)).Str("state", loggedSpots[i].ToString().ToLowerInvariant())
                .Num("dist", Vector3.Distance(transform.position, Memory.Spots[i].Position)).Send();
        }
    }

    void ResetLoggedSpots()
    {
        loggedSpots = new BotMemory.SpotState[Memory.Spots.Count];
        loggedInView = false;
        loggedHeardAt = float.NegativeInfinity;
    }

    // ---------- Episode reset (stage 5b) ----------

    public int ResetOrder => EpisodeResetOrder.Camera + 10;   // after the ritual has put the candles back
    public void CaptureEpisodeStart() { }
    public void ResetForEpisode(EpisodeInfo episode)
    {
        if (!started) return;
        Senses.StopListening();
        Senses.FindWorld();
        Memory.Reset(Senses.CandleSpotPositions());
        ResetLoggedSpots();
        Senses.StartListening();
        nextSense = 0f;
    }

    // ---------- Debug view ----------

    GUIStyle style;

    void OnGUI()
    {
        if (!showOverlay || !started || Application.isBatchMode || !(Application.isEditor || Debug.isDebugBuild)) return;
        if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = true };
        GUI.Box(new Rect(10, 10, 390, 300), Describe(EpisodeClock.Now), style);
    }

    public string Describe(float now)
    {
        var s = Senses.State;
        var sb = new System.Text.StringBuilder();
        sb.Append("<b>Player bot senses</b> (stage 6a)\n");
        sb.Append($"Sun {Senses.SunElevation:F0}°, daylight range {Senses.DaylightRange:F0} m, view ±{Senses.ViewHalfAngle:F0}°\n");
        sb.Append("Stalker: ").Append(Senses.StalkerVisibleNow ? "<color=red>IN VIEW</color>" : "not in view");
        if (Memory.LastStalkerPosition(now, out Vector3 p, out float age))
            sb.Append($", last sensed {age:F1} s ago, {Vector3.Distance(transform.position, p):F0} m away");
        sb.Append('\n');
        if (!float.IsNegativeInfinity(Memory.StalkerHeardAt))
            sb.Append($"Heard: {Memory.StalkerHeardKind} {Memory.SinceHeard(now):F1} s ago, {Memory.StalkerHeardDistance:F0} m\n");
        sb.Append("Candle spots: ");
        for (int i = 0; i < Memory.Spots.Count; i++)
        {
            var spot = Memory.Spots[i];
            string c = spot.State == BotMemory.SpotState.CandleSeen ? "lime" : spot.State == BotMemory.SpotState.Hinted ? "yellow" : spot.State == BotMemory.SpotState.Empty ? "grey" : "white";
            sb.Append($"<color={c}>{i + 1}:{spot.State}</color> ");
        }
        sb.Append($"\nCandles in view {Senses.CandlesInView.Count}, lit lamps in view {Senses.LampsInView}\n");
        sb.Append($"Health {s.Health}, stamina {s.Stamina01:P0}, light {(s.FlashlightOn ? "on" : "off")} {s.Battery:F0} %\n");
        sb.Append($"Hidden {s.Hidden}, crouching {s.Crouching}, zone {s.Zone}\n");
        sb.Append($"Candles carried {s.CandlesCarried}, placed {s.CandlesPlaced}, ritual done {s.RitualComplete}\n");
        sb.Append($"Prompt: {(string.IsNullOrEmpty(s.Prompt) ? "-" : s.Prompt)}");
        return sb.ToString();
    }

    void OnDrawGizmos()
    {
        if (!started) return;
        float now = EpisodeClock.Now;
        foreach (var spot in Memory.Spots)
        {
            Gizmos.color = spot.State == BotMemory.SpotState.CandleSeen ? Color.green
                         : spot.State == BotMemory.SpotState.Hinted ? Color.yellow
                         : spot.State == BotMemory.SpotState.Empty ? Color.grey : Color.white;
            Gizmos.DrawWireSphere(spot.Position, 1.5f);
        }
        if (Memory.LastStalkerPosition(now, out Vector3 p, out float age))
        {
            Gizmos.color = Senses.StalkerVisibleNow ? Color.red : new Color(1f, 0.5f, 0f, Mathf.Clamp01(1f - age / 30f));
            Gizmos.DrawLine(Senses.Eye, p + Vector3.up);
            Gizmos.DrawWireSphere(p + Vector3.up, 1f);
        }
        // The view cone's edges at the daylight range.
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        Vector3 f = Senses.Forward;
        Vector3 left = Quaternion.AngleAxis(-Senses.ViewHalfAngle, Vector3.up) * f;
        Vector3 right = Quaternion.AngleAxis(Senses.ViewHalfAngle, Vector3.up) * f;
        Gizmos.DrawLine(Senses.Eye, Senses.Eye + left * Senses.DaylightRange);
        Gizmos.DrawLine(Senses.Eye, Senses.Eye + right * Senses.DaylightRange);
    }
}
