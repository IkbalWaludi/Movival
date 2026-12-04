using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// Di prefab crate (bersama Crate_Openable). Berlangganan event Crate_Openable.Opened,
/// lalu memberi loot ke Player_Inventory milik pembuka crate.
///
/// Undian bertingkat, semuanya memakai persentase seperti Ground_Generator
/// (total tidak harus 100, otomatis dinormalkan):
///   1. Apakah crate ada isinya?            -> Loot Chance Percent
///   2. Kalau ada: berapa banyak item?      -> Count Options (1 item x%, 2 item y%, ...)
///   3. Item apa saja yang muncul?          -> Drops (bobot persen per item)
///
/// Golden Crate:
/// Kalau toggle "Golden Crate" aktif, crate mengundi loot biasa (di atas) DAN loot bonus.
/// Loot bonus punya persentase, jumlah item, dan daftar item sendiri (Bonus Loot Chance Percent,
/// Bonus Count Options, Bonus Drops) yang terpisah dari loot pertama. Kedua undian berjalan sendiri-sendiri.
/// Kalau toggle mati, bagian Bonus diabaikan. (Tidak ada coin bonus untuk Golden Crate.)
///
/// Coins (v3.5.27):
/// Undian coin berdiri sendiri (terpisah dari item): peluang -> jumlah acak Min..Max.
/// Coin langsung masuk Coin_Wallet (permanen, disimpan di PlayerPrefs), TIDAK memakai slot inventory.
/// Ikon coin jatuh di tanah (Coin_Drop_Fx, ukuran bisa diatur), lalu terbang LANGSUNG ke ikon coin di HUD.
/// Angka coin di HUD naik saat ikon tiba (ditahan lewat Menu_UI.HoldCoinDisplay).
///
/// Tiap item yang masuk memunculkan ikon yang jatuh di tanah (Loot_Drop_Fx), lalu meluncur ke Backpack.
/// Crate_Openable.Open() tidak diubah.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Crate_Openable))]
public class Crate_Loot : MonoBehaviour
{
    [Serializable]
    public class Drop
    {
        public Item_Data item;
        [Tooltip("Bobot item ini (%) saat memilih item apa yang muncul. Total tidak harus 100, otomatis dinormalkan.")]
        [Range(0f, 100f)] public float percent = 10f;
    }

    [Serializable]
    public class CountOption
    {
        [Tooltip("Jumlah item total dalam satu crate.")]
        [Min(1)] public int amount = 1;
        [Tooltip("Peluang crate berisi sejumlah ini (%). Total tidak harus 100, otomatis dinormalkan.")]
        [Range(0f, 100f)] public float percent = 10f;
    }

    [Header("Tipe Crate")]
    [Tooltip("Aktif = crate ini juga mengeluarkan Bonus Loot (undian terpisah di bagian Bonus Loot di bawah).")]
    public bool goldenCrate = false;

    [Header("1. Apakah crate ada isinya?")]
    [Tooltip("Peluang crate berisi sesuatu (%). 100 = selalu ada isi, 0 = selalu kosong.")]
    [Range(0f, 100f)] public float lootChancePercent = 75f;

    [Header("2. Berapa banyak item? (kalau ada isinya)")]
    [Tooltip("Contoh: 1 item 50%, 2 item 30%, 3 item 15%, 4 item 5%. Mau selalu tepat 2 item? Isi satu opsi saja: Amount 2.")]
    public List<CountOption> countOptions = new List<CountOption>
    {
        new CountOption { amount = 1, percent = 50f },
        new CountOption { amount = 2, percent = 30f },
        new CountOption { amount = 3, percent = 15f },
        new CountOption { amount = 4, percent = 5f },
    };

    [Header("3. Item apa yang muncul?")]
    [Tooltip("Tiap item yang keluar dipilih menurut bobot persen ini. Item yang sama boleh keluar berkali-kali.")]
    public List<Drop> drops = new List<Drop>();

    [Header("Bonus Loot (hanya dipakai kalau Golden Crate aktif)")]
    [Tooltip("Peluang bonus loot berisi sesuatu (%). 100 = selalu ada bonus, 0 = tidak pernah.")]
    [Range(0f, 100f)] public float bonusLootChancePercent = 100f;

    [Tooltip("Jumlah item bonus. Contoh: 1 item 70%, 2 item 30%.")]
    public List<CountOption> bonusCountOptions = new List<CountOption>
    {
        new CountOption { amount = 1, percent = 100f },
    };

    [Tooltip("Item yang bisa muncul sebagai bonus, dipilih menurut bobot persen. Terpisah dari Drops di atas.")]
    public List<Drop> bonusDrops = new List<Drop>();

    [Header("Coins (tidak memakan slot inventory)")]
    [Tooltip("Aktif = crate ini bisa mengeluarkan coin. Coin masuk Coin_Wallet (permanen antar-run), bukan Player_Inventory.")]
    public bool dropCoins = true;
    [Tooltip("Peluang crate mengeluarkan coin (%). 100 = selalu, 0 = tidak pernah. Undian ini terpisah dari item.")]
    [Range(0f, 100f)] public float coinChancePercent = 100f;
    [Tooltip("Jumlah coin minimum (inklusif).")]
    [Min(0)] public int coinMin = 1;
    [Tooltip("Jumlah coin maksimum (inklusif).")]
    [Min(0)] public int coinMax = 5;

    [Header("Coins — Efek")]
    [Tooltip("Aktif = ikon coin jatuh di tanah lalu terbang ke ikon coin di HUD (angka HUD naik saat tiba). " +
             "Mati = coin langsung masuk tanpa animasi.")]
    public bool playCoinFx = true;
        [Tooltip("Jumlah ikon coin yang jatuh = jumlah coin (1 ikon = 1 coin). Ini batas atasnya supaya tidak muncul " +
             "ratusan objek kalau coin banyak. Kalau coin lebih banyak dari batas ini, jumlahnya dibagi rata ke ikon.")]
    [Min(1)] public int maxCoinIcons = 30;
    [Tooltip("Jeda antar ikon coin yang muncul berurutan (detik).")]
    [Min(0f)] public float coinFxStagger = 0.05f;
    [Tooltip("Ikon coin yang jatuh di tanah (satu ikon per crate). Kosong = lingkaran berwarna Coin Color.")]
    public Sprite coinIcon;
    public Color coinColor = new Color(1f, 0.82f, 0.25f);
    [Tooltip("Ukuran coin (Item Size), lontaran, pantulan, bayangan, dan sorting coin yang jatuh.")]
    public Coin_Drop_Fx.Settings coinFx = new Coin_Drop_Fx.Settings();

    [Header("Efek pickup (item)")]
    public bool playPickupFx = true;
    [Tooltip("Jeda antar ikon item yang muncul berurutan (detik).")]
    [Min(0f)] public float fxStagger = 0.12f;
    [Tooltip("Pengaturan ikon item saat keluar dari crate: ukuran, ketinggian awal, lontaran, pantulan, diam, bayangan.")]
    public Loot_Drop_Fx.Settings dropFx = new Loot_Drop_Fx.Settings();

    [Header("Info")]
    [Tooltip("Hasil persentase setelah dinormalkan (hanya informasi, terisi otomatis).")]
    [TextArea(4, 24)]
    [SerializeField] private string infoPersentaseEfektif;

    class Result { public Item_Data item; public int amount; }

    Crate_Openable openable;

    void Awake()
    {
        openable = GetComponent<Crate_Openable>();
        openable.Opened += OnOpened;
    }

    void OnDestroy()
    {
        if (openable != null) openable.Opened -= OnOpened;
    }

    // =====================================================
    // BUKA CRATE
    // =====================================================
    void OnOpened(Crate_Openable crate, GameObject opener)
    {
        var results = new List<Result>();

        // Loot biasa (1-3)
        RollLootInto(results, lootChancePercent, countOptions, drops, "Drops");

        // Bonus loot: hanya kalau Golden Crate aktif, undian terpisah
        if (goldenCrate)
            RollLootInto(results, bonusLootChancePercent, bonusCountOptions, bonusDrops, "Bonus Drops");

        // Coin: undian terpisah dari item
        int coins = RollCoins();

        if (results.Count == 0 && coins <= 0) return;

        // Titik jatuh ikon (dihitung sebelum crate di-Destroy)
        Vector3 ground; float crateHeight; int layerId, order;
        GetCrateInfo(crate, out ground, out crateHeight, out layerId, out order);

        int fxIndex = 0;

        // ----- Item -> Player_Inventory -----
        if (results.Count > 0)
        {
            Player_Inventory inv = null;
            if (opener != null) inv = opener.GetComponentInParent<Player_Inventory>();
            if (inv == null) inv = FindFirstObjectByType<Player_Inventory>();

            if (inv == null)
            {
                Debug.LogWarning("[Crate_Loot] Player_Inventory tidak ditemukan. Item dibuang.", this);
            }
            else
            {
                foreach (var r in results)
                {
                    int left = inv.Add(r.item, r.amount);
                    if (left > 0) Debug.Log("[Crate_Loot] Inventory penuh, " + left + "x " + r.item.itemName + " tidak muat.");

                    int added = r.amount - left;
                    if (!playPickupFx) continue;
                    for (int k = 0; k < added; k++)
                        Loot_Drop_Fx.Spawn(r.item.icon, r.item.color, ground, crateHeight, layerId, order,
                                           dropFx, fxIndex++ * fxStagger);
                }
            }
        }

        // ----- Coin -> Coin_Wallet (tidak memakai slot, tidak bisa "penuh") -----
                // ----- Coin -> Coin_Wallet (tidak memakai slot, tidak bisa "penuh") -----
        if (coins > 0)
        {
            bool useFx = playCoinFx && Menu_UI.Instance != null;

            // Tahan angka HUD dulu (harus SEBELUM Add) supaya angka baru naik saat ikon coin tiba.
            if (useFx) Menu_UI.Instance.HoldCoinDisplay(coins);

            Coin_Wallet.Add(coins);   // langsung tersimpan permanen
            Debug.Log("[Crate_Loot] +" + coins + " coin (total " + Coin_Wallet.Total + ").");

            if (useFx)
            {
                // 1 ikon = 1 coin (dibatasi Max Coin Icons). Kalau coin > batas, sisanya dibagi rata ke ikon.
                int icons = Mathf.Clamp(coins, 1, Mathf.Max(1, maxCoinIcons));
                int perIcon = coins / icons;
                int extra = coins % icons;

                for (int i = 0; i < icons; i++)
                {
                    int amt = perIcon + (i < extra ? 1 : 0);
                    Coin_Drop_Fx.Spawn(coinIcon, coinColor, amt, ground, crateHeight, layerId, order,
                                       coinFx, fxIndex * fxStagger + i * coinFxStagger);
                }
            }
        }
    }

    // =====================================================
    // UNDIAN
    // =====================================================

    /// <summary>
    /// Satu rangkaian undian (ada isi? -> berapa item? -> item apa?) dan hasilnya ditambahkan ke results.
    /// Dipakai untuk loot biasa maupun bonus loot dengan data masing-masing.
    /// </summary>
    void RollLootInto(List<Result> results, float chancePercent, List<CountOption> countList, List<Drop> dropList, string dropListName)
    {
        // 1) apakah ada isinya?
        if (!RollHasLoot(chancePercent)) return;

        var valid = dropList.Where(d => d != null && d.item != null).ToList();
        if (valid.Count == 0)
        {
            Debug.LogWarning("[Crate_Loot] Daftar " + dropListName + " kosong. Tidak ada yang bisa dikeluarkan.", this);
            return;
        }

        // 2) berapa banyak item?
        int count = RollItemCount(countList);

        // 3) item apa saja? (tiap item diundi menurut bobot persen)
        float[] itemWeight = Normalize(valid.Select(d => d.percent).ToArray());
        for (int i = 0; i < count; i++)
            AddResult(results, valid[RollWeighted(itemWeight)].item, 1);
    }

    /// <summary>Undian coin: peluang -> jumlah acak Min..Max. Tidak ada coin bonus Golden Crate.</summary>
    int RollCoins()
    {
        if (!dropCoins) return 0;
        if (!RollHasLoot(coinChancePercent)) return 0;
        return RollRange(coinMin, coinMax);
    }

    /// <summary>Angka bulat acak min..max (keduanya inklusif). Memakai UnityEngine.Random supaya ikut seed run.</summary>
    static int RollRange(int min, int max)
    {
        min = Mathf.Max(0, min);
        max = Mathf.Max(min, max);
        return UnityEngine.Random.Range(min, max + 1);
    }

    static bool RollHasLoot(float chancePercent)
    {
        float p = Mathf.Clamp(chancePercent, 0f, 100f);
        if (p <= 0f) return false;
        if (p >= 100f) return true;

        float[] w = { p / 100f, 1f - p / 100f };   // [0] = ada isi, [1] = kosong
        return RollWeighted(w) == 0;
    }

    static int RollItemCount(List<CountOption> countList)
    {
        var valid = countList.Where(o => o != null && o.amount >= 1).ToList();
        if (valid.Count == 0) return 1;

        float[] w = Normalize(valid.Select(o => o.percent).ToArray());
        return valid[RollWeighted(w)].amount;
    }

    /// <summary>Bobot dinormalkan jadi total 1. Total 0 = pembagian rata (sama seperti Ground_Generator).</summary>
    static float[] Normalize(float[] raw)
    {
        float total = 0f;
        for (int i = 0; i < raw.Length; i++) total += Mathf.Max(0f, raw[i]);

        var w = new float[raw.Length];
        if (total <= 0.0001f)
        {
            for (int i = 0; i < w.Length; i++) w[i] = 1f / w.Length;
            return w;
        }
        for (int i = 0; i < w.Length; i++) w[i] = Mathf.Max(0f, raw[i]) / total;
        return w;
    }

    /// <summary>Pilih satu index menurut bobot (jumlah 1). Tiap undian mandiri.</summary>
    static int RollWeighted(float[] weight)
    {
        float r = UnityEngine.Random.value, acc = 0f;
        for (int k = 0; k < weight.Length; k++)
        {
            acc += weight[k];
            if (r < acc) return k;
        }
        return weight.Length - 1;
    }

    static void AddResult(List<Result> list, Item_Data item, int amount)
    {
        foreach (var r in list)
            if (r.item == item) { r.amount += amount; return; }
        list.Add(new Result { item = item, amount = amount });
    }

    // Titik dasar crate (dunia), tinggi sprite, dan sorting-nya. Dihitung sebelum crate di-Destroy.
    static void GetCrateInfo(Crate_Openable crate, out Vector3 ground, out float height, out int layerId, out int order)
    {
        var sr = crate.GetComponentInChildren<SpriteRenderer>();
        if (sr != null)
        {
            Bounds b = sr.bounds;
            ground = new Vector3(b.center.x, b.min.y, crate.transform.position.z);
            height = b.size.y;
            layerId = sr.sortingLayerID;
            order = sr.sortingOrder;
        }
        else
        {
            ground = crate.transform.position;
            height = 0.5f;
            layerId = 0;
            order = 0;
        }
    }

    // =====================================================
    // INFO & EDITOR
    // =====================================================
    void OnValidate()
    {
        coinMax = Mathf.Max(coinMin, coinMax);
        UpdateInfo();
    }

    void UpdateInfo()
    {
        var sb = new StringBuilder();

        if (goldenCrate) sb.AppendLine("=== LOOT BIASA ===");
        AppendTableInfo(sb, lootChancePercent, countOptions, drops, "Drops");

        if (goldenCrate)
        {
            sb.AppendLine();
            sb.AppendLine("=== BONUS LOOT (Golden Crate) ===");
            AppendTableInfo(sb, bonusLootChancePercent, bonusCountOptions, bonusDrops, "Bonus Drops");
        }

        sb.AppendLine();
        sb.AppendLine("=== COINS ===");
        if (!dropCoins)
        {
            sb.AppendLine("Coin dimatikan.");
        }
        else
        {
            float p = Mathf.Clamp(coinChancePercent, 0f, 100f);
            float avg = (Mathf.Max(0, coinMin) + Mathf.Max(coinMin, coinMax)) / 2f;
            sb.AppendLine("Coin: " + p.ToString("0.#") + "%  |  " + coinMin + " - " + coinMax +
                          "  |  rata-rata per crate: " + (avg * p / 100f).ToString("0.##"));
        }

        infoPersentaseEfektif = sb.ToString().TrimEnd();
    }

    static void AppendTableInfo(StringBuilder sb, float chancePercent, List<CountOption> countList, List<Drop> dropList, string dropListName)
    {
        float p = Mathf.Clamp(chancePercent, 0f, 100f);
        sb.AppendLine("Ada isi: " + p.ToString("0.#") + "%   |   Kosong: " + (100f - p).ToString("0.#") + "%");

        var cv = countList.Where(o => o != null && o.amount >= 1).ToList();
        float avg = 1f;
        sb.AppendLine();
        if (cv.Count == 0)
        {
            sb.AppendLine("Jumlah item: tidak ada opsi, selalu 1 item.");
        }
        else
        {
            float[] cw = Normalize(cv.Select(o => o.percent).ToArray());
            sb.AppendLine("Jumlah item (kalau ada isi):");
            avg = 0f;
            for (int i = 0; i < cv.Count; i++)
            {
                sb.AppendLine("  " + cv[i].amount + " item: " + (cw[i] * 100f).ToString("0.#") + "%");
                avg += cv[i].amount * cw[i];
            }
        }
        sb.AppendLine("Rata-rata per crate: " + (avg * p / 100f).ToString("0.##") + " item");

        var dv = dropList.Where(d => d != null && d.item != null).ToList();
        sb.AppendLine();
        if (dv.Count == 0)
        {
            sb.AppendLine("Item: belum ada (isi " + dropListName + ").");
        }
        else
        {
            float[] dw = Normalize(dv.Select(d => d.percent).ToArray());
            sb.AppendLine("Item yang keluar:");
            for (int i = 0; i < dv.Count; i++)
                sb.AppendLine("  " + dv[i].item.itemName + ": " + (dw[i] * 100f).ToString("0.#") + "%");
        }
    }

    static void NormalizeLists(List<CountOption> countList, List<Drop> dropList)
    {
        var cv = countList.Where(o => o != null && o.amount >= 1).ToList();
        float ct = cv.Sum(o => Mathf.Max(0f, o.percent));
        if (ct > 0.0001f) foreach (var o in cv) o.percent = Mathf.Max(0f, o.percent) / ct * 100f;

        var dv = dropList.Where(d => d != null && d.item != null).ToList();
        float dt = dv.Sum(d => Mathf.Max(0f, d.percent));
        if (dt > 0.0001f) foreach (var d in dv) d.percent = Mathf.Max(0f, d.percent) / dt * 100f;
    }

    [ContextMenu("Normalkan Persentase jadi 100%")]
    private void NormalizePercentages()
    {
        NormalizeLists(countOptions, drops);
        NormalizeLists(bonusCountOptions, bonusDrops);

        UpdateInfo();
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }
}