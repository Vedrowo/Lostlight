using UnityEngine;
using UnityEngine.Rendering;

// Low ground mist around the player (2026-12-10, owner's request; PROPOSED values, presentation only, not play-tested).
// Put this on the same GameObject as HorrorAtmosphere (or any scene object). In Play mode it makes a hidden,
// never-saved particle system of wide, flat, soft mist sheets that follows the camera along the ground. The sheets use
// Assets/Resources/LostlightGroundMist.shader: lit faintly by the ambient light and the moon, and brightly by the
// flashlight (and any other light, through its cookie), so the beam cuts through the mist. They fade where they meet
// the ground or a trunk (soft particles) and near the camera, and fade into Unity's distance fog.
//
// The distance fog itself is left alone: SunlightControl's looks drive it (owner-tuned, D44), and the volumetric fog
// that makes the god rays stays as the owner set it. The mist is low (about 2 to 3 m) and thin, so a standing figure
// stays readable; the bots do not render, so it cannot change what they see (BotSight, StalkerPerception).
// The particle system has a fixed seed and its own random generator; nothing here uses UnityEngine.Random,
// so recorded Stalker traces stay identical. To remove the mist, disable this component.
[DisallowMultipleComponent]
public class GroundMist : MonoBehaviour
{
    [Header("Placement")]
    [Tooltip("Side of the square area around the camera where mist sheets appear (metres).")]
    public float areaSize = 70f;
    [Tooltip("Sheets start within this height band around the ground below the camera (metres).")]
    public float bandThickness = 1.2f;
    [Tooltip("Centre of the band above the ground below the camera (metres).")]
    public float heightAboveGround = 0.5f;
    [Tooltip("Ground used to place the mist. Empty: the WhatIsGround layer.")]
    public LayerMask groundLayers;

    [Header("Sheets")]
    [Range(16, 400)] public int maxSheets = 150;
    [Tooltip("Width of a sheet (metres), random between the two values.")]
    public Vector2 sheetWidth = new Vector2(8f, 15f);
    [Tooltip("Height of a sheet (metres).")]
    public Vector2 sheetHeight = new Vector2(1.8f, 3.2f);
    [Tooltip("Seconds a sheet lives (it fades in and out).")]
    public Vector2 lifetime = new Vector2(16f, 26f);
    [Tooltip("Slow drift (metres per second, world space).")]
    public Vector3 wind = new Vector3(0.25f, 0f, 0.1f);

    [Header("Look")]
    public Color color = new Color(0.62f, 0.68f, 0.72f);
    [Tooltip("Opacity of one sheet at night. Sheets overlap, so small values add up.")]
    [Range(0f, 0.5f)] public float opacity = 0.14f;
    [Tooltip("Opacity by day, as a fraction of the night value (day and night follow HorrorAtmosphere's elevations if it is present).")]
    [Range(0f, 1f)] public float dayOpacity = 0.3f;
    [Tooltip("How much the ambient light lights the mist.")]
    [Range(0f, 3f)] public float ambientGain = 1f;
    [Tooltip("How much the moon (or the sun) lights the mist.")]
    [Range(0f, 3f)] public float mainLightGain = 0.5f;
    [Tooltip("How much the flashlight and other lights light the mist. Their intensities are large, so keep this small.")]
    [Range(0f, 0.2f)] public float beamGain = 0.015f;
    [Tooltip("Upper limit of the flashlight's light on the mist, so the beam does not turn into a white wall.")]
    [Range(0f, 4f)] public float beamMax = 1.2f;
    [Tooltip("Metres over which a sheet fades where it meets a surface.")]
    public float softDistance = 1.5f;
    [Tooltip("Sheets closer to the camera than these distances fade out (metres).")]
    public float cameraFadeNear = 0.8f;
    public float cameraFadeFar = 4f;

    ParticleSystem system;
    ParticleSystemRenderer psRenderer;
    Material material;
    Texture2D texture;
    Camera cam;
    HorrorAtmosphere atmosphere;
    SunlightControl sunlight;
    float groundY;
    bool haveGround;
    int groundMask;

    void OnEnable()
    {
        if (Application.isPlaying) Create();
    }

    void OnDisable()
    {
        if (system != null) Destroy(system.gameObject);
        if (material != null) Destroy(material);
        if (texture != null) Destroy(texture);
        system = null;
        material = null;
        texture = null;
        haveGround = false;
    }

    void Start()
    {
        atmosphere = FindAnyObjectByType<HorrorAtmosphere>();
        sunlight = FindAnyObjectByType<SunlightControl>();
    }

    void Create()
    {
        if (system != null) return;
        var shader = Resources.Load<Shader>("LostlightGroundMist");
        if (shader == null) { Debug.LogWarning("[GroundMist] Shader not found (Assets/Resources/LostlightGroundMist.shader)."); return; }

        groundMask = groundLayers.value != 0 ? groundLayers.value : LayerMask.GetMask("WhatIsGround");
        if (groundMask == 0) groundMask = Physics.DefaultRaycastLayers;

        texture = MakeTexture(128);
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "GroundMist (runtime)" };
        material.SetTexture("_MainTex", texture);

        var go = new GameObject("GroundMist (runtime)") { hideFlags = HideFlags.HideAndDontSave };
        system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        psRenderer = go.GetComponent<ParticleSystemRenderer>();
        Configure();
        PlaceEmitter(true);
        system.Play();
    }

    void Configure()
    {
        system.useAutoRandomSeed = false;
        system.randomSeed = 7321;   // fixed, and the particle system's own generator: UnityEngine.Random is untouched

        var main = system.main;
        main.loop = true;
        main.duration = 10f;
        main.prewarm = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = maxSheets;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
        main.startSpeed = 0f;
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(sheetWidth.x, sheetWidth.y);
        main.startSizeY = new ParticleSystem.MinMaxCurve(sheetHeight.x, sheetHeight.y);
        main.startSizeZ = 1f;
        main.startRotation = 0f;
        main.startColor = Color.white;
        main.gravityModifier = 0f;

        var emission = system.emission;
        emission.enabled = true;
        emission.rateOverTime = maxSheets / Mathf.Max(1f, (lifetime.x + lifetime.y) * 0.5f);

        var shape = system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaSize, bandThickness, areaSize);

        var velocity = system.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = wind.x;
        velocity.y = wind.y;
        velocity.z = wind.z;

        var fade = system.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        psRenderer.alignment = ParticleSystemRenderSpace.View;
        psRenderer.sortMode = ParticleSystemSortMode.Distance;
        psRenderer.flip = new Vector3(0.5f, 0f, 0f);   // half the sheets mirrored, for variety
        psRenderer.minParticleSize = 0f;
        psRenderer.maxParticleSize = 5f;               // sheets are wide: do not cap them at half the screen
        psRenderer.shadowCastingMode = ShadowCastingMode.Off;
        psRenderer.receiveShadows = false;
        psRenderer.lightProbeUsage = LightProbeUsage.Off;
        psRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        psRenderer.sharedMaterial = material;
    }

    void LateUpdate()
    {
        if (system == null) return;
        PlaceEmitter(false);

        float night = atmosphere != null ? atmosphere.Night : NightFromSun();
        material.SetColor("_Color", new Color(color.r, color.g, color.b, opacity * Mathf.Lerp(dayOpacity, 1f, night)));
        material.SetFloat("_AmbientGain", ambientGain);
        material.SetFloat("_MainLightGain", mainLightGain);
        material.SetFloat("_BeamGain", beamGain);
        material.SetFloat("_BeamMax", beamMax);
        material.SetFloat("_SoftDistance", softDistance);
        material.SetFloat("_CameraFadeNear", cameraFadeNear);
        material.SetFloat("_CameraFadeFar", Mathf.Max(cameraFadeFar, cameraFadeNear + 0.01f));
    }

    // Keeps the emitter over the ground below the camera. New sheets start there; old ones stay where they are.
    void PlaceEmitter(bool snap)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Vector3 p = cam.transform.position;
        if (Physics.Raycast(p + Vector3.up, Vector3.down, out RaycastHit hit, 80f, groundMask, QueryTriggerInteraction.Ignore))
        {
            groundY = (snap || !haveGround) ? hit.point.y : Mathf.Lerp(groundY, hit.point.y, 1f - Mathf.Exp(-3f * Time.deltaTime));
            haveGround = true;
        }
        else if (!haveGround)
        {
            groundY = p.y - 1.7f;
        }
        system.transform.position = new Vector3(p.x, groundY + heightAboveGround, p.z);
    }

    float NightFromSun()
    {
        if (sunlight == null) return 1f;
        float elevation = SunlightControl.SunElevation(sunlight.timeOfDay / 24f);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, -18f, elevation));
    }

    // A soft, uneven blob, wider than tall in use (the sheets are stretched). Perlin noise, so always the same.
    static Texture2D MakeTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = "GroundMist (generated)",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                // Flatter at the bottom (it lies on the ground), wispy at the top.
                float r = Mathf.Sqrt(u * u + (v < 0f ? v * v * 1.6f : v * v));
                float blob = 1f - Mathf.SmoothStep(0.15f, 1f, r);
                float n = Mathf.PerlinNoise(u * 2.2f + 4.3f, v * 3.1f + 1.7f) * 0.65f
                        + Mathf.PerlinNoise(u * 5.7f + 9.1f, v * 7.9f + 3.3f) * 0.35f;
                float a = blob * Mathf.SmoothStep(0.25f, 0.85f, n);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(true, false);
        return tex;
    }
}
