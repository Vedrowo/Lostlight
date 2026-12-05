using UnityEngine;

// Starts training episodes in the loaded game scene (roadmap stage 5c, Documentation/STAGE5_PLAN.md 3.5 to 3.7):
// switches training mode on, creates the EpisodeManager with a start preset and seed, and hands the player to a
// throwaway input source. Nothing changes in the game unless it is asked for:
//   - in a player: the -training flag (without the trace harness's -stalkerTrace, which runs its own episodes);
//     options -seed <n> (default 1), -episodes <n> (default 0: until stopped), -player idle|wander|human
//     (default wander), -preset game|scene (default game), -timeScale <x> (default 1), -episodeSeconds <s>
//     (time limit, default the EpisodeManager's 600), -frameStep <s> (every frame advances exactly this much game
//     time, as fast as the computer can: repeatable runs; default 0, real time), -botSenses (stage 6a: the player
//     bot's senses watch along, observe only, and log what they perceive);
//   - in the Editor: Lostlight > Training > Play Episodes (the menu sets the options, then enters Play mode);
//   - the training scene (step 5d, TrainingArena): it loads the map and calls Begin itself, with its own settings
//     and the command-line options on top.
public static class TrainingSession
{
    public struct Options
    {
        public int Seed;
        public int Episodes;
        public string Player;
        public string Preset;
        public float TimeScale;
        public float EpisodeSeconds;   // 0: the EpisodeManager's default
        public float FrameStep;        // 0: real time
        public bool BotSenses;         // stage 6a: add the player bot's senses (observe only) to the player
    }

    public static Options Defaults() =>
        new Options { Seed = 1, Episodes = 0, Player = "wander", Preset = EpisodeStarts.Game, TimeScale = 1f };

    public static bool IsRunning { get; private set; }
    public static Options Current { get; private set; }

#if UNITY_EDITOR
    // Set by the Editor menu for the next Play mode, as "seed;episodes;player;preset"; cleared when Play mode ends.
    public const string EditorRequestKey = "Lostlight.TrainingSession.Request";
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearStatics()
    {
        IsRunning = false;
        Current = default;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Object.FindAnyObjectByType<TrainingArena>() != null) return;   // the training scene starts it after loading the map
        if (!TryGetRequest(out Options options)) return;
        if (Object.FindAnyObjectByType<PlayerMovement>() == null || Object.FindAnyObjectByType<StalkerMove>() == null)
        {
            Debug.LogWarning("TrainingSession: this scene has no player or Stalker; no episodes started.");
            return;
        }
        Begin(options);
    }

    static bool TryGetRequest(out Options options)
    {
        options = Defaults();
#if UNITY_EDITOR
        string request = UnityEditor.SessionState.GetString(EditorRequestKey, "");
        if (!string.IsNullOrEmpty(request))
        {
            var parts = request.Split(';');
            if (parts.Length == 4)
            {
                int.TryParse(parts[0], out options.Seed);
                int.TryParse(parts[1], out options.Episodes);
                options.Player = parts[2];
                options.Preset = parts[3];
                return true;
            }
        }
#endif
        var args = System.Environment.GetCommandLineArgs();
        if (System.Array.IndexOf(args, "-training") < 0) return false;
        if (System.Array.IndexOf(args, "-stalkerTrace") >= 0) return false;   // the trace harness runs its own episodes
        ApplyCommandLine(ref options);
        return true;
    }

    // Command-line options on top of `options` (unknown or missing ones leave it as it is).
    public static void ApplyCommandLine(ref Options options)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            string value = args[i + 1];
            switch (args[i])
            {
                case "-seed": int.TryParse(value, out options.Seed); break;
                case "-episodes": int.TryParse(value, out options.Episodes); break;
                case "-player": options.Player = value; break;
                case "-preset": options.Preset = value; break;
                case "-timeScale": float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out options.TimeScale); break;
                case "-episodeSeconds": float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out options.EpisodeSeconds); break;
                case "-frameStep": float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out options.FrameStep); break;
            }
        }
        if (System.Array.IndexOf(args, "-botSenses") >= 0) options.BotSenses = true;   // a flag without a value
    }

    // Starts episodes in the loaded map (its Awake and OnEnable have run, its Start methods not yet).
    public static void Begin(Options options)
    {
        if (IsRunning) return;
        TrainingMode.Enable();
        if (!EpisodeStarts.IsKnown(options.Preset))
        {
            Debug.LogWarning($"TrainingSession: unknown preset \"{options.Preset}\"; using \"{EpisodeStarts.Game}\".");
            options.Preset = EpisodeStarts.Game;
        }
        var manager = EpisodeManager.Create(options.Seed, options.Preset);
        manager.maxEpisodes = options.Episodes;
        manager.quitWhenDone = !Application.isEditor;
        if (options.EpisodeSeconds > 0f) manager.maxEpisodeSeconds = options.EpisodeSeconds;
        if (options.TimeScale > 0f && options.TimeScale != 1f) Time.timeScale = options.TimeScale;
        if (options.FrameStep > 0f) Time.captureDeltaTime = options.FrameStep;

        var player = Object.FindAnyObjectByType<PlayerMovement>();
        var router = player.InputRouter != null ? player.InputRouter : PlayerInputRouter.Find();
        IPlayerInputSource source = null;
        switch (options.Player)
        {
            case "idle": source = new IdleInputSource(); break;
            case "human": break;   // keyboard and mouse
            default:
                if (options.Player != "wander") Debug.LogWarning($"TrainingSession: unknown player \"{options.Player}\"; using \"wander\".");
                options.Player = "wander";
                source = new WanderInputSource(player);
                break;
        }
        if (router != null && source != null) router.SetSource(source);
        if (options.BotSenses && player.GetComponent<PlayerBot>() == null) player.gameObject.AddComponent<PlayerBot>();

        Current = options;
        IsRunning = true;
        Debug.LogWarning($"TrainingSession: episodes running (seed {options.Seed}, preset {options.Preset}, player {options.Player}, " +
                         (options.FrameStep > 0f ? $"frame step {options.FrameStep} s, " : $"time scale {Time.timeScale}, ") +
                         (options.Episodes > 0 ? options.Episodes + " episodes)." : "until stopped)."));
    }
}
