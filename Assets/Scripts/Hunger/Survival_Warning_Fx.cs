using UnityEngine;

/// <summary>
/// Ikon peringatan hunger / thirst di atas-kanan kepala, di dalam bubble pixel-art (v3.5.32).
/// Pasang di Player DAN di Monkey (satu GameObject dengan Player_Hunger / Player_Thirst
/// atau Monkey_Hunger / Monkey_Thirst). Pemilik dikenali otomatis.
/// Bubble memakai gaya panel Interact_Prompt_UI (9-slice 9x9, chamfered, bevel), dibuat prosedural.
/// Ikon muncul saat nilai di bawah Warn Threshold (default 50%), dengan histeresis supaya tidak berkedip,
/// lalu berdenyut makin cepat di bawah Critical Threshold.
/// Sprite ikon kosong = pakai Menu_UI.iconHunger / iconThirst. Ikut naik saat Jump_Visual mengangkat sprite.
/// </summary>
[DisallowMultipleComponent]
public class Survival_Warning_Fx : MonoBehaviour
{
    [Header("Ikon (kosong = pakai ikon HUD dari Menu_UI)")]
    public Sprite hungerIcon;
    public Sprite thirstIcon;
    public Color tint = Color.white;

    [Header("Ukuran")]
    [Min(0.05f)] [Tooltip("Tinggi ikon di dalam bubble, unit dunia. Ini pengaturan utama ukuran ikon.")]
    public float iconWorldSize = 0.3f;
    [Min(0f)] [Tooltip("Ruang antara ikon dan tepi dalam bubble (unit dunia).")]
    public float bubblePadding = 0.06f;
    [Min(0.005f)] [Tooltip("Ukuran satu 'pixel' bubble dalam unit dunia. Kecil = border tipis, besar = border tebal / chunky.")]
    public float bubblePixelSize = 0.03f;

    [Header("Bubble")]
    [Tooltip("Opsional: ganti bubble dengan sprite 9-slice buatan sendiri (border harus sudah diatur di import).")]
    public Sprite customBubbleSprite;
    public Color bubbleTint = Color.white;

    [Header("Ambang")]
    [Range(0.05f, 1f)] [Tooltip("Ikon muncul kalau nilai di bawah rasio ini (0.5 = 50%).")]
    public float warnThreshold = 0.5f;
    [Range(0f, 0.5f)] [Tooltip("Ikon baru hilang setelah nilai naik melewati ambang + angka ini.")]
    public float hysteresis = 0.05f;
    [Range(0f, 0.5f)] [Tooltip("Di bawah rasio ini ikon berdenyut lebih cepat.")]
    public float criticalThreshold = 0.25f;

    [Header("Posisi")]
    [Tooltip("Posisi bubble pertama dari pivot objek (+x = kanan, +y = atas). Atur per objek (Player / Monkey beda tinggi).")]
    public Vector2 headOffset = new Vector2(0.5f, 1.3f);
    [Min(0f)] [Tooltip("Jarak antar bubble kalau hunger dan thirst muncul bersamaan.")]
    public float bubbleSpacing = 0.45f;
    [Tooltip("Ikut naik saat Jump_Visual mengangkat sprite.")]
    public bool followJumpHeight = true;
    [Tooltip("Sorting order bubble (ikon = +1). Sorting Layer mengikuti sprite pemilik.")]
    public int sortingOrder = 5000;

    [Header("Animasi")]
    [Min(0.1f)] public float fadeSpeed = 6f;
    public float bobAmount = 0.04f;
    public float bobSpeed = 4.5f;
    [Tooltip("Gerakan patah-patah 12 FPS dan menempel ke grid pixel bubble (gaya retro).")]
    public bool retroSteppedMotion = true;
    public float pulseSpeed = 3f;
    public float criticalPulseSpeed = 8f;
    [Range(0f, 1f)] public float pulseMinAlpha = 0.6f;

    // Palet sama dengan Interact_Prompt_UI (panel)
    static readonly Color cOutline = new Color(18 / 255f, 16 / 255f, 28 / 255f);
    static readonly Color cPanelBg = new Color(38 / 255f, 36 / 255f, 58 / 255f, 0.96f);
    static readonly Color cPanelLight = new Color(92 / 255f, 98 / 255f, 138 / 255f);
    static readonly Color cPanelShadow = new Color(24 / 255f, 22 / 255f, 38 / 255f);

    class Icon
    {
        public Transform tf;            // root (bubble + ikon)
        public SpriteRenderer bubble;
        public SpriteRenderer icon;
        public Transform iconTf;
        public bool active;             // sedang di bawah ambang (dengan histeresis)
        public bool criticalNow;        // di bawah Critical Threshold
        public float shown;             // 0..1, untuk fade dan pop
        public float slotX;             // posisi x yang dihaluskan
    }

    readonly Icon hungerView = new Icon();
    readonly Icon thirstView = new Icon();

    Player_Hunger pHunger; Player_Thirst pThirst;
    Monkey_Hunger mHunger; Monkey_Thirst mThirst;
    IDamageable selfHealth;
    Jump_Visual jump;
    SpriteRenderer ownerSprite;
    Sprite generatedBubble;

    void Awake()
    {
        pHunger = GetComponent<Player_Hunger>();
        pThirst = GetComponent<Player_Thirst>();
        mHunger = GetComponent<Monkey_Hunger>();
        mThirst = GetComponent<Monkey_Thirst>();
        selfHealth = GetComponent<IDamageable>();
        jump = GetComponent<Jump_Visual>();
        ownerSprite = GetComponentInChildren<SpriteRenderer>();

        if (customBubbleSprite == null)
            generatedBubble = CreateBubbleSprite(1f / Mathf.Max(0.005f, bubblePixelSize));

        Make(hungerView, "HungerWarning");
        Make(thirstView, "ThirstWarning");
    }

    void OnDestroy()
    {
        if (generatedBubble != null)
        {
            Destroy(generatedBubble.texture);
            Destroy(generatedBubble);
        }
    }

    void Make(Icon v, string objName)
    {
        var root = new GameObject(objName);
        root.transform.SetParent(transform, false);
        v.tf = root.transform;

        var b = new GameObject("Bubble");
        b.transform.SetParent(v.tf, false);
        v.bubble = b.AddComponent<SpriteRenderer>();
        v.bubble.sprite = customBubbleSprite != null ? customBubbleSprite : generatedBubble;
        v.bubble.drawMode = SpriteDrawMode.Sliced;
        v.bubble.sortingOrder = sortingOrder;

        var i = new GameObject("Icon");
        i.transform.SetParent(v.tf, false);
        v.iconTf = i.transform;
        v.icon = i.AddComponent<SpriteRenderer>();
        v.icon.sortingOrder = sortingOrder + 1;

        if (ownerSprite != null)
        {
            v.bubble.sortingLayerID = ownerSprite.sortingLayerID;
            v.icon.sortingLayerID = ownerSprite.sortingLayerID;
        }

        v.bubble.enabled = false;
        v.icon.enabled = false;
    }

    // Sprite 9x9 chamfered + bevel (salinan Interact_Prompt_UI.CreatePixelBevelSprite, warna panel)
    static Sprite CreateBubbleSprite(float ppu)
    {
        const int size = 9;
        const int lip = 1;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        Color clear = new Color(0, 0, 0, 0);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool outerCorner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                if (outerCorner) { tex.SetPixel(x, y, clear); continue; }

                bool border = (x == 0 || x == size - 1 || y == 0 || y == size - 1) ||
                              ((x == 1 || x == size - 2) && (y == 1 || y == size - 2));
                if (border) { tex.SetPixel(x, y, cOutline); continue; }

                if (y >= 1 && y <= lip) { tex.SetPixel(x, y, cPanelShadow); continue; }
                if (y == size - 2 || x == 1) { tex.SetPixel(x, y, cPanelLight); continue; }
                tex.SetPixel(x, y, cPanelBg);
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), ppu, 0,
                             SpriteMeshType.FullRect, new Vector4(4, 4, 4, 4));
    }

    void LateUpdate()
    {
        bool dead = selfHealth != null && selfHealth.IsDead;

        // Sprite: field sendiri, lalu ikon HUD Menu_UI (dicari tiap frame sampai ketemu).
        Menu_UI menu = Menu_UI.Instance;
        ApplySprite(hungerView, hungerIcon != null ? hungerIcon : (menu != null ? menu.iconHunger : null));
        ApplySprite(thirstView, thirstIcon != null ? thirstIcon : (menu != null ? menu.iconThirst : null));

        UpdateState(hungerView, HungerRatio(), dead);
        UpdateState(thirstView, ThirstRatio(), dead);

        // Slot: bubble yang muncul dirapatkan dari kiri (hunger dulu, lalu thirst).
        int slot = 0;
        float lift = (followJumpHeight && jump != null) ? jump.Height : 0f;
        Animate(hungerView, ref slot, lift);
        Animate(thirstView, ref slot, lift);
    }

    // ---------- data ----------
    float HungerRatio()
    {
        if (pHunger != null) return pHunger.maxHunger > 0 ? (float)pHunger.CurrentHungerInt / pHunger.maxHunger : 1f;
        if (mHunger != null) return mHunger.maxHunger > 0 ? (float)mHunger.CurrentHungerInt / mHunger.maxHunger : 1f;
        return 1f;
    }

    float ThirstRatio()
    {
        if (pThirst != null) return pThirst.maxThirst > 0 ? (float)pThirst.CurrentThirstInt / pThirst.maxThirst : 1f;
        if (mThirst != null) return mThirst.maxThirst > 0 ? (float)mThirst.CurrentThirstInt / mThirst.maxThirst : 1f;
        return 1f;
    }

    // ---------- tampilan ----------
    void ApplySprite(Icon v, Sprite s)
    {
        if (v.icon == null || v.icon.sprite == s) return;
        if (s != null && s.texture != null) s.texture.filterMode = FilterMode.Point;
        v.icon.sprite = s;
    }

    void UpdateState(Icon v, float ratio, bool dead)
    {
        if (dead) { v.active = false; v.criticalNow = false; return; }
        if (!v.active && ratio < warnThreshold) v.active = true;
        else if (v.active && ratio >= warnThreshold + hysteresis) v.active = false;
        v.criticalNow = ratio < criticalThreshold;
    }

    static float Inv(float s) { return Mathf.Abs(s) < 0.0001f ? 1f : 1f / s; }

    void Animate(Icon v, ref int slot, float lift)
    {
        float target = (v.active && v.icon.sprite != null) ? 1f : 0f;
        v.shown = Mathf.MoveTowards(v.shown, target, fadeSpeed * Time.deltaTime);

        if (v.shown <= 0.001f) { v.bubble.enabled = false; v.icon.enabled = false; return; }
        v.bubble.enabled = true;
        v.icon.enabled = true;

        // ---- ukuran: ikon setinggi iconWorldSize, bubble = ikon + padding (persegi) ----
        Bounds ib = v.icon.sprite.bounds;
        float factor = iconWorldSize / Mathf.Max(0.0001f, ib.size.y);
        float iconW = ib.size.x * factor;
        float side = Mathf.Max(iconW, iconWorldSize) + bubblePadding * 2f;
        side = Mathf.Max(side, bubblePixelSize * 8f + 0.02f);   // jangan lebih kecil dari total border 9-slice

        v.iconTf.localScale = Vector3.one * factor;
        v.iconTf.localPosition = Vector3.zero;
        v.bubble.size = new Vector2(side, side);
        v.bubble.color = new Color(bubbleTint.r, bubbleTint.g, bubbleTint.b, bubbleTint.a * v.shown);

        // ---- posisi (dunia): slot dirapatkan, bob, lompatan ----
        float wantX = headOffset.x + slot * bubbleSpacing;
        if (target > 0f) slot++;
        v.slotX = v.shown <= 0.05f ? wantX : Mathf.Lerp(v.slotX, wantX, 12f * Time.deltaTime);

        float t = retroSteppedMotion ? Mathf.Floor(Time.time * 12f) / 12f : Time.time;
        float bob = Mathf.Sin(t * bobSpeed) * bobAmount;
        if (retroSteppedMotion) bob = Mathf.Round(bob / bubblePixelSize) * bubblePixelSize;

        float px = v.slotX, py = headOffset.y + bob + lift;
        if (retroSteppedMotion)
        {
            px = Mathf.Round(px / bubblePixelSize) * bubblePixelSize;
            py = Mathf.Round(py / bubblePixelSize) * bubblePixelSize;
        }
        v.tf.position = transform.position + new Vector3(px, py, 0f);

        // ---- skala: batalkan skala dunia pemilik, plus pop saat muncul ----
        Vector3 ls = transform.lossyScale;
        float pop = Mathf.Lerp(0.5f, 1f, Mathf.SmoothStep(0f, 1f, v.shown));
        v.tf.localScale = new Vector3(Inv(ls.x) * pop, Inv(ls.y) * pop, 1f);

        // ---- denyut ikon ----
        float speed = v.criticalNow ? criticalPulseSpeed : pulseSpeed;
        float pulse = Mathf.Lerp(pulseMinAlpha, 1f, 0.5f + 0.5f * Mathf.Sin(Time.time * speed));
        Color c = tint;
        c.a = tint.a * pulse * v.shown;
        v.icon.color = c;
    }
}