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
/// - Hotkey: X = makan Food pertama yang berguna, V = minum Drink pertama yang berguna.
///   Tidak aktif saat player mati atau Menu_UI terbuka.
/// - SFX makan / minum: 4 klip global di komponen ini (player eat/drink, monkey eat/drink),
///   dipilih berdasarkan Item_Type (Food = eat, Drink = drink). Tidak perlu diisi per item.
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

    [Header("Inventory")]
    [Min(1)] public int slotCount = 8;
    public List<Slot> slots = new List<Slot>();

    [Header("Quick use")]
    [Tooltip("Hotkey X (Food) dan V (Drink).")]
    public bool enableQuickEat = true;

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

    /// <summary>Isi inventory berubah (tambah / pakai).</summary>
    public event Action Changed;
    /// <summary>Item berhasil ditambah (item, jumlah). Bisa dipakai untuk toast "+1 Apple".</summary>
    public event Action<Item_Data, int> ItemAdded;
    /// <summary>Item dipakai (dimakan / diminum).</summary>
    public event Action<Item_Data> ItemConsumed;
    /// <summary>Item diberikan ke Monkey (dipicu saat tombol ditekan, sebelum ikon tiba).</summary>
    public event Action<Item_Data> ItemFedToMonkey;

    Player_Hunger hunger;
    Player_Thirst thirst;
    Player_Health health;

    float nextMonkeySearch;
    float feedBusyUntil;

    void Awake()
    {
        hunger = GetComponent<Player_Hunger>();
        thirst = GetComponent<Player_Thirst>();
        health = GetComponent<Player_Health>();
        while (slots.Count < slotCount) slots.Add(new Slot());
    }

    void Update()
    {
        if (!enableQuickEat) return;
        if (Menu_UI.IsOpen) return;
        if (health != null && health.IsDead) return;

        if (FoodKeyPressed()) QuickUse(Item_Type.Food);
        else if (DrinkKeyPressed()) QuickUse(Item_Type.Drink);
    }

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
            if (ItemAdded != null) ItemAdded(item, added);
            if (Changed != null) Changed();
        }
        return remaining;
    }

    public int CountOf(Item_Data item)
    {
        int n = 0;
        foreach (var s in slots) if (!s.IsEmpty && s.item == item) n += s.count;
        return n;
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
        if (Changed != null) Changed();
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
        if (Changed != null) Changed();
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