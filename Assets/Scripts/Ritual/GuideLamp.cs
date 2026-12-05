using System.Collections.Generic;
using UnityEngine;

// A lamp in the trees near a candle spot that guides the player to it (owner's design, D47, 2026-12-05).
// It is lit only while its candle is in the run and still waiting at its spot: the ritual switches the candles
// that are not in the run off, a picked-up candle is switched off, and a placed one stands on the circle
// (RitualSite, RitualCandle). So a lit lamp means "a candle is near here".
//
// Put it on the lamp object. It switches the Light components under it (or the ones listed), the glowing parts
// under it (renderers whose materials all have emission on, such as a flame mesh; or the ones listed) and any
// extra objects listed. Adding it in the Editor links the nearest candle; right-click
// the component > Link Nearest Candle to do it again. With no candle linked the lamp is left as it is.
// Only in Play mode: in the Editor the lamps look as placed, so nothing is changed in the saved scene.
//
// The player bot (stage 6) sees lit lamps as light sources and goes to check the candle spot near them
// (STAGE6_PLAN.md 3.1); it reads only whether the lamp is lit, as a person sees, never the candle link.
[DisallowMultipleComponent]
public class GuideLamp : MonoBehaviour
{
    [Tooltip("The candle this lamp guides to. Set automatically to the nearest candle when the component is added.")]
    public RitualCandle candle;
    [Tooltip("The lights switched on and off. Empty: every Light under this object.")]
    public Light[] lights = new Light[0];
    [Tooltip("The glowing parts shown only while the lamp is lit. Empty: every renderer under this object whose materials all have emission on (a flame or bulb mesh).")]
    public Renderer[] glowRenderers = new Renderer[0];
    [Tooltip("Other objects shown only while the lamp is lit.")]
    public GameObject[] litObjects = new GameObject[0];

    static readonly List<GuideLamp> all = new List<GuideLamp>();
    public static IReadOnlyList<GuideLamp> All => all;

    // Lit now (Play mode); in the Editor, true.
    public bool IsLit { get; private set; } = true;
    // Where the light is seen from: the first light, or the object.
    public Vector3 LightPosition => lights != null && lights.Length > 0 && lights[0] != null ? lights[0].transform.position : transform.position;

    bool initialised;

    void Awake()
    {
        if (lights == null || lights.Length == 0) lights = GetComponentsInChildren<Light>(true);
        if (glowRenderers == null || glowRenderers.Length == 0) glowRenderers = FindGlowRenderers(gameObject);
    }

    // The renderers under `root` whose materials all glow (emission on); a mesh that also has unlit parts
    // (a lamp body with a glass material) is left alone, so the lamp itself never disappears.
    public static Renderer[] FindGlowRenderers(GameObject root)
    {
        var found = new List<Renderer>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var materials = r.sharedMaterials;
            bool glows = materials.Length > 0;
            foreach (var m in materials)
                if (m == null || !m.IsKeywordEnabled("_EMISSION")) { glows = false; break; }
            if (glows) found.Add(r);
        }
        return found.ToArray();
    }

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    // After the ritual has chosen, picked up or placed candles in this frame.
    void LateUpdate()
    {
        if (candle == null) return;
        bool lit = LitFor(candle);
        if (initialised && lit == IsLit) return;
        initialised = true;
        IsLit = lit;
        foreach (var l in lights) if (l != null) l.enabled = lit;
        foreach (var r in glowRenderers) if (r != null) r.enabled = lit;
        foreach (var o in litObjects) if (o != null) o.SetActive(lit);
    }

    // The rule: lit while the candle is in the run and waiting at its spot (not picked up, not placed).
    public static bool LitFor(RitualCandle c) => c != null && c.gameObject.activeInHierarchy && !c.IsPlaced;

    void Reset() => LinkNearestCandle();

    [ContextMenu("Link Nearest Candle")]
    void LinkNearestCandle()
    {
        RitualCandle best = null;
        float bestDistance = float.MaxValue;
        foreach (var c in FindObjectsByType<RitualCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            float d = Vector3.Distance(c.transform.position, transform.position);
            if (d < bestDistance) { best = c; bestDistance = d; }
        }
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Link Nearest Candle");
#endif
        candle = best;
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
        if (best != null) Debug.Log($"[GuideLamp] {name} guides to candle {best.Id} ({bestDistance:F0} m away).", this);
        else Debug.LogWarning($"[GuideLamp] {name}: no candle in the scene.", this);
    }

    void OnDrawGizmosSelected()
    {
        if (candle == null) return;
        Gizmos.color = new Color(1f, 0.8f, 0.3f, 1f);
        Gizmos.DrawLine(LightPosition, candle.transform.position);
        Gizmos.DrawWireSphere(candle.transform.position, 0.5f);
    }
}
