using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Makes every tree in the open scene bigger, so the canopy closes overhead (owner's request, 2026-11-27):
//   Lostlight > Map > Scale Trees Up (x1.5)      and, to go back,      Lostlight > Map > Scale Trees Down (/1.5)
//   Lostlight > Map > Scale Trees Up (x1.125)    and                   Lostlight > Map > Scale Trees Down (/1.125)  (finer steps)
// Scales painted terrain trees (widthScale and heightScale, on every terrain) and hand-placed instances of the
// same tree prefabs (localScale), each around its own base, so trees do not move. Prototypes without a
// collider (bushes) are left alone: bushes are hiding spots and their footprints must keep matching.
// Undo (Ctrl+Z) reverts it within the session. Afterwards the trunks are thicker, so:
//   Lostlight > Map > Create Tree NavMesh Blockers, re-bake both NavMesh surfaces, Check Navigation, save.
public static class TreeScaleTool
{
    public const float Factor = 1.5f;

    [MenuItem("Lostlight/Map/Scale Trees Up (x1.5)")]
    static void ScaleUp() => Run(Factor);

    [MenuItem("Lostlight/Map/Scale Trees Down (/1.5)")]
    static void ScaleDown() => Run(1f / Factor);

    // Smaller steps for tuning (owner, 2026-11-28: x1.5 may have been too much).
    public const float SmallFactor = 1.125f;

    [MenuItem("Lostlight/Map/Scale Trees Up (x1.125)")]
    static void ScaleUpSmall() => Run(SmallFactor);

    [MenuItem("Lostlight/Map/Scale Trees Down (/1.125)")]
    static void ScaleDownSmall() => Run(1f / SmallFactor);

    static void Run(float factor)
    {
        var (terrainTrees, placed) = Count();
        string what = factor > 1f ? $"x{factor:0.##}" : $"/{1f / factor:0.##}";
        if (!EditorUtility.DisplayDialog("Scale Trees " + what,
                $"Scale {terrainTrees} painted trees and {placed} hand-placed trees by {what}? Bushes are not changed.\n\n" +
                "Run it once. Afterwards: Create Tree NavMesh Blockers, re-bake both NavMesh surfaces, Check Navigation, save.",
                "Scale", "Cancel"))
            return;
        var report = Apply(factor);
        Debug.Log(report);
    }

    // Tree prefabs = terrain tree prototypes that have a collider (bushes have none).
    static HashSet<GameObject> TreePrefabs()
    {
        var set = new HashSet<GameObject>();
        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            if (terrain.terrainData == null) continue;
            foreach (var p in terrain.terrainData.treePrototypes)
                if (p.prefab != null && StalkerCover.TrunkRadius(p.prefab) > 0f) set.Add(p.prefab);
        }
        return set;
    }

    static List<Transform> PlacedTrees(HashSet<GameObject> prefabs)
    {
        var list = new List<Transform>();
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(go);
            if (source != null && prefabs.Contains(source)) list.Add(go.transform);
        }
        return list;
    }

    static (int terrainTrees, int placed) Count()
    {
        var prefabs = TreePrefabs();
        int n = 0;
        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var data = terrain.terrainData;
            if (data == null) continue;
            foreach (var t in data.treeInstances)
                if (t.prototypeIndex < data.treePrototypes.Length && prefabs.Contains(data.treePrototypes[t.prototypeIndex].prefab)) n++;
        }
        return (n, PlacedTrees(prefabs).Count);
    }

    // Public so it can be run in batch mode (tests on a copy of the project).
    public static string Apply(float factor)
    {
        var prefabs = TreePrefabs();
        var report = new StringBuilder($"[TreeScaleTool] Scaled trees by {factor:0.###}:\n");

        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var data = terrain.terrainData;
            if (data == null || data.treeInstanceCount == 0) continue;
            Undo.RegisterCompleteObjectUndo(data, "Scale Trees");
            var trees = data.treeInstances;
            int changed = 0;
            for (int i = 0; i < trees.Length; i++)
            {
                int p = trees[i].prototypeIndex;
                if (p >= data.treePrototypes.Length || !prefabs.Contains(data.treePrototypes[p].prefab)) continue;
                trees[i].widthScale *= factor;
                trees[i].heightScale *= factor;
                changed++;
            }
            data.treeInstances = trees;
            EditorUtility.SetDirty(data);
            terrain.Flush();
            report.AppendLine($"  terrain '{terrain.name}': {changed} of {trees.Length} trees");
        }

        var placed = PlacedTrees(prefabs);
        foreach (var t in placed)
        {
            Undo.RecordObject(t, "Scale Trees");
            t.localScale *= factor;
        }
        report.AppendLine($"  hand-placed: {placed.Count} trees");

        if (placed.Count > 0) EditorSceneManager.MarkSceneDirty(placed[0].gameObject.scene);
        else EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        report.Append("Next: Lostlight > Map > Create Tree NavMesh Blockers, re-bake both NavMesh surfaces (Humanoid and Stalker), " +
                      "Lostlight > Map > Check Navigation and Check Hiding Spots, then save the scene.");
        return report.ToString();
    }
}
