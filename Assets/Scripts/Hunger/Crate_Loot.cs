using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Di prefab crate (bersama Crate_Openable). Berlangganan event Crate_Openable.Opened,
/// lalu memberi loot ke Player_Inventory milik pembuka crate.
/// Setelah diundi, total jumlah dipaksa >= Guaranteed Amount dan <= Max Amount.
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
        [Min(1)] public int min = 1;
        [Min(1)] public int max = 1;
        [Tooltip("Peluang drop ini, dihitung sendiri-sendiri (0-1).")]
        [Range(0f, 1f)] public float chance = 0.5f;
    }

    [Tooltip("Tiap entri diundi terpisah. Contoh: Apple 60% x1-2, Meat 25% x1.")]
    public List<Drop> drops = new List<Drop>();

    [Tooltip("Kalau tidak ada satu pun yang lolos undian, paksa satu drop (sama dengan Guaranteed Amount = 1).")]
    public bool guaranteeAtLeastOne = false;

    [Header("Batas jumlah (total semua item per crate)")]
    [Tooltip("Minimal total item yang PASTI didapat. Kalau undian kurang, sisanya ditambah acak dari daftar Drops (condong ke Chance tinggi). 0 = nonaktif.")]
    [Min(0)] public int guaranteedAmount = 0;
    [Tooltip("Maksimal total item yang muncul dari satu crate. Kalau undian lebih, dikurangi acak. 0 = tanpa batas.")]
    [Min(0)] public int maxAmount = 0;

    [Header("Efek pickup")]
    public bool playPickupFx = true;
    [Tooltip("Jeda antar ikon item yang muncul berurutan (detik).")]
    [Min(0f)] public float fxStagger = 0.12f;
    [Tooltip("Pengaturan ikon item saat keluar dari crate: ukuran, ketinggian awal, lontaran, pantulan, diam, bayangan.")]
    public Loot_Drop_Fx.Settings dropFx = new Loot_Drop_Fx.Settings();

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

    void OnOpened(Crate_Openable crate, GameObject opener)
    {
        Player_Inventory inv = null;
        if (opener != null) inv = opener.GetComponentInParent<Player_Inventory>();
        if (inv == null) inv = FindFirstObjectByType<Player_Inventory>();
        if (inv == null)
        {
            Debug.LogWarning("[Crate_Loot] Player_Inventory tidak ditemukan. Loot dibuang.");
            return;
        }

        // 1) undi tiap entri
        var results = new List<Result>();
        foreach (var d in drops)
        {
            if (d == null || d.item == null) continue;
            if (UnityEngine.Random.value > d.chance) continue;
            AddResult(results, d.item, UnityEngine.Random.Range(d.min, Mathf.Max(d.min, d.max) + 1));
        }

        // 2) paksa minimal
        int minTotal = Mathf.Max(guaranteedAmount, guaranteeAtLeastOne ? 1 : 0);
        if (maxAmount > 0) minTotal = Mathf.Min(minTotal, maxAmount);

        var valid = drops.FindAll(x => x != null && x.item != null);
        int total = Total(results);
        while (total < minTotal && valid.Count > 0)
        {
            AddResult(results, PickWeighted(valid).item, 1);
            total++;
        }

        // 3) batasi maksimal
        if (maxAmount > 0)
        {
            while (total > maxAmount && results.Count > 0)
            {
                int i = UnityEngine.Random.Range(0, results.Count);
                results[i].amount--;
                total--;
                if (results[i].amount <= 0) results.RemoveAt(i);
            }
        }

        // 4) masukkan ke inventory + ikon item jatuh di tanah (satu ikon per item yang berhasil masuk)
        Vector3 ground; float crateHeight; int layerId, order;
        GetCrateInfo(crate, out ground, out crateHeight, out layerId, out order);

        int fxIndex = 0;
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

    static void AddResult(List<Result> list, Item_Data item, int amount)
    {
        foreach (var r in list)
            if (r.item == item) { r.amount += amount; return; }
        list.Add(new Result { item = item, amount = amount });
    }

    static int Total(List<Result> list)
    {
        int n = 0;
        foreach (var r in list) n += r.amount;
        return n;
    }

    // Pilih drop acak, condong ke Chance tinggi (+0.05 supaya Chance 0 tetap punya peluang kecil)
    static Drop PickWeighted(List<Drop> list)
    {
        float sum = 0f;
        foreach (var d in list) sum += d.chance + 0.05f;
        float roll = UnityEngine.Random.value * sum;
        foreach (var d in list)
        {
            roll -= d.chance + 0.05f;
            if (roll <= 0f) return d;
        }
        return list[list.Count - 1];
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
}