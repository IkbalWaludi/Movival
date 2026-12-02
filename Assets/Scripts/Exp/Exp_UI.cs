using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UI_Style;

/// <summary>
/// EXP bar (bottom-right) + Level Up panel, styled to match the HTML "Game UI".
/// Requires UI_Style.cs.
///
/// Public API (unchanged):
///   ShowChoices(List&lt;Upgrade_Data&gt;, Func&lt;Upgrade_Data,int&gt;, int, Action&lt;Upgrade_Data&gt;)  ← used by Upgrade_Manager
///   ShowChoices(List&lt;Upgrade_Data&gt;, Action&lt;Upgrade_Data&gt;)
///   ShowChoices(List&lt;Upgrade_Data&gt;)
///   Hide(), Open()/Close(), IsOpen
/// </summary>
public class Exp_UI : MonoBehaviour
{
    [Header("General")]
    public TMP_FontAsset font;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;
    public bool matchMenuScale = true;
    public int sortingOrder = 50;

    [Header("Source")]
    public Player_Exp exp;

    [Header("Behavior")]
    [Min(1f)] public float fillSmooth = 10f;
    [Min(0f)] public float inputLockTime = 0.6f;

    [Header("Card Hover")]
    [Range(1f, 1.3f)] public float hoverScale = 1.06f;
    [Tooltip("Tilt angle in degrees when hovered (negative = clockwise).")]
    public float hoverTilt = -3f;
    public float hoverLift = 6f;

    // ---------- sizes (from CSS) ----------
    const float CardW = 220f, CardH = 300f, CardGap = 16f;
    const float IconSize = 92f;
    // vertical positions of the .lu-wrap block (relative to screen center, y up), includes translateY(-20px)
    const float TitleY = 211f, SubY = 174f, CardsY = -6f, HintY = -184f;

    RectTransform canvasRt;
    RectTransform fillRt;
    TextMeshProUGUI badgeText, gainText;
    float shownRatio, targetRatio;
    float gainTimer, gainTotal = 1.6f;
    int gainAccum, lastLevel;

    GameObject panel;
    CanvasGroup panelGroup;
    TextMeshProUGUI subtitle;
    RectTransform cardsRt;
    readonly List<CardEntry> cards = new List<CardEntry>();
    List<Upgrade_Data> current;
    Action<Upgrade_Data> onPick;
    Func<Upgrade_Data, int> getStacksFn;
    float openTime;
    bool open, picked, unlocked;

    Upgrade_Manager upgradeMgr;

    class CardEntry
    {
        public RectTransform root;
        public Button button;
        public UIHover hv;
    }

    public bool IsOpen { get { return open; } }

    TextMeshProUGUI T(Transform p, string s, float size, Color c,
                      TextAlignmentOptions a = TextAlignmentOptions.Center, bool bold = true,
                      float spacing = 1.5f, float line = 0f)
    { return Txt(p, font, s, size, c, a, bold, spacing, line); }

    void Start()
    {
        if (exp == null) exp = FindFirstObjectByType<Player_Exp>();
        if (Menu_UI.Instance != null && font == null) font = Menu_UI.Instance.font;
        upgradeMgr = FindFirstObjectByType<Upgrade_Manager>();

        float scale = (matchMenuScale && Menu_UI.Instance != null) ? Menu_UI.Instance.uiScale : uiScale;
        canvasRt = MakeCanvas(transform, "EXPCanvas", sortingOrder, scale);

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
        else Debug.LogWarning("[Exp_UI] Player_Exp not found.", this);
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
    // .exp-bar : "Lv n" badge 28x14 + 3px track (bottom-right, above the stat bars)
    // =====================================================
    void BuildHud()
    {
        float w = 182f, bottom = 132f;
        var menu = Menu_UI.Instance;
        if (menu != null) { w = menu.StatBarWidth; bottom = menu.StatusStackTop + 9f; }   // HTML: bottom 132

        var root = R("ExpBar", canvasRt);
        Place(root, BR, BR, new Vector2(-16f, bottom), new Vector2(w, 15f));

        var badge = Box(root, "LvBadge", cAccent, cOutline, 3);
        Place(badge.rectTransform, ML, ML, Vector2.zero, new Vector2(28f, 14f));
        badgeText = T(badge.transform, "Lv 1", 9f, cInk, TextAlignmentOptions.Center, true, 2f);

        var track = Box(root, "Track", cOutline, Color.clear, 2);
        var tr = track.rectTransform;
        tr.anchorMin = new Vector2(0f, 0.5f); tr.anchorMax = new Vector2(1f, 0.5f); tr.pivot = Mid;
        tr.offsetMin = new Vector2(33f, -4f); tr.offsetMax = new Vector2(0f, 4f);

        var fill = Box(track.transform, "Fill", cBlue, Color.clear, 1);
        Stretch(fill.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);
        fillRt = fill.rectTransform;
        fillRt.anchorMax = new Vector2(0f, 1f);

        // .gain : "+45 EXP" above the bar (bottom: 100% + 4px)
        gainText = T(canvasRt, "", 12f, cGreen, TextAlignmentOptions.Right, true, 3.3f);
        Place(gainText.rectTransform, BR, BR, new Vector2(-16f, bottom + 15f + 4f), new Vector2(200f, 18f));
        gainText.alpha = 0f;
    }

    // =====================================================
    // .lu-wrap : title, subtitle, 3 cards, hint
    // =====================================================
    void BuildPanel()
    {
        var pr = R("LevelUpPanel", canvasRt);
        Stretch(pr);
        var dim = pr.gameObject.AddComponent<Image>();
        dim.color = cBackdrop; dim.raycastTarget = true;
        panelGroup = pr.gameObject.AddComponent<CanvasGroup>();
        panel = pr.gameObject;

        var title = T(pr, "LEVEL UP!", 30f, cGold, TextAlignmentOptions.Center, true, 5f);
        Place(title.rectTransform, Mid, Mid, new Vector2(0f, TitleY), new Vector2(820f, 44f));

        subtitle = T(pr, string.Empty, 13f, cTextDim, TextAlignmentOptions.Center, false);
        Place(subtitle.rectTransform, Mid, Mid, new Vector2(0f, SubY), new Vector2(820f, 20f));

        cardsRt = R("Cards", pr);
        Place(cardsRt, Mid, Mid, new Vector2(0f, CardsY), new Vector2(CardW * 3f + CardGap * 2f, CardH));

        var hint = T(pr, "Choose upgrade [1] [2] [3] or click a card", 12f, cTextMute, TextAlignmentOptions.Center, false);
        Place(hint.rectTransform, Mid, Mid, new Vector2(0f, HintY), new Vector2(820f, 18f));
    }

    Vector2 GetCardBasePosition(int index, int totalCount)
    {
        float totalW = totalCount * CardW + Mathf.Max(0, totalCount - 1) * CardGap;
        float startX = -totalW * 0.5f + CardW * 0.5f;
        return new Vector2(startX + index * (CardW + CardGap), 0f);
    }

    // .lucard : 220x300, glass radius 10
    void BuildCard(int i, int totalCount, Upgrade_Data d, int stacks)
    {
        var box = Glass(cardsRt, "Card" + (i + 1), 10);
        var card = box.rectTransform;
        Place(card, Mid, Mid, GetCardBasePosition(i, totalCount), new Vector2(CardW, CardH));

        var btn = box.gameObject.AddComponent<Button>();
        btn.targetGraphic = box;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        btn.transition = Selectable.Transition.None;
        btn.interactable = false;
        int idx = i;
        btn.onClick.AddListener(() => Choose(idx));

        // no hover outline: the ring hover color equals the normal border color.
        // press scale = 1 so UIHover never fights the hover scale/tilt animation in Update().
        var hv = Hoverable(box, box.color, cGlassBorder, 1f);
        hv.hoverEnabled = false;

        // .key  "[1]"  (top-left)
        var key = Box(card, "Key", W(0.07f), Color.clear, 4);
        Place(key.rectTransform, TL, TL, new Vector2(12f, -12f), new Vector2(28f, 20f));
        T(key.transform, "[" + (i + 1) + "]", 11f, cTextMute);

        // .stack  "NEW" / "LV 1>2"  (top-right). Replace ">" with "→" if your TMP font has that glyph.
        string stackLabel = stacks <= 0 ? "NEW" : ("LV " + stacks + ">" + (stacks + 1));
        var st = Box(card, "Stack", Hex(251, 191, 36, 0.10f), Color.clear, 4);
        Place(st.rectTransform, TR, TR, new Vector2(-12f, -12f), new Vector2(stacks <= 0 ? 40f : 58f, 20f));
        T(st.transform, stackLabel, 11f, cGold, TextAlignmentOptions.Center, true, 2.7f);

        // big icon, no background box
        var ico = R("Ico", card);
        Place(ico, TC, TC, new Vector2(0f, -38f), new Vector2(IconSize, IconSize));
        if (d.icon != null && d.icon.texture != null) d.icon.texture.filterMode = FilterMode.Point;
        if (d.icon != null)
        {
            var ir = R("Icon", ico); Stretch(ir);
            var ic = ir.gameObject.AddComponent<Image>();
            ic.sprite = d.icon; ic.preserveAspect = true; ic.raycastTarget = false;
        }
        else T(ico, string.IsNullOrEmpty(d.upgradeName) ? "?" : d.upgradeName.Substring(0, 1).ToUpper(), 54f, cText);

        // .nm  15px bold
        var nm = T(card, string.IsNullOrEmpty(d.upgradeName) ? "Upgrade" : d.upgradeName, 15f, cText, TextAlignmentOptions.Center, true, 2.5f);
        Place(nm.rectTransform, TC, TC, new Vector2(0f, -136f), new Vector2(180f, 22f));

        // .ds  12px dim, line-height 1.55
        var ds = T(card, d.description, 12f, cTextDim, TextAlignmentOptions.Top, false, 1.5f, 24f);
        Place(ds.rectTransform, TC, TC, new Vector2(0f, -162f), new Vector2(180f, 78f));

        // .st  12px bold accent (pinned to the bottom, padding 20)
        var stats = T(card, d.StatsText, 12f, cAccent, TextAlignmentOptions.Center, true, 1.5f);
        Place(stats.rectTransform, BC, BC, new Vector2(0f, 20f), new Vector2(180f, 17f));

        cards.Add(new CardEntry { root = card, button = btn, hv = hv });
    }

    // =====================================================
    // PUBLIC API
    // =====================================================
    public void ShowChoices(List<Upgrade_Data> choices,
                            Func<Upgrade_Data, int> getStacks,
                            int playerLevel,
                            Action<Upgrade_Data> onPick)
    {
        if (open || choices == null || choices.Count == 0) return;

        foreach (var c in cards)
            if (c != null && c.root != null) Destroy(c.root.gameObject);
        cards.Clear();

        if (upgradeMgr == null) upgradeMgr = FindFirstObjectByType<Upgrade_Manager>();

        current = choices;
        this.getStacksFn = getStacks;
        this.onPick = onPick;
        open = true;
        picked = false;
        unlocked = false;
        openTime = Time.unscaledTime;

        panel.SetActive(true);
        panelGroup.alpha = 0f;
        if (subtitle != null)
            subtitle.text = "Level " + playerLevel + " — choose one of " + choices.Count + " upgrades";

        for (int i = 0; i < choices.Count; i++)
        {
            int stacks = (getStacks != null && choices[i] != null) ? getStacks(choices[i]) : 0;
            BuildCard(i, choices.Count, choices[i], stacks);
        }
    }

    public void ShowChoices(List<Upgrade_Data> choices, Action<Upgrade_Data> onPick)
    {
        if (upgradeMgr == null) upgradeMgr = FindFirstObjectByType<Upgrade_Manager>();
        Func<Upgrade_Data, int> getStacks = d => (upgradeMgr != null) ? upgradeMgr.GetStacks(d) : 0;
        int lv = (exp != null) ? exp.Level : 1;
        ShowChoices(choices, getStacks, lv, onPick);
    }

    public void ShowChoices(List<Upgrade_Data> choices)
    {
        ShowChoices(choices, (Action<Upgrade_Data>)null);
    }

    public void Hide()
    {
        open = false;
        picked = false;
        if (panel != null) panel.SetActive(false);
        foreach (var c in cards)
            if (c != null && c.root != null) Destroy(c.root.gameObject);
        cards.Clear();
        current = null;
        onPick = null;
        getStacksFn = null;
    }

    public void Open(List<Upgrade_Data> choices, Action<Upgrade_Data> pick) { ShowChoices(choices, pick); }
    public void Close() { Hide(); }

    // =====================================================
    // internal
    // =====================================================
    void Choose(int index)
    {
        if (!open || !unlocked || picked) return;
        if (current == null || index < 0 || index >= current.Count) return;
        picked = true;
        var pick = current[index];
        var cb = onPick;
        Hide();
        cb?.Invoke(pick);
    }

    void OnExpChanged(int cur, int toNext, int lv)
    {
        targetRatio = toNext > 0 ? Mathf.Clamp01((float)cur / toNext) : 0f;
        if (badgeText != null) badgeText.text = "Lv " + lv;
        if (lv > lastLevel) lastLevel = lv;
    }

    void OnExpGained(int amt)
    {
        gainAccum += amt;
        gainTimer = gainTotal;
    }

    static bool KeyDown(int idx)
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = UnityEngine.InputSystem.Keyboard.current;
        if (k == null) return false;
        switch (idx)
        {
            case 0: return k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame;
            case 1: return k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame;
            case 2: return k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame;
        }
        return false;
#else
        return Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + idx))
            || Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + idx));
#endif
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;

        // ---- EXP fill (.3s transition) ----
        shownRatio = Mathf.MoveTowards(shownRatio, targetRatio, dt * fillSmooth);
        if (fillRt != null) fillRt.anchorMax = new Vector2(shownRatio, 1f);

        // ---- "+n EXP": .3s fade in, hold, .3s fade out ----
        if (gainTimer > 0f)
        {
            gainTimer -= dt;
            float elapsed = gainTotal - gainTimer;
            float a = Mathf.Min(Mathf.Clamp01(elapsed / 0.3f), Mathf.Clamp01(gainTimer / 0.3f));
            if (gainText != null) { gainText.alpha = a; gainText.text = "+" + gainAccum + " EXP"; }
        }
        else if (gainText != null && gainText.alpha > 0f)
        {
            gainText.alpha = 0f;
            gainAccum = 0;
        }

        // ---- Level Up panel ----
        if (!open) return;

        panelGroup.alpha = Mathf.Clamp01((t - openTime) / 0.18f);

        if (!unlocked && (t - openTime) >= inputLockTime)
        {
            unlocked = true;
            foreach (var c in cards)
            {
                if (c.button != null) c.button.interactable = true;
                if (c.hv != null) c.hv.hoverEnabled = true;
            }
        }

        // hover animation: lift + slight tilt + slight scale-up (smoothed)
        float lerp = 1f - Mathf.Exp(-16f * dt);   // .18s transition
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c.root == null) continue;
            bool hov = c.hv != null && c.hv.IsOver && unlocked;

            Vector2 targetPos = GetCardBasePosition(i, cards.Count) + (hov ? new Vector2(0f, hoverLift) : Vector2.zero);
            c.root.anchoredPosition = Vector2.Lerp(c.root.anchoredPosition, targetPos, lerp);

            float targetScale = hov ? hoverScale : 1f;
            float s = Mathf.Lerp(c.root.localScale.x, targetScale, lerp);
            c.root.localScale = new Vector3(s, s, 1f);

            float curZ = c.root.localEulerAngles.z;
            float z = Mathf.LerpAngle(curZ, hov ? hoverTilt : 0f, lerp);
            c.root.localRotation = Quaternion.Euler(0f, 0f, z);
        }

        if (unlocked && !picked)
        {
            if (KeyDown(0)) Choose(0);
            else if (KeyDown(1)) Choose(1);
            else if (KeyDown(2)) Choose(2);
        }
    }
}