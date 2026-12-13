using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Day and night tools (Documentation/DAY_NIGHT_PLAN.md, step L1).
//   Lostlight > Lighting > Preview Time Of Day     a slider that sets the time of day (Play mode only)
//   Lostlight > Lighting > Render Time Of Day Set  renders three fixed views at fixed hours to PNG contact sheets
//                                                  in ml/runs/lighting/<date-time>/ (git-ignored)
// The render tool changes the scene's lighting while it runs and puts every value it touches back afterwards,
// so the scene and the skybox material are left as they were.
public class TimeOfDayTools : EditorWindow
{
    // Hours rendered, in order (in order matters: the moon takes over as the main light once, like in the game).
    public static float[] Hours = { 15f, 17f, 17.5f, 18f, 18.5f, 19f, 20f, 22f, 24f };
    const int TileWidth = 480, TileHeight = 270, Columns = 3;

    float previewHour = 18f;

    [MenuItem("Lostlight/Lighting/Preview Time Of Day")]
    static void OpenPreview() => GetWindow<TimeOfDayTools>("Time Of Day");

    void OnGUI()
    {
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Enter Play mode to preview. (In Edit mode the preview would change the scene's saved lighting.)", MessageType.Info);
            return;
        }
        var sun = FindAnyObjectByType<SunlightControl>();
        if (sun == null) { EditorGUILayout.HelpBox("No SunlightControl in the scene.", MessageType.Warning); return; }

        EditorGUILayout.LabelField("Current time", Clock(sun.timeOfDay));
        sun.autoCycle = EditorGUILayout.Toggle("Time runs", sun.autoCycle);
        EditorGUI.BeginChangeCheck();
        previewHour = EditorGUILayout.Slider("Set time", previewHour, 0f, 24f);
        if (EditorGUI.EndChangeCheck()) sun.SetTimeOfDay(previewHour);
        EditorGUILayout.BeginHorizontal();
        foreach (float h in Hours)
            if (GUILayout.Button(Clock(h))) { previewHour = h; sun.SetTimeOfDay(h); }
        EditorGUILayout.EndHorizontal();
    }

    void Update() { if (Application.isPlaying) Repaint(); }

    static string Clock(float h)
    {
        h = Mathf.Repeat(h, 24f);
        int hh = Mathf.FloorToInt(h), mm = Mathf.FloorToInt((h - hh) * 60f);
        return $"{hh:00}:{mm:00}";
    }

    // ---------- Render set ----------

    [MenuItem("Lostlight/Lighting/Render Time Of Day Set")]
    static void RenderMenu()
    {
        string dir = RenderSet(null);
        if (dir != null) EditorUtility.RevealInFinder(dir);
    }

    // Batch mode, on a copy of the project: -executeMethod TimeOfDayTools.RenderBatch [-outDir <dir>] [-treeScale 1.5] [-hours 17.9,18,18.1]
    public static void RenderBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainGame 1.unity");
        string[] args = System.Environment.GetCommandLineArgs();
        string outDir = null;
        float treeScale = 1f;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-outDir") outDir = args[i + 1];
            if (args[i] == "-hours")   // for example -hours 17.9,18,18.1 (in order)
                Hours = System.Array.ConvertAll(args[i + 1].Split(','), h => float.Parse(h, System.Globalization.CultureInfo.InvariantCulture));
            if (args[i] == "-treeScale" && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f))
                treeScale = f;
        }
        // Batch mode saves changed assets when it quits, so the tree scaling is undone afterwards
        // (terrain trees live in TerrainData assets; without this every run scaled them again).
        if (treeScale != 1f) Debug.Log(TreeScaleTool.Apply(treeScale));
        try { RenderSet(outDir); }
        finally { if (treeScale != 1f) Debug.Log(TreeScaleTool.Apply(1f / treeScale)); }
    }

    // Renders the set and returns the folder, or null.
    public static string RenderSet(string outDir)
    {
        var control = Object.FindAnyObjectByType<SunlightControl>();
        var cam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
        if (control == null || cam == null) { Debug.LogError("[TimeOfDayTools] Needs a SunlightControl and a camera in the open scene."); return null; }

        outDir ??= Path.Combine("ml", "runs", "lighting", System.DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(outDir);

        var saved = new Snapshot(control, cam);
        try
        {
            // Views from the player's camera position: ahead, up at the canopy, and towards the sunset.
            Vector3 down = Quaternion.Euler(180f, 45f, 0f) * Vector3.forward;   // sun's forward at 18:00 (see SunlightControl)
            Vector3 toSunset = -down; toSunset.y = 0f;
            float sunsetYaw = Quaternion.LookRotation(toSunset.sqrMagnitude > 0.01f ? toSunset : Vector3.forward).eulerAngles.y;
            float yaw = cam.transform.eulerAngles.y;
            var views = new (string name, Quaternion rot)[]
            {
                ("ahead", Quaternion.Euler(0f, yaw, 0f)),
                ("up", Quaternion.Euler(-60f, yaw, 0f)),
                ("sunset", Quaternion.Euler(-5f, sunsetYaw, 0f)),
            };

            var rt = new RenderTexture(TileWidth, TileHeight, 24, RenderTextureFormat.ARGB32);
            var readback = new Texture2D(TileWidth, TileHeight, TextureFormat.RGB24, false);
            int rows = Mathf.CeilToInt(Hours.Length / (float)Columns);
            var sheets = new Texture2D[views.Length];
            for (int v = 0; v < views.Length; v++)
                sheets[v] = new Texture2D(TileWidth * Columns, TileHeight * rows, TextureFormat.RGB24, false);

            control.EnsureNightSky();
            control.EnsureSkyVolume();
            var update = typeof(SunlightControl).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            bool wasAuto = control.autoCycle;
            control.autoCycle = false;
            for (int h = 0; h < Hours.Length; h++)
            {
                control.SetTimeOfDay(Hours[h]);
                update?.Invoke(control, null);   // what a frame of the game does after the time is set
                for (int v = 0; v < views.Length; v++)
                {
                    cam.transform.rotation = views[v].rot;
                    control.PlaceNightSky();
                    RenderTile(cam, rt, readback);
                    int col = h % Columns, row = rows - 1 - h / Columns;   // first hour top left
                    sheets[v].SetPixels(col * TileWidth, row * TileHeight, TileWidth, TileHeight, Flipped(readback.GetPixels()));
                }
            }
            control.autoCycle = wasAuto;

            for (int v = 0; v < views.Length; v++)
            {
                sheets[v].Apply();
                File.WriteAllBytes(Path.Combine(outDir, views[v].name + ".png"), sheets[v].EncodeToPNG());
            }
            File.WriteAllText(Path.Combine(outDir, "README.txt"),
                "Contact sheets, 3 columns, read left to right, top to bottom: " + string.Join(", ", System.Array.ConvertAll(Hours, Clock)) +
                $"\nCamera at {cam.transform.position} (the player's camera in the scene). Views: ahead (yaw {yaw:F0}), up (60 degrees), sunset (yaw {sunsetYaw:F0}).\n");
            rt.Release();
            Debug.Log($"[TimeOfDayTools] Rendered {Hours.Length} hours x {views.Length} views to {Path.GetFullPath(outDir)}");
            return outDir;
        }
        finally { control.DestroyNightSky(); control.DestroySkyVolume(); saved.Restore(); }
    }

    // The render texture comes back upside down when the graphics API starts at the top (Direct3D).
    static Color[] Flipped(Color[] px)
    {
        if (!SystemInfo.graphicsUVStartsAtTop) return px;
        var o = new Color[px.Length];
        for (int y = 0; y < TileHeight; y++)
            System.Array.Copy(px, y * TileWidth, o, (TileHeight - 1 - y) * TileWidth, TileWidth);
        return o;
    }

    static void RenderTile(Camera cam, RenderTexture rt, Texture2D readback)
    {
        var request = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, request))
            RenderPipeline.SubmitRenderRequest(cam, request);
        else
        {
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = old;
        }
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        readback.ReadPixels(new Rect(0, 0, TileWidth, TileHeight), 0, 0);
        readback.Apply();
        RenderTexture.active = prev;
    }

    // Everything the render touches, put back afterwards.
    class Snapshot
    {
        readonly SunlightControl control; readonly Camera cam;
        readonly float time; readonly bool auto;
        readonly Quaternion camRot;
        readonly Color fogColor; readonly float fogDensity; readonly float ambientIntensity;
        readonly AmbientMode ambientMode; readonly Color ambSky, ambEq, ambGround;
        readonly Light rsSun;
        readonly Material skybox; readonly Dictionary<string, float> skyFloats = new Dictionary<string, float>();
        readonly Dictionary<string, Color> skyColors = new Dictionary<string, Color>();
        readonly (Light l, Quaternion r, Color c, float i, bool e)[] lights;

        public Snapshot(SunlightControl control, Camera cam)
        {
            this.control = control; this.cam = cam;
            time = control.timeOfDay; auto = control.autoCycle; camRot = cam.transform.rotation;
            fogColor = RenderSettings.fogColor; fogDensity = RenderSettings.fogDensity; ambientIntensity = RenderSettings.ambientIntensity;
            ambientMode = RenderSettings.ambientMode; ambSky = RenderSettings.ambientSkyColor; ambEq = RenderSettings.ambientEquatorColor; ambGround = RenderSettings.ambientGroundColor;
            rsSun = RenderSettings.sun;
            skybox = RenderSettings.skybox;
            if (skybox != null)
                foreach (var p in new[] { "_Exposure", "_AtmosphereThickness", "_AtmosphericThickness", "_SunDisk", "_SunSize" })
                    if (skybox.HasProperty(p)) skyFloats[p] = skybox.GetFloat(p);
            if (skybox != null)
                foreach (var p in new[] { "_SkyTint", "_GroundColor" })
                    if (skybox.HasProperty(p)) skyColors[p] = skybox.GetColor(p);
            var ls = new List<(Light, Quaternion, Color, float, bool)>();
            foreach (var l in new[] { control.sun, control.moon })
                if (l != null) ls.Add((l, l.transform.rotation, l.color, l.intensity, l.enabled));
            lights = ls.ToArray();
        }

        public void Restore()
        {
            control.timeOfDay = time; control.autoCycle = auto; cam.transform.rotation = camRot;
            RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = fogDensity; RenderSettings.ambientIntensity = ambientIntensity;
            RenderSettings.ambientMode = ambientMode; RenderSettings.ambientSkyColor = ambSky; RenderSettings.ambientEquatorColor = ambEq; RenderSettings.ambientGroundColor = ambGround;
            RenderSettings.sun = rsSun;
            RenderSettings.skybox = skybox;
            if (skybox != null) { foreach (var kv in skyFloats) skybox.SetFloat(kv.Key, kv.Value); foreach (var kv in skyColors) skybox.SetColor(kv.Key, kv.Value); }
            foreach (var (l, r, c, i, e) in lights) { l.transform.rotation = r; l.color = c; l.intensity = i; l.enabled = e; }
            DynamicGI.UpdateEnvironment();
        }
    }
}
