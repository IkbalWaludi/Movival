using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// UI EXP, dibuat sepenuhnya lewat kode (uGUI + TextMeshPro, tanpa prefab):
/// bar EXP + badge level di tengah atas layar, teks +EXP, dan panel Level Up berisi kartu upgrade.
/// Canvas sendiri (Sorting Order 50) supaya tidak mengubah Menu_UI. Font dan sprite bulat
/// disalin dari Menu_UI kalau field-nya kosong. Panel memblokir klik ke game (raycast) selama tampil.
/// </summary>
public class Exp_UI : MonoBehaviour
{
    [Header("Umum")]
    public TMP_FontAsset font;
    public Sprite roundedSprite;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;
    public int sortingOrder = 50;

    [Header("Sumber")]
    [Tooltip("Kosong = dicari otomatis.")]
    public Player_Exp exp;

    [Header("Bar EXP")]
    public Vector2 barSize = new Vector2(340f, 22f);
    public float barTopMargin = 14f;
    public Color barBackColor = new Color(0.08f, 0.08f, 0.12f, 0.85f);
    public Color barFillColor = new Color(0.55f, 0.9f, 0.3f, 1f);
    public Color badgeColor = new Color(0.98f, 0.76f, 0.2f, 1f);
    [Min(1f)] public float fillSmooth = 10f;

    [Header("Panel Level Up")]
    public Vector2 cardSize = new Vector2(230f, 300f);
    public float cardSpacing = 24f;
    [Tooltip("Detik setelah panel muncul sebelum kartu bisa dipilih (cegah salah klik saat bertarung).")]
    [Min(0f)] public float inputLockTime = 0.6f;
    public Color cardColor = new Color(0.12f, 0.12f, 0.17f, 0.97f);
    public Color cardHoverColor = new Color(0.21f, 0.21f, 0.29f, 1f);

    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    RectTransform canvasRt;

    // HUD
    RectTransform fillRt, badgeRt;
    TextMeshProUGUI barText, badgeText, gainText;
    float shownRatio, targetRatio, punch;
    float gainTimer, gainBaseY, gainLastTime;
    int gainAccum, lastLevel;

    // Panel
    GameObject panel;
    CanvasGroup panelGroup;
    TextMeshProUGUI subtitle;
    RectTransform cardsRt;
    readonly List<RectTransform> cardRts = new List<RectTransform>();
    readonly List<Button> cardBtns = new List<Button>();
    List<Upgrade_Data> current;
    Action<Upgrade_Data> onPick;
    float openTime;
    bool open, picked, unlocked;

    public bool IsOpen { get { return open; } }

    // =====================================================
    void Start()
    {
        if (exp == null) exp = FindFirstObjectByType<Player_Exp>();
        if (Menu_UI.Instance != null)
        {
            if (font == null) font = Menu_UI.Instance.font;
            if (roundedSprite == null) roundedSprite = Menu_UI.Instance.roundedSprite;
        }

        BuildCanvas();
        BuildHud();
        BuildPanel();
        panel.SetActive(false);

        if (exp != null)
        {
            lastLevel = exp.Level;
            exp.ExpChanged += OnExpChanged;
            exp.ExpGained += OnExpGained;
            OnExpChanged(exp.CurrentExp, exp.ExpToNext, exp.Level);
            shownRatio = targetRatio;
        }
        else Debug.LogWarning("[Exp_UI] Player_Exp tidak ditemukan.", this);
    }

    void OnDestroy()
    {
        if (exp != null)
        {
            exp.ExpChanged -= OnExpChanged;
            exp.ExpGained -= OnExpGained;
        }
    }

    // =====================================================
    // helper UI
    // =====================================================
    static RectTransform R(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static void Stretch(RectTransform r, float l = 0f, float t = 0f, float rt = 0f, float b = 0f)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rt, -t);
    }

    static void Place(RectTransform r, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = pivot;
        r.anchoredPosition = pos; r.sizeDelta = size;
    }

    Image Img(Transform parent, string n, Color c, bool raycast = false, bool round = true)
    {
        var r = R(n, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = raycast;
        if (round && roundedSprite != null) { img.sprite = roundedSprite; img.type = Image.Type.Sliced; }
        return img;
    }

    TextMeshProUGUI Txt(Transform parent, string s, float size, Color c, TextAlignmentOptions a = TextAlignmentOptions.Center)
    {
        var r = R("Text", parent);
        Stretch(r);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = s; t.fontSize = size; t.color = c; t.alignment = a;
        t.raycastTarget = false; t.richText = true; t.fontStyle = FontStyles.Bold;
        if (font != null) t.font = font;
        return t;
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        x = Mathf.Clamp01(x) - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }

    // =====================================================
    // build
    // =====================================================
    void BuildCanvas()
    {
        var cgo = new GameObject("EXPCanvas");
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var cs = cgo.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920f / uiScale, 1080f / uiScale);
        cs.matchWidthOrHeight = 1f;
        cgo.AddComponent<GraphicRaycaster>();
        canvasRt = cgo.GetComponent<RectTransform>();

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }
    }

    void BuildHud()
    {
        var root = R("ExpBar", canvasRt);
        Place(root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              new Vector2(0f, -barTopMargin), barSize);

        var back = Img(root, "Back", barBackColor);
        Stretch(back.rectTransform);

        var area = R("FillArea", root);
        Stretch(area, 3f, 3f, 3f, 3f);
        var fill = Img(area, "Fill", barFillColor, false, false);
        fillRt = fill.rectTransform;
        fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = new Vector2(0f, 1f);
        fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;

        barText = Txt(root, "EXP", 11f, Color.white);

        var badge = Img(root, "LvBadge", badgeColor);
        badgeRt = badge.rectTransform;
        Place(badgeRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Center, new Vector2(-2f, 0f), new Vector2(54f, 34f));
        badgeText = Txt(badge.transform, "Lv 1", 15f, new Color(0.15f, 0.1f, 0f, 1f));

        gainText = Txt(canvasRt, string.Empty, 14f, new Color(0.7f, 1f, 0.5f, 1f));
        gainBaseY = -(barTopMargin + barSize.y + 8f);
        Place(gainText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              new Vector2(0f, gainBaseY), new Vector2(240f, 24f));
        gainText.alpha = 0f;
    }

    void BuildPanel()
    {
        var pr = R("LevelUpPanel", canvasRt);
        Stretch(pr);
        var dim = pr.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.72f);
        dim.raycastTarget = true;   // memblokir klik ke game selama panel tampil
        panelGroup = pr.gameObject.AddComponent<CanvasGroup>();
        panel = pr.gameObject;

        var title = Txt(pr, "LEVEL UP!", 46f, badgeColor);
        Place(title.rectTransform, Center, Center, Center, new Vector2(0f, 205f), new Vector2(800f, 60f));

        subtitle = Txt(pr, string.Empty, 17f, new Color(1f, 1f, 1f, 0.85f));
        Place(subtitle.rectTransform, Center, Center, Center, new Vector2(0f, 160f), new Vector2(800f, 28f));

        cardsRt = R("Cards", pr);
        Place(cardsRt, Center, Center, Center, new Vector2(0f, -25f),
              new Vector2(cardSize.x * 3f + cardSpacing * 2f + 40f, cardSize.y));
        var h = cardsRt.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = cardSpacing;
        h.childAlignment = TextAnchor.MiddleCenter;
        h.childControlWidth = false; h.childControlHeight = false;
        h.childForceExpandWidth = false; h.childForceExpandHeight = false;

        var hint = Txt(pr, "Pilih satu upgrade   |   tekan 1 / 2 / 3 atau klik kartu", 14f, new Color(1f, 1f, 1f, 0.6f));
        Place(hint.rectTransform, Center, Center, Center, new Vector2(0f, -215f), new Vector2(800f, 24f));
    }

    void BuildCard(int i, Upgrade_Data d, int stacks)
    {
        var card = R("Card" + (i + 1), cardsRt);
        card.sizeDelta = cardSize;
        var bg = card.gameObject.AddComponent<Image>();
        bg.color = Color.white;
        bg.raycastTarget = true;
        if (roundedSprite != null) { bg.sprite = roundedSprite; bg.type = Image.Type.Sliced; }

        var btn = card.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        var cb = btn.colors;
        cb.normalColor = cardColor;
        cb.highlightedColor = cardHoverColor;
        cb.pressedColor = new Color(0.3f, 0.3f, 0.4f, 1f);
        cb.selectedColor = cardColor;
        cb.disabledColor = cardColor;
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        btn.colors = cb;
        btn.interactable = false;
        int idx = i;
        btn.onClick.AddListener(() => Choose(idx));

        float w = cardSize.x - 20f;

        var stripe = Img(card, "Stripe", d.color, false, false);
        Place(stripe.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 6f));

        var key = Txt(card, "[" + (i + 1) + "]", 13f, new Color(1f, 1f, 1f, 0.5f), TextAlignmentOptions.Right);
        Place(key.rectTransform, Vector2.one, Vector2.one, Vector2.one, new Vector2(-10f, -14f), new Vector2(50f, 20f));

        var ic = Img(card, "IconBg", new Color(d.color.r, d.color.g, d.color.b, 0.28f));
        Place(ic.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(72f, 72f));
        if (d.icon != null)
        {
            var im = Img(ic.transform, "Icon", Color.white, false, false);
            Stretch(im.rectTransform, 8f, 8f, 8f, 8f);
            im.sprite = d.icon; im.preserveAspect = true;
        }
        else
        {
            string letter = string.IsNullOrEmpty(d.upgradeName) ? "?" : d.upgradeName.Substring(0, 1).ToUpperInvariant();
            Txt(ic.transform, letter, 32f, d.color);
        }

        var nameT = Txt(card, d.upgradeName, 21f, Color.white);
        Place(nameT.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -116f), new Vector2(w, 30f));

        var stat = Txt(card, d.StatsText, 16f, Color.Lerp(d.color, Color.white, 0.35f));
        Place(stat.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(w, 26f));

        var desc = Txt(card, d.description, 13f, new Color(1f, 1f, 1f, 0.75f), TextAlignmentOptions.Top);
        desc.fontStyle = FontStyles.Normal;
        Place(desc.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -184f), new Vector2(w - 10f, 80f));

        string stackLabel = stacks <= 0 ? "NEW" : ("Lv " + stacks + " > " + (stacks + 1));
        var st = Txt(card, stackLabel, 13f, new Color(1f, 1f, 1f, 0.5f));
        Place(st.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(w, 22f));

        card.localScale = Vector3.zero;
        cardRts.Add(card);
        cardBtns.Add(btn);
    }

    void ClearCards()
    {
        foreach (var c in cardRts)
        {
            if (c == null) continue;
            c.gameObject.SetActive(false);   // langsung keluar dari layout
            Destroy(c.gameObject);
        }
        cardRts.Clear();
        cardBtns.Clear();
    }

    // =====================================================
    // API panel (dipanggil Upgrade_Manager)
    // =====================================================
    public void ShowChoices(List<Upgrade_Data> choices, Func<Upgrade_Data, int> stackLookup, int level, Action<Upgrade_Data> pickCallback)
    {
        if (panel == null) { if (pickCallback != null && choices.Count > 0) pickCallback(choices[0]); return; }

        current = choices;
        onPick = pickCallback;
        ClearCards();
        subtitle.text = "Level " + level + "  -  pilih satu upgrade";
        for (int i = 0; i < choices.Count; i++)
            BuildCard(i, choices[i], stackLookup != null ? stackLookup(choices[i]) : 0);

        panel.SetActive(true);
        panelGroup.alpha = 0f;
        LayoutRebuilder.ForceRebuildLayoutImmediate(cardsRt);
        openTime = Time.unscaledTime;
        open = true; picked = false; unlocked = false;
    }

    public void Hide()
    {
        open = false;
        current = null;
        if (panel != null) panel.SetActive(false);
        ClearCards();
    }

    void Choose(int i)
    {
        if (!open || picked || current == null || i < 0 || i >= current.Count) return;
        if (Time.unscaledTime - openTime < inputLockTime) return;
        picked = true;
        var d = current[i];
        if (onPick != null) onPick(d);
    }

    static bool KeyDown(int i)
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = UnityEngine.InputSystem.Keyboard.current;
        if (k == null) return false;
        switch (i)
        {
            case 0: return k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame;
            case 1: return k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame;
            case 2: return k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame;
        }
        return false;
#else
        return Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)) || Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + i));
#endif
    }

    // =====================================================
    // event EXP
    // =====================================================
    void OnExpChanged(int cur, int need, int level)
    {
        if (level != lastLevel)
        {
            lastLevel = level;
            shownRatio = 0f;
            punch = 1f;
        }
        bool max = exp != null && exp.IsMaxLevel;
        targetRatio = max ? 1f : (need > 0 ? Mathf.Clamp01((float)cur / need) : 0f);
        if (barText != null) barText.text = max ? "MAX" : ("EXP  " + cur + " / " + need);
        if (badgeText != null) badgeText.text = "Lv " + level;
    }

    void OnExpGained(int amount)
    {
        if (gainText == null) return;
        gainAccum = (Time.unscaledTime - gainLastTime < 0.8f) ? gainAccum + amount : amount;
        gainLastTime = Time.unscaledTime;
        gainText.text = "+" + gainAccum + " EXP";
        gainText.alpha = 1f;
        gainTimer = 1.2f;
    }

    // =====================================================
    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // bar EXP
        shownRatio = Mathf.Lerp(shownRatio, targetRatio, 1f - Mathf.Exp(-fillSmooth * dt));
        if (fillRt != null) fillRt.anchorMax = new Vector2(Mathf.Clamp01(shownRatio), 1f);

        if (punch > 0f)
        {
            punch = Mathf.Max(0f, punch - dt * 2.2f);
            if (badgeRt != null) badgeRt.localScale = Vector3.one * (1f + 0.45f * Mathf.Sin(punch * Mathf.PI));
        }

        if (gainTimer > 0f && gainText != null)
        {
            gainTimer -= dt;
            gainText.alpha = Mathf.Clamp01(gainTimer / 0.4f);
            var p = gainText.rectTransform.anchoredPosition;
            p.y = gainBaseY - (1f - Mathf.Clamp01(gainTimer / 1.2f)) * 10f;
            gainText.rectTransform.anchoredPosition = p;
        }

        // panel level up
        if (!open) return;
        float t = Time.unscaledTime - openTime;
        panelGroup.alpha = Mathf.Clamp01(t / 0.15f);
        for (int i = 0; i < cardRts.Count; i++)
        {
            float k = Mathf.Clamp01((t - 0.05f - i * 0.07f) / 0.28f);
            cardRts[i].localScale = Vector3.one * EaseOutBack(k);
        }

        if (!unlocked && t >= inputLockTime)
        {
            unlocked = true;
            foreach (var b in cardBtns) if (b != null) b.interactable = true;
        }

        if (unlocked && !picked && current != null)
        {
            for (int i = 0; i < 3 && i < current.Count; i++)
            {
                if (KeyDown(i)) { Choose(i); break; }
            }
        }
    }
}
