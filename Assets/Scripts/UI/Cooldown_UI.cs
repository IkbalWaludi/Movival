using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UI_Style;

/// <summary>
/// UI cooldown serangan: Klik Kiri (Player_Combat) dan Klik Kanan (Monkey_Combat).
/// Tiap serangan = satu ikon serangan + ikon tombol mouse (klik kiri / klik kanan) tepat di bawahnya.
/// Dua mode yang bisa diganti di Inspector (juga saat Play):
///  - NearCursor    : ikon mengikuti kursor.
///  - LeftOfQuickbar: ikon tetap di samping KIRI Quickbar, dipusatkan vertikal terhadap Quickbar.
/// Canvas sendiri "CooldownCanvas" (Sorting Order 36, di bawah MenuCanvas 40 dan EXPCanvas 50).
/// Pasang di GameObject kosong. Butuh UI_Style.cs dan properti cooldown di Player_Combat / Monkey_Combat.
/// </summary>
public class Cooldown_UI : MonoBehaviour
{
    public enum DisplayMode { NearCursor, LeftOfQuickbar }

    [Header("Mode")]
    [Tooltip("NearCursor = ikon mengikuti kursor. LeftOfQuickbar = ikon tetap di samping kiri Quickbar. Bisa diganti saat Play.")]
    public DisplayMode mode = DisplayMode.NearCursor;
    [Tooltip("Sembunyikan ikon (fade) saat serangannya sudah siap, tampil hanya saat cooldown.")]
    public bool hideWhenReady = false;

    [Header("Mode: Near Cursor")]
    [Tooltip("Geser ikon dari kursor (satuan canvas). Default: sedikit di bawah kursor.")]
    public Vector2 cursorOffset = new Vector2(0f, -44f);
    [Tooltip("Sembunyikan ikon saat kursor berada di atas UI.")]
    public bool hideWhenPointerOverUI = true;

    [Header("Mode: Left Of Quickbar")]
    [Tooltip("Jarak antara ikon dan tepi kiri Quickbar (satuan canvas).")]
    [Min(0f)] public float quickbarGap = 8f;
    [Tooltip("Geser tambahan dari posisi dasar (+x = kanan, +y = atas).")]
    public Vector2 quickbarNudge = Vector2.zero;

    [Header("Tampilan (dibaca saat Start)")]
    [Min(24f)] public float chipSize = 36f;
    [Min(0f)] public float chipGap = 6f;
    [Tooltip("Ikon serangan player (Klik Kiri). Kosong = huruf \"L\".")]
    public Sprite iconPlayerAttack;
    [Tooltip("Ikon serangan monyet (Klik Kanan). Kosong = huruf \"R\".")]
    public Sprite iconMonkeyAttack;
    public Color readyRing = new Color(108f / 255f, 206f / 255f, 72f / 255f, 1f);
    public Color busyRing = new Color(28f / 255f, 14f / 255f, 7f / 255f, 1f);
    public Color flashRing = new Color(255f / 255f, 212f / 255f, 84f / 255f, 1f);

    [Header("Ikon Tombol Mouse (di bawah ikon serangan)")]
    [Tooltip("Ikon klik kiri. Kosong = gambar mouse otomatis dengan tombol kiri menyala.")]
    public Sprite iconLeftClick;
    [Tooltip("Ikon klik kanan. Kosong = gambar mouse otomatis dengan tombol kanan menyala.")]
    public Sprite iconRightClick;
    [Min(8f)] public float clickIconSize = 18f;
    [Min(0f)] public float clickIconGap = 3f;

    [Header("General (kosong = disalin dari Menu_UI)")]
    public TMP_FontAsset font;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;

    // Mirror dari Menu_UI (Quickbar: anchor kanan bawah, margin 16, ukuran 250 x 70). Ubah di sini kalau Quickbar berubah.
    const float QuickRight = 16f, QuickBottom = 16f, QuickW = 250f, QuickH = 70f;

    class Chip
    {
        public RectTransform slot;      // wadah: ikon serangan + ikon klik
        public CanvasGroup group;
        public RectTransform rt;        // kotak ikon serangan (di-scale saat flash siap)
        public Image ring, icon, overlay, clickIcon;
        public TextMeshProUGUI letter, time;
        public bool wasReady = true;
        public float punchStart = -10f;
    }

    RectTransform canvasRt, root;
    CanvasGroup rootGroup;
    Vector2 rootSize;
    Chip playerChip, monkeyChip;
    Sprite autoLeftClick, autoRightClick;

    Player_Combat player;
    Player_Health playerHealth;
    Monkey_Combat monkey;
    IDamageable monkeyHealth;
    float nextFind;

    void Start()
    {
        var menu = Menu_UI.Instance;
        if (font == null && menu != null) font = menu.font;
        float scale = menu != null ? menu.uiScale : uiScale;

        canvasRt = MakeCanvas(transform, "CooldownCanvas", 36, scale);

        rootSize = new Vector2(chipSize * 2f + chipGap, chipSize + clickIconGap + clickIconSize);
        root = R("Chips", canvasRt);
        Place(root, Mid, Mid, Vector2.zero, rootSize);
        rootGroup = root.gameObject.AddComponent<CanvasGroup>();
        rootGroup.blocksRaycasts = false;
        rootGroup.interactable = false;

        if (iconLeftClick == null) autoLeftClick = MakeMouseGlyph(true);
        if (iconRightClick == null) autoRightClick = MakeMouseGlyph(false);

        playerChip = BuildChip("PlayerAttack", iconPlayerAttack, "L",
                               iconLeftClick != null ? iconLeftClick : autoLeftClick, 0f);
        monkeyChip = BuildChip("MonkeyAttack", iconMonkeyAttack, "R",
                               iconRightClick != null ? iconRightClick : autoRightClick, chipSize + chipGap);
    }

    Chip BuildChip(string name, Sprite sprite, string fallbackLetter, Sprite clickSprite, float x)
    {
        var c = new Chip();

        // wadah: kolom setinggi ikon serangan + ikon klik
        c.slot = R(name + "Slot", root);
        Place(c.slot, TL, TL, new Vector2(x, 0f), new Vector2(chipSize, rootSize.y));
        c.group = c.slot.gameObject.AddComponent<CanvasGroup>();
        c.group.blocksRaycasts = false;
        c.group.interactable = false;

        // ---- ikon serangan ----
        var box = Box(c.slot, name, cPanelFill, cOutline, 6, 2);
        Place(box.rectTransform, TL, TL, Vector2.zero, new Vector2(chipSize, chipSize));
        AddWoodGrain(box.rectTransform, 0.25f, 1.2f);
        c.rt = box.rectTransform;

        var ringT = box.transform.Find("Ring");
        c.ring = ringT != null ? ringT.GetComponent<Image>() : null;

        if (sprite != null)
        {
            if (sprite.texture != null) sprite.texture.filterMode = FilterMode.Point;
            var ir = R("Icon", box.transform);
            Stretch(ir, 6f, 6f, 6f, 6f);
            c.icon = ir.gameObject.AddComponent<Image>();
            c.icon.sprite = sprite;
            c.icon.preserveAspect = true;
            c.icon.raycastTarget = false;
        }
        else
        {
            c.letter = Txt(box.transform, font, fallbackLetter, 18f, cTextDim, TextAlignmentOptions.Center);
        }

        // overlay gelap radial: terisi penuh saat cooldown mulai, menyusut sampai 0
        var ovRt = R("Cooldown", box.transform);
        Stretch(ovRt, 2f, 2f, 2f, 2f);
        c.overlay = ovRt.gameObject.AddComponent<Image>();
        c.overlay.sprite = Rounded(5);
        c.overlay.type = Image.Type.Filled;
        c.overlay.fillMethod = Image.FillMethod.Radial360;
        c.overlay.fillOrigin = (int)Image.Origin360.Top;
        c.overlay.fillClockwise = false;
        c.overlay.fillAmount = 0f;
        c.overlay.color = new Color(0.07f, 0.03f, 0.01f, 0.72f);
        c.overlay.raycastTarget = false;

        c.time = Txt(box.transform, font, "", 13f, cText, TextAlignmentOptions.Center, true, 0.5f);

        // ---- ikon tombol mouse, tepat di bawah ikon serangan ----
        var kr = R("ClickIcon", c.slot);
        Place(kr, TL, TL, new Vector2((chipSize - clickIconSize) * 0.5f, -(chipSize + clickIconGap)),
              new Vector2(clickIconSize, clickIconSize));
        c.clickIcon = kr.gameObject.AddComponent<Image>();
        if (clickSprite != null && clickSprite.texture != null) clickSprite.texture.filterMode = FilterMode.Point;
        c.clickIcon.sprite = clickSprite;
        c.clickIcon.preserveAspect = true;
        c.clickIcon.raycastTarget = false;

        return c;
    }

    /// <summary>Gambar pixel-art mouse: tombol kiri atau kanan menyala (emas), sisanya krem.</summary>
    Sprite MakeMouseGlyph(bool leftPressed)
    {
        const int w = 13, h = 19, r = 3;
        Color32 outline = cOutline, body = cTextDim, lit = cAccent, clear = new Color32(0, 0, 0, 0);
        var px = new Color32[w * h];

        System.Func<int, int, bool> inside = (x, y) =>
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            int dx = Mathf.Max(Mathf.Max(r - x, 0), x - (w - 1 - r));
            int dy = Mathf.Max(Mathf.Max(r - y, 0), y - (h - 1 - r));
            return dx * dx + dy * dy <= r * r;
        };

        int mid = w / 2;       // kolom pemisah tombol kiri / kanan
        int split = 9;         // garis bawah area tombol

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Color32 c = clear;
                if (inside(x, y))
                {
                    bool border = !inside(x - 1, y) || !inside(x + 1, y) || !inside(x, y - 1) || !inside(x, y + 1);
                    bool divider = (x == mid && y >= split) || y == split;
                    if (border || divider) c = outline;
                    else if (y > split && ((leftPressed && x < mid) || (!leftPressed && x > mid))) c = lit;
                    else c = body;
                }
                px[y * w + x] = c;
            }
        }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.SetPixels32(px);
        tex.Apply();

        var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        s.hideFlags = HideFlags.HideAndDontSave;
        return s;
    }

    void FindRefs()
    {
        if (player != null && monkey != null && playerHealth != null) return;
        if (Time.unscaledTime < nextFind) return;
        nextFind = Time.unscaledTime + 1f;

        if (player == null) player = FindFirstObjectByType<Player_Combat>();
        if (playerHealth == null) playerHealth = FindFirstObjectByType<Player_Health>();
        if (monkey == null)
        {
            monkey = FindFirstObjectByType<Monkey_Combat>();
            monkeyHealth = monkey != null ? monkey.GetComponent<IDamageable>() : null;
        }
    }

    void Update()
    {
        if (canvasRt == null) return;
        FindRefs();

        bool playerDead = playerHealth != null && playerHealth.IsDead;
        bool visible = !playerDead;
        if (mode == DisplayMode.NearCursor)
        {
            if (Time.timeScale <= 0f || Menu_UI.IsOpen) visible = false;
            else if (hideWhenPointerOverUI && Combat_Util.PointerOverUI()) visible = false;
        }
        rootGroup.alpha = Mathf.MoveTowards(rootGroup.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * 8f);

        PositionRoot();

        // ---- player (Klik Kiri) ----
        bool hasPlayer = player != null;
        playerChip.slot.gameObject.SetActive(hasPlayer);
        if (hasPlayer)
            UpdateChip(playerChip, player.CooldownDuration, player.CooldownRemaining, player.IsReady, player.CooldownTicking);

        // ---- monyet (Klik Kanan) ----
        bool hasMonkey = monkey != null && !(monkeyHealth != null && monkeyHealth.IsDead);
        monkeyChip.slot.gameObject.SetActive(hasMonkey);
        if (hasMonkey)
            UpdateChip(monkeyChip, monkey.CooldownDuration, monkey.CooldownRemaining, monkey.IsReady, monkey.CooldownTicking);
    }

    void PositionRoot()
    {
        if (mode == DisplayMode.LeftOfQuickbar)
        {
            // pivot kanan bawah: tepi kanan = tepi kiri Quickbar - gap, seluruh grup (ikon + ikon klik) dipusatkan vertikal terhadap Quickbar
            var pos = new Vector2(-(QuickRight + QuickW + quickbarGap),
                                  QuickBottom + (QuickH - rootSize.y) * 0.5f) + quickbarNudge;
            Place(root, BR, BR, pos, rootSize);
            return;
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, MouseScreen(), null, out Vector2 lp);
        Vector2 p = lp + cursorOffset;
        Rect rc = canvasRt.rect;
        Vector2 half = rootSize * 0.5f;
        p.x = Mathf.Clamp(p.x, rc.xMin + half.x, rc.xMax - half.x);
        p.y = Mathf.Clamp(p.y, rc.yMin + half.y, rc.yMax - half.y);
        Place(root, Mid, Mid, p, rootSize);
    }

    void UpdateChip(Chip c, float duration, float remaining, bool ready, bool ticking)
    {
        float r01 = duration > 0.001f ? Mathf.Clamp01(remaining / duration) : 0f;
        c.overlay.fillAmount = ready ? 0f : r01;

        bool showTime = ticking && remaining > 0.05f;
        c.time.text = showTime ? remaining.ToString("0.0", CultureInfo.InvariantCulture) : "";

        if (ready && !c.wasReady) c.punchStart = Time.unscaledTime;
        c.wasReady = ready;

        float pt = Time.unscaledTime - c.punchStart;
        bool flashing = pt < 0.25f;
        float s = flashing ? 1f + 0.22f * Mathf.Sin(Mathf.Clamp01(pt / 0.25f) * Mathf.PI) : 1f;
        c.rt.localScale = Vector3.one * s;

        if (c.ring != null) c.ring.color = flashing ? flashRing : (ready ? readyRing : busyRing);
        if (c.icon != null) c.icon.color = ready ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f);
        if (c.letter != null) c.letter.color = ready ? cText : cTextMute;
        if (c.clickIcon != null) c.clickIcon.color = ready ? Color.white : new Color(0.6f, 0.6f, 0.6f, 1f);

        float target = (hideWhenReady && ready && !flashing) ? 0f : 1f;
        c.group.alpha = Mathf.MoveTowards(c.group.alpha, target, Time.unscaledDeltaTime * 6f);
    }

    static Vector2 MouseScreen()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var m = UnityEngine.InputSystem.Mouse.current;
        return m != null ? m.position.ReadValue() : Vector2.zero;
#else
        return Input.mousePosition;
#endif
    }
}