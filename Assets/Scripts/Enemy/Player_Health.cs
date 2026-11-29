using UnityEngine;
using UnityEngine.Events;

// Health player (minimal). Pasang di object Player (yang ber-Tag "Player").
// Event onHealthChanged bisa dihubungkan ke UI (hati) nanti lewat Inspector atau script.
public class Player_Health : MonoBehaviour, IDamageable
{
    [System.Serializable] public class IntIntEvent : UnityEvent<int, int> { }

    [Header("Health")]
    public int maxHealth = 100;

    [Header("Kena serang")]
    public float invulnerableTime = 0.5f;   // kebal sebentar setelah kena hit
    public Color flashColor = new Color(1f, 0.35f, 0.35f, 1f);
    public float flashDuration = 0.12f;

    [Header("Saat mati")]
    public Behaviour[] disableOnDeath;      // isi mis. Player_Movement supaya berhenti bergerak

    [Header("Event")]
    public IntIntEvent onHealthChanged = new IntIntEvent();   // (sekarang, maksimum)
    public UnityEvent onDied = new UnityEvent();

    public int CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    SpriteRenderer sr;
    Color baseColor = Color.white;
    float invulnerableUntil;
    float flashUntil;

    void Awake()
    {
        CurrentHealth = maxHealth;
        sr = GetComponentInChildren<SpriteRenderer>();
        if (sr != null) baseColor = sr.color;
    }

    void Start()
    {
        onHealthChanged.Invoke(CurrentHealth, maxHealth);
    }

    void Update()
    {
        if (sr != null && flashUntil > 0f && Time.time >= flashUntil)
        {
            flashUntil = 0f;
            sr.color = baseColor;
        }
    }

    public void TakeDamage(int amount, Vector2 hitFrom)
    {
        if (IsDead || amount <= 0) return;
        if (Time.time < invulnerableUntil) return;

        invulnerableUntil = Time.time + invulnerableTime;
        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
        onHealthChanged.Invoke(CurrentHealth, maxHealth);

        if (sr != null)
        {
            sr.color = flashColor;
            flashUntil = Time.time + flashDuration;
        }

        if (CurrentHealth <= 0) Die();
    }

    public void Heal(int amount)
    {
        if (IsDead || amount <= 0) return;
        CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
        onHealthChanged.Invoke(CurrentHealth, maxHealth);
    }

    void Die()
    {
        IsDead = true;
        foreach (var b in disableOnDeath)
            if (b != null) b.enabled = false;
        onDied.Invoke();
    }

    [ContextMenu("Test: kena 10 damage")]
    void TestDamage() { TakeDamage(10, transform.position); }
}