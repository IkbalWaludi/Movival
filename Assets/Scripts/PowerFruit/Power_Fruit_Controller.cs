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
///  - Electric Banana : peluang zap, lalu petir loncat (chain) ke musuh di sekitar. SFX + prefab impact tiap sambaran.
///  - Fire Apple      : prefab impact + SFX saat basic attack kena, musuh terbakar, meninggalkan api di tanah (Fire_Patch).
///  - Shadow Berry    : bayangan (Shadow_Afterimage) muncul dari belakang dan memukul area. SFX saat muncul,
///                      SFX + prefab impact saat memukul.
/// Power Fruit didapat dari crate (Item_Data tipe PowerFruit). Player memakainya lewat Backpack > Consume
/// (Player_Inventory.ConsumeAt), monyet lewat Backpack > Feed Monkey (Player_Inventory.FeedMonkeyAt).
/// Memakai buah lain menggantikan yang sedang aktif. Angka Player dan Monkey diatur terpisah di Inspector
/// masing-masing komponen.
/// </summary>
[DisallowMultipleComponent]
public class Power_Fruit_Controller : MonoBehaviour
{
    /// <summary>Satu slot SFX: boleh banyak klip (dipilih acak, tidak sama dua kali berturut-turut).</summary>
    [Serializable]
    public class FruitSfx
    {
        [Tooltip("Klip SFX. Kalau diisi lebih dari satu, dipilih acak. Kosong = tidak ada suara.")]
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Variasi pitch acak (+/-) supaya suara tidak monoton.")]
        [Range(0f, 0.5f)] public float pitchRandom = 0.06f;

        int last = -1;

        public void Play(Vector2 pos)
        {
            if (clips == null || clips.Length == 0) return;

            int i = 0;
            if (clips.Length > 1)
            {
                i = UnityEngine.Random.Range(0, clips.Length);
                if (i == last) i = (i + 1) % clips.Length;
                last = i;
            }

            AudioClip clip = clips[i];
            if (clip == null) return;

            float pitch = 1f + UnityEngine.Random.Range(-pitchRandom, pitchRandom);
            if (Audio_Manager.Instance != null)
                Audio_Manager.Instance.PlaySFX(clip, volume, pitch);
            else
                AudioSource.PlayClipAtPoint(clip, new Vector3(pos.x, pos.y, -10f), volume);
        }
    }

    /// <summary>Prefab impact yang muncul di badan musuh saat efek kena. Kosong = tidak ada.</summary>
    [Serializable]
    public class ImpactFx
    {
        [Tooltip("Prefab impact (SpriteRenderer / Animator / Particle System). Kosong = tidak ada impact.")]
        public GameObject prefab;
        [Tooltip("Pengali ukuran prefab.")]
        [Min(0.1f)] public float scale = 1f;
        [Tooltip("Impact dihapus setelah sekian detik. Samakan dengan durasi animasi / particle prefab.")]
        [Min(0.1f)] public float lifetime = 1f;
        [Tooltip("Geser posisi dari titik tengah badan musuh (unit).")]
        public Vector2 offset = Vector2.zero;
    }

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

        [Header("Impact (opsional)")]
        [Tooltip("Impact yang muncul di tiap musuh yang tersambar petir.")]
        public ImpactFx impact = new ImpactFx();

        [Header("SFX")]
        [Tooltip("Suara petir, diputar bersamaan dengan VFX petir muncul.")]
        public FruitSfx sfx = new FruitSfx();
        [Tooltip("Aktif = SFX diputar tiap sambaran (tiap loncatan). Mati = hanya sambaran pertama.")]
        public bool sfxOnEachChain = true;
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

        [Header("Visual Api Tanah (opsional)")]
        [Tooltip("Prefab api di tanah. Kosong = pakai visual generate.")]
        public GameObject patchPrefab;
        [Tooltip("Radius visual prefab pada skala 1 (unit dunia). Dipakai untuk menyesuaikan ukuran dengan Patch Radius.")]
        [Min(0.05f)] public float patchPrefabRadius = 1f;

        [Header("Impact Saat Basic Attack (opsional)")]
        [Tooltip("Prefab impact yang muncul di musuh tiap basic attack kena. Kosong = tidak ada.")]
        public GameObject impactPrefab;
        [Tooltip("Pengali ukuran prefab impact.")]
        [Min(0.1f)] public float impactScale = 1f;
        [Tooltip("Impact dihapus setelah sekian detik. Samakan dengan durasi animasi / particle prefab.")]
        [Min(0.1f)] public float impactLifetime = 1f;
        [Tooltip("Geser posisi impact dari titik tengah badan musuh (unit).")]
        public Vector2 impactOffset = Vector2.zero;

        [Header("SFX")]
        [Tooltip("Suara api, diputar bersamaan dengan impact saat basic attack kena.")]
        public FruitSfx sfx = new FruitSfx();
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

        [Header("Impact (opsional)")]
        [Tooltip("Impact yang muncul di musuh saat bayangan memukul (waktunya sama dengan Strike SFX).")]
        public ImpactFx impact = new ImpactFx();

        [Header("SFX")]
        [Tooltip("Suara saat bayangan muncul.")]
        public FruitSfx appearSfx = new FruitSfx();
        [Tooltip("Suara saat bayangan memukul. Diputar setelah Appear Time + Windup + Lunge Time.")]
        public FruitSfx strikeSfx = new FruitSfx();
        [Tooltip("Penyesuaian waktu SFX dan impact pukulan (detik). Positif = lebih lambat, negatif = lebih cepat.")]
        public float strikeSfxOffset = 0f;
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
    // IMPACT PREFAB (dipakai Electric, Fire, Shadow)
    // =====================================================
    void SpawnImpact(ImpactFx fx, Vector2 center)
    {
        if (fx == null) return;
        SpawnImpact(fx.prefab, fx.scale, fx.lifetime, center + fx.offset);
    }

    void SpawnImpact(GameObject prefab, float scale, float lifetime, Vector2 pos)
    {
        if (prefab == null) return;

        var go = Instantiate(prefab, new Vector3(pos.x, pos.y, 0f), Quaternion.identity);
        go.transform.localScale = prefab.transform.localScale * scale;

        // Tampil di atas semua unit. Order di prefab dipakai sebagai offset antar-bagian.
        int layerId = Power_Fruit_Fx.LayerOf(bodySr);
        var sprites = go.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < sprites.Length; i++)
        {
            sprites[i].sortingLayerID = layerId;
            sprites[i].sortingOrder = Power_Fruit_Fx.TopOrder + sprites[i].sortingOrder;
        }
        var particles = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].sortingLayerID = layerId;
            particles[i].sortingOrder = Power_Fruit_Fx.TopOrder + particles[i].sortingOrder;
        }

        Destroy(go, lifetime);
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
                DoShadow(enemy);
                break;
        }
    }

    // ---------- Electric Banana ----------
    IEnumerator ZapRoutine(Zombie_Health first)
    {
        var struck = new HashSet<Zombie_Health>();
        int layerId = Power_Fruit_Fx.LayerOf(bodySr);
        bool sfxPlayed = false;

        Vector2 lastPos = Power_Fruit_Fx.CenterOf(first);
        if (electric.zapHitTarget && !first.IsDead)
        {
            Vector2 src = BodyCenter();
            Power_Fruit_Fx.Lightning(src, lastPos, electric.glowColor, layerId);
            SpawnImpact(electric.impact, lastPos);
            electric.sfx.Play(lastPos);
            sfxPlayed = true;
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
            SpawnImpact(electric.impact, nextPos);
            if (!sfxPlayed || electric.sfxOnEachChain)
            {
                electric.sfx.Play(nextPos);
                sfxPlayed = true;
            }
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
        // Impact + SFX tiap basic attack kena (walau serangan ini yang membunuh)
        Vector2 center = Power_Fruit_Fx.CenterOf(enemy);
        SpawnImpact(fire.impactPrefab, fire.impactScale, fire.impactLifetime, center + fire.impactOffset);
        fire.sfx.Play(center);

        if (!enemy.IsDead)
            Burn_Status.Apply(enemy, fire.burnDamage, fire.burnTick, fire.burnDuration, fire.fireColor);

        if (fire.leaveFirePatch)
            Fire_Patch.Spawn(enemy.transform.position, fire, EnemyMask, Power_Fruit_Fx.LayerOf(bodySr));
    }

    // ---------- Shadow Berry ----------
    void DoShadow(Zombie_Health enemy)
    {
        Shadow_Afterimage.Spawn(this, enemy);

        Vector2 pos = Power_Fruit_Fx.CenterOf(enemy);
        shadow.appearSfx.Play(pos);
        StartCoroutine(ShadowStrikeRoutine(enemy, pos));
    }

    IEnumerator ShadowStrikeRoutine(Zombie_Health enemy, Vector2 fallbackPos)
    {
        // Alur Shadow_Afterimage: muncul -> windup -> melesat -> pukul
        float delay = shadow.appearTime + shadow.windup + shadow.lungeTime + shadow.strikeSfxOffset;
        if (delay > 0f) yield return new WaitForSeconds(delay);

        Vector2 pos = enemy != null ? Power_Fruit_Fx.CenterOf(enemy) : fallbackPos;
        shadow.strikeSfx.Play(pos);
        SpawnImpact(shadow.impact, pos);
    }
}