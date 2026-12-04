using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static UI_Style;

[System.Serializable]
public class ItemEntry
{
    public string name = "Item";
    [TextArea] public string desc = "Item description.";
    public Sprite icon;
    public Color color = new Color(1f, 0.62f, 0.27f);
    public string stats = "Damage 5  |  Range 60";
    public int price = 100;
}

/// <summary>
/// Top-right / bottom-right HUD + Backpack / Upgrade / Menu modal.
/// Styled to match the HTML "Game UI" (1200x675 canvas, Fredoka font, wooden panels).
/// Requires UI_Style.cs.
/// All three modal tabs share the same fixed window size (UI_Style.MainModalSize).
/// v3.5.24: tab Menu now has only two pages: Options (audio sliders via Audio_Manager) and
/// Log (finished runs from Run_Log, deletable; see Log_Page.cs).
/// v3.5.26: Quickbar = 4 dynamic slots from Player_Inventory (auto-assigned on pickup).
/// Keys 1-4 / click = use slot, Q = switch target (Player / Monkey); hotkeys live in Player_Inventory.
/// Target switch widget sits on top of the Quickbar (right-aligned): pixel keycap [Q] (same style as Interact_Prompt_UI)
/// + Player / Monkey icons (active = bright with colored border, inactive = dimmed). All clickable.
/// v3.5.27: Coins. Total comes from Coin_Wallet (permanent, PlayerPrefs).
/// Coin HUD: NO panel / background. Coin icon on the right, number on its left (right-aligned, grows leftward without limit).
/// Coin drops (Coin_Drop_Fx) fly straight to the coin icon (FlyToCoin), with their own SFX.
/// The HUD number is held (HoldCoinDisplay) until the flying icon arrives, while Coin_Wallet is saved right away.
/// The Backpack tab has a dedicated coin slot above the item grid (NOT counted in "used / total slots").
/// v3.5.28: Special events.
/// - Backpack: Perm_Fruit_Slot_UI.BuildSlots(...) is called right after the item grid and BEFORE the detail card
///   (slot "Permanent Fruits", NOT counted in "used / total slots"). When a permanent fruit is selected,
///   the detail card is Perm_Fruit_Slot_UI.BuildDetail(...) instead of the item detail card.
/// - IsOpen is now (modal open) OR (external lock). Secret_Shop_UI calls PushExternalLock() when it opens and PopExternalLock() when it closes,
///   so scripts that only read Menu_UI.IsOpen (Crate_Interaction, Combat_Aim_Fx, quickbar clicks) know a UI is open.
/// v3.5.29: Backpack item slots scaled by bagSlotScale; permanent fruit lock reset (Perm_Fruit_Slot_UI.ResetRun) in Awake / OnDestroy.
/// v3.5.30: Target switch redesigned. The [Q] keycap has its own size (keycapSize, independent of targetSwitchScale)
/// and each target (Player / Monkey) shows a text label next to its icon (showTargetLabels).
/// </summary>
public class Menu_UI : MonoBehaviour
{
    /// <summary>True kalau toggle Auto Fight aktif. Dibaca Monkey_Combat.</summary>
    public static bool AutoFight { get; private set; }

    [Header("General — assign Fredoka TMP asset")]
    public TMP_FontAsset font;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;

    [Header("Player Health")]
    public Player_Health playerHealth;

    [Header("Inventory & Hunger")]
    public Player_Inventory inventory;
    public Player_Hunger hunger;
    public Player_Thirst thirst;

    [Header("Upgrade")]
    public Upgrade_Manager upgradeManager;

    [Header("HUD Icons")]
    public Sprite iconBackpack;
    [UnityEngine.Serialization.FormerlySerializedAs("iconSkills")] public Sprite iconUpgrade;
    public Sprite iconMenu, iconAvatar, iconAutoOrbit;
    [Tooltip("Ikon X (close) untuk modal / backpack. Jika kosong, fallback ke karakter '✕'.")]
    public Sprite iconClose;

    [Header("Quickbar Icons")]
    [Tooltip("Base icon for an empty quickbar slot (optional).")]
    public Sprite iconSlotEmpty;

    [Header("Quickbar Target Switch (Q)")]
    [Tooltip("Player / Monkey icons in the target switch. Empty = letter P / M.")]
    public Sprite iconTargetPlayer, iconTargetMonkey;
    [Tooltip("Font for the Q keycap. Empty = Interact_Prompt_UI.pixelFont, then the general font.")]
    public TMP_FontAsset keycapFont;
    [Range(0.2f, 1.5f)] [Tooltip("Ukuran ikon Player / Monkey (1 = 30 px).")]
    public float targetSwitchScale = 0.7f;
    [Tooltip("Extra offset of the target switch (+x = right, +y = up). Default spot: on top of the Quickbar, right-aligned.")]
    public Vector2 targetSwitchOffset = Vector2.zero;
    [Tooltip("Gap between the Quickbar top and the target switch.")]
    public float targetSwitchGap = 3f;
    [Range(0f, 1f)] [Tooltip("Brightness of the inactive icon (lower = darker).")]
    public float inactiveIconBrightness = 0.35f;
    [Min(10f)] [Tooltip("Ukuran keycap Q (px). Terpisah dari Target Switch Scale.")]
    public float keycapSize = 24f;
    [Tooltip("Tampilkan teks Player / Monkey di samping ikon.")]
    public bool showTargetLabels = true;
    [Min(6f)] public float targetLabelSize = 11f;
    [Min(20f)] [Tooltip("Lebar area teks label (px).")]
    public float targetLabelWidth = 42f;
    [Min(0f)] public float targetLabelGap = 4f;

    [Header("Stat Bar Icons (optional — colored fallback if empty)")]
    public Sprite iconHealth;
    public Sprite iconHunger;
    public Sprite iconThirst;
    [Min(8f)] public float statIconSize = 16f;
    [Min(0f)] public float statIconGap = 6f;

    [Header("Stat Bar Icons X-Offset (Manual Adjust)")]
    [Tooltip("Geser ikon Health secara horizontal (+ = kanan, - = kiri)")]
    public float statIconOffsetHealth = 0f;
    [Tooltip("Geser ikon Hunger secara horizontal (+ = kanan, - = kiri)")]
    public float statIconOffsetHunger = 0f;
    [Tooltip("Geser ikon Thirst secara horizontal (+ = kanan, - = kiri)")]
    public float statIconOffsetThirst = 0f;

    [Header("Stat Bar Layout")]
    [Tooltip("Height of the lowest stat bar (Thirst) from the bottom of the screen. Raised so the Q target switch fits " +
             "on top of the Quickbar. Exp_UI follows automatically via StatusStackTop.")]
    public float statBarBaseY = 128f;
    [Tooltip("Jarak vertikal antar stat bar. Perkecil untuk mendekatkan bar, perbesar jika ikon bertumpuk.")]
    public float statBarSpacing = 6f;

    [Header("Auto Orbit Toggle")]
    [Tooltip("Posisi toggle Auto Orbit dari pojok KANAN BAWAH canvas (tepi kanan toggle). " +
             "Default -362 menyisakan ruang untuk ikon Cooldown_UI di samping kiri Quickbar. Makin negatif = makin ke kiri.")]
    public float autoOrbitToggleX = -362f;
    [Tooltip("Jarak toggle Auto Orbit dari bawah layar (+ = naik).")]
    public float autoOrbitToggleY = 16f;

    [Header("Menu Page Icons (v3.5.24: only Options and Log)")]
    public Sprite iconOptions;
    public Sprite iconLog;

    [Header("Coins — HUD (v3.5.27)")]
    [Tooltip("Ikon coin (HUD + slot coin di Backpack + tujuan terbang coin). Kosong = huruf $.")]
    public Sprite iconCoin;
    [Tooltip("Geser HUD coin dari posisi default (rata kanan dengan Top Bar, tepat di bawahnya). +x = kanan, +y = atas.")]
    public Vector2 coinBadgeOffset = Vector2.zero;
    [Tooltip("Ukuran ikon coin di HUD (px).")]
    [Min(8f)] public float coinIconSize = 22f;
    [Tooltip("Ukuran huruf angka coin.")]
    [Min(8f)] public float coinTextSize = 18f;
    [Tooltip("Jarak antara angka dan ikon coin.")]
    [Min(0f)] public float coinTextGap = 6f;

    [Header("Coins — Efek terbang ke ikon coin")]
    [Min(0.1f)] public float coinFlyTime = 0.45f;
    public float coinFlyArcHeight = 30f;
    [Range(1.1f, 2.5f)] [Tooltip("Seberapa besar ikon coin 'membal' saat coin tiba.")]
    public float coinIconPunchScale = 1.5f;

    [Header("Coins — SFX (saat coin tiba di ikon)")]
    public AudioClip coinSfx;
    [Range(0f, 1f)] public float coinSfxVolume = 1f;
    [Range(0.5f, 2f)] public float coinSfxPitch = 1f;
    [Range(0f, 0.3f)] public float coinSfxPitchRandom = 0.05f;

    [Header("Item Pickup Effect")]
    [Min(0.1f)] public float pickupFlyTime = 0.5f;
    public float pickupArcHeight = 30f;
    [Range(0.2f, 1f)] public float pickupEndScale = 0.6f;
    [Range(1.1f, 2f)] public float backpackPunchScale = 1.5f;

    [Header("Pickup SFX")]
    public AudioClip pickupSfx;
    [Range(0f, 1f)] public float pickupSfxVolume = 1f;
    [Range(0.5f, 2f)] public float pickupSfxPitch = 1f;
    [Range(0f, 0.3f)] public float pickupSfxPitchRandom = 0.06f;

    [Header("Feed Monkey")]
    public bool closeMenuOnFeed = true;

    [Header("Backpack Layout")]
    [Range(0.5f, 1f)] [Tooltip("Skala ukuran slot item biasa di tab Backpack (1 = penuh lebar 4 kolom). Kecilkan supaya kartu detail muat saat ada Permanent Fruits.")]
    public float bagSlotScale = 0.8f;

    // ---------- sizes (from CSS) ----------
    const float StatBarW = 182f, StatBarH = 14.4f;
    const float QuickW = 250f, QuickH = 70f;
    const float TopH = 58f;            // modal header height
    const float BodyPad = 14f;
    const int BagCols = 4;
    const float CoinHudW = 600f;       // lebar area transparan HUD coin (angka memanjang ke kiri di dalamnya)

    // content width inside the uniform modal window (440 - 28 = 412)
    static float BodyW { get { return MainModalSize.x - BodyPad * 2f; } }

    enum Tab { Backpack, Upgrade, Menu }
    Tab tab = Tab.Backpack;
    int selectedSlot = -1;
    Item_Data selectedPerm;            // v3.5.28: buah permanen yang dipilih (null = detail item biasa)
    string menuPage = null;

    // names of the menu pages (v3.5.24)
    const string PageOptions = "Options";
    const string PageLog = "Log";

    // v3.5.28: IsOpen = modal Menu_UI terbuka ATAU ada UI lain (toko) yang mengunci lewat PushExternalLock().
    static bool modalOpen;
    static int externalLocks;

    /// <summary>True kalau modal Menu_UI terbuka atau UI lain (mis. Secret_Shop_UI) sedang mengunci input game.</summary>
    public static bool IsOpen { get { return modalOpen || externalLocks > 0; } }

    /// <summary>
    /// Dipanggil UI lain saat terbuka (mis. Secret_Shop_UI.Open). WAJIB dipasangkan dengan PopExternalLock() saat tertutup.
    /// </summary>
    public static void PushExternalLock() { externalLocks++; }

    /// <summary>Lepas satu kunci dari PushExternalLock(). Aman dipanggil berlebih (tidak pernah di bawah 0).</summary>
    public static void PopExternalLock() { externalLocks = Mathf.Max(0, externalLocks - 1); }

    public static Menu_UI Instance { get; private set; }
    public float StatBarWidth { get { return StatBarW; } }
    public float StatusStackTop { get { return statBarBaseY + 3f * StatBarH + 2f * statBarSpacing; } }

    RectTransform canvasRt, modal, winRt, content;
    CanvasGroup modalGroup;
    readonly List<UITabButton> tabButtons = new List<UITabButton>();

    RectTransform backpackBtn, backpackIcon;
    float punchStart = -10f;

    // coins (v3.5.27)
    RectTransform coinIconRt;
    TextMeshProUGUI coinBadgeText;
    float coinPunchStart = -10f;
    int coinDisplayHold;                       // coin yang sudah masuk wallet tapi ikonnya belum tiba di HUD
    System.Action<int, int> coinListener;

    /// <summary>Angka coin yang tampil di HUD (total wallet dikurangi coin yang ikonnya masih terbang).</summary>
    int DisplayedCoins { get { return Mathf.Max(0, Coin_Wallet.Total - coinDisplayHold); } }

    Sprite barGradientSprite;

    class QuickSlotView
    {
        public GameObject baseVisual; public Image itemIcon; public TextMeshProUGUI count;
        public System.Action<Color> setBorder;
    }
    readonly QuickSlotView[] quickViews = new QuickSlotView[Player_Inventory.QuickSlotCount];
    float nextQuickRefresh;

    // target switch widget (Q + Player / Monkey)
    class TargetIconView
    {
        public Image icon;
        public TextMeshProUGUI letter, label;
        public System.Action<Color, Color> setColors;
    }
    TargetIconView targetPlayerView, targetMonkeyView;
    RectTransform keycapRt;
    Sprite keycapSprite;
    float keyPunchStart = -10f;
    bool lastTargetMonkey;

    // keycap palette (same as Interact_Prompt_UI)
    static readonly Color kOutline = new Color(18 / 255f, 16 / 255f, 28 / 255f);
    static readonly Color kKeyBg   = new Color(255 / 255f, 248 / 255f, 231 / 255f);
    static readonly Color kKeyLight = Color.white;
    static readonly Color kKeyLip  = new Color(184 / 255f, 164 / 255f, 136 / 255f);
    static readonly Color kKeyText = new Color(34 / 255f, 28 / 255f, 46 / 255f);

    UnityAction<int, int> healthListener, hungerListener, thirstListener;
    UnityAction deathListener;
    System.Action inventoryListener;
    System.Action<Player_Inventory.QuickTarget> quickTargetListener;
    System.Action<Upgrade_Data, int> upgradeListener;

    bool playerDead = false;
    RectTransform hpFill, hungerFill, thirstFill;

    // ---------- local helpers ----------
    TextMeshProUGUI T(Transform p, string s, float size, Color c,
                      TextAlignmentOptions a = TextAlignmentOptions.Center, bool bold = true,
                      float spacing = 1.5f, float line = 0f)
    { return Txt(p, font, s, size, c, a, bold, spacing, line); }

    HorizontalLayoutGroup HL(GameObject go, float spacing, int pad, TextAnchor a = TextAnchor.MiddleCenter)
    {
        var h = go.AddComponent<HorizontalLayoutGroup>();
        h.spacing = spacing; h.padding = new RectOffset(pad, pad, pad, pad); h.childAlignment = a;
        h.childControlWidth = h.childControlHeight = false;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        return h;
    }

    Image Ico(Transform parent, Sprite s, string letter, float pad, float letterSize, Color c)
    {
        if (s != null)
        {
            if (s.texture != null) s.texture.filterMode = FilterMode.Point;
            var r = R("Icon", parent); Stretch(r, pad, pad, pad, pad);
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = s; i.preserveAspect = true; i.raycastTarget = false;
            return i;
        }
        if (!string.IsNullOrEmpty(letter))
            T(parent, letter, letterSize, c);
        return null;
    }

    void Awake()
    {
        Instance = this;
        Perm_Fruit_Slot_UI.ResetRun();   // v3.5.29: run baru = buah permanen belum terkunci
    }

    void Start()
    {
        BuildCanvas();
        BuildTopBar();
        BuildCoinHud();
        BuildBottomRight();
        BuildModal();
        modal.gameObject.SetActive(false);
        ConnectHealth();
        ConnectSurvival();
        ConnectUpgrades();
        ConnectCoins();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (keycapSprite != null) { Destroy(keycapSprite.texture); Destroy(keycapSprite); }
        modalOpen = false;
        externalLocks = 0;   // static bertahan antar scene: reset supaya tidak ada kunci yatim
        Perm_Fruit_Slot_UI.ResetRun();   // v3.5.29
        DisconnectHealth(); DisconnectSurvival(); DisconnectUpgrades(); DisconnectCoins();
    }

    void BuildCanvas()
    {
        canvasRt = MakeCanvas(transform, "MenuCanvas", 40, uiScale);
    }

    // =====================================================
    // data connections
    // =====================================================
    void ConnectHealth()
    {
        if (playerHealth == null) playerHealth = FindFirstObjectByType<Player_Health>();
        if (playerHealth == null) { Debug.LogWarning("[Menu_UI] Player_Health not found."); return; }
        healthListener = OnHealthChanged;
        deathListener = OnPlayerDied;
        playerHealth.onHealthChanged.AddListener(healthListener);
        playerHealth.onDied.AddListener(deathListener);
        playerDead = playerHealth.IsDead;
        OnHealthChanged(playerHealth.CurrentHealth, playerHealth.maxHealth);
    }
    void DisconnectHealth()
    {
        if (playerHealth == null) return;
        if (healthListener != null) playerHealth.onHealthChanged.RemoveListener(healthListener);
        if (deathListener != null) playerHealth.onDied.RemoveListener(deathListener);
    }
    void OnHealthChanged(int current, int max)
    {
        SetFill(hpFill, max > 0 ? Mathf.Clamp01((float)current / max) : 0f);
        RefreshQuickSlots();
    }
    void OnPlayerDied()
    {
        playerDead = true; SetFill(hpFill, 0f);
        if (modal != null && modal.gameObject.activeSelf) CloseModal();
    }

    void ConnectSurvival()
    {
        if (hunger == null) hunger = FindFirstObjectByType<Player_Hunger>();
        if (thirst == null) thirst = FindFirstObjectByType<Player_Thirst>();
        if (inventory == null) inventory = FindFirstObjectByType<Player_Inventory>();

        if (hunger != null)
        {
            hungerListener = OnHungerChanged;
            hunger.onHungerChanged.AddListener(hungerListener);
            OnHungerChanged(hunger.CurrentHungerInt, hunger.maxHunger);
        }
        if (thirst != null)
        {
            thirstListener = OnThirstChanged;
            thirst.onThirstChanged.AddListener(thirstListener);
            OnThirstChanged(thirst.CurrentThirstInt, thirst.maxThirst);
        }
        if (inventory != null)
        {
            inventoryListener = OnInventoryChanged;
            inventory.Changed += inventoryListener;
            quickTargetListener = t => RefreshQuickSlots();
            inventory.QuickTargetChanged += quickTargetListener;
        }
        RefreshQuickSlots();
    }
    void DisconnectSurvival()
    {
        if (hunger != null && hungerListener != null) hunger.onHungerChanged.RemoveListener(hungerListener);
        if (thirst != null && thirstListener != null) thirst.onThirstChanged.RemoveListener(thirstListener);
        if (inventory != null && inventoryListener != null) inventory.Changed -= inventoryListener;
        if (inventory != null && quickTargetListener != null) inventory.QuickTargetChanged -= quickTargetListener;
    }
    void OnHungerChanged(int cur, int max)
    {
        if (hungerFill == null) return;
        SetFill(hungerFill, max > 0 ? (float)cur / max : 0f);
        RefreshQuickSlots();
    }
    void OnThirstChanged(int cur, int max)
    {
        if (thirstFill == null) return;
        SetFill(thirstFill, max > 0 ? (float)cur / max : 0f);
        RefreshQuickSlots();
    }
    void OnInventoryChanged()
    {
        RefreshQuickSlots();
        if (modal != null && modal.gameObject.activeSelf) Refresh();
    }

    void ConnectUpgrades()
    {
        if (upgradeManager == null) upgradeManager = FindFirstObjectByType<Upgrade_Manager>();
        if (upgradeManager == null) return;
        upgradeListener = OnUpgradeApplied;
        upgradeManager.Applied += upgradeListener;
    }
    void DisconnectUpgrades()
    {
        if (upgradeManager != null && upgradeListener != null) upgradeManager.Applied -= upgradeListener;
    }
    void OnUpgradeApplied(Upgrade_Data d, int stack)
    {
        if (modal != null && modal.gameObject.activeSelf && tab == Tab.Upgrade) Refresh();
    }

    // =====================================================
    // Coins (v3.5.27): Coin_Wallet -> HUD (tanpa panel) + slot khusus di Backpack
    // =====================================================
    void ConnectCoins()
    {
        coinListener = OnCoinsChanged;
        Coin_Wallet.Changed += coinListener;
        UpdateCoinBadge();
    }
    void DisconnectCoins()
    {
        if (coinListener != null) Coin_Wallet.Changed -= coinListener;
    }
    void OnCoinsChanged(int total, int delta)
    {
        UpdateCoinBadge();
        // Kalau ada coin yang masih terbang, punch-nya menunggu ikon tiba (lihat ReleaseCoinDisplay).
        if (delta > 0 && coinDisplayHold == 0) coinPunchStart = Time.unscaledTime;
        if (modal != null && modal.gameObject.activeSelf && tab == Tab.Backpack) Refresh();
    }
    void UpdateCoinBadge()
    {
        if (coinBadgeText != null) coinBadgeText.text = FormatCoins(DisplayedCoins);
    }
    static string FormatCoins(int n)
    {
        return n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Tahan angka HUD sebesar amount. Panggil SEBELUM Coin_Wallet.Add, sebelum ikon coin dilepas.
    /// Angka naik saat ikon coin tiba (FlyToCoin). Wallet sendiri langsung tersimpan.
    /// </summary>
    public void HoldCoinDisplay(int amount)
    {
        if (amount > 0) coinDisplayHold += amount;
    }

    void ReleaseCoinDisplay(int amount)
    {
        coinDisplayHold = Mathf.Max(0, coinDisplayHold - Mathf.Max(0, amount));
        UpdateCoinBadge();
        if (modal != null && modal.gameObject.activeSelf && tab == Tab.Backpack) Refresh();
    }

    // HUD coin TANPA panel / background: ikon di kanan, angka di kiri ikon (rata kanan).
    // Rata kanan dengan Top Bar, tepat di bawahnya. Angka memanjang ke kiri tanpa batas.
    void BuildCoinHud()
    {
        float h = Mathf.Max(coinIconSize, coinTextSize * 1.4f);

        var root = R("CoinHud", canvasRt);
        Place(root, TR, TR, new Vector2(-16f, -80f) + coinBadgeOffset, new Vector2(CoinHudW, h));

        // ikon (pivot di tengah supaya punch membesar dari tengah)
        coinIconRt = R("CoinIcon", root);
        coinIconRt.anchorMin = coinIconRt.anchorMax = new Vector2(1f, 0.5f);
        coinIconRt.pivot = new Vector2(0.5f, 0.5f);
        coinIconRt.anchoredPosition = new Vector2(-coinIconSize * 0.5f, 0f);
        coinIconRt.sizeDelta = new Vector2(coinIconSize, coinIconSize);
        Ico(coinIconRt, iconCoin, "$", 0f, coinIconSize * 0.8f, cGold);

       // angka (rata kanan, tepat di kiri ikon)
        coinBadgeText = T(root, FormatCoins(DisplayedCoins), coinTextSize, Color.white, TextAlignmentOptions.Right, true, 1f);
        Place(coinBadgeText.rectTransform, MR, MR,
            new Vector2(-(coinIconSize + coinTextGap), 0f),
            new Vector2(CoinHudW - coinIconSize - coinTextGap, h));
        coinBadgeText.raycastTarget = false;

        coinBadgeText.fontStyle = FontStyles.Bold;

        // outline hitam tipis
        coinBadgeText.outlineColor = new Color32(0, 0, 0, 255);
        coinBadgeText.outlineWidth = 0.36f;

        // huruf putih ditebalkan (ini yang bikin angka tampak gemuk seperti di gambar)
        var mat = coinBadgeText.fontMaterial;   // instance sendiri, tidak mempengaruhi teks lain
        mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.5f);
    }

    // Slot coin di tab Backpack: TIDAK dihitung di "used / total slots".
    void BuildCoinSlot()
    {
        var row = Box(content, "CoinSlot", W(0.05f), W(0.09f), 8);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;

        var ico = Box(row.transform, "Ico", W(0.07f), Color.clear, 6);
        Place(ico.rectTransform, ML, ML, new Vector2(10f, 0f), new Vector2(34f, 34f));
        Ico(ico.transform, iconCoin, "$", 6f, 18f, cGold);

        int run = Mathf.Max(0, Coin_Wallet.RunEarned - coinDisplayHold);
        string label = "Coins" + (run > 0 ? "  <size=11><color=#bea078>+" + FormatCoins(run) + " this run</color></size>" : "");
        var nm = T(row.transform, label, 13f, cText, TextAlignmentOptions.Left);
        Place(nm.rectTransform, ML, ML, new Vector2(54f, 0f), new Vector2(190f, 20f));

        var amt = T(row.transform, FormatCoins(DisplayedCoins), 16f, cGold, TextAlignmentOptions.Right);
        Place(amt.rectTransform, MR, MR, new Vector2(-14f, 0f), new Vector2(120f, 24f));
    }

    void SetFill(RectTransform fill, float ratio)
    {
        if (fill == null) return;
        fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
    }

    // =====================================================
    // Top bar (B / U / M)
    // =====================================================
    void BuildTopBar()
    {
        var bar = Glass(canvasRt, "TopBar", 8).rectTransform;
        // Avatar dihilangkan, lebar bar disesuaikan agar pas untuk 3 tombol
        Place(bar, TR, TR, new Vector2(-16f, -16f), new Vector2(164f, 58f));
        HL(bar.gameObject, 8, 8);

        AddHud(bar, iconBackpack, "B", Tab.Backpack);
        AddHud(bar, iconUpgrade, "U", Tab.Upgrade);
        AddHud(bar, iconMenu, "M", Tab.Menu);
    }

    void AddHud(Transform parent, Sprite s, string letter, Tab target)
    {
        var b = Box(parent, target + "Btn", W(0.06f), W(0.10f), 6);
        b.rectTransform.sizeDelta = new Vector2(44f, 44f);
        var icon = R("Ico", b.transform); Stretch(icon);
        if (target == Tab.Backpack) { backpackBtn = b.rectTransform; backpackIcon = icon; }

        Ico(icon, s, letter, 4f, 20f, cText);

        Hoverable(b, W(0.12f), W(0.20f), 0.95f);
        Click(b, () => OpenModal(target));
    }

    // =====================================================
    // Quickbar + auto orbit toggle + stat bars
    // =====================================================
    void BuildBottomRight()
    {
        // Inisialisasi tekstur gradient untuk ujung bar
        barGradientSprite = CreateRightEdgeGradient();

        BuildStatBars();

        var qb = Glass(canvasRt, "Quickbar", 8).rectTransform;
        Place(qb, BR, BR, new Vector2(-16f, 16f), new Vector2(QuickW, QuickH));
        HL(qb.gameObject, 6, 8);

        // 4 dynamic slots, filled by Player_Inventory (auto-assigned on pickup)
        for (int i = 0; i < quickViews.Length; i++)
            quickViews[i] = MakeSlot(qb, iconSlotEmpty, "", (i + 1).ToString(), i);

        BuildTargetSwitch();

        // Toggle Cam Lock dihapus. Tinggal Auto Orbit, digeser ke kiri supaya ada ruang
        // untuk ikon Cooldown_UI di samping kiri Quickbar (atur lewat autoOrbitToggleX / Y).
        var stack = R("CamStack", canvasRt);
        Place(stack, BR, BR, new Vector2(autoOrbitToggleX, autoOrbitToggleY), new Vector2(102f, 34f));
        MakeToggle(stack, 0f, iconAutoOrbit, "A", AutoFight, on => AutoFight = on);                         // bawah (seperti sebelumnya)
    }

    void BuildStatBars()
    {
        float step = StatBarH + statBarSpacing;

        thirstFill = BuildStatBar("ThirstBar", cBlue, statBarBaseY, iconThirst, statIconOffsetThirst);
        hungerFill = BuildStatBar("HungerBar", cOrange, statBarBaseY + step, iconHunger, statIconOffsetHunger);
        hpFill = BuildStatBar("HealthBar", cRed, statBarBaseY + 2f * step, iconHealth, statIconOffsetHealth);
    }

    RectTransform BuildStatBar(string objName, Color fillColor, float y, Sprite icon, float xOffset)
    {
        var bar = Box(canvasRt, objName, cOutline, Color.clear, 6);
        Place(bar.rectTransform, BR, BR, new Vector2(-16f, y), new Vector2(StatBarW, StatBarH));

        var f = Box(bar.transform, "Fill", fillColor, Color.clear, 4);
        Stretch(f.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);

        // Gradient subtle di ujung kanan isi bar
        var gradRt = R("RightGradient", f.transform);
        gradRt.anchorMin = new Vector2(1f, 0f);
        gradRt.anchorMax = new Vector2(1f, 1f);
        gradRt.pivot = new Vector2(1f, 0.5f);
        gradRt.anchoredPosition = Vector2.zero;
        gradRt.sizeDelta = new Vector2(24f, 0f); // Lebar gradient 24px

        var gradImg = gradRt.gameObject.AddComponent<Image>();
        gradImg.sprite = barGradientSprite;
        gradImg.raycastTarget = false;

        if (statIconSize > 0)
        {
            var iconRt = R("StatIcon", bar.transform);
            Place(iconRt, ML, MR, new Vector2(-statIconGap + xOffset, 0f), new Vector2(statIconSize, statIconSize));

            var iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.raycastTarget = false;

            if (icon != null)
            {
                if (icon.texture != null) icon.texture.filterMode = FilterMode.Point;
                iconImg.sprite = icon;
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
            }
            else
            {
                iconImg.color = fillColor;
            }
        }

        return f.rectTransform;
    }

    // Fungsi helper untuk membuat tekstur gradient
    Sprite CreateRightEdgeGradient()
    {
        int width = 64;
        int height = 1;
        Texture2D tex = new Texture2D(width, height);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        for (int x = 0; x < width; x++)
        {
            // Alpha naik perlahan dari 0 (transparan) ke ~0.45 (hitam gelap) di ujung kanan
            float alpha = (float)x / (width - 1);
            Color color = new Color(0f, 0f, 0f, alpha * 0.45f);
            tex.SetPixel(x, 0, color);
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));
    }

    QuickSlotView MakeSlot(Transform parent, Sprite s, string letter, string num, int index)
    {
        var slot = Box(parent, "Slot" + num, W(0.06f), W(0.10f), 6);
        slot.rectTransform.sizeDelta = new Vector2(54f, 54f);
        var v = new QuickSlotView();

        var baseRt = R("Base", slot.transform); Stretch(baseRt);
        Ico(baseRt, s, letter, 10, 22, cTextDim);
        v.baseVisual = baseRt.gameObject;

        var ir = R("ItemIcon", slot.transform); Stretch(ir, 10, 10, 10, 10);
        v.itemIcon = ir.gameObject.AddComponent<Image>();
        v.itemIcon.preserveAspect = true; v.itemIcon.raycastTarget = false;
        ir.gameObject.SetActive(false);

        var k = T(slot.transform, num, 11f, cTextMute, TextAlignmentOptions.TopLeft);
        Stretch(k.rectTransform, 5, 0, 0, 3);
        v.count = T(slot.transform, "", 11f, cTextDim, TextAlignmentOptions.BottomRight);
        Stretch(v.count.rectTransform, 0, 2, 5, 0);

        var hv = Hoverable(slot, W(0.12f), cAccent, 0.95f);
        v.setBorder = c => hv.SetColors(W(0.06f), W(0.12f), c, cAccent);

        int idx = index;
        Click(slot, () => { if (inventory != null && !playerDead && !IsOpen) inventory.UseQuickSlot(idx); });
        return v;
    }

    void RefreshQuickSlots()
    {
        bool monkey = inventory != null && inventory.quickTarget == Player_Inventory.QuickTarget.Monkey;
        for (int i = 0; i < quickViews.Length; i++) UpdateQuickSlot(quickViews[i], i, monkey);

        if (monkey != lastTargetMonkey) { lastTargetMonkey = monkey; keyPunchStart = Time.unscaledTime; }
        UpdateTargetIcon(targetPlayerView, !monkey, cGreen);
        UpdateTargetIcon(targetMonkeyView, monkey, cOrange);
    }

    // =====================================================
    // Target switch: [Q] [Player] [Monkey]
    // v3.5.30: keycap Q punya ukuran sendiri (keycapSize), tiap target punya label teks.
    // =====================================================
    // base sizes (icon at targetSwitchScale = 1)
    const float TargetIconSize = 30f, SwitchPad = 6f, SwitchGap = 5f;
    float SwS { get { return Mathf.Max(0.1f, targetSwitchScale); } }

    void BuildTargetSwitch()
    {
        float iconPx = TargetIconSize * SwS;
        float boxH = Mathf.Max(keycapSize, iconPx + 4f);
        float boxW = 4f + iconPx + (showTargetLabels ? targetLabelGap + targetLabelWidth : 4f);

        float w = SwitchPad * 2f + keycapSize + boxW * 2f + SwitchGap * 2f;
        float h = boxH + SwitchPad * 2f;

        // on top of the Quickbar, right edges aligned (pivot = bottom-right)
        float x = -16f;
        float y = 16f + QuickH + targetSwitchGap;

        var panel = Glass(canvasRt, "TargetSwitch", 6).rectTransform;
        Place(panel, BR, BR, new Vector2(x, y) + targetSwitchOffset, new Vector2(w, h));
        HL(panel.gameObject, SwitchGap, Mathf.RoundToInt(SwitchPad));

        BuildKeycap(panel, "Q");
        targetPlayerView = BuildTargetIcon(panel, iconTargetPlayer, "P", "Player", Player_Inventory.QuickTarget.Player, boxW, boxH, iconPx);
        targetMonkeyView = BuildTargetIcon(panel, iconTargetMonkey, "M", "Monkey", Player_Inventory.QuickTarget.Monkey, boxW, boxH, iconPx);

        lastTargetMonkey = inventory != null && inventory.quickTarget == Player_Inventory.QuickTarget.Monkey;
    }

    // Pixel keycap, same look as Interact_Prompt_UI's [E]. Size = keycapSize (independent of targetSwitchScale).
    void BuildKeycap(Transform parent, string key)
    {
        if (keycapSprite == null) keycapSprite = CreateKeycapSprite();

        keycapRt = R("KeycapQ", parent);
        keycapRt.sizeDelta = new Vector2(keycapSize, keycapSize);
        var img = keycapRt.gameObject.AddComponent<Image>();
        img.sprite = keycapSprite;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 0.35f * 34f / keycapSize;   // E uses 0.35 at 34 px; keeps the border proportional
        img.color = Color.white;
        img.raycastTarget = true;

        TMP_FontAsset f = keycapFont;
        if (f == null)
        {
            var prompt = FindFirstObjectByType<Interact_Prompt_UI>();
            if (prompt != null) f = prompt.pixelFont;
        }

        var trt = R("Text", keycapRt);
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(0f, keycapSize * 0.08f);    // sit on the top face, above the 3D lip
        trt.offsetMax = Vector2.zero;
        var t = trt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = key;
        t.fontSize = keycapSize * 0.5f;
        t.color = kKeyText;
        t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold;
        t.raycastTarget = false;
        if (f != null) t.font = f; else if (font != null) t.font = font;

        Click(img, () => { if (inventory != null && !playerDead && !IsOpen) inventory.ToggleQuickTarget(); });
    }

    TargetIconView BuildTargetIcon(Transform parent, Sprite s, string letter, string label,
                                   Player_Inventory.QuickTarget target, float boxW, float boxH, float iconPx)
    {
        var box = Box(parent, "Target" + target, W(0.05f), W(0.10f), 6);
        box.rectTransform.sizeDelta = new Vector2(boxW, boxH);
        var v = new TargetIconView();

        // ikon di kiri
        if (s != null)
        {
            if (s.texture != null) s.texture.filterMode = FilterMode.Point;
            var r = R("Icon", box.transform);
            Place(r, ML, ML, new Vector2(4f, 0f), new Vector2(iconPx, iconPx));
            v.icon = r.gameObject.AddComponent<Image>();
            v.icon.sprite = s; v.icon.preserveAspect = true; v.icon.raycastTarget = false;
        }
        else if (!showTargetLabels)
        {
            v.letter = T(box.transform, letter, 14f * SwS, cText);
        }

       // teks Player / Monkey di kanan ikon, rata tengah
        if (showTargetLabels)
        {
            float lx = 4f + (s != null ? iconPx + targetLabelGap : 0f);
            float lw = boxW - lx - 4f;   // lebar sisa di kanan ikon (sisakan 4 px padding kanan)

            v.label = T(box.transform, label, targetLabelSize, cText, TextAlignmentOptions.Center, true, 1f);
            Place(v.label.rectTransform, ML, ML, new Vector2(lx, 0f), new Vector2(lw, boxH));
            v.label.raycastTarget = false;

            v.label.textWrappingMode = TextWrappingModes.NoWrap;
            v.label.overflowMode = TextOverflowModes.Overflow;
            v.label.enableAutoSizing = true;
            v.label.fontSizeMax = targetLabelSize;
            v.label.fontSizeMin = targetLabelSize * 0.7f;
        }

        var hv = Hoverable(box, W(0.12f), cAccent, 0.95f);
        v.setColors = (fill, border) => hv.SetColors(fill, fill, border, border);

        Click(box, () => { if (inventory != null && !playerDead && !IsOpen) inventory.SetQuickTarget(target); });
        return v;
    }

    void UpdateTargetIcon(TargetIconView v, bool active, Color tc)
    {
        if (v == null) return;
        float b = inactiveIconBrightness;
        Color iconCol = active ? Color.white : new Color(b, b, b, 0.85f);
        Color textCol = active ? tc : new Color(tc.r * b, tc.g * b, tc.b * b, 0.85f);
        if (v.icon != null) v.icon.color = iconCol;
        if (v.letter != null) v.letter.color = textCol;
        if (v.label != null) v.label.color = textCol;

        if (v.setColors != null)
        {
            if (active) v.setColors(new Color(tc.r, tc.g, tc.b, 0.18f), new Color(tc.r, tc.g, tc.b, 0.9f));
            else v.setColors(new Color(0f, 0f, 0f, 0.25f), W(0.08f));
        }
    }

    // 9x9 chamfered pixel bevel (copy of Interact_Prompt_UI.CreatePixelBevelSprite, keycap colors, lip 2 px)
    static Sprite CreateKeycapSprite()
    {
        const int size = 9;
        const int lip = 2;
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
                if (border) { tex.SetPixel(x, y, kOutline); continue; }

                if (y >= 1 && y <= lip) { tex.SetPixel(x, y, kKeyLip); continue; }
                if (y == size - 2 || x == 1) { tex.SetPixel(x, y, kKeyLight); continue; }
                tex.SetPixel(x, y, kKeyBg);
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(4, 4, 4, 4));
    }

    void UpdateQuickSlot(QuickSlotView v, int index, bool monkey)
    {
        if (v == null) return;
        Item_Data pick = inventory != null ? inventory.GetQuickItem(index) : null;
        bool usable = pick != null && inventory.CanUseQuickSlot(index);

        bool show = pick != null && pick.icon != null;
        v.itemIcon.gameObject.SetActive(show);
        v.baseVisual.SetActive(pick == null);
        if (show) { v.itemIcon.sprite = pick.icon; v.itemIcon.color = usable ? Color.white : new Color(1, 1, 1, .45f); }
        v.count.text = pick != null ? "×" + inventory.CountOf(pick) : "";

        // border color follows the target (green = Player, orange = Monkey)
        Color tc = monkey ? cOrange : cGreen;
        if (v.setBorder != null) v.setBorder(new Color(tc.r, tc.g, tc.b, pick != null ? 0.65f : 0.30f));
    }

    // .cam-toggle
    void MakeToggle(RectTransform parent, float y, Sprite s, string letter, bool on, System.Action<bool> onChanged = null)
    {
        Color offFill = Hex(10, 13, 20, 0.55f), onFill = Hex(74, 222, 128, 0.10f);
        var img = Box(parent, "Toggle", offFill, W(0.10f), 6);
        Place(img.rectTransform, TL, TL, new Vector2(0f, -y), new Vector2(102f, 34f));

        var ic = R("Ico", img.transform);
        Place(ic, ML, ML, new Vector2(10f, 0f), new Vector2(20f, 20f));
        Image icoImg = null; TextMeshProUGUI icoTxt = null;
        if (s != null)
        {
            if (s.texture != null) s.texture.filterMode = FilterMode.Point;
            icoImg = ic.gameObject.AddComponent<Image>(); icoImg.sprite = s; icoImg.preserveAspect = true; icoImg.raycastTarget = false;
        }
        else icoTxt = T(ic, letter, 13f, cTextMute);

        var txt = T(img.transform, "", 12f, cTextMute, TextAlignmentOptions.Right, true, 4f);
        Stretch(txt.rectTransform, 0, 0, 10, 0);

        var hv = Hoverable(img, offFill, W(0.22f), 1f);
        System.Action apply = () =>
        {
            Color fN = on ? onFill : offFill;
            hv.SetColors(fN, fN, on ? cGreen : W(0.10f), on ? cGreen : W(0.22f));
            txt.text = on ? "ON" : "OFF";
            Color c = on ? cGreen : cTextMute;
            txt.color = c;
            if (icoTxt != null) icoTxt.color = c;
            if (icoImg != null) icoImg.color = c;
        };
        apply();
        Click(img, () => { on = !on; apply(); if (onChanged != null) onChanged(on); });
    }

    // =====================================================
    // Modal (.menu-window)
    // =====================================================
    void BuildModal()
    {
        var bd = R("Backdrop", canvasRt); Stretch(bd);
        var bdImg = bd.gameObject.AddComponent<Image>();
        bdImg.color = cBackdrop; bdImg.raycastTarget = true;
        var bdBtn = bd.gameObject.AddComponent<Button>();
        bdBtn.transition = Selectable.Transition.None;
        bdBtn.navigation = new Navigation { mode = Navigation.Mode.None };
        bdBtn.onClick.AddListener(CloseModal);
        modal = bd;
        modalGroup = bd.gameObject.AddComponent<CanvasGroup>();

        var win = MainModalPanel(bd, "Window", 10);
        winRt = win.rectTransform;
        win.raycastTarget = true;
        var wb = win.gameObject.AddComponent<Button>();
        wb.transition = Selectable.Transition.None;
        wb.navigation = new Navigation { mode = Navigation.Mode.None };

        var header = R("Header", win.transform);
        PlaceA(header, TL, TR, TC, Vector2.zero, new Vector2(0f, TopH));
        var hbg = header.gameObject.AddComponent<Image>();
        hbg.color = Hex(58, 34, 22, 0.30f); hbg.raycastTarget = false;
        var line = R("Line", header);
        PlaceA(line, BL, BR, BC, Vector2.zero, new Vector2(0f, 1f));
        var li = line.gameObject.AddComponent<Image>(); li.color = cOutline; li.raycastTarget = false;

        float[] tabW = { 86f, 80f, 64f };
        float tabH = 34f;
        float tabsW = tabW[0] + tabW[1] + tabW[2] + 2f * TabButtonSpacing;
        var tabs = R("Tabs", header);
        Place(tabs, ML, ML, new Vector2(BodyPad, 0f), new Vector2(tabsW, tabH));
        HL(tabs.gameObject, TabButtonSpacing, 0, TextAnchor.MiddleLeft);

        string[] names = { "Backpack", "Upgrade", "Menu" };
        tabButtons.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var tb = TabButton(tabs, "Tab" + names[i], names[i], font,
                () => { tab = (Tab)idx; menuPage = null; Refresh(); },
                new Vector2(tabW[i], tabH));
            tabButtons.Add(tb);
        }

        var close = Box(header, "Close", cTabInactiveFill, cOutline, 6, 2);
        Place(close.rectTransform, MR, MR, new Vector2(-BodyPad, 0f), new Vector2(30f, 30f));
        var ch = Hoverable(close, cTabHoverFill, cAccent, 0.95f);

        // Ikon close: pakai sprite iconClose jika ada, fallback ke teks "✕".
        if (iconClose != null)
        {
            if (iconClose.texture != null) iconClose.texture.filterMode = FilterMode.Point;
            var crt = R("Ico", close.transform);
            Stretch(crt, 7f, 7f, 7f, 7f);
            var cImg = crt.gameObject.AddComponent<Image>();
            cImg.sprite = iconClose;
            cImg.preserveAspect = true;
            cImg.raycastTarget = false;
            cImg.color = cTextDim;
        }
        else
        {
            var cx = T(close.transform, "✕", 17f, cTextDim, TextAlignmentOptions.Center, false);
            ch.SetLabel(cx, cTextDim, cText);
        }

        Click(close, CloseModal);

        var body = R("Body", win.transform);
        Stretch(body, BodyPad, BodyPad, BodyPad, TopH + BodyPad);
        var sv = R("Scroll", body); Stretch(sv);
        var sr = sv.gameObject.AddComponent<ScrollRect>();
        sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 30f;
        var vp = R("Viewport", sv); Stretch(vp);
        vp.gameObject.AddComponent<RectMask2D>();
        var vpImg = vp.gameObject.AddComponent<Image>(); vpImg.color = Color.clear; vpImg.raycastTarget = true;
        content = R("Content", vp);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 10f; vl.padding = new RectOffset(0, 0, 0, 0);
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = vp; sr.content = content;
    }

    void OpenModal(Tab t)
    {
        if (playerDead) return;
        if (modal.gameObject.activeSelf && tab == t) { CloseModal(); return; }
        tab = t; menuPage = null;
        bool wasOpen = modal.gameObject.activeSelf;
        modal.gameObject.SetActive(true);
        if (!wasOpen) modalGroup.alpha = 0f;
        modalOpen = true;
        Refresh();
    }
    void CloseModal()
    {
        modal.gameObject.SetActive(false);
        modalOpen = false;
        if (Audio_Manager.Instance != null) Audio_Manager.Instance.SaveSettings();
    }

    void Refresh()
    {
        for (int i = 0; i < tabButtons.Count; i++)
            tabButtons[i].SetSelected((int)tab == i);

        foreach (Transform c in content) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
        switch (tab)
        {
            case Tab.Backpack: FillBackpack(); break;
            case Tab.Upgrade: FillUpgrades(); break;
            default: FillMenu(); break;
        }
        content.anchoredPosition = Vector2.zero;
        ApplyMainModalSize(winRt);
    }

    void Note(string text, float size, Color c, float h)
    {
        var r = R("Note", content);
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        T(r, text, size, c, TextAlignmentOptions.Center, false);
    }

    void SectionHeader(string title, string cap)
    {
        var r = R("Header", content);
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = 47f;
        var t = T(r, title, 15f, cText, TextAlignmentOptions.Left, true, 2.5f);
        Stretch(t.rectTransform, 0, 16, 0, 8);
        var c = T(r, cap, 12f, cTextMute, TextAlignmentOptions.Right, false);
        Stretch(c.rectTransform, 0, 16, 0, 8);
        var line = R("Line", r);
        PlaceA(line, BL, BR, BC, new Vector2(0f, 4f), new Vector2(0f, 1f));
        var li = line.gameObject.AddComponent<Image>(); li.color = cOutline; li.raycastTarget = false;
    }

    // v3.5.28: apakah buah permanen ini masih dimiliki (masih ada di Perm_Fruit_Store)?
    static bool PermOwned(Item_Data it)
    {
        if (it == null) return false;
        var owned = Perm_Fruit_Store.Owned();
        for (int i = 0; i < owned.Count; i++) if (owned[i] == it) return true;
        return false;
    }

    void FillBackpack()
    {
        if (inventory == null) { Note("Player_Inventory not found.", 13f, cTextMute, 40f); return; }
        int total = inventory.slots.Count;
        int used = 0;
        for (int i = 0; i < total; i++) if (!inventory.slots[i].IsEmpty) used++;

        if (selectedSlot < 0 || selectedSlot >= total || inventory.slots[selectedSlot].IsEmpty)
        {
            selectedSlot = -1;
            for (int i = 0; i < total; i++) if (!inventory.slots[i].IsEmpty) { selectedSlot = i; break; }
        }
        if (!PermOwned(selectedPerm)) selectedPerm = null;

        SectionHeader("Backpack", used + " / " + total + " slots");

        // Slot coin khusus (v3.5.27): di atas grid item, tidak dihitung di "used / total slots".
        BuildCoinSlot();

        // Grid item (v3.5.29: slot diskalakan bagSlotScale, grid rata tengah)
        const float gap = 6f;
        float fullCell = (BodyW - gap * (BagCols - 1)) / BagCols;
        float cell = fullCell * bagSlotScale;
        int rows = Mathf.Max(1, Mathf.CeilToInt(total / (float)BagCols));
        var wrap = R("BPWrap", content);
        wrap.gameObject.AddComponent<LayoutElement>().preferredHeight = rows * cell + (rows - 1) * gap;
        var g = wrap.gameObject.AddComponent<GridLayoutGroup>();
        g.cellSize = new Vector2(cell, cell); g.spacing = new Vector2(gap, gap);
        g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = BagCols;
        g.childAlignment = TextAnchor.UpperCenter;
        for (int i = 0; i < total; i++) BuildBagSlot(wrap, i);

        // Slot Permanent Fruits (v3.5.28): di bawah grid item, SEBELUM kartu detail.
        // Tidak dihitung di "used / total slots", tidak masuk quickbar, tidak habis.
        Perm_Fruit_Slot_UI.BuildSlots(content, font, inventory, selectedPerm, it =>
        {
            selectedPerm = it;
            Refresh();
        });

        // Kartu detail: buah permanen yang dipilih, atau item biasa.
        if (selectedPerm != null)
        {
            Perm_Fruit_Slot_UI.BuildDetail(content, font, inventory, selectedPerm, Refresh, () =>
            {
                if (closeMenuOnFeed) CloseModal();
                else Refresh();
            });
        }
        else if (selectedSlot >= 0)
        {
            ShowDetail(inventory.slots[selectedSlot].item, inventory.slots[selectedSlot].count, selectedSlot);
        }
        else
        {
            Note("Backpack is empty. Open crates to find food and drink.", 12f, cTextMute, 40f);
        }
    }

    void BuildBagSlot(Transform parent, int index)
    {
        var s = inventory.slots[index];
        bool filled = !s.IsEmpty;
        bool selected = filled && index == selectedSlot && selectedPerm == null;

        var cell = Box(parent, "Slot" + index, W(0.05f), selected ? cAccent : W(0.09f), 6);
        if (!filled) return;
        if (selected) AddRing(cell.rectTransform, "Glow", 8, 2, Hex(255, 200, 70, 0.40f), 2f);

        var it = s.item;
        Ico(cell.transform, it.icon, string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper(), 28f * bagSlotScale, 24f, cText);

        var dot = Box(cell.transform, "Dot", it.type == Item_Type.Drink ? cBlue : (it.type == Item_Type.PowerFruit ? cGold : cGreen), Color.clear, 3);
        Place(dot.rectTransform, TL, TL, new Vector2(5f, -5f), new Vector2(7f, 7f));
        var cnt = T(cell.transform, "×" + s.count, 11f, cTextDim, TextAlignmentOptions.BottomRight);
        Stretch(cnt.rectTransform, 0, 3, 5, 0);

        // quickbar slot number (1-4) if this item is on the quickbar
        int q = inventory.QuickIndexOf(it);
        if (q >= 0)
        {
            var qt = T(cell.transform, (q + 1).ToString(), 11f, cAccent, TextAlignmentOptions.TopRight);
            Stretch(qt.rectTransform, 0, 0, 5, 3);
        }

        int idx = index;
        Hoverable(cell, W(0.10f), W(0.22f), 0.96f);
        Click(cell, () => { selectedSlot = idx; selectedPerm = null; Refresh(); });
    }

    void ShowDetail(Item_Data it, int count, int idx)
    {
        bool usable = inventory.CanUse(it);
        bool canFeed = inventory.CanFeedMonkey(it);
        const float textW = 222f;

        var card = Box(content, "Detail", W(0.05f), W(0.09f), 8);
        card.gameObject.AddComponent<LayoutElement>().preferredHeight = 96f;

        var ico = Box(card.transform, "Ico", W(0.07f), Color.clear, 6);
        Place(ico.rectTransform, TL, TL, new Vector2(12f, -12f), new Vector2(50f, 50f));
        Ico(ico.transform, it.icon, string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper(), 8f, 24f, cText);

        var nm = T(card.transform, it.itemName + "  <size=12><color=#bea078>×" + count + "</color></size>", 14f, cText, TextAlignmentOptions.TopLeft);
        Place(nm.rectTransform, TL, TL, new Vector2(74f, -12f), new Vector2(textW, 20f));
        var ds = T(card.transform, it.description, 12f, cTextDim, TextAlignmentOptions.TopLeft, false, 1.5f, 20f);
        Place(ds.rectTransform, TL, TL, new Vector2(74f, -34f), new Vector2(textW, 52f));

        DetailButton(card.transform, usable ? "Consume" : (it.type == Item_Type.PowerFruit ? "Active" : "Full"), cGreen, !usable, 18.5f, () => inventory.ConsumeAt(idx));
        DetailButton(card.transform, canFeed ? "Feed Monkey" : (inventory.MonkeyAlive ? (it.type == Item_Type.PowerFruit ? "Active" : "Full") : "—"), cOrange, !canFeed, -18.5f,
            () => { if (inventory.FeedMonkeyAt(idx) && closeMenuOnFeed) CloseModal(); });
    }

    void DetailButton(Transform parent, string text, Color col, bool disabled, float y, UnityAction click)
    {
        var b = Box(parent, "Btn", disabled ? W(0.07f) : col, Color.clear, 6);
        Place(b.rectTransform, MR, MR, new Vector2(-12f, y), new Vector2(92f, 32f));
        T(b.transform, text, 12f, disabled ? cTextMute : cInk, TextAlignmentOptions.Center, true, 2.5f);
        if (disabled) return;
        Hoverable(b, Brighten(col), Color.clear, 0.96f);
        Click(b, click);
    }

    void FillUpgrades()
    {
        if (upgradeManager == null) { Note("Upgrade_Manager not found in the scene.", 13f, cTextMute, 40f); return; }
        var taken = upgradeManager.Taken;
        SectionHeader("Upgrade", taken.Count + " types");
        const float textW = 250f;

        for (int i = 0; i < taken.Count; i++)
        {
            var d = taken[i];
            if (d == null) continue;
            int n = upgradeManager.GetStacks(d);

            var row = Box(content, "Row", W(0.05f), W(0.09f), 8);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 79f;

            var ico = Box(row.transform, "Ico", W(0.07f), Color.clear, 6);
            Place(ico.rectTransform, ML, ML, new Vector2(10f, 0f), new Vector2(42f, 42f));
            Ico(ico.transform, d.icon, string.IsNullOrEmpty(d.upgradeName) ? "?" : d.upgradeName.Substring(0, 1).ToUpper(), 8f, 20f, cText);

            var nm = T(row.transform, d.upgradeName, 14f, cText, TextAlignmentOptions.TopLeft);
            Place(nm.rectTransform, TL, TL, new Vector2(64f, -10f), new Vector2(textW, 20f));
            var ds = T(row.transform, d.description, 12f, cTextDim, TextAlignmentOptions.TopLeft, false);
            Place(ds.rectTransform, TL, TL, new Vector2(64f, -32f), new Vector2(textW, 18f));
            var st = T(row.transform, d.StatsText, 12f, cAccent, TextAlignmentOptions.TopLeft);
            Place(st.rectTransform, TL, TL, new Vector2(64f, -52f), new Vector2(textW, 18f));

            var stacks = Box(row.transform, "Stacks", W(0.07f), Color.clear, 6);
            Place(stacks.rectTransform, MR, MR, new Vector2(-10f, 0f), new Vector2(46f, 28f));
            T(stacks.transform, "×" + n, 12f, cGold);
        }
        if (taken.Count == 0) Note("No upgrades yet. Level up to choose one.", 12f, cTextMute, 40f);
    }

    // =====================================================
    // Tab Menu (v3.5.24: only Options and Log)
    // =====================================================
    void FillMenu()
    {
        if (menuPage == null)
        {
            SectionHeader("Menu", "Select page");

            const float gap = 8f;
            const float cellH = 120f;
            float cellW = (BodyW - gap) / 2f;
            var gridHost = R("Grid", content);
            gridHost.gameObject.AddComponent<LayoutElement>().preferredHeight = cellH;
            var g = gridHost.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(cellW, cellH); g.spacing = new Vector2(gap, gap);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 2;
            g.childAlignment = TextAnchor.UpperLeft;

            var defs = new[] {
                (PageOptions, "Audio settings", iconOptions),
                (PageLog, "Run history", iconLog),
            };
            foreach (var (name, desc, icon) in defs)
            {
                var nmCopy = name;
                var tile = Box(gridHost, "Tile" + name, W(0.05f), W(0.09f), 8);

                var ic = R("Ico", tile.transform);
                Place(ic, TC, TC, new Vector2(0f, -25.7f), new Vector2(40f, 38f));
                Ico(ic, icon, name.Substring(0, 1), 3f, 26f, cText);
                var n = T(tile.transform, name, 13f, cText, TextAlignmentOptions.Center);
                Place(n.rectTransform, TC, TC, new Vector2(0f, -67.4f), new Vector2(120f, 19f));
                var d = T(tile.transform, desc, 11f, cTextMute, TextAlignmentOptions.Center, false);
                Place(d.rectTransform, TC, TC, new Vector2(0f, -90.3f), new Vector2(120f, 16f));

                Hoverable(tile, W(0.10f), cAccent, 0.97f);
                Click(tile, () => { menuPage = nmCopy; Refresh(); });
            }
            return;
        }

        var bar = R("BackBar", content);
        bar.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
        var back = Box(bar, "Back", cAccent, Color.clear, 6);
        Place(back.rectTransform, ML, ML, Vector2.zero, new Vector2(72f, 30f));
        T(back.transform, "← Back", 12f, cInk);
        Hoverable(back, Brighten(cAccent), Color.clear, 0.96f);
        Click(back, () => { menuPage = null; Refresh(); });
        var t = T(bar, menuPage, 15f, cText, TextAlignmentOptions.Left, true, 2.5f);
        Stretch(t.rectTransform, 84, 0, 0, 0);

        if (menuPage == PageOptions) FillOptions();
        else if (menuPage == PageLog) Log_Page.Populate(content, font);
        else Note(menuPage + " coming soon", 13f, cTextMute, 80f);
    }

    // ---------- Options: Audio_Manager settings ----------
    void FillOptions()
    {
        var am = Audio_Manager.Instance;
        if (am == null) { Note("Audio_Manager not found in the scene.", 13f, cTextMute, 40f); return; }

        SectionHeader("Audio", "Volume");

        AudioSliderRow("Master", am.Master, v => { if (Audio_Manager.Instance != null) Audio_Manager.Instance.SetMaster(v); }, false);
        AudioSliderRow("Music", am.Music, v => { if (Audio_Manager.Instance != null) Audio_Manager.Instance.SetMusic(v); }, false);
        AudioSliderRow("SFX", am.Sfx, v => { if (Audio_Manager.Instance != null) Audio_Manager.Instance.SetSfx(v); }, true);

        // Reset to the default volumes set in Audio_Manager
        var bar = R("ResetBar", content);
        bar.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
        var reset = Box(bar, "Reset", cAccent, Color.clear, 6);
        Place(reset.rectTransform, ML, ML, Vector2.zero, new Vector2(150f, 30f));
        T(reset.transform, "Reset to Default", 12f, cInk);
        Hoverable(reset, Brighten(cAccent), Color.clear, 0.96f);
        Click(reset, () =>
        {
            var a = Audio_Manager.Instance;
            if (a == null) return;
            a.SetMaster(a.defaultMaster);
            a.SetMusic(a.defaultMusic);
            a.SetSfx(a.defaultSfx);
            Refresh();
        });
    }

    // One row: label + percent + slider (0..1). previewSfx = play Audio_Manager preview sound while dragging.
    void AudioSliderRow(string label, float value, UnityAction<float> onChange, bool previewSfx)
    {
        var row = Box(content, "Row" + label, W(0.05f), W(0.09f), 8);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 62f;

        var nm = T(row.transform, label, 13f, cText, TextAlignmentOptions.TopLeft);
        Place(nm.rectTransform, TL, TL, new Vector2(14f, -10f), new Vector2(200f, 20f));
        var pct = T(row.transform, Mathf.RoundToInt(value * 100f) + "%", 12f, cAccent, TextAlignmentOptions.TopRight);
        Place(pct.rectTransform, TR, TR, new Vector2(-14f, -10f), new Vector2(80f, 20f));

        // slider root (transparent hit area, 24 px tall, bottom of the row)
        var root = R("Slider", row.transform);
        root.anchorMin = new Vector2(0f, 0f);
        root.anchorMax = new Vector2(1f, 0f);
        root.pivot = new Vector2(0.5f, 0f);
        root.offsetMin = new Vector2(14f, 10f);
        root.offsetMax = new Vector2(-14f, 34f);
        var hit = root.gameObject.AddComponent<Image>();
        hit.color = Color.clear; hit.raycastTarget = true;

        // track
        var track = Box(root, "Track", Hex(10, 13, 20, 0.70f), cOutline, 4);
        var trt = track.rectTransform;
        trt.anchorMin = new Vector2(0f, 0.5f);
        trt.anchorMax = new Vector2(1f, 0.5f);
        trt.pivot = new Vector2(0.5f, 0.5f);
        trt.offsetMin = new Vector2(0f, -4f);
        trt.offsetMax = new Vector2(0f, 4f);
        track.raycastTarget = false;

        // fill (anchorMax.x is driven by the Slider)
        var fill = Box(trt, "Fill", cAccent, Color.clear, 4);
        var frt = fill.rectTransform;
        frt.anchorMin = new Vector2(0f, 0f);
        frt.anchorMax = new Vector2(0f, 1f);
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;
        fill.raycastTarget = false;

        // handle area (inset so the handle stays inside the track)
        var area = R("HandleArea", root);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(8f, 0f);
        area.offsetMax = new Vector2(-8f, 0f);

        var handle = Box(area, "Handle", cText, cOutline, 5);
        var hrt = handle.rectTransform;
        hrt.pivot = new Vector2(0.5f, 0.5f);
        hrt.sizeDelta = new Vector2(16f, -4f);

        var sl = root.gameObject.AddComponent<Slider>();
        sl.transition = Selectable.Transition.None;
        sl.navigation = new Navigation { mode = Navigation.Mode.None };
        sl.direction = Slider.Direction.LeftToRight;
        sl.minValue = 0f; sl.maxValue = 1f; sl.wholeNumbers = false;
        sl.fillRect = frt;
        sl.handleRect = hrt;
        sl.targetGraphic = handle;
        sl.SetValueWithoutNotify(Mathf.Clamp01(value));
        sl.onValueChanged.AddListener(v =>
        {
            pct.text = Mathf.RoundToInt(v * 100f) + "%";
            onChange(v);
            if (previewSfx && Audio_Manager.Instance != null) Audio_Manager.Instance.PlayPreview();
        });
    }

    // =====================================================
    // Item pickup: ikon item terbang ke tombol Backpack
    // =====================================================
    public void FlyToBackpack(Sprite icon, Color color, Vector3 worldPos, float worldSize)
    {
        if (canvasRt == null) return;
        Vector2 startLocal = Vector2.zero; float sizePx = 48f;
        var cam = Camera.main;
        if (cam != null)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            Vector3 sp2 = cam.WorldToScreenPoint(worldPos + Vector3.right * worldSize);
            float sc = Mathf.Max(0.0001f, canvasRt.lossyScale.x);
            sizePx = Mathf.Max(16f, Mathf.Abs(sp2.x - sp.x) / sc);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out startLocal);
        }
        StartCoroutine(FlyRoutine(icon, color, startLocal, sizePx));
    }
    Vector2 BackpackLocalPos()
    {
        if (backpackBtn == null) return Vector2.zero;
        Vector2 sp = RectTransformUtility.WorldToScreenPoint(null, backpackBtn.position);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out var lp);
        return lp;
    }
    IEnumerator FlyRoutine(Sprite icon, Color color, Vector2 start, float sizePx)
    {
        var fx = R("PickupFx", canvasRt);
        fx.anchorMin = fx.anchorMax = new Vector2(.5f, .5f); fx.pivot = new Vector2(.5f, .5f);
        fx.sizeDelta = new Vector2(sizePx, sizePx);
        fx.localPosition = new Vector3(start.x, start.y, 0f);
        fx.SetAsLastSibling();
        if (icon != null) { var i = fx.gameObject.AddComponent<Image>(); i.sprite = icon; i.preserveAspect = true; i.raycastTarget = false; }
        else { var b = fx.gameObject.AddComponent<Image>(); b.color = color; b.raycastTarget = false; }

        for (float e = 0; e < pickupFlyTime; e += Time.unscaledDeltaTime)
        {
            float t = e / pickupFlyTime;
            float k = t * t;
            Vector2 p = Vector2.Lerp(start, BackpackLocalPos(), k) + Vector2.up * (Mathf.Sin(t * Mathf.PI) * pickupArcHeight);
            fx.localPosition = new Vector3(p.x, p.y, 0f);
            fx.localScale = Vector3.one * Mathf.Lerp(1f, pickupEndScale, k);
            yield return null;
        }
        Destroy(fx.gameObject);
        punchStart = Time.unscaledTime;
        PlayPickupSfx();
    }
    void PlayPickupSfx()
    {
        if (pickupSfx == null || Audio_Manager.Instance == null) return;
        float pitch = pickupSfxPitch;
        if (pickupSfxPitchRandom > 0f) pitch += Random.Range(-pickupSfxPitchRandom, pickupSfxPitchRandom);
        Audio_Manager.Instance.PlaySFX(pickupSfx, pickupSfxVolume, pitch);
    }

    // =====================================================
    // Coin pickup (v3.5.27): ikon coin terbang LANGSUNG ke ikon coin di HUD
    // =====================================================
    /// <summary>
    /// Ganti ikon coin dunia dengan ikon UI di titik layar yang sama, lalu terbang ke ikon coin HUD.
    /// Saat tiba: angka HUD naik sebesar amount, ikon coin membal, dan SFX coin diputar.
    /// tint = warna gambar (putih kalau memakai sprite sendiri).
    /// </summary>
    public void FlyToCoin(Sprite icon, Color tint, Vector3 worldPos, float worldSize, int amount)
    {
        if (canvasRt == null || coinIconRt == null)
        {
            ReleaseCoinDisplay(amount);   // tidak ada tujuan: langsung tampilkan angka
            return;
        }

        Vector2 startLocal = Vector2.zero; float sizePx = 48f;
        var cam = Camera.main;
        if (cam != null)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            Vector3 sp2 = cam.WorldToScreenPoint(worldPos + Vector3.right * worldSize);
            float sc = Mathf.Max(0.0001f, canvasRt.lossyScale.x);
            sizePx = Mathf.Max(8f, Mathf.Abs(sp2.x - sp.x) / sc);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out startLocal);
        }
        StartCoroutine(CoinFlyRoutine(icon, tint, startLocal, sizePx, amount));
    }
    Vector2 CoinIconLocalPos()
    {
        if (coinIconRt == null) return Vector2.zero;
        Vector2 sp = RectTransformUtility.WorldToScreenPoint(null, coinIconRt.position);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out var lp);
        return lp;
    }
    IEnumerator CoinFlyRoutine(Sprite icon, Color tint, Vector2 start, float sizePx, int amount)
    {
        var fx = R("CoinFx", canvasRt);
        fx.anchorMin = fx.anchorMax = new Vector2(.5f, .5f); fx.pivot = new Vector2(.5f, .5f);
        fx.sizeDelta = new Vector2(sizePx, sizePx);
        fx.localPosition = new Vector3(start.x, start.y, 0f);
        fx.SetAsLastSibling();
        var img = fx.gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        if (icon != null) { img.sprite = icon; img.preserveAspect = true; img.color = tint; }
        else img.color = tint;

        float endScale = Mathf.Clamp(coinIconSize / Mathf.Max(1f, sizePx), 0.1f, 2f);   // mengecil sampai seukuran ikon HUD
        float time = Mathf.Max(0.1f, coinFlyTime);
        for (float e = 0; e < time; e += Time.unscaledDeltaTime)
        {
            float t = e / time;
            float k = t * t;
            Vector2 p = Vector2.Lerp(start, CoinIconLocalPos(), k) + Vector2.up * (Mathf.Sin(t * Mathf.PI) * coinFlyArcHeight);
            fx.localPosition = new Vector3(p.x, p.y, 0f);
            fx.localScale = Vector3.one * Mathf.Lerp(1f, endScale, k);
            yield return null;
        }
        Destroy(fx.gameObject);

        coinPunchStart = Time.unscaledTime;
        ReleaseCoinDisplay(amount);
        PlayCoinSfx();
    }
    void PlayCoinSfx()
    {
        if (coinSfx == null || Audio_Manager.Instance == null) return;
        float pitch = coinSfxPitch;
        if (coinSfxPitchRandom > 0f) pitch += Random.Range(-coinSfxPitchRandom, coinSfxPitchRandom);
        Audio_Manager.Instance.PlaySFX(coinSfx, coinSfxVolume, pitch);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        if (modal != null && modal.gameObject.activeSelf && modalGroup.alpha < 1f)
            modalGroup.alpha = Mathf.MoveTowards(modalGroup.alpha, 1f, dt / 0.18f);

        if (backpackIcon != null)
        {
            float pt = Time.unscaledTime - punchStart;
            float sc = 1f;
            if (pt < 0.9f) sc = 1f + (backpackPunchScale - 1f) * Mathf.Exp(-6f * pt) * Mathf.Cos(pt * 16f);
            backpackIcon.localScale = Vector3.one * sc;
        }

        // Coin icon punch when a coin arrives (v3.5.27)
        if (coinIconRt != null)
        {
            float ct = Time.unscaledTime - coinPunchStart;
            float cs = 1f;
            if (ct < 0.6f) cs = 1f + (coinIconPunchScale - 1f) * Mathf.Exp(-7f * ct) * Mathf.Cos(ct * 18f);
            coinIconRt.localScale = Vector3.one * cs;
            if (coinBadgeText != null)
                coinBadgeText.rectTransform.localScale = Vector3.one * (1f + (cs - 1f) * 0.4f);
        }

        // Q keycap punch when the target changes
        if (keycapRt != null)
        {
            float kt = Time.unscaledTime - keyPunchStart;
            float ks = 1f;
            if (kt < 0.5f) ks = 1f - 0.18f * Mathf.Exp(-10f * kt) * Mathf.Cos(kt * 22f);
            keycapRt.localScale = Vector3.one * ks;
        }

        // Quickbar hotkeys (1-4, Q) are handled by Player_Inventory.
        // Light periodic refresh so the fade follows monkey stats too (no event from Monkey_*).
        if (Time.unscaledTime >= nextQuickRefresh)
        {
            nextQuickRefresh = Time.unscaledTime + 0.25f;
            RefreshQuickSlots();
        }
    }
}