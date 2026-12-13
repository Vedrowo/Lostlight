using UnityEngine;

// Starts training episodes in the loaded game scene (roadmap stage 5c, Documentation/STAGE5_PLAN.md 3.5 to 3.7):
// switches training mode on, creates the EpisodeManager with a start preset and seed, and hands the player to a
// throwaway input source. Nothing changes in the game unless it is asked for:
//   - in a player: the -training flag (without the trace harness's -stalkerTrace, which runs its own episodes);
//     options -seed <n> (default 1), -episodes <n> (default 0: until stopped), -player idle|wander|bot|human
//     (default wander), -preset game|random|scene (default game), -timeScale <x> (default 1), -episodeSeconds <s>
//     (time limit, default the EpisodeManager's 1200), -frameStep <s> (every frame advances exactly this much game
//     time, as fast as the computer can: repeatable runs; default 0, real time), -botSenses (stage 6a: the player
//     bot's senses watch along, observe only, and log what they perceive), -persona runner|sneaker|hider|fighter|balanced
//     (stage 6d: the bot's persona, default balanced; also -player bot:<persona>);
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
        public float PlaySpeed;        // Editor only: with a frame step, how many times real speed to play (default 1)
        public float EpisodeSeconds;   // 0: the EpisodeManager's default
        public float FrameStep;        // 0: real time
        public bool BotSenses;         // stage 6a: add the player bot's senses (observe only) to the player
        public string Persona;         // the player bot's persona (BotPersona; stage 6d), default balanced
        public int[] EpisodeSeeds;     // these episode seeds in turn instead of the run seed's (replaying known episodes)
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
            if (parts.Length >= 4)
            {
                int.TryParse(parts[0], out options.Seed);
                int.TryParse(parts[1], out options.Episodes);
                options.Player = parts[2];
                options.Preset = parts[3];
                // Optional: frame step, then episode seeds separated by commas (Play Episodes (Bot Player, Loss)).
                if (parts.Length > 4) float.TryParse(parts[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out options.FrameStep);
                if (parts.Length > 5 && parts[5].Length > 0) options.EpisodeSeeds = System.Array.ConvertAll(parts[5].Split(','), int.Parse);
                if (parts.Length > 6) float.TryParse(parts[6], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out options.PlaySpeed);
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
                case "-persona": options.Persona = value; break;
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
        // In the Editor a fixed frame step plays at about real speed times PlaySpeed (frames per second capped), so
        // an episode can be watched; the game's own time scale changes (hit pause) do not undo it (owner, 2026-12-09:
        // double speed). The game advances the same per frame, so it plays as a headless run would.
        if (options.FrameStep > 0f && Application.isEditor) QualitySettings.vSyncCount = 0;   // else the screen's rate caps it
        if (options.FrameStep > 0f && Application.isEditor)
            Application.targetFrameRate = Mathf.RoundToInt(Mathf.Max(0.1f, options.PlaySpeed > 0f ? options.PlaySpeed : 1f) / options.FrameStep);
        if (options.EpisodeSeeds != null && options.EpisodeSeeds.Length > 0)
        {
            var seeds = options.EpisodeSeeds;
            manager.SeedForEpisode = n => seeds[(n - 1) % seeds.Length];
        }

        // "bot:<persona>" is the bot with that persona (the Editor menu; stage 6d).
        if (options.Player != null && options.Player.StartsWith("bot:"))
        {
            options.Persona = options.Player.Substring(4);
            options.Player = "bot";
        }
        if (string.IsNullOrEmpty(options.Persona)) options.Persona = BotPersona.Balanced;
        var player = Object.FindAnyObjectByType<PlayerMovement>();
        var router = player.InputRouter != null ? player.InputRouter : PlayerInputRouter.Find();
        IPlayerInputSource source = null;
        switch (options.Player)
        {
            case "idle": source = new IdleInputSource(); break;
            case "human": break;   // keyboard and mouse
            case "bot":   // stage 6b: the player bot plays
                var bot = player.GetComponent<PlayerBot>();
                if (bot == null) bot = player.gameObject.AddComponent<PlayerBot>();
                // "a,b,c": a playlist, episode n with the n-th persona (owner, 2026-12-12).
                string[] playlist = options.Persona.Contains(",") ? options.Persona.Split(',') : null;
                if (playlist != null)
                {
                    options.Persona = playlist[0];
                    var playlistBot = bot;
                    var baseSeed = manager.SeedForEpisode;
                    manager.SeedForEpisode = n =>
                    {
                        loggedPersona = playlist[(n - 1) % playlist.Length];
                        playlistBot.SwitchPersona(loggedPersona);
                        return baseSeed != null ? baseSeed(n) : n;
                    };
                }
                if (!BotPersona.IsKnown(options.Persona))
                {
                    Debug.LogWarning($"TrainingSession: unknown persona \"{options.Persona}\"; using \"{BotPersona.Balanced}\".");
                    options.Persona = BotPersona.Balanced;
                }
                bot.persona = options.Persona;   // applied in the bot's Start
                loggedPersona = options.Persona;
                EpisodeManager.EpisodeStarted -= LogPersona;   // once, also after a Play mode without domain reload
                EpisodeManager.EpisodeStarted += LogPersona;
                bot.drive = true;
                source = bot;
                break;
            default:
                if (options.Player != "wander") Debug.LogWarning($"TrainingSession: unknown player \"{options.Player}\"; using \"wander\".");
                options.Player = "wander";
                source = new WanderInputSource(player);
                break;
        }
        if (router != null && source != null) router.SetSource(source);
        // Debug flight (double-tap Jump, Editor and development builds) is for a person testing the map: a bot's
        // quick jumps when unsticking toggled it and it flew to the circle (owner's replay 2026-12-10).
        if (source != null) player.allowDebugFlight = false;
        if (options.BotSenses && player.GetComponent<PlayerBot>() == null) player.gameObject.AddComponent<PlayerBot>();

        Current = options;
        IsRunning = true;
        Debug.LogWarning($"TrainingSession: episodes running (seed {options.Seed}, preset {options.Preset}, player {options.Player}" +
                         (options.Player == "bot" ? $" ({options.Persona})" : "") + ", " +
                         (options.FrameStep > 0f ? $"frame step {options.FrameStep} s, " : $"time scale {Time.timeScale}, ") +
                         (options.Episodes > 0 ? options.Episodes + " episodes)." : "until stopped)."));
    }

    static string loggedPersona;

    // Every bot episode's log names its persona (stage 6d).
    static void LogPersona(EpisodeInfo episode) => RunLog.Event("bot.persona").Str("persona", loggedPersona).Send();
}
