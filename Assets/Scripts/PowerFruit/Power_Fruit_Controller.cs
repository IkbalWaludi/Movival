using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pasang di Player (bersama Player_Combat) DAN di Monkey (bersama Monkey_Combat). Menyimpan Power Fruit yang
/// sedang aktif di pemilik komponen ini dan memicu efeknya tiap kali serangannya kena:
///  - Player : tiap basic attack kena (event Player_Combat.Hit).
///  - Monkey : tiap serangan kepala kena (event Monkey_Combat.Stunned).
/// Efek per buah:
///  - Electric Banana : peluang zap, lalu petir loncat (chain) ke musuh di sekitar.
///  - Fire Apple      : musuh terbakar + meninggalkan api di tanah (Fire_Patch) yang membakar musuh yang lewat.
///  - Shadow Berry    : bayangan (Shadow_Afterimage) muncul dari belakang dan memukul area.
/// Power Fruit didapat dari crate (Item_Data tipe PowerFruit). Player memakainya lewat Backpack > Consume
/// (Player_Inventory.ConsumeAt), monyet lewat Backpack > Feed Monkey (Player_Inventory.FeedMonkeyAt).
/// Memakai buah lain menggantikan yang sedang aktif. Angka Player dan Monkey diatur terpisah di Inspector
/// masing-masing komponen.
/// </summary>
[DisallowMultipleComponent]
public class Power_Fruit_Controller : MonoBehaviour
{
    [Serializable]
    public class ElectricSettings
    {
        [Tooltip("Peluang zap tiap serangan kena (%).")]
        [Range(0f, 100f)] public float chancePercent = 25f;
        [Tooltip("Berapa kali petir loncat ke musuh lain setelah musuh yang dipukul.")]
        [Min(0)] public int chains = 3;
        [Tooltip("Damage tiap sambaran.")]
        [Min(0)] public int damage = 3;
        [Tooltip("Jarak maksimum petir loncat ke musuh berikutnya (unit).")]
        [Min(0.5f)] public float chainRange = 3f;
        [Tooltip("Jeda antar loncatan (detik).")]
        [Min(0f)] public float chainDelay = 0.07f;
        [Tooltip("Kalau aktif, musuh yang dipukul juga ikut tersambar sebelum petir loncat.")]
        public bool zapHitTarget = true;
        public Color glowColor = new Color(1f, 0.9f, 0.25f, 1f);
    }

    [Serializable]
    public class FireSettings
    {
        [Tooltip("Damage tiap tick terbakar.")]
        [Min(0)] public int burnDamage = 1;
        [Tooltip("Jeda antar tick terbakar (detik).")]
        [Min(0.05f)] public float burnTick = 0.5f;
        [Tooltip("Lama terbakar (detik). Diperpanjang kalau terkena api lagi.")]
        [Min(0.1f)] public float burnDuration = 3f;
        [Tooltip("Tinggalkan api di tanah tempat musuh dipukul.")]
        public bool leaveFirePatch = true;
        [Tooltip("Radius api di tanah (unit).")]
        [Min(0.2f)] public float patchRadius = 0.8f;
        [Tooltip("Lama api di tanah menyala (detik).")]
        [Min(0.5f)] public float patchDuration = 4f;
        [Tooltip("Jeda api memeriksa dan membakar musuh di dalamnya (detik).")]
        [Min(0.05f)] public float patchTick = 0.25f;
        public Color fireColor = new Color(1f, 0.5f, 0.1f, 1f);
    }

    [Serializable]
    public class ShadowSettings
    {
        [Tooltip("Damage area dari pukulan bayangan.")]
        [Min(0)] public int damage = 3;
        [Tooltip("Radius area damage (unit).")]
        [Min(0.3f)] public float radius = 1.4f;
        [Tooltip("Jarak bayangan muncul di belakang pemilik (unit).")]
        [Min(0f)] public float behindDistance = 1.3f;
        [Tooltip("Lama bayangan memudar masuk (detik).")]
        [Min(0f)] public float appearTime = 0.12f;
        [Tooltip("Jeda bayangan sebelum melesat (detik).")]
        [Min(0f)] public float windup = 0.15f;
        [Tooltip("Lama bayangan melesat ke musuh (detik).")]
        [Min(0.02f)] public float lungeTime = 0.12f;
        [Tooltip("Jarak bayangan berhenti dari musuh saat memukul (unit).")]
        [Min(0f)] public float strikeStandOff = 0.6f;
        [Tooltip("Lama bayangan memudar setelah memukul (detik).")]
        [Min(0.02f)] public float fadeTime = 0.25f;
        public Color shadowColor = new Color(0.35f, 0.12f, 0.6f, 0.75f);
    }

    [Header("Electric Banana")]
    public ElectricSettings electric = new ElectricSettings();

    [Header("Fire Apple")]
    public FireSettings fire = new FireSettings();

    [Header("Shadow Berry")]
    public ShadowSettings shadow = new ShadowSettings();

    [Header("Status")]
    [Tooltip("Khusus tes di Editor: kekuatan yang langsung aktif saat game mulai, tanpa perlu makan buah.")]
    public Power_Fruit_Type startWith = Power_Fruit_Type.None;
    [Tooltip("Hanya tampilan: kekuatan yang sedang aktif.")]
    [SerializeField] Power_Fruit_Type activeView;

    /// <summary>Power Fruit yang sedang aktif (None = tidak ada).</summary>
    public Power_Fruit_Type Active { get; private set; }
    /// <summary>Sisa waktu kekuatan (detik). -1 = tanpa batas waktu.</summary>
    public float TimeLeft { get { return activeUntil <= 0f ? -1f : Mathf.Max(0f, activeUntil - Time.time); } }
    /// <summary>Kekuatan berganti (aktif / diganti / habis).</summary>
    public event Action<Power_Fruit_Type> Changed;

    /// <summary>SpriteRenderer badan pemilik (di root, dipakai Shadow_Afterimage untuk menyalin sprite).</summary>
    public SpriteRenderer BodyRenderer { get { return bodySr; } }

    public LayerMask EnemyMask
    {
        get
        {
            if (playerCombat != null) return playerCombat.enemyMask;
            if (monkeyCombat != null) return monkeyCombat.enemyMask;
            return ~0;
        }
    }

    Player_Combat playerCombat;
    Monkey_Combat monkeyCombat;
    Jump_Visual jumpVisual;
    SpriteRenderer bodySr;
    float activeUntil;

    void Awake()
    {
        playerCombat = GetComponent<Player_Combat>();
        monkeyCombat = GetComponent<Monkey_Combat>();
        jumpVisual = GetComponent<Jump_Visual>();
        bodySr = GetComponent<SpriteRenderer>();
        if (bodySr == null) bodySr = GetComponentInChildren<SpriteRenderer>();

        if (playerCombat == null && monkeyCombat == null)
            Debug.LogWarning("[Power_Fruit_Controller] Butuh Player_Combat atau Monkey_Combat di objek yang sama.", this);
    }

    void OnEnable()
    {
        if (playerCombat != null) playerCombat.Hit += OnPlayerHit;
        if (monkeyCombat != null) monkeyCombat.Stunned += OnTargetHit;
    }

    void OnDisable()
    {
        if (playerCombat != null) playerCombat.Hit -= OnPlayerHit;
        if (monkeyCombat != null) monkeyCombat.Stunned -= OnTargetHit;
    }

    void Start()
    {
        if (startWith != Power_Fruit_Type.None) Activate(startWith, 0f);
    }

    void Update()
    {
        if (Active != Power_Fruit_Type.None && activeUntil > 0f && Time.time >= activeUntil) Clear();
    }

    // =====================================================
    // AKTIFKAN / LEPAS
    // =====================================================
    /// <summary>Dipanggil Player_Inventory saat Power Fruit dipakai (Consume atau Feed Monkey).</summary>
    public void Equip(Item_Data item)
    {
        if (item == null || item.powerFruit == Power_Fruit_Type.None) return;
        Activate(item.powerFruit, item.powerDuration);
    }

    public void Activate(Power_Fruit_Type type, float duration)
    {
        Active = type;
        activeView = type;
        activeUntil = duration > 0f ? Time.time + duration : 0f;
        if (Changed != null) Changed(type);
    }

    public void Clear()
    {
        Active = Power_Fruit_Type.None;
        activeView = Power_Fruit_Type.None;
        activeUntil = 0f;
        if (Changed != null) Changed(Power_Fruit_Type.None);
    }

    // =====================================================
    // ARAH "DARI BELAKANG" (dipakai Shadow Berry)
    // =====================================================
    /// <summary>
    /// Arah dari musuh menuju belakang pemilik (menjauhi musuh). Kalau pemilik menempel di musuh
    /// (monyet di kepala zombie), arahnya menuju Player.
    /// </summary>
    public Vector2 BehindDirection(Vector2 enemyPos)
    {
        Vector2 away = (Vector2)transform.position - enemyPos;
        if (away.sqrMagnitude < 0.04f)
        {
            var mm = GetComponent<Monkey_Movement>();
            if (mm != null && mm.target != null) away = (Vector2)mm.target.position - enemyPos;
        }
        return away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.down;
    }

    // Titik tengah badan yang terlihat (sudah ikut terangkat saat melompat)
    Vector2 BodyCenter()
    {
        if (jumpVisual == null) jumpVisual = GetComponent<Jump_Visual>();
        if (jumpVisual != null && jumpVisual.VisualRenderer != null && jumpVisual.VisualRenderer.sprite != null)
            return jumpVisual.VisualRenderer.bounds.center;
        return bodySr != null ? (Vector2)bodySr.bounds.center : (Vector2)transform.position;
    }

    // =====================================================
    // EFEK SAAT SERANGAN KENA
    // =====================================================
    void OnPlayerHit(Zombie_Health enemy, int damage)
    {
        OnTargetHit(enemy);
    }

    void OnTargetHit(Zombie_Health enemy)
    {
        if (enemy == null) return;

        switch (Active)
        {
            case Power_Fruit_Type.ElectricBanana:
                if (UnityEngine.Random.value * 100f < electric.chancePercent) StartCoroutine(ZapRoutine(enemy));
                break;
            case Power_Fruit_Type.FireApple:
                DoFire(enemy);
                break;
            case Power_Fruit_Type.ShadowBerry:
                Shadow_Afterimage.Spawn(this, enemy);
                break;
        }
    }

    // ---------- Electric Banana ----------
    IEnumerator ZapRoutine(Zombie_Health first)
    {
        var struck = new HashSet<Zombie_Health>();
        int layerId = Power_Fruit_Fx.LayerOf(bodySr);

        Vector2 lastPos = Power_Fruit_Fx.CenterOf(first);
        if (electric.zapHitTarget && !first.IsDead)
        {
            Vector2 src = BodyCenter();
            Power_Fruit_Fx.Lightning(src, lastPos, electric.glowColor, layerId);
            first.TakeDamage(electric.damage, src);
        }
        struck.Add(first);

        Zombie_Health from = first;
        for (int i = 0; i < electric.chains; i++)
        {
            if (electric.chainDelay > 0f) yield return new WaitForSeconds(electric.chainDelay);

            if (from != null) lastPos = Power_Fruit_Fx.CenterOf(from);   // kalau sudah hilang, pakai titik terakhir
            Zombie_Health next = FindNearestZombie(lastPos, electric.chainRange, struck);
            if (next == null) yield break;

            Vector2 nextPos = Power_Fruit_Fx.CenterOf(next);
            Power_Fruit_Fx.Lightning(lastPos, nextPos, electric.glowColor, layerId);
            next.TakeDamage(electric.damage, lastPos);

            struck.Add(next);
            from = next;
        }
    }

    Zombie_Health FindNearestZombie(Vector2 origin, float range, HashSet<Zombie_Health> exclude)
    {
        var cols = Physics2D.OverlapCircleAll(origin, range, EnemyMask);
        Zombie_Health best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < cols.Length; i++)
        {
            Zombie_Health z = cols[i].GetComponentInParent<Zombie_Health>();
            if (z == null || z.IsDead || exclude.Contains(z)) continue;

            float d = (Power_Fruit_Fx.CenterOf(z) - origin).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = z; }
        }
        return best;
    }

    // ---------- Fire Apple ----------
    void DoFire(Zombie_Health enemy)
    {
        if (!enemy.IsDead)
            Burn_Status.Apply(enemy, fire.burnDamage, fire.burnTick, fire.burnDuration, fire.fireColor);

        if (fire.leaveFirePatch)
            Fire_Patch.Spawn(enemy.transform.position, fire, EnemyMask, Power_Fruit_Fx.LayerOf(bodySr));
    }
}
