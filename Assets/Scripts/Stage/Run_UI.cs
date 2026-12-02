using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UI_Style;

/// <summary>
/// Run UI (stage chip, stage banner, Victory / Game Over screen) styled to match the HTML "Game UI".
/// Requires UI_Style.cs.
/// </summary>
public class Run_UI : MonoBehaviour
{
    [Header("General")]
    public TMP_FontAsset font;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;
    [Tooltip("If Menu_UI exists, use its uiScale so every canvas has the same size.")]
    public bool matchMenuStyle = true;
    public int sortingOrder = 60;

    [Header("Banner")]
    [Min(0.5f)] public float bannerTime = 2.4f;

    [Header("End Screen")]
    [Tooltip("Seconds after the end screen appears before the button / R key can be used.")]
    [Min(0f)] public float inputLockTime = 0.5f;

    // ---------- sizes (from CSS) ----------
    const float ChipW = 310f, ChipH = 60f, ChipTop = 16f;
    const float BannerW = 380f, BannerH = 104f, BannerTop = 96f;
    const float EndW = 480f, EndH = 420f;
    const float RowH = 24.7f;   // 13px * line-height 1.9

    Run_Manager run;
    Exp_UI expUi;
    RectTransform canvasRt;

    // stage chip
    CanvasGroup hudGroup;
    TextMeshProUGUI hudText;
    RectTransform hudFill;
    float hudTimer;

    // banner
    RectTransform bannerRt;
    CanvasGroup bannerGroup;
    TextMeshProUGUI bannerTitle, bannerSub;
    float bannerTimer;

    // end screen
    GameObject endPanel;
    CanvasGroup endGroup;
    TextMeshProUGUI endTitle, endSub;
    readonly TextMeshProUGUI[] rowLabel = new TextMeshProUGUI[6];
    readonly TextMeshProUGUI[] rowValue = new TextMeshProUGUI[6];
    float endOpenTime;
    bool endOpen;

    TextMeshProUGUI T(Transform p, string s, float size, Color c,
                      TextAlignmentOptions a = TextAlignmentOptions.Center, bool bold = true,
                      float spacing = 1.5f, float line = 0f)
    { return Txt(p, font, s, size, c, a, bold, spacing, line); }

    // =====================================================
    void Start()
    {
        run = Run_Manager.Instance;
        expUi = FindFirstObjectByType<Exp_UI>();

        float scale = uiScale;
        var menu = Menu_UI.Instance;
        if (menu != null)
        {
            if (font == null) font = menu.font;
            if (matchMenuStyle) scale = menu.uiScale;
        }

        canvasRt = MakeCanvas(transform, "RunCanvas", sortingOrder, scale);
        BuildHud();
        BuildBanner();
        BuildEnd();
        endPanel.SetActive(false);

        if (run != null)
        {
            run.StageStarted += OnStageStarted;
            run.StageCleared += OnStageCleared;
            run.RunEnded += OnRunEnded;
        }
        else Debug.LogWarning("[Run_UI] Run_Manager not found.", this);
    }

    void OnDestroy()
    {
        if (run != null)
        {
            run.StageStarted -= OnStageStarted;
            run.StageCleared -= OnStageCleared;
            run.RunEnded -= OnRunEnded;
        }
    }

    // =====================================================
    // .stage-chip : 310 x 56, padding 10 16 14, 13px label + 5px bar
    // =====================================================
    void BuildHud()
    {
        var chip = Glass(canvasRt, "RunHud", 8);
        var root = chip.rectTransform;
        Place(root, TC, TC, new Vector2(0f, -ChipTop), new Vector2(ChipW, ChipH));
        hudGroup = root.gameObject.AddComponent<CanvasGroup>();
        hudGroup.alpha = 0f; hudGroup.blocksRaycasts = false; hudGroup.interactable = false;

        hudText = T(root, string.Empty, 13f, cText, TextAlignmentOptions.Center, false);
        Stretch(hudText.rectTransform, 16f, 31f, 16f, 10f);

        var track = Box(root, "Bar", cOutline, Color.clear, 3);
        PlaceA(track.rectTransform, BL, BR, BC, new Vector2(0f, 13f), new Vector2(-32f, 11f));
        var fill = Box(track.transform, "Fill", cGreen, Color.clear, 2);
        Stretch(fill.rectTransform, 2f, 2f, 2f, 2f);
        hudFill = fill.rectTransform;
        hudFill.anchorMax = new Vector2(0f, 1f);
    }

    // =====================================================
    // .banner : top 96, 380 wide, 18px gold title, 13px dim subtitle
    // =====================================================
    void BuildBanner()
    {
        var b = Glass(canvasRt, "Banner", 8);
        bannerRt = b.rectTransform;
        Place(bannerRt, TC, TC, new Vector2(0f, -BannerTop), new Vector2(BannerW, BannerH));
        bannerGroup = bannerRt.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.alpha = 0f; bannerGroup.blocksRaycasts = false; bannerGroup.interactable = false;

        bannerTitle = T(bannerRt, string.Empty, 18f, cGold, TextAlignmentOptions.Center, true, 4.4f);
        Place(bannerTitle.rectTransform, TC, TC, new Vector2(0f, -16f), new Vector2(BannerW - 40f, 26f));

        bannerSub = T(bannerRt, string.Empty, 13f, cTextDim, TextAlignmentOptions.Top, false, 1.5f, 20f);
        Place(bannerSub.rectTransform, TC, TC, new Vector2(0f, -48f), new Vector2(BannerW - 40f, BannerH - 64f));
    }

    // =====================================================
    // .end-card : 480 wide, padding 32 28 28
    // =====================================================
    void BuildEnd()
    {
        var pr = R("EndPanel", canvasRt);
        Stretch(pr);
        var dim = pr.gameObject.AddComponent<Image>();
        dim.color = cBackdrop; dim.raycastTarget = true;
        endGroup = pr.gameObject.AddComponent<CanvasGroup>();
        endPanel = pr.gameObject;

        var card = Glass(pr, "Card", 10);
        var cr = card.rectTransform;
        Place(cr, Mid, Mid, Vector2.zero, new Vector2(EndW, EndH));

        endTitle = T(cr, string.Empty, 34f, cGreen, TextAlignmentOptions.Center, true, 4.4f);
        Place(endTitle.rectTransform, TC, TC, new Vector2(0f, -32f), new Vector2(EndW - 56f, 49f));

        endSub = T(cr, string.Empty, 13f, cTextDim, TextAlignmentOptions.Center, false);
        Place(endSub.rectTransform, TC, TC, new Vector2(0f, -87f), new Vector2(EndW - 56f, 19f));

        // .well : mt 20, padding 16, white bg .05, border .09, radius 8
        var well = Box(cr, "Well", W(0.05f), W(0.09f), 8);
        Place(well.rectTransform, TC, TC, new Vector2(0f, -126f), new Vector2(EndW - 56f, 201f));

        for (int i = 0; i < 6; i++)
        {
            bool total = i == 5;
            float top = total ? 16f + 5f * RowH + 21f : 16f + i * RowH;   // total row: margin 10 + border 1 + padding 10

            var l = T(well.transform, string.Empty, 13f, cText, TextAlignmentOptions.Left, false);
            Place(l.rectTransform, TL, TL, new Vector2(16f, -top), new Vector2(240f, RowH));
            var v = T(well.transform, string.Empty, total ? 12f : 13f, total ? cGreen : cGold, TextAlignmentOptions.Right, true);
            Place(v.rectTransform, TR, TR, new Vector2(-16f, -top), new Vector2(200f, RowH));
            rowLabel[i] = l; rowValue[i] = v;
        }
        // border-top line above the total row
        var sep = R("Sep", well.transform);
        PlaceA(sep, TL, TR, TC, new Vector2(0f, -(16f + 5f * RowH + 10f)), new Vector2(-32f, 1f));
        var si = sep.gameObject.AddComponent<Image>(); si.color = cOutline; si.raycastTarget = false;

        // "New Run" button
        var btn = Box(cr, "RestartBtn", cAccent, Color.clear, 6);
        PlaceA(btn.rectTransform, TL, TR, TC, new Vector2(0f, -347f), new Vector2(-56f, 44f));
        T(btn.transform, "New Run", 14f, cInk, TextAlignmentOptions.Center, true, 3f);
        Hoverable(btn, Hex(255, 222, 120), Color.clear, 0.98f);
        Click(btn, RestartClicked);
    }

    // =====================================================
    // run events
    // =====================================================
    void OnStageStarted(Stage_Data s, int index)
    {
        if (s == null) return;
        string sub = s.stageName + "\n" + s.GoalLabel;
        if (!string.IsNullOrEmpty(s.description)) sub += "\n" + s.description;
        ShowBanner("STAGE " + (index + 1) + " / " + run.StageCount, sub, cGold);
    }

    void OnStageCleared(Stage_Data s, int index)
    {
        if (run.StageCount > 0 && index >= run.StageCount - 1) return;
        ShowBanner("STAGE CLEAR", "Get ready for the next stage...", cGreen);
    }

    void OnRunEnded(Run_State result)
    {
        bannerGroup.alpha = 0f;
        bannerTimer = 0f;

        bool won = result == Run_State.Won;
        endTitle.text = won ? "VICTORY" : "GAME OVER";
        endTitle.color = won ? cGreen : cRed;
        endSub.text = won ? "You survived all stages." : "You did not survive.";

        var t = TimeSpan.FromSeconds(run.RunTime);
        string[] labels = { "Stage reached", "Zombies defeated", "Level", "Time", "Seed", "Stage record / Total wins" };
        string[] values =
        {
            run.StageReached + " / " + run.StageCount,
            run.TotalKills.ToString(),
            run.Level.ToString(),
            ((int)t.TotalMinutes).ToString("00") + ":" + t.Seconds.ToString("00"),
            run.Seed.ToString(),
            Run_Manager.BestStage + " / " + run.StageCount + " · " + Run_Manager.Wins + "×" + (run.IsNewBest ? "  NEW" : string.Empty)
        };
        for (int i = 0; i < 6; i++) { rowLabel[i].text = labels[i]; rowValue[i].text = values[i]; }

        endPanel.SetActive(true);
        endGroup.alpha = 0f;
        endOpenTime = Time.unscaledTime;
        endOpen = true;
    }

    void ShowBanner(string title, string sub, Color c)
    {
        bannerTitle.text = title;
        bannerTitle.color = c;
        bannerSub.text = sub;
        bannerTimer = bannerTime;
    }

    void RestartClicked()
    {
        if (!endOpen || Time.unscaledTime - endOpenTime < inputLockTime) return;
        if (run != null) run.Restart();
    }

    static bool RestartKey()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = UnityEngine.InputSystem.Keyboard.current;
        return k != null && k.rKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.R);
#endif
    }

    float GoalRatio()
    {
        if (run == null || run.Current == null) return 0f;
        var s = run.Current;
        if (s.goal == Stage_Goal.SurviveTime)
            return s.surviveSeconds > 0f ? Mathf.Clamp01(run.StageTime / s.surviveSeconds) : 0f;
        return s.killTarget > 0 ? Mathf.Clamp01((float)run.StageKills / s.killTarget) : 0f;
    }

    // =====================================================
    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool otherOpen = Menu_UI.IsOpen || (expUi != null && expUi.IsOpen);

        if (hudGroup != null)
        {
            bool show = run != null && !run.Ended && run.Current != null && !otherOpen && !endOpen;
            hudGroup.alpha = Mathf.MoveTowards(hudGroup.alpha, show ? 1f : 0f, dt * 6f);

            hudTimer -= dt;
            if (hudTimer <= 0f && run != null && hudText != null)
            {
                hudTimer = 0.2f;
                hudText.text = run.Ended || run.Current == null
                    ? string.Empty
                    : "<size=12><color=#ffde6e><b>STAGE " + (run.StageIndex + 1) + " / " + run.StageCount + "</b></color></size>  —  " + run.GoalText;
            }

            if (hudFill != null) hudFill.anchorMax = new Vector2(GoalRatio(), 1f);   // width transition .2s linear
        }

        // banner: fade + 8px slide over .22s
        if (bannerTimer > 0f)
        {
            if (!otherOpen) bannerTimer -= dt;
            float elapsed = bannerTime - bannerTimer;
            float a = Mathf.Min(Mathf.Clamp01(elapsed / 0.22f), Mathf.Clamp01(bannerTimer / 0.22f));
            bannerGroup.alpha = otherOpen ? 0f : a;
            float slide = (1f - Mathf.Clamp01(elapsed / 0.22f)) * 8f;
            bannerRt.anchoredPosition = new Vector2(0f, -BannerTop + slide);
        }
        else if (bannerGroup.alpha > 0f) bannerGroup.alpha = 0f;

        if (!endOpen) return;
        endGroup.alpha = Mathf.Clamp01((Time.unscaledTime - endOpenTime) / 0.18f);
        if (Time.unscaledTime - endOpenTime >= inputLockTime && RestartKey()) RestartClicked();
    }
}