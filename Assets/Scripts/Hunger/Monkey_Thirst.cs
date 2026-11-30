using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Thirst (haus) monyet. Pasang di Monkey (satu GameObject dengan Monkey_Health).
/// Cara kerjanya sama dengan Monkey_Hunger, tapi turun sedikit lebih cepat.
/// Saat habis, monyet kena damage berkala lewat Monkey_Health.TakeDamage.
/// </summary>
[DisallowMultipleComponent]
public class Monkey_Thirst : MonoBehaviour
{
    [System.Serializable] public class IntIntEvent : UnityEvent<int, int> { }

    [Header("Thirst")]
    [Min(1)] public int maxThirst = 100;
    [Tooltip("Thirst berkurang per detik. 0.4 = penuh sampai habis sekitar 250 detik.")]
    [Min(0f)] public float decayPerSecond = 0.4f;

    [Header("Dehidrasi (thirst = 0)")]
    public int dehydrationDamage = 2;
    [Min(0.1f)] public float dehydrationInterval = 2.5f;

    [Header("Event")]
    public IntIntEvent onThirstChanged = new IntIntEvent();   // (sekarang, maksimum)

    public float CurrentThirst { get; private set; }
    public int CurrentThirstInt { get { return Mathf.CeilToInt(CurrentThirst); } }
    public bool IsFull { get { return CurrentThirst >= maxThirst - 0.01f; } }
    public bool IsDehydrated { get { return CurrentThirst <= 0f; } }

    Monkey_Health health;
    int lastShown = -1;
    float nextDamageTime;

    void Awake()
    {
        CurrentThirst = maxThirst;
        health = GetComponent<Monkey_Health>();
    }

    void Start()
    {
        Notify(true);
    }

    void Update()
    {
        if (health != null && health.IsDead) return;

        if (CurrentThirst > 0f)
        {
            CurrentThirst = Mathf.Max(0f, CurrentThirst - decayPerSecond * Time.deltaTime);
            Notify(false);
            if (CurrentThirst <= 0f) nextDamageTime = Time.time + dehydrationInterval;
        }
        else if (health != null && Time.time >= nextDamageTime)
        {
            nextDamageTime = Time.time + dehydrationInterval;
            health.TakeDamage(dehydrationDamage, transform.position);
        }
    }

    /// <summary>Pulihkan thirst (dipanggil saat monyet diberi minum).</summary>
    public void Restore(int amount)
    {
        if (amount <= 0) return;
        CurrentThirst = Mathf.Min(maxThirst, CurrentThirst + amount);
        Notify(false);
    }

    void Notify(bool force)
    {
        int now = CurrentThirstInt;
        if (!force && now == lastShown) return;
        lastShown = now;
        onThirstChanged.Invoke(now, maxThirst);
    }

    [ContextMenu("Test: thirst -30")]
    void TestDrain() { CurrentThirst = Mathf.Max(0f, CurrentThirst - 30f); Notify(false); }
}