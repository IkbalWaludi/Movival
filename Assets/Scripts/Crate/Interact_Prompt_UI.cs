using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Prompt interaksi di layar, mengikuti posisi dunia: [ Open  (E) ].
/// Dibuat lewat kode (uGUI + TextMeshPro), gaya sama dengan Menu_UI.
///
/// Tidak wajib dipasang manual: Crate_Interaction membuatnya sendiri kalau belum ada.
/// Pasang manual di scene kalau mau mengisi font, sprite bulat, atau ikon tombol sendiri.
///
/// Pemakaian: panggil Show(worldPos, key, action) SETIAP FRAME selama prompt harus tampil.
/// Berhenti memanggil = prompt memudar sendiri.
/// </summary>
[DefaultExecutionOrder(1000)] // jalan setelah script kamera supaya posisi tidak telat satu frame
public class Interact_Prompt_UI : MonoBehaviour
{
    [Header("Tampilan")]
    public TMP_FontAsset font;           // opsional
    public Sprite roundedSprite;         // sprite 9-slice bersudut bulat (opsional)
    [Tooltip("Ikon tombol (opsional). Kosong = kotak tombol berisi huruf.")]
    public Sprite keyIcon;
    [Tooltip("Matikan = urutan 'Open (E)'. Nyalakan = '(E) Open'.")]
    public bool keyBeforeText = false;
    [Range(0.5f, 3f)] public float uiScale = 1.6f; // samakan dengan Menu_UI

    [Header("Posisi & animasi")]
    [Tooltip("Geser prompt dari titik dunia (dalam pixel layar referensi).")]
    public Vector2 screenOffset = new Vector2(0f, 6f);
    [Min(1f)] public float fadeSpeed = 10f;
    [Min(0f)] public float bobAmount = 2f;

    static Color RGB(int r, int g, int b, float a = 1f) { return new Color(r / 255f, g / 255f, b / 255f, a); }
    static readonly Color cGlass = RGB(28, 28, 50, 0.93f);
    static readonly Color cText = RGB(255, 250, 242);
    static readonly Color cKeyCap = RGB(255, 250, 242);
    static readonly Color cInk = RGB(30, 58, 95);

    private RectTransform canvasRt, pillRt;
    private CanvasGroup group;
    private TextMeshProUGUI labelTxt, keyTxt;
    private Image keyImg;
    private LayoutElement keyLayout;

    private bool wantShow;
    private Vector3 worldPos;
    private string shownKey, shownAction;
    private Camera cam;

    private void Awake()
    {
        Build();
    }

    // ===== API =====

    public void Show(Vector3 worldPosition, string key, string action)
    {
        wantShow = true;
        worldPos = worldPosition;

        if (key != shownKey || action != shownAction) SetTexts(key, action);
    }

    // ===== Build =====

    private RectTransform NewRect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private TextMeshProUGUI NewText(Transform parent, float size, Color c)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.color = c;
        t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold;
        t.raycastTarget = false;
        if (font != null) t.font = font;
        return t;
    }

    private void Build()
    {
        var cgo = new GameObject("PromptCanvas");
        cgo.transform.SetParent(transform, false);

        var canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1; // di bawah modal Menu_UI

        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f / uiScale, 1080f / uiScale);
        scaler.matchWidthOrHeight = 1f;
        canvasRt = cgo.GetComponent<RectTransform>();

        // Pill (panel kaca)
        pillRt = NewRect("Pill", canvasRt);
        pillRt.anchorMin = pillRt.anchorMax = new Vector2(0.5f, 0.5f);
        pillRt.pivot = new Vector2(0.5f, 0f); // bagian bawah pill berada di titik target

        var bg = pillRt.gameObject.AddComponent<Image>();
        bg.color = cGlass;
        bg.raycastTarget = false;
        if (roundedSprite != null) { bg.sprite = roundedSprite; bg.type = Image.Type.Sliced; }

        var shadow = pillRt.gameObject.AddComponent<Shadow>();
        shadow.effectDistance = new Vector2(0f, -3f);
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);

        group = pillRt.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        var hl = pillRt.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 10f;
        hl.padding = new RectOffset(16, 12, 8, 8);
        hl.childAlignment = TextAnchor.MiddleCenter;
        hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;

        var fitter = pillRt.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Teks aksi ("Open")
        labelTxt = NewText(pillRt, 16f, cText);

        // Kotak tombol ("E")
        var keyRt = NewRect("KeyCap", pillRt);
        keyImg = keyRt.gameObject.AddComponent<Image>();
        keyImg.raycastTarget = false;
        keyLayout = keyRt.gameObject.AddComponent<LayoutElement>();
        keyLayout.preferredHeight = 36f;

        if (keyIcon != null)
        {
            keyImg.sprite = keyIcon;
            keyImg.preserveAspect = true;
            keyImg.color = Color.white;
        }
        else
        {
            keyImg.color = cKeyCap;
            if (roundedSprite != null) { keyImg.sprite = roundedSprite; keyImg.type = Image.Type.Sliced; }

            keyTxt = NewText(keyRt, 18f, cInk);
            keyTxt.rectTransform.anchorMin = Vector2.zero;
            keyTxt.rectTransform.anchorMax = Vector2.one;
            keyTxt.rectTransform.offsetMin = keyTxt.rectTransform.offsetMax = Vector2.zero;
        }

        if (keyBeforeText) keyRt.SetAsFirstSibling();
    }

    private void SetTexts(string key, string action)
    {
        shownKey = key;
        shownAction = action;

        if (labelTxt != null) labelTxt.text = action;
        if (keyTxt != null) keyTxt.text = key;

        if (keyLayout != null)
        {
            int len = string.IsNullOrEmpty(key) ? 1 : key.Length;
            keyLayout.preferredWidth = keyIcon != null ? 36f : Mathf.Max(36f, 13f * len + 18f);
        }

        if (pillRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(pillRt);
    }

    // ===== Update =====

    private void LateUpdate()
    {
        if (group == null) return;

        float target = wantShow ? 1f : 0f;
        group.alpha = Mathf.MoveTowards(group.alpha, target, fadeSpeed * Time.unscaledDeltaTime);

        if (group.alpha <= 0.001f && !wantShow) return;

        if (cam == null) cam = Camera.main;
        if (cam == null) { wantShow = false; return; }

        Vector3 sp = cam.WorldToScreenPoint(worldPos);
        if (sp.z < 0f) { group.alpha = 0f; wantShow = false; return; }

        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out local))
        {
            float bob = Mathf.Sin(Time.unscaledTime * 4f) * bobAmount;
            pillRt.anchoredPosition = local + screenOffset + new Vector2(0f, bob);
        }

        // Direset tiap frame: pemanggil harus memanggil Show() lagi di frame berikutnya
        wantShow = false;
    }
}