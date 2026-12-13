using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Switches the tree leaves between the original material and the translucent one (owner's request, 2026-12-10:
// subsurface scattering on the trees):
//   Lostlight > Graphics > Tree Leaves: Translucent    and, to go back,    Lostlight > Graphics > Tree Leaves: Original
// It swaps Leaves.mat <-> LeavesTranslucent.mat on the renderers of the tree prefabs under Assets/Models/Trees
// (Tree1, Tree2, Tree3; Tree01 to Tree03 and the painted terrain trees pick it up from them), then refreshes the
// terrains' tree prototypes. The scene file is not changed. A hand-placed tree whose leaves material is
// overridden in the scene is listed in the Console, not changed.
public static class LeafTranslucencyTool
{
    const string OriginalPath = "Assets/Textures & materials/Tree/Leaves.mat";
    const string TranslucentPath = "Assets/Textures & materials/Tree/LeavesTranslucent.mat";
    const string TreeFolder = "Assets/Models/Trees";

    [MenuItem("Lostlight/Graphics/Tree Leaves: Translucent")]
    static void UseTranslucent() => Swap(OriginalPath, TranslucentPath);

    [MenuItem("Lostlight/Graphics/Tree Leaves: Original")]
    static void UseOriginal() => Swap(TranslucentPath, OriginalPath);

    internal static void Swap(string fromPath, string toPath)
    {
        var from = AssetDatabase.LoadAssetAtPath<Material>(fromPath);
        var to = AssetDatabase.LoadAssetAtPath<Material>(toPath);
        if (from == null || to == null)
        {
            EditorUtility.DisplayDialog("Tree Leaves", $"Material not found:\n{(from == null ? fromPath : toPath)}", "OK");
            return;
        }

        var report = new StringBuilder($"[LeafTranslucencyTool] {from.name} -> {to.name}\n");
        int prefabsChanged = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { TreeFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            int slots = 0;
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    // A renderer inside another tree prefab nested here is changed in that prefab's own file,
                    // so this one inherits it (no override). Renderers coming straight from a model file are ours.
                    string source = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(renderer.gameObject);
                    if (!string.IsNullOrEmpty(source) && source != path && source.EndsWith(".prefab")) continue;

                    var materials = renderer.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] != from) continue;
                        materials[i] = to;
                        changed = true;
                        slots++;
                    }
                    if (changed) renderer.sharedMaterials = materials;
                }
                if (slots > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    prefabsChanged++;
                    report.AppendLine($"  {path}: {slots} material slot(s)");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Painted trees: make the terrains re-read their prototypes so the new material shows at once.
        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            if (terrain.terrainData == null) continue;
            terrain.terrainData.RefreshPrototypes();
            terrain.Flush();
        }

        // Scene overrides are only reported: agents and tools do not edit the owner's scene.
        var overridden = new List<string>();
        foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (var m in renderer.sharedMaterials)
                if (m == from) { overridden.Add(renderer.name + " (" + renderer.transform.root.name + ")"); break; }

        report.AppendLine($"Prefabs changed: {prefabsChanged}.");
        if (overridden.Count > 0)
            report.AppendLine($"Still using {from.name} in the open scene ({overridden.Count}), set by hand if wanted: " + string.Join(", ", overridden));
        Debug.Log(report.ToString());
        AssetDatabase.SaveAssets();
    }
}
