using UnityEngine;
using UnityEngine.Events;

// Health player. Pasang di object Player (yang ber-Tag "Player").
// Event onHealthChanged bisa dihubungkan ke UI (hati) nanti lewat Inspector atau script.
//
// - Knockback: terpental menjauhi penyerang + hop kecil (visual lewat Jump_Visual).
//   Dijalankan di Update lewat posisi langsung, dan dicek lewat Map_Bounds.ResolveMove
//   (pola yang sama dengan Player_Movement) supaya tidak masuk air / keluar batas.
// - Selama Player_Combat.IsJumping: knockback + hop dilewati / dibatalkan (posisi dan tinggi
//   dipegang serangan). Selama IsHolding: hop dibatalkan, dorongan tetap jalan.
// - Saat mati: prefab death + SFX, sprite player dan bayangan disembunyikan.
public class Player_Health : MonoBehaviour, IDamageable
{
    [System.Serializable] public class IntIntEvent : UnityEvent<int, int> { }

    [Header("Health")]
    public int maxHealth = 100;

    [Header("Kena serang")]
    public float invulnerableTime = 0.5f;   // kebal sebentar setelah kena hit
    public Color flashColor = new Color(1f, 0.35f, 0.35f, 1f);
    public float flashDuration = 0.12f;

    [Header("Knockback")]
    [Tooltip("Lama terpental (detik). Kecepatan dorong mengecil linear sampai berhenti.")]
    [Min(0.01f)] public float knockbackDuration = 0.3f;
    [Tooltip("Tinggi hop saat terpental (visual saja, satuan unit dunia). 0 = tanpa hop.")]
    [Min(0f)] public float hopHeight = 0.35f;
    [Tooltip("Dorongan tidak boleh masuk air / keluar batas map (pakai Map_Bounds.ResolveMove).")]
    public bool respectMapBounds = true;

    [Header("Saat mati")]
    public Behaviour[] disableOnDeath;      // isi mis. Player_Movement supaya berhenti bergerak
    [Tooltip("Prefab yang muncul di posisi player saat mati (mis. animasi / sprite death). Kosong = tidak ada.")]
    public GameObject deathPrefab;
    [Tooltip("Geser posisi munculnya prefab death dari posisi player.")]
    public Vector3 deathPrefabOffset = Vector3.zero;
    [Tooltip("Prefab death dihapus setelah n detik. 0 = dibiarkan.")]
    [Min(0f)] public float deathPrefabLifetime = 0f;
    [Tooltip("Sembunyikan sprite player saat mati supaya tidak tumpang tindih dengan prefab death.")]
    public bool hidePlayerOnDeath = true;
    [Tooltip("Sembunyikan Player_FakeShadow (bayangan di bawah player) saat mati.")]
    public bool hideShadowOnDeath = true;

    [Header("Death SFX")]
    public AudioClip deathSfx;
    [Range(0f, 1f)] public float deathSfxVolume = 1f;
    [Range(0.5f, 2f)] public float deathSfxPitch = 1f;

    [Header("Event")]
    public IntIntEvent onHealthChanged = new IntIntEvent();   // (sekarang, maksimum)
    public UnityEvent onDied = new UnityEvent();

    public int CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    SpriteRenderer sr;
    Rigidbody2D rb;
    Jump_Visual jumpVisual;
    Player_Combat combat;
    Color baseColor = Color.white;
    float invulnerableUntil;
    float flashUntil;

    // knockback
    Vector2 knockVelocity;
    float knockTimeLeft;
    float knockTotal;
    bool hopping;

    bool CombatJumping { get { return combat != null && combat.IsJumping; } }
    bool CombatHolding { get { return combat != null && combat.IsHolding; } }

    void Awake()
    {
        CurrentHealth = maxHealth;
        sr = GetComponentInChildren<SpriteRenderer>();
        rb = GetComponent<Rigidbody2D>();
        jumpVisual = GetComponent<Jump_Visual>();
        combat = GetComponent<Player_Combat>();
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

        ApplyKnockback(Time.deltaTime);
    }

    void ApplyKnockback(float dt)
    {
        if (knockTimeLeft <= 0f)
        {
            EndHop();
            return;
        }
        if (dt <= 0f) return;   // game di-pause (timeScale 0): tahan, jangan reset hop

        // Lompat serang memegang posisi dan tinggi: batalkan knockback tanpa menyentuh tinggi
        if (CombatJumping)
        {
            knockTimeLeft = 0f;
            knockVelocity = Vector2.zero;
            hopping = false;
            return;
        }
        // Saat hold / pukul: dorongan lanjut, hop dibatalkan
        if (hopping && CombatHolding) EndHop();

        float k = Mathf.Clamp01(knockTimeLeft / knockTotal);   // 1 -> 0
        knockTimeLeft -= dt;
        Vector2 d = knockVelocity * k * dt;

        bool useRb = rb != null && rb.bodyType != RigidbodyType2D.Static;
        Vector2 from = useRb ? rb.position : (Vector2)transform.position;

        // Sama seperti Player_Movement.FilterMove: ditahan air / batas map
        if (respectMapBounds && d != Vector2.zero)
        {
            Map_Bounds mb = Map_Bounds.Instance;
            if (mb != null)
            {
                Vector2 end = mb.ResolveMove(from, d, out bool stop);
                d = stop ? Vector2.zero : end - from;
            }
        }

        if (d != Vector2.zero)
        {
            if (useRb) rb.position = from + d;
            else transform.position += (Vector3)d;
        }

        // Hop: parabola 0 -> hopHeight -> 0 selama knockback
        if (hopping && jumpVisual != null)
        {
            float t = Mathf.Clamp01(1f - knockTimeLeft / knockTotal);   // 0 -> 1
            jumpVisual.SetHeight(4f * hopHeight * t * (1f - t));
            if (knockTimeLeft <= 0f) EndHop();
        }
    }

    void EndHop()
    {
        if (!hopping) return;
        hopping = false;
        if (jumpVisual != null) jumpVisual.SetHeight(0f);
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

    /// <summary>
    /// Pentalkan player menjauhi titik <paramref name="from"/>. <paramref name="speed"/> = kecepatan awal
    /// (unit dunia per detik); jarak total kira-kira speed x Knockback Duration / 2.
    /// Diabaikan kalau player sudah mati atau sedang melompat (serangan klik kiri).
    /// </summary>
    public void Knockback(Vector2 from, float speed)
    {
        if (IsDead || speed <= 0f) return;
        if (CombatJumping) return;

        Vector2 dir = (Vector2)transform.position - from;
        if (dir.sqrMagnitude < 0.0001f) dir = Random.insideUnitCircle;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;

        knockVelocity = dir.normalized * speed;
        knockTotal = Mathf.Max(0.01f, knockbackDuration);
        knockTimeLeft = knockTotal;

        hopping = hopHeight > 0f && jumpVisual != null && !CombatHolding;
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
        knockTimeLeft = 0f;
        knockVelocity = Vector2.zero;
        EndHop();

        foreach (var b in disableOnDeath)
            if (b != null) b.enabled = false;

        PlayDeathSfx();
        SpawnDeathPrefab();

        if (hidePlayerOnDeath)
        {
            foreach (var r in GetComponentsInChildren<SpriteRenderer>())
                r.enabled = false;
        }

        // Player_FakeShadow menyalakan lagi renderer-nya tiap LateUpdate, jadi dimatikan lewat komponennya.
        if (hideShadowOnDeath)
        {
            foreach (var s in GetComponentsInChildren<Player_FakeShadow>(true))
                s.SetVisible(false);
        }

        onDied.Invoke();
    }

    void SpawnDeathPrefab()
    {
        if (deathPrefab == null) return;
        GameObject go = Instantiate(deathPrefab, transform.position + deathPrefabOffset, Quaternion.identity);
        if (deathPrefabLifetime > 0f) Destroy(go, deathPrefabLifetime);
    }

    void PlayDeathSfx()
    {
        if (deathSfx == null) return;
        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(deathSfx, deathSfxVolume, deathSfxPitch);
        else
            AudioSource.PlayClipAtPoint(deathSfx, transform.position, deathSfxVolume);
    }

    [ContextMenu("Test: kena 10 damage")]
    void TestDamage() { TakeDamage(10, transform.position); }

    [ContextMenu("Test: knockback dari kiri")]
    void TestKnockback() { Knockback((Vector2)transform.position + Vector2.left, 6f); }

    [ContextMenu("Test: mati")]
    void TestDie() { if (!IsDead) { CurrentHealth = 0; onHealthChanged.Invoke(CurrentHealth, maxHealth); Die(); } }
}