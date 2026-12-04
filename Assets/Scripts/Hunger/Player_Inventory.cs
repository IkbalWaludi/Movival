using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Inventory player (slot + stack). Pasang di Player, bersama Player_Hunger, Player_Thirst, dan Player_Health.
/// - Add(item, jumlah): dipakai Crate_Loot. Mengembalikan sisa yang tidak muat.
/// - ConsumeAt(index): pakai item di slot itu (tombol "Consume" di Menu_UI).
/// - FeedMonkeyAt(index): beri item di slot itu ke Monkey (tombol "Feed Monkey" di Menu_UI).
///   Item langsung berkurang, ikon melayang dari Player ke Monkey (Monkey_Feed_Fx), dan efeknya
///   (hunger/thirst/HP monyet) diterapkan saat ikon tiba.
/// - Quickbar (v3.5.26): 4 slot cepat yang terisi OTOMATIS berurutan (1 -> 2 -> 3 -> 4) saat pickup.
///   Satu jenis item = satu slot (pickup item yang sama menambah jumlah di slot yang sudah ada).
///   Item ke-5 dst. menunggu, lalu masuk ke slot yang itemnya habis (urut waktu pickup).
///   Tombol 1-4 = pakai slot itu; Q = ganti target quickbar (Player <-> Monkey).
/// - Hotkey: X = makan Food pertama yang berguna, V = minum Drink pertama yang berguna (selalu untuk player).
///   Semua hotkey tidak aktif saat player mati, Menu_UI terbuka, atau game di-pause (mis. pilih kartu upgrade).
/// - SFX makan / minum: 4 klip global di komponen ini (player eat/drink, monkey eat/drink),
///   dipilih berdasarkan Item_Type (Food = eat, Drink = drink). Tidak perlu diisi per item.
/// - v3.5.28 Power Fruit PERMANEN (Perm_Fruit_Store, tidak ada di slot inventory, tidak habis):
///   UsePermanent(item) = aktifkan di Player, FeedMonkeyPermanent(item) = kirim ke Monkey. Jalur efeknya SAMA dengan
///   consumable (SFX makan player; ikon melayang Monkey_Feed_Fx + SFX saat tiba), tapi item tidak berkurang, tanpa
///   hunger/thirst/heal, dan tanpa batas waktu. Satu buah hanya aktif di SATU target: mengaktifkan di target lain
///   memindahkannya. Dipakai Perm_Fruit_Slot_UI.
/// </summary>
[DisallowMultipleComponent]
public class Player_Inventory : MonoBehaviour
{
    [Serializable]
    public class Slot
    {
        public Item_Data item;
        public int count;
        public bool IsEmpty { get { return item == null || count <= 0; } }
    }

    /// <summary>Siapa yang memakai item saat slot quickbar dipakai.</summary>
    public enum QuickTarget { Player, Monkey }

    public const int QuickSlotCount = 4;

    [Header("Inventory")]
    [Min(1)] public int slotCount = 8;
    public List<Slot> slots = new List<Slot>();

    [Header("Quick use")]
    [Tooltip("Hotkey X (Food) dan V (Drink), selalu untuk player.")]
    public bool enableQuickEat = true;

    [Header("Quickbar (slot 1-4)")]
    [Tooltip("Tombol 1-4 memakai item di slot quickbar, Q mengganti target (Player / Monkey).")]
    public bool enableQuickbarHotkeys = true;
    [Tooltip("Target awal quickbar. Diganti saat main lewat tombol Q.")]
    public QuickTarget quickTarget = QuickTarget.Player;
    [Tooltip("Suara saat target quickbar diganti (Q). Kosong = tanpa suara.")]
    public AudioClip switchTargetSfx;
    [Range(0f, 1f)] public float switchTargetSfxVolume = 0.8f;

    [Header("Feed Monkey")]
    [Tooltip("Kosong = dicari otomatis di scene (Monkey_Health). Hunger dan Thirst diambil dari GameObject yang sama.")]
    public Monkey_Health monkeyHealth;
    public Monkey_Hunger monkeyHunger;
    public Monkey_Thirst monkeyThirst;
    [Tooltip("Pengaturan animasi ikon melayang dari Player ke Monkey.")]
    public Monkey_Feed_Fx.Settings feedFx = new Monkey_Feed_Fx.Settings();

    [Header("SFX Makan / Minum")]
    [Tooltip("Dimainkan saat player makan item bertipe Food.")]
    public AudioClip playerEatSfx;
    [Tooltip("Dimainkan saat player minum item bertipe Drink.")]
    public AudioClip playerDrinkSfx;
    [Tooltip("Dimainkan saat ikon Food tiba di monyet. Kosong = monyet tidak bersuara.")]
    public AudioClip monkeyEatSfx;
    [Tooltip("Dimainkan saat ikon Drink tiba di monyet. Kosong = monyet tidak bersuara.")]
    public AudioClip monkeyDrinkSfx;
    [Range(0f, 1f)] public float eatDrinkSfxVolume = 1f;
    [Tooltip("Variasi pitch acak (0 = tanpa variasi).")]
    [Range(0f, 0.3f)] public float eatDrinkPitchRandom = 0.05f;

    /// <summary>Isi inventory berubah (tambah / pakai). Quickbar sudah tersinkron saat event ini dipanggil.</summary>
    public event Action Changed;
    /// <summary>Item berhasil ditambah (item, jumlah). Bisa dipakai untuk toast "+1 Apple".</summary>
    public event Action<Item_Data, int> ItemAdded;
    /// <summary>Item dipakai (dimakan / diminum). v3.5.28: juga dipicu saat buah permanen diaktifkan di Player.</summary>
    public event Action<Item_Data> ItemConsumed;
    /// <summary>Item diberikan ke Monkey (dipicu saat tombol ditekan, sebelum ikon tiba). v3.5.28: juga untuk buah permanen.</summary>
    public event Action<Item_Data> ItemFedToMonkey;
    /// <summary>Target quickbar diganti (tombol Q atau SetQuickTarget).</summary>
    public event Action<QuickTarget> QuickTargetChanged;

    Player_Hunger hunger;
    Player_Thirst thirst;
    Player_Health health;

    float nextMonkeySearch;
    float feedBusyUntil;

    // quickbar
    readonly Item_Data[] quick = new Item_Data[QuickSlotCount];
    readonly List<Item_Data> pickupOrder = new List<Item_Data>();   // urutan pickup, untuk antrean slot
    int pausedFrame = -10;

    void Awake()
    {
        hunger = GetComponent<Player_Hunger>();
        thirst = GetComponent<Player_Thirst>();
        health = GetComponent<Player_Health>();
        while (slots.Count < slotCount) slots.Add(new Slot());

        // Item yang sudah ada di Inspector ikut masuk quickbar (urut slot inventory)
        foreach (var s in slots)
            if (!s.IsEmpty) RegisterPickup(s.item);
        SyncQuickSlots();
    }

    void Update()
    {
        // Saat pause (timeScale 0, mis. pilih kartu upgrade dengan 1/2/3) hotkey diabaikan,
        // termasuk 1 frame setelahnya supaya tombol pemilih kartu tidak ikut memakai slot.
        if (Time.timeScale <= 0f) { pausedFrame = Time.frameCount; return; }
        if (Time.frameCount - pausedFrame <= 1) return;
        if (Menu_UI.IsOpen) return;
        if (health != null && health.IsDead) return;

        if (enableQuickbarHotkeys)
        {
            if (TargetKeyPressed()) ToggleQuickTarget();
            for (int i = 0; i < QuickSlotCount; i++)
            {
                if (!NumberKeyPressed(i)) continue;
                UseQuickSlot(i);
                break;
            }
        }

        if (enableQuickEat)
        {
            if (FoodKeyPressed()) QuickUse(Item_Type.Food);
            else if (DrinkKeyPressed()) QuickUse(Item_Type.Drink);
        }
    }

    // =====================================================
    // INPUT
    // =====================================================
    static bool FoodKeyPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.X)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k != null && k.xKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    static bool DrinkKeyPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.V)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k != null && k.vKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    static bool TargetKeyPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Q)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k != null && k.qKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    /// <summary>Tombol angka 1-4 (baris angka atau numpad). i = 0..3.</summary>
    static bool NumberKeyPressed(int i)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k != null)
        {
            switch (i)
            {
                case 0: if (k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame) return true; break;
                case 1: if (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame) return true; break;
                case 2: if (k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame) return true; break;
                case 3: if (k.digit4Key.wasPressedThisFrame || k.numpad4Key.wasPressedThisFrame) return true; break;
            }
        }
#endif
        return false;
    }

    // =====================================================
    // TAMBAH
    // =====================================================
    /// <summary>Tambah item. Return: jumlah yang TIDAK muat (0 = semua masuk).</summary>
    public int Add(Item_Data item, int amount)
    {
        if (item == null || amount <= 0) return amount;
        int remaining = amount;
        int stackMax = Mathf.Max(1, item.maxStack);

        // 1) isi stack yang sudah ada
        for (int i = 0; i < slots.Count && remaining > 0; i++)
        {
            var s = slots[i];
            if (s.IsEmpty || s.item != item || s.count >= stackMax) continue;
            int add = Mathf.Min(remaining, stackMax - s.count);
            s.count += add;
            remaining -= add;
        }
        // 2) pakai slot kosong
        for (int i = 0; i < slots.Count && remaining > 0; i++)
        {
            var s = slots[i];
            if (!s.IsEmpty) continue;
            int add = Mathf.Min(remaining, stackMax);
            s.item = item;
            s.count = add;
            remaining -= add;
        }

        int added = amount - remaining;
        if (added > 0)
        {
            RegisterPickup(item);
            if (ItemAdded != null) ItemAdded(item, added);
            NotifyChanged();
        }
        return remaining;
    }

    public int CountOf(Item_Data item)
    {
        int n = 0;
        foreach (var s in slots) if (!s.IsEmpty && s.item == item) n += s.count;
        return n;
    }

    /// <summary>Index slot inventory pertama yang berisi item ini (-1 = tidak ada).</summary>
    public int IndexOf(Item_Data item)
    {
        if (item == null) return -1;
        for (int i = 0; i < slots.Count; i++)
            if (!slots[i].IsEmpty && slots[i].item == item) return i;
        return -1;
    }

    // Sinkronkan quickbar lalu kabari UI
    void NotifyChanged()
    {
        SyncQuickSlots();
        if (Changed != null) Changed();
    }

    // =====================================================
    // QUICKBAR (slot 1-4)
    // =====================================================
    /// <summary>Item di slot quickbar i (0..3), null = kosong.</summary>
    public Item_Data GetQuickItem(int i)
    {
        return (i >= 0 && i < QuickSlotCount) ? quick[i] : null;
    }

    /// <summary>Slot quickbar (0..3) yang memegang item ini, -1 = tidak ada.</summary>
    public int QuickIndexOf(Item_Data item)
    {
        if (item == null) return -1;
        for (int i = 0; i < QuickSlotCount; i++) if (quick[i] == item) return i;
        return -1;
    }

    /// <summary>Apakah slot quickbar i akan berguna untuk target sekarang?</summary>
    public bool CanUseQuickSlot(int i)
    {
        Item_Data item = GetQuickItem(i);
        if (item == null) return false;
        return quickTarget == QuickTarget.Player ? CanUse(item) : CanFeedMonkey(item);
    }

    /// <summary>Pakai item di slot quickbar i untuk target sekarang (Player = makan, Monkey = feed).</summary>
    public bool UseQuickSlot(int i)
    {
        Item_Data item = GetQuickItem(i);
        int index = IndexOf(item);
        if (index < 0) return false;
        return quickTarget == QuickTarget.Player ? ConsumeAt(index) : FeedMonkeyAt(index);
    }

    public void ToggleQuickTarget()
    {
        SetQuickTarget(quickTarget == QuickTarget.Player ? QuickTarget.Monkey : QuickTarget.Player);
    }

    public void SetQuickTarget(QuickTarget t)
    {
        if (quickTarget == t) return;
        quickTarget = t;
        PlaySwitchSfx();
        if (QuickTargetChanged != null) QuickTargetChanged(t);
    }

    void RegisterPickup(Item_Data item)
    {
        if (item != null && !pickupOrder.Contains(item)) pickupOrder.Add(item);
    }

    // Slot yang itemnya habis dikosongkan, lalu slot kosong diisi berurutan (1 -> 4)
    // dengan item yang belum punya slot, urut waktu pickup.
    void SyncQuickSlots()
    {
        pickupOrder.RemoveAll(it => it == null || CountOf(it) <= 0);

        for (int i = 0; i < QuickSlotCount; i++)
            if (quick[i] != null && CountOf(quick[i]) <= 0) quick[i] = null;

        for (int i = 0; i < QuickSlotCount; i++)
        {
            if (quick[i] != null) continue;
            foreach (var it in pickupOrder)
            {
                if (QuickIndexOf(it) >= 0) continue;
                quick[i] = it;
                break;
            }
        }
    }

    void PlaySwitchSfx()
    {
        if (switchTargetSfx == null) return;
        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(switchTargetSfx, switchTargetSfxVolume, 1f);
        else
            AudioSource.PlayClipAtPoint(switchTargetSfx, transform.position, switchTargetSfxVolume);
    }

    // =====================================================
    // PAKAI (makan / minum)
    // =====================================================
    /// <summary>Power Fruit yang sama sudah aktif (tanpa batas waktu) di pemilik komponen ini? Dipakai player dan monyet.</summary>
    static bool HasPower(Component who, Item_Data item)
    {
        if (who == null || item == null) return false;
        var pf = who.GetComponent<Power_Fruit_Controller>();
        return pf != null && pf.Active == item.powerFruit && item.powerDuration <= 0f;
    }

    /// <summary>Apakah item ini akan berguna kalau dipakai sekarang? (salah satu efeknya masih ada manfaatnya)</summary>
    public bool CanUse(Item_Data item)
    {
        if (item == null) return false;
        if (health != null && health.IsDead) return false;

        if (item.type == Item_Type.PowerFruit) return item.powerFruit != Power_Fruit_Type.None && !HasPower(this, item);   // sudah aktif (tanpa batas waktu) = tidak perlu dimakan lagi

        bool hungerUseful = hunger != null && item.hungerRestore > 0 && !hunger.IsFull;
        bool thirstUseful = thirst != null && item.thirstRestore > 0 && !thirst.IsFull;
        bool healUseful = health != null && item.healAmount > 0 && health.CurrentHealth < health.maxHealth;
        return hungerUseful || thirstUseful || healUseful;
    }

    /// <summary>Pakai satu item di slot index. Return true kalau berhasil.</summary>
    public bool ConsumeAt(int index)
    {
        if (index < 0 || index >= slots.Count) return false;
        var s = slots[index];
        if (s.IsEmpty || !CanUse(s.item)) return false;

        Item_Data item = s.item;
        if (item.type == Item_Type.PowerFruit)
        {
            var pf = GetComponent<Power_Fruit_Controller>();
            if (pf == null) pf = gameObject.AddComponent<Power_Fruit_Controller>();
            pf.Equip(item);
        }
        if (hunger != null && item.hungerRestore > 0) hunger.Restore(item.hungerRestore);
        if (thirst != null && item.thirstRestore > 0) thirst.Restore(item.thirstRestore);
        if (health != null && item.healAmount > 0) health.Heal(item.healAmount);

        s.count--;
        if (s.count <= 0) { s.item = null; s.count = 0; }

        PlayUseSfx(item, false);
        if (ItemConsumed != null) ItemConsumed(item);
        NotifyChanged();
        return true;
    }

    /// <summary>Pakai item pertama bertipe tertentu yang berguna (hotkey X / V).</summary>
    public bool QuickUse(Item_Type type)
    {
        for (int i = 0; i < slots.Count; i++)
            if (!slots[i].IsEmpty && slots[i].item.type == type && CanUse(slots[i].item))
                return ConsumeAt(i);
        return false;
    }

    // =====================================================
    // BERI MAKAN / MINUM KE MONKEY
    // =====================================================
    /// <summary>Monkey ada di scene dan masih hidup.</summary>
    public bool MonkeyAlive
    {
        get
        {
            ResolveMonkey();
            return monkeyHealth != null && !monkeyHealth.IsDead;
        }
    }

    /// <summary>Apakah item ini berguna untuk Monkey sekarang? (hunger, thirst, atau HP monyet belum penuh)</summary>
    public bool CanFeedMonkey(Item_Data item)
    {
        if (item == null) return false;
        if (health != null && health.IsDead) return false;
        if (item.type == Item_Type.PowerFruit) return item.powerFruit != Power_Fruit_Type.None && MonkeyAlive && !HasPower(monkeyHealth, item);
        if (!MonkeyAlive) return false;

        bool hungerUseful = monkeyHunger != null && item.hungerRestore > 0 && !monkeyHunger.IsFull;
        bool thirstUseful = monkeyThirst != null && item.thirstRestore > 0 && !monkeyThirst.IsFull;
        bool healUseful = item.healAmount > 0 && !monkeyHealth.IsFull;
        return hungerUseful || thirstUseful || healUseful;
    }

    /// <summary>
    /// Beri satu item di slot index ke Monkey. Item langsung berkurang; efeknya diterapkan saat
    /// ikon (Monkey_Feed_Fx) tiba di Monkey. Return true kalau berhasil.
    /// Selama ikon masih melayang, pemberian berikutnya ditolak (supaya tidak ada item terbuang).
    /// </summary>
    public bool FeedMonkeyAt(int index)
    {
        if (index < 0 || index >= slots.Count) return false;
        if (Time.unscaledTime < feedBusyUntil) return false;
        var s = slots[index];
        if (s.IsEmpty || !CanFeedMonkey(s.item)) return false;

        Item_Data item = s.item;
        Monkey_Health mh = monkeyHealth;
        Monkey_Hunger mhu = monkeyHunger;
        Monkey_Thirst mt = monkeyThirst;

        s.count--;
        if (s.count <= 0) { s.item = null; s.count = 0; }

        feedBusyUntil = Time.unscaledTime + feedFx.TotalTime + 0.05f;
        Monkey_Feed_Fx.Spawn(item.icon, item.color, transform, mh.transform, feedFx,
                             () => ApplyFeedToMonkey(item, mh, mhu, mt));

        if (ItemFedToMonkey != null) ItemFedToMonkey(item);
        NotifyChanged();
        return true;
    }

    // Dipanggil saat ikon tiba di Monkey
    void ApplyFeedToMonkey(Item_Data item, Monkey_Health mh, Monkey_Hunger mhu, Monkey_Thirst mt)
    {
        if (mh != null && !mh.IsDead)
        {
            if (item.type == Item_Type.PowerFruit)
            {
                // Monyet mendapat power-nya (dipakai saat monyet menyerang, lihat Power_Fruit_Controller)
                var mpf = mh.GetComponent<Power_Fruit_Controller>();
                if (mpf == null) mpf = mh.gameObject.AddComponent<Power_Fruit_Controller>();
                mpf.Equip(item);
            }
            if (mhu != null && item.hungerRestore > 0) mhu.Restore(item.hungerRestore);
            if (mt != null && item.thirstRestore > 0) mt.Restore(item.thirstRestore);
            if (item.healAmount > 0) mh.Heal(item.healAmount);
        }
        if (this != null) PlayUseSfx(item, true);
    }

    // =====================================================
    // POWER FRUIT PERMANEN (v3.5.28)
    // =====================================================
    // Buah permanen (Perm_Fruit_Store) tidak ada di slot inventory dan tidak habis. Jalur efeknya SAMA dengan consumable:
    //  - Player : SFX makan (PlayUseSfx) + event ItemConsumed.
    //  - Monkey : ikon melayang dari Player ke Monkey (Monkey_Feed_Fx), power + SFX diterapkan saat ikon tiba, event ItemFedToMonkey.
    // Bedanya: item TIDAK berkurang, tanpa hunger / thirst / heal, tanpa batas waktu (duration 0).
    // Aturan: satu buah hanya aktif di SATU target (Player ATAU Monkey). Mengaktifkan di target lain memindahkannya.

    // Buah ini (jenis Power Fruit yang sama) sedang aktif di 'who'? Tidak peduli durasi.
    static bool IsPowerOn(Component who, Item_Data item)
    {
        if (who == null || item == null || item.powerFruit == Power_Fruit_Type.None) return false;
        var pf = who.GetComponent<Power_Fruit_Controller>();
        return pf != null && pf.Active == item.powerFruit;
    }

    // Lepas buah ini dari 'who' kalau sedang aktif di sana.
    static void ClearPowerOn(Component who, Item_Data item)
    {
        if (!IsPowerOn(who, item)) return;
        who.GetComponent<Power_Fruit_Controller>().Clear();
    }

    /// <summary>Buah permanen ini sedang aktif di Player?</summary>
    public bool PermActiveOnPlayer(Item_Data item) { return IsPowerOn(this, item); }

    /// <summary>Buah permanen ini sedang aktif di Monkey (yang masih hidup)?</summary>
    public bool PermActiveOnMonkey(Item_Data item) { return MonkeyAlive && IsPowerOn(monkeyHealth, item); }

    /// <summary>Tombol "Player" aktif? (punya jenis buah, player hidup, belum aktif di Player)</summary>
    public bool CanUsePermanent(Item_Data item)
    {
        if (item == null || item.powerFruit == Power_Fruit_Type.None) return false;
        if (health != null && health.IsDead) return false;
        return !IsPowerOn(this, item);
    }

    /// <summary>Tombol "Monkey" aktif? (punya jenis buah, player hidup, monyet hidup, belum aktif di Monkey)</summary>
    public bool CanFeedMonkeyPermanent(Item_Data item)
    {
        if (item == null || item.powerFruit == Power_Fruit_Type.None) return false;
        if (health != null && health.IsDead) return false;
        return MonkeyAlive && !IsPowerOn(monkeyHealth, item);
    }

    /// <summary>Aktifkan buah permanen di Player. Kalau sedang aktif di Monkey, dipindahkan. Item tidak berkurang.</summary>
    public bool UsePermanent(Item_Data item)
    {
        if (!CanUsePermanent(item)) return false;

        var pf = GetComponent<Power_Fruit_Controller>();
        if (pf == null) pf = gameObject.AddComponent<Power_Fruit_Controller>();
        pf.Activate(item.powerFruit, 0f);

        ResolveMonkey();
        ClearPowerOn(monkeyHealth, item);   // satu buah = satu target

        PlayUseSfx(item, false);
        if (ItemConsumed != null) ItemConsumed(item);
        NotifyChanged();
        return true;
    }

    /// <summary>
    /// Kirim buah permanen ke Monkey: ikon melayang dari Player ke Monkey (Monkey_Feed_Fx), power diterapkan saat ikon tiba.
    /// Kalau sedang aktif di Player, dipindahkan saat ikon tiba. Item tidak berkurang.
    /// Selama ikon masih melayang, pemberian berikutnya ditolak (sama seperti FeedMonkeyAt).
    /// </summary>
    public bool FeedMonkeyPermanent(Item_Data item)
    {
        if (Time.unscaledTime < feedBusyUntil) return false;
        if (!CanFeedMonkeyPermanent(item)) return false;

        Monkey_Health mh = monkeyHealth;

        feedBusyUntil = Time.unscaledTime + feedFx.TotalTime + 0.05f;
        Monkey_Feed_Fx.Spawn(item.icon, item.color, transform, mh.transform, feedFx,
                             () => ApplyPermanentToMonkey(item, mh));

        if (ItemFedToMonkey != null) ItemFedToMonkey(item);
        return true;
    }

    // Dipanggil saat ikon tiba di Monkey
    void ApplyPermanentToMonkey(Item_Data item, Monkey_Health mh)
    {
        if (mh != null && !mh.IsDead)
        {
            var mpf = mh.GetComponent<Power_Fruit_Controller>();
            if (mpf == null) mpf = mh.gameObject.AddComponent<Power_Fruit_Controller>();
            mpf.Activate(item.powerFruit, 0f);

            if (this != null) ClearPowerOn(this, item);   // satu buah = satu target
        }
        if (this != null)
        {
            PlayUseSfx(item, true);
            NotifyChanged();   // UI (Menu_UI) menggambar ulang penanda P / M
        }
    }

    // Cari Monkey_Health (dibatasi 1x/detik kalau belum ketemu), lalu Hunger/Thirst di object yang sama
    void ResolveMonkey()
    {
        if (monkeyHealth == null && Time.unscaledTime >= nextMonkeySearch)
        {
            nextMonkeySearch = Time.unscaledTime + 1f;
            monkeyHealth = FindFirstObjectByType<Monkey_Health>();
        }
        if (monkeyHealth == null) return;
        if (monkeyHunger == null) monkeyHunger = monkeyHealth.GetComponent<Monkey_Hunger>();
        if (monkeyThirst == null) monkeyThirst = monkeyHealth.GetComponent<Monkey_Thirst>();
    }

    // =====================================================
    // SFX MAKAN / MINUM
    // =====================================================
    // Klip dipilih dari tipe item (Food = eat, Drink = drink) dan siapa yang memakai.
    // Cadangan: kalau klip global kosong, pakai Item_Data.useSfx (kalau ada).
    void PlayUseSfx(Item_Data item, bool forMonkey)
    {
        if (item == null) return;

        AudioClip clip;
        if (item.type != Item_Type.Drink)
            clip = forMonkey ? monkeyEatSfx : playerEatSfx;
        else
            clip = forMonkey ? monkeyDrinkSfx : playerDrinkSfx;

        float vol = eatDrinkSfxVolume;
        if (clip == null && !forMonkey && item.useSfx != null)
        {
            clip = item.useSfx;
            vol = item.sfxVolume;
        }
        if (clip == null) return;

        float pitch = 1f + UnityEngine.Random.Range(-eatDrinkPitchRandom, eatDrinkPitchRandom);
        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(clip, vol, pitch);
        else
            AudioSource.PlayClipAtPoint(clip, transform.position, vol);
    }
}