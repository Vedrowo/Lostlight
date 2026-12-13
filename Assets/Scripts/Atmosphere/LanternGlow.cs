using System.Collections.Generic;
using UnityEngine;

// Softer, candle-like lanterns (2026-12-12, owner's request; PROPOSED values, presentation only, not play-tested).
// Put this on the same GameObject as HorrorAtmosphere and GroundMist (or any scene object). In Play mode it finds the
// lantern lights (point lights under an object whose name contains `nameContains`, or under a GuideLamp) and:
//   1. Light: a warm candle colour, a lower intensity and a shorter range than the placed ones (20 to 50, range 80,
//      pure amber), so a lantern makes a pool of light instead of lighting the forest far around it.
//   2. Flicker: a slow, uneven breathing plus a faint fast shiver, on the light, the flame's glow and the halo.
//   3. Flame: the glowing flame mesh (the renderers GuideLamp switches) gets a softer orange glow through a property
//      block, so the material asset (Assets/Models/Lantern/Flame.mat) is not changed.
//   4. Halo: a hidden, never-saved soft additive billboard around each flame that shows in the dusk and the mist,
//      faint by day and full at night (HorrorAtmosphere.Night, or the sun's elevation).
// GuideLamp still decides whether a lamp is lit: this only changes intensity and colour, never Light.enabled or
// Renderer.enabled, and the halo shows only while its light is enabled. Nothing is saved to the scene; disabling
// the component puts the placed values back and removes the halos. No gameplay reads these values (the bots see a
// lamp by GuideLamp.IsLit and fixed ranges in code), nothing here uses UnityEngine.Random or gameplay timers
// (Time.time is used for the look only), so recorded Stalker traces stay identical.
[DisallowMultipleComponent]
[DefaultExecutionOrder(70)]   // after GuideLamp has switched its lights this frame
public class LanternGlow : MonoBehaviour
{
    [Header("Which lights")]
    [Tooltip("Point lights under an object whose name contains this (any case) are lanterns. Lights under a GuideLamp always are.")]
    public string nameContains = "lantern";

    [Header("Light")]
    [Tooltip("Candle-like warm colour (about 1900 K). The placed lights were pure amber (1, 0.77, 0).")]
    public Color lightColor = new Color(1f, 0.56f, 0.24f);
    [Tooltip("The placed lights were 20 and 50.")]
    public float intensity = 7f;
    [Tooltip("Metres. The placed lights were 80, which lit trees far away.")]
    public float range = 20f;

    [Header("Flicker")]
    [Tooltip("Slow breathing of the flame (fraction of the intensity).")]
    [Range(0f, 0.5f)] public float flicker = 0.12f;
    public float flickerSpeed = 1.8f;
    [Tooltip("Faint fast shiver on top (fraction of the intensity).")]
    [Range(0f, 0.3f)] public float shiver = 0.04f;
    public float shiverSpeed = 11f;

    [Header("Flame glow")]
    [Tooltip("Change the glow of the flame mesh (Flame.mat is left as it is).")]
    public bool softenFlame = true;
    [Tooltip("HDR emission of the flame. Flame.mat has (3.7, 3.4, 0), a hot yellow that blooms hard.")]
    [ColorUsage(false, true)] public Color flameEmission = new Color(2.2f, 0.95f, 0.28f);

    [Header("Halo")]
    public bool halo = true;
    public Color haloColor = new Color(1f, 0.52f, 0.2f);
    [Tooltip("Width of the halo (metres).")]
    public float haloSize = 1.6f;
    [Tooltip("Strength at night.")]
    [Range(0f, 1f)] public float haloStrength = 0.22f;
    [Tooltip("Strength by day, as a fraction of the night value.")]
    [Range(0f, 1f)] public float haloDayFactor = 0.15f;
    [Tooltip("Metres the halo sits towards the camera, so it does not cut into the lantern body.")]
    public float haloTowardsCamera = 0.35f;

    class Lamp
    {
        public Light light;
        public Color color;
        public float intensity, range;
        public Renderer[] flames;
        public Transform halo;
        public Renderer haloRenderer;
        public float seed;
    }

    readonly List<Lamp> lamps = new List<Lamp>();
    Material haloMaterial;
    MaterialPropertyBlock block;
    HorrorAtmosphere atmosphere;
    SunlightControl sunlight;

    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    void OnEnable()
    {
        block = new MaterialPropertyBlock();
        atmosphere = FindAnyObjectByType<HorrorAtmosphere>();
        sunlight = FindAnyObjectByType<SunlightControl>();
        Collect();
    }

    void OnDisable()
    {
        foreach (var l in lamps)
        {
            if (l.light != null) { l.light.color = l.color; l.light.intensity = l.intensity; l.light.range = l.range; }
            if (l.flames != null) foreach (var r in l.flames) if (r != null) r.SetPropertyBlock(null);
            if (l.halo != null) Destroy(l.halo.gameObject);
        }
        lamps.Clear();
        if (haloMaterial != null) Destroy(haloMaterial);
        haloMaterial = null;
    }

    void Collect()
    {
        string key = string.IsNullOrEmpty(nameContains) ? null : nameContains.ToLowerInvariant();
        foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (light.type != LightType.Point) continue;
            Transform root = LampRoot(light.transform, key);
            if (root == null) continue;

            var lamp = new Lamp
            {
                light = light,
                color = light.color,
                intensity = light.intensity,
                range = light.range,
                flames = GuideLamp.FindGlowRenderers(root.gameObject),
                seed = Seed(light.transform.position),
            };
            light.color = lightColor;
            light.range = range;
            if (halo) MakeHalo(lamp);
            lamps.Add(lamp);
        }
    }

    // The lantern object above this light: the nearest GuideLamp, or the highest parent (within a few levels)
    // whose name contains the key. Null when the light is not a lantern's.
    static Transform LampRoot(Transform t, string key)
    {
        var guide = t.GetComponentInParent<GuideLamp>(true);
        if (guide != null) return guide.transform;
        if (key == null) return null;
        Transform found = null;
        Transform p = t;
        for (int i = 0; i < 4 && p != null; i++, p = p.parent)
            if (p.name.ToLowerInvariant().Contains(key)) found = p;
        return found;
    }

    // A fixed offset per lamp from its position, so the lamps flicker out of step and always the same way.
    static float Seed(Vector3 p) => Mathf.Repeat(p.x * 12.9898f + p.z * 78.233f + p.y * 37.719f, 97f);

    void MakeHalo(Lamp lamp)
    {
        if (haloMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) { halo = false; Debug.LogWarning("[LanternGlow] URP Particles/Unlit shader not found; no halos."); return; }
            haloMaterial = new Material(shader) { name = "LanternHalo (generated)", hideFlags = HideFlags.DontSave };
            CandleFlame.SetUpAdditive(haloMaterial);
            haloMaterial.SetTexture("_BaseMap", CandleFlame.FlameTexture());
        }
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Lantern Halo";
        go.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
        Destroy(go.GetComponent<Collider>());
        go.transform.localScale = Vector3.one * haloSize;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = haloMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        lamp.halo = go.transform;
        lamp.haloRenderer = r;
    }

    float Night()
    {
        if (atmosphere != null && atmosphere.isActiveAndEnabled) return atmosphere.Night;
        if (sunlight == null) return 1f;
        float elevation = SunlightControl.SunElevation(sunlight.timeOfDay / 24f);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, -18f, elevation));
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        float t = Time.time;
        float haloAlpha = haloStrength * Mathf.Lerp(haloDayFactor, 1f, Night());

        foreach (var l in lamps)
        {
            if (l.light == null) continue;
            float n = (Mathf.PerlinNoise(l.seed, t * flickerSpeed) * 2f - 1f) * flicker
                    + (Mathf.PerlinNoise(l.seed + 31.7f, t * shiverSpeed) * 2f - 1f) * shiver;
            float k = Mathf.Max(0f, 1f + n);

            l.light.color = lightColor;
            l.light.range = range;
            l.light.intensity = intensity * k;

            if (softenFlame && l.flames != null)
                foreach (var r in l.flames)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionId, flameEmission * k);
                    r.SetPropertyBlock(block);
                }

            if (l.halo != null)
            {
                bool lit = l.light.isActiveAndEnabled && cam != null && haloAlpha > 0.001f;
                if (l.halo.gameObject.activeSelf != lit) l.halo.gameObject.SetActive(lit);
                if (!lit) continue;
                Vector3 p = l.light.transform.position;
                Vector3 toCam = cam.transform.position - p;
                float d = toCam.magnitude;
                if (d > 0.001f) p += toCam / d * Mathf.Min(haloTowardsCamera, d * 0.5f);
                l.halo.SetPositionAndRotation(p, cam.transform.rotation);
                l.halo.localScale = Vector3.one * haloSize;
                var c = haloColor;
                c.a = haloAlpha * k;
                l.haloRenderer.GetPropertyBlock(block);
                block.SetColor(BaseColorId, c);
                l.haloRenderer.SetPropertyBlock(block);
            }
        }
    }
}
