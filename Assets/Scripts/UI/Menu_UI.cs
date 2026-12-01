// ============================================================
// Menu_UI.cs  -  Versi Unity (uGUI + TextMeshPro) dari UI "Gen-Z Phone Glass"
// Tampilan UI + hati (health) yang terhubung ke Player_Health
// + bar hunger (Player_Hunger) + bar thirst (Player_Thirst)
// + tab Backpack bergaya tas: grid slot dari Player_Inventory (Food dan Drink jadi satu),
//   pilih item untuk melihat detail + tombol Consume (Player) dan Feed Monkey (Monkey)
// + quickbar Food (X) dan Drink (V) yang menampilkan icon + jumlah item
// + efek pickup item dari crate (bounce, diam, meluncur ke icon Backpack) + SFX pickup
// + tab Upgrade: daftar upgrade yang dipilih tiap naik level (dari Upgrade_Manager)
// + halaman Options (volume Master / Music / SFX) yang terhubung ke Audio_Manager.
//
// CARA PAKAI
// 1. Import TMP Essentials (Window > TextMeshPro > Import TMP Essential Resources).
// 2. Buat GameObject kosong di scene, tambahkan script ini.
// 3. Isi sprite di Inspector (semua opsional; kosong = huruf pertama / kotak polos).
//    - Rounded Sprite : sprite kotak bersudut bulat (Sprite Editor > atur Border = 9-slice).
// 4. Drag object Player (yang punya Player_Health, Player_Hunger, Player_Thirst, Player_Inventory)
//    ke field masing-masing. Kalau dikosongkan, script mencari otomatis lewat FindFirstObjectByType.
//    Upgrade Manager juga dicari otomatis kalau kosong.
// 5. Pastikan ada Audio_Manager di scene (untuk halaman Options > volume dan SFX pickup).
// 6. Tekan Play. Menu dibuka lewat klik tombol di top bar (Backpack / Upgrade / Menu).
//    Satu-satunya shortcut keyboard di script ini: TIDAK ADA.
//    Shortcut item: X (makan cepat) dan V (minum cepat), ditangani oleh Player_Inventory.
//    Volume: tombol Menu > tile "Options".
// 7. SFX pickup: isi "Pickup Sfx" di header "SFX Pickup". Bunyi diputar saat ikon item
//    tiba di Backpack (lewat Audio_Manager, jadi ikut slider volume SFX).
// ============================================================
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem.UI;
#endif

[System.Serializable]
public class ItemEntry
{
    public string name = "Item";
    [TextArea] public string desc = "Deskripsi item.";
    public Sprite icon;
    public Color color = new Color(1f, 0.62f, 0.27f);
    public string stats = "Damage 5  |  Range 60";
    [Tooltip("Tidak dipakai lagi sejak Shop dihapus (dibiarkan supaya data lama tidak rusak).")]
    public int price = 100;
}

public class Menu_UI : MonoBehaviour
{
    [Header("Umum")]
    public TMP_FontAsset font;           // opsional (mis. Fredoka One)
    public Sprite roundedSprite;         // sprite 9-slice bersudut bulat (opsional)
    [Range(0.5f, 3f)] public float uiScale = 1.6f; // besar UI (1 = kecil, 1.6 = pas untuk PC, 2 = besar)

    [Header("Health Player")]
    [Tooltip("Drag object Player. Kosong = dicari otomatis.")]
    public Player_Health playerHealth;

    [Header("Inventory & Hunger")]
    [Tooltip("Kosong = dicari otomatis.")]
    public Player_Inventory inventory;
    [Tooltip("Kosong = dicari otomatis.")]
    public Player_Hunger hunger;
    [Tooltip("Kosong = dicari otomatis.")]
    public Player_Thirst thirst;

    [Header("Upgrade")]
    [Tooltip("Sumber daftar upgrade untuk tab Upgrade. Kosong = dicari otomatis.")]
    public Upgrade_Manager upgradeManager;

    [Header("Icon HUD")]
    public Sprite iconBackpack;
    [Tooltip("Icon tombol Upgrade (dulu bernama Icon Skills; nilai lama ikut terbawa).")]
    [FormerlySerializedAs("iconSkills")]
    public Sprite iconUpgrade;
    public Sprite iconMenu;
    public Sprite iconAvatar;
    public Sprite iconHeartFull;
    public Sprite iconHeartEmpty;
    public Sprite iconCamLock;
    public Sprite iconAutoOrbit;

    [Header("Icon Quickbar")]
    public Sprite iconSlotAccessory;
    public Sprite iconSlotWeapon;
    public Sprite iconSlotFood;
    public Sprite iconSlotDrink;
    public Sprite iconSlotCombo;

    [Header("Icon Halaman Menu")]
    public Sprite iconEncyclopedia;
    public Sprite iconEnemy;
    public Sprite iconLeaderboard;
    public Sprite iconMap;
    public Sprite iconMedals;
    public Sprite iconOptions;

    [Header("Efek Pickup Item (fase meluncur ke Backpack)")]
    [Tooltip("Pengaturan ikon saat keluar dari crate ada di Crate_Loot > Drop Fx.")]
    [Min(0.1f)] public float pickupFlyTime = 0.5f;
    [Tooltip("Tinggi lengkungan saat meluncur (px canvas).")]
    public float pickupArcHeight = 30f;
    [Tooltip("Skala ikon saat tiba di Backpack (1 = tidak mengecil).")]
    [Range(0.2f, 1f)] public float pickupEndScale = 0.6f;
    [Tooltip("Seberapa besar ikon Backpack membesar saat item tiba.")]
    [Range(1.1f, 2f)] public float backpackPunchScale = 1.5f;

    [Header("SFX Pickup")]
    [Tooltip("Bunyi saat ikon item tiba di Backpack. Kosong = tanpa suara. Diputar lewat Audio_Manager (ikut slider SFX).")]
    public AudioClip pickupSfx;
    [Range(0f, 1f)] public float pickupSfxVolume = 1f;
    [Tooltip("Pitch dasar bunyi pickup.")]
    [Range(0.5f, 2f)] public float pickupSfxPitch = 1f;
    [Tooltip("Variasi pitch acak (+/-) supaya tidak monoton saat banyak item masuk berurutan. 0 = tanpa variasi.")]
    [Range(0f, 0.3f)] public float pickupSfxPitchRandom = 0.06f;

    [Header("Feed Monkey")]
    [Tooltip("Tutup menu setelah Feed Monkey, supaya animasi ikon dari player ke monyet terlihat (modal menutupi layar).")]
    public bool closeMenuOnFeed = true;

    [Header("Data contoh (tampilan saja)")]
    [Tooltip("Hanya dipakai angka 'Kamu' di Leaderboard contoh.")]
    public int coins = 1250;
    [Tooltip("Dipakai hanya kalau Player_Health tidak ditemukan. Kalau terhubung, nilai ini ditimpa otomatis.")]
    [Range(0, 5)] public int heartsFull = 5;
    // ---------- warna ----------
    static Color RGB(int r, int g, int b, float a = 1f) { return new Color(r / 255f, g / 255f, b / 255f, a); }
    static readonly Color cText = RGB(255, 250, 242), cMuted = RGB(185, 196, 217), cGold = RGB(255, 210, 63),
        cCoral = RGB(255, 92, 124), cLilac = RGB(179, 140, 255), cMint = RGB(70, 224, 160),
        cInk = RGB(30, 58, 95), cInkMuted = RGB(85, 120, 160), cGlass = RGB(28, 28, 50, 0.93f),
        cPurple = RGB(132, 102, 255);
    static readonly Color[] slotColors = { RGB(242, 121, 47), RGB(47, 143, 234), RGB(26, 185, 128), RGB(40, 160, 220) };
    // palet tab Backpack (kulit / kanvas)
    static readonly Color cPhone = RGB(228, 241, 255), cCanvas = RGB(222, 196, 154),
        cLeather = RGB(92, 58, 34), cLeatherMuted = RGB(130, 96, 64), cPouch = RGB(150, 108, 70),
        cPocketFull = RGB(176, 128, 84), cPocketEmpty = RGB(118, 82, 52, 0.75f), cParchment = RGB(252, 243, 224);
    static readonly Color cHungerBar = RGB(255, 159, 69), cThirstBar = RGB(70, 170, 255);

    // ---------- state tampilan ----------
    const int HeartCount = 5;
    const float QuickbarW = 328f;        // 5 slot (ACC, Weapon, Food, Drink, Combo) + pembatas
    enum Tab { Backpack, Upgrade, Menu }
    Tab tab = Tab.Backpack;
    int selectedSlot = -1;               // slot Backpack yang dipilih (indeks Player_Inventory.slots)
    string menuPage = null;

    /// <summary>True kalau modal HP sedang terbuka (dipakai Crate_Interaction dan Player_Inventory).</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>Instance aktif (dipakai Crate_Loot untuk memicu efek pickup).</summary>
    public static Menu_UI Instance { get; private set; }

    RectTransform canvasRt, modal, content, scrollRt;
    Image phoneImg;
    TextMeshProUGUI timeText;
    readonly List<Image> tabImgs = new List<Image>();
    readonly List<TextMeshProUGUI> tabTxts = new List<TextMeshProUGUI>();
    readonly List<RectTransform> bobbers = new List<RectTransform>();
    readonly List<Image> heartImgs = new List<Image>();

    // ---------- backpack + quickbar consumable ----------
    RectTransform backpackBtn, backpackIcon;
    float punchStart = -10f;

    class QuickSlotView
    {
        public GameObject baseVisual;    // icon / huruf bawaan slot
        public Image itemIcon;           // icon item dari inventory
        public TextMeshProUGUI count;
    }
    QuickSlotView foodSlot, drinkSlot;

    // ---------- koneksi health ----------
    UnityAction<int, int> healthListener;
    UnityAction deathListener;
    bool playerDead = false;

    // ---------- koneksi hunger & inventory ----------
    RectTransform hungerFill, thirstFill;
    TextMeshProUGUI hungerText, thirstText;
    UnityAction<int, int> hungerListener, thirstListener;
    System.Action inventoryListener;

    // ---------- koneksi upgrade ----------
    System.Action<Upgrade_Data, int> upgradeListener;

    // =====================================================
    // HELPER
    // =====================================================
    RectTransform R(string n, Transform p)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(p, false);
        return go.GetComponent<RectTransform>();
    }
    void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = anchor; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size;
    }
    void Stretch(RectTransform r, float l = 0, float b = 0, float rt = 0, float t = 0)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
        r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rt, -t);
    }
    Image P(Transform parent, string n, Color c, float shadow = 0f)
    {
        var r = R(n, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.color = c;
        if (roundedSprite != null) { img.sprite = roundedSprite; img.type = Image.Type.Sliced; }
        if (shadow > 0f)
        {
            var s = r.gameObject.AddComponent<Shadow>();
            s.effectDistance = new Vector2(0, -shadow);
            s.effectColor = new Color(0, 0, 0, .45f);
        }
        return img;
    }
    TextMeshProUGUI T(Transform parent, string s, float size, Color c, TextAlignmentOptions a = TextAlignmentOptions.Center)
    {
        var r = R("Text", parent); Stretch(r);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.raycastTarget = false;
        t.richText = true; t.fontStyle = FontStyles.Bold; t.overflowMode = TextOverflowModes.Ellipsis;
        if (font != null) t.font = font;
        return t;
    }
    void Ico(Transform parent, Sprite s, string letter, float pad, float letterSize = 20)
    {
        if (s != null)
        {
            var r = R("Icon", parent); Stretch(r, pad, pad, pad, pad);
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = s; i.preserveAspect = true; i.raycastTarget = false;
        }
        else T(parent, letter, letterSize, Color.white);
    }
    Button B(Image img, UnityAction a)
    {
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        if (a != null) b.onClick.AddListener(a);
        return b;
    }
    HorizontalLayoutGroup HL(GameObject go, float spacing, int l, int r, int t, int b, TextAnchor a)
    {
        var h = go.AddComponent<HorizontalLayoutGroup>();
        h.spacing = spacing; h.padding = new RectOffset(l, r, t, b); h.childAlignment = a;
        h.childControlWidth = h.childControlHeight = false;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        return h;
    }
    RectTransform Box(Transform parent, string n, float w, float h)
    {
        var r = R(n, parent); r.sizeDelta = new Vector2(w, h); return r;
    }

    // =====================================================
    // BUILD
    // =====================================================
    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        var cgo = new GameObject("AFICanvas");
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var cs = cgo.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920f / uiScale, 1080f / uiScale);
        cs.matchWidthOrHeight = 1f; // ikut tinggi layar, supaya modal tidak terpotong
        cgo.AddComponent<GraphicRaycaster>();
        canvasRt = cgo.GetComponent<RectTransform>();

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        BuildTopBar();
        BuildBottomRight();
        BuildModal();
        modal.gameObject.SetActive(false);

        // Hati dan hunger bar sudah dibuat di BuildBottomRight, baru sekarang aman terhubung.
        ConnectHealth();
        ConnectSurvival();
        ConnectUpgrades();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        IsOpen = false;
        DisconnectHealth();
        DisconnectSurvival();
        DisconnectUpgrades();
    }

    // =====================================================
    // KONEKSI KE Player_Health
    // =====================================================
    void ConnectHealth()
    {
        if (playerHealth == null)
            playerHealth = FindFirstObjectByType<Player_Health>();

        if (playerHealth == null)
        {
            Debug.LogWarning("[Menu_UI] Player_Health tidak ditemukan. Hati memakai nilai 'heartsFull' dari Inspector.");
            return;
        }

        healthListener = OnHealthChanged;
        deathListener = OnPlayerDied;
        playerHealth.onHealthChanged.AddListener(healthListener);
        playerHealth.onDied.AddListener(deathListener);

        // Sinkronkan manual: event pertama dari Player_Health.Start() bisa terlewat
        // karena urutan Start() antar script tidak pasti.
        playerDead = playerHealth.IsDead;
        OnHealthChanged(playerHealth.CurrentHealth, playerHealth.maxHealth);
    }

    void DisconnectHealth()
    {
        if (playerHealth == null) return;
        if (healthListener != null) playerHealth.onHealthChanged.RemoveListener(healthListener);
        if (deathListener != null) playerHealth.onDied.RemoveListener(deathListener);
        healthListener = null;
        deathListener = null;
    }

    void OnHealthChanged(int current, int max)
    {
        if (max <= 0) { heartsFull = 0; RefreshHearts(); return; }

        // 5 hati mewakili maxHealth. Selama masih hidup, minimal 1 hati tetap terisi.
        int full = Mathf.CeilToInt((float)current / max * HeartCount);
        full = Mathf.Clamp(full, 0, HeartCount);
        if (current > 0 && full < 1) full = 1;
        if (current <= 0) full = 0;

        heartsFull = full;
        RefreshHearts();
        RefreshQuickSlots(); // CanUse() bergantung pada HP
    }

    void OnPlayerDied()
    {
        playerDead = true;
        heartsFull = 0;
        RefreshHearts();
        // Tutup modal supaya tidak menghalangi layar saat mati (opsional).
        if (modal != null && modal.gameObject.activeSelf) CloseModal();
    }

    // =====================================================
    // KONEKSI KE Player_Hunger + Player_Thirst + Player_Inventory
    // =====================================================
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
        else
        {
            Debug.LogWarning("[Menu_UI] Player_Hunger tidak ditemukan. Hunger bar tidak aktif.");
        }

        if (thirst != null)
        {
            thirstListener = OnThirstChanged;
            thirst.onThirstChanged.AddListener(thirstListener);
            OnThirstChanged(thirst.CurrentThirstInt, thirst.maxThirst);
        }
        else
        {
            Debug.LogWarning("[Menu_UI] Player_Thirst tidak ditemukan. Thirst bar tidak aktif.");
        }

        if (inventory != null)
        {
            inventoryListener = OnInventoryChanged;
            inventory.Changed += inventoryListener;
        }
        else
        {
            Debug.LogWarning("[Menu_UI] Player_Inventory tidak ditemukan. Backpack > Food memakai data contoh.");
        }

        RefreshQuickSlots();
    }

    void DisconnectSurvival()
    {
        if (hunger != null && hungerListener != null) hunger.onHungerChanged.RemoveListener(hungerListener);
        if (thirst != null && thirstListener != null) thirst.onThirstChanged.RemoveListener(thirstListener);
        if (inventory != null && inventoryListener != null) inventory.Changed -= inventoryListener;
        hungerListener = null;
        thirstListener = null;
        inventoryListener = null;
    }

    void OnHungerChanged(int current, int max)
    {
        if (hungerFill == null) return;
        float r = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
        hungerFill.anchorMax = new Vector2(r, 1f);
        if (hungerText != null) hungerText.text = "Hunger " + current;
        RefreshQuickSlots(); // CanUse() bergantung pada hunger penuh atau tidak
    }

    void OnThirstChanged(int current, int max)
    {
        if (thirstFill == null) return;
        float r = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
        thirstFill.anchorMax = new Vector2(r, 1f);
        if (thirstText != null) thirstText.text = "Thirst " + current;
        RefreshQuickSlots(); // CanUse() bergantung pada thirst penuh atau tidak
    }

    void OnInventoryChanged()
    {
        RefreshQuickSlots();
        // Segarkan isi Backpack kalau modal sedang terbuka
        if (modal != null && modal.gameObject.activeSelf) Refresh();
    }

    // =====================================================
    // KONEKSI KE Upgrade_Manager
    // =====================================================
    void ConnectUpgrades()
    {
        if (upgradeManager == null) upgradeManager = FindFirstObjectByType<Upgrade_Manager>();

        if (upgradeManager == null)
        {
            Debug.LogWarning("[Menu_UI] Upgrade_Manager tidak ditemukan. Tab Upgrade akan kosong.");
            return;
        }

        upgradeListener = OnUpgradeApplied;
        upgradeManager.Applied += upgradeListener;
    }

    void DisconnectUpgrades()
    {
        if (upgradeManager != null && upgradeListener != null) upgradeManager.Applied -= upgradeListener;
        upgradeListener = null;
    }

    void OnUpgradeApplied(Upgrade_Data d, int stack)
    {
        // Segarkan tab Upgrade kalau sedang terbuka
        if (modal != null && modal.gameObject.activeSelf && tab == Tab.Upgrade) Refresh();
    }

    // Dua bar status di atas hati: Hunger (y=136) dan Thirst (y=164).
    void BuildStatBars()
    {
        hungerFill = BuildStatBar("HungerBar", "Hunger", cHungerBar, 136, out hungerText);
        thirstFill = BuildStatBar("ThirstBar", "Thirst", cThirstBar, 164, out thirstText);
    }

    // Satu bar status. Mengembalikan RectTransform isian; lebarnya diatur lewat anchorMax.x (0..1).
    RectTransform BuildStatBar(string objName, string label, Color fillColor, float y, out TextMeshProUGUI text)
    {
        var bar = P(canvasRt, objName, cGlass, 3);
        Place(bar.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-16, y), new Vector2(188, 22));

        var fillArea = R("FillArea", bar.transform);
        Stretch(fillArea, 3, 3, 3, 3);
        var fill = P(fillArea, "Fill", fillColor);
        var rt = fill.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        text = T(bar.transform, label, 11, cText);
        return rt;
    }

    // ---------- TOPBAR ----------
    void BuildTopBar()
    {
        var bar = P(canvasRt, "TopBar", cGlass, 4);
        Place(bar.rectTransform, Vector2.one, Vector2.one, new Vector2(-16, -24), new Vector2(246, 64));
        HL(bar.gameObject, 4, 12, 10, 4, 4, TextAnchor.MiddleCenter);

        AddHud(bar.transform, iconBackpack, "B", Tab.Backpack);
        AddHud(bar.transform, iconUpgrade, "U", Tab.Upgrade);
        AddHud(bar.transform, iconMenu, "M", Tab.Menu);

        var av = P(bar.transform, "Avatar", cCoral, 4);
        av.rectTransform.sizeDelta = new Vector2(44, 44);
        Ico(av.transform, iconAvatar, "P", 3);
        B(av, null);
    }
    void AddHud(Transform parent, Sprite s, string letter, Tab target)
    {
        var holder = P(parent, target + "Button", new Color(1, 1, 1, 0.001f));
        holder.rectTransform.sizeDelta = new Vector2(56, 56);
        var icon = R("Ico", holder.transform); Stretch(icon);
        bobbers.Add(icon);
        if (target == Tab.Backpack) { backpackBtn = holder.rectTransform; backpackIcon = icon; }
        if (s != null)
        {
            var i = icon.gameObject.AddComponent<Image>();
            i.sprite = s; i.preserveAspect = true; i.raycastTarget = false;
        }
        else
        {
            var fb = P(icon, "Fallback", cPurple, 3);
            Stretch(fb.rectTransform, 6, 6, 6, 6);
            T(fb.transform, letter, 22, Color.white);
        }
        B(holder, () => OpenModal(target));
    }

    // ---------- KANAN BAWAH ----------
    void BuildBottomRight()
    {
        // hati
        var hearts = R("Hearts", canvasRt);
        Place(hearts, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-16, 98), new Vector2(188, 32));
        HL(hearts.gameObject, 7, 0, 0, 0, 0, TextAnchor.MiddleRight);
        for (int i = 0; i < HeartCount; i++)
        {
            var h = R("Heart" + i, hearts); h.sizeDelta = new Vector2(32, 32);
            var img = h.gameObject.AddComponent<Image>(); img.preserveAspect = true;
            heartImgs.Add(img);
        }
        RefreshHearts();

        // hunger + thirst bar (di atas hati)
        BuildStatBars();

        // quickbar (label tombol hanya tampil di slot item: Food = X, Drink = V)
        var qb = P(canvasRt, "Quickbar", cGlass, 5);
        Place(qb.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-16, 16), new Vector2(QuickbarW, 74));
        HL(qb.gameObject, 7, 10, 10, 10, 10, TextAnchor.MiddleCenter);
        MakeSlot(qb.transform, iconSlotAccessory, "A", "ACC", slotColors[1], false);
        var div = P(qb.transform, "Divider", new Color(1, 1, 1, .28f)); div.rectTransform.sizeDelta = new Vector2(3, 54);
        MakeSlot(qb.transform, iconSlotWeapon, "W", "Z", slotColors[0], false);
        foodSlot = MakeConsumableSlot(qb.transform, iconSlotFood, "F", "X", slotColors[2]);
        drinkSlot = MakeConsumableSlot(qb.transform, iconSlotDrink, "D", "V", slotColors[3]);
        MakeSlot(qb.transform, iconSlotCombo, "SP", "C", cLilac, false);

        // toggle kamera (tanpa shortcut keyboard)
        var stack = R("CamStack", canvasRt);
        Place(stack, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-(16 + QuickbarW + 8), 16), new Vector2(104, 74));
        MakeToggle(stack, 0, iconCamLock, "L", "CamLock", true);
        MakeToggle(stack, 40, iconAutoOrbit, "O", "AutoOrbit", false);
    }

    // showKey = true hanya untuk slot item (Food X / Drink V). Slot lain tidak punya label shortcut.
    void MakeSlot(Transform parent, Sprite s, string letter, string key, Color tint, bool showKey)
    {
        var slotImg = P(parent, "Slot" + key, Color.Lerp(tint, Color.black, .45f), 3);
        slotImg.rectTransform.sizeDelta = new Vector2(54, 54);
        Ico(slotImg.transform, s, letter, 7);
        if (showKey)
        {
            var k = T(slotImg.transform, key, 11, cText, TextAlignmentOptions.TopLeft);
            Stretch(k.rectTransform, 6, 0, 0, 3);
        }
        B(slotImg, null);
    }

    // Slot quickbar yang menampilkan icon + jumlah item consumable (Food = X, Drink = V).
    // Susunan child: [0] icon/huruf bawaan, [1] ItemIcon, [2] label tombol, [3] jumlah.
    QuickSlotView MakeConsumableSlot(Transform parent, Sprite s, string letter, string key, Color tint)
    {
        MakeSlot(parent, s, letter, key, tint, true);
        var slotTr = parent.GetChild(parent.childCount - 1);

        var v = new QuickSlotView();
        v.baseVisual = slotTr.GetChild(0).gameObject;

        var ir = R("ItemIcon", slotTr);
        Stretch(ir, 7, 7, 7, 7);
        v.itemIcon = ir.gameObject.AddComponent<Image>();
        v.itemIcon.preserveAspect = true;
        v.itemIcon.raycastTarget = false;
        ir.SetSiblingIndex(1); // di bawah label tombol
        ir.gameObject.SetActive(false);

        v.count = T(slotTr, "", 12, Color.white, TextAlignmentOptions.BottomRight);
        Stretch(v.count.rectTransform, 0, 3, 6, 0);
        return v;
    }

    void RefreshQuickSlots()
    {
        UpdateQuickSlot(foodSlot, Item_Type.Food);
        UpdateQuickSlot(drinkSlot, Item_Type.Drink);
    }

    // Menampilkan item yang akan dipakai hotkey (item berguna pertama; kalau tidak ada, item pertama bertipe itu)
    void UpdateQuickSlot(QuickSlotView v, Item_Type type)
    {
        if (v == null) return;

        Item_Data pick = null;
        bool usable = false;
        if (inventory != null)
        {
            foreach (var s in inventory.slots)
            {
                if (s.IsEmpty || s.item.type != type) continue;
                bool u = inventory.CanUse(s.item);
                if (pick == null || (u && !usable)) { pick = s.item; usable = u; }
                if (usable) break;
            }
        }

        bool show = pick != null && pick.icon != null;
        v.itemIcon.gameObject.SetActive(show);
        v.baseVisual.SetActive(!show);
        if (show)
        {
            v.itemIcon.sprite = pick.icon;
            v.itemIcon.color = usable ? Color.white : new Color(1, 1, 1, .45f); // pudar = belum berguna ("Full")
        }
        v.count.text = pick != null ? "x" + inventory.CountOf(pick) : "";
    }

    // Toggle tampilan saja (klik mouse). Tidak ada shortcut keyboard, jadi tidak ada label tombol.
    void MakeToggle(RectTransform parent, float y, Sprite s, string letter, string id, bool on)
    {
        var img = P(parent, "Toggle" + id, cGlass, 3);
        Place(img.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -y), new Vector2(104, 34));
        var ic = R("Icon", img.transform);
        Place(ic, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(6, 0), new Vector2(24, 24));
        if (s != null) { var i = ic.gameObject.AddComponent<Image>(); i.sprite = s; i.preserveAspect = true; }
        else { var t0 = T(ic, letter, 14, Color.white); }
        var txt = T(img.transform, "", 11, cMuted);
        Stretch(txt.rectTransform, 30, 0, 4, 0);
        System.Action apply = () =>
        {
            img.color = on ? RGB(20, 120, 84, .93f) : cGlass;
            txt.text = on ? "ON" : "OFF";
            txt.color = on ? RGB(201, 255, 230) : cMuted;
        };
        apply();
        B(img, () => { on = !on; apply(); });
    }
    void RefreshHearts()
    {
        for (int i = 0; i < heartImgs.Count; i++)
        {
            var img = heartImgs[i];
            var sp = i < heartsFull ? iconHeartFull : iconHeartEmpty;
            img.sprite = sp;
            img.color = sp != null ? Color.white : (i < heartsFull ? cCoral : new Color(1, 1, 1, .25f));
        }
    }

    // ---------- MODAL (HP) ----------
    void BuildModal()
    {
        var bd = P(canvasRt, "Backdrop", new Color(8 / 255f, 12 / 255f, 24 / 255f, .58f));
        bd.sprite = null; bd.type = Image.Type.Simple;
        Stretch(bd.rectTransform);
        B(bd, CloseModal).transition = Selectable.Transition.None;
        modal = bd.rectTransform;

        var win = P(bd.transform, "Window", cGlass, 8);
        Place(win.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(420, 580));
        win.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // blok klik ke backdrop

        // baris atas: tab + tombol tutup
        var top = R("Top", win.transform);
        Place(top, new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(400, 47));

        var tabs = P(top, "Tabs", new Color(0, 0, 0, .35f));
        Place(tabs.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(222, 47));
        HL(tabs.gameObject, 4, 6, 6, 6, 6, TextAnchor.MiddleCenter);
        string[] names = { "Backpack", "Upgrade", "Menu" };
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var t = P(tabs.transform, "Tab" + names[i], Color.clear);
            t.rectTransform.sizeDelta = new Vector2(66, 35);
            var tx = T(t.transform, names[i], 12, cMuted);
            tabImgs.Add(t); tabTxts.Add(tx);
            B(t, () => { tab = (Tab)idx; menuPage = null; Refresh(); });
        }

        var ctrl = P(top, "Ctrl", RGB(14, 16, 30, .9f), 3);
        Place(ctrl.rectTransform, new Vector2(1, .5f), new Vector2(1, .5f), Vector2.zero, new Vector2(40, 40));
        var x = P(ctrl.transform, "Close", Color.clear);
        Place(x.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(36, 36));
        T(x.transform, "X", 16, cMuted);
        B(x, CloseModal);

        // layar HP
        var phone = P(win.transform, "Phone", cPhone);
        phoneImg = phone;
        Stretch(phone.rectTransform, 10, 10, 10, 57);

        var status = R("Status", phone.transform);
        Place(status, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(400, 30));
        timeText = T(status, System.DateTime.Now.ToString("HH:mm"), 13, cInk, TextAlignmentOptions.Left);
        Stretch(timeText.rectTransform, 20, 0, 0, 0);
        var batt = T(status, "82%", 12, cInk, TextAlignmentOptions.Right);
        Stretch(batt.rectTransform, 0, 0, 22, 0);

        // scroll
        var sv = R("Scroll", phone.transform);
        scrollRt = sv;
        Stretch(sv, 0, 20, 0, 30);
        var sr = sv.gameObject.AddComponent<ScrollRect>();
        sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 30;
        var vp = R("Viewport", sv); Stretch(vp);
        vp.gameObject.AddComponent<RectMask2D>();
        vp.gameObject.AddComponent<Image>().color = Color.clear;
        content = R("Content", vp);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(.5f, 1);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 9; vl.padding = new RectOffset(12, 12, 8, 12);
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = vp; sr.content = content;

        // home bar
        var home = P(phone.transform, "HomeBar", Color.clear);
        Place(home.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 2), new Vector2(110, 18));
        var pill = P(home.transform, "Pill", RGB(70, 110, 160, .5f));
        Place(pill.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(100, 5));
        pill.raycastTarget = false;
        B(home, CloseModal).transition = Selectable.Transition.None;
    }

    // =====================================================
    // BUKA / TUTUP / REFRESH
    // =====================================================
    void OpenModal(Tab t)
    {
        if (playerDead) return; // saat mati, menu tidak bisa dibuka
        if (modal.gameObject.activeSelf && tab == t) { CloseModal(); return; }
        tab = t; menuPage = null;
        modal.gameObject.SetActive(true);
        IsOpen = true;
        Refresh();
    }
    void CloseModal()
    {
        modal.gameObject.SetActive(false);
        IsOpen = false;
        // Simpan pengaturan volume setiap menu ditutup
        if (Audio_Manager.Instance != null) Audio_Manager.Instance.SaveSettings();
    }

    void Refresh()
    {
        // tab utama
        for (int i = 0; i < tabImgs.Count; i++)
        {
            bool on = (int)tab == i;
            tabImgs[i].color = on ? cPurple : Color.clear;
            tabTxts[i].color = on ? Color.white : cMuted;
        }
        // warna layar: Backpack = kanvas/kulit, tab lain = layar HP biasa
        if (phoneImg != null) phoneImg.color = tab == Tab.Backpack ? cCanvas : cPhone;
        scrollRt.offsetMax = new Vector2(0, -30);

        // kosongkan isi
        foreach (Transform c in content) { c.gameObject.SetActive(false); Destroy(c.gameObject); }

        switch (tab)
        {
            case Tab.Backpack: FillBackpack(); break;
            case Tab.Upgrade: FillUpgrades(); break;
            default: FillMenu(); break;
        }
        content.anchoredPosition = Vector2.zero;
    }

    // =====================================================
    // ISI TAB
    // =====================================================
    Image Row(float h, Color c)
    {
        var img = P(content, "Row", c, 3);
        var le = img.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = h;
        return img;
    }
    void Label(string text, float size, Color c, TextAlignmentOptions a = TextAlignmentOptions.Left, float h = 22)
    {
        var r = R("Label", content);
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        var t = T(r, text, size, c, a);
    }

    // Tab Backpack: tampilan tas. Header tali + kapasitas, grid slot (Food dan Drink dalam satu grid),
    // lalu detail item terpilih dengan tombol Consume (Player) dan Feed Monkey (Monkey).
    void FillBackpack()
    {
        if (inventory == null)
        {
            Label("Player_Inventory tidak ditemukan.", 12, cLeather, TextAlignmentOptions.Center, 40);
            return;
        }

        int total = inventory.slots.Count;
        int used = 0;
        for (int i = 0; i < total; i++) if (!inventory.slots[i].IsEmpty) used++;

        // pilihan otomatis: kalau slot terpilih kosong / tidak valid, pilih item pertama
        if (selectedSlot < 0 || selectedSlot >= total || inventory.slots[selectedSlot].IsEmpty)
        {
            selectedSlot = -1;
            for (int i = 0; i < total; i++) if (!inventory.slots[i].IsEmpty) { selectedSlot = i; break; }
        }

        // header: tali tas + judul + kapasitas
        var head = R("BackpackHeader", content);
        head.gameObject.AddComponent<LayoutElement>().preferredHeight = 44;
        var strap = P(head, "Strap", cLeather, 3);
        Stretch(strap.rectTransform);
        var bi = R("BagIcon", strap.transform);
        Place(bi, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(8, 0), new Vector2(32, 32));
        if (iconBackpack != null)
        {
            var im = bi.gameObject.AddComponent<Image>(); im.sprite = iconBackpack; im.preserveAspect = true; im.raycastTarget = false;
        }
        else
        {
            var fb = P(bi, "Fallback", cPouch, 2); Stretch(fb.rectTransform);
            T(fb.transform, "B", 18, cParchment);
        }
        var title = T(strap.transform, "BACKPACK", 15, cParchment, TextAlignmentOptions.Left);
        Stretch(title.rectTransform, 50, 0, 0, 0);
        var cap = T(strap.transform, used + " / " + total, 13, cGold, TextAlignmentOptions.Right);
        Stretch(cap.rectTransform, 0, 0, 14, 0);

        // grid slot (kantong tas)
        const int cols = 4;
        const float cell = 80f, gap = 8f, pad = 8f;
        int rows = Mathf.Max(1, Mathf.CeilToInt(total / (float)cols));
        var pouch = P(content, "BackpackGrid", cPouch, 3);
        pouch.gameObject.AddComponent<LayoutElement>().preferredHeight = rows * cell + (rows - 1) * gap + pad * 2;
        var g = pouch.gameObject.AddComponent<GridLayoutGroup>();
        g.cellSize = new Vector2(cell, cell); g.spacing = new Vector2(gap, gap);
        g.padding = new RectOffset((int)pad, (int)pad, (int)pad, (int)pad);
        g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = cols;
        g.childAlignment = TextAnchor.UpperCenter;
        for (int i = 0; i < total; i++) BuildBagSlot(pouch.transform, i);

        // detail item terpilih
        if (selectedSlot >= 0)
        {
            var s = inventory.slots[selectedSlot];
            int idx = selectedSlot;
            var it = s.item;
            bool drink = it.type == Item_Type.Drink;
            bool usable = inventory.CanUse(it);
            bool canFeed = inventory.CanFeedMonkey(it);
            Color grey = RGB(150, 165, 185);
            Card(it.itemName + "  <size=10>x" + s.count + (drink ? "  Drink" : "  Food") + "</size>", it.description, it.icon, it.color,
                 it.StatsText, usable ? "Consume" : "Full",
                 usable ? (drink ? RGB(40, 160, 220) : RGB(26, 185, 128)) : grey, false,
                 () => { inventory.ConsumeAt(idx); },
                 canFeed ? "Feed Monkey" : (inventory.MonkeyAlive ? "Full" : "No Monkey"),
                 canFeed ? RGB(255, 159, 69) : grey,
                 () => { if (inventory.FeedMonkeyAt(idx) && closeMenuOnFeed) CloseModal(); },
                 cParchment);
        }
        else
        {
            Label(used == 0 ? "Tas kosong. Buka crate untuk mencari makanan dan minuman." : "Pilih item untuk melihat detail.",
                  12, cLeather, TextAlignmentOptions.Center, 40);
        }

        Label("Hotkey:  X = makan   |   V = minum", 11, cLeatherMuted, TextAlignmentOptions.Center, 20);
    }

    // Satu kantong di grid Backpack. Titik kecil di pojok kiri atas menandai tipe (hijau = Food, biru = Drink).
    void BuildBagSlot(Transform parent, int index)
    {
        var s = inventory.slots[index];
        bool filled = !s.IsEmpty;
        bool selected = filled && index == selectedSlot;

        var cellImg = P(parent, "BagSlot" + index, filled ? cPocketFull : cPocketEmpty, 2);
        if (selected)
        {
            var o = cellImg.gameObject.AddComponent<Outline>();
            o.effectColor = cGold; o.effectDistance = new Vector2(3, -3);
        }
        if (!filled) return;

        var it = s.item;
        if (it.icon != null) Ico(cellImg.transform, it.icon, "", 12);
        else
        {
            var tint = P(cellImg.transform, "Tint", it.color, 2);
            Stretch(tint.rectTransform, 16, 16, 16, 16);
            T(tint.transform, string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper(), 18, Color.white);
        }

        var dot = P(cellImg.transform, "TypeDot", it.type == Item_Type.Drink ? RGB(70, 170, 255) : RGB(70, 224, 160), 0);
        Place(dot.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(7, -7), new Vector2(10, 10));
        dot.raycastTarget = false;

        var cnt = T(cellImg.transform, "x" + s.count, 12, Color.white, TextAlignmentOptions.BottomRight);
        Stretch(cnt.rectTransform, 0, 4, 7, 0);

        int idx = index;
        B(cellImg, () => { selectedSlot = idx; Refresh(); });
    }

    // Kartu item. Tombol pertama opsional (btn kosong/null = kartu tanpa tombol, teks melebar).
    // Tombol kedua (btn2) opsional: kalau diisi, dua tombol ditumpuk di kanan kartu.
    void Card(string name, string desc, Sprite icon, Color col, string stats, string btn, Color btnCol, bool eq, UnityAction click,
              string btn2 = null, Color btn2Col = default(Color), UnityAction click2 = null, Color cardBg = default(Color))
    {
        bool hasBtn = !string.IsNullOrEmpty(btn);
        bool two = hasBtn && btn2 != null;
        float textW = !hasBtn ? 290f : (two ? 180f : 190f);
        float btnW = two ? 104f : 86f;

        var card = Row(92, eq ? RGB(214, 246, 228) : (cardBg.a > 0f ? cardBg : RGB(240, 247, 255)));

        var box = P(card.transform, "Ico", col, 3);
        Place(box.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(12, 0), new Vector2(48, 48));
        Ico(box.transform, icon, string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpper(), 6);

        var nm = T(card.transform, name + (eq ? "  <size=10><color=#0e8054>Equipped</color></size>" : ""), 14, cInk, TextAlignmentOptions.Left);
        Place(nm.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(70, -8), new Vector2(textW, 20));
        var ds = T(card.transform, desc, 11, cInkMuted, TextAlignmentOptions.TopLeft);
        ds.fontStyle = FontStyles.Normal; ds.overflowMode = TextOverflowModes.Ellipsis;
        Place(ds.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(70, -30), new Vector2(textW, 30));
        var st = T(card.transform, stats, 10, RGB(74, 102, 133), TextAlignmentOptions.Left);
        Place(st.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(70, 8), new Vector2(textW, 16));

        if (hasBtn)
        {
            var b = P(card.transform, "Btn", btnCol, 3);
            if (two)
                Place(b.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -8), new Vector2(btnW, 34));
            else
                Place(b.rectTransform, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-10, 0), new Vector2(btnW, 34));
            T(b.transform, btn, 12, Color.white);
            B(b, click);
        }

        if (two)
        {
            var b2 = P(card.transform, "Btn2", btn2Col, 3);
            Place(b2.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-10, 8), new Vector2(btnW, 34));
            T(b2.transform, btn2, 12, Color.white);
            B(b2, click2);
        }
    }

    // Tab Upgrade: upgrade yang sudah dipilih tiap naik level (dari Upgrade_Manager.Taken).
    // Satu kartu per jenis upgrade, jumlah pengambilan ditampilkan sebagai "xN".
    void FillUpgrades()
    {
        if (upgradeManager == null)
        {
            Label("Upgrade_Manager tidak ada di scene.", 12, cInkMuted, TextAlignmentOptions.Center, 40);
            return;
        }

        var taken = upgradeManager.Taken;
        Label("<color=#1e3a5f>Upgrade</color>   Dipilih tiap naik level (" + taken.Count + " jenis)", 13, cInkMuted);

        for (int i = 0; i < taken.Count; i++)
        {
            var d = taken[i];
            if (d == null) continue;
            int n = upgradeManager.GetStacks(d);
            string max = d.maxStacks > 0 ? "/" + d.maxStacks : "";
            Card(d.upgradeName + "  <size=10>x" + n + max + "</size>", d.description, d.icon, d.color,
                 d.StatsText, null, default(Color), false, null);
        }

        if (taken.Count == 0)
            Label("Belum ada upgrade. Naik level untuk memilih upgrade.", 12, cInkMuted, TextAlignmentOptions.Center, 40);
    }

    // =====================================================
    // OPTIONS (volume)
    // =====================================================
    void FillOptions()
    {
        var am = Audio_Manager.Instance;
        if (am == null)
        {
            Label("Audio_Manager tidak ada di scene.", 12, cInkMuted, TextAlignmentOptions.Center, 40);
            return;
        }

        Label("VOLUME", 11, cInkMuted);
        VolumeRow("Master", am.Master, v => am.SetMaster(v));
        VolumeRow("Music", am.Music, v => am.SetMusic(v));
        VolumeRow("SFX", am.Sfx, v => { am.SetSfx(v); am.PlayPreview(); });
    }

    // Satu baris: label + persen + slider 0..1. Tidak memanggil Refresh() saat digeser,
    // supaya slider tidak ikut dihapus dan dibuat ulang.
    void VolumeRow(string label, float value, UnityAction<float> onChange)
    {
        var row = Row(58, RGB(236, 244, 255));

        var nm = T(row.transform, label, 13, cInk, TextAlignmentOptions.Left);
        Place(nm.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -8), new Vector2(200, 18));
        var pct = T(row.transform, Mathf.RoundToInt(value * 100f) + "%", 12, cInkMuted, TextAlignmentOptions.Right);
        Place(pct.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -8), new Vector2(60, 18));

        var sliderRt = R("Slider", row.transform);
        Place(sliderRt, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 14), new Vector2(340, 22));

        // jalur
        var bg = P(sliderRt, "Track", RGB(190, 205, 225));
        bg.rectTransform.anchorMin = new Vector2(0, .5f); bg.rectTransform.anchorMax = new Vector2(1, .5f);
        bg.rectTransform.offsetMin = new Vector2(0, -4); bg.rectTransform.offsetMax = new Vector2(0, 4);

        // isian
        var fillArea = R("Fill Area", sliderRt);
        fillArea.anchorMin = new Vector2(0, .5f); fillArea.anchorMax = new Vector2(1, .5f);
        fillArea.offsetMin = new Vector2(10, -4); fillArea.offsetMax = new Vector2(-10, 4);
        var fill = P(fillArea, "Fill", cPurple);
        fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

        // gagang
        var handleArea = R("Handle Slide Area", sliderRt);
        Stretch(handleArea, 10, 0, 10, 0);
        var handle = P(handleArea, "Handle", Color.white, 2);
        handle.rectTransform.sizeDelta = new Vector2(22, 22);

        var s = sliderRt.gameObject.AddComponent<Slider>();
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = 0f; s.maxValue = 1f;
        s.value = value; // set nilai awal SEBELUM listener dipasang
        s.onValueChanged.AddListener(v =>
        {
            pct.text = Mathf.RoundToInt(v * 100f) + "%";
            onChange(v);
        });
    }

    // ---------- MENU ----------
    struct MenuDef { public string id, name, desc; public Sprite icon; public Color tint; }
    MenuDef[] MenuDefs()
    {
        return new[] {
            new MenuDef { id="Encyclopedia", name="Encyclopedia", desc="All special skills", icon=iconEncyclopedia, tint=cLilac },
            new MenuDef { id="Enemy",        name="Enemy",        desc="Enemy list",         icon=iconEnemy,        tint=cCoral },
            new MenuDef { id="Leaderboard",  name="Leaderboard",  desc="Coin rankings",      icon=iconLeaderboard,  tint=cGold },
            new MenuDef { id="Map",          name="Map",          desc="World map",          icon=iconMap,          tint=cMint },
            new MenuDef { id="Medals",       name="Medals",       desc="Achievements",       icon=iconMedals,       tint=RGB(255,159,69) },
            new MenuDef { id="Options",      name="Options",      desc="Audio settings",     icon=iconOptions,      tint=cPurple },
        };
    }

    void FillMenu()
    {
        if (menuPage == null)
        {
            Label("MENU", 11, cInkMuted);
            var gridHost = R("Grid", content);
            gridHost.gameObject.AddComponent<LayoutElement>().preferredHeight = 3 * 96 + 2 * 12;
            var g = gridHost.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(177, 96); g.spacing = new Vector2(10, 12);
            g.childAlignment = TextAnchor.UpperCenter;
            foreach (var m in MenuDefs())
            {
                var mm = m;
                var tile = P(gridHost, "Tile" + m.id, RGB(236, 246, 255), 3);
                var ic = R("Icon", tile.transform);
                Place(ic, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -6), new Vector2(50, 50));
                if (m.icon != null) { var i = ic.gameObject.AddComponent<Image>(); i.sprite = m.icon; i.preserveAspect = true; }
                else { var f = P(ic, "Fallback", m.tint); Stretch(f.rectTransform); T(f.transform, m.name.Substring(0, 1), 22, Color.white); }
                var nm = T(tile.transform, m.name, 13, cInk);
                Place(nm.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 20), new Vector2(170, 18));
                var ds = T(tile.transform, m.desc, 10, cInkMuted);
                ds.fontStyle = FontStyles.Normal;
                Place(ds.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 4), new Vector2(170, 14));
                B(tile, () => { menuPage = mm.id; Refresh(); });
            }
            return;
        }

        // halaman dalam
        MenuDef cur = default(MenuDef);
        foreach (var m in MenuDefs()) if (m.id == menuPage) cur = m;

        var barRow = R("BackBar", content);
        barRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
        var back = P(barRow, "Back", cPurple, 3);
        Place(back.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(72, 32));
        T(back.transform, "< Menu", 12, Color.white);
        B(back, () => { menuPage = null; Refresh(); });
        var title = T(barRow, cur.name, 15, cInk, TextAlignmentOptions.Left);
        Stretch(title.rectTransform, 84, 0, 0, 0);

        if (menuPage == "Options")
        {
            FillOptions();
        }
        else if (menuPage == "Leaderboard")
        {
            string[] who = { "Kamu", "Rina", "Dewa", "Sari" };
            int[] cn = { coins, 980, 640, 310 };
            Color[] rc = { cGold, RGB(190, 200, 215), RGB(224, 150, 90), RGB(150, 170, 195) };
            for (int i = 0; i < who.Length; i++)
            {
                var row = Row(46, i == 0 ? RGB(214, 246, 228) : RGB(236, 244, 255));
                var rk = P(row.transform, "Rank", rc[i]);
                Place(rk.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(9, 0), new Vector2(30, 30));
                T(rk.transform, (i + 1).ToString(), 14, RGB(60, 36, 8));
                var nm = T(row.transform, who[i], 13, cInk, TextAlignmentOptions.Left);
                Stretch(nm.rectTransform, 48, 0, 100, 0);
                var cc = T(row.transform, cn[i].ToString(), 13, RGB(180, 120, 10), TextAlignmentOptions.Right);
                Stretch(cc.rectTransform, 0, 0, 12, 0);
            }
        }
        else
        {
            var card = Row(170, RGB(214, 226, 242));
            var ic = R("Icon", card.transform);
            Place(ic, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -16), new Vector2(78, 78));
            if (cur.icon != null) { var i = ic.gameObject.AddComponent<Image>(); i.sprite = cur.icon; i.preserveAspect = true; }
            var l1 = T(card.transform, cur.name + " segera hadir", 15, cInk);
            Place(l1.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 52), new Vector2(360, 22));
            var l2 = T(card.transform, "Fitur ini sedang disiapkan.", 12, cInkMuted);
            Place(l2.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 28), new Vector2(360, 18));
        }
    }

    // =====================================================
    // EFEK PICKUP: fase terakhir. Ikon item (yang tadi jatuh di tanah dunia lewat Loot_Drop_Fx)
    // diganti ikon UI di titik layar yang sama, lalu meluncur ke ikon Backpack dan membuatnya bounce.
    // worldPos = posisi dunia item, worldSize = ukuran item di dunia (unit).
    // =====================================================
    public void FlyToBackpack(Sprite icon, Color color, Vector3 worldPos, float worldSize)
    {
        if (canvasRt == null) return;

        Vector2 startLocal = Vector2.zero;
        float sizePx = 48f;
        var cam = Camera.main;
        if (cam != null)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            Vector3 sp2 = cam.WorldToScreenPoint(worldPos + Vector3.right * worldSize);
            float canvasScale = Mathf.Max(0.0001f, canvasRt.lossyScale.x);
            sizePx = Mathf.Max(16f, Mathf.Abs(sp2.x - sp.x) / canvasScale); // sama besar dengan item di layar
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out startLocal);
        }
        StartCoroutine(FlyRoutine(icon, color, startLocal, sizePx));
    }

    // Posisi ikon Backpack dalam koordinat lokal canvas (dihitung ulang tiap frame karena ikon bobbing)
    Vector2 BackpackLocalPos()
    {
        if (backpackBtn == null) return Vector2.zero;
        Vector2 sp = RectTransformUtility.WorldToScreenPoint(null, backpackBtn.position);
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, null, out local);
        return local;
    }

    IEnumerator FlyRoutine(Sprite icon, Color color, Vector2 start, float sizePx)
    {
        var fx = R("PickupFx", canvasRt);
        fx.anchorMin = fx.anchorMax = new Vector2(.5f, .5f);
        fx.pivot = new Vector2(.5f, .5f);
        fx.sizeDelta = new Vector2(sizePx, sizePx);
        fx.localPosition = new Vector3(start.x, start.y, 0f);
        fx.localScale = Vector3.one;
        fx.SetAsLastSibling();
        if (icon != null)
        {
            var img = fx.gameObject.AddComponent<Image>();
            img.sprite = icon; img.preserveAspect = true; img.raycastTarget = false;
        }
        else
        {
            var box = P(fx, "Fallback", color, 0);
            Stretch(box.rectTransform);
            box.raycastTarget = false;
        }

        // meluncur ke ikon Backpack (makin cepat)
        for (float e = 0f; e < pickupFlyTime; e += Time.unscaledDeltaTime)
        {
            float t = e / pickupFlyTime;
            float k = t * t;
            Vector2 p = Vector2.Lerp(start, BackpackLocalPos(), k) + Vector2.up * (Mathf.Sin(t * Mathf.PI) * pickupArcHeight);
            fx.localPosition = new Vector3(p.x, p.y, 0f);
            fx.localScale = Vector3.one * Mathf.Lerp(1f, pickupEndScale, k);
            yield return null;
        }

        Destroy(fx.gameObject);
        punchStart = Time.unscaledTime; // backpack bounce + membesar (dianimasikan di Update)
        PlayPickupSfx();                // bunyi saat item tiba di Backpack
    }

    // SFX pickup lewat Audio_Manager (ikut slider SFX). Kosong = tidak ada suara.
    void PlayPickupSfx()
    {
        if (pickupSfx == null) return;
        if (Audio_Manager.Instance == null) return;

        float pitch = pickupSfxPitch;
        if (pickupSfxPitchRandom > 0f)
            pitch += Random.Range(-pickupSfxPitchRandom, pickupSfxPitchRandom);
        Audio_Manager.Instance.PlaySFX(pickupSfx, pickupSfxVolume, pitch);
    }

    // =====================================================
    // UPDATE: animasi saja (tidak ada shortcut keyboard; menu dibuka lewat klik top bar).
    // Shortcut item X / V ada di Player_Inventory.
    // =====================================================
    float clockT;
    void Update()
    {
        float t = Time.unscaledTime;
        for (int i = 0; i < bobbers.Count; i++)
        {
            float p = ((t + 1.2f * i) % 3.6f) / 3.6f;
            bobbers[i].anchoredPosition = new Vector2(0, 4f * (0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * p)));
        }

        // ikon Backpack membesar lalu bergetar kembali ke normal setiap item tiba
        if (backpackIcon != null)
        {
            float pt = t - punchStart;
            float sc = 1f;
            if (pt < 0.9f) sc = 1f + (backpackPunchScale - 1f) * Mathf.Exp(-6f * pt) * Mathf.Cos(pt * 16f);
            backpackIcon.localScale = Vector3.one * sc;
        }

        for (int i = 0; i < heartImgs.Count; i++)
        {
            if (i >= heartsFull) { heartImgs[i].rectTransform.localScale = Vector3.one; continue; }
            float s = Mathf.Sin((t - i * 0.15f) * (2 * Mathf.PI / 2.3f) * 0.5f);
            heartImgs[i].rectTransform.localScale = Vector3.one * (1 + 0.14f * s * s);
        }
        clockT += Time.unscaledDeltaTime;
        if (clockT > 15f && timeText != null) { clockT = 0; timeText.text = System.DateTime.Now.ToString("HH:mm"); }
    }

    // Hanya dipakai saat testing tanpa Player_Health (geser slider heartsFull di Inspector).
    void OnValidate()
    {
        if (heartImgs.Count == HeartCount && playerHealth == null) RefreshHearts();
    }
}