using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Horror atmosphere (2026-12-10, owner's request; PROPOSED values, presentation only, not play-tested).
// Put this on an empty GameObject in the scene (for example "Horror Atmosphere"). In Play mode it adds three hidden,
// never-saved global volumes, the same way SunlightControl adds its sky volume:
//   1. Grade   (priority gradePriority, 10): the profile asset gradeProfile (Assets/Settings/HorrorAtmosphereProfile.asset):
//      desaturated, cold blue-green shadows, slightly crushed blacks, film grain. Its weight is dayStrength by day
//      and 1 at night, following the sun's elevation. The asset is used directly, so editing it in Play mode shows at
//      once (and, as with any asset, the edit is kept).
//   2. Dread   (priority +1): colour drain, chromatic aberration and lens distortion, weighted by Dread (0..1).
//   3. Vignette (priority +2): a soft dark vignette that tightens and pulses like a heartbeat with Dread.
// Dread rises while the Stalker chases (GameState.Chased) or searches, and when the Stalker is close AND in the
// player's view (D34: the player gets no direct sign of Passive mode, so a hidden, stalking Stalker gives none).
// During the capture cutscene the vignette volume steps aside so CaptureSequence's own vignette shows.
//
// Nothing here changes gameplay: it only reads the Stalker's transform and public state, the GameState and the camera,
// runs no gameplay timers (Time.time / deltaTime are used for the look only), and never uses UnityEngine.Random,
// so recorded Stalker traces stay identical. The sight check is a Physics.Linecast, which changes nothing.
// To go back to the old look, disable this component (its volumes are removed).
[DisallowMultipleComponent]
[DefaultExecutionOrder(60)]   // after the Stalker and GameManager have updated this frame
public class HorrorAtmosphere : MonoBehaviour, IEpisodeReset
{
    [Header("Colour grade")]
    [Tooltip("Colour grade and film grain (Assets/Settings/HorrorAtmosphereProfile.asset). Tune it in the Inspector.")]
    public VolumeProfile gradeProfile;
    [Tooltip("Above the scene's Global Volume (0) and the local Fog volumes (1), so the grade wins over both. " +
             "The grade does not touch Post Exposure, so the scene's and the Fog volumes' exposure still apply.")]
    public float gradePriority = 10f;
    [Tooltip("How much of the grade applies by day (night is always 1).")]
    [Range(0f, 1f)] public float dayStrength = 0.4f;
    [Tooltip("Sun elevation (degrees) at or above which it is day for this component (18:20 is about 5).")]
    public float dayElevation = 5f;
    [Tooltip("Sun elevation (degrees) at or below which it is night (about 19:10 at -18).")]
    public float nightElevation = -18f;

    [Header("Vignette")]
    [Range(0f, 1f)] public float vignetteIntensity = 0.24f;   // was 0.34: the night was too dark (owner, 2026-12-10)
    [Range(0.01f, 1f)] public float vignetteSmoothness = 0.45f;
    public Color vignetteColor = new Color(0f, 0.008f, 0.012f);
    [Tooltip("Vignette strength by day, as a fraction of the night value.")]
    [Range(0f, 1f)] public float vignetteDayFactor = 0.6f;

    [Header("Stalker dread: what raises it")]
    public bool stalkerEffects = true;
    [Tooltip("Dread while the Stalker is chasing (GameState.Chased).")]
    [Range(0f, 1f)] public float chaseDread = 1f;
    [Tooltip("Dread while the Stalker is searching for the player (GameState.StalkerSearching).")]
    [Range(0f, 1f)] public float searchDread = 0.35f;
    [Tooltip("Dread from the Stalker being close, at nearDistance or closer.")]
    [Range(0f, 1f)] public float proximityDread = 0.75f;
    [Tooltip("Metres: full proximity dread at or inside this distance.")]
    public float nearDistance = 6f;
    [Tooltip("Metres: no proximity dread beyond this distance.")]
    public float farDistance = 24f;
    [Tooltip("D34: proximity counts only while the Stalker is on screen and not behind something. " +
             "Off: it counts through walls too, which gives away a stalking Stalker.")]
    public bool proximityNeedsSight = true;
    [Tooltip("Layers that hide the Stalker from the player's view for the check above.")]
    public LayerMask sightBlockers = Physics.DefaultRaycastLayers;
    [Tooltip("How fast the dread builds (per second) and fades (per second).")]
    public float riseSpeed = 1.6f;
    public float fallSpeed = 0.35f;

    [Header("Stalker dread: the look at full dread")]
    [Tooltip("Added to the vignette intensity.")]
    [Range(0f, 0.6f)] public float dreadVignette = 0.22f;
    [Tooltip("Heartbeat pulse of the vignette (intensity).")]
    [Range(0f, 0.3f)] public float pulseAmount = 0.07f;
    [Tooltip("Heartbeats per second at low and at full dread.")]
    public float pulseRateLow = 1.1f;
    public float pulseRateHigh = 2.1f;
    [Tooltip("Saturation at full dread (the colours drain).")]
    [Range(-100f, 0f)] public float dreadSaturation = -75f;
    [Range(0f, 1f)] public float dreadChromaticAberration = 0.35f;
    [Tooltip("Negative values bulge the edges inwards (pincushion), positive outwards.")]
    [Range(-0.5f, 0.5f)] public float dreadLensDistortion = -0.16f;
    [Tooltip("A slight darkening at full dread (EV).")]
    [Range(-1f, 0f)] public float dreadExposure = -0.15f;

    [Header("Debug")]
    [Tooltip("Forces at least this much dread, to tune the look without the Stalker.")]
    [Range(0f, 1f)] public float debugDread = 0f;

    // 0..1, smoothed. Public so other presentation (sound, camera) can use it later.
    public float Dread { get; private set; }
    // 0 by day, 1 at night.
    public float Night { get; private set; }

    GameObject root;
    Volume gradeVolume, dreadVolume, vignetteVolume;
    VolumeProfile dreadProfile, vignetteProfile;
    Vignette vignette;
    ColorAdjustments dreadColor;
    ChromaticAberration dreadAberration;
    LensDistortion dreadLens;

    StalkerMove stalker;
    SunlightControl sunlight;
    Camera cam;
    float pulsePhase;

    void OnEnable()
    {
        if (Application.isPlaying) CreateVolumes();
    }

    void OnDisable()
    {
        DestroyVolumes();
    }

    void Start()
    {
        stalker = FindAnyObjectByType<StalkerMove>();
        sunlight = FindAnyObjectByType<SunlightControl>();
    }

    void CreateVolumes()
    {
        if (root != null) return;
        root = new GameObject("HorrorAtmosphere volumes (runtime)") { hideFlags = HideFlags.HideAndDontSave };

        if (gradeProfile != null)
            gradeVolume = AddVolume("Grade", gradePriority, gradeProfile);
        else
            Debug.LogWarning("[HorrorAtmosphere] No grade profile assigned (Assets/Settings/HorrorAtmosphereProfile.asset).");

        dreadProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        dreadProfile.hideFlags = HideFlags.HideAndDontSave;
        dreadColor = dreadProfile.Add<ColorAdjustments>();
        dreadAberration = dreadProfile.Add<ChromaticAberration>();
        dreadLens = dreadProfile.Add<LensDistortion>();
        dreadVolume = AddVolume("Dread", gradePriority + 1f, dreadProfile);

        vignetteProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        vignetteProfile.hideFlags = HideFlags.HideAndDontSave;
        vignette = vignetteProfile.Add<Vignette>();
        vignetteVolume = AddVolume("Vignette", gradePriority + 2f, vignetteProfile);

        UpdateLook(0f);
    }

    Volume AddVolume(string name, float priority, VolumeProfile profile)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        go.transform.SetParent(root.transform, false);
        var v = go.AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = priority;
        v.sharedProfile = profile;
        v.weight = 0f;
        return v;
    }

    void DestroyVolumes()
    {
        if (root != null) Destroy(root);
        DestroyProfile(dreadProfile);
        DestroyProfile(vignetteProfile);
        root = null;
        dreadProfile = vignetteProfile = null;
        gradeVolume = dreadVolume = vignetteVolume = null;
    }

    static void DestroyProfile(VolumeProfile profile)
    {
        if (profile == null) return;
        foreach (var component in profile.components)
            if (component != null) Destroy(component);
        Destroy(profile);
    }

    void LateUpdate()
    {
        if (root == null) return;
        UpdateLook(Time.deltaTime);
    }

    void UpdateLook(float dt)
    {
        // Day and night, from the same sun elevation SunlightControl's looks follow.
        float night = 1f;
        if (sunlight != null)
        {
            float elevation = SunlightControl.SunElevation(sunlight.timeOfDay / 24f);
            night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(dayElevation, nightElevation, elevation));
        }
        Night = night;

        // Dread: move towards the target, quick to rise, slow to fade.
        bool cutscene = InCutscene();
        float target = cutscene ? 0f : Mathf.Max(TargetDread(), debugDread);
        Dread = Mathf.MoveTowards(Dread, target, (target > Dread ? riseSpeed : fallSpeed) * dt);
        float dread = Dread;

        if (gradeVolume != null)
        {
            gradeVolume.sharedProfile = gradeProfile;   // follows a profile swapped in the Inspector
            gradeVolume.weight = Mathf.Lerp(dayStrength, 1f, night);
        }

        // Dread volume: weighted by dread, so at 0 it changes nothing and in between it blends smoothly.
        dreadVolume.weight = dread;
        Set(dreadColor.saturation, dreadSaturation);
        Set(dreadColor.postExposure, dreadExposure);
        Set(dreadAberration.intensity, dreadChromaticAberration);
        Set(dreadLens.intensity, dreadLensDistortion);

        // Heartbeat: a double thump whose rate rises with dread.
        pulsePhase += dt * Mathf.Lerp(pulseRateLow, pulseRateHigh, dread);
        pulsePhase -= Mathf.Floor(pulsePhase);
        float a = (pulsePhase - 0.05f) * 14f, b = (pulsePhase - 0.3f) * 14f;
        float beat = Mathf.Exp(-a * a) + 0.6f * Mathf.Exp(-b * b);

        // Vignette: steps aside during the capture cutscene, so CaptureSequence's own vignette shows.
        vignetteVolume.weight = cutscene ? 0f : 1f;
        float vig = vignetteIntensity * Mathf.Lerp(vignetteDayFactor, 1f, night)
                  + dreadVignette * dread
                  + pulseAmount * dread * beat;
        Set(vignette.intensity, Mathf.Clamp01(vig));
        Set(vignette.smoothness, vignetteSmoothness);
        Set(vignette.color, vignetteColor);
        Set(vignette.rounded, true);
    }

    static void Set<T>(VolumeParameter<T> p, T value)
    {
        p.overrideState = true;
        p.value = value;
    }

    bool InCutscene()
    {
        var gm = GameManager.Instance;
        if (gm == null) return false;
        switch (gm.currentState)
        {
            case GameState.Caught:
            case GameState.Dragging:
            case GameState.Blackout:
            case GameState.GettingUp:
                return true;
        }
        return false;
    }

    float TargetDread()
    {
        if (!stalkerEffects) return 0f;
        float d = 0f;

        var gm = GameManager.Instance;
        if (gm != null)
        {
            if (gm.currentState == GameState.Chased) d = Mathf.Max(d, chaseDread);
            else if (gm.currentState == GameState.StalkerSearching) d = Mathf.Max(d, searchDread);
            else if (gm.currentState == GameState.StalkerExorcised || gm.currentState == GameState.Escaped) return 0f;
        }

        if (stalker == null || !stalker.isActiveAndEnabled || stalker.IsExorcised) return d;
        if (cam == null) cam = Camera.main;
        if (cam == null) return d;

        Vector3 eye = cam.transform.position;
        Vector3 body = stalker.transform.position + Vector3.up * (stalker.EyeHeightWorld * 0.75f);
        float distance = Vector3.Distance(eye, body);
        if (distance >= farDistance) return d;
        if (proximityNeedsSight && !InView(eye, body)) return d;

        float closeness = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nearDistance, farDistance, distance));
        return Mathf.Max(d, closeness * proximityDread);
    }

    // On screen and nothing in between (a hit on the Stalker itself counts as seen).
    bool InView(Vector3 eye, Vector3 body)
    {
        Vector3 vp = cam.WorldToViewportPoint(body);
        if (vp.z <= 0f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f) return false;
        if (Physics.Linecast(eye, body, out RaycastHit hit, sightBlockers, QueryTriggerInteraction.Ignore))
            return hit.transform.IsChildOf(stalker.transform);
        return true;
    }

    // ---------- Episode reset (stage 5b, D45): look only, so it just starts calm again ----------

    public int ResetOrder => EpisodeResetOrder.Game + 100;   // after everything that affects play

    public void CaptureEpisodeStart() { }

    public void ResetForEpisode(EpisodeInfo episode)
    {
        Dread = 0f;
        pulsePhase = 0f;
    }
}
