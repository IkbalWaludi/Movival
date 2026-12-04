using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Penyimpanan Power Fruit PERMANEN (v3.5.28). Static class, tidak dipasang ke GameObject (pola sama seperti Coin_Wallet / Run_Log).
/// Daftar nama asset Item_Data (Item_Data.name, bukan itemName karena itemName boleh kembar) disimpan sebagai JSON
/// di PlayerPrefs "Movival_PermFruits", jadi bertahan antar-run dan antar-sesi.
///
/// Buah permanen TIDAK masuk Player_Inventory dan tidak masuk quickbar: tampil di slot khusus di tab Backpack
/// (Perm_Fruit_Slot_UI) dan tidak habis saat dipakai. Karena itu tidak ada "grant" di awal run, jadi tidak ada risiko dobel.
/// PlayerPrefs hanya menyimpan nama, jadi Item_Data dicari lewat registry yang diisi Secret_Shop_UI (daftar Permanent Fruits).
/// </summary>
public static class Perm_Fruit_Store
{
    public const string PrefsKey = "Movival_PermFruits";

    [Serializable]
    class Data { public List<string> names = new List<string>(); }

    static List<string> owned;
    static readonly Dictionary<string, Item_Data> registry = new Dictionary<string, Item_Data>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        // Aman kalau Enter Play Mode Options mematikan domain reload.
        owned = null;
        registry.Clear();
    }

    static List<string> Load()
    {
        if (owned != null) return owned;
        owned = new List<string>();

        string json = PlayerPrefs.GetString(PrefsKey, "");
        if (string.IsNullOrEmpty(json)) return owned;

        try
        {
            Data d = JsonUtility.FromJson<Data>(json);
            if (d != null && d.names != null)
                foreach (string n in d.names)
                    if (!string.IsNullOrEmpty(n) && !owned.Contains(n)) owned.Add(n);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Perm_Fruit_Store] Data rusak, dimulai dari kosong: " + e.Message);
        }
        return owned;
    }

    static void Save()
    {
        Data d = new Data();
        d.names.AddRange(Load());
        PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(d));
        PlayerPrefs.Save();
    }

    /// <summary>Daftarkan Item_Data supaya nama yang tersimpan bisa diubah kembali jadi item (dipanggil Secret_Shop_UI).</summary>
    public static void Register(Item_Data item)
    {
        if (item != null) registry[item.name] = item;
    }

    /// <summary>Jumlah buah permanen yang dimiliki.</summary>
    public static int Count { get { return Load().Count; } }

    public static bool Owns(Item_Data item)
    {
        return item != null && Load().Contains(item.name);
    }

    /// <summary>Tambah buah permanen (langsung disimpan). False kalau null atau sudah dimiliki.</summary>
    public static bool Add(Item_Data item)
    {
        if (item == null) return false;
        List<string> l = Load();
        if (l.Contains(item.name)) return false;
        l.Add(item.name);
        Register(item);
        Save();
        return true;
    }

    /// <summary>Buah yang dimiliki, urut waktu beli. Nama yang tidak ada di registry dilewati.</summary>
    public static List<Item_Data> Owned()
    {
        List<Item_Data> result = new List<Item_Data>();
        foreach (string n in Load())
        {
            Item_Data it;
            if (registry.TryGetValue(n, out it) && it != null) result.Add(it);
        }
        return result;
    }

    /// <summary>Hapus semua buah permanen (untuk testing).</summary>
    public static void Clear()
    {
        Load().Clear();
        PlayerPrefs.DeleteKey(PrefsKey);
        PlayerPrefs.Save();
    }
}
