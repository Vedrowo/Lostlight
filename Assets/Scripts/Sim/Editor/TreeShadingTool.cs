using System.Text;
using UnityEditor;
using UnityEngine;

// Shades the trees like the grass and bushes (owner's request, 2026-12-11):
//   Lostlight > Graphics > Trees: Shaded Like Grass    and, to go back,    Lostlight > Graphics > Trees: Unshaded
// Shaded: the tree prefabs use LeavesTranslucent.mat (as Tree Leaves: Translucent) with its "Shade Like The Grass"
// option on, and BarkShaded.mat ("Lostlight/Bark Blend") in place of Bark.mat. It also measures the canopy (leaf
// sub-meshes) and the trunk bottom (bark sub-meshes) of the tree models and writes them into the materials.
// Unshaded: the option off and Bark.mat back; the leaves stay translucent (Tree Leaves: Original for the old ones).
// The scene file and the original materials are not changed.
public static class TreeShadingTool
{
    const string Folder = "Assets/Textures & materials/Tree/";
    const string LeavesOriginal = Folder + "Leaves.mat";
    const string LeavesTranslucent = Folder + "LeavesTranslucent.mat";
    const string BarkOriginal = Folder + "Bark.mat";
    const string BarkShaded = Folder + "BarkShaded.mat";
    const string TreeFolder = "Assets/Models/Trees";
    const string GrassMaterial = "Assets/Textures & materials/Grass/GrassBlend.mat";

    [MenuItem("Lostlight/Graphics/Trees: Shaded Like Grass")]
    static void UseShaded()
    {
        LeafTranslucencyTool.Swap(LeavesOriginal, LeavesTranslucent);
        LeafTranslucencyTool.Swap(BarkOriginal, BarkShaded);
        var leaves = AssetDatabase.LoadAssetAtPath<Material>(LeavesTranslucent);
        var bark = AssetDatabase.LoadAssetAtPath<Material>(BarkShaded);
        if (leaves == null || bark == null) return;

        leaves.SetFloat("_GroundShading", 1f);
        leaves.EnableKeyword("_GROUND_SHADING");
        // The ground colours come from the grass's baked map (Lostlight > Map > Bake Grass Terrain Colors).
        var grass = AssetDatabase.LoadAssetAtPath<Material>(GrassMaterial);
        if (grass != null && grass.HasProperty("_TerrainColorMap"))
            foreach (var mat in new[] { leaves, bark })
            {
                mat.SetTexture("_TerrainColorMap", grass.GetTexture("_TerrainColorMap"));
                mat.SetVector("_TerrainColorRect", grass.GetVector("_TerrainColorRect"));
            }
        else Debug.LogWarning("[TreeShadingTool] GrassBlend.mat not found: run Lostlight > Map > Bake Grass Terrain Colors, then this again.");
        Measure(leaves, bark);
        EditorUtility.SetDirty(leaves);
        EditorUtility.SetDirty(bark);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Lostlight/Graphics/Trees: Unshaded")]
    static void UseUnshaded()
    {
        LeafTranslucencyTool.Swap(BarkShaded, BarkOriginal);
        var leaves = AssetDatabase.LoadAssetAtPath<Material>(LeavesTranslucent);
        if (leaves == null) return;
        leaves.SetFloat("_GroundShading", 0f);
        leaves.DisableKeyword("_GROUND_SHADING");
        EditorUtility.SetDirty(leaves);
        AssetDatabase.SaveAssets();
    }

    // Heights as the shaders measure them: (world y - pivot y) / length of the object's x axis.
    static void Measure(Material leaves, Material bark)
    {
        float leafLo = float.MaxValue, leafHi = float.MinValue, barkLo = float.MaxValue;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { TreeFolder }))
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (root == null) continue;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var mesh = filter.sharedMesh;
                var mats = renderer.sharedMaterials;
                Matrix4x4 m = renderer.transform.localToWorldMatrix;
                float scale = Mathf.Max(((Vector3)m.GetColumn(0)).magnitude, 1e-4f);
                float pivotY = renderer.transform.position.y;
                for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
                {
                    if (mats[i] != leaves && mats[i] != bark) continue;
                    Bounds b = mesh.GetSubMesh(i).bounds;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int c = 0; c < 8; c++)
                    {
                        var p = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                        float y = (m.MultiplyPoint3x4(p).y - pivotY) / scale;
                        lo = Mathf.Min(lo, y);
                        hi = Mathf.Max(hi, y);
                    }
                    if (mats[i] == leaves) { leafLo = Mathf.Min(leafLo, lo); leafHi = Mathf.Max(leafHi, hi); }
                    else barkLo = Mathf.Min(barkLo, lo);
                }
            }
        }

        var report = new StringBuilder("[TreeShadingTool] Trees: Shaded Like Grass\n");
        if (leafLo < leafHi)
        {
            leaves.SetFloat("_CanopyBottom", leafLo);
            leaves.SetFloat("_CanopyHeight", leafHi - leafLo);
            report.AppendLine($"  canopy: bottom {leafLo:0.00}, height {leafHi - leafLo:0.00} (unscaled, from pivot)");
        }
        else report.AppendLine("  canopy: no leaf sub-meshes found, kept the material's values");
        if (barkLo < float.MaxValue)
        {
            bark.SetFloat("_BaseOffset", barkLo);
            report.AppendLine($"  trunk bottom: {barkLo:0.00} (unscaled, from pivot)");
        }
        else report.AppendLine("  trunk: no bark sub-meshes found, kept the material's values");
        Debug.Log(report.ToString());
    }
}
