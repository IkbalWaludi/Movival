using System;
using UnityEngine;

// Health zombie: damage, efek kena pukul, stun, health bar di atas kepala, mati lalu memudar.
// Kalau Zombie_Controller punya animasi death, fade baru mulai setelah animasi death selesai.
public class Zombie_Health : MonoBehaviour, IDamageable
{
    [Header("Health")]
    public int maxHealth = 30;

    [Header("Reward")]
    [Tooltip("EXP yang didapat player saat zombie ini mati.")]
    [Min(0)] public int expReward = 10;

    [Header("Efek kena pukul")]
    [Tooltip("Matikan kalau animasi Hit sudah dipakai (warna merah tidak diperlukan lagi).")]
    public bool tintOnHit = true;
    public Color hitColor = new Color(1f, 0.4f, 0.4f, 1f);
    public float hitFlashTime = 0.1f;
    public float knockbackDistance = 0.15f;  // dorongan kecil menjauh dari penyerang

    [Header("Stun")]
    [Tooltip("Matikan kalau animasi Stun sudah dipakai (warna biru tidak diperlukan lagi).")]
    public bool tintOnStun = true;
    public Color stunColor = new Color(0.6f, 0.8f, 1f, 1f);   // warna zombie selama stun

    [Header("Saat mati")]
    [Tooltip("Diam dulu sebelum memudar. Dihitung sejak animasi death selesai (kalau ada), atau sejak mati.")]
    public float fadeDelay = 1f;
    public float fadeTime = 0.6f;

    [Header("Health bar (di atas kepala)")]
    public bool showHealthBar = true;
    public bool hideBarWhenFull = true;
    public Vector2 barSize = new Vector2(0.8f, 0.1f);
    public Vector2 barOffset = new Vector2(0f, 1.7f);   // dari pivot (kaki) ke atas kepala
    public Color barBackColor = new Color(0f, 0f, 0f, 0.75f);
    public Color barFillColor = new Color(0.9f, 0.2f, 0.25f, 1f);

    public int CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    /// <summary>True selama zombie sedang stun (tidak bergerak / menyerang).</summary>
    public bool IsStunned => !IsDead && Time.time < stunUntil;

    public event Action<int, int> HealthChanged;   // (sekarang, maksimum)
    public event Action<Vector2> Damaged;          // posisi penyerang
    public event Action Died;

    /// <summary>Global: terpicu untuk zombie mana pun yang mati (dipakai Player_Exp).</summary>
    public static event Action<Zombie_Health> AnyDied;

    SpriteRenderer sr;
    Zombie_Controller ctrl;
    Color baseColor = Color.white;
    float flashUntil;
    float stunUntil;
    float deathTime;

    static Sprite barSprite;
    Transform barRoot;
    SpriteRenderer barBack, barFill;

    void Awake()
    {
        CurrentHealth = maxHealth;
        sr = GetComponentInChildren<SpriteRenderer>();
        ctrl = GetComponent<Zombie_Controller>();
        if (sr != null) baseColor = sr.color;
        BuildBar();
        UpdateBar();
    }

    void Update()
    {
        if (IsDead)
        {
            // Tunggu animasi death selesai dulu: hitung mundur fadeDelay baru mulai setelah itu
            if (ctrl != null && ctrl.HasDeathAnim && !ctrl.DeathAnimDone)
            {
                deathTime = Time.time;
                return;
            }

            float t = Time.time - deathTime;
            if (t > fadeDelay)
            {
                float a = 1f - (t - fadeDelay) / Mathf.Max(0.01f, fadeTime);
                if (sr != null)
                {
                    var c = baseColor; c.a = Mathf.Clamp01(a);
                    sr.color = c;
                }
                if (a <= 0f) Destroy(gameObject);
            }
            return;
        }

        if (sr != null)
        {
            if (flashUntil > 0f && Time.time >= flashUntil) flashUntil = 0f;

            // Selama tidak sedang flash kena pukul: warna stun (kalau aktif) atau warna asli
            if (flashUntil <= 0f) sr.color = (IsStunned && tintOnStun) ? stunColor : baseColor;
        }
    }

    void LateUpdate()
    {
        // health bar ikut urutan tampil zombie (kompatibel dengan Y_Sort)
        if (barRoot != null && sr != null)
        {
            barBack.sortingLayerID = sr.sortingLayerID;
            barFill.sortingLayerID = sr.sortingLayerID;
            barBack.sortingOrder = sr.sortingOrder + 1;
            barFill.sortingOrder = sr.sortingOrder + 2;
        }
    }

    public void TakeDamage(int amount, Vector2 hitFrom)
    {
        if (IsDead || amount <= 0) return;

        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);

        if (sr != null && tintOnHit)
        {
            sr.color = hitColor;
            flashUntil = Time.time + hitFlashTime;
        }

        Vector2 away = (Vector2)transform.position - hitFrom;
        if (away.sqrMagnitude > 0.0001f)
            transform.position += (Vector3)(away.normalized * knockbackDistance);

        UpdateBar();
        if (HealthChanged != null) HealthChanged(CurrentHealth, maxHealth);
        if (Damaged != null) Damaged(hitFrom);

        if (CurrentHealth <= 0) Die();
    }

    /// <summary>
    /// Damage dari status (terbakar, dll): mengurangi HP dan memicu mati seperti biasa, tetapi TANPA knockback,
    /// kilatan merah, dan animasi Hit, supaya zombie tidak tersendat tiap tick.
    /// </summary>
    public void TakeStatusDamage(int amount)
    {
        if (IsDead || amount <= 0) return;

        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
        UpdateBar();
        if (HealthChanged != null) HealthChanged(CurrentHealth, maxHealth);

        if (CurrentHealth <= 0) Die();
    }

    /// <summary>Bikin zombie stun selama [duration] detik. Stun yang lebih lama menggantikan yang lebih pendek.</summary>
    public void Stun(float duration)
    {
        if (IsDead || duration <= 0f) return;
        stunUntil = Mathf.Max(stunUntil, Time.time + duration);
    }

    void Die()
    {
        IsDead = true;
        deathTime = Time.time;
        if (sr != null) sr.color = baseColor;

        // Collider mati supaya zombie yang sedang sekarat tidak bisa dibidik / dipukul lagi
        foreach (var col in GetComponentsInChildren<Collider2D>())
            col.enabled = false;
        if (barRoot != null) barRoot.gameObject.SetActive(false);

        if (Died != null) Died();
        if (AnyDied != null) AnyDied(this);
    }

    // ---------- health bar ----------
    void BuildBar()
    {
        if (!showHealthBar) return;

        if (barSprite == null)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            barSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0f, 0.5f), 1f); // pivot kiri
        }

        barRoot = new GameObject("HealthBar").transform;
        barRoot.SetParent(transform, false);
        barRoot.localPosition = barOffset;

        float border = 0.03f;
        barBack = MakeBarPart("Back", barBackColor);
        barBack.transform.localPosition = new Vector3(-(barSize.x / 2f + border), 0f, 0f);
        barBack.transform.localScale = new Vector3(barSize.x + border * 2f, barSize.y + border * 2f, 1f);

        barFill = MakeBarPart("Fill", barFillColor);
        barFill.transform.localPosition = new Vector3(-barSize.x / 2f, 0f, 0f);
        barFill.transform.localScale = new Vector3(barSize.x, barSize.y, 1f);
    }

    SpriteRenderer MakeBarPart(string partName, Color color)
    {
        var go = new GameObject(partName);
        go.transform.SetParent(barRoot, false);
        var r = go.AddComponent<SpriteRenderer>();
        r.sprite = barSprite;
        r.color = color;
        return r;
    }

    void UpdateBar()
    {
        if (barRoot == null) return;
        float ratio = maxHealth > 0 ? (float)CurrentHealth / maxHealth : 0f;
        barFill.transform.localScale = new Vector3(barSize.x * ratio, barSize.y, 1f);
        barRoot.gameObject.SetActive(!IsDead && !(hideBarWhenFull && CurrentHealth >= maxHealth));
    }

    [ContextMenu("Test: kena 10 damage")]
    void TestDamage() { TakeDamage(10, (Vector2)transform.position + Vector2.left); }

    [ContextMenu("Test: stun 2 detik")]
    void TestStun() { Stun(2f); }
}