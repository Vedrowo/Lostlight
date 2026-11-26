using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The ritual's on-screen part (stage 4f), built at runtime so the scene needs no UI setup:
// - One candle icon per slot, shown after the first candle is found: dim = not found yet,
//   bright = carried, bright with a flame = on the circle (the flame burns once the ritual is lit).
// - A prompt for the candle or circle the player is aiming at, when that object has no promptUI.
// Placeholder look; anchor and size can be changed on the component.
public class RitualHud : MonoBehaviour
{
    [Tooltip("Screen corner offset of the candle row (pixels, from the bottom-right corner).")]
    public Vector2 rowOffset = new Vector2(-40f, 40f);
    public float iconWidth = 14f;
    public float iconHeight = 44f;
    public float iconSpacing = 26f;
    public Color missingColor = new Color(1f, 1f, 1f, 0.18f);
    public Color haveColor = new Color(0.95f, 0.9f, 0.78f, 1f);
    public Color flameColor = new Color(1f, 0.6f, 0.2f, 1f);
    public string pickUpText = "[E] Pick up candle";
    public string placeText = "[E] Place candle";

    RitualSite site;
    PlayerInteractor interactor;
    GameObject row;
    Image[] bodies;
    Image[] flames;
    TextMeshProUGUI prompt;

    public static RitualHud Ensure(RitualSite site)
    {
        var hud = FindAnyObjectByType<RitualHud>();
        if (hud == null) hud = new GameObject("_RitualHud").AddComponent<RitualHud>();
        hud.site = site;
        hud.Build();
        return hud;
    }

    void Build()
    {
        if (row != null || site == null) return;

        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        row = new GameObject("Candles", typeof(RectTransform));
        var rowRt = (RectTransform)row.transform;
        rowRt.SetParent(transform, false);
        rowRt.anchorMin = rowRt.anchorMax = rowRt.pivot = new Vector2(1f, 0f);
        rowRt.anchoredPosition = rowOffset;
        int n = Mathf.Max(1, site.SlotCount);
        rowRt.sizeDelta = new Vector2(n * iconSpacing, iconHeight + iconWidth);

        bodies = new Image[n];
        flames = new Image[n];
        for (int i = 0; i < n; i++)
        {
            float x = -(n - 1 - i) * iconSpacing - iconSpacing * 0.5f;
            bodies[i] = MakeImage(rowRt, "Candle" + i, new Vector2(x, 0f), new Vector2(iconWidth, iconHeight), new Vector2(0.5f, 0f));
            flames[i] = MakeImage(rowRt, "Flame" + i, new Vector2(x, iconHeight + 3f), new Vector2(iconWidth * 0.7f, iconWidth * 1.1f), new Vector2(0.5f, 0f));
            flames[i].sprite = MakeFlameSprite();
        }
        row.SetActive(false);

        var promptGo = new GameObject("Prompt", typeof(RectTransform));
        var prt = (RectTransform)promptGo.transform;
        prt.SetParent(transform, false);
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.anchoredPosition = new Vector2(0f, -90f);
        prt.sizeDelta = new Vector2(600f, 50f);
        prompt = promptGo.AddComponent<TextMeshProUGUI>();
        prompt.alignment = TextAlignmentOptions.Center;
        prompt.fontSize = 30f;
        prompt.color = new Color(1f, 1f, 1f, 0.9f);
        prompt.raycastTarget = false;
        prompt.text = "";
    }

    static Image MakeImage(RectTransform parent, string name, Vector2 pos, Vector2 size, Vector2 pivot)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.raycastTarget = false;
        return img;
    }

    static Sprite flameSprite;
    static Sprite MakeFlameSprite()
    {
        if (flameSprite != null) return flameSprite;
        var tex = CandleFlame.FlameTexture();
        flameSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        return flameSprite;
    }

    void Update()
    {
        if (site == null || row == null) return;

        // Candle row: hidden until the first candle is found, and while the player is not in normal play.
        bool show = site.FoundCount > 0 && (RitualSite.PlayerCanAct() || site.Started);
        if (GameManager.Instance != null && GameManager.Instance.currentState == GameState.Escaped) show = false;
        if (row.activeSelf != show) row.SetActive(show);
        if (show)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                bool placed = i < site.PlacedCount;
                bool have = placed || i < site.PlacedCount + site.CarriedCount;
                bodies[i].color = have ? haveColor : missingColor;
                bool burning = placed && site.Lit;
                flames[i].enabled = placed;
                flames[i].color = burning ? flameColor : new Color(flameColor.r, flameColor.g, flameColor.b, 0.25f);
            }
        }

        // Prompt for ritual objects without their own prompt UI.
        if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractor>();
        string text = "";
        var focused = interactor != null ? interactor.Focused : null;
        if (focused != null && focused.promptUI == null)
        {
            if (focused is RitualCandle) text = pickUpText;
            else if (focused is RitualSite) text = placeText + $" ({site.CarriedCount} carried)";
        }
        if (prompt.text != text) prompt.text = text;
    }
}
