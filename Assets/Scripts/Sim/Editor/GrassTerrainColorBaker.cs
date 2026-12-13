using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Bakes the colour of the terrain into one top-down texture so the grass shader
// ("Lostlight/Grass Blend") can tint each blade's root with the ground under it.
//   Lostlight > Map > Bake Grass Terrain Colors   (re-run after repainting terrain layers or moving terrains)
// Covers every active terrain in the open scene. Each pixel is the splat-weighted average colour of the
// terrain layers at that spot (each layer reduced to its average diffuse colour, with its diffuse remap).
// Writes GrassTerrainColor.png and creates or updates GrassBlend.mat next to grass.mat. The material is
// not assigned anywhere: swap it onto the grass detail prefab by hand. Visual only; no gameplay data changes.
public static class GrassTerrainColorBaker
{
    const string Folder = "Assets/Textures & materials/Grass";
    const string MapPath = Folder + "/GrassTerrainColor.png";
    const string MaterialPath = Folder + "/GrassBlend.mat";
    const string SourceMaterialPath = Folder + "/grass.mat";
    const string ShaderName = "Lostlight/Grass Blend";
    const int MaxResolution = 1024;

    [MenuItem("Lostlight/Map/Bake Grass Terrain Colors")]
    public static void Bake()
    {
        var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
        var bounds = new Rect();
        bool any = false;
        foreach (var t in terrains)
        {
            if (!t.isActiveAndEnabled || t.terrainData == null) continue;
            var r = TerrainRect(t);
            bounds = any ? Union(bounds, r) : r;
            any = true;
        }
        if (!any)
        {
            EditorUtility.DisplayDialog("Bake Grass Terrain Colors", "No active terrain in the open scene.", "OK");
            return;
        }

        float texel = Mathf.Max(bounds.width, bounds.height) / MaxResolution;
        int width = Mathf.Max(1, Mathf.CeilToInt(bounds.width / texel));
        int height = Mathf.Max(1, Mathf.CeilToInt(bounds.height / texel));
        var pixels = new Color[width * height];
        var filled = new bool[width * height];
        var report = new StringBuilder();
        Color sum = Color.black;
        int sumCount = 0;

        try
        {
            foreach (var t in terrains)
            {
                if (!t.isActiveAndEnabled || t.terrainData == null) continue;
                var data = t.terrainData;
                var layers = data.terrainLayers;
                if (layers == null || layers.Length == 0 || data.alphamapLayers == 0) continue;

                var layerColors = new Color[layers.Length];
                for (int l = 0; l < layers.Length; l++) layerColors[l] = LayerColor(layers[l]);

                int res = data.alphamapResolution;
                float[,,] alpha = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
                int layerCount = Mathf.Min(layers.Length, alpha.GetLength(2));
                var rect = TerrainRect(t);

                EditorUtility.DisplayProgressBar("Bake Grass Terrain Colors", t.name, 0f);
                for (int y = 0; y < height; y++)
                {
                    float wz = bounds.yMin + (y + 0.5f) * texel;
                    if (wz < rect.yMin || wz > rect.yMax) continue;
                    float v = (wz - rect.yMin) / rect.height;
                    int ay = Mathf.Clamp(Mathf.RoundToInt(v * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);

                    for (int x = 0; x < width; x++)
                    {
                        int i = y * width + x;
                        if (filled[i]) continue;
                        float wx = bounds.xMin + (x + 0.5f) * texel;
                        if (wx < rect.xMin || wx > rect.xMax) continue;
                        float u = (wx - rect.xMin) / rect.width;
                        int ax = Mathf.Clamp(Mathf.RoundToInt(u * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);

                        Color c = Color.black;
                        float w = 0f;
                        for (int l = 0; l < layerCount; l++)
                        {
                            float a = alpha[ay, ax, l];
                            c += layerColors[l] * a;
                            w += a;
                        }
                        if (w > 1e-4f) c /= w; else c = layerColors[0];
                        c.a = 1f;
                        pixels[i] = c;
                        filled[i] = true;
                        sum += c;
                        sumCount++;
                    }
                }
                report.AppendLine($"  terrain '{t.name}': {layers.Length} layers, alphamap {res}");
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        // Pixels between or outside terrains get the overall average, so the edges do not go black.
        Color fallback = sumCount > 0 ? sum / sumCount : new Color(0.3f, 0.28f, 0.22f);
        fallback.a = 1f;
        for (int i = 0; i < pixels.Length; i++) if (!filled[i]) pixels[i] = fallback;

        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(MapPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(MapPath, ImportAssetOptions.ForceUpdate);

        var importer = (TextureImporter)AssetImporter.GetAtPath(MapPath);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Compressed;
        importer.SaveAndReimport();
        var map = AssetDatabase.LoadAssetAtPath<Texture2D>(MapPath);

        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        bool created = false;
        if (material == null)
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"GrassTerrainColorBaker: shader '{ShaderName}' not found. Is GrassBlend.shader in the project?");
                return;
            }
            material = new Material(shader) { name = "GrassBlend", enableInstancing = true };
            var source = AssetDatabase.LoadAssetAtPath<Material>(SourceMaterialPath);
            if (source != null && source.HasProperty("_Basemap") && source.GetTexture("_Basemap") != null)
                material.SetTexture("_BaseMap", source.GetTexture("_Basemap"));
            AssetDatabase.CreateAsset(material, MaterialPath);
            created = true;
        }

        material.SetTexture("_TerrainColorMap", map);
        material.SetVector("_TerrainColorRect",
            new Vector4(bounds.xMin, bounds.yMin, 1f / (width * texel), 1f / (height * texel)));
        material.SetFloat("_HasTerrainMap", 1f);
        material.EnableKeyword("_HASTERRAINMAP_ON");
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();

        Debug.Log($"Grass terrain colours baked: {width}x{height} px, {texel:0.##} m per pixel, covering " +
                  $"x {bounds.xMin:0}..{bounds.xMax:0}, z {bounds.yMin:0}..{bounds.yMax:0}.\n" + report +
                  (created ? $"Created {MaterialPath}. Assign it to the grass detail prefab to use it." : $"Updated {MaterialPath}."));
        EditorGUIUtility.PingObject(material);
    }

    static Rect TerrainRect(Terrain t)
    {
        Vector3 p = t.transform.position;
        Vector3 s = t.terrainData.size;
        return new Rect(p.x, p.z, s.x, s.z);
    }

    static Rect Union(Rect a, Rect b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
                               Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
    }

    // Average colour of a terrain layer as the terrain shader would show it (diffuse remap applied).
    static Color LayerColor(TerrainLayer layer)
    {
        if (layer == null) return new Color(0.3f, 0.28f, 0.22f);
        Color avg = AverageColor(layer.diffuseTexture);
        Vector4 min = layer.diffuseRemapMin, max = layer.diffuseRemapMax;
        return new Color(min.x + avg.r * (max.x - min.x),
                         min.y + avg.g * (max.y - min.y),
                         min.z + avg.b * (max.z - min.z), 1f);
    }

    // Downsamples on the GPU, so the texture does not need Read/Write enabled. Result is in gamma space,
    // which matches the sRGB PNG written above.
    static Color AverageColor(Texture2D source)
    {
        if (source == null) return Color.gray;
        const int size = 32;
        var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        Graphics.Blit(source, rt);
        RenderTexture.active = rt;
        var read = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
        read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        read.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);

        Color sum = Color.black;
        var px = read.GetPixels();
        foreach (var c in px) sum += c;
        Object.DestroyImmediate(read);
        Color result = sum / px.Length;
        result.a = 1f;
        return result;
    }
}
