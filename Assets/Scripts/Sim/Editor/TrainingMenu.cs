using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Lostlight > Training > Play Episodes (roadmap stage 5c): plays the open game scene with training episodes
// running (TrainingSession), without changing the scene. The request lasts for one Play mode.
[InitializeOnLoad]
public static class TrainingMenu
{
    static TrainingMenu()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) SessionState.EraseString(TrainingSession.EditorRequestKey);
        };
    }

    [MenuItem("Lostlight/Training/Play Episodes (Wander Player)")]
    static void PlayWander() => Play("wander");

    [MenuItem("Lostlight/Training/Play Episodes (Bot Player)")]
    static void PlayBot() => Play("bot");

    // Stage 6d: the bot with a persona (BotPersona); "Bot Player" is the balanced one.
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Runner)")]
    static void PlayBotRunner() => Play("bot:runner");

    [MenuItem("Lostlight/Training/Play Episodes (Bot: Sneaker)")]
    static void PlayBotSneaker() => Play("bot:sneaker");

    [MenuItem("Lostlight/Training/Play Episodes (Bot: Hider)")]
    static void PlayBotHider() => Play("bot:hider");

    [MenuItem("Lostlight/Training/Play Episodes (Bot: Fighter)")]
    static void PlayBotFighter() => Play("bot:fighter");

    // Bot episodes the Stalker won in the headless run 20261208-190448 (bot player, game preset, frame step 0.02),
    // replayed one after another with the same frame step. A replay matches the headless run only while the bot,
    // the Stalker and the map are unchanged since that run (2026-12-08: wideAfterExplored has since gone 0.9 -> 0.8).
    static readonly int[] LossSeeds = { 1909868612, 1216279133, 1108621727, 2084586110, 2054520419, 573407753, 952010359 };

    [MenuItem("Lostlight/Training/Play Episodes (Bot Player, Loss)")]
    static void PlayBotLoss() => Play("bot", 0.02f, LossSeeds);

    // Sneaker episodes the Stalker won in the headless run 20261209-193820 (frame step 0.02, the sneaker crouching on every walk), shortest first
    // (owner, 2026-12-09: to review a Sneaker loss). Same caveat as LossSeeds.
    static readonly int[] SneakerLossSeeds = { 1301032672, 1206071364, 1833368379, 109587020, 2054520419 };

    [MenuItem("Lostlight/Training/Play Episodes (Bot: Sneaker, Loss)")]
    static void PlaySneakerLoss() => Play("bot:sneaker", 0.02f, SneakerLossSeeds);

    // Fighter episodes the Stalker won in the headless run 20261209-200005 (frame step 0.02, after the Stalker path fix),
    // shortest first (owner, 2026-12-09). Same caveat as LossSeeds.
    static readonly int[] FighterLossSeeds = { 1301032672, 1909868612, 1833368379, 573407753, 2054520419 };

    [MenuItem("Lostlight/Training/Play Episodes (Bot: Fighter, Loss)")]
    static void PlayFighterLoss() => Play("bot:fighter", 0.02f, FighterLossSeeds);

    // The Fighter episode of run 20261209-200005 where the Stalker stood still 27 s in the west tunnel near
    // (125, -229) from about 326 s game time, with a full path to the bot (owner, 2026-12-09: to watch it).
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Fighter, Tunnel Freeze)")]
    static void PlayTunnelFreeze() => Play("bot:fighter", 0.02f, new[] { 2054520419 });

    // The two Runner episodes of run 20261209-215435 that timed out: from about 100 s game time the bot stood
    // near (344, -362) about 10 m below the Stalker, neither seeing the other (owner, 2026-12-09: to watch it).
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Runner, Stalemate)")]
    static void PlayRunnerStalemate() => Play("bot:runner", 0.02f, new[] { 109587020, 1947832820 });

    // One loss of each persona from runs 20261212-160333 to 20261212-161020, in turn (owner, 2026-12-12): the
    // persona switches with each episode.
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Loss Playlist)")]
    static void PlayLossPlaylist() => Play("bot:fighter,balanced,runner,hider,sneaker", 0.02f,
                                           new[] { 2054520419, 573407753, 952010359, 1206071364, 358375999 });

    [MenuItem("Lostlight/Training/Play Episodes (Idle Player)")]
    static void PlayIdle() => Play("idle");

    [MenuItem("Lostlight/Training/Play Episodes (You Play)")]
    static void PlayHuman() => Play("human");

    [MenuItem("Lostlight/Training/Play Episodes (Wander Player)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot Player)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Runner)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Sneaker)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Hider)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Fighter)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot Player, Loss)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Sneaker, Loss)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Fighter, Loss)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Fighter, Tunnel Freeze)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Runner, Stalemate)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Bot: Loss Playlist)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (Idle Player)", true)]
    [MenuItem("Lostlight/Training/Play Episodes (You Play)", true)]
    static bool CanPlay() => !EditorApplication.isPlayingOrWillChangePlaymode;

    public const string TrainingScenePath = "Assets/Scenes/TrainingArena.unity";

    // Stage 5d: the training scene, holding only a TrainingArena (which loads MainGame 1 additively in Play mode
    // and in the training build). Made once; running it again only reports that it exists.
    [MenuItem("Lostlight/Training/Create Training Scene")]
    public static void CreateTrainingScene()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TrainingScenePath) != null)
        {
            Debug.Log($"[TrainingMenu] {TrainingScenePath} already exists.");
            return;
        }
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("TrainingArena").AddComponent<TrainingArena>();
        EditorSceneManager.SaveScene(scene, TrainingScenePath);
        Debug.Log($"[TrainingMenu] Training scene saved to {TrainingScenePath}");
    }

    // How fast the watched Play Episodes run (times real speed); kept between sessions.
    const string PlaySpeedKey = "Lostlight.Training.PlaySpeed";
    static float PlaySpeed => EditorPrefs.GetFloat(PlaySpeedKey, 2f);

    [MenuItem("Lostlight/Training/Play Speed/1x")] static void Speed1() => EditorPrefs.SetFloat(PlaySpeedKey, 1f);
    [MenuItem("Lostlight/Training/Play Speed/2x")] static void Speed2() => EditorPrefs.SetFloat(PlaySpeedKey, 2f);
    [MenuItem("Lostlight/Training/Play Speed/4x")] static void Speed4() => EditorPrefs.SetFloat(PlaySpeedKey, 4f);
    [MenuItem("Lostlight/Training/Play Speed/1x", true)] static bool Speed1On() { Menu.SetChecked("Lostlight/Training/Play Speed/1x", PlaySpeed == 1f); return true; }
    [MenuItem("Lostlight/Training/Play Speed/2x", true)] static bool Speed2On() { Menu.SetChecked("Lostlight/Training/Play Speed/2x", PlaySpeed == 2f); return true; }
    [MenuItem("Lostlight/Training/Play Speed/4x", true)] static bool Speed4On() { Menu.SetChecked("Lostlight/Training/Play Speed/4x", PlaySpeed == 4f); return true; }

    static void Play(string player, float frameStep = 0f, int[] seeds = null)
    {
        if (Object.FindAnyObjectByType<PlayerMovement>() == null || Object.FindAnyObjectByType<StalkerMove>() == null)
        {
            EditorUtility.DisplayDialog("Play Episodes", "Open the game scene (MainGame 1) first: it needs the player and the Stalker.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        // Seed 1, until stopped, the "game" preset (the player where the game starts them, the Stalker anywhere).
        // With seeds, those episodes in turn at the given frame step instead (TrainingSession.TryGetRequest).
        // Players other than you play at a fixed frame step (one physics step per frame, as headless runs) and at
        // the Play Speed chosen below (owner, 2026-12-09: double speed to watch).
        bool watched = player != "human";
        if (watched && frameStep <= 0f) frameStep = 0.02f;
        float speed = watched ? PlaySpeed : 1f;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string request = $"1;0;{player};{EpisodeStarts.Game};{frameStep.ToString(inv)};"
                         + (seeds != null ? string.Join(",", seeds) : "") + ";" + speed.ToString(inv);
        SessionState.SetString(TrainingSession.EditorRequestKey, request);
        EditorApplication.EnterPlaymode();
    }
}
