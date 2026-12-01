using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mengundi dan menerapkan upgrade acak saat player naik level.
/// Alur: Player_Exp.LevelUp -> (jeda singkat) -> undi [Choice Count] upgrade unik berbobot dari [Pool]
/// -> Exp_UI menampilkan kartu (game di-pause) -> pilihan diterapkan ke komponen player / monyet.
/// Kalau beberapa level naik sekaligus, pilihan ditampilkan satu per satu.
/// Upgrade yang sudah dipilih dicatat di Taken (urut sejak pertama kali diambil) dan ditampilkan
/// di tab Upgrade pada Menu_UI.
/// </summary>
public class Upgrade_Manager : MonoBehaviour
{
    [Header("Pool upgrade")]
    public Upgrade_Data[] pool;
    [Min(1)] public int choiceCount = 3;

    [Header("Perilaku")]
    [Tooltip("Jeda (detik nyata) setelah level naik sebelum panel muncul, supaya efek kill sempat terlihat.")]
    [Min(0f)] public float openDelay = 0.5f;
    [Tooltip("Time.timeScale = 0 selama player memilih.")]
    public bool pauseGameWhileChoosing = true;
    [Tooltip("Batas bawah cooldown serangan setelah dikurangi upgrade.")]
    [Min(0.05f)] public float minCooldown = 0.1f;

    [Header("Referensi (kosong = dicari otomatis)")]
    public Player_Exp exp;
    public Player_Health playerHealth;
    public Player_Combat playerCombat;
    public Player_Movement playerMovement;
    public Monkey_Combat monkeyCombat;
    public Monkey_Health monkeyHealth;
    public Combat_Fx combatFx;
    public Exp_UI ui;

    public bool IsChoosing { get; private set; }
    public int PendingPicks { get { return pending; } }

    /// <summary>
    /// Upgrade yang sudah dipilih, satu entri per jenis (urut sejak pertama kali diambil).
    /// Jumlah pengambilan tiap jenis lewat GetStacks. Dibaca Menu_UI untuk tab Upgrade.
    /// </summary>
    public IReadOnlyList<Upgrade_Data> Taken { get { return taken; } }

    /// <summary>(upgrade yang dipilih, jumlah stack-nya sekarang).</summary>
    public event Action<Upgrade_Data, int> Applied;

    readonly Dictionary<Upgrade_Data, int> stacks = new Dictionary<Upgrade_Data, int>();
    readonly List<Upgrade_Data> taken = new List<Upgrade_Data>();
    int pending;
    bool paused;
    float savedScale = 1f;

    void Start()
    {
        if (exp == null) exp = FindFirstObjectByType<Player_Exp>();
        if (playerHealth == null) playerHealth = FindFirstObjectByType<Player_Health>();
        if (playerCombat == null) playerCombat = FindFirstObjectByType<Player_Combat>();
        if (playerMovement == null) playerMovement = FindFirstObjectByType<Player_Movement>();
        if (monkeyCombat == null) monkeyCombat = FindFirstObjectByType<Monkey_Combat>();
        if (monkeyHealth == null) monkeyHealth = FindFirstObjectByType<Monkey_Health>();
        if (combatFx == null) combatFx = FindFirstObjectByType<Combat_Fx>();
        if (ui == null) ui = FindFirstObjectByType<Exp_UI>();

        if (exp != null) exp.LevelUp += OnLevelUp;
        else Debug.LogWarning("[Upgrade_Manager] Player_Exp tidak ditemukan.", this);
    }

    void OnDestroy()
    {
        if (exp != null) exp.LevelUp -= OnLevelUp;
    }

    void OnDisable()
    {
        if (paused) { Time.timeScale = savedScale; paused = false; }
    }

    public int GetStacks(Upgrade_Data d)
    {
        int s;
        return (d != null && stacks.TryGetValue(d, out s)) ? s : 0;
    }

    void OnLevelUp(int level)
    {
        pending++;
        if (!IsChoosing) StartCoroutine(ShowRoutine(true));
    }

    IEnumerator ShowRoutine(bool useDelay)
    {
        IsChoosing = true;
        if (useDelay && openDelay > 0f) yield return new WaitForSecondsRealtime(openDelay);

        if (pending <= 0) { EndChoosing(); yield break; }
        if (playerHealth != null && playerHealth.IsDead) { pending = 0; EndChoosing(); yield break; }

        List<Upgrade_Data> choices = Roll();
        if (choices.Count == 0)
        {
            Debug.LogWarning("[Upgrade_Manager] Tidak ada upgrade yang bisa dipilih (pool kosong / semua sudah maksimal).", this);
            pending = 0;
            EndChoosing();
            yield break;
        }

        pending--;
        if (pauseGameWhileChoosing && !paused)
        {
            savedScale = Time.timeScale;
            Time.timeScale = 0f;
            paused = true;
        }

        if (ui != null) ui.ShowChoices(choices, GetStacks, exp != null ? exp.Level : 1, Pick);
        else Pick(choices[0]);
    }

    void Pick(Upgrade_Data d)
    {
        if (d != null)
        {
            Apply(d);
            if (!taken.Contains(d)) taken.Add(d);   // catat untuk tab Upgrade (sekali per jenis)
            stacks[d] = GetStacks(d) + 1;
            Debug.Log("[Upgrade] " + d.upgradeName + " (" + d.StatsText + "), stack " + stacks[d]);
            if (Applied != null) Applied(d, stacks[d]);
        }

        if (pending > 0) StartCoroutine(ShowRoutine(false));
        else EndChoosing();
    }

    void EndChoosing()
    {
        IsChoosing = false;
        if (paused) { Time.timeScale = savedScale; paused = false; }
        if (ui != null) ui.Hide();
    }

    // ---------- undian ----------
    List<Upgrade_Data> Roll()
    {
        var candidates = new List<Upgrade_Data>();
        if (pool != null)
        {
            foreach (var d in pool)
            {
                if (d == null || d.weight <= 0f) continue;
                if (d.maxStacks > 0 && GetStacks(d) >= d.maxStacks) continue;
                if (!IsUseful(d)) continue;
                if (!candidates.Contains(d)) candidates.Add(d);
            }
        }

        var result = new List<Upgrade_Data>();
        int n = Mathf.Max(1, choiceCount);
        while (result.Count < n && candidates.Count > 0)
        {
            Upgrade_Data pick = PickWeighted(candidates);
            result.Add(pick);
            candidates.Remove(pick);
        }
        return result;
    }

    static Upgrade_Data PickWeighted(List<Upgrade_Data> list)
    {
        float total = 0f;
        foreach (var d in list) total += d.weight;
        float r = UnityEngine.Random.value * total;
        foreach (var d in list)
        {
            r -= d.weight;
            if (r <= 0f) return d;
        }
        return list[list.Count - 1];
    }

    bool MonkeyAlive { get { return monkeyHealth == null || !monkeyHealth.IsDead; } }

    // Upgrade yang tidak ada gunanya (komponen tidak ada, sudah penuh) tidak ikut diundi.
    bool IsUseful(Upgrade_Data d)
    {
        switch (d.type)
        {
            case Upgrade_Type.MaxHealth:
                return playerHealth != null;
            case Upgrade_Type.HealPlayer:
                return playerHealth != null && !playerHealth.IsDead && playerHealth.CurrentHealth < playerHealth.maxHealth;
            case Upgrade_Type.PlayerDamage:
            case Upgrade_Type.PlayerAttackSpeed:
            case Upgrade_Type.PlayerDashSpeed:
            case Upgrade_Type.AttackRange:
                return playerCombat != null;
            case Upgrade_Type.PlayerMoveSpeed:
                return playerMovement != null;
            case Upgrade_Type.MonkeyDamage:
            case Upgrade_Type.MonkeyStunTime:
            case Upgrade_Type.MonkeyCooldown:
                return monkeyCombat != null && MonkeyAlive;
            case Upgrade_Type.MonkeyMaxHealth:
                return monkeyHealth != null && !monkeyHealth.IsDead;
            case Upgrade_Type.HealMonkey:
                return monkeyHealth != null && !monkeyHealth.IsDead && !monkeyHealth.IsFull;
        }
        return false;
    }

    // ---------- penerapan ----------
    void Apply(Upgrade_Data d)
    {
        int whole = Mathf.RoundToInt(d.value);
        switch (d.type)
        {
            case Upgrade_Type.MaxHealth:
                if (playerHealth != null && whole > 0)
                {
                    playerHealth.maxHealth += whole;
                    playerHealth.Heal(whole);
                }
                break;

            case Upgrade_Type.PlayerDamage:
                if (playerCombat != null)
                {
                    int add = Mathf.Max(1, whole);
                    playerCombat.normalDamage += add;
                    playerCombat.stunnedDamage += add * 2;
                }
                break;

            case Upgrade_Type.PlayerAttackSpeed:
                if (playerCombat != null)
                    playerCombat.cooldown = Mathf.Max(minCooldown, playerCombat.cooldown * (1f - d.value));
                break;

            case Upgrade_Type.PlayerDashSpeed:
                if (playerCombat != null) playerCombat.dashSpeed += d.value;
                break;

            case Upgrade_Type.PlayerMoveSpeed:
                if (playerMovement != null) playerMovement.moveSpeed += d.value;
                break;

            case Upgrade_Type.AttackRange:
                if (playerCombat != null) playerCombat.targetRange += d.value;
                if (monkeyCombat != null) monkeyCombat.targetRange += d.value;
                break;

            case Upgrade_Type.MonkeyDamage:
                if (monkeyCombat != null)
                {
                    monkeyCombat.damage += Mathf.Max(1, whole);
                    // Combat_Fx: angka damage pukulan stun monyet (field di-rename dari monkeyDamageDisplay)
                    if (combatFx != null) combatFx.monkeyStunDamageDisplay = monkeyCombat.damage;
                }
                break;

            case Upgrade_Type.MonkeyStunTime:
                if (monkeyCombat != null) monkeyCombat.stunDuration += d.value;
                break;

            case Upgrade_Type.MonkeyCooldown:
                if (monkeyCombat != null)
                    monkeyCombat.cooldown = Mathf.Max(minCooldown, monkeyCombat.cooldown * (1f - d.value));
                break;

            case Upgrade_Type.MonkeyMaxHealth:
                if (monkeyHealth != null && whole > 0)
                {
                    monkeyHealth.maxHealth += whole;
                    monkeyHealth.Heal(whole);
                }
                break;

            case Upgrade_Type.HealPlayer:
                if (playerHealth != null && whole > 0) playerHealth.Heal(whole);
                break;

            case Upgrade_Type.HealMonkey:
                if (monkeyHealth != null && whole > 0) monkeyHealth.Heal(whole);
                break;
        }
    }

    [ContextMenu("Test: tampilkan pilihan upgrade")]
    void TestShow() { OnLevelUp(exp != null ? exp.Level : 1); }
}