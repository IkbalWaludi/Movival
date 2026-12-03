using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Health monyet. Pasang di Monkey (satu GameObject dengan Monkey_Movement).
/// Pola sama dengan Player_Health: kebal sebentar setelah kena hit, flash merah, nonaktifkan
/// komponen saat mati, dan event untuk UI. Implement IDamageable supaya zombie atau
/// Monkey_Hunger / Monkey_Thirst bisa melukainya lewat TakeDamage.
///
/// Saat mati: Monkey_Movement dan Monkey_Combat otomatis dimatikan (monyet berhenti mengikuti),
/// prefab VFX mati dimunculkan (opsional), SFX mati diputar (opsional), lalu monyet
/// disembunyikan (SetActive false) atau di-Destroy.
/// </summary>
[DisallowMultipleComponent]
public class Monkey_Health : MonoBehaviour, IDamageable
{
    [System.Serializable] public class IntIntEvent : UnityEvent<int, int> { }

    [Header("Health")]
    [Min(1)] public int maxHealth = 50;

    [Header("Kena serang")]
    public float invulnerableTime = 0.5f;
    public Color flashColor = new Color(1f, 0.35f, 0.35f, 1f);
    public float flashDuration = 0.12f;

    [Header("Saat mati")]
    [Tooltip("Komponen tambahan yang dimatikan saat monyet mati. Monkey_Movement dan Monkey_Combat sudah otomatis kalau Auto Disable aktif.")]
    public Behaviour[] disableOnDeath;
    [Tooltip("Matikan Monkey_Movement dan Monkey_Combat otomatis saat mati (tanpa perlu diisi di Disable On Death).")]
    public bool autoDisableMovementAndCombat = true;

    [Header("VFX mati")]
    [Tooltip("Prefab VFX saat monyet mati (SpriteRenderer / Animator / Particle System, tanpa collider). Kosong = tanpa VFX.")]
    public GameObject deathVfxPrefab;
    [Tooltip("Geser posisi VFX dari posisi monyet (unit dunia).")]
    public Vector2 deathVfxOffset = new Vector2(0f, 0.3f);
    [Tooltip("Skala VFX dikali nilai ini.")]
    [Min(0.01f)] public float deathVfxScale = 1f;
    [Tooltip("VFX dihapus setelah sekian detik. 0 = tidak dihapus otomatis (prefab menghapus dirinya sendiri).")]
    [Min(0f)] public float deathVfxLifetime = 2f;
    [Tooltip("Sorting layer VFX mengikuti sprite monyet, Order = Order monyet + offset ini + Order di prefab.")]
    public bool vfxFollowSorting = true;
    public int vfxSortingOffset = 1;

    [Header("SFX mati")]
    public AudioClip deathSfx;
    [Range(0f, 1f)] public float deathSfxVolume = 1f;
    [Range(0f, 0.5f)] public float deathSfxPitchRandom = 0.05f;

    [Header("Hilang")]
    [Tooltip("Sembunyikan monyet saat mati.")]
    public bool hideOnDeath = true;
    [Tooltip("Jeda sebelum monyet hilang (detik). 0 = langsung hilang bersamaan dengan VFX.")]
    [Min(0f)] public float hideDelay = 0f;
    [Tooltip("Aktif = monyet di-Destroy. Mati (disarankan) = GameObject dimatikan, supaya script lain yang menyimpan referensi monyet tidak error.")]
    public bool destroyInsteadOfDeactivate = false;

    [Header("Event")]
    public IntIntEvent onHealthChanged = new IntIntEvent();   // (sekarang, maksimum)
    public UnityEvent onDied = new UnityEvent();

    public int CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsFull { get { return CurrentHealth >= maxHealth; } }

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
        if (IsDead) return;
        IsDead = true;
        flashUntil = 0f;
        if (sr != null) sr.color = baseColor;

        StopMonkey();

        onDied.Invoke();

        SpawnDeathVfx();
        PlayDeathSfx();

        if (!hideOnDeath) return;
        if (hideDelay > 0f) StartCoroutine(HideAfter(hideDelay));
        else Hide();
    }

    /// <summary>Hentikan gerak, serangan, dan fisika monyet.</summary>
    void StopMonkey()
    {
        if (disableOnDeath != null)
        {
            foreach (var b in disableOnDeath)
                if (b != null) StopBehaviour(b);
        }

        if (autoDisableMovementAndCombat)
        {
            var move = GetComponent<Monkey_Movement>();
            if (move != null) StopBehaviour(move);
            var combat = GetComponent<Monkey_Combat>();
            if (combat != null) StopBehaviour(combat);
        }

        // Turunkan sprite ke tanah kalau mati saat melompat
        var jv = GetComponent<Jump_Visual>();
        if (jv != null) jv.SetHeight(0f);

        // Bekukan fisika supaya tidak terdorong selama jeda hilang
        var rb = GetComponent<Rigidbody2D>();
        if (rb != null) rb.simulated = false;
    }

    static void StopBehaviour(Behaviour b)
    {
        // Coroutine tetap jalan walau komponen dimatikan, jadi hentikan juga
        var mb = b as MonoBehaviour;
        if (mb != null) mb.StopAllCoroutines();
        b.enabled = false;
    }

    void SpawnDeathVfx()
    {
        if (deathVfxPrefab == null) return;

        Vector3 pos = transform.position + (Vector3)deathVfxOffset;
        GameObject fx = Instantiate(deathVfxPrefab, pos, Quaternion.identity);
        fx.transform.localScale = deathVfxPrefab.transform.localScale * deathVfxScale;

        if (vfxFollowSorting && sr != null)
        {
            foreach (var r in fx.GetComponentsInChildren<Renderer>(true))
            {
                r.sortingLayerID = sr.sortingLayerID;
                r.sortingOrder = sr.sortingOrder + vfxSortingOffset + r.sortingOrder;
            }
        }

        if (deathVfxLifetime > 0f) Destroy(fx, deathVfxLifetime);
    }

    void PlayDeathSfx()
    {
        if (deathSfx == null) return;
        float pitch = 1f + Random.Range(-deathSfxPitchRandom, deathSfxPitchRandom);
        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(deathSfx, deathSfxVolume, pitch);
        else
            AudioSource.PlayClipAtPoint(deathSfx, transform.position, deathSfxVolume);
    }

    IEnumerator HideAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        Hide();
    }

    void Hide()
    {
        if (destroyInsteadOfDeactivate) Destroy(gameObject);
        else gameObject.SetActive(false);
    }

    [ContextMenu("Test: kena 10 damage")]
    void TestDamage() { TakeDamage(10, transform.position); }

    [ContextMenu("Test: heal 10")]
    void TestHeal() { Heal(10); }

    [ContextMenu("Test: mati sekarang")]
    void TestKill()
    {
        invulnerableUntil = 0f;
        TakeDamage(CurrentHealth, transform.position);
    }
}