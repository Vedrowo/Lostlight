using UnityEngine;

// Measures how much faster than real time the current scene can simulate.
// Add it at runtime (menu: Lostlight > ML > Add Sim Speed Probe) and read the Console.
// Roadmap stage 0; reused later when tuning training speed.
public class SimSpeedProbe : MonoBehaviour
{
    [Tooltip("Time scale to request. ML-Agents training uses 20 by default.")]
    public float targetTimeScale = 20f;
    [Tooltip("Real seconds between log lines.")]
    public float reportInterval = 5f;

    [Tooltip("If above zero, quit the application after this many real seconds (used for unattended runs).")]
    public float quitAfterRealSeconds = 0f;

    // Unattended use in a built player: launch with -simSpeedProbe [-simSpeedProbeSeconds N] [-simSpeedProbeScale S].
    // Has no effect unless the argument is present.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void BootstrapFromCommandLine()
    {
        var args = System.Environment.GetCommandLineArgs();
        if (System.Array.IndexOf(args, "-simSpeedProbe") < 0) return;

        var go = new GameObject("_SimSpeedProbe");
        DontDestroyOnLoad(go);
        go.SetActive(false);
        var probe = go.AddComponent<SimSpeedProbe>();
        probe.quitAfterRealSeconds = ReadFloatArg(args, "-simSpeedProbeSeconds", 60f);
        probe.targetTimeScale = ReadFloatArg(args, "-simSpeedProbeScale", probe.targetTimeScale);
        go.SetActive(true);
    }

    static float ReadFloatArg(string[] args, string name, float fallback)
    {
        int i = System.Array.IndexOf(args, name);
        if (i >= 0 && i + 1 < args.Length &&
            float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float v))
            return v;
        return fallback;
    }

    float originalTimeScale;
    float startRealTime;
    float originalMaxDelta;
    float windowRealStart;
    float windowGameStart;
    int windowFrames;
    int windowFixedSteps;

    void OnEnable()
    {
        originalTimeScale = Time.timeScale;
        originalMaxDelta = Time.maximumDeltaTime;

        Time.timeScale = targetTimeScale;
        // Allow a single frame to advance far enough that the time scale is not capped by the frame-time limit.
        Time.maximumDeltaTime = Mathf.Max(originalMaxDelta, Time.fixedDeltaTime * targetTimeScale);

        ResetWindow();
        startRealTime = Time.realtimeSinceStartup;
        Debug.Log($"[SimSpeedProbe] Started: timeScale={targetTimeScale}, fixedDeltaTime={Time.fixedDeltaTime}");
    }

    void OnDisable()
    {
        Time.timeScale = originalTimeScale;
        Time.maximumDeltaTime = originalMaxDelta;
    }

    void FixedUpdate()
    {
        windowFixedSteps++;
    }

    void Update()
    {
        windowFrames++;

        if (quitAfterRealSeconds > 0f && Time.realtimeSinceStartup - startRealTime >= quitAfterRealSeconds)
        {
            Debug.Log("[SimSpeedProbe] Finished, quitting.");
            Application.Quit();
            quitAfterRealSeconds = 0f;
        }

        float realElapsed = Time.realtimeSinceStartup - windowRealStart;
        if (realElapsed < reportInterval) return;

        float gameElapsed = Time.time - windowGameStart;
        Debug.Log(string.Format(
            "[SimSpeedProbe] speed {0:F1}x real time (requested {1:F0}x) | {2:F0} rendered frames/s | {3:F0} physics steps/s",
            gameElapsed / realElapsed, targetTimeScale,
            windowFrames / realElapsed, windowFixedSteps / realElapsed));

        ResetWindow();
    }

    void ResetWindow()
    {
        windowRealStart = Time.realtimeSinceStartup;
        windowGameStart = Time.time;
        windowFrames = 0;
        windowFixedSteps = 0;
    }
}
