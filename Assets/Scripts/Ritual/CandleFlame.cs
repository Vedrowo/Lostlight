using UnityEngine;

// A candle flame built at runtime (stage 4f): a small particle flame and a flickering point light at the
// top of the candle's mesh. Placeholder art until the owner makes a flame; tune it on the component.
public class CandleFlame : MonoBehaviour
{
    [Tooltip("Height of the flame above the top of the candle mesh (metres).")]
    public float wickOffset = 0.01f;
    [Tooltip("Flame size relative to the candle's width.")]
    public float sizeToWidth = 0.9f;
    public Color coreColor = new Color(1f, 0.92f, 0.65f, 1f);
    public Color edgeColor = new Color(1f, 0.45f, 0.1f, 1f);

    [Header("Light")]
    public Color lightColor = new Color(1f, 0.62f, 0.28f);
    public float lightIntensity = 1.6f;
    public float lightRange = 4f;
    [Range(0f, 1f)] public float flicker = 0.25f;
    public float flickerSpeed = 9f;
    public float igniteTime = 0.35f;

    public bool IsLit { get; private set; }

    Light glow;
    ParticleSystem flame;
    float litTime;
    float noiseSeed;

    static Texture2D flameTexture;

    public void Ignite(Material material)
    {
        if (IsLit) return;
        IsLit = true;
        litTime = EpisodeClock.Now;
        noiseSeed = Random.Range(0f, 100f);
        Build(material);
        if (flame != null) flame.Play();
    }

    // Episode reset (stage 5b): removes the flame and its light.
    public void Extinguish()
    {
        IsLit = false;
        if (glow != null) Destroy(glow.gameObject);   // the "Flame" object, with the particles under it
        glow = null;
        flame = null;
    }

    void Build(Material material)
    {
        // Top of the candle mesh (wick) and its width, from the renderers.
        var candle = GetComponent<RitualCandle>();
        Bounds b;
        if (candle == null || !candle.TryGetBounds(out b)) b = new Bounds(transform.position, Vector3.one * 0.1f);
        float width = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z), 0.02f, 0.5f);
        float size = width * sizeToWidth;

        var root = new GameObject("Flame");
        root.transform.SetParent(transform, false);
        root.transform.position = new Vector3(b.center.x, b.max.y + wickOffset + size * 0.3f, b.center.z);
        root.transform.rotation = Quaternion.identity;

        glow = root.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = lightColor;
        glow.range = lightRange;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;

        var psGo = new GameObject("Particles");
        psGo.transform.SetParent(root.transform, false);
        psGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // emit upwards
        flame = psGo.AddComponent<ParticleSystem>();
        flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = flame.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(size * 0.8f, size * 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size);
        main.startColor = coreColor;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 40;
        main.gravityModifier = 0f;

        var emission = flame.emission;
        emission.rateOverTime = 40f;

        var shape = flame.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 4f;
        shape.radius = size * 0.08f;

        var col = flame.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(edgeColor, 0.55f), new GradientColorKey(edgeColor * 0.6f, 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var sol = flame.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));

        var r = psGo.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = MakeMaterial(material);
    }

    // An additive URP particle material with a soft round texture.
    static Material MakeMaterial(Material source)
    {
        Material m;
        if (source != null) m = new Material(source);
        else
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            m = new Material(shader);
        }
        SetUpAdditive(m);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", FlameTexture());
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", FlameTexture());
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        return m;
    }

    // Additive blending on the URP particle shader (what its inspector sets for Blending Mode: Additive).
    public static void SetUpAdditive(Material m)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetOverrideTag("RenderType", "Transparent");
    }

    public static Texture2D FlameTexture()
    {
        if (flameTexture != null) return flameTexture;
        const int n = 64;
        flameTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CandleFlameSoft" };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f;
                float dy = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
        flameTexture.SetPixels(px);
        flameTexture.Apply();
        return flameTexture;
    }

    void Update()
    {
        if (!IsLit || glow == null) return;
        float ramp = igniteTime > 0f ? Mathf.Clamp01((EpisodeClock.Now - litTime) / igniteTime) : 1f;
        float n = Mathf.PerlinNoise(noiseSeed, EpisodeClock.Now * flickerSpeed) * 2f - 1f;
        glow.intensity = lightIntensity * ramp * (1f + n * flicker);
    }
}
