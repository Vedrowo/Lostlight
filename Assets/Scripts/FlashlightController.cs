using UnityEngine;
using UnityEngine.UI;

public class FlashlightController : MonoBehaviour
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

    PlayerInputRouter input;
    Image batteryFill;
    bool belowMinimum;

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
        }

        SetUpBatteryBar();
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

    void ToggleFlashlight()
    {
        if (flashlight == null) return;

        if (!_isOn && !battery.CanTurnOn)
        {
            RunLog.Event("player.flashlight_refused").Num("battery", battery.Percent).Send();
            return;
        }

        SetOn(!_isOn);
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
}
