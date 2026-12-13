using UnityEngine;
using UnityEngine.SceneManagement;

// The training scene's one component (roadmap stage 5d, D45, Documentation/STAGE5_PLAN.md 3.1 and 3.7).
// Assets/Scenes/TrainingArena.unity holds only this; it loads the real map (MainGame 1) additively with training
// mode on, makes the map the active scene (lighting, render settings and the run log's scene name come from it),
// and starts the episodes (TrainingSession) right after the map's Awake and OnEnable, before its Start methods,
// as TrainingSession does when the map is loaded on its own. So training always runs on the owner's latest map.
//
// The settings below are the defaults; in a player, command-line options override them (TrainingSession:
// -seed, -episodes, -player, -preset, -timeScale, -episodeSeconds, -frameStep). The scene is made by
// Lostlight > Training > Create Training Scene.
public class TrainingArena : MonoBehaviour
{
    [Tooltip("The map scene to load (must be in the build: Build Settings in the Editor, the training build's scene list in a player).")]
    public string mapScene = "MainGame 1";

    [Header("Episodes (command-line options override these in a player)")]
    public int seed = 1;
    [Tooltip("0: run until stopped.")]
    public int episodes = 0;
    [Tooltip("idle, wander or human (you play).")]
    public string player = "wander";
    [Tooltip("game (random starts) or scene (the map's own positions).")]
    public string preset = EpisodeStarts.Game;
    [Tooltip("Game seconds before an episode ends as a timeout (0: the episode manager's default, 1200).")]
    public float episodeSeconds = 0f;
    [Tooltip("Speed when watching (1 = real time).")]
    public float timeScale = 1f;
    [Tooltip("If above 0, every frame advances exactly this much game time, as fast as the computer can (repeatable runs; 0.02 is one physics step).")]
    public float frameStep = 0f;

    bool loading;
    TrainingSession.Options options;

    void Awake()
    {
        TrainingMode.Enable();
        options = new TrainingSession.Options
        {
            Seed = seed,
            Episodes = episodes,
            Player = player,
            Preset = preset,
            EpisodeSeconds = episodeSeconds,
            TimeScale = timeScale,
            FrameStep = frameStep
        };
        if (!Application.isEditor) TrainingSession.ApplyCommandLine(ref options);
        // From the very first frame: the frames spent loading the map would otherwise follow the real frame rate
        // and shift game time against the physics steps, so runs with the same seed would not repeat.
        if (options.FrameStep > 0f) Time.captureDeltaTime = options.FrameStep;
    }

    void Start()
    {
        if (loading) return;
        if (SceneManager.GetSceneByName(mapScene).isLoaded) { Debug.LogWarning($"TrainingArena: {mapScene} is already loaded."); return; }
        loading = true;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.LoadSceneAsync(mapScene, LoadSceneMode.Additive);
    }

    void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

    // After the map's Awake and OnEnable, before its Start methods.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != mapScene) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.SetActiveScene(scene);
        TrainingSession.Begin(options);
    }
}
