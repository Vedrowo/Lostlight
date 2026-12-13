using UnityEngine;
using UnityEngine.UI;

public class FlashlightController : MonoBehaviour, IEpisodeReset
{
    [Header("Assign the Flashlight (Spot Light) here")]
    public Light flashlight;

    [Header("Battery (D23)")]
    public FlashlightBattery battery = new FlashlightBattery();
    [Tooltip("Optional. If empty, a copy of the stamina bar is created below it at runtime.")]
    public Slider batteryBar;
    public Color batteryColor = new Color(1f, 0.82f, 0.35f);
    [Tooltip("Bar colour while the charge is too low to switch the light on.")]
    public Color batteryLowColor = new Color(0.75f, 0.2f, 0.15f);

    private bool _isOn = false;

    public bool IsOn => _isOn;

    // What the player sees on the HUD (the Player AI may use these too).
    public float BatteryPercent => battery.Percent;
    public bool CanTurnOn => battery.CanTurnOn;

    [Header("Beam shape (2026-11-27, PROPOSED values)")]
    [Tooltip("Set the light's shape from the values below at start (a long, narrow beam). Off: the Light's own Inspector values are used. " +
             "The Stalker's stun uses the light's real spot angle, so a narrower beam must be aimed more precisely.")]
    public bool applyBeamShape = true;
    [Tooltip("Full cone angle (degrees). Was 58 in MainGame 1.")]
    public float beamSpotAngle = 32f;
    [Tooltip("Bright core angle (degrees). Was 41 in MainGame 1.")]
    public float beamInnerSpotAngle = 12f;
    [Tooltip("Light intensity: higher reaches further. Was 200 in MainGame 1.")]
    public float beamIntensity = 500f;
    [Tooltip("Light range (metres).")]
    public float beamRange = 1000f;

    [Header("Sway (2026-11-27, PROPOSED values)")]
    [Tooltip("How quickly the beam catches up with where you look (higher = stiffer). 0: no lag.")]
    public float swayFollowSharpness = 14f;
    [Tooltip("The beam trails the view by at most this many degrees.")]
    public float swayMaxLag = 6f;
    [Tooltip("Side-to-side swing (degrees) at the reference speed; grows with speed.")]
    public float walkSwingDegrees = 1.6f;
    [Tooltip("Swing cycles per metre walked (one left-right cycle per two steps).")]
    public float walkSwingPerMetre = 0.22f;
    [Tooltip("Speed (m/s) at which the swing is walkSwingDegrees.")]
    public float walkSwingReferenceSpeed = 8f;
    [Tooltip("The swing grows with speed up to this multiple.")]
    public float maxSwingScale = 2f;

    [Header("Switch click (2026-12-12, PROPOSED values)")]
    [Tooltip("Played when the switch is pressed on. Empty: a soft click is generated at start.")]
    public AudioClip clickOnClip;
    [Tooltip("Played when the switch is pressed off (also when it is pressed with too little charge). Empty: a generated click, a little lower.")]
    public AudioClip clickOffClip;
    [Range(0f, 1f)] public float clickVolume = 0.35f;
    [Tooltip("Random pitch spread (+/-) so repeated clicks do not sound identical.")]
    [Range(0f, 0.2f)] public float clickPitchJitter = 0.05f;

    PlayerInputRouter input;
    AudioSource clickSource;
    readonly System.Random clickRandom = new System.Random(7);   // not UnityEngine.Random, so seeded runs are unchanged; readonly, so episode snapshots skip it
    Image batteryFill;
    bool belowMinimum;

    PlayerMovement playerMovement;
    bool swayReady;
    Quaternion baseLocalRotation;
    Quaternion smoothedRotation;
    float swingPhase;
    float swingAmount;

    void Start()
    {
        input = PlayerInputRouter.Find();

        // If you forgot to drag it in, this is a safety backup
        if (flashlight == null)
        {
            flashlight = GetComponent<Light>();
        }

        if (flashlight != null)
        {
            flashlight.enabled = _isOn;
            if (applyBeamShape)
            {
                flashlight.spotAngle = beamSpotAngle;
                flashlight.innerSpotAngle = Mathf.Min(beamInnerSpotAngle, beamSpotAngle);
                flashlight.intensity = beamIntensity;
                flashlight.range = beamRange;
            }
        }
        playerMovement = GetComponentInParent<PlayerMovement>();
        if (playerMovement == null) playerMovement = FindAnyObjectByType<PlayerMovement>();

        SetUpBatteryBar();
        SetUpClick();
    }

    void Update()
    {
        if (input != null && input.Current.FlashlightPressed)
        {
            ToggleFlashlight();
        }

        bool ranOut = battery.Tick(_isOn, Time.deltaTime);
        if (ranOut && _isOn)
        {
            SetOn(false);
            RunLog.Event("player.battery_empty").Send();
        }

        bool nowBelow = !battery.CanTurnOn;
        if (belowMinimum && !nowBelow)
            RunLog.Event("player.battery_usable").Num("battery", battery.Percent).Send();
        belowMinimum = nowBelow;

        UpdateBatteryBar();
    }

    // The beam is held in the hand (presentation, but the Stalker's stun uses the real beam): it trails the
    // view a little when turning and swings with the steps. Runs after the camera has turned this frame.
    void LateUpdate()
    {
        if (flashlight == null) return;
        Transform lt = flashlight.transform;
        Quaternion parentRotation = lt.parent != null ? lt.parent.rotation : Quaternion.identity;
        if (!swayReady)
        {
            baseLocalRotation = lt.localRotation;
            smoothedRotation = parentRotation * baseLocalRotation;
            swayReady = true;
        }

        float dt = Time.deltaTime;
        Quaternion target = parentRotation * baseLocalRotation;
        float follow = swayFollowSharpness > 0f ? 1f - Mathf.Exp(-swayFollowSharpness * dt) : 1f;
        smoothedRotation = Quaternion.Slerp(smoothedRotation, target, follow);
        if (Quaternion.Angle(target, smoothedRotation) > swayMaxLag)
            smoothedRotation = Quaternion.RotateTowards(target, smoothedRotation, swayMaxLag);

        Vector3 v = playerMovement != null ? playerMovement.CurrentVelocity : Vector3.zero;
        v.y = 0f;
        float speed = v.magnitude;
        swingPhase = Mathf.Repeat(swingPhase + speed * dt * walkSwingPerMetre * 2f * Mathf.PI, 2f * Mathf.PI);
        float wanted = walkSwingReferenceSpeed > 0f ? Mathf.Min(speed / walkSwingReferenceSpeed, maxSwingScale) : 0f;
        swingAmount = Mathf.Lerp(swingAmount, wanted, 1f - Mathf.Exp(-6f * dt));
        float yaw = Mathf.Sin(swingPhase) * walkSwingDegrees * swingAmount;
        float pitch = Mathf.Abs(Mathf.Sin(swingPhase)) * walkSwingDegrees * 0.5f * swingAmount;   // dips with each step

        lt.rotation = smoothedRotation * Quaternion.Euler(pitch, yaw, 0f);
    }

    void ToggleFlashlight()
    {
        if (flashlight == null) return;

        if (!_isOn && !battery.CanTurnOn)
        {
            PlayClick(false);   // the switch still clicks; the light stays off
            RunLog.Event("player.flashlight_refused").Num("battery", battery.Percent).Send();
            return;
        }

        SetOn(!_isOn);
        PlayClick(_isOn);
    }

    // ---------- Switch click (presentation only: not a NoiseSystem noise, so the Stalker does not hear it) ----------

    void SetUpClick()
    {
        if (clickOnClip == null) clickOnClip = MakeClick("FlashlightClickOn", 1f, 101);
        if (clickOffClip == null) clickOffClip = MakeClick("FlashlightClickOff", 0.82f, 202);

        var go = new GameObject("FlashlightClick");
        go.transform.SetParent(flashlight != null ? flashlight.transform : transform, false);
        clickSource = go.AddComponent<AudioSource>();
        clickSource.playOnAwake = false;
        clickSource.spatialBlend = 0f;   // in the player's hand
    }

    void PlayClick(bool on)
    {
        AudioClip clip = on ? clickOnClip : clickOffClip;
        if (clickSource == null || clip == null) return;
        clickSource.pitch = 1f + ((float)clickRandom.NextDouble() * 2f - 1f) * clickPitchJitter;
        clickSource.PlayOneShot(clip, clickVolume);
    }

    // A small plastic switch: a muffled tick as it gives, then a fainter one as it seats about 14 ms later.
    // Short noise bursts through a low-pass filter plus a quick low "thock"; no sharp high end.
    static AudioClip MakeClick(string name, float tone, int seed)
    {
        const int rate = 44100;
        int length = (int)(rate * 0.06f);
        var data = new float[length];
        var rng = new System.Random(seed);

        AddTick(data, rate, rng, 0f, 1f, tone);
        AddTick(data, rate, rng, 0.014f, 0.45f, tone * 1.15f);

        float peak = 0f;
        for (int i = 0; i < length; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        if (peak > 0f)
            for (int i = 0; i < length; i++) data[i] *= 0.9f / peak;
        // fade the last 5 ms so the clip ends silently
        int fade = rate / 200;
        for (int i = 0; i < fade; i++) data[length - 1 - i] *= i / (float)fade;

        var clip = AudioClip.Create(name, length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static void AddTick(float[] data, int rate, System.Random rng, float start, float gain, float tone)
    {
        int s0 = (int)(start * rate);
        float lp = 0f, lp2 = 0f;
        float cutoff = 0.18f * tone;                 // one-pole low-pass, about 1.4 kHz: soft, not snappy
        float thockFreq = 900f * tone;
        for (int i = 0; s0 + i < data.Length; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Exp(-t / 0.0035f);     // a few ms
            if (env < 0.0005f) break;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += cutoff * (n - lp);
            lp2 += cutoff * (lp - lp2);
            float thock = Mathf.Sin(2f * Mathf.PI * thockFreq * t) * Mathf.Exp(-t / 0.006f) * 0.6f;
            data[s0 + i] += gain * (lp2 * 3f * env + thock);
        }
    }

    void SetOn(bool on)
    {
        _isOn = on;
        if (flashlight != null) flashlight.enabled = _isOn;

        RunLog.Event("player.flashlight").Bool("on", _isOn).Num("battery", battery.Percent).Send();
    }

    // ---------- HUD ----------

    void SetUpBatteryBar()
    {
        if (batteryBar == null)
        {
            // Copy the stamina bar so the battery bar matches the existing HUD style.
            var player = FindAnyObjectByType<PlayerMovement>();
            Slider stamina = player != null ? player.staminaBar : null;
            if (stamina != null)
            {
                var copy = Instantiate(stamina.gameObject, stamina.transform.parent);
                copy.name = "BatterySlider";
                var rt = (RectTransform)copy.transform;
                var src = (RectTransform)stamina.transform;
                rt.anchoredPosition = src.anchoredPosition - new Vector2(0f, src.rect.height + 8f);
                batteryBar = copy.GetComponent<Slider>();
            }
        }

        if (batteryBar == null) return;

        batteryBar.interactable = false;
        batteryBar.minValue = 0f;
        batteryBar.maxValue = 100f;
        batteryBar.value = battery.Percent;
        if (batteryBar.fillRect != null)
            batteryFill = batteryBar.fillRect.GetComponent<Image>();
    }

    void UpdateBatteryBar()
    {
        if (batteryBar == null) return;
        batteryBar.value = Mathf.Lerp(batteryBar.value, battery.Percent, Time.deltaTime * 10f);
        if (batteryFill != null)
            batteryFill.color = (!_isOn && !battery.CanTurnOn) ? batteryLowColor : batteryColor;
    }

    // ---------- Episode reset (stage 5b, D45) ----------

    public int ResetOrder => EpisodeResetOrder.Flashlight;
    EpisodeSnapshot episodeStart;
    float startBattery;
    Quaternion startLightRotation;

    public void CaptureEpisodeStart()
    {
        startBattery = battery.Percent;
        if (flashlight != null) startLightRotation = flashlight.transform.localRotation;
        // Last, so the start values above are part of the snapshot.
        episodeStart = EpisodeSnapshot.Take(this, nameof(episodeStart), nameof(battery));
    }

    // Off, with the battery as full as at the start.
    public void ResetForEpisode(EpisodeInfo episode)
    {
        episodeStart.Restore(this);
        battery.SetPercent(startBattery);
        if (flashlight != null)
        {
            flashlight.enabled = _isOn;
            flashlight.transform.localRotation = startLightRotation;
        }
        UpdateBatteryBar();
    }
}
