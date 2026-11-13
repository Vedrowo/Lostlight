using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Structured gameplay log: one JSON object per line (JSON Lines), one file per run.
// Format and event catalogue: Documentation/DATA_COLLECTION.md.
//
// Usage:
//   RunLog.Event("stalker.detected").Str("sense", "sight").Num("dist", d).Send();
// Calls are cheap no-ops when no run is active, so gameplay code can log unconditionally.
public static class RunLog
{
    public const int SchemaVersion = 1;

    // Disabled with the command-line argument -noRunLog.
    public static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-noRunLog") < 0;

    // Game seconds between "sample" lines.
    public static float SampleInterval = 0.5f;

    public static bool IsRunActive => writer != null;
    public static string RunId { get; private set; }
    public static string FilePath { get; private set; }

    static StreamWriter writer;
    static readonly StringBuilder line = new StringBuilder(512);
    static float runStartGameTime;
    static float runStartRealTime;
    static float lastFlushRealTime;
    static long sequence;
    static string outcome;
    static RunLogSampler sampler;

    // Starts a run. Ends any run already in progress.
    public static void BeginRun(string scene)
    {
        if (!Enabled) return;
        if (IsRunActive) EndRun("superseded");

        RunId = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" +
                Guid.NewGuid().ToString("N").Substring(0, 6);

        try
        {
            string dir = ResolveDirectory();
            Directory.CreateDirectory(dir);
            FilePath = Path.Combine(dir, RunId + ".jsonl");
            writer = new StreamWriter(FilePath, false, new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[RunLog] Could not open log file, logging disabled for this run: {e.Message}");
            writer = null;
            return;
        }

        runStartGameTime = Time.time;
        runStartRealTime = Time.realtimeSinceStartup;
        lastFlushRealTime = runStartRealTime;
        sequence = 0;
        outcome = "none";

        Event("run.start")
            .Int("schema", SchemaVersion)
            .Str("scene", scene)
            .Str("app_version", Application.version)
            .Str("unity", Application.unityVersion)
            .Str("platform", Application.platform.ToString())
            .Bool("editor", Application.isEditor)
            .Str("started_at", DateTime.Now.ToString("o", CultureInfo.InvariantCulture))
            .Num("time_scale", Time.timeScale)
            .Num("fixed_dt", Time.fixedDeltaTime)
            .Num("sample_interval", SampleInterval)
            .Null("seed") // Random seeding is not controlled yet (roadmap stage 5).
            .Str("player_type", CurrentPlayerType())
            .Send();

        Application.quitting -= OnQuitting;
        Application.quitting += OnQuitting;

        var go = new GameObject("_RunLogSampler");
        sampler = go.AddComponent<RunLogSampler>();

        Debug.Log($"[RunLog] Run {RunId} logging to {FilePath}");
    }

    // Records how the run ended (for example "escaped", "died"). The last value set wins.
    public static void SetOutcome(string value)
    {
        if (IsRunActive) outcome = value;
    }

    public static void EndRun(string reason)
    {
        if (!IsRunActive) return;

        // Event() has already counted this line, so "sequence" is the total including run.end.
        Event("run.end")
            .Str("reason", reason)
            .Str("outcome", outcome)
            .Num("duration", Time.time - runStartGameTime)
            .Num("duration_real", Time.realtimeSinceStartup - runStartRealTime)
            .Int("lines", sequence)
            .Send();

        try { writer.Flush(); writer.Dispose(); }
        catch (Exception e) { Debug.LogWarning($"[RunLog] Error closing log: {e.Message}"); }
        writer = null;

        if (sampler != null)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(sampler.gameObject);
            else UnityEngine.Object.DestroyImmediate(sampler.gameObject);
        }
        sampler = null;
        Application.quitting -= OnQuitting;
    }

    // Starts a log line. Add fields, then call Send().
    public static Entry Event(string type)
    {
        if (!IsRunActive) return default;

        line.Clear();
        line.Append("{\"run\":\"").Append(RunId).Append('"');
        line.Append(",\"seq\":").Append(sequence++);
        line.Append(",\"t\":").Append(Fmt(Time.time - runStartGameTime));
        line.Append(",\"rt\":").Append(Fmt(Time.realtimeSinceStartup - runStartRealTime));
        line.Append(",\"frame\":").Append(Time.frameCount);
        line.Append(",\"type\":");
        AppendString(type);
        if (GameManager.Instance != null)
        {
            line.Append(",\"gs\":");
            AppendString(GameManager.Instance.currentState.ToString());
        }
        return new Entry(true);
    }

    static void OnQuitting() => EndRun("quit");

    // Who is playing, from the active input source ("human", "bot:...", or "none" without a player).
    static string CurrentPlayerType()
    {
        var router = PlayerInputRouter.Find();
        return router != null ? router.Source.Kind : "none";
    }

    static string ResolveDirectory()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-runLogDir");
        if (i >= 0 && i + 1 < args.Length) return args[i + 1];

        // Editor: <project>/ml/runs/gameplay (ignored by git). Builds: persistent data folder.
        if (Application.isEditor)
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ml", "runs", "gameplay");
        return Path.Combine(Application.persistentDataPath, "runs");
    }

    static void Commit()
    {
        line.Append('}');
        try
        {
            writer.WriteLine(line.ToString());
            // Flush about once a second so a crash loses little data.
            if (Time.realtimeSinceStartup - lastFlushRealTime > 1f)
            {
                writer.Flush();
                lastFlushRealTime = Time.realtimeSinceStartup;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[RunLog] Write failed, closing log: {e.Message}");
            try { writer.Dispose(); } catch { }
            writer = null;
        }
    }

    static string Fmt(float v)
    {
        if (float.IsNaN(v) || float.IsInfinity(v)) return "null";
        return Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
    }

    static void AppendKey(string key)
    {
        line.Append(',');
        AppendString(key);
        line.Append(':');
    }

    static void AppendString(string s)
    {
        if (s == null) { line.Append("null"); return; }
        line.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': line.Append("\\\""); break;
                case '\\': line.Append("\\\\"); break;
                case '\n': line.Append("\\n"); break;
                case '\r': line.Append("\\r"); break;
                case '\t': line.Append("\\t"); break;
                default:
                    if (c < 0x20) line.Append("\\u").Append(((int)c).ToString("x4"));
                    else line.Append(c);
                    break;
            }
        }
        line.Append('"');
    }

    // Field builder for one log line. A default (inactive) entry ignores every call.
    public readonly struct Entry
    {
        readonly bool active;
        public Entry(bool active) { this.active = active; }

        public Entry Str(string key, string value)
        {
            if (active) { AppendKey(key); AppendString(value); }
            return this;
        }

        public Entry Num(string key, float value)
        {
            if (active) { AppendKey(key); line.Append(Fmt(value)); }
            return this;
        }

        public Entry Int(string key, long value)
        {
            if (active) { AppendKey(key); line.Append(value.ToString(CultureInfo.InvariantCulture)); }
            return this;
        }

        public Entry Bool(string key, bool value)
        {
            if (active) { AppendKey(key); line.Append(value ? "true" : "false"); }
            return this;
        }

        public Entry Vec(string key, Vector3 v)
        {
            if (active)
            {
                AppendKey(key);
                line.Append('[').Append(Fmt(v.x)).Append(',').Append(Fmt(v.y)).Append(',').Append(Fmt(v.z)).Append(']');
            }
            return this;
        }

        public Entry Null(string key)
        {
            if (active) { AppendKey(key); line.Append("null"); }
            return this;
        }

        public void Send()
        {
            if (active && IsRunActive) Commit();
        }
    }
}
