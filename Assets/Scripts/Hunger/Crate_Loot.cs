using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Di prefab crate (bersama Crate_Openable). Berlangganan event Crate_Openable.Opened,
/// lalu memberi loot ke Player_Inventory milik pembuka crate.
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

    [Tooltip("Kalau tidak ada satu pun yang lolos undian, paksa satu drop (dipilih acak dari daftar).")]
    public bool guaranteeAtLeastOne = false;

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

        bool gotAny = false;
        foreach (var d in drops)
        {
            if (d == null || d.item == null) continue;
            if (UnityEngine.Random.value > d.chance) continue;
            Give(inv, d);
            gotAny = true;
        }

        if (!gotAny && guaranteeAtLeastOne)
        {
            var valid = drops.FindAll(x => x != null && x.item != null);
            if (valid.Count > 0) Give(inv, valid[UnityEngine.Random.Range(0, valid.Count)]);
        }
    }

    static void Give(Player_Inventory inv, Drop d)
    {
        int amount = UnityEngine.Random.Range(d.min, Mathf.Max(d.min, d.max) + 1);
        int left = inv.Add(d.item, amount);
        if (left > 0) Debug.Log("[Crate_Loot] Inventory penuh, " + left + "x " + d.item.itemName + " tidak muat.");
    }
}