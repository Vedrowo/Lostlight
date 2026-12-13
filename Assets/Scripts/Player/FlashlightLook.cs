using UnityEngine;

// How the flashlight looks (2026-12-10, PROPOSED values, presentation only).
// Put this on the Flashlight light object, next to the Light. It gives the beam a warm torch colour, a
// procedurally drawn cookie (hot spot, faint reflector rings, smudges, dim spill), soft shadows, a gentle
// filament shimmer, a brownout flicker on a low battery, and a calmer volumetric shaft.
//
// Nothing here changes gameplay: the Stalker's stun and the player bot read only the light's enabled state,
// transform and spotAngle (StalkerPerception.BeamOn, BotSight.BeamRange), and this component changes none of them.
// It never uses UnityEngine.Random, so recorded Stalker traces stay identical.
// To go back to the old look, disable or remove this component.
[DisallowMultipleComponent]
[RequireComponent(typeof(Light))]
[DefaultExecutionOrder(50)]   // after FlashlightController.Start, which sets the beam's intensity
public class FlashlightLook : MonoBehaviour
{
    [Header("Colour")]
    [Tooltip("Colour temperature of the bulb (Kelvin). 6500 is neutral white, about 4000 a warm old torch.")]
    [Range(2500f, 6500f)] public float colorTemperature = 4100f;
    [Tooltip("Extra tint on top of the temperature (white = none).")]
    public Color tint = Color.white;
    [Tooltip("Multiplies the intensity FlashlightController set, to make up for the warmer, less white light.")]
    [Range(0.5f, 2f)] public float brightness = 1.1f;

    [Header("Beam pattern (cookie)")]
    public bool useCookie = true;
    [Tooltip("Size of the bright core, as a fraction of the beam radius.")]
    [Range(0.1f, 0.6f)] public float hotspotSize = 0.3f;
    [Tooltip("Brightness of the outer spill around the core (0..1 of the core).")]
    [Range(0f, 1f)] public float spill = 0.38f;
    [Tooltip("Strength of the faint reflector rings.")]
    [Range(0f, 0.3f)] public float rings = 0.07f;
    [Tooltip("Strength of the bright ring at the edge of the core.")]
    [Range(0f, 0.4f)] public float hotspotRing = 0.14f;
    [Tooltip("Strength of the dusty lens smudges.")]
    [Range(0f, 0.3f)] public float smudges = 0.08f;
    [Tooltip("Small dark spot in the centre, the bulb's shadow on the reflector.")]
    [Range(0f, 0.4f)] public float bulbShadow = 0.1f;
    [Tooltip("With a cookie the pattern shapes the beam, so the Light's own soft edge is mostly turned off " +
             "(inner angle set to this fraction of the spot angle). The full spot angle is unchanged.")]
    [Range(0f, 1f)] public float innerAngleFraction = 0.85f;
    [Range(64, 512)] public int cookieResolution = 256;

    [Header("Shadows")]
    [Tooltip("Trees and props cast soft shadows in the beam (one shadowed spot light).")]
    public bool castShadows = true;
    [Range(0f, 1f)] public float shadowStrength = 0.85f;

    [Header("Volumetric shaft")]
    [Tooltip("Override the VolumetricAdditionalLight on this object. Off: its own values are kept.")]
    public bool overrideVolumetrics = true;
    [Tooltip("How bright the shaft of light in the fog is (was 0.1).")]
    [Range(0f, 1f)] public float volumetricScattering = 0.045f;
    [Tooltip("How much the shaft glows when you look along it (was 0.7). Lower keeps it from turning into a white wall.")]
    [Range(-1f, 1f)] public float volumetricAnisotropy = 0.45f;
    [Tooltip("Hides the shaft close to the lens (was 0.1).")]
    [Range(0f, 1f)] public float volumetricRadius = 0.35f;

    [Header("Life")]
    [Tooltip("Gentle filament shimmer (fraction of the intensity).")]
    [Range(0f, 0.1f)] public float shimmer = 0.025f;
    [Tooltip("Below this battery percent the light browns out: dims, warms and stutters.")]
    [Range(0f, 60f)] public float lowBatteryPercent = 25f;
    [Tooltip("How deep the brownout dips get at an empty battery.")]
    [Range(0f, 0.8f)] public float lowBatteryFlicker = 0.4f;
    [Tooltip("Colour temperature at an empty battery.")]
    [Range(1800f, 6500f)] public float lowBatteryTemperature = 2900f;
    [Tooltip("Seconds the bulb takes to come up when switched on.")]
    [Range(0f, 0.5f)] public float warmUpSeconds = 0.12f;

    Light lightSource;
    FlashlightController controller;
    VolumetricAdditionalLight volumetric;
    Texture2D cookie;
    bool started;
    float baseIntensity;
    float onTime;
    bool wasOn;
    float noiseSeed;

    // Captured so disabling the component restores the old look.
    Color oldColor;
    bool oldUseTemperature;
    float oldInner;
    Texture oldCookie;
    LightShadows oldShadows;
    float oldShadowStrength;
    float oldScattering, oldAnisotropy, oldRadius;

    void Start()
    {
        lightSource = GetComponent<Light>();
        controller = GetComponentInParent<FlashlightController>();
        if (controller == null) controller = FindAnyObjectByType<FlashlightController>();
        volumetric = GetComponent<VolumetricAdditionalLight>();
        baseIntensity = lightSource.intensity;
        // A fixed offset, not Random: Random would change the Stalker's random sequence.
        noiseSeed = 17.31f;

        oldColor = lightSource.color;
        oldUseTemperature = lightSource.useColorTemperature;
        oldInner = lightSource.innerSpotAngle;
        oldCookie = lightSource.cookie;
        oldShadows = lightSource.shadows;
        oldShadowStrength = lightSource.shadowStrength;
        if (volumetric != null)
        {
            oldScattering = volumetric.Scattering;
            oldAnisotropy = volumetric.Anisotropy;
            oldRadius = volumetric.Radius;
        }

        started = true;
        Apply();
    }

    void OnEnable()
    {
        if (started) Apply();
    }

    void OnDisable()
    {
        if (!started || lightSource == null) return;
        lightSource.color = oldColor;
        lightSource.useColorTemperature = oldUseTemperature;
        lightSource.innerSpotAngle = oldInner;
        lightSource.cookie = oldCookie;
        lightSource.shadows = oldShadows;
        lightSource.shadowStrength = oldShadowStrength;
        lightSource.intensity = baseIntensity;
        if (volumetric != null)
        {
            volumetric.Scattering = oldScattering;
            volumetric.Anisotropy = oldAnisotropy;
            volumetric.Radius = oldRadius;
        }
    }

    void OnDestroy()
    {
        if (cookie != null) Destroy(cookie);
    }

    // Inspector edits in Play mode show up at once.
    void OnValidate()
    {
        if (started && isActiveAndEnabled && Application.isPlaying) Apply();
    }

    void Apply()
    {
        if (lightSource == null) return;

        lightSource.useColorTemperature = false;   // the colour below already holds the temperature

        if (useCookie)
        {
            BuildCookieTexture();   // a new texture each time, so URP's cookie atlas picks up Inspector edits
            lightSource.cookie = cookie;
            lightSource.innerSpotAngle = lightSource.spotAngle * innerAngleFraction;
        }
        else
        {
            lightSource.cookie = oldCookie;
            lightSource.innerSpotAngle = oldInner;
        }

        lightSource.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
        lightSource.shadowStrength = shadowStrength;

        if (volumetric != null)
        {
            if (overrideVolumetrics)
            {
                volumetric.Scattering = volumetricScattering;
                volumetric.Anisotropy = volumetricAnisotropy;
                volumetric.Radius = volumetricRadius;
            }
            else
            {
                volumetric.Scattering = oldScattering;
                volumetric.Anisotropy = oldAnisotropy;
                volumetric.Radius = oldRadius;
            }
        }

        UpdateLife(0f);
    }

    void LateUpdate()
    {
        UpdateLife(Time.deltaTime);
    }

    // Intensity and colour from frame to frame: shimmer, warm-up and low-battery brownout. Presentation only.
    void UpdateLife(float dt)
    {
        if (lightSource == null) return;

        bool on = lightSource.enabled;
        if (on && !wasOn) onTime = 0f;
        wasOn = on;
        if (!on) return;
        onTime += dt;

        float t = Time.time;
        float factor = 1f;

        // Filament shimmer: two slow noises, barely visible, so the light never looks perfectly static.
        float n = (Mathf.PerlinNoise(t * 2.3f, noiseSeed) - 0.5f) * 2f
                + (Mathf.PerlinNoise(t * 7.1f, noiseSeed + 5.7f) - 0.5f);
        factor *= 1f + n * shimmer;

        // Warm-up: a quick rise with a tiny overshoot, like a contact settling.
        if (warmUpSeconds > 0f && onTime < warmUpSeconds * 2f)
        {
            float k = Mathf.Clamp01(onTime / warmUpSeconds);
            float rise = k * k * (3f - 2f * k);
            float settle = 1f + 0.08f * Mathf.Sin(Mathf.Clamp01(onTime / (warmUpSeconds * 2f)) * Mathf.PI);
            factor *= Mathf.Lerp(0.15f, 1f, rise) * settle;
        }

        // Low battery: dimmer, warmer, with short brownout dips that grow as the charge runs out.
        float low = 0f;
        if (controller != null && lowBatteryPercent > 0f)
            low = Mathf.Clamp01(1f - controller.BatteryPercent / lowBatteryPercent);
        if (low > 0f)
        {
            float dip = Mathf.PerlinNoise(t * 9f, noiseSeed + 11.3f);
            dip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.85f, dip));   // brief, occasional
            factor *= 1f - low * (0.15f + lowBatteryFlicker * dip);
        }

        float kelvin = Mathf.Lerp(colorTemperature, lowBatteryTemperature, low);
        lightSource.color = Mathf.CorrelatedColorTemperatureToRGB(kelvin) * tint;
        lightSource.intensity = baseIntensity * brightness * factor;
    }

    // ---------- Cookie ----------

    void BuildCookieTexture()
    {
        if (cookie != null) Destroy(cookie);
        cookie = new Texture2D(cookieResolution, cookieResolution, TextureFormat.RGBA32, false, true)
        {
            name = "FlashlightCookie (generated)",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            anisoLevel = 0,
        };
        FillCookie(cookie);
    }

    void FillCookie(Texture2D tex)
    {
        int size = tex.width;
        var pixels = new Color32[size * size];
        float inv = 2f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x * inv - 1f, v = y * inv - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float value = CookieValue(u, v, r);
                // The spill is a touch warmer than the core, as a real reflector's edge is.
                float spillAmount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hotspotSize * 0.8f, hotspotSize * 1.6f, r));
                float g = value * Mathf.Lerp(1f, 0.94f, spillAmount);
                float b = value * Mathf.Lerp(1f, 0.86f, spillAmount);
                pixels[y * size + x] = new Color32(ToByte(value), ToByte(g), ToByte(b), ToByte(value));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
    }

    // Brightness of the beam pattern at (u, v) in -1..1, r = distance from the centre (1 = the cone's edge).
    float CookieValue(float u, float v, float r)
    {
        if (r >= 1f) return 0f;

        // Core and spill.
        float core = Mathf.Exp(-(r / hotspotSize) * (r / hotspotSize));
        float spillFalloff = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.97f, r));
        float value = Mathf.Lerp(spill * spillFalloff, 1f, core);

        // Bright ring where the core meets the spill.
        float ringD = (r - hotspotSize * 1.05f) / (hotspotSize * 0.14f);
        value += hotspotRing * Mathf.Exp(-ringD * ringD) * (0.6f + 0.4f * value);

        // Faint concentric reflector rings, strongest in the spill.
        float ringMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.4f, r));
        value *= 1f + rings * ringMask * Mathf.Sin(r * 46f);

        // Lens smudges: slow 2D noise, a little uneven around the circle.
        float smudge = Mathf.PerlinNoise(u * 2.6f + 3.1f, v * 2.6f + 7.7f) - 0.5f;
        smudge += 0.5f * (Mathf.PerlinNoise(u * 7.3f + 1.3f, v * 7.3f + 4.2f) - 0.5f);
        value *= 1f + smudges * 2f * smudge;

        // The bulb's shadow in the centre.
        float c = r / 0.07f;
        value *= 1f - bulbShadow * Mathf.Exp(-c * c);

        // Soft rim at the cone's edge.
        value *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 1f, r));
        return Mathf.Clamp01(value);
    }

    static byte ToByte(float f) => (byte)Mathf.RoundToInt(Mathf.Clamp01(f) * 255f);
}
