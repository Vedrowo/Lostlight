using UnityEngine;
using UnityEngine.UI;

// The on-screen "hidden" look (stage 4e, D31): a dark, slightly green vignette that fades in while the
// player is hidden. Created at runtime by PlayerHiding as its own overlay canvas, drawn below the other
// UI, so no scene setup is needed.
public class HiddenEffect : MonoBehaviour
{
    public Color tint = new Color(0.01f, 0.04f, 0.02f, 1f);
    [Range(0f, 1f)] public float maxAlpha = 0.85f;
    [Tooltip("How fast the effect fades in and out (alpha per second).")]
    public float fadeSpeed = 4f;

    RawImage image;
    float alpha;
    bool wanted;

    public static HiddenEffect Create()
    {
        var go = new GameObject("HiddenEffect");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -100; // below the HUD and menus

        var imageGo = new GameObject("Vignette");
        imageGo.transform.SetParent(go.transform, false);
        var rect = imageGo.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        var effect = go.AddComponent<HiddenEffect>();
        effect.image = imageGo.AddComponent<RawImage>();
        effect.image.texture = MakeVignette(256);
        effect.image.raycastTarget = false;
        effect.Apply();
        return effect;
    }

    public void Show(bool on) => wanted = on;

    void Update()
    {
        alpha = Mathf.MoveTowards(alpha, wanted ? maxAlpha : 0f, fadeSpeed * Time.unscaledDeltaTime);
        Apply();
    }

    void Apply()
    {
        if (image == null) return;
        image.color = new Color(tint.r, tint.g, tint.b, alpha);
        image.enabled = alpha > 0.001f;
    }

    // Clear in the middle, opaque towards the edges.
    static Texture2D MakeVignette(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HiddenVignette" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v) / 1.41421f;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.95f, r));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }
}
