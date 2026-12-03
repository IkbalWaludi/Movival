using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Satu baris di Log = satu run yang sudah selesai (menang / kalah).</summary>
[Serializable]
public class Run_Entry
{
    public string id;           // unik, dipakai untuk Delete
    public long utcTicks;       // waktu run selesai (UTC)
    public int seed;
    public bool victory;
    public int stageReached;    // stage terjauh di run ini (mulai 1)
    public int totalStages;
    public float duration;      // detik
    public int kills;
    public int level;

    public DateTime LocalTime
    {
        get { return new DateTime(utcTicks, DateTimeKind.Utc).ToLocalTime(); }
    }
}

/// <summary>
/// Data layer Log (v3.5.24). Static, tidak dipasang ke GameObject.
/// Disimpan di PlayerPrefs ("Movival_RunLog", JSON) seperti rekor Movival_BestStage / Movival_Wins,
/// jadi bertahan antar-run dan antar-sesi. Urutan: terbaru di index 0. Maksimal MaxEntries.
/// </summary>
public static class Run_Log
{
    const string Key = "Movival_RunLog";
    public const int MaxEntries = 50;

    [Serializable]
    class Store { public List<Run_Entry> items = new List<Run_Entry>(); }

    static Store cache;

    /// <summary>Dipicu tiap Add / Delete / Clear. Pelanggan wajib berhenti berlangganan di OnDisable.</summary>
    public static event Action Changed;

    static Store S
    {
        get { if (cache == null) cache = Load(); return cache; }
    }

    static Store Load()
    {
        try
        {
            string json = PlayerPrefs.GetString(Key, "");
            if (!string.IsNullOrEmpty(json))
            {
                Store s = JsonUtility.FromJson<Store>(json);
                if (s != null && s.items != null) return s;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Run_Log: failed to read saved log, starting empty. " + e.Message);
        }
        return new Store();
    }

    static void Save()
    {
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(S));
        PlayerPrefs.Save();
    }

    /// <summary>Daftar run, terbaru dulu. Jangan diubah langsung; pakai Add / Delete / Clear.</summary>
    public static IReadOnlyList<Run_Entry> Entries { get { return S.items; } }
    public static int Count { get { return S.items.Count; } }

    /// <summary>Catat satu run yang baru selesai. Panggil SEKALI saat run berakhir (menang atau kalah).</summary>
    public static Run_Entry Record(bool victory, int stageReached, int totalStages,
                                   float duration, int kills, int level, int seed)
    {
        var e = new Run_Entry
        {
            id = Guid.NewGuid().ToString("N"),
            utcTicks = DateTime.UtcNow.Ticks,
            seed = seed,
            victory = victory,
            stageReached = Mathf.Max(1, stageReached),
            totalStages = Mathf.Max(1, totalStages),
            duration = Mathf.Max(0f, duration),
            kills = Mathf.Max(0, kills),
            level = Mathf.Max(1, level)
        };
        Add(e);
        return e;
    }

    public static void Add(Run_Entry e)
    {
        if (e == null) return;
        S.items.Insert(0, e);
        if (S.items.Count > MaxEntries)
            S.items.RemoveRange(MaxEntries, S.items.Count - MaxEntries);
        Save();
        if (Changed != null) Changed();
    }

    /// <summary>Hapus satu run berdasarkan id. True kalau ada yang terhapus.</summary>
    public static bool Delete(string id)
    {
        int removed = S.items.RemoveAll(x => x.id == id);
        if (removed > 0)
        {
            Save();
            if (Changed != null) Changed();
        }
        return removed > 0;
    }

    /// <summary>Hapus semua run di Log.</summary>
    public static void Clear()
    {
        if (S.items.Count == 0) return;
        S.items.Clear();
        Save();
        if (Changed != null) Changed();
    }

    /// <summary>Paksa baca ulang dari PlayerPrefs (jarang perlu).</summary>
    public static void Reload() { cache = null; }
}