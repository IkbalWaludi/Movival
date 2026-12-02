using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Prompt interaksi bergaya Pixel Art 16-bit RPG: [ Open  [E] ].
/// Dibuat 100% lewat kode (uGUI + TextMeshPro) dengan procedural pixel-art sprite
/// sehingga tajam tanpa blur (FilterMode.Point) meski tanpa file gambar eksternal.
///
/// Pemakaian: panggil Show(worldPos, key, action) SETIAP FRAME selama prompt harus tampil.
/// </summary>
[DefaultExecutionOrder(1000)]
public class Interact_Prompt_UI : MonoBehaviour
{
    [Header("Tampilan Pixel Art")]
    [Tooltip("Masukkan font pixel (misal: Press Start 2P, VCR OSD, dll) agar maksimal.")]
    public TMP_FontAsset pixelFont;
    [Tooltip("Opsional: Override frame panel dengan sprite pixel 9-slice buatan sendiri.")]
    public Sprite customPanelSprite;
    [Tooltip("Opsional: Override keycap dengan sprite pixel 9-slice buatan sendiri.")]
    public Sprite customKeySprite;
    [Tooltip("Ikon tombol (opsional). Kosong = keycap pixel berisi huruf.")]
    public Sprite keyIcon;
    [Tooltip("Matikan = urutan 'Open [E]'. Nyalakan = '[E] Open'.")]
    public bool keyBeforeText = false;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;

    [Header("Posisi & Animasi Retro")]
    public Vector2 screenOffset = new Vector2(0f, 10f);
    [Min(1f)] public float fadeSpeed = 14f;
    [Tooltip("Jarak naik-turun dalam pixel (dibulatkan agar terasa retro).")]
    [Min(0f)] public float bobAmount = 3f;
    [Tooltip("Aktifkan gerakan patah-patah ala game 16-bit (12 FPS) untuk bobbing.")]
    public bool retroSteppedMotion = true;

    // Palet Warna RPG 16-bit Klasik (Warm Wood / Slate & Cream Keycap)
    static Color RGB(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);

    // Panel Colors (Dark Indigo-Slate dengan Bevel Emas/Biru Muda)
    static readonly Color cOutline     = RGB(18, 16, 28);       // Garis luar hitam keunguan pekat
    static readonly Color cPanelBg     = RGB(38, 36, 58, 0.96f);// Isi panel gelap elegan
    static readonly Color cPanelLight  = RGB(92, 98, 138);      // Highlight bevel atas & kiri
    static readonly Color cPanelShadow = RGB(24, 22, 38);       // Bayangan bevel bawah & kanan

    // Keycap Colors (Warm Ivory / Cream dengan bibir bawah coklat tua)
    static readonly Color cKeyBg       = RGB(255, 248, 231);    // Permukaan tombol krem terang
    static readonly Color cKeyLight    = RGB(255, 255, 255);    // Kilau atas tombol
    static readonly Color cKeyLip      = RGB(184, 164, 136);    // Bibir bawah 3D keycap
    static readonly Color cKeyText     = RGB(34, 28, 46);       // Teks huruf tombol gelap tajam

    // Text Colors
    static readonly Color cLabelText   = RGB(255, 250, 240);    // Putih hangat
    static readonly Color cHardShadow  = RGB(18, 16, 28, 0.95f);// Bayangan tegas tanpa blur

    private RectTransform canvasRt, pillRt, keyRt;
    private CanvasGroup group;
    private TextMeshProUGUI labelTxt, keyTxt;
    private Image keyImg;
    private LayoutElement keyLayout;

    private Sprite generatedPanelSprite;
    private Sprite generatedKeySprite;

    private bool wantShow;
    private float popProgress;
    private Vector3 worldPos;
    private string shownKey, shownAction;
    private Camera cam;

    private void Awake()
    {
        Build();
    }

    private void OnDestroy()
    {
        if (generatedPanelSprite != null) Destroy(generatedPanelSprite);
        if (generatedKeySprite != null) Destroy(generatedKeySprite);
    }

    // ===== API =====

    public void Show(Vector3 worldPosition, string key, string action)
    {
        wantShow = true;
        worldPos = worldPosition;

        if (key != shownKey || action != shownAction) SetTexts(key, action);
    }

    // ===== Procedural Pixel Art Generator (Tajam 1:1 Pixel) =====

    /// <summary>
    /// Membuat sprite 9-slice 9x9 pixel dengan sudut terpotong (chamfered),
    /// garis tepi hitam 1px, bevel highlight atas-kiri, dan lip/shadow bawah.
    /// </summary>
    private Sprite CreatePixelBevelSprite(Color fill, Color topHighlight, Color bottomLip, int bottomLipThickness)
    {
        const int size = 9;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point, // WAJIB Point agar pixel tidak blur
            wrapMode = TextureWrapMode.Clamp
        };

        Color clear = new Color(0, 0, 0, 0);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Potong 1 pixel di keempat sudut luar untuk bentuk pixel chamfered
                bool isOuterCorner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                if (isOuterCorner)
                {
                    tex.SetPixel(x, y, clear);
                    continue;
                }

                // Garis tepi (outline) luar & sudut dalam
                bool isBorder = (x == 0 || x == size - 1 || y == 0 || y == size - 1) ||
                                ((x == 1 || x == size - 2) && (y == 1 || y == size - 2));
                if (isBorder)
                {
                    tex.SetPixel(x, y, cOutline);
                    continue;
                }

                // Bibir bawah (3D keycap lip / panel bottom shadow)
                if (y >= 1 && y <= bottomLipThickness)
                {
                    tex.SetPixel(x, y, bottomLip);
                    continue;
                }

                // Highlight bevel atas & kiri
                if (y == size - 2 || x == 1)
                {
                    tex.SetPixel(x, y, topHighlight);
                    continue;
                }

                // Isi utama
                tex.SetPixel(x, y, fill);
            }
        }

        tex.Apply();

        // Border 4px di semua sisi agar area tengah (1x1) yang di-stretch aman
        Vector4 border = new Vector4(4, 4, 4, 4);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    // ===== Build UI =====

    private RectTransform NewRect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private TextMeshProUGUI NewPixelText(Transform parent, float size, Color c, bool addHardShadow)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.color = c;
        t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold;
        t.raycastTarget = false;
        t.characterSpacing = 2f; // Sedikit spasi antar huruf agar karakter pixel mudah terbaca
        if (pixelFont != null) t.font = pixelFont;

        if (addHardShadow)
        {
            // Hard pixel shadow (geser ke bawah-kanan tanpa blur)
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = cHardShadow;
            sh.effectDistance = new Vector2(2f, -2f);
        }

        return t;
    }

    private void Build()
    {
        if (customPanelSprite == null)
            generatedPanelSprite = CreatePixelBevelSprite(cPanelBg, cPanelLight, cPanelShadow, 1);

        if (customKeySprite == null)
            generatedKeySprite = CreatePixelBevelSprite(cKeyBg, cKeyLight, cKeyLip, 2);

        var cgo = new GameObject("PixelPromptCanvas");
        cgo.transform.SetParent(transform, false);

        var canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;

        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f / uiScale, 1080f / uiScale);
        scaler.matchWidthOrHeight = 1f;
        canvasRt = cgo.GetComponent<RectTransform>();

        // Frame Utama (RPG Pixel Box)
        pillRt = NewRect("PixelFrame", canvasRt);
        pillRt.anchorMin = pillRt.anchorMax = new Vector2(0.5f, 0.5f);
        pillRt.pivot = new Vector2(0.5f, 0f);

        var bg = pillRt.gameObject.AddComponent<Image>();
        bg.sprite = customPanelSprite != null ? customPanelSprite : generatedPanelSprite;
        bg.type = Image.Type.Sliced;
        bg.pixelsPerUnitMultiplier = 0.35f; // Memperbesar ukuran pixel border agar terlihat chunky & retro
        bg.raycastTarget = false;

        // Hard Drop Shadow di belakang kotak utama
        var frameShadow = pillRt.gameObject.AddComponent<Shadow>();
        frameShadow.effectDistance = new Vector2(3f, -3f);
        frameShadow.effectColor = new Color(0f, 0f, 0f, 0.65f);

        group = pillRt.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        var hl = pillRt.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 10f;
        hl.padding = new RectOffset(14, 12, 8, 9);
        hl.childAlignment = TextAnchor.MiddleCenter;
        hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;

        var fitter = pillRt.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Teks Aksi ("Open") dengan Hard Shadow
        labelTxt = NewPixelText(pillRt, 15f, cLabelText, true);

        // Keycap Pixel ("E")
        keyRt = NewRect("PixelKeyCap", pillRt);
        keyImg = keyRt.gameObject.AddComponent<Image>();
        keyImg.raycastTarget = false;
        keyLayout = keyRt.gameObject.AddComponent<LayoutElement>();
        keyLayout.preferredHeight = 34f;

        if (keyIcon != null)
        {
            keyImg.sprite = keyIcon;
            keyImg.preserveAspect = true;
            keyImg.color = Color.white;
        }
        else
        {
            keyImg.sprite = customKeySprite != null ? customKeySprite : generatedKeySprite;
            keyImg.type = Image.Type.Sliced;
            keyImg.pixelsPerUnitMultiplier = 0.35f;
            keyImg.color = Color.white;

            keyTxt = NewPixelText(keyRt, 16f, cKeyText, false);
            keyTxt.rectTransform.anchorMin = Vector2.zero;
            keyTxt.rectTransform.anchorMax = Vector2.one;
            // Geser teks 2px ke atas agar pas di tengah permukaan atas keycap (tidak menabrak bibir bawah 3D)
            keyTxt.rectTransform.offsetMin = new Vector2(0f, 3f);
            keyTxt.rectTransform.offsetMax = new Vector2(0f, 0f);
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
            keyLayout.preferredWidth = keyIcon != null ? 34f : Mathf.Max(34f, 13f * len + 16f);
        }

        if (pillRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(pillRt);
    }

    // ===== Update =====

    private void LateUpdate()
    {
        if (group == null) return;

        float dt = Time.unscaledDeltaTime;
        float targetAlpha = wantShow ? 1f : 0f;
        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, fadeSpeed * dt);

        // Efek Pop-in membal saat baru muncul
        float targetPop = wantShow ? 1f : 0.85f;
        popProgress = Mathf.MoveTowards(popProgress, targetPop, fadeSpeed * dt);

        if (group.alpha <= 0.001f && !wantShow)
        {
            popProgress = 0.85f;
            return;
        }

        if (cam == null) cam = Camera.main;
        if (cam == null) { wantShow = false; return; }

        Vector3 sp = cam.WorldToScreenPoint(worldPos);
        if (sp.z < 0f) { group.alpha = 0f; wantShow = false; return; }

        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out local))
        {
            // Animasi bobbing ala game retro 12 FPS (quantized time & integer pixel snap)
            float t = retroSteppedMotion ? Mathf.Floor(Time.unscaledTime * 12f) / 12f : Time.unscaledTime;
            float rawBob = Mathf.Sin(t * 4.5f) * bobAmount;
            float bob = retroSteppedMotion ? Mathf.Round(rawBob) : rawBob;

            Vector2 finalPos = local + screenOffset + new Vector2(0f, bob);
            if (retroSteppedMotion)
            {
                finalPos.x = Mathf.Round(finalPos.x);
                finalPos.y = Mathf.Round(finalPos.y);
            }

            pillRt.anchoredPosition = finalPos;

            // Overshoot bounce kecil saat muncul
            float scale = popProgress < 1f ? Mathf.Lerp(0.85f, 1.04f, popProgress) : 1f;
            pillRt.localScale = new Vector3(scale, scale, 1f);
        }

        wantShow = false;
    }
}