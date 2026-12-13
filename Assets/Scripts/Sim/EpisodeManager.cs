using System;
using System.Collections.Generic;
using UnityEngine;

// The episode loop for training runs (roadmap stage 5b, D45, Documentation/STAGE5_PLAN.md 3.3 and 3.4):
// reset -> run -> end (reason) -> log -> reset, without reloading the scene.
//
// Stage 5c: each episode starts from a preset (EpisodeStarts): "game" puts the player where the game starts them and
// the Stalker on a random point chosen from the episode's seed, "random" both on random points; "scene" keeps the scene's positions (the 5b behaviour, the default, used by
// the trace harness). With a preset other than "scene" the first episode is reset as well, right after the scene's
// Start methods, so every episode, the first included, starts the same way for the same seed.
//
// An episode ends when the player dies (stalker_win), escapes (player_win), the time limit passes (timeout), or
// EndEpisode is called (for example by the trace harness). The next episode starts at the beginning of the next
// frame: UnityEngine.Random is seeded with the episode's seed, the episode clock is restarted, and every
// IEpisodeReset component is reset in ResetOrder. Each episode gets its own run log.
//
// Nothing creates this in the game; TrainingSession (the -training flag in a player, or the Editor menu
// Lostlight > Training) and the trace harness's "reset" scenario do.
// Runs first in every frame, so a reset happens before any other script's FixedUpdate or Update, as the
// Start methods do on load.
[DefaultExecutionOrder(-32000)]
public class EpisodeManager : MonoBehaviour
{
    public static EpisodeManager Instance { get; private set; }

    // After a reset, before any other script runs in that frame. Not raised for the first episode.
    public static event Action<EpisodeInfo> EpisodeStarted;
    // When an episode ends, with its end reason, before the run log is closed.
    public static event Action<EpisodeInfo, string> EpisodeEnded;

    [Tooltip("Game seconds before an episode ends as a timeout (PROPOSED: 20 game minutes since 2026-12-08, was 10 (STAGE5_PLAN.md 3.4)). 0: no limit.")]
    public float maxEpisodeSeconds = 1200f;
    [Tooltip("Stop after this many episodes (0: run until stopped).")]
    public int maxEpisodes = 0;
    [Tooltip("Quit the application after the last episode (headless runs).")]
    public bool quitWhenDone = true;

    [Tooltip("Start preset (EpisodeStarts): \"game\" (random starts from the seed) or \"scene\" (the scene's positions).")]
    public string preset = EpisodeStarts.Scene;

    // The run's seed. Episode n's seed is EpisodeStarts.SeedFor(runSeed, n), unless SeedForEpisode says otherwise
    // (the trace harness gives every episode the same seed).
    public int runSeed;
    public Func<int, int> SeedForEpisode;

    public int SeedOf(int episode) => SeedForEpisode != null ? SeedForEpisode(episode) : EpisodeStarts.SeedFor(runSeed, episode);

    public EpisodeInfo Current { get; private set; }
    public bool Finished { get; private set; }
    public int ResettableCount => resettables != null ? resettables.Count : 0;

    // Game time at which every episode of a run with a start preset begins (episode clock).
    const double TrainingClockStart = 1.0;

    List<IEpisodeReset> resettables;
    // The clock as the first frame saw it: Start and Update read the frame time, FixedUpdate the fixed time
    // (a step behind in the first frame). A reset frame gives the same readings (EpisodeClock.Restart).
    double startFrameTime;
    double startFixedTime;
    bool startTimeKnown;
    bool captured;
    bool resetPending;
    int endFrame = -1;

    public static EpisodeManager Create(int runSeed, string preset = EpisodeStarts.Scene)
    {
        var go = new GameObject("_EpisodeManager");
        var m = go.AddComponent<EpisodeManager>();
        m.runSeed = runSeed;
        m.preset = preset;
        return m;
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    // Runs before the other Start methods of the first frame (execution order), so it reads the time they read.
    void Start()
    {
        startFrameTime = EpisodeClock.RawNow;
        startTimeKnown = true;
    }

    float EpisodeSeconds => EpisodeClock.Now - (float)startFrameTime;

    void OnEnable() => TrainingMode.EpisodeEnded += OnGameEnded;
    void OnDisable() => TrainingMode.EpisodeEnded -= OnGameEnded;

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void FixedUpdate() => BeginFrame(true);

    void Update()
    {
        BeginFrame(false);
        if (Finished || resetPending) return;
        if (maxEpisodeSeconds > 0f && EpisodeSeconds >= maxEpisodeSeconds)
            EndEpisode("timeout");
    }

    // The first script to run in a frame (FixedUpdate if there is one this frame, otherwise Update).
    void BeginFrame(bool inFixedUpdate)
    {
        if (!captured) CaptureStart(inFixedUpdate);
        if (resetPending && Time.frameCount > endFrame) StartNextEpisode(inFixedUpdate);
    }

    // Right after every Start has run and before any FixedUpdate or Update: what "a fresh episode" looks like.
    void CaptureStart(bool inFixedUpdate)
    {
        captured = true;
        if (!startTimeKnown) startFrameTime = Time.timeAsDouble;   // created after the first frame's Start methods
        startFixedTime = Time.fixedTimeAsDouble;
        resettables = FindResettables();
        foreach (var r in resettables) r.CaptureEpisodeStart();
        EpisodeStarts.CaptureScene();
        Current = new EpisodeInfo { Episode = 1, Seed = SeedOf(1) };
        if (preset == EpisodeStarts.Scene)
        {
            EpisodeStarts.Choose(preset, Current.Seed);
            LogEpisodeStart();
            return;
        }
        // The first episode starts from its preset too: reset it now, as every later episode is. Its clock starts at
        // a fixed time (keeping the frame and physics times' offset), not at the time the map happened to finish
        // loading, which varies between runs (training scene, stage 5d) and would shift timers against physics steps.
        startFixedTime = TrainingClockStart - (startFrameTime - startFixedTime);
        startFrameTime = TrainingClockStart;
        ResetAll();
        RunLog.BeginRun(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Current.Episode, Current.Seed, preset);
        LogEpisodeStart();
        EpisodeStarted?.Invoke(Current);
    }

    static List<IEpisodeReset> FindResettables()
    {
        var list = new List<IEpisodeReset>();
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (b is IEpisodeReset r) list.Add(r);
        // A fixed order: by ResetOrder, then by type and object name (FindObjectsByType's order is not fixed).
        list.Sort((a, b) =>
        {
            int c = a.ResetOrder.CompareTo(b.ResetOrder);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.GetType().Name, b.GetType().Name);
            if (c != 0) return c;
            return string.CompareOrdinal(((MonoBehaviour)a).name, ((MonoBehaviour)b).name);
        });
        return list;
    }

    // The game's end signals in training mode (TrainingMode.ReportEnd).
    void OnGameEnded(string gameReason)
    {
        EndEpisode(gameReason == "died" ? "stalker_win" : gameReason == "escaped" ? "player_win" : gameReason);
    }

    // Ends the current episode now; the next one starts at the beginning of the next frame.
    public void EndEpisode(string reason)
    {
        if (!captured || resetPending || Finished) return;

        RunLog.Event("episode.end")
            .Int("episode", Current.Episode)
            .Int("seed", Current.Seed)
            .Str("end_reason", reason)
            .Num("duration", EpisodeSeconds)
            .Send();
        EpisodeEnded?.Invoke(Current, reason);
        RunLog.EndRun(reason);

        if (maxEpisodes > 0 && Current.Episode >= maxEpisodes)
        {
            Finished = true;
            if (quitWhenDone) Application.Quit(0);
            return;
        }
        resetPending = true;
        endFrame = Time.frameCount;
    }

    void StartNextEpisode(bool inFixedUpdate)
    {
        resetPending = false;
        int next = Current.Episode + 1;
        Current = new EpisodeInfo { Episode = next, Seed = SeedOf(next) };
        ResetAll();
        RunLog.BeginRun(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Current.Episode, Current.Seed,
                        preset == EpisodeStarts.Scene ? null : preset);
        LogEpisodeStart();
        EpisodeStarted?.Invoke(Current);
    }

    // Seeds Random, restarts the episode clock, chooses the start and resets every IEpisodeReset in order.
    void ResetAll()
    {
        UnityEngine.Random.InitState(Current.Seed);
        EpisodeClock.Restart(startFrameTime, startFixedTime);
        EpisodeClock.Hold(startFrameTime);   // the resets read the time the Start methods read
        EpisodeStarts.Choose(preset, Current.Seed);
        foreach (var r in resettables)
            if ((MonoBehaviour)r != null) r.ResetForEpisode(Current);
        EpisodeClock.Release();
    }

    void LogEpisodeStart()
    {
        var e = RunLog.Event("episode.start")
            .Int("episode", Current.Episode)
            .Int("seed", Current.Seed)
            .Int("resettables", resettables.Count)
            .Str("preset", EpisodeStarts.Preset);
        if (EpisodeStarts.Player.IsSet)
            e = e.Str("player_zone", EpisodeStarts.Player.Zone)
                 .Num("player_x", EpisodeStarts.Player.Position.x).Num("player_z", EpisodeStarts.Player.Position.z)
                 .Str("stalker_zone", EpisodeStarts.Stalker.Zone)
                 .Num("stalker_x", EpisodeStarts.Stalker.Position.x).Num("stalker_z", EpisodeStarts.Stalker.Position.z);
        e.Send();
    }
}
