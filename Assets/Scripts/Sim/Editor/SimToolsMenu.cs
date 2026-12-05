using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor tools for roadmap stage 0 (tooling test). See Documentation/MACHINE_LEARNING.md.
public static class SimToolsMenu
{
    const string SmokeScenePath = "Assets/ML/Smoke/SmokeTest.unity";
    const int SmokeArenaCount = 8;

    [MenuItem("Lostlight/ML/Add Sim Speed Probe (Play Mode)")]
    static void AddSpeedProbe()
    {
        if (Object.FindAnyObjectByType<SimSpeedProbe>() != null)
        {
            Debug.Log("[SimSpeedProbe] Already running.");
            return;
        }
        new GameObject("_SimSpeedProbe").AddComponent<SimSpeedProbe>();
    }

    [MenuItem("Lostlight/ML/Add Sim Speed Probe (Play Mode)", true)]
    static bool AddSpeedProbeValidate() => EditorApplication.isPlaying;

    [MenuItem("Lostlight/Input/Measure Legacy Mouse Scale (Play Mode)")]
    static void MeasureMouseScale() => new GameObject("_MouseScaleProbe").AddComponent<MouseScaleProbe>();

    [MenuItem("Lostlight/Input/Measure Legacy Mouse Scale (Play Mode)", true)]
    static bool MeasureMouseScaleValidate() => EditorApplication.isPlaying;

    // Standalone players for unattended runs. Output goes to ml/builds (ignored by git).
    // Command line: -executeMethod SimToolsMenu.BuildSmokeTestPlayer / SimToolsMenu.BuildMainGameProbePlayer
    [MenuItem("Lostlight/ML/Build Smoke Test Player")]
    public static void BuildSmokeTestPlayer() => BuildPlayer(SmokeScenePath, "ml/builds/SmokeTest/SmokeTest.exe");

    [MenuItem("Lostlight/ML/Build MainGame Player (for speed probe)")]
    public static void BuildMainGameProbePlayer() => BuildPlayer("Assets/Scenes/MainGame 1.unity", "ml/builds/MainGameProbe/MainGameProbe.exe");

    // Development build of MainGame: includes the Editor/development-only debug features (K damage key,
    // debug flight), for testing those with the trace harness. Command line: SimToolsMenu.BuildMainGameDevPlayer
    [MenuItem("Lostlight/ML/Build MainGame Development Player")]
    public static void BuildMainGameDevPlayer() => BuildPlayer("Assets/Scenes/MainGame 1.unity", "ml/builds/MainGameDev/MainGameDev.exe", BuildOptions.Development);

    // Stage 5d: the training player: the training scene first, then the map it loads.
    // Command line: -executeMethod SimToolsMenu.BuildTrainingPlayer (ml/run_training_env.sh does this).
    [MenuItem("Lostlight/Training/Build Training Player")]
    public static void BuildTrainingPlayer()
    {
        TrainingMenu.CreateTrainingScene();
        BuildPlayer(new[] { TrainingMenu.TrainingScenePath, "Assets/Scenes/MainGame 1.unity" }, "ml/builds/Training/Training.exe");
    }

    static void BuildPlayer(string scenePath, string outputPath, BuildOptions options = BuildOptions.None) =>
        BuildPlayer(new[] { scenePath }, outputPath, options);

    static void BuildPlayer(string[] scenePaths, string outputPath, BuildOptions options = BuildOptions.None)
    {
        // The scene list is passed explicitly, so the project's Build Settings are not changed.
        var report = BuildPipeline.BuildPlayer(
            scenePaths, outputPath, BuildTarget.StandaloneWindows64, options);
        Debug.Log($"[SimToolsMenu] Build {outputPath}: {report.summary.result}, {report.summary.totalErrors} errors");
        if (Application.isBatchMode && report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }

    // Also callable from the command line: -executeMethod SimToolsMenu.BuildSmokeTestScene
    [MenuItem("Lostlight/ML/Build Smoke Test Scene")]
    public static void BuildSmokeTestScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        for (int i = 0; i < SmokeArenaCount; i++)
        {
            var arena = new GameObject($"Arena_{i}");
            arena.transform.position = new Vector3((i % 4) * 12f, 0f, (i / 4) * 12f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.SetParent(arena.transform, false);

            var target = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            target.name = "Target";
            target.transform.SetParent(arena.transform, false);
            target.transform.localPosition = new Vector3(2f, 0.5f, 2f);
            Object.DestroyImmediate(target.GetComponent<Collider>());

            var agentGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            agentGo.name = "Agent";
            agentGo.transform.SetParent(arena.transform, false);
            agentGo.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            Object.DestroyImmediate(agentGo.GetComponent<Collider>());

            var agent = agentGo.AddComponent<SmokeRollerAgent>();
            agent.target = target.transform;
            agent.MaxStep = 1000;

            var bp = agentGo.GetComponent<BehaviorParameters>();
            bp.BehaviorName = "SmokeRoller";
            bp.BrainParameters.VectorObservationSize = 4;
            bp.BrainParameters.ActionSpec = ActionSpec.MakeContinuous(2);

            var requester = agentGo.AddComponent<DecisionRequester>();
            requester.DecisionPeriod = 5;
            requester.TakeActionsBetweenDecisions = true;
        }

        var cam = Camera.main;
        if (cam != null)
        {
            cam.transform.position = new Vector3(18f, 30f, -6f);
            cam.transform.rotation = Quaternion.Euler(60f, 0f, 0f);
        }

        EditorSceneManager.SaveScene(scene, SmokeScenePath);
        Debug.Log($"[SimToolsMenu] Smoke test scene saved to {SmokeScenePath}");
    }
}
