using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Switches the bush leaves between their original URP Lit materials and the shaded ones that use
// "Lostlight/Bush Blend" (owner's request, 2026-12-10: shade the bushes like the grass, they were too bright):
//   Lostlight > Graphics > Bushes: Shaded    and, to go back,    Lostlight > Graphics > Bushes: Original
// The bush models' leaf materials come from the model import (material remaps), so the tool changes those
// remaps in the three bush models and reimports them; the scene file and the original materials are not changed.
// When switching to Shaded it also measures each mesh's bottom and height (from the pivot, in world up,
// divided by the object's scale) and writes them into the shaded material as _BaseOffset and _BushHeight.
public static class BushShadingTool
{
    struct Entry
    {
        public string model, sourceName, original, shaded;
        public Entry(string model, string sourceName, string original, string shaded)
        { this.model = model; this.sourceName = sourceName; this.original = original; this.shaded = shaded; }
    }

    const string Folder = "Assets/Textures & materials/Tree/";

    static readonly Entry[] Entries =
    {
        // Painted on the terrain (prefab Assets/Models/Trees/Prefabs/Bush.prefab).
        new Entry("Assets/Models/Trees/Bush.fbx", "bushLeaves", Folder + "bushLeaves.mat", Folder + "bushLeavesShaded.mat"),
        // Hand-placed bushes (hiding spots).
        new Entry("Assets/Models/Bush/Bush.fbx", "BushLeaf2.056", "Assets/Models/Bush/BushLeaf2.056.mat", Folder + "BushLeaf2Shaded.mat"),
        new Entry("Assets/Models/Bush/Bush2.fbx", "BushLeaf1", "Assets/Models/Bush/BushLeaf1.mat", Folder + "BushLeaf1Shaded.mat"),
        new Entry("Assets/Models/Bush/Bush2.fbx", "BushLeaf2.056", "Assets/Models/Bush/BushLeaf2.056.mat", Folder + "BushLeaf2Shaded.mat"),
    };

    [MenuItem("Lostlight/Graphics/Bushes: Shaded")]
    static void UseShaded() => Apply(true);

    [MenuItem("Lostlight/Graphics/Bushes: Original")]
    static void UseOriginal() => Apply(false);

    static void Apply(bool shaded)
    {
        var report = new StringBuilder($"[BushShadingTool] Bushes: {(shaded ? "Shaded" : "Original")}\n");
        var touched = new HashSet<string>();
        var swapped = new List<Material>();

        foreach (var e in Entries)
        {
            var importer = AssetImporter.GetAtPath(e.model) as ModelImporter;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(shaded ? e.shaded : e.original);
            if (importer == null || mat == null)
            {
                report.AppendLine($"  skipped {e.model} / {e.sourceName}: {(importer == null ? "model" : "material")} not found");
                continue;
            }
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), e.sourceName), mat);
            touched.Add(e.model);
            swapped.Add(AssetDatabase.LoadAssetAtPath<Material>(shaded ? e.original : e.shaded));
            report.AppendLine($"  {e.model}: {e.sourceName} -> {mat.name}");
        }
        foreach (var path in touched)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.SaveAndReimport();
        }

        if (shaded) MeasureHeights(report);

        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            if (terrain.terrainData == null) continue;
            terrain.terrainData.RefreshPrototypes();
            terrain.Flush();
        }

        // Scene overrides are only reported: tools do not edit the owner's scene.
        var still = new List<string>();
        foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (var m in renderer.sharedMaterials)
                if (m != null && swapped.Contains(m)) { still.Add(renderer.name + " (" + renderer.transform.root.name + ")"); break; }
        if (still.Count > 0)
            report.AppendLine($"Still using the other material in the open scene ({still.Count}), set by hand if wanted: " + string.Join(", ", still));

        AssetDatabase.SaveAssets();
        Debug.Log(report.ToString());
    }

    // Bottom and height of every mesh using each shaded material, as the shader measures them:
    // (world y - pivot y) / length of the object's x axis.
    static void MeasureHeights(StringBuilder report)
    {
        var ranges = new Dictionary<Material, Vector2>();
        var models = new HashSet<string>();
        foreach (var e in Entries) models.Add(e.model);
        foreach (var model in models)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            if (root == null) continue;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Matrix4x4 m = renderer.transform.localToWorldMatrix;
                float scale = Mathf.Max(((Vector3)m.GetColumn(0)).magnitude, 1e-4f);
                Vector3 pivot = renderer.transform.position;
                Bounds b = filter.sharedMesh.bounds;
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    float y = (m.MultiplyPoint3x4(c).y - pivot.y) / scale;
                    lo = Mathf.Min(lo, y);
                    hi = Mathf.Max(hi, y);
                }
                foreach (var mat in renderer.sharedMaterials)
                {
                    if (mat == null || mat.shader == null || mat.shader.name != "Lostlight/Bush Blend") continue;
                    ranges[mat] = ranges.TryGetValue(mat, out var r) ? new Vector2(Mathf.Min(r.x, lo), Mathf.Max(r.y, hi)) : new Vector2(lo, hi);
                }
            }
        }
        foreach (var kv in ranges)
        {
            kv.Key.SetFloat("_BaseOffset", kv.Value.x);
            kv.Key.SetFloat("_BushHeight", Mathf.Max(kv.Value.y - kv.Value.x, 0.05f));
            EditorUtility.SetDirty(kv.Key);
            report.AppendLine($"  {kv.Key.name}: bottom {kv.Value.x:0.00} m, height {kv.Value.y - kv.Value.x:0.00} m (unscaled, from pivot)");
        }
    }
}
