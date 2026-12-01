using System;
using UnityEngine;

/// <summary>
/// Level dan EXP player. Pasang di Player. EXP masuk otomatis saat zombie mati
/// (lewat Zombie_Health.AnyDied, jumlah = Zombie_Health.expReward), atau lewat AddExp(int).
/// Saat EXP cukup, level naik dan event LevelUp terpicu (dipakai Upgrade_Manager).
/// </summary>
public class Player_Exp : MonoBehaviour
{
    [Header("Level")]
    [Min(1)] public int startLevel = 1;
    [Tooltip("0 = tanpa batas level.")]
    [Min(0)] public int maxLevel = 0;

    [Header("Kurva EXP")]
    [Tooltip("EXP yang dibutuhkan untuk naik dari level 1 ke 2.")]
    [Min(1)] public int baseExpToNext = 30;
    [Tooltip("Tambahan kebutuhan EXP tiap naik satu level.")]
    [Min(0)] public int expGrowthPerLevel = 20;

    [Header("Sumber EXP")]
    public bool gainFromZombieKills = true;
    [Tooltip("Pengali semua EXP yang masuk.")]
    [Min(0f)] public float expMultiplier = 1f;

    public int Level { get; private set; }
    public int CurrentExp { get; private set; }
    public int ExpToNext { get { return ExpForLevel(Level); } }
    public bool IsMaxLevel { get { return maxLevel > 0 && Level >= maxLevel; } }

    /// <summary>(exp sekarang, exp dibutuhkan, level). Dipicu tiap EXP atau level berubah.</summary>
    public event Action<int, int, int> ExpChanged;
    /// <summary>Level baru. Terpicu sekali per level yang naik.</summary>
    public event Action<int> LevelUp;
    /// <summary>Jumlah EXP yang masuk (sudah dikali pengali).</summary>
    public event Action<int> ExpGained;

    IDamageable selfHealth;

    public int ExpForLevel(int level)
    {
        return baseExpToNext + Mathf.Max(0, level - 1) * expGrowthPerLevel;
    }

    void Awake()
    {
        Level = Mathf.Max(1, startLevel);
        if (maxLevel > 0) Level = Mathf.Min(Level, maxLevel);
        selfHealth = GetComponent<IDamageable>();
    }

    void OnEnable()  { Zombie_Health.AnyDied += OnZombieDied; }
    void OnDisable() { Zombie_Health.AnyDied -= OnZombieDied; }

    void Start()
    {
        if (ExpChanged != null) ExpChanged(CurrentExp, ExpToNext, Level);
    }

    void OnZombieDied(Zombie_Health z)
    {
        if (!gainFromZombieKills || z == null) return;
        AddExp(z.expReward);
    }

    public void AddExp(int amount)
    {
        if (amount <= 0) return;
        if (selfHealth != null && selfHealth.IsDead) return;

        int gained = Mathf.Max(1, Mathf.RoundToInt(amount * expMultiplier));
        if (ExpGained != null) ExpGained(gained);

        if (!IsMaxLevel)
        {
            CurrentExp += gained;
            while (!IsMaxLevel && CurrentExp >= ExpToNext)
            {
                CurrentExp -= ExpToNext;
                Level++;
                if (LevelUp != null) LevelUp(Level);
            }
            if (IsMaxLevel) CurrentExp = 0;
        }

        if (ExpChanged != null) ExpChanged(CurrentExp, ExpToNext, Level);
    }

    [ContextMenu("Test: +10 EXP")]
    void TestAdd() { AddExp(10); }

    [ContextMenu("Test: naik 1 level")]
    void TestLevelUp() { AddExp(Mathf.Max(1, ExpToNext - CurrentExp)); }
}
