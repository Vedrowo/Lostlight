using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Placeholder exorcism look (stage 4f, D32) until there is an animation and sound: the Stalker, already
// stopped and moved into the circle, is held in a cold light, shakes, rises a little and fades out,
// then its body is switched off. Added by RitualSite; presentation only, it makes no decisions.
public class StalkerExorcismEffect : MonoBehaviour
{
    public Color lightColor = new Color(0.65f, 0.8f, 1f);
    public float lightIntensity = 6f;
    public float lightRange = 12f;
    public float rise = 0.8f;
    public float shake = 0.06f;

    public bool Finished { get; private set; }

    GameObject lightGo;

    // An episode reset (stage 5b) can remove the effect halfway; the light goes with it.
    void OnDestroy()
    {
        if (lightGo != null) Destroy(lightGo);
    }

    public IEnumerator Play(Vector3 circleCentre, float holdTime, float fadeTime)
    {
        // The agent would pull the body back onto the NavMesh; from here on the effect moves it.
        var agent = GetComponent<NavMeshAgent>();
        if (agent != null) agent.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

        // Face the player for the last moment.
        var player = FindAnyObjectByType<PlayerMovement>();
        if (player != null)
        {
            Vector3 toPlayer = player.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toPlayer);
        }

        lightGo = new GameObject("ExorcismLight");
        lightGo.transform.position = circleCentre + Vector3.up * 3f;
        var glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = lightColor;
        glow.range = lightRange;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;

        var renderers = GetComponentsInChildren<Renderer>();
        var materials = new System.Collections.Generic.List<Material>();
        foreach (var r in renderers)
            foreach (var m in r.materials) materials.Add(m);   // instances, so shared materials stay untouched

        Vector3 start = transform.position;
        Vector3 startScale = transform.localScale;

        // Hold: the light comes up and the body trembles.
        float t = 0f;
        while (t < holdTime)
        {
            t += Time.deltaTime;
            glow.intensity = lightIntensity * Mathf.Clamp01(t / Mathf.Max(0.01f, holdTime));
            transform.position = start + Random.insideUnitSphere * shake;
            yield return null;
        }

        // Fade: rise, shrink a little and turn transparent.
        foreach (var m in materials) MakeTransparent(m);
        t = 0f;
        while (t < fadeTime)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.01f, fadeTime));
            float e = k * k * (3f - 2f * k);
            transform.position = start + Vector3.up * (rise * e) + Random.insideUnitSphere * shake * (1f - e);
            transform.localScale = startScale * Mathf.Lerp(1f, 0.7f, e);
            foreach (var m in materials) SetAlpha(m, 1f - e);
            glow.intensity = lightIntensity * (1f + 0.5f * Mathf.Sin(k * Mathf.PI));
            yield return null;
        }

        foreach (var r in renderers) r.enabled = false;
        foreach (var a in GetComponentsInChildren<AudioSource>()) a.Stop();

        // The light dies down after the body is gone.
        t = 0f;
        float from = glow.intensity;
        while (t < 1f)
        {
            t += Time.deltaTime;
            glow.intensity = Mathf.Lerp(from, 0f, t);
            yield return null;
        }
        Destroy(lightGo);
        Finished = true;
    }

    // URP Lit / Unlit: switch to alpha-blended transparency. Other shaders: only the colour alpha is set.
    static void MakeTransparent(Material m)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetOverrideTag("RenderType", "Transparent");
    }

    static void SetAlpha(Material m, float alpha)
    {
        foreach (var prop in new[] { "_BaseColor", "_Color" })
        {
            if (!m.HasProperty(prop)) continue;
            Color c = m.GetColor(prop);
            c.a = alpha;
            m.SetColor(prop, c);
        }
    }
}
