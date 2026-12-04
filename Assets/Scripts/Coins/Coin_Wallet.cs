using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dompet coin permanen. Static class (tidak dipasang ke GameObject), pola sama seperti Run_Log.
/// Total disimpan di PlayerPrefs "Movival_Coins", jadi bertahan antar-run dan antar-sesi.
/// RunEarned = coin yang didapat di run ini saja (di-reset tiap scene dimuat / run baru).
/// Coin TIDAK masuk Player_Inventory, jadi tidak memakan slot.
/// </summary>
public static class Coin_Wallet
{
    public const string CoinsKey = "Movival_Coins";

    /// <summary>Total coin permanen.</summary>
    public static int Total { get { return PlayerPrefs.GetInt(CoinsKey, 0); } }

    /// <summary>Coin yang didapat di run ini (reset saat scene dimuat ulang).</summary>
    public static int RunEarned { get; private set; }

    /// <summary>(total baru, perubahan). Perubahan negatif = dibelanjakan.</summary>
    public static event Action<int, int> Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        // Aman kalau Enter Play Mode Options mematikan domain reload.
        RunEarned = 0;
        Changed = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) RunEarned = 0;   // run baru = scene dimuat ulang
    }

    /// <summary>Tambah coin. Langsung disimpan supaya tidak hilang kalau game crash.</summary>
    public static void Add(int amount)
    {
        if (amount <= 0) return;
        int total = (int)Math.Min((long)Total + amount, int.MaxValue);
        PlayerPrefs.SetInt(CoinsKey, total);
        PlayerPrefs.Save();
        RunEarned += amount;
        if (Changed != null) Changed(total, amount);
    }

    /// <summary>Belanjakan coin (untuk shop / upgrade permanen nanti). False kalau tidak cukup.</summary>
    public static bool TrySpend(int amount)
    {
        if (amount <= 0) return false;
        int cur = Total;
        if (cur < amount) return false;
        int total = cur - amount;
        PlayerPrefs.SetInt(CoinsKey, total);
        PlayerPrefs.Save();
        if (Changed != null) Changed(total, -amount);
        return true;
    }

    /// <summary>Hapus semua coin (untuk testing).</summary>
    public static void Clear()
    {
        PlayerPrefs.DeleteKey(CoinsKey);
        PlayerPrefs.Save();
        RunEarned = 0;
        if (Changed != null) Changed(0, 0);
    }
}