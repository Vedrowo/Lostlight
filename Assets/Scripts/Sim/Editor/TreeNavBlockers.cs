using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Terrain-painted trees are not GameObjects, so the NavMesh bake ignores them and agents walk through
// the trunks (checked 2026-11-24 on MainGame 1: NavMesh inside 369 of 772 trunks for the Stalker, with
// both render-mesh and collider geometry). This tool puts one invisible Not Walkable NavMeshModifierVolume
// on each trunk, under "_TreeNavBlockers" (tag EditorOnly, so builds leave it out; only the bake uses it).
//   Lostlight > Map > Create Tree NavMesh Blockers   (re-run after painting trees, then re-bake both surfaces)
// Trees whose prefab has no collider (bushes) are skipped. Trunk radius = the prefab's collider radius
// times the prefab and instance width scale.
public static class TreeNavBlockers
{
    public const string RootName = "_TreeNavBlockers";
    const int NotWalkableArea = 1;
    const float BlockerHeight = 6f;   // from 1 m below the trunk base to 5 m above it

    [MenuItem("Lostlight/Map/Create Tree NavMesh Blockers")]
    public static void Create()
    {
        var old = GameObject.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        var root = new GameObject(RootName);
        root.tag = "EditorOnly";
        int count = 0, skipped = 0;
        var report = new StringBuilder();

        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var data = terrain.terrainData;
            if (data == null || data.treeInstanceCount == 0) continue;
            var radii = new float[data.treePrototypes.Length];
            for (int p = 0; p < radii.Length; p++) radii[p] = TrunkRadius(data.treePrototypes[p].prefab);

            for (int i = 0; i < data.treeInstanceCount; i++)
            {
                var tree = data.GetTreeInstance(i);
                float r = tree.prototypeIndex < radii.Length ? radii[tree.prototypeIndex] * tree.widthScale : 0f;
                if (r <= 0f) { skipped++; continue; }

                Vector3 pos = Vector3.Scale(tree.position, data.size) + terrain.transform.position;
                pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;

                var go = new GameObject("Tree" + count);
                go.transform.SetParent(root.transform, false);
                go.transform.position = pos;
                var volume = go.AddComponent<NavMeshModifierVolume>();
                volume.size = new Vector3(2f * r, BlockerHeight, 2f * r);
                volume.center = new Vector3(0f, BlockerHeight * 0.5f - 1f, 0f);
                volume.area = NotWalkableArea;
                count++;
            }
            report.AppendLine($"  terrain '{terrain.name}': {data.treeInstanceCount} trees");
        }

        Undo.RegisterCreatedObjectUndo(root, "Create Tree NavMesh Blockers");
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log($"[TreeNavBlockers] {count} trunk blocker(s) under '{RootName}', {skipped} tree(s) without a collider skipped (bushes).\n{report}" +
                  "Now press Bake on both NavMesh surfaces (Humanoid and Stalker), then run Lostlight > Map > Check Navigation and save.");
    }

    // Same trunk radius rule as the Stalker's cover (one place for it).
    static float TrunkRadius(GameObject prefab) => StalkerCover.TrunkRadius(prefab);

    // For Check Navigation: blocker count against the number of trees with a collider.
    public static (int blockers, int trees) Counts()
    {
        var root = GameObject.Find(RootName);
        int blockers = root != null ? root.GetComponentsInChildren<NavMeshModifierVolume>().Length : 0;
        int trees = 0;
        foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var data = terrain.terrainData;
            if (data == null) continue;
            var has = new bool[data.treePrototypes.Length];
            for (int p = 0; p < has.Length; p++) has[p] = TrunkRadius(data.treePrototypes[p].prefab) > 0f;
            for (int i = 0; i < data.treeInstanceCount; i++)
            {
                int idx = data.GetTreeInstance(i).prototypeIndex;
                if (idx < has.Length && has[idx]) trees++;
            }
        }
        return (blockers, trees);
    }
}
