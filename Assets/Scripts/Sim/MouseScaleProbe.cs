using UnityEngine;
using UnityEngine.InputSystem;

// One-off check for the roadmap stage 3 Input System migration: measures the ratio between the legacy
// "Mouse X/Y" axes and the Input System mouse delta on this machine, while the mouse is moved.
// The result should equal KeyboardMouseInputSource.LegacyMouseAxisScale (0.1). Needs active input
// handling "Both" (the project setting). Start it with Lostlight > Input > Measure Legacy Mouse Scale.
public class MouseScaleProbe : MonoBehaviour
{
    public float measureSeconds = 5f;

    float legacySumX, legacySumY, newSumX, newSumY, elapsed;
    int samples;

    void Start()
    {
        Debug.Log($"[MouseScaleProbe] Move the mouse around for {measureSeconds} s...");
    }

    void Update()
    {
        if (Mouse.current == null) { Debug.LogWarning("[MouseScaleProbe] No mouse."); Destroy(gameObject); return; }

        Vector2 d = Mouse.current.delta.ReadValue();
        float lx = Input.GetAxisRaw("Mouse X");
        float ly = Input.GetAxisRaw("Mouse Y");
        if (d.sqrMagnitude > 0f || lx != 0f || ly != 0f)
        {
            legacySumX += Mathf.Abs(lx); legacySumY += Mathf.Abs(ly);
            newSumX += Mathf.Abs(d.x); newSumY += Mathf.Abs(d.y);
            samples++;
        }

        elapsed += Time.unscaledDeltaTime;
        if (elapsed < measureSeconds) return;

        if (samples == 0 || newSumX + newSumY <= 0f)
            Debug.LogWarning("[MouseScaleProbe] No mouse movement recorded; try again.");
        else
            Debug.Log(string.Format(
                "[MouseScaleProbe] legacy/new ratio: X {0:F4}, Y {1:F4} over {2} frames (code uses {3}). " +
                "If clearly different, set KeyboardMouseInputSource.LegacyMouseAxisScale to the measured value.",
                newSumX > 0f ? legacySumX / newSumX : 0f, newSumY > 0f ? legacySumY / newSumY : 0f,
                samples, KeyboardMouseInputSource.LegacyMouseAxisScale));
        Destroy(gameObject);
    }
}
