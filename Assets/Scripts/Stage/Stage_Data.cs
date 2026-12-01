using UnityEngine;

public enum Stage_Goal
{
    KillCount,    // kalahkan sejumlah zombie
    SurviveTime   // bertahan sekian detik
}

/// <summary>
/// Data satu stage dalam satu run. Satu asset = satu stage.
/// Project > Create > Movival > Stage Data. Daftarkan berurutan ke Run_Manager.stages.
/// Modifier dibaca script lain lewat Run_Manager.ZombieSpawnMult / CrateSpawnMult /
/// HungerDecayMult / ThirstDecayMult (nilai 1 kalau tidak ada Run_Manager).
/// </summary>
[CreateAssetMenu(fileName = "Stage_New", menuName = "Movival/Stage Data")]
public class Stage_Data : ScriptableObject
{
    public string stageName = "Stage";
    [TextArea(2, 3)] public string description;

    [Header("Tujuan")]
    public Stage_Goal goal = Stage_Goal.KillCount;
    [Min(1)] public int killTarget = 15;
    [Min(1f)] public float surviveSeconds = 60f;

    [Header("Modifier (1 = normal)")]
    [Tooltip("Pengali laju spawn zombie.")]
    [Min(0f)] public float zombieSpawnMultiplier = 1f;
    [Tooltip("Pengali laju spawn crate (makin kecil, makin langka makanan).")]
    [Min(0f)] public float crateSpawnMultiplier = 1f;
    [Tooltip("Pengali kecepatan turun hunger player.")]
    [Min(0f)] public float hungerDecayMultiplier = 1f;
    [Tooltip("Pengali kecepatan turun thirst player.")]
    [Min(0f)] public float thirstDecayMultiplier = 1f;

    /// <summary>Teks tujuan singkat untuk banner.</summary>
    public string GoalLabel
    {
        get
        {
            return goal == Stage_Goal.KillCount
                ? "Kalahkan " + killTarget + " zombie"
                : "Bertahan " + Mathf.CeilToInt(surviveSeconds) + " detik";
        }
    }
}