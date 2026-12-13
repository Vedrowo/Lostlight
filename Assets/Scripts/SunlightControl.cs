using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Day and night (Documentation/DAY_NIGHT_PLAN.md, D41).
// The sun turns around the sky with the time of day; everything else follows the sun's elevation (degrees above
// the horizon) through a small set of "looks" (Day, Golden, Sunset, Blue hour, Night) that are blended:
// sun and moon light, ambient light (a sky, horizon and ground colour), fog, and the procedural sky's
// exposure and colours. Tune the looks in the Inspector; in Play mode changes show at once.
// Public members used elsewhere: timeOfDay, autoCycle, hoursPerSecond, SetTimeOfDay, ShiftTime, sun, moon,
// nightDarkness (D40).
[DisallowMultipleComponent]
public class SunlightControl : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Directional light used as the sun. If null the first directional Light found will be used.")]
    public Light sun;

    [Tooltip("Directional light used as the moon. If null a second directional light in the scene will be used.")]
    public Light moon;

    [Header("Time")]
    [Tooltip("Time of day in hours (0 - 24). 0 = midnight, 12 = noon.")]
    [Range(0f, 24f)]
    public float timeOfDay = 12f;

    [Tooltip("If true the system will advance time automatically.")]
    public bool autoCycle = false;
    [Tooltip("How many in-game hours pass per real second while autoCycle is enabled.")]
    public float hoursPerSecond = 0.1f;

    [Header("Slower evening (D41, PROPOSED values)")]
    [Tooltip("Between these hours time runs at eveningSpeed, so the sunset and the blue hour can be seen. Time jumps (SetTimeOfDay) are not slowed.")]
    public float eveningStartHour = 17f;
    public float eveningEndHour = 20f;
    [Range(0.1f, 1f)] public float eveningSpeed = 0.5f;

    [Header("Looks by sun elevation (D41, PROPOSED values)")]
    [Tooltip("From the highest sun elevation to the lowest. Between two looks every value is blended.")]
    public SkyLook[] looks = DefaultLooks();

    [System.Serializable]
    public struct SkyLook
    {
        public string name;
        [Tooltip("Sun elevation (degrees above the horizon) at which this look applies exactly.")]
        public float sunElevation;
        public Color sunColor;
        public float sunIntensity;
        public Color moonColor;
        public float moonIntensity;
        [Tooltip("Ambient light from above, from the horizon and from below.")]
        public Color ambientSky, ambientEquator, ambientGround;
        public Color fogColor;
        public float fogDensity;
        [Tooltip("Procedural sky: exposure, sky tint and the colour below the horizon.")]
        public float skyExposure;
        public Color skyTint;
        public Color skyGround;
    }

    [Header("Moon")]
    public float moonYawOffset = 10f;
    [Tooltip("While it is up, the moon (light and disk) is never lower than this (degrees); it still reaches 90 at midnight. " +
             "Keeps the evening from getting darker than midnight with long shadows from a low moon (owner, 2026-12-10). 0: the real path.")]
    [Range(0f, 80f)] public float moonMinLightElevation = 40f;

    [Header("Fog (global)")]
    public bool enableFog = true;

    [Header("Night darkness (D40, PROPOSED value)")]
    [Tooltip("How much darker the night is than the Night look: scales the moonlight and the ambient light. 0 = the look as set, 1 = black. " +
             "Ramps in from dusk (18:00) to about 21:00.")]
    [Range(0f, 1f)]
    public float nightDarkness = 0.5f;

    [Header("Sun and moon handover (L2, PROPOSED values)")]
    [Tooltip("Sun elevation (degrees) below which the sun light fades out, on top of the looks.")]
    public float sunFadeStartElevation = 6f;
    [Tooltip("Sun elevation at which the sun light is off (and disabled). The moon becomes the main light below it.")]
    public float sunOffElevation = -1f;
    [Tooltip("Unused since L4 (the night sky draws its own moon; the sky's sun disk is hidden whenever the moon is the main light).")]
    public float moonDiskMinElevation = 15f;

    [Header("Night sky: stars and moon (L4, D41, PROPOSED values)")]
    public bool nightSkyEnabled = true;
    [Tooltip("Stars and moon fade in between these sun elevations (degrees).")]
    public float nightSkyStartElevation = -6f;
    public float nightSkyFullElevation = -22f;
    [Range(0f, 0.2f)] public float starAmount = 0.03f;
    [Range(0.05f, 0.5f)] public float starSize = 0.28f;
    public float starBrightness = 1.5f;
    [Tooltip("Moon radius in degrees (the real moon is 0.25; bigger reads better in a game).")]
    public float moonSize = 1.3f;
    public float moonBrightness = 2f;
    public Color moonDiskColor = new Color(0.92f, 0.94f, 1f);

    [Header("Dusk sky matches the world (owner, 2026-12-12; PROPOSED values)")]
    [Tooltip("At dusk the forest and mountains fade into the dark fog while the procedural sky stayed bright blue. " +
             "On: a fog-coloured haze is laid over the sky (thickest at the horizon) and the sky follows nightDarkness like the ambient light. " +
             "Off: the sky as before.")]
    public bool skyMatchesWorld = true;
    [Tooltip("The sky keeps the real sun as its light source after sunset, so it does not jump when the moon takes over (18:00). " +
             "The moon still becomes the main light for shadows and fog. Off: the moon becomes the sky's source too (the old way).")]
    public bool skyKeepsSun = true;
    [Tooltip("The haze fades in between these sun elevations (degrees; 4 is about 17:45, -6 about 18:25) and stays at night.")]
    public float skyHazeStartElevation = 4f;
    public float skyHazeFullElevation = -6f;
    [Tooltip("Haze opacity at the horizon and overhead, once it is fully in.")]
    [Range(0f, 1f)] public float skyHazeHorizon = 0.9f;
    [Range(0f, 1f)] public float skyHazeZenith = 0.5f;
    [Tooltip("How fast the haze thins with height: lower keeps it thick higher up.")]
    [Range(0.1f, 3f)] public float skyHazeFalloff = 0.6f;
    [Tooltip("Haze colour = the fog colour times this. Raise it if the sky is now darker than the far mountains.")]
    [Range(0f, 2f)] public float skyHazeBrightness = 1f;
    [Tooltip("Greys the fog, ambient light and sky tint during the transition (0 = off, 1 = fully grey). " +
             "Rises from duskGreyStartElevation to its peak and is gone again at duskGreyEndElevation, so day and night stay as tuned.")]
    [Range(0f, 1f)] public float duskGrey = 0.3f;
    public float duskGreyStartElevation = 10f;
    public float duskGreyPeakElevation = -10f;
    public float duskGreyEndElevation = -28f;

    [Header("Volumetric fog: lower top, and night (owner, 2026-12-13; PROPOSED values)")]
    [Tooltip("Height (m) where the Global Volume's volumetric fog thins to nothing, day and night (the profile's is 200). " +
             "Lower settles the mist in the valleys, so the mountain tops stand darker above it. 0 keeps the profile's.")]
    [UnityEngine.Serialization.FormerlySerializedAs("nightFogMaxHeight")]
    public float fogMaxHeight = 100f;
    [Tooltip("The fog is lit only by the main light, the moon at night, so far mist glowed white in front of the mountains. " +
             "On: a runtime volume (never saved), faded in between the elevations below, shortens how far the fog reaches, " +
             "so the forest keeps its mist and the far mountains lose the glow. Off: the profile's fog at night.")]
    public bool driveNightFog = true;
    [Tooltip("Metres the fog reaches at night (the profile's is 512). 0 keeps the profile's.")]
    public float nightFogDistance = 150f;
    [Tooltip("The fog tint at night; the profile's own is 1.3 white. Lower is darker.")]
    [ColorUsage(false, true)] public Color nightFogColor = new Color(1.3041189f, 1.3041189f, 1.3041189f);
    [Tooltip("Sun elevations (degrees) over which the night fog fades in: -1 is when the moon takes over (about 18:05), -10 about 18:40.")]
    public float nightFogStartElevation = -1f;
    public float nightFogFullElevation = -10f;

    [Header("Cloud lighting by day and night (L5, PROPOSED values)")]
    [Tooltip("Overrides the Volumetric Clouds light dimmers of the global volume through a runtime volume (never saved). " +
             "Day values apply above the night sky start elevation, night values below the full elevation, blended between.")]
    public bool driveCloudLighting = true;
    [Range(0f, 2f)] public float cloudDayAmbientDimmer = 2f;
    [Range(0f, 2f)] public float cloudDaySunDimmer = 2f;
    [Range(0f, 2f)] public float cloudNightAmbientDimmer = 0.5f;
    [Tooltip("At night the main light is the moon.")]
    [Range(0f, 2f)] public float cloudNightMoonDimmer = 1f;

    [Header("Debug")]
    [Tooltip("Print the time and light values to the console once per second.")]
    public bool debugLog = false;
    [Tooltip("Seconds between debug log messages.")]
    public float debugLogInterval = 1f;

    // Unused since L3 (the looks replace them); kept so the scene's saved values are not lost.
    [HideInInspector] public Gradient sunColorOverDay;
    [HideInInspector] public AnimationCurve sunIntensityOverDay;
    [HideInInspector] public Gradient moonColorOverNight;
    [HideInInspector] public AnimationCurve moonIntensityOverNight;
    [HideInInspector] public float moonIntensityMultiplier = 0.5f;
    [HideInInspector] public Gradient fogColorOverDay;
    [HideInInspector] public AnimationCurve fogDensityOverDay;
    [HideInInspector] public float nightFogMultiplier = 2f;
    [HideInInspector] public float nightFogSmoothness = 1f;
    [HideInInspector] public float moonFullElevation = -10f;
    [HideInInspector] public float twilightStartElevation = 8f;
    [HideInInspector] public float twilightEndElevation = -12f;
    [HideInInspector] public float skyboxDayThreshold = 0.2f;
    [HideInInspector] public float skyboxNightThreshold = 0.05f;
    [HideInInspector] public float nightSkyExposure = 0.08f;
    [HideInInspector] public float nightAtmosphericThickness = 0.05f;
    [HideInInspector] public float nightThreshold = 0.25f;

    Coroutine _runningTransition;
    float _debugTimer;
    float _sunDiskMode = -1f;
    SkyLook _current;
    GameObject _nightSky;
    Material _nightSkyMaterial;
    GameObject _cloudVolumeObject;
    VolumeProfile _cloudProfile;
    VolumetricClouds _cloudOverride;
    GameObject _fogVolumeObject;
    Volume _fogHeightVolume, _fogNightVolume;
    VolumetricFogVolumeComponent _fogHeight, _fogNight;

    void Awake()
    {
        // Single pass: find sun (first directional) and moon (second directional).
        if (sun == null || moon == null)
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type != LightType.Directional) continue;
                if (sun == null) { sun = l; continue; }
                if (moon == null) { moon = l; break; }
            }
        }
    }

    void Start()
    {
        if (moon != null) moon.enabled = true;

        // Work on a copy of the skybox material, so playing does not change the material asset.
        if (Application.isPlaying && RenderSettings.skybox != null)
            RenderSettings.skybox = new Material(RenderSettings.skybox);
        if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_SunDisk"))
            _sunDiskMode = RenderSettings.skybox.GetFloat("_SunDisk");

        if (Application.isPlaying) { EnsureNightSky(); EnsureSkyVolume(); }
        ApplyTimeImmediate(timeOfDay);
    }

    void OnDestroy() { DestroyNightSky(); DestroySkyVolume(); }

    // The night sky sphere follows the camera (after the camera has moved this frame).
    void LateUpdate() => PlaceNightSky();

    void Update()
    {
        if (autoCycle)
            ShiftTime(Time.deltaTime * hoursPerSecond * TimeSpeedAt(timeOfDay));

        if (!debugLog) return;
        _debugTimer -= Time.deltaTime;
        if (_debugTimer > 0f) return;
        _debugTimer = debugLogInterval;
        Debug.Log(string.Format("Time: {0:F2}h | SunElevation: {1:F1} | Sun: {2:F3} | Moon: {3:F3} | SkyExp: {4:F3}",
            timeOfDay, SunElevation(timeOfDay / 24f), sun != null ? sun.intensity : 0f, moon != null ? moon.intensity : 0f, _current.skyExposure));
    }

    void OnValidate()
    {
        // Tuning in Play mode: re-apply the current time so the change shows at once.
        if (Application.isPlaying && isActiveAndEnabled) ApplyTimeImmediate(timeOfDay);
    }

    /// <summary>Set absolute time in hours (0..24). Pass smoothDuration > 0 for a smooth transition.</summary>
    public void SetTimeOfDay(float hours, float smoothDuration = 0f)
    {
        hours = NormalizeHours(hours);
        if (_runningTransition != null) StopCoroutine(_runningTransition);
        if (smoothDuration > 0f)
            _runningTransition = StartCoroutine(TransitionTimeCoroutine(timeOfDay, hours, smoothDuration));
        else
            ApplyTimeImmediate(hours);
    }

    /// <summary>Add delta hours to the current time.</summary>
    public void ShiftTime(float deltaHours, float smoothDuration = 0f)
    {
        SetTimeOfDay(timeOfDay + deltaHours, smoothDuration);
    }

    static float NormalizeHours(float h)
    {
        h %= 24f;
        if (h < 0f) h += 24f;
        return h;
    }

    // The slower evening (D41): eveningSpeed between eveningStartHour and eveningEndHour, with half-hour ramps.
    public float TimeSpeedAt(float hours)
    {
        const float ramp = 0.5f;
        float inEvening = Mathf.Min(Mathf.InverseLerp(eveningStartHour - ramp, eveningStartHour, hours),
                                    Mathf.InverseLerp(eveningEndHour, eveningEndHour - ramp, hours));
        return Mathf.Lerp(1f, eveningSpeed, Mathf.SmoothStep(0f, 1f, inEvening));
    }

    IEnumerator TransitionTimeCoroutine(float fromHours, float toHours, float duration)
    {
        float elapsed = 0f;
        // Shortest delta via angle wrap
        float delta = Mathf.DeltaAngle(fromHours / 24f * 360f, toHours / 24f * 360f) / 360f * 24f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            ApplyTimeImmediate(NormalizeHours(fromHours + delta * t));
            yield return null;
        }
        ApplyTimeImmediate(toHours);
        _runningTransition = null;
    }

    // The moon's pitch: opposite the sun (n * 360 + 90), but while it is up its elevation is lifted from
    // moonMinLightElevation at the horizon to 90 at midnight, so midnight is unchanged.
    float MoonPitch(float n)
    {
        float p = Mathf.Repeat(n * 360f + 90f, 360f);   // 0..90 rising (evening), 90..180 setting (morning)
        if (moonMinLightElevation <= 0f || p >= 180f) return p;
        float elevation = p <= 90f ? p : 180f - p;
        float lifted = Mathf.Lerp(moonMinLightElevation, 90f, elevation / 90f);
        return p <= 90f ? lifted : 180f - lifted;
    }

    // The sun's elevation in degrees above the horizon (its pitch is n * 360 - 90).
    public static float SunElevation(float n) => Mathf.Asin(Mathf.Sin((n * 360f - 90f) * Mathf.Deg2Rad)) * Mathf.Rad2Deg;

    float SunFade(float elevation) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(sunOffElevation, sunFadeStartElevation, elevation));

    // D40: 1 by day, down to 1 - nightDarkness from about 21:00 until dawn.
    float NightLightScale(float n)
    {
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(NightProgress(n) * 2f));
        return 1f - nightDarkness * t;
    }

    // 0 by day, rising from 18:00 to 1 at midnight, falling to 0 at 06:00.
    static float NightProgress(float n)
    {
        if (n >= 0.75f) return Mathf.InverseLerp(0.75f, 1f, n);
        if (n <= 0.25f) return Mathf.InverseLerp(0.25f, 0f, n);
        return 0f;
    }

    void ApplyTimeImmediate(float hours)
    {
        timeOfDay = NormalizeHours(hours);
        float n = timeOfDay / 24f;
        float elevation = SunElevation(n);
        _current = EvaluateLooks(elevation);
        ApplyDuskGrey(ref _current, elevation);
        float night = NightLightScale(n);

        // --- Sun ---
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(n * 360f - 90f, 45f, 0f);
            sun.color = _current.sunColor;
            sun.intensity = _current.sunIntensity * SunFade(elevation);
            sun.enabled = elevation > sunOffElevation;   // no light from under the ground
        }

        // --- Moon (opposite the sun) ---
        if (moon != null)
        {
            moon.transform.rotation = Quaternion.Euler(MoonPitch(n), 45f + moonYawOffset, 0f);
            moon.color = _current.moonColor;
            moon.intensity = _current.moonIntensity * night;
        }

        // --- Ambient: sky, horizon and ground colours (no sky snapshot needed) ---
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = _current.ambientSky * night;
        RenderSettings.ambientEquatorColor = _current.ambientEquator * night;
        RenderSettings.ambientGroundColor = _current.ambientGround * night;

        // --- Fog ---
        if (enableFog)
        {
            RenderSettings.fogColor = _current.fogColor;
            RenderSettings.fogDensity = _current.fogDensity;
        }

        // --- Sky ---
        var sky = RenderSettings.skybox;
        if (sky != null)
        {
            // With skyMatchesWorld the sky darkens with the ambient light (nightDarkness, D40) instead of staying brighter.
            float exposure = _current.skyExposure * (skyMatchesWorld ? night : 1f);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", exposure);
            if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", _current.skyTint);
            if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", _current.skyGround);
        }

        // --- Main light: the moon takes over only once the sun light is off ---
        bool wantSun = sun == null || elevation > sunOffElevation;
        if (sky != null && sky.HasProperty("_SunDisk"))
        {
            // The sky draws its sun disk at the main light; for a moon low on the horizon it looked like a yellow sun.
            if (_sunDiskMode < 0f) _sunDiskMode = sky.GetFloat("_SunDisk");
            bool showDisk = wantSun;   // the night sky draws the moon (L4)
            float disk = showDisk ? _sunDiskMode : 0f;
            if (sky.GetFloat("_SunDisk") != disk) sky.SetFloat("_SunDisk", disk);
        }
        UpdateNightSky(elevation);
        UpdateSkyVolume(elevation);

        // skyKeepsSun: the sky source stays the real (switched-off) sun, so the procedural sky keeps darkening with it;
        // URP then takes the brightest enabled directional light, the moon, as the main light by itself.
        Light skySource = wantSun || (skyKeepsSun && sun != null) ? sun : moon;
        if (RenderSettings.sun != skySource) RenderSettings.sun = skySource;
    }

    // ---------- Cloud lighting (L5) ----------
    // The global volume's clouds take sun and ambient light at dimmer 2 (the owner's look by day), which made them
    // glow under the moon and the raised night ambient. A runtime global volume with a high priority overrides only
    // the two dimmers, so the profile asset is never changed. Public so the render tool can use it in Edit mode.
    public void EnsureSkyVolume()
    {
        EnsureFogVolumes();
        if (!driveCloudLighting || _cloudVolumeObject != null) return;
        _cloudProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _cloudProfile.hideFlags = HideFlags.HideAndDontSave;
        _cloudOverride = _cloudProfile.Add<VolumetricClouds>();
        _cloudOverride.ambientLightProbeDimmer.overrideState = true;
        _cloudOverride.sunLightDimmer.overrideState = true;
        _cloudVolumeObject = new GameObject("SkyVolume (runtime)") { hideFlags = HideFlags.HideAndDontSave };
        var volume = _cloudVolumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;
        volume.sharedProfile = _cloudProfile;
        UpdateSkyVolume(SunElevation(timeOfDay / 24f));
    }

    public void DestroySkyVolume()
    {
        if (_cloudVolumeObject != null) { if (Application.isPlaying) Destroy(_cloudVolumeObject); else DestroyImmediate(_cloudVolumeObject); }
        if (_cloudProfile != null) { if (Application.isPlaying) Destroy(_cloudProfile); else DestroyImmediate(_cloudProfile); }
        _cloudVolumeObject = null;
        _cloudProfile = null;
        _cloudOverride = null;
        DestroyFogProfile(_fogHeightVolume);
        DestroyFogProfile(_fogNightVolume);
        if (_fogVolumeObject != null) { if (Application.isPlaying) Destroy(_fogVolumeObject); else DestroyImmediate(_fogVolumeObject); }
        _fogVolumeObject = null;
        _fogHeightVolume = _fogNightVolume = null;
        _fogHeight = _fogNight = null;
    }

    // Fog (2026-12-13): two global volumes on one hidden object. The height volume (weight 1) lowers the fog's top all
    // day; the night volume's weight does the day-night blending, so at weight 0 the fog is the profile's own.
    void EnsureFogVolumes()
    {
        if (_fogVolumeObject != null) return;
        _fogVolumeObject = new GameObject("FogVolumes (runtime)") { hideFlags = HideFlags.HideAndDontSave };
        _fogHeightVolume = AddFogVolume(101f, out _fogHeight);
        _fogNightVolume = AddFogVolume(102f, out _fogNight);
        UpdateFog(SunElevation(timeOfDay / 24f));
    }

    Volume AddFogVolume(float priority, out VolumetricFogVolumeComponent fog)
    {
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.hideFlags = HideFlags.HideAndDontSave;
        fog = profile.Add<VolumetricFogVolumeComponent>();
        var volume = _fogVolumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = priority;
        volume.sharedProfile = profile;
        return volume;
    }

    static void DestroyFogProfile(Volume volume)
    {
        if (volume == null || volume.sharedProfile == null) return;
        var profile = volume.sharedProfile;
        foreach (var c in profile.components) if (c != null) { if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); }
        if (Application.isPlaying) Destroy(profile); else DestroyImmediate(profile);
    }

    void UpdateFog(float elevation)
    {
        if (_fogVolumeObject == null) return;
        _fogHeight.maximumHeight.overrideState = true;
        _fogHeight.maximumHeight.value = fogMaxHeight;
        _fogHeightVolume.weight = fogMaxHeight > 0f ? 1f : 0f;

        _fogNight.tint.overrideState = true;
        _fogNight.tint.value = nightFogColor;
        _fogNight.distance.overrideState = nightFogDistance > 0f;
        _fogNight.distance.value = nightFogDistance;
        _fogNightVolume.weight = driveNightFog
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nightFogStartElevation, nightFogFullElevation, elevation)) : 0f;
    }

    // Same fade as the stars: day values until the night sky starts, night values once it is fully there.
    void UpdateSkyVolume(float elevation)
    {
        UpdateFog(elevation);
        if (_cloudOverride == null) return;
        float night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nightSkyStartElevation, nightSkyFullElevation, elevation));
        _cloudOverride.ambientLightProbeDimmer.value = Mathf.Lerp(cloudDayAmbientDimmer, cloudNightAmbientDimmer, night);
        _cloudOverride.sunLightDimmer.value = Mathf.Lerp(cloudDaySunDimmer, cloudNightMoonDimmer, night);
    }

    // ---------- Night sky (L4) ----------
    // A large sphere around the camera with the Lostlight/NightSky shader (Assets/Resources): stars and a moon disk,
    // added on top of the procedural sky after the opaque world, so terrain and trees hide it. Made at runtime and
    // never saved in the scene. Public so the render tool can show it in Edit mode.
    public void EnsureNightSky()
    {
        if (!(nightSkyEnabled || skyMatchesWorld) || _nightSky != null) return;
        var shader = Resources.Load<Shader>("LostlightNightSky");
        if (shader == null) { Debug.LogWarning("[SunlightControl] Night sky shader not found (Assets/Resources/LostlightNightSky.shader)."); return; }
        _nightSkyMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        _nightSky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _nightSky.name = "NightSky (runtime)";
        _nightSky.hideFlags = HideFlags.HideAndDontSave;
        var col = _nightSky.GetComponent<Collider>();
        if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
        var r = _nightSky.GetComponent<MeshRenderer>();
        r.sharedMaterial = _nightSkyMaterial;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        PlaceNightSky();
        UpdateNightSky(SunElevation(timeOfDay / 24f));
    }

    public void DestroyNightSky()
    {
        if (_nightSky != null) { if (Application.isPlaying) Destroy(_nightSky); else DestroyImmediate(_nightSky); }
        if (_nightSkyMaterial != null) { if (Application.isPlaying) Destroy(_nightSkyMaterial); else DestroyImmediate(_nightSkyMaterial); }
        _nightSky = null;
        _nightSkyMaterial = null;
    }

    public void PlaceNightSky()
    {
        if (_nightSky == null) return;
        var cam = Camera.main;
        if (cam == null) return;
        _nightSky.transform.position = cam.transform.position;
        _nightSky.transform.localScale = Vector3.one * (cam.farClipPlane * 1.8f);   // the primitive has radius 0.5: 0.9 x far
    }

    void UpdateNightSky(float elevation)
    {
        if (_nightSkyMaterial == null) return;
        float visibility = nightSkyEnabled ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nightSkyStartElevation, nightSkyFullElevation, elevation)) : 0f;
        float haze = skyMatchesWorld ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(skyHazeStartElevation, skyHazeFullElevation, elevation)) : 0f;
        _nightSky.SetActive(visibility > 0.001f || haze > 0.001f);
        _nightSkyMaterial.SetFloat("_Visibility", visibility);
        Color hazeColor = _current.fogColor * skyHazeBrightness;
        hazeColor.a = 1f;
        _nightSkyMaterial.SetColor("_HazeColor", hazeColor);
        _nightSkyMaterial.SetFloat("_HazeHorizon", skyHazeHorizon * haze);
        _nightSkyMaterial.SetFloat("_HazeZenith", skyHazeZenith * haze);
        _nightSkyMaterial.SetFloat("_HazeFalloff", skyHazeFalloff);
        _nightSkyMaterial.SetFloat("_StarAmount", starAmount);
        _nightSkyMaterial.SetFloat("_StarSize", starSize);
        _nightSkyMaterial.SetFloat("_StarBrightness", starBrightness);
        _nightSkyMaterial.SetFloat("_MoonSize", moonSize);
        _nightSkyMaterial.SetFloat("_MoonBrightness", moonBrightness);
        _nightSkyMaterial.SetColor("_MoonColor", moonDiskColor);
        if (moon != null) _nightSkyMaterial.SetVector("_MoonDir", -moon.transform.forward);
    }

    // ---------- Dusk grey (owner, 2026-12-12) ----------
    // Pulls the fog, ambient and sky tint part way to their own grey during the transition only: a rise from
    // duskGreyStartElevation to the peak, a fall to nothing at duskGreyEndElevation.
    float DuskGreyWeight(float elevation)
    {
        float up = Mathf.InverseLerp(duskGreyStartElevation, duskGreyPeakElevation, elevation);
        float down = Mathf.InverseLerp(duskGreyEndElevation, duskGreyPeakElevation, elevation);
        return duskGrey * Mathf.SmoothStep(0f, 1f, Mathf.Min(up, down));
    }

    void ApplyDuskGrey(ref SkyLook look, float elevation)
    {
        float g = DuskGreyWeight(elevation);
        if (g <= 0f) return;
        look.fogColor = Greyed(look.fogColor, g);
        look.ambientSky = Greyed(look.ambientSky, g);
        look.ambientEquator = Greyed(look.ambientEquator, g);
        look.ambientGround = Greyed(look.ambientGround, g);
        look.skyTint = Greyed(look.skyTint, g);
    }

    static Color Greyed(Color c, float t)
    {
        float l = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
        return Color.Lerp(c, new Color(l, l, l, c.a), t);
    }

    // Right-click the component header: puts the looks back to the values in the code (after the code's values change,
    // an open scene keeps its own copy).
    [ContextMenu("Reset Looks To Defaults")]
    void ResetLooks()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Reset Looks To Defaults");
#endif
        looks = DefaultLooks();
        if (Application.isPlaying) ApplyTimeImmediate(timeOfDay);
    }

    // Blends the two looks around this elevation (looks are ordered from the highest elevation to the lowest).
    SkyLook EvaluateLooks(float elevation)
    {
        if (looks == null || looks.Length == 0) looks = DefaultLooks();
        if (elevation >= looks[0].sunElevation) return looks[0];
        for (int i = 0; i < looks.Length - 1; i++)
        {
            SkyLook a = looks[i], b = looks[i + 1];
            if (elevation >= b.sunElevation)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.sunElevation, b.sunElevation, elevation));
                return Blend(a, b, t);
            }
        }
        return looks[looks.Length - 1];
    }

    static SkyLook Blend(SkyLook a, SkyLook b, float t) => new SkyLook
    {
        name = t < 0.5f ? a.name : b.name,
        sunElevation = Mathf.Lerp(a.sunElevation, b.sunElevation, t),
        sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
        sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
        moonColor = Color.Lerp(a.moonColor, b.moonColor, t),
        moonIntensity = Mathf.Lerp(a.moonIntensity, b.moonIntensity, t),
        ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
        ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
        ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
        fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
        fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
        skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t),
        skyTint = Color.Lerp(a.skyTint, b.skyTint, t),
        skyGround = Color.Lerp(a.skyGround, b.skyGround, t),
    };

    // Starting values (PROPOSED). Day matches the look before L3 (measured on 2026-11-28: the ambient light the
    // sky gave at 13:00, fog and sun as the old curves had them); the others are first guesses to tune.
    // Sun elevation by clock: 13:00 75, 16:00 30, 17:00 15, 18:00 0, 19:00 -15, 20:00 -30 degrees.
    public static SkyLook[] DefaultLooks() => new[]
    {
        // Sky tint (2026-11-29): the procedural sky scatters a colour more the higher its tint is above 0.5. A strong blue
        // with green above 0.5 left a yellow-green band along the horizon (the long path there loses the blue first), so the
        // tints stay near grey with only a little more blue; renders ml/runs/lighting/tint_probe (set B).
        new SkyLook { name = "Day", sunElevation = 30f,
            sunColor = new Color(1f, 0.95f, 0.88f), sunIntensity = 0.95f,
            moonColor = new Color(0.6f, 0.68f, 0.88f), moonIntensity = 0f,
            ambientSky = new Color(0.30f, 0.45f, 0.75f), ambientEquator = new Color(0.31f, 0.43f, 0.60f), ambientGround = new Color(0.19f, 0.19f, 0.41f),
            fogColor = new Color(0.50f, 0.56f, 0.66f), fogDensity = 0.002f,   // was (0.60, 0.60, 0.65), 0.0045: far mountains white (owner, 2026-11-29)
            skyExposure = 1f, skyTint = new Color(0.5f, 0.55f, 0.75f), skyGround = new Color(0.185f, 0.166f, 0.535f) },   // tint was (0.45, 0.65, 1): green horizon
        new SkyLook { name = "Golden", sunElevation = 12f,
            sunColor = new Color(1f, 0.78f, 0.55f), sunIntensity = 0.75f,
            moonColor = new Color(0.6f, 0.68f, 0.88f), moonIntensity = 0f,
            ambientSky = new Color(0.27f, 0.35f, 0.55f), ambientEquator = new Color(0.38f, 0.36f, 0.42f), ambientGround = new Color(0.16f, 0.14f, 0.25f),
            fogColor = new Color(0.55f, 0.50f, 0.50f), fogDensity = 0.003f,   // was (0.62, 0.55, 0.52), 0.006
            skyExposure = 1f, skyTint = new Color(0.55f, 0.55f, 0.75f), skyGround = new Color(0.25f, 0.18f, 0.35f) },   // tint was (0.5, 0.6, 0.95)
        new SkyLook { name = "Sunset", sunElevation = 0f,
            sunColor = new Color(1f, 0.55f, 0.30f), sunIntensity = 0.4f,
            moonColor = new Color(0.6f, 0.68f, 0.88f), moonIntensity = 0f,
            ambientSky = new Color(0.20f, 0.21f, 0.36f), ambientEquator = new Color(0.27f, 0.23f, 0.27f), ambientGround = new Color(0.10f, 0.08f, 0.13f),   // equator was (0.34, 0.25, 0.27)
            fogColor = new Color(0.27f, 0.25f, 0.31f), fogDensity = 0.005f,   // was (0.42, 0.36, 0.42): mountains pink and brighter than the sky at 18:00 (owner, 2026-12-13); density was 0.008
            skyExposure = 0.7f, skyTint = new Color(0.8f, 0.42f, 0.6f), skyGround = new Color(0.20f, 0.13f, 0.25f) },
        new SkyLook { name = "Blue hour", sunElevation = -14f,
            sunColor = new Color(1f, 0.55f, 0.30f), sunIntensity = 0f,
            moonColor = new Color(0.6f, 0.68f, 0.88f), moonIntensity = 0.2f,
            // Owner's play-test 2026-11-28: a tad less blue as night falls (was ambient sky (0.20, 0.24, 0.38), horizon
            // (0.16, 0.18, 0.28), fog (0.12, 0.15, 0.26), sky tint (0.4, 0.35, 0.95), sky ground (0.06, 0.07, 0.16)).
            ambientSky = new Color(0.21f, 0.24f, 0.33f), ambientEquator = new Color(0.17f, 0.18f, 0.25f), ambientGround = new Color(0.07f, 0.075f, 0.10f),
            fogColor = new Color(0.13f, 0.15f, 0.22f), fogDensity = 0.009f,   // was 0.010
            skyExposure = 0.3f, skyTint = new Color(0.45f, 0.42f, 0.65f), skyGround = new Color(0.07f, 0.075f, 0.13f) },
        // Night: owner's play-test 2026-11-28: a little less blue and very slightly more light than the first values
        // (moon 0.3, ambient sky (0.08, 0.11, 0.22), fog (0.05, 0.07, 0.14), sky tint (0.25, 0.35, 0.9));
        // then a slightly darker night sky (exposure 0.06, was 0.08); then, too dark in the forest to see the way:
        // ambient about four times as bright (was sky (0.10, 0.12, 0.19), horizon (0.08, 0.09, 0.14), ground
        // (0.035, 0.035, 0.055)) and moon 0.45 (was 0.33); Blue hour raised to stay brighter than the night.
        // Then (owner, 2026-11-28: the dark is right, but in the moonlight it is too bright) moon 0.3 (was 0.45).
        new SkyLook { name = "Night", sunElevation = -28f,
            sunColor = new Color(1f, 0.55f, 0.30f), sunIntensity = 0f,
            moonColor = new Color(0.68f, 0.72f, 0.86f), moonIntensity = 0.3f,
            ambientSky = new Color(0.22f, 0.24f, 0.32f), ambientEquator = new Color(0.17f, 0.18f, 0.24f), ambientGround = new Color(0.08f, 0.08f, 0.10f),
            fogColor = new Color(0.06f, 0.07f, 0.11f), fogDensity = 0.016f,   // was 0.012: more fog at night (owner, 2026-11-29)
            skyExposure = 0.06f, skyTint = new Color(0.32f, 0.36f, 0.60f), skyGround = new Color(0.035f, 0.038f, 0.06f) },   // sky tint was (0.30, 0.36, 0.70)
    };
}
