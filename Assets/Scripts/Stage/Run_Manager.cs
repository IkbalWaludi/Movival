using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum Run_State
{
    Playing,     // stage berjalan
    StageClear,  // stage selesai, jeda sebelum stage berikutnya
    Won,         // semua stage selesai
    Lost         // player mati
}

/// <summary>
/// Mengatur satu run: urutan stage, kondisi menang / kalah, seed, rekor, dan mulai ulang.
/// Pasang satu di scene. Alur: Stage 1 -> ... -> Stage N. Tujuan stage terpenuhi -> StageClear
/// -> stage berikutnya. Stage terakhir selesai = Won. Player mati = Lost.
/// Mulai ulang = muat ulang scene (semua state scene kembali bersih).
/// Execution order -1000 supaya seed terpasang sebelum Ground_Generator / spawner memakai Random.
/// </summary>
[DefaultExecutionOrder(-1000)]
public class Run_Manager : MonoBehaviour
{
    public static Run_Manager Instance { get; private set; }

    public const string BestStageKey = "Movival_BestStage";
    public const string WinsKey = "Movival_Wins";

    [Header("Stage")]
    [Tooltip("Urutan stage dalam satu run (minimal 4 untuk brief technical test).")]
    public Stage_Data[] stages;
    [Tooltip("Jeda (detik nyata) antara 'Stage Clear' dan stage berikutnya.")]
    [Min(0f)] public float stageClearDelay = 2.5f;
    [Tooltip("Jeda (detik nyata) setelah menang / kalah sebelum layar akhir muncul, supaya efek terakhir sempat terlihat.")]
    [Min(0f)] public float endDelay = 1.2f;

    [Header("Seed")]
    [Tooltip("Aktif = seed baru tiap run. Nonaktif = selalu memakai Fixed Seed (untuk debug).")]
    public bool randomSeedEachRun = true;
    public int fixedSeed = 12345;

    [Header("Referensi (kosong = dicari otomatis)")]
    public Player_Health playerHealth;
    public Player_Exp exp;
    public Upgrade_Manager upgrades;

    public Run_State State { get; private set; }
    public int Seed { get; private set; }
    public int StageIndex { get; private set; }
    public int StageCount { get { return stages != null ? stages.Length : 0; } }
    public int StageKills { get; private set; }
    public int TotalKills { get; private set; }
    public float StageTime { get; private set; }
    public float RunTime { get; private set; }
    public bool IsNewBest { get; private set; }
    public bool Ended { get { return State == Run_State.Won || State == Run_State.Lost; } }
    public int Level { get { return exp != null ? exp.Level : 1; } }

    public Stage_Data Current
    {
        get { return (stages != null && StageIndex >= 0 && StageIndex < stages.Length) ? stages[StageIndex] : null; }
    }

    /// <summary>Stage terjauh yang pernah dicapai (tersimpan antar-run).</summary>
    public static int BestStage { get { return PlayerPrefs.GetInt(BestStageKey, 0); } }
    /// <summary>Total run yang dimenangkan (tersimpan antar-run).</summary>
    public static int Wins { get { return PlayerPrefs.GetInt(WinsKey, 0); } }

    // Modifier stage aktif. Aman dipanggil dari script mana pun (1 kalau tidak ada Run_Manager / stage).
    public static float ZombieSpawnMult  { get { return Mod(s => s.zombieSpawnMultiplier); } }
    public static float CrateSpawnMult   { get { return Mod(s => s.crateSpawnMultiplier); } }
    public static float HungerDecayMult  { get { return Mod(s => s.hungerDecayMultiplier); } }
    public static float ThirstDecayMult  { get { return Mod(s => s.thirstDecayMultiplier); } }

    static float Mod(Func<Stage_Data, float> get)
    {
        if (Instance == null || Instance.Current == null) return 1f;
        return get(Instance.Current);
    }

    /// <summary>Stage dimulai (data, index).</summary>
    public event Action<Stage_Data, int> StageStarted;
    /// <summary>Stage selesai (data, index); belum tentu run selesai.</summary>
    public event Action<Stage_Data, int> StageCleared;
    /// <summary>Run berakhir: Won atau Lost. Dipicu setelah End Delay, saat game sudah di-pause.</summary>
    public event Action<Run_State> RunEnded;

    bool started;
    Coroutine routine;

    // =====================================================
    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
        Seed = randomSeedEachRun ? (Environment.TickCount ^ (int)(DateTime.UtcNow.Ticks & 0x7FFFFFFF)) : fixedSeed;
        UnityEngine.Random.InitState(Seed);
        State = Run_State.Playing;
    }

    void OnEnable()  { Zombie_Health.AnyDied += OnZombieDied; }
    void OnDisable() { Zombie_Health.AnyDied -= OnZombieDied; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    IEnumerator Start()
    {
        if (playerHealth == null) playerHealth = FindFirstObjectByType<Player_Health>();
        if (exp == null) exp = FindFirstObjectByType<Player_Exp>();
        if (upgrades == null) upgrades = FindFirstObjectByType<Upgrade_Manager>();

        if (stages == null || stages.Length == 0)
        {
            Debug.LogWarning("[Run_Manager] Daftar stage kosong. Isi Stages dengan asset Stage_Data.", this);
            yield break;
        }

        // Tunggu satu frame supaya semua Start (termasuk UI yang berlangganan event) selesai.
        yield return null;
        BeginStage(0);
        started = true;
    }

    // =====================================================
    void Update()
    {
        if (!started) return;
        if (State != Run_State.Playing && State != Run_State.StageClear) return;

        if (playerHealth != null && playerHealth.IsDead)
        {
            End(Run_State.Lost);
            return;
        }

        if (State != Run_State.Playing) return;

        float dt = Time.deltaTime;   // waktu game: berhenti saat panel upgrade (timeScale 0)
        StageTime += dt;
        RunTime += dt;

        if (GoalMet && !ChoosingUpgrade) CompleteStage();
    }

    bool ChoosingUpgrade
    {
        get { return upgrades != null && (upgrades.IsChoosing || upgrades.PendingPicks > 0); }
    }

    public bool GoalMet
    {
        get
        {
            var s = Current;
            if (s == null) return false;
            return s.goal == Stage_Goal.KillCount ? StageKills >= s.killTarget : StageTime >= s.surviveSeconds;
        }
    }

    /// <summary>Progres tujuan stage untuk HUD, mis. "Kalahkan zombie  7 / 15".</summary>
    public string GoalText
    {
        get
        {
            var s = Current;
            if (s == null) return string.Empty;
            if (s.goal == Stage_Goal.KillCount)
                return "Kalahkan zombie  " + Mathf.Min(StageKills, s.killTarget) + " / " + s.killTarget;
            int total = Mathf.CeilToInt(s.surviveSeconds);
            return "Bertahan  " + Mathf.Min(Mathf.FloorToInt(StageTime), total) + " / " + total + " dtk";
        }
    }

    // =====================================================
    void OnZombieDied(Zombie_Health z)
    {
        if (!started || State != Run_State.Playing) return;
        StageKills++;
        TotalKills++;
    }

    void BeginStage(int index)
    {
        StageIndex = index;
        StageKills = 0;
        StageTime = 0f;
        State = Run_State.Playing;
        if (StageStarted != null) StageStarted(Current, index);
    }

    void CompleteStage()
    {
        var cleared = Current;
        int index = StageIndex;
        if (StageCleared != null) StageCleared(cleared, index);

        if (index >= StageCount - 1)
        {
            End(Run_State.Won);
            return;
        }

        State = Run_State.StageClear;
        routine = StartCoroutine(NextStageRoutine(index + 1));
    }

    IEnumerator NextStageRoutine(int next)
    {
        yield return new WaitForSecondsRealtime(stageClearDelay);
        routine = null;
        if (State == Run_State.StageClear) BeginStage(next);
    }

    void End(Run_State result)
    {
        if (Ended) return;
        State = result;
        if (routine != null) { StopCoroutine(routine); routine = null; }
        SaveRecords(result);
        StartCoroutine(EndRoutine(result));
    }

    IEnumerator EndRoutine(Run_State result)
    {
        yield return new WaitForSecondsRealtime(endDelay);
        Time.timeScale = 0f;
        if (RunEnded != null) RunEnded(result);
    }

    void SaveRecords(Run_State result)
    {
        int reached = result == Run_State.Won ? StageCount : StageIndex + 1;
        IsNewBest = reached > BestStage;
        if (IsNewBest) PlayerPrefs.SetInt(BestStageKey, reached);
        if (result == Run_State.Won) PlayerPrefs.SetInt(WinsKey, Wins + 1);
        PlayerPrefs.Save();
    }

    /// <summary>Stage yang dicapai pada run ini (1-based).</summary>
    public int StageReached
    {
        get { return State == Run_State.Won ? StageCount : StageIndex + 1; }
    }

    /// <summary>Mulai run baru: muat ulang scene aktif (seed baru kalau Random Seed Each Run aktif).</summary>
    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    [ContextMenu("Test: selesaikan stage ini")]
    void TestClear() { if (started && State == Run_State.Playing) CompleteStage(); }

    [ContextMenu("Test: kalah")]
    void TestLose() { if (started) End(Run_State.Lost); }

    [ContextMenu("Test: hapus rekor tersimpan")]
    void TestResetRecords()
    {
        PlayerPrefs.DeleteKey(BestStageKey);
        PlayerPrefs.DeleteKey(WinsKey);
    }
}