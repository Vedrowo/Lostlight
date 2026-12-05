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

    [MenuItem("Lostlight/Training/Play Episodes (Idle Player)")]
    static void PlayIdle() => Play("idle");

    [MenuItem("Lostlight/Training/Play Episodes (You Play)")]
    static void PlayHuman() => Play("human");

    [MenuItem("Lostlight/Training/Play Episodes (Wander Player)", true)]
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

    static void Play(string player)
    {
        if (Object.FindAnyObjectByType<PlayerMovement>() == null || Object.FindAnyObjectByType<StalkerMove>() == null)
        {
            EditorUtility.DisplayDialog("Play Episodes", "Open the game scene (MainGame 1) first: it needs the player and the Stalker.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        // Seed 1, until stopped, the "game" preset (random starts).
        SessionState.SetString(TrainingSession.EditorRequestKey, $"1;0;{player};{EpisodeStarts.Game}");
        EditorApplication.EnterPlaymode();
    }
}
