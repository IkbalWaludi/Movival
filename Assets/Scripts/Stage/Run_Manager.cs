using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum Run_State
{
    Playing,     // stage is running
    StageClear,  // stage complete, pause before next stage
    Won,         // all stages complete
    Lost         // player died
}

/// <summary>
/// Manages a single run: stage order, win / lose conditions, seed, records, and restart.
/// Place one in the scene. Flow: Stage 1 -> ... -> Stage N. Stage objective met -> StageClear
/// -> next stage. Final stage complete = Won. Player dies = Lost.
/// Restart = reload the scene (all scene state is reset).
/// Execution order -1000 so the seed is set before Ground_Generator / spawners use Random.
/// v3.5.24: every finished run (Won / Lost) is saved to Run_Log (shown in Menu > Log).
/// </summary>
[DefaultExecutionOrder(-1000)]
public class Run_Manager : MonoBehaviour
{
    public static Run_Manager Instance { get; private set; }

    public const string BestStageKey = "Movival_BestStage";
    public const string WinsKey = "Movival_Wins";

    [Header("Stage")]
    [Tooltip("Stage order in one run (at least 4 for the technical test brief).")]
    public Stage_Data[] stages;
    [Tooltip("Delay (real seconds) between 'Stage Clear' and the next stage.")]
    [Min(0f)] public float stageClearDelay = 2.5f;
    [Tooltip("Delay (real seconds) after winning / losing before the end screen appears, so the final effects are visible.")]
    [Min(0f)] public float endDelay = 1.2f;

    [Header("Seed")]
    [Tooltip("Enabled = new seed each run. Disabled = always use Fixed Seed (for debugging).")]
    public bool randomSeedEachRun = true;
    public int fixedSeed = 12345;

    [Header("Run Log")]
    [Tooltip("Save every finished run (Won / Lost) to the Log shown in Menu > Log.")]
    public bool saveRunToLog = true;

    [Header("References (empty = found automatically)")]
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

    /// <summary>Furthest stage ever reached (persisted across runs).</summary>
    public static int BestStage { get { return PlayerPrefs.GetInt(BestStageKey, 0); } }
    /// <summary>Total runs won (persisted across runs).</summary>
    public static int Wins { get { return PlayerPrefs.GetInt(WinsKey, 0); } }

    // Active stage modifiers. Safe to call from any script (returns 1 if there is no Run_Manager / stage).
    public static float ZombieSpawnMult  { get { return Mod(s => s.zombieSpawnMultiplier); } }
    public static float CrateSpawnMult   { get { return Mod(s => s.crateSpawnMultiplier); } }
    public static float HungerDecayMult  { get { return Mod(s => s.hungerDecayMultiplier); } }
    public static float ThirstDecayMult  { get { return Mod(s => s.thirstDecayMultiplier); } }

    static float Mod(Func<Stage_Data, float> get)
    {
        if (Instance == null || Instance.Current == null) return 1f;
        return get(Instance.Current);
    }

    /// <summary>Stage started (data, index).</summary>
    public event Action<Stage_Data, int> StageStarted;
    /// <summary>Stage cleared (data, index); the run may not be finished yet.</summary>
    public event Action<Stage_Data, int> StageCleared;
    /// <summary>Run ended: Won or Lost. Triggered after End Delay, when the game is paused.</summary>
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
            Debug.LogWarning("[Run_Manager] Stage list is empty. Assign Stage_Data assets to Stages.", this);
            yield break;
        }

        // Wait one frame so all Start methods (including UI that subscribes to events) finish.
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

        float dt = Time.deltaTime;   // game time: stops during the upgrade panel (timeScale 0)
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

    /// <summary>Stage objective progress for the HUD, e.g. "Defeat zombies 7 / 15".</summary>
    public string GoalText
    {
        get
        {
            var s = Current;
            if (s == null) return string.Empty;
            if (s.goal == Stage_Goal.KillCount)
                return "Defeat zombies  " + Mathf.Min(StageKills, s.killTarget) + " / " + s.killTarget;
            int total = Mathf.CeilToInt(s.surviveSeconds);
            return "Survive  " + Mathf.Min(Mathf.FloorToInt(StageTime), total) + " / " + total + "s";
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
        SaveToLog(result);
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

    /// <summary>Add this finished run to the Log (Menu > Log). Called once from End().</summary>
    void SaveToLog(Run_State result)
    {
        if (!saveRunToLog) return;
        Run_Log.Record(result == Run_State.Won, StageReached, StageCount, RunTime, TotalKills, Level, Seed);
    }

    /// <summary>Stage reached in this run (1-based).</summary>
    public int StageReached
    {
        get { return State == Run_State.Won ? StageCount : StageIndex + 1; }
    }

    /// <summary>Start a new run: reload the active scene (new seed if Random Seed Each Run is enabled).</summary>
    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    [ContextMenu("Test: complete this stage")]
    void TestClear() { if (started && State == Run_State.Playing) CompleteStage(); }

    [ContextMenu("Test: lose")]
    void TestLose() { if (started) End(Run_State.Lost); }

    [ContextMenu("Test: clear saved records")]
    void TestResetRecords()
    {
        PlayerPrefs.DeleteKey(BestStageKey);
        PlayerPrefs.DeleteKey(WinsKey);
    }

    [ContextMenu("Test: clear run log")]
    void TestClearLog() { Run_Log.Clear(); }
}