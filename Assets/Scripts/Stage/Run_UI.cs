using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// UI run, dibuat sepenuhnya lewat kode (uGUI + TextMeshPro, tanpa prefab), pola sama dengan Exp_UI:
/// teks stage + progres tujuan (di bawah bar EXP), banner "STAGE n" / "STAGE CLEAR",
/// dan layar akhir (VICTORY / GAME OVER) berisi ringkasan run + tombol Run Baru (atau tombol R).
/// Canvas sendiri (Sorting Order 60, di atas Exp_UI 50). Waktu memakai unscaled karena
/// layar akhir tampil saat Time.timeScale = 0.
/// </summary>
public class Run_UI : MonoBehaviour
{
    [Header("Umum")]
    public TMP_FontAsset font;
    public Sprite roundedSprite;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;
    public int sortingOrder = 60;

    [Header("HUD")]
    [Tooltip("Jarak teks stage dari tepi atas layar (di bawah bar EXP dan teks +EXP).")]
    public float hudTopOffset = 76f;
    public Color hudColor = new Color(1f, 1f, 1f, 0.9f);

    [Header("Banner")]
    [Min(0.5f)] public float bannerTime = 2.4f;
    public Color stageColor = new Color(0.98f, 0.76f, 0.2f, 1f);
    public Color clearColor = new Color(0.55f, 0.9f, 0.3f, 1f);

    [Header("Layar akhir")]
    [Tooltip("Detik setelah layar akhir muncul sebelum tombol / R bisa dipakai (cegah salah klik).")]
    [Min(0f)] public float inputLockTime = 0.5f;
    public Color winColor = new Color(0.55f, 0.9f, 0.3f, 1f);
    public Color loseColor = new Color(0.95f, 0.3f, 0.3f, 1f);

    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    Run_Manager run;
    RectTransform canvasRt;

    TextMeshProUGUI hudText;
    float hudTimer;

    CanvasGroup bannerGroup;
    TextMeshProUGUI bannerTitle, bannerSub;
    float bannerTimer;

    GameObject endPanel;
    CanvasGroup endGroup;
    TextMeshProUGUI endTitle, endSub, endBody;
    float endOpenTime;
    bool endOpen;

    // =====================================================
    void Start()
    {
        run = Run_Manager.Instance;
        if (Menu_UI.Instance != null)
        {
            if (font == null) font = Menu_UI.Instance.font;
            if (roundedSprite == null) roundedSprite = Menu_UI.Instance.roundedSprite;
        }

        BuildCanvas();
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
        else Debug.LogWarning("[Run_UI] Run_Manager tidak ditemukan.", this);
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
    // helper UI
    // =====================================================
    static RectTransform R(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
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

    // =====================================================
    // build
    // =====================================================
    void BuildCanvas()
    {
        var cgo = new GameObject("RunCanvas");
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
        hudText = Txt(canvasRt, string.Empty, 15f, hudColor);
        Place(hudText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              new Vector2(0f, -hudTopOffset), new Vector2(520f, 24f));
    }

    void BuildBanner()
    {
        var root = R("Banner", canvasRt);
        Place(root, Center, Center, Center, new Vector2(0f, 150f), new Vector2(900f, 140f));
        bannerGroup = root.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.alpha = 0f;
        bannerGroup.blocksRaycasts = false;
        bannerGroup.interactable = false;

        bannerTitle = Txt(root, string.Empty, 46f, stageColor);
        Place(bannerTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              Vector2.zero, new Vector2(900f, 60f));

        bannerSub = Txt(root, string.Empty, 18f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Top);
        bannerSub.fontStyle = FontStyles.Normal;
        Place(bannerSub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              new Vector2(0f, -64f), new Vector2(800f, 76f));
    }

    void BuildEnd()
    {
        var pr = R("EndPanel", canvasRt);
        Stretch(pr);
        var dim = pr.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.82f);
        dim.raycastTarget = true;   // memblokir klik ke game
        endGroup = pr.gameObject.AddComponent<CanvasGroup>();
        endPanel = pr.gameObject;

        endTitle = Txt(pr, string.Empty, 56f, Color.white);
        Place(endTitle.rectTransform, Center, Center, Center, new Vector2(0f, 170f), new Vector2(900f, 72f));

        endSub = Txt(pr, string.Empty, 17f, new Color(1f, 1f, 1f, 0.8f));
        endSub.fontStyle = FontStyles.Normal;
        Place(endSub.rectTransform, Center, Center, Center, new Vector2(0f, 120f), new Vector2(900f, 28f));

        endBody = Txt(pr, string.Empty, 20f, Color.white, TextAlignmentOptions.Top);
        endBody.fontStyle = FontStyles.Normal;
        Place(endBody.rectTransform, Center, Center, Center, new Vector2(0f, 10f), new Vector2(700f, 170f));

        var btnImg = Img(pr, "RestartBtn", new Color(0.12f, 0.12f, 0.17f, 1f), true);
        Place(btnImg.rectTransform, Center, Center, Center, new Vector2(0f, -135f), new Vector2(280f, 58f));
        var btn = btnImg.gameObject.AddComponent<Button>();
        btn.targetGraphic = btnImg;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        var cb = btn.colors;
        cb.normalColor = new Color(0.12f, 0.12f, 0.17f, 1f);
        cb.highlightedColor = new Color(0.25f, 0.25f, 0.34f, 1f);
        cb.pressedColor = new Color(0.32f, 0.32f, 0.42f, 1f);
        cb.selectedColor = cb.normalColor;
        cb.fadeDuration = 0.08f;
        btn.colors = cb;
        btn.onClick.AddListener(RestartClicked);
        Txt(btnImg.transform, "Run Baru  [R]", 22f, Color.white);
    }

    // =====================================================
    // event run
    // =====================================================
    void OnStageStarted(Stage_Data s, int index)
    {
        if (s == null) return;
        string sub = s.stageName + "\n" + s.GoalLabel;
        if (!string.IsNullOrEmpty(s.description)) sub += "\n" + s.description;
        ShowBanner("STAGE " + (index + 1) + " / " + run.StageCount, sub, stageColor);
    }

    void OnStageCleared(Stage_Data s, int index)
    {
        // Stage terakhir langsung ke layar akhir, banner tidak perlu.
        if (run.StageCount > 0 && index >= run.StageCount - 1) return;
        ShowBanner("STAGE CLEAR", "Bersiap ke stage berikutnya...", clearColor);
    }

    void OnRunEnded(Run_State result)
    {
        bannerGroup.alpha = 0f;
        bannerTimer = 0f;

        bool won = result == Run_State.Won;
        endTitle.text = won ? "VICTORY" : "GAME OVER";
        endTitle.color = won ? winColor : loseColor;
        endSub.text = won ? "Kamu bertahan melewati semua stage." : "Kamu tidak selamat.";

        var t = TimeSpan.FromSeconds(run.RunTime);
        endBody.text =
            "Stage dicapai:  " + run.StageReached + " / " + run.StageCount + "\n" +
            "Zombie dikalahkan:  " + run.TotalKills + "\n" +
            "Level:  " + run.Level + "\n" +
            "Waktu:  " + ((int)t.TotalMinutes).ToString("00") + ":" + t.Seconds.ToString("00") + "\n" +
            "Seed:  " + run.Seed + "\n\n" +
            "<size=85%><alpha=#BB>Rekor stage: " + Run_Manager.BestStage + " / " + run.StageCount +
            (run.IsNewBest ? "  (baru!)" : string.Empty) +
            "   |   Total menang: " + Run_Manager.Wins + "</size>";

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

    // =====================================================
    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // HUD (diperbarui 5x per detik supaya tidak membuat string tiap frame)
        hudTimer -= dt;
        if (hudTimer <= 0f && run != null && hudText != null)
        {
            hudTimer = 0.2f;
            hudText.text = run.Ended || run.Current == null
                ? string.Empty
                : "STAGE " + (run.StageIndex + 1) + " / " + run.StageCount + "   |   " + run.GoalText;
        }

        // banner: fade in 0.25 detik, tahan, fade out 0.5 detik terakhir
        if (bannerTimer > 0f)
        {
            bannerTimer -= dt;
            float elapsed = bannerTime - bannerTimer;
            bannerGroup.alpha = Mathf.Min(Mathf.Clamp01(elapsed / 0.25f), Mathf.Clamp01(bannerTimer / 0.5f));
        }
        else if (bannerGroup.alpha > 0f) bannerGroup.alpha = 0f;

        // layar akhir
        if (!endOpen) return;
        endGroup.alpha = Mathf.Clamp01((Time.unscaledTime - endOpenTime) / 0.3f);
        if (Time.unscaledTime - endOpenTime >= inputLockTime && RestartKey()) RestartClicked();
    }
}