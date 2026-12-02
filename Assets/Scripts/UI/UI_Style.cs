using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shared UI helper for Menu_UI, Exp_UI, and Run_UI:
/// color palette, anti-aliased rounded sprites (fill + border ring), dark wood panels
/// with procedural grain & rivets, uniform modal sizing, raised tab buttons, 2x icon helpers,
/// hover/press states, and Canvas setup.
/// Place this file in your Scripts folder (no need to attach it directly to a GameObject).
/// </summary>
public static class UI_Style
{
    // ---------- color palette ----------
    public static Color Hex(int r, int g, int b, float a = 1f) { return new Color(r / 255f, g / 255f, b / 255f, a); }
    public static Color W(float a) { return new Color(1f, 1f, 1f, a); }

    public static readonly Color cText      = Hex(255, 248, 232);
    public static readonly Color cTextDim   = Hex(224, 194, 152);
    public static readonly Color cTextMute  = Hex(162, 130, 92);
    public static readonly Color cAccent    = Hex(255, 196, 56);
    public static readonly Color cGreen     = Hex(108, 206, 72);
    public static readonly Color cGold      = Hex(255, 212, 84);
    public static readonly Color cRed       = Hex(232, 74, 68);
    public static readonly Color cOrange    = Hex(248, 134, 42);
    public static readonly Color cBlue      = Hex(68, 168, 236);
    public static readonly Color cInk       = Hex(28, 14, 7);

    // ---------- panel & border colors (dark & high-contrast) ----------
    public static readonly Color cPanelFill   = Hex(74, 44, 25, 1f);
    public static readonly Color cPanelDark   = Hex(42, 24, 13, 1f);
    public static readonly Color cPanelLight  = Hex(98, 60, 35, 1f);
    public static readonly Color cBevelTop    = Hex(214, 158, 94, 0.85f);
    public static readonly Color cGlassFill   = Hex(74, 44, 25, 0.99f);
    public static readonly Color cGlassBorder = Hex(28, 14, 7, 1f);
    public static readonly Color cOutline     = Hex(28, 14, 7, 1f);
    static readonly Color          cCardBase    = Hex(58, 34, 19, 1f);
    public static readonly Color cBackdrop    = Hex(18, 9, 4, 0.75f);

    // raised tab button colors
    public static readonly Color cTabActiveFill   = Hex(118, 74, 42, 1f);
    public static readonly Color cTabInactiveFill = Hex(58, 34, 19, 1f);
    public static readonly Color cTabHoverFill    = Hex(94, 58, 33, 1f);
    public static readonly Color cTabLipDark      = Hex(24, 12, 6, 0.95f);

    // status bar colors
    public static readonly Color cHpFill      = Hex(224, 64, 58, 1f);
    public static readonly Color cExpFill     = Hex(96, 198, 64, 1f);
    public static readonly Color cStaminaFill = Hex(62, 162, 232, 1f);
    public static readonly Color cBarTrack    = Hex(30, 16, 9, 1f);

    // ---------- uniform main modal dimensions (Backpack, Upgrade, Menu) ----------
    public static readonly Vector2 MainModalSize    = new Vector2(440f, 580f);
    public static readonly Vector2 MainModalPos     = new Vector2(0f, 0f);
    public static readonly Vector2 TabButtonSize    = new Vector2(86f, 34f);
    public static readonly float   TabButtonSpacing = 6f;

    // anchor / pivot shortcuts
    public static readonly Vector2 Mid = new Vector2(0.5f, 0.5f);
    public static readonly Vector2 TL  = new Vector2(0f, 1f);
    public static readonly Vector2 TR  = new Vector2(1f, 1f);
    public static readonly Vector2 TC  = new Vector2(0.5f, 1f);
    public static readonly Vector2 BL  = new Vector2(0f, 0f);
    public static readonly Vector2 BR  = new Vector2(1f, 0f);
    public static readonly Vector2 BC  = new Vector2(0.5f, 0f);
    public static readonly Vector2 ML  = new Vector2(0f, 0.5f);
    public static readonly Vector2 MR  = new Vector2(1f, 0.5f);

    // ---------- Inspector texture & font references ----------
    public static Texture2D customWoodTexture;
    public static Texture2D customParchmentTexture;
    public static TMP_FontAsset customFont;
    public static float woodTileScale = 2.0f;
    public static float woodTextureAlpha = 0.42f;
    public static float iconScaleMultiplier = 2.0f;

    public static void ApplyInspectorConfig(
        Texture2D woodTex,
        Texture2D parchmentTex,
        TMP_FontAsset font,
        float tileScale = 2.0f,
        float woodAlpha = 0.42f,
        float iconMultiplier = 2.0f)
    {
        customWoodTexture = woodTex;
        customParchmentTexture = parchmentTex;
        customFont = font;
        woodTileScale = Mathf.Max(0.25f, tileScale);
        woodTextureAlpha = Mathf.Clamp01(woodAlpha);
        iconScaleMultiplier = Mathf.Max(1f, iconMultiplier);
    }

    public static Color Solid(Color c)
    {
        if (c.a <= 0.001f || c.a >= 0.92f) return new Color(c.r, c.g, c.b, 1f);
        float sum = c.r + c.g + c.b;
        if (sum < 0.65f) return cPanelDark;
        bool white = c.r > 0.92f && c.g > 0.92f && c.b > 0.92f;
        float k = Mathf.Clamp01(c.a * (white ? 1.9f : 3.1f));
        return new Color(
            Mathf.Lerp(cCardBase.r, c.r, k),
            Mathf.Lerp(cCardBase.g, c.g, k),
            Mathf.Lerp(cCardBase.b, c.b, k),
            1f
        );
    }

    public static Color Out(Color c)
    {
        if (c.a <= 0.001f || c.a >= 0.92f) return new Color(c.r, c.g, c.b, 1f);
        bool white = c.r > 0.92f && c.g > 0.92f && c.b > 0.92f;
        if (!white) return new Color(c.r, c.g, c.b, 1f);
        return c.a <= 0.14f ? cOutline : cGold;
    }

    public static Color Darken(Color c, float factor = 0.78f)
    {
        return new Color(
            Mathf.Clamp01(c.r * factor),
            Mathf.Clamp01(c.g * factor),
            Mathf.Clamp01(c.b * factor),
            c.a
        );
    }

    public static Color Brighten(Color c, float factor = 1.12f)
    {
        return new Color(
            Mathf.Min(1f, c.r * factor),
            Mathf.Min(1f, c.g * factor),
            Mathf.Min(1f, c.b * factor),
            c.a
        );
    }

    // ---------- anti-aliased rounded sprites & wood grain texture ----------
    const int Q = 4;
    static readonly Dictionary<int, Sprite> cache = new Dictionary<int, Sprite>();
    static Texture2D fallbackWoodTex;

    public static Texture2D WoodTexture()
    {
        if (customWoodTexture != null) return customWoodTexture;
        if (fallbackWoodTex != null) return fallbackWoodTex;

        const int w = 128;
        const int h = 128;
        fallbackWoodTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        fallbackWoodTex.filterMode = FilterMode.Point;
        fallbackWoodTex.wrapMode = TextureWrapMode.Repeat;
        fallbackWoodTex.hideFlags = HideFlags.HideAndDontSave;

        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / h;
            bool isSeamDark = (y == 0 || y == h / 2 || y == h / 2 - 1);
            bool isSeamHi   = (y == 1 || y == h / 2 + 1);

            for (int x = 0; x < w; x++)
            {
                float nx = (float)x / w;
                float wave = Mathf.PerlinNoise(nx * 5.0f + 1.7f, ny * 26f + 3.1f);
                float streak = Mathf.PerlinNoise(nx * 14f + 8.3f, ny * 48f + 5.9f);
                float grit = Mathf.PerlinNoise(nx * 36f + 2.2f, ny * 36f + 7.4f);

                float ring = Mathf.Sin((ny * 18f + wave * 3.4f) * Mathf.PI * 2f);
                float sharpRing = Mathf.Sign(ring) * Mathf.Pow(Mathf.Abs(ring), 0.65f);

                float shade = 1f
                    + sharpRing * 0.22f
                    + (streak - 0.5f) * 0.24f
                    + (grit - 0.5f) * 0.14f;

                if (isSeamDark) shade -= 0.34f;
                else if (isSeamHi) shade += 0.18f;

                byte v = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 220f), 110, 255);
                px[y * w + x] = new Color32(v, v, v, 255);
            }
        }

        fallbackWoodTex.SetPixels32(px);
        fallbackWoodTex.Apply();
        return fallbackWoodTex;
    }

    /// <summary>Generates a 9-sliced rounded rectangle (ring = 0) or border ring of thickness 'ring'.</summary>
    public static Sprite Rounded(int r, int ring = 0)
    {
        int key = r * 16 + ring;
        Sprite cached;
        if (cache.TryGetValue(key, out cached) && cached != null) return cached;

        int units = 2 * (r + 1) + 2;
        int n = units * Q;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;

        var px = new Color32[n * n];
        float half = units * 0.5f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float ux = (x + 0.5f) / Q - half;
                float uy = (y + 0.5f) / Q - half;
                float qx = Mathf.Abs(ux) - (half - r);
                float qy = Mathf.Abs(uy) - (half - r);
                float mx = Mathf.Max(qx, 0f);
                float my = Mathf.Max(qy, 0f);
                float d = Mathf.Sqrt(mx * mx + my * my) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                float a = Mathf.Clamp01(0.5f - d * Q);
                if (ring > 0) a = Mathf.Max(0f, a - Mathf.Clamp01(0.5f - (d + ring) * Q));
                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply();

        float b = (r + 1) * Q;
        var s = Sprite.Create(
            tex,
            new Rect(0, 0, n, n),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(b, b, b, b)
        );
        s.hideFlags = HideFlags.HideAndDontSave;
        cache[key] = s;
        return s;
    }

    // ---------- RectTransform helpers ----------
    public static RectTransform R(string n, Transform p)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(p, false);
        return go.GetComponent<RectTransform>();
    }

    public static void Stretch(RectTransform r, float l = 0f, float b = 0f, float rt = 0f, float t = 0f)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = Mid;
        r.offsetMin = new Vector2(l, b);
        r.offsetMax = new Vector2(-rt, -t);
    }

    public static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    public static void PlaceA(RectTransform r, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = aMin;
        r.anchorMax = aMax;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    // ---------- uniform main modal sizing (Backpack, Upgrade, Menu) ----------
    /// <summary>Applies consistent size and position to Backpack, Upgrade, and Menu panels.</summary>
    public static void ApplyMainModalSize(RectTransform panelRt, Vector2? customSize = null, Vector2? customPos = null)
    {
        if (panelRt == null) return;
        Place(
            panelRt,
            Mid,
            Mid,
            customPos ?? MainModalPos,
            customSize ?? MainModalSize
        );
    }

    /// <summary>Creates a main modal panel with consistent dimensions (Backpack, Upgrade, Menu).</summary>
    public static Image MainModalPanel(Transform parent, string name = "MainModalPanel", int radius = 8, bool withRivets = true)
    {
        var panel = Glass(parent, name, radius, withRivets);
        ApplyMainModalSize(panel.rectTransform);
        return panel;
    }

    // ---------- raised tab button ----------
    /// <summary>
    /// Creates a raised tab button with a top bevel highlight, bottom lip depth and a drop shadow.
    /// Geometry is identical in every state; selected / hover / pressed are shown by color only.
    /// </summary>
    public static UITabButton TabButton(
        Transform parent,
        string name,
        string labelText,
        TMP_FontAsset font,
        UnityAction onClick = null,
        Vector2? size = null,
        int radius = 5)
    {
        Vector2 tabSize = size ?? TabButtonSize;
        var box = Box(parent, name, cTabInactiveFill, cOutline, radius, 2);
        box.rectTransform.sizeDelta = tabSize;
        box.raycastTarget = true;

        AddWoodGrain(box.rectTransform, 0.25f, 1.2f);

       // dark bottom lip, kept INSIDE the outline ring so the ring stays uniform
var lipRt = R("BottomLip", box.rectTransform);
PlaceA(lipRt, BL, BR, BC, new Vector2(0f, 2f), new Vector2(-8f, 3f));
lipRt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
var lipImg = lipRt.gameObject.AddComponent<Image>();
lipImg.color = cTabLipDark;
lipImg.raycastTarget = false;

// thin top highlight inside the outline (constant color, not part of the outline)
var hiRt = R("TopHighlight", box.rectTransform);
PlaceA(hiRt, TL, TR, TC, new Vector2(0f, -2f), new Vector2(-12f, 1f));
hiRt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
var hi = hiRt.gameObject.AddComponent<Image>();
hi.color = Hex(214, 158, 94, 0.55f);
hi.raycastTarget = false;

        var sd = box.gameObject.AddComponent<Shadow>();
        sd.effectDistance = new Vector2(0f, -3f);
        sd.effectColor = new Color(0.06f, 0.03f, 0.01f, 0.85f);

        var txt = Txt(box.rectTransform, font, labelText, 14f, cTextDim, TextAlignmentOptions.Center, true, 1.2f);
        PlaceA(txt.rectTransform, Vector2.zero, Vector2.one, Mid, new Vector2(0f, 1f), new Vector2(-10f, -4f));

        var ringT = box.transform.Find("Ring");

        var tab = box.gameObject.AddComponent<UITabButton>();
        tab.background = box;
        tab.ring = ringT != null ? ringT.GetComponent<Image>() : null;
        tab.topBevel = hi;
        tab.bottomLip = lipImg;
        tab.shadow = sd;
        tab.label = txt;
        tab.contentShift = txt.rectTransform;
        tab.button = Click(box, onClick);

        tab.SetSelected(false);
        return tab;
    }

    // ---------- 2x icon helpers ----------
    public static Image Icon(Transform parent, string name, Sprite sprite, Vector2 baseSize,
                             Vector2 anchor, Vector2 pivot, Vector2 pos, Color? tint = null)
    {
        Vector2 finalSize = baseSize * iconScaleMultiplier;
        var rt = R(name, parent);
        Place(rt, anchor, pivot, pos, finalSize);

        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = tint ?? Color.white;
        img.raycastTarget = false;
        return img;
    }

    public static void ScaleIcon2x(RectTransform iconRt, bool resizeDelta = true)
    {
        if (iconRt == null) return;
        if (resizeDelta)
            iconRt.sizeDelta *= iconScaleMultiplier;
        else
            iconRt.localScale = new Vector3(iconScaleMultiplier, iconScaleMultiplier, 1f);
    }

    // ---------- boxes, textures & decorations ----------
    public static Image Box(Transform parent, string name, Color fill, Color border, int radius, int borderThick = -1)
    {
        var rt = R(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Rounded(radius);
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = Q;
        img.color = Solid(fill);
        img.raycastTarget = false;

        if (border.a > 0.001f)
        {
            int thick = borderThick > 0 ? borderThick : (radius >= 3 ? 2 : 1);
            AddRing(rt, "Ring", radius, thick, Out(border), 0f);
        }
        return img;
    }

    public static Image AddRing(RectTransform host, string name, int radius, int thick, Color c, float outset)
    {
        var r = R(name, host);
        Stretch(r, -outset, -outset, -outset, -outset);
        var le = r.gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = true;

        var img = r.gameObject.AddComponent<Image>();
        img.sprite = Rounded(radius, thick);
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = Q;
        img.color = new Color(c.r, c.g, c.b, Mathf.Max(c.a, 0.92f));
        img.raycastTarget = false;
        return img;
    }

    public static RawImage AddWoodGrain(RectTransform host, float alpha = -1f, float tileScale = -1f)
    {
        float a = alpha >= 0f ? alpha : woodTextureAlpha;
        float ts = tileScale > 0f ? tileScale : woodTileScale;

        var r = R("WoodGrain", host);
        Stretch(r, 2f, 2f, 2f, 2f);
        var le = r.gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = true;

        var raw = r.gameObject.AddComponent<RawImage>();
        raw.texture = WoodTexture();
        raw.color = new Color(1f, 0.90f, 0.75f, a);
        raw.raycastTarget = false;
        raw.uvRect = new Rect(0f, 0f, ts, ts * 0.65f);
        return raw;
    }

    public static RawImage AddParchmentOverlay(RectTransform host, float alpha = 0.25f, float tileScale = 1.5f)
    {
        if (customParchmentTexture == null) return null;

        var r = R("ParchmentGrain", host);
        Stretch(r, 2f, 2f, 2f, 2f);
        var le = r.gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = true;

        var raw = r.gameObject.AddComponent<RawImage>();
        raw.texture = customParchmentTexture;
        raw.color = new Color(1f, 0.95f, 0.85f, alpha);
        raw.raycastTarget = false;
        raw.uvRect = new Rect(0f, 0f, tileScale, tileScale);
        return raw;
    }

    public static void AddRivets(RectTransform host, float inset = 6f, float size = 4.5f)
    {
        Vector2[] anchors = { TL, TR, BL, BR };
        Vector2[] offsets =
        {
            new Vector2( inset, -inset),
            new Vector2(-inset, -inset),
            new Vector2( inset,  inset),
            new Vector2(-inset,  inset)
        };

        for (int i = 0; i < 4; i++)
        {
            var r = R("Rivet_" + i, host);
            Place(r, anchors[i], anchors[i], offsets[i], new Vector2(size, size));
            var le = r.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            var img = r.gameObject.AddComponent<Image>();
            img.sprite = Rounded(2);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = Q;
            img.color = Hex(198, 148, 86, 0.95f);
            img.raycastTarget = false;
        }
    }

    public static Image Glass(Transform parent, string name, int radius, bool withRivets = true)
    {
        var box = Box(parent, name, cGlassFill, cGlassBorder, radius, 2);

        AddWoodGrain(box.rectTransform);
        AddParchmentOverlay(box.rectTransform, 0.14f, 1.5f);
        AddRing(box.rectTransform, "Hi", Mathf.Max(1, radius - 2), 1, cBevelTop, -2f);

        if (withRivets && radius >= 4)
            AddRivets(box.rectTransform, 6f, 4.5f);

        var sd = box.gameObject.AddComponent<Shadow>();
        sd.effectDistance = new Vector2(0f, -4f);
        sd.effectColor = new Color(0.07f, 0.03f, 0.01f, 0.85f);

        return box;
    }

    public static Image Bar(Transform parent, string name, Color fillColor, int radius = 4)
    {
        var track = Box(parent, name, cBarTrack, cOutline, radius, 2);
        var fillRt = R("Fill", track.rectTransform);
        Stretch(fillRt, 2f, 2f, 2f, 2f);

        var fill = fillRt.gameObject.AddComponent<Image>();
        fill.sprite = Rounded(Mathf.Max(1, radius - 1));
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 1f;
        fill.color = fillColor;
        fill.raycastTarget = false;

        return fill;
    }

    public static UIHover Hoverable(Image box, Color fillHover, Color ringHover, float press = 0.95f)
    {
        box.raycastTarget = true;
        var h = box.gameObject.AddComponent<UIHover>();
        h.fill = box;

        var ringT = box.transform.Find("Ring");
        h.ring = ringT != null ? ringT.GetComponent<Image>() : null;

        h.fillN = box.color;
        h.fillH = Solid(fillHover);
        h.ringN = h.ring != null ? h.ring.color : Color.clear;
        h.ringH = Out(ringHover);
        h.pressScale = press;
        return h;
    }

    public static Button Click(Image box, UnityAction a)
    {
        box.raycastTarget = true;
        var b = box.gameObject.AddComponent<Button>();
        b.targetGraphic = box;
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        if (a != null) b.onClick.AddListener(a);
        return b;
    }

    /// <summary>Creates a TextMeshProUGUI label. Spacing is in TMP units (1/100 em).</summary>
    public static TextMeshProUGUI Txt(Transform parent, TMP_FontAsset font, string s, float size, Color c,
                                      TextAlignmentOptions a = TextAlignmentOptions.Center, bool bold = true,
                                      float spacing = 1.5f, float line = 0f)
    {
        var r = R("Text", parent);
        Stretch(r);

        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = s;
        t.fontSize = size;
        t.color = c;
        t.alignment = a;
        t.raycastTarget = false;
        t.richText = true;
        t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        t.characterSpacing = spacing;
        t.lineSpacing = line;
        t.overflowMode = TextOverflowModes.Ellipsis;

        TMP_FontAsset chosenFont = font != null ? font : customFont;
        if (chosenFont != null) t.font = chosenFont;

        if (bold && size >= 10f)
        {
            var sh = r.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.10f, 0.05f, 0.02f, 0.95f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
        }
        return t;
    }

    public static RectTransform MakeCanvas(Transform parent, string name, int order, float scale)
    {
        var cgo = new GameObject(name);
        cgo.transform.SetParent(parent, false);

        var canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;

        var cs = cgo.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920f / scale, 1080f / scale);
        cs.matchWidthOrHeight = 1f;

        cgo.AddComponent<GraphicRaycaster>();

        if (Object.FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        return cgo.GetComponent<RectTransform>();
    }
}

/// <summary>
/// Raised tab button. Geometry is fixed in every state (no label shift, no lip/shadow resize),
/// so all tabs stay perfectly symmetric. States are shown with colors only.
/// </summary>
public class UITabButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public Image background;
    public Image ring;
    public Image topBevel;
    public Image bottomLip;
    public Shadow shadow;
    public TextMeshProUGUI label;
    public RectTransform contentShift;   // kept for compatibility, no longer moved
    public Button button;

    public bool isSelected;
    bool isHover;
    bool isPressed;

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        RefreshVisual();
    }

    public void RefreshVisual()
    {
        if (background != null)
        {
            Color c;
            if (isPressed)       c = UI_Style.Darken(isSelected ? UI_Style.cTabActiveFill : UI_Style.cTabHoverFill, 0.82f);
            else if (isSelected) c = UI_Style.cTabActiveFill;
            else if (isHover)    c = UI_Style.cTabHoverFill;
            else                 c = UI_Style.cTabInactiveFill;
            background.color = c;
        }

        if (ring != null)
            ring.color = isSelected ? UI_Style.cGold : (isHover ? UI_Style.cAccent : UI_Style.cOutline);


        // lip and shadow stay constant so every tab keeps the same raised shape
        if (bottomLip != null)
        {
            var sd = bottomLip.rectTransform.sizeDelta;
            bottomLip.rectTransform.sizeDelta = new Vector2(sd.x, 4f);
        }
        if (shadow != null)
            shadow.effectDistance = new Vector2(0f, -3f);

        if (label != null)
            label.color = isSelected ? UI_Style.cGold : (isHover ? UI_Style.cText : UI_Style.cTextDim);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHover = true;
        RefreshVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHover = false;
        isPressed = false;
        RefreshVisual();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
        RefreshVisual();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
        RefreshVisual();
    }

    void OnDisable()
    {
        isHover = false;
        isPressed = false;
        RefreshVisual();
    }
}

/// <summary>Hover color transitions and press scale feedback.</summary>
public class UIHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public Image fill, ring;
    public TextMeshProUGUI label;
    public Color fillN, fillH, ringN, ringH, labelN, labelH;
    public float pressScale = 0.95f;
    public bool hoverEnabled = true;
    bool over;

    public bool IsOver { get { return over; } }

    public void SetColors(Color fN, Color fH, Color rN, Color rH)
    {
        fillN = UI_Style.Solid(fN);
        fillH = UI_Style.Solid(fH);
        ringN = UI_Style.Out(rN);
        ringH = UI_Style.Out(rH);
        Apply();
    }

    public void SetLabel(TextMeshProUGUI l, Color n, Color h)
    {
        label = l;
        labelN = n;
        labelH = h;
        Apply();
    }

    void Apply()
    {
        bool o = over && hoverEnabled;
        if (fill != null) fill.color = o ? fillH : fillN;
        if (ring != null) ring.color = o ? ringH : ringN;
        if (label != null) label.color = o ? labelH : labelN;
    }

    public void OnPointerEnter(PointerEventData e)
    {
        over = true;
        Apply();
    }

    public void OnPointerExit(PointerEventData e)
    {
        over = false;
        transform.localScale = Vector3.one;
        Apply();
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (pressScale != 1f) transform.localScale = Vector3.one * pressScale;
    }

    public void OnPointerUp(PointerEventData e)
    {
        transform.localScale = Vector3.one;
    }

    void OnDisable()
    {
        over = false;
        transform.localScale = Vector3.one;
        Apply();
    }
}