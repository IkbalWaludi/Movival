using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UI_Style;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// UI toko Secret Shop (v3.5.28). Ditempel otomatis oleh Special_Event_Manager (RequireComponent), jadi satu GameObject
/// dengan Special_Event_Manager. Dibuka oleh Secret_Shop_Ship lewat Open(room).
///
/// - Canvas sendiri "ShopCanvas" (Sorting Order 41, di atas MenuCanvas 40). Jendela memakai ukuran modal yang sama
///   dengan Menu_UI (UI_Style.MainModalSize), gaya panel kayu dari UI_Style.
/// - Game di-pause (Time.timeScale = 0) selama toko terbuka. Hotkey quickbar (Player_Inventory) otomatis diam karena
///   timeScale 0. Ditutup dengan Close Key (Esc), Alt Close Key (E), tombol X, klik backdrop, pindah ruangan, atau player mati.
/// - Dua kategori, pembelian memakai Coin_Wallet.TrySpend:
///   1. Consumables: Item_Data biasa (food / drink / power fruit biasa), beli = Player_Inventory.Add(item, 1). Boleh dibeli
///      berkali-kali. Backpack penuh = ditolak, coin tidak terpotong. Opsi Consumable Offer Count: tampilkan N barang acak
///      per toko (deterministik per seed run lewat Island_Room_Manager.MakeRng, salt SaltShopStock).
///   2. Permanent Power Fruit: dibeli SEKALI, disimpan di Perm_Fruit_Store (PlayerPrefs). Tampil di slot khusus tab Backpack
///      lewat Perm_Fruit_Slot_UI setiap run. Yang sudah dimiliki tampil "Owned".
/// - Daftar permanent fruit didaftarkan ke Perm_Fruit_Store.Register di Awake, supaya buah yang dibeli di run lampau
///   tetap bisa dikenali (PlayerPrefs hanya menyimpan nama asset).
/// </summary>
[DisallowMultipleComponent]
public class Secret_Shop_UI : MonoBehaviour
{
    [System.Serializable]
    public class ShopItem
    {
        public Item_Data item;
        [Tooltip("Harga dalam coin. 0 = gratis.")]
        [Min(0)] public int price = 50;
    }

    public static Secret_Shop_UI Instance { get; private set; }

    /// <summary>
    /// True selama toko terbuka, dan tetap true di frame toko ditutup. Dipakai script lain (mis. Crate_Interaction)
    /// supaya tombol E yang menutup toko tidak ikut membuka crate / membuka kembali toko di frame yang sama.
    /// </summary>
    public static bool IsShopOpen
    {
        get { return Instance != null && (Instance.isOpen || Instance.closeFrame == Time.frameCount); }
    }

    [Header("Umum")]
    [Tooltip("Ikon X untuk tombol close. Kosong = pakai iconClose dari Menu_UI, lalu fallback ke karakter ✕.")]
    public Sprite iconClose;
    [Tooltip("Font TMP (Fredoka). Kosong = pakai font Menu_UI.")]
    public TMP_FontAsset font;
    [Range(0.5f, 3f)] public float uiScale = 1.6f;
    [Tooltip("Tombol penutup toko.")]
    public KeyCode closeKey = KeyCode.Escape;
    [Tooltip("Tombol penutup kedua (default sama dengan tombol buka kapal, E).")]
    public KeyCode altCloseKey = KeyCode.E;

    [Header("Consumables")]
    [Tooltip("Barang yang dijual. Boleh dibeli berkali-kali.")]
    public List<ShopItem> consumables = new List<ShopItem>();
    [Tooltip("0 = tampilkan semua. N > 0 = tampilkan N barang acak per toko (urutan asli dipertahankan).")]
    [Min(0)] public int consumableOfferCount = 0;

    [Header("Permanent Power Fruit")]
    [Tooltip("Power Fruit permanen. Dibeli sekali, otomatis ada di Backpack tiap run.")]
    public List<ShopItem> permanentFruits = new List<ShopItem>();

    [Header("SFX (opsional, kosong = tanpa suara)")]
    public AudioClip buySfx;
    public AudioClip failSfx;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    /// <summary>Boleh dibuka sekarang (belum terbuka dan menu utama tidak terbuka).</summary>
    public bool CanOpen { get { return !isOpen && !Menu_UI.IsOpen && closeFrame != Time.frameCount; } }

    // layout (sama dengan Menu_UI)
    const float TopH = 58f;
    const float BodyPad = 14f;

    bool isOpen;
    int openFrame;
    int closeFrame = -1;
    float prevTimeScale = 1f;
    Island_Room_Manager.RoomInfo currentRoom;

    RectTransform canvasRt, root, winRt, content;
    CanvasGroup group;
    TextMeshProUGUI toastText;
    float toastUntil;
    Player_Health playerHealth;

    // pembaruan di tempat (tanpa membangun ulang daftar, supaya posisi scroll tidak lompat)
    readonly List<System.Action> refreshers = new List<System.Action>();

    // ===================== UNITY =====================

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;

        // Daftarkan semua permanent fruit supaya Perm_Fruit_Store.Owned() bisa mengubah nama tersimpan jadi Item_Data.
        for (int i = 0; i < permanentFruits.Count; i++)
            if (permanentFruits[i] != null) Perm_Fruit_Store.Register(permanentFruits[i].item);
    }

    void OnDestroy()
    {
        if (isOpen) RestoreTime();
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!isOpen) return;

        if (group != null && group.alpha < 1f)
            group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime / 0.18f);

        // Tutup kalau event shop sudah tidak aktif (pindah ruangan) atau player mati.
        Special_Event_Manager sem = Special_Event_Manager.Instance;
        if (sem == null || sem.ActiveEvent != Special_Event_Type.Shop) { Close(); return; }
        if (playerHealth != null && playerHealth.IsDead) { Close(); return; }

        // Frame yang sama dengan Open() dilewati supaya E yang membuka tidak langsung menutup.
        if (Time.frameCount != openFrame && (KeyPressed(closeKey) || KeyPressed(altCloseKey)))
        {
            Close();
            return;
        }

        if (toastText != null && toastText.text.Length > 0 && Time.unscaledTime > toastUntil) toastText.text = "";
    }

    // ===================== API =====================

    public void Open(Island_Room_Manager.RoomInfo room)
    {
        if (isOpen) return;

        currentRoom = room;
        Build();
        Populate();

        playerHealth = FindFirstObjectByType<Player_Health>();

        root.gameObject.SetActive(true);
        group.alpha = 0f;
        ApplyMainModalSize(winRt);

        prevTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;

        isOpen = true;
        openFrame = Time.frameCount;
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        closeFrame = Time.frameCount;
        if (root != null) root.gameObject.SetActive(false);
        RestoreTime();
        if (Audio_Manager.Instance != null) Audio_Manager.Instance.SaveSettings();
    }

    void RestoreTime()
    {
        // Hanya dipulihkan kalau masih 0 (jangan menimpa pause lain, mis. pilihan kartu upgrade).
        if (Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = prevTimeScale > 0f ? prevTimeScale : 1f;
    }

    /// <summary>Tombol ditekan frame ini. Mendukung Input Manager lama dan Input System baru.</summary>
    public static bool KeyPressed(KeyCode k)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(k)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            string n = k.ToString();
            if (n.StartsWith("Alpha")) n = "Digit" + n.Substring(5);
            Key key;
            if (System.Enum.TryParse(n, out key) && kb[key].wasPressedThisFrame) return true;
        }
#endif
        return false;
    }

    // ===================== BANGUN UI =====================

    void Build()
    {
        if (canvasRt != null) return;

        Menu_UI menu = Menu_UI.Instance;
        if (font == null && menu != null) font = menu.font;

        canvasRt = MakeCanvas(transform, "ShopCanvas", 41, uiScale);

        var bd = R("Backdrop", canvasRt); Stretch(bd);
        var bdImg = bd.gameObject.AddComponent<Image>();
        bdImg.color = cBackdrop; bdImg.raycastTarget = true;
        var bdBtn = bd.gameObject.AddComponent<Button>();
        bdBtn.transition = Selectable.Transition.None;
        bdBtn.navigation = new Navigation { mode = Navigation.Mode.None };
        bdBtn.onClick.AddListener(Close);
        root = bd;
        group = bd.gameObject.AddComponent<CanvasGroup>();

        var win = MainModalPanel(bd, "Window", 10);
        winRt = win.rectTransform;
        win.raycastTarget = true;
        var wb = win.gameObject.AddComponent<Button>();   // klik window tidak menutup
        wb.transition = Selectable.Transition.None;
        wb.navigation = new Navigation { mode = Navigation.Mode.None };

        // header
        var header = R("Header", win.transform);
        PlaceA(header, TL, TR, TC, Vector2.zero, new Vector2(0f, TopH));
        var hbg = header.gameObject.AddComponent<Image>();
        hbg.color = Hex(58, 34, 22, 0.30f); hbg.raycastTarget = false;
        var line = R("Line", header);
        PlaceA(line, BL, BR, BC, Vector2.zero, new Vector2(0f, 1f));
        var li = line.gameObject.AddComponent<Image>(); li.color = cOutline; li.raycastTarget = false;

        var title = Txt(header, font, "SECRET SHOP", 16f, cText, TextAlignmentOptions.Left, true, 2.5f);
        Place(title.rectTransform, ML, ML, new Vector2(BodyPad, 0f), new Vector2(190f, 30f));

        toastText = Txt(header, font, "", 11f, cGold, TextAlignmentOptions.Right, true, 1f);
        Place(toastText.rectTransform, MR, MR, new Vector2(-BodyPad - 40f, 0f), new Vector2(170f, 36f));
        toastText.raycastTarget = false;
        toastText.overflowMode = TextOverflowModes.Ellipsis;

        var close = Box(header, "Close", cTabInactiveFill, cOutline, 6, 2);
        Place(close.rectTransform, MR, MR, new Vector2(-BodyPad, 0f), new Vector2(30f, 30f));
        var ch = Hoverable(close, cTabHoverFill, cAccent, 0.95f);

        // Ikon close: prioritas field sendiri, lalu iconClose Menu_UI, terakhir teks "✕".
        Sprite closeSprite = iconClose != null ? iconClose : (menu != null ? menu.iconClose : null);
        if (closeSprite != null)
        {
            if (closeSprite.texture != null) closeSprite.texture.filterMode = FilterMode.Point;
            var crt = R("Ico", close.transform);
            Stretch(crt, 7f, 7f, 7f, 7f);
            var cImg = crt.gameObject.AddComponent<Image>();
            cImg.sprite = closeSprite;
            cImg.preserveAspect = true;
            cImg.raycastTarget = false;
            cImg.color = cTextDim;
        }
        else
        {
            var cx = Txt(close.transform, font, "✕", 17f, cTextDim, TextAlignmentOptions.Center, false);
            ch.SetLabel(cx, cTextDim, cText);
        }

Click(close, Close);

        // body (ScrollRect, sama seperti Menu_UI)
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

        root.gameObject.SetActive(false);
    }

    // Isi daftar barang. Dibangun ulang tiap Open (stok acak bisa beda per toko).
    void Populate()
    {
        foreach (Transform c in content) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
        refreshers.Clear();
        if (toastText != null) toastText.text = "";

        BuildBalance();

        // Consumables
        List<ShopItem> offer = PickConsumables();
        SectionHeader("Consumables", offer.Count + " items");
        if (offer.Count == 0) Note("Nothing for sale here yet.", 12f, cTextMute, 36f);
        for (int i = 0; i < offer.Count; i++) BuildRow(offer[i], false);

        // Permanent power fruit
        List<ShopItem> perm = ValidList(permanentFruits);
        SectionHeader("Permanent Power Fruit", "Buy once");
        Note("Appears in your Backpack at the start of every run.", 11f, cTextMute, 24f);
        if (perm.Count == 0) Note("Nothing for sale here yet.", 12f, cTextMute, 36f);
        for (int i = 0; i < perm.Count; i++) BuildRow(perm[i], true);

        content.anchoredPosition = Vector2.zero;
    }

    void BuildBalance()
    {
        Menu_UI menu = Menu_UI.Instance;
        Sprite coinIcon = menu != null ? menu.iconCoin : null;

        var row = Box(content, "Balance", W(0.05f), W(0.09f), 8);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

        var ico = R("Ico", row.transform);
        Place(ico, ML, ML, new Vector2(12f, 0f), new Vector2(26f, 26f));
        IconIn(ico, coinIcon, "$", 0f, 18f);

        var nm = Txt(row.transform, font, "Your coins", 13f, cText, TextAlignmentOptions.Left);
        Place(nm.rectTransform, ML, ML, new Vector2(46f, 0f), new Vector2(160f, 20f));

        var amt = Txt(row.transform, font, "", 16f, cGold, TextAlignmentOptions.Right);
        Place(amt.rectTransform, MR, MR, new Vector2(-14f, 0f), new Vector2(150f, 24f));
        refreshers.Add(() => { if (amt != null) amt.text = FormatCoins(Coin_Wallet.Total); });
        amt.text = FormatCoins(Coin_Wallet.Total);
    }

    void BuildRow(ShopItem entry, bool permanent)
    {
        Item_Data it = entry.item;
        int price = entry.price;

        var row = Box(content, "Row", W(0.05f), W(0.09f), 8);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 72f;

        var ico = Box(row.transform, "Ico", W(0.07f), Color.clear, 6);
        Place(ico.rectTransform, ML, ML, new Vector2(10f, 0f), new Vector2(42f, 42f));
        IconIn(ico.transform, it.icon, string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper(), 6f, 20f);

        var nm = Txt(row.transform, font, it.itemName, 14f, cText, TextAlignmentOptions.TopLeft);
        Place(nm.rectTransform, TL, TL, new Vector2(64f, -9f), new Vector2(200f, 20f));
        var ds = Txt(row.transform, font, it.description, 11f, cTextDim, TextAlignmentOptions.TopLeft, false);
        Place(ds.rectTransform, TL, TL, new Vector2(64f, -30f), new Vector2(200f, 36f));
        ds.overflowMode = TextOverflowModes.Ellipsis;

        var btn = Box(row.transform, "Buy", cGold, Color.clear, 6);
        Place(btn.rectTransform, MR, MR, new Vector2(-10f, 0f), new Vector2(96f, 34f));
        var label = Txt(btn.transform, font, "", 12f, cInk, TextAlignmentOptions.Center, true, 1.5f);
        var hv = Hoverable(btn, Brighten(cGold), Color.clear, 0.96f);

        System.Action refresh = () =>
        {
            if (btn == null) return;
            bool owned = permanent && Perm_Fruit_Store.Owns(it);
            bool afford = Coin_Wallet.Total >= price;

            if (owned)
            {
                label.text = "Owned";
                label.color = cTextMute;
                hv.SetColors(W(0.07f), W(0.07f), Color.clear, Color.clear);
            }
            else if (afford)
            {
                label.text = price <= 0 ? "Free" : "Buy  " + FormatCoins(price);
                label.color = cInk;
                hv.SetColors(cGold, Brighten(cGold), Color.clear, Color.clear);
            }
            else
            {
                label.text = FormatCoins(price);
                label.color = cTextMute;
                hv.SetColors(W(0.07f), W(0.10f), Color.clear, Color.clear);
            }
        };
        refreshers.Add(refresh);
        refresh();

        Click(btn, () => TryBuy(it, price, permanent));
    }

    // ===================== PEMBELIAN =====================

    void TryBuy(Item_Data it, int price, bool permanent)
    {
        if (it == null) return;

        if (permanent)
        {
            if (Perm_Fruit_Store.Owns(it)) { Toast("Already owned", cTextDim, false); return; }
            if (Coin_Wallet.Total < price) { Toast("Not enough coins", cRed, true); return; }

            // Simpan dulu, baru potong coin (kalau penyimpanan gagal, coin tidak hilang).
            if (!Perm_Fruit_Store.Add(it)) { Toast("Already owned", cTextDim, false); return; }
            if (price > 0) Coin_Wallet.TrySpend(price);

            Toast(it.itemName + " unlocked! See Backpack", cGreen, false);
            PlaySfx(buySfx);
        }
        else
        {
            Player_Inventory inv = FindFirstObjectByType<Player_Inventory>();
            if (inv == null) { Toast("Backpack not found", cRed, true); return; }
            if (Coin_Wallet.Total < price) { Toast("Not enough coins", cRed, true); return; }

            int left = inv.Add(it, 1);
            if (left > 0) { Toast("Backpack is full", cRed, true); return; }   // tidak ada yang masuk, coin utuh
            if (price > 0) Coin_Wallet.TrySpend(price);

            Toast("Bought " + it.itemName, cGreen, false);
            PlaySfx(buySfx);
        }

        for (int i = 0; i < refreshers.Count; i++) refreshers[i]();
    }

    void Toast(string text, Color c, bool fail)
    {
        if (toastText != null)
        {
            toastText.text = text;
            toastText.color = c;
            toastUntil = Time.unscaledTime + 2.2f;
        }
        if (fail) PlaySfx(failSfx);
    }

    void PlaySfx(AudioClip clip)
    {
        if (clip == null) return;
        if (Audio_Manager.Instance != null) Audio_Manager.Instance.PlaySFX(clip, sfxVolume, 1f);
        else AudioSource.PlayClipAtPoint(clip, Vector3.zero, sfxVolume);
    }

    // ===================== DATA =====================

    static List<ShopItem> ValidList(List<ShopItem> src)
    {
        var result = new List<ShopItem>();
        if (src == null) return result;
        for (int i = 0; i < src.Count; i++)
            if (src[i] != null && src[i].item != null) result.Add(src[i]);
        return result;
    }

    // Consumables yang ditawarkan. Offer Count > 0 = N acak, deterministik per seed run + nomor ruangan.
    List<ShopItem> PickConsumables()
    {
        List<ShopItem> valid = ValidList(consumables);
        int n = consumableOfferCount;
        if (n <= 0 || valid.Count <= n) return valid;

        System.Random rng = Island_Room_Manager.MakeRng(currentRoom, Special_Event_Manager.SaltShopStock);

        var idx = new List<int>();
        for (int i = 0; i < valid.Count; i++) idx.Add(i);
        for (int i = idx.Count - 1; i > 0; i--)   // Fisher-Yates
        {
            int j = rng.Next(i + 1);
            int tmp = idx[i]; idx[i] = idx[j]; idx[j] = tmp;
        }
        idx = idx.GetRange(0, n);
        idx.Sort();   // pertahankan urutan asli di daftar

        var result = new List<ShopItem>();
        for (int i = 0; i < idx.Count; i++) result.Add(valid[idx[i]]);
        return result;
    }

    // ===================== HELPER UI =====================

    static string FormatCoins(int n)
    {
        return n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
    }

    void IconIn(Transform parent, Sprite s, string letter, float pad, float letterSize)
    {
        if (s != null)
        {
            if (s.texture != null) s.texture.filterMode = FilterMode.Point;
            var r = R("Icon", parent); Stretch(r, pad, pad, pad, pad);
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = s; i.preserveAspect = true; i.raycastTarget = false;
        }
        else if (!string.IsNullOrEmpty(letter))
        {
            Txt(parent, font, letter, letterSize, cGold);
        }
    }

    void Note(string text, float size, Color c, float h)
    {
        var r = R("Note", content);
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        Txt(r, font, text, size, c, TextAlignmentOptions.Center, false);
    }

    // sama seperti Menu_UI.SectionHeader
    void SectionHeader(string title, string cap)
    {
        var r = R("Header", content);
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = 47f;
        var t = Txt(r, font, title, 15f, cText, TextAlignmentOptions.Left, true, 2.5f);
        Stretch(t.rectTransform, 0, 16, 0, 8);
        var c = Txt(r, font, cap, 12f, cTextMute, TextAlignmentOptions.Right, false);
        Stretch(c.rectTransform, 0, 16, 0, 8);
        var line = R("Line", r);
        PlaceA(line, BL, BR, BC, new Vector2(0f, 4f), new Vector2(0f, 1f));
        var li = line.gameObject.AddComponent<Image>(); li.color = cOutline; li.raycastTarget = false;
    }
}