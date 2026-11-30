using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Hunger player. Pasang di Player (satu GameObject dengan Player_Health).
/// Hunger turun pelan seiring waktu. Saat habis, player kena damage berkala lewat
/// Player_Health.TakeDamage (jadi ikut kebal sebentar + flash merah seperti biasa).
/// Makan memulihkan hunger lewat Restore().
/// </summary>
[DisallowMultipleComponent]
public class Player_Hunger : MonoBehaviour
{
    [System.Serializable] public class IntIntEvent : UnityEvent<int, int> { }

    [Header("Hunger")]
    [Min(1)] public int maxHunger = 100;
    [Tooltip("Hunger berkurang per detik. 0.5 = penuh sampai habis sekitar 200 detik.")]
    [Min(0f)] public float decayPerSecond = 0.5f;

    [Header("Kelaparan (hunger = 0)")]
    public int starveDamage = 2;
    [Min(0.1f)] public float starveInterval = 2f;

    [Header("Event")]
    public IntIntEvent onHungerChanged = new IntIntEvent();   // (sekarang, maksimum)

    public float CurrentHunger { get; private set; }
    public int CurrentHungerInt { get { return Mathf.CeilToInt(CurrentHunger); } }
    public bool IsFull { get { return CurrentHunger >= maxHunger - 0.01f; } }
    public bool IsStarving { get { return CurrentHunger <= 0f; } }

    Player_Health health;
    int lastShown = -1;
    float nextStarveTime;

    void Awake()
    {
        CurrentHunger = maxHunger;
        health = GetComponent<Player_Health>();
    }

    void Start()
    {
        Notify(true);
    }

    void Update()
    {
        if (health != null && health.IsDead) return;

        if (CurrentHunger > 0f)
        {
            CurrentHunger = Mathf.Max(0f, CurrentHunger - decayPerSecond * Time.deltaTime);
            Notify(false);
            if (CurrentHunger <= 0f) nextStarveTime = Time.time + starveInterval;
        }
        else if (health != null && Time.time >= nextStarveTime)
        {
            nextStarveTime = Time.time + starveInterval;
            health.TakeDamage(starveDamage, transform.position);
        }
    }

    /// <summary>Pulihkan hunger (dipanggil saat makan).</summary>
    public void Restore(int amount)
    {
        if (amount <= 0) return;
        CurrentHunger = Mathf.Min(maxHunger, CurrentHunger + amount);
        Notify(false);
    }

    void Notify(bool force)
    {
        int now = CurrentHungerInt;
        if (!force && now == lastShown) return;
        lastShown = now;
        onHungerChanged.Invoke(now, maxHunger);
    }

    [ContextMenu("Test: hunger -30")]
    void TestDrain() { CurrentHunger = Mathf.Max(0f, CurrentHunger - 30f); Notify(false); }
}