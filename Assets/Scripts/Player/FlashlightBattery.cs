using UnityEngine;

// Flashlight battery rules (D23), kept free of Unity components so they can be tested exactly.
// Charge is a percentage 0..100. While the light is on it drains so that a full charge lasts
// secondsOfLight; while off it recharges at rechargePercentPerSecond. The light can only be switched
// on at or above minPercentToTurnOn. A stun costs nothing extra.
[System.Serializable]
public class FlashlightBattery
{
    [Tooltip("Seconds of light from a full charge.")]
    public float secondsOfLight = 30f;
    [Tooltip("Percent regained per second while the light is off.")]
    public float rechargePercentPerSecond = 3f;
    [Tooltip("The light can only be switched on at or above this percent.")]
    public float minPercentToTurnOn = 20f;

    [System.NonSerialized] float percent = 100f;

    public float Percent => percent;
    public bool CanTurnOn => percent >= minPercentToTurnOn;
    public float DrainPercentPerSecond => secondsOfLight > 0f ? 100f / secondsOfLight : float.PositiveInfinity;

    public void SetPercent(float value) => percent = Mathf.Clamp(value, 0f, 100f);

    // Advances the battery by dt seconds. Returns true in the step the charge runs out while on.
    public bool Tick(bool lightOn, float dt)
    {
        if (dt <= 0f) return false;

        if (lightOn)
        {
            if (percent <= 0f) return false;
            percent -= DrainPercentPerSecond * dt;
            if (percent <= 0f)
            {
                percent = 0f;
                return true;
            }
            return false;
        }

        percent = Mathf.Min(100f, percent + rechargePercentPerSecond * dt);
        return false;
    }
}
