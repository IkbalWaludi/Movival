using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// AI + animasi zombie: diam -> mengejar player -> menyerang saat dekat.
/// Animasi idle / walk / attack / hit / stun / death, masing-masing 8 arah, diatur di Inspector
/// seperti Player_Movement (satu slot per arah: drag PNG sheet, frames terisi otomatis).
///
/// Prioritas animasi: Dead > Stun > Hit > Attack > Walk / Idle.
/// - Hit   : diputar sekali saat kena damage (zombie berhenti sebentar), lalu kembali ke AI.
///           Tidak memutus serangan yang sedang berjalan kecuali "Hit Interrupts Attack" aktif.
/// - Stun  : diputar selama Zombie_Health.IsStunned (loop, atau tahan di frame terakhir).
/// - Death : diputar sekali lalu tahan di frame terakhir. Zombie_Health menunggu animasi selesai
///           (DeathAnimDone) sebelum memudar dan dihapus.
/// Slot yang kosong aman: hit kosong = dilewati, stun kosong = pakai idle, death kosong = langsung memudar.
///
/// Pukulan yang benar-benar melukai player (HP berkurang, bukan saat kebal): SFX diputar
/// dan player terpental (Player_Health.Knockback).
///
/// Pasang cepat: isi daftar "Sheets Untuk Auto Assign" dengan semua PNG
/// (idle_*, walk_*, attack_*, hit_*, stun_*, death_*), lalu klik kanan komponen > "Auto Assign dari Daftar Sheet".
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
[RequireComponent(typeof(Zombie_Health))]
public class Zombie_Controller : MonoBehaviour
{
    // Urutan searah jarum jam, mulai dari menghadap kamera (sama seperti Player_Movement)
    public enum Dir { Front, FrontRight, Right, BackRight, Back, BackLeft, Left, FrontLeft }
    public enum State { Idle, Walk, Attack, Dead, Hit, Stun }

    [System.Serializable]
    public class SpriteAnim
    {
        [Tooltip("Drag PNG induk yang sudah di-slice (Sprite Mode = Multiple). Frames terisi otomatis.")]
        public Texture2D sheet;

        [Tooltip("Terisi otomatis dari Sheet, urut berdasarkan angka di akhir nama (_0, _1, ...).")]
        public Sprite[] frames;

        public bool HasFrames => frames != null && frames.Length > 0;

#if UNITY_EDITOR
        public void Load(bool force = false)
        {
            if (sheet == null) return;

            string path = UnityEditor.AssetDatabase.GetAssetPath(sheet);

            // Lewati kalau frames sudah berasal dari sheet ini
            if (!force && HasFrames &&
                frames.All(s => s != null && UnityEditor.AssetDatabase.GetAssetPath(s) == path))
                return;

            Sprite[] loaded = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<Sprite>()
                .OrderBy(s =>
                {
                    int i = s.name.LastIndexOf('_');
                    return (i >= 0 && int.TryParse(s.name.Substring(i + 1), out int n)) ? n : 0;
                })
                .ToArray();

            if (loaded.Length == 0)
            {
                Debug.LogWarning($"[Zombie_Controller] Tidak ada sprite di {sheet.name}. " +
                                 "Pastikan Sprite Mode = Multiple lalu Slice + Apply.");
                return;
            }

            frames = loaded;
        }
#endif
    }

    [System.Serializable]
    public class DirectionSet
    {
        public SpriteAnim front = new SpriteAnim();
        public SpriteAnim frontRight = new SpriteAnim();
        public SpriteAnim right = new SpriteAnim();
        public SpriteAnim backRight = new SpriteAnim();
        public SpriteAnim back = new SpriteAnim();
        public SpriteAnim backLeft = new SpriteAnim();
        public SpriteAnim left = new SpriteAnim();
        public SpriteAnim frontLeft = new SpriteAnim();

        public SpriteAnim Get(Dir d)
        {
            switch (d)
            {
                case Dir.Front:      return front;
                case Dir.FrontRight: return frontRight;
                case Dir.Right:      return right;
                case Dir.BackRight:  return backRight;
                case Dir.Back:       return back;
                case Dir.BackLeft:   return backLeft;
                case Dir.Left:       return left;
                default:             return frontLeft;
            }
        }

        public SpriteAnim[] All()
        {
            return new[] { front, frontRight, right, backRight, back, backLeft, left, frontLeft };
        }
    }

    [Header("Target")]
    [Tooltip("Kosong = dicari lewat Tag.")]
    public Transform target;
    public string targetTag = "Player";

    [Header("Gerak")]
    [Min(0f)] public float moveSpeed = 1.5f;
    [Range(0f, 0.5f)] [Tooltip("Tiap zombie sedikit beda kecepatan supaya tidak serempak.")]
    public float speedVariation = 0.2f;
    [Tooltip("Selalu mengejar, berapa pun jaraknya. Matikan untuk memakai Detect Range.")]
    public bool alwaysChase = true;
    public float detectRange = 12f;
    [Tooltip("Jarak antar zombie supaya tidak bertumpuk.")]
    public float separationRadius = 0.7f;
    [Range(0f, 1f)] public float separationStrength = 0.8f;

    [Header("Serang")]
    [Tooltip("Berhenti dan menyerang di jarak ini.")]
    public float attackRange = 0.9f;
    [Tooltip("Toleransi jarak saat pukulan mengenai.")]
    public float hitRangeBonus = 0.3f;
    public int attackDamage = 10;
    public float attackCooldown = 1.2f;
    [Range(0f, 1f)] [Tooltip("Di bagian animasi serangan mana pukulan mengenai (0 = awal, 1 = akhir).")]
    public float attackHitPoint = 0.5f;
    [Tooltip("Kecepatan dorong awal player saat kena pukulan (unit/detik). Jarak total kira-kira " +
             "speed x Player_Health.Knockback Duration / 2. 0 = tanpa knockback.")]
    public float knockbackSpeed = 6f;

    [Header("SFX Serang")]
    [Tooltip("Suara saat pukulan zombie berhasil mengenai player. Diisi beberapa klip = dipilih acak " +
             "(tidak sama dua kali berturut-turut). Kosong = tanpa suara.")]
    public AudioClip[] hitPlayerSfx;
    [Range(0f, 1f)] public float hitPlayerSfxVolume = 1f;
    [Range(0f, 0.5f)] [Tooltip("Variasi pitch acak (+/-) supaya suara tidak monoton.")]
    public float hitPlayerSfxPitchRandom = 0.08f;

    [Header("Idle (8 arah)")]
    public DirectionSet idle;
    [Min(0.01f)] public float idleFrameDelay = 0.15f;

    [Header("Walk (8 arah)")]
    public DirectionSet walk;
    [Min(0.01f)] public float walkFrameDelay = 0.1f;

    [Header("Attack (8 arah)")]
    public DirectionSet attack;
    [Min(0.01f)] public float attackFrameDelay = 0.08f;

    [Header("Hit (8 arah) - diputar sekali saat kena damage")]
    public DirectionSet hit;
    [Min(0.01f)] public float hitFrameDelay = 0.06f;
    [Tooltip("Kalau aktif, kena hit saat menyerang membatalkan serangan. Matikan supaya zombie tetap bisa menyerang " +
             "walau terus dipukul.")]
    public bool hitInterruptsAttack = false;

    [Header("Stun (8 arah) - selama Zombie_Health.IsStunned")]
    public DirectionSet stun;
    [Min(0.01f)] public float stunFrameDelay = 0.12f;
    [Tooltip("Aktif = animasi stun diulang selama stun. Mati = diputar sekali lalu tahan di frame terakhir.")]
    public bool stunLoop = true;

    [Header("Death (8 arah) - diputar sekali, tahan di frame terakhir")]
    public DirectionSet death;
    [Min(0.01f)] public float deathFrameDelay = 0.1f;

    [Header("Transisi Arah")]
    [Tooltip("Saat ganti arah, lanjutkan di frame ke-n yang sama (tidak mulai dari frame 0). " +
             "Cocok kalau semua arah punya jumlah frame sama.")]
    public bool keepFrameOnDirectionChange = true;

    [Header("Mirror")]
    [Tooltip("Kalau slot Left / Back Left / Front Left kosong, pakai versi Right yang dibalik.")]
    public bool mirrorRightForLeft = true;

#if UNITY_EDITOR
    [Header("Pasang Cepat (khusus Editor)")]
    [Tooltip("Drag SEMUA PNG sekaligus (idle_*, walk_*, attack_*, hit_*, stun_*, death_*). " +
             "Lalu klik kanan komponen > Auto Assign dari Daftar Sheet.")]
    [SerializeField] private Texture2D[] sheetsUntukAutoAssign;
#endif

    // ===== Info dari luar =====
    public State CurrentState => state;
    public Dir CurrentFacing => dir;

    /// <summary>Ada animasi death untuk arah hadap sekarang?</summary>
    public bool HasDeathAnim
    {
        get { bool f; return Has(Resolve(death, dir, out f)); }
    }

    /// <summary>True kalau animasi death sudah selesai (atau tidak ada animasi death). Dipakai Zombie_Health.</summary>
    public bool DeathAnimDone => deathDone;

    public event System.Action<Zombie_Controller> Gone;     // dipanggil saat zombie mati / dihapus

    static readonly List<Zombie_Controller> all = new List<Zombie_Controller>();
    // sudut (kelipatan 45 derajat, 0 = kanan, berlawanan jarum jam) -> Dir
    static readonly int[] StepToDir = { 2, 3, 4, 5, 6, 7, 0, 1 };

    private SpriteRenderer sr;
    private Zombie_Health health;

    private State state = State.Idle;
    private Dir dir = Dir.Front;
    private float cooldown;
    private float speed;
    private float findTimer;
    private bool hitDone;
    private bool goneRaised;
    private bool deathDone;
    private int lastSfxIndex = -1;

    private Transform cachedTarget;
    private IDamageable targetDamage;
    private Player_Health targetHealth;

    // animasi
    private SpriteAnim currentAnim;
    private State animState = State.Idle;
    private bool forceRestart;
    private int frameIndex;
    private float timer;
    private float fallbackAttackTime;

    // =========================================================
    private void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        health = GetComponent<Zombie_Health>();
        speed = moveSpeed * Random.Range(1f - speedVariation, 1f + speedVariation);
        timer = Random.value * idleFrameDelay;       // supaya zombie tidak berayun serempak
        health.Died += OnDied;
        health.Damaged += OnDamaged;
    }

    private void OnEnable() { all.Add(this); }
    private void OnDisable() { all.Remove(this); }

    private void OnDestroy()
    {
        if (health != null)
        {
            health.Died -= OnDied;
            health.Damaged -= OnDamaged;
        }
        RaiseGone();
    }

    private void OnDied()
    {
        state = State.Dead;
        forceRestart = true;                     // animasi death mulai dari frame 0
        deathDone = false;
        RaiseGone();                             // zombie dianggap hilang dari gameplay begitu mati
    }

    // Kena damage (belum mati): putar animasi hit
    private void OnDamaged(Vector2 from)
    {
        if (health == null || health.CurrentHealth <= 0) return;   // damage mematikan -> biar Died yang urus
        if (state == State.Dead || state == State.Stun) return;
        if (state == State.Attack && !hitInterruptsAttack) return;

        bool flip;
        if (!Has(Resolve(hit, dir, out flip))) return;             // tidak ada animasi hit: abaikan

        state = State.Hit;
        forceRestart = true;                                       // hit beruntun mengulang dari frame 0
    }

    private void RaiseGone()
    {
        if (goneRaised) return;
        goneRaised = true;
        Gone?.Invoke(this);
    }

    // =========================================================
    private void Update()
    {
        // Mati: hanya jalankan animasi death
        if (state == State.Dead)
        {
            UpdateAnimation();
            return;
        }

        // Stun: berhenti total, serangan yang sedang berjalan dibatalkan
        if (health.IsStunned)
        {
            if (state != State.Stun)
            {
                state = State.Stun;
                forceRestart = true;
            }
            UpdateAnimation();
            return;
        }
        else if (state == State.Stun)
        {
            state = State.Idle;
        }

        if (target == null)
        {
            findTimer -= Time.deltaTime;
            if (findTimer <= 0f)
            {
                findTimer = 0.5f;
                if (!string.IsNullOrEmpty(targetTag))
                {
                    GameObject go = GameObject.FindGameObjectWithTag(targetTag);
                    if (go != null) target = go.transform;
                }
            }
        }
        RefreshDamageable();

        cooldown -= Time.deltaTime;
        UpdateAI();
        UpdateAnimation();
    }

    private void RefreshDamageable()
    {
        if (target == cachedTarget) return;
        cachedTarget = target;
        targetDamage = target != null ? target.GetComponentInParent<IDamageable>() : null;
        targetHealth = target != null ? target.GetComponentInParent<Player_Health>() : null;
        if (target != null && targetDamage == null)
            Debug.LogWarning("[Zombie_Controller] Target tidak punya Player_Health (IDamageable), zombie tidak bisa melukai.", this);
    }

    private void UpdateAI()
    {
        // animasi serangan / hit yang mengatur selesainya
        if (state == State.Attack || state == State.Hit) return;

        if (target == null) { SetState(State.Idle); return; }
        if (targetDamage != null && targetDamage.IsDead) { SetState(State.Idle); return; }

        Vector2 pos = transform.position;
        Vector2 to = (Vector2)target.position - pos;
        float dist = to.magnitude;

        if (!alwaysChase && dist > detectRange) { SetState(State.Idle); return; }

        if (dist <= attackRange)
        {
            SetDir(to);
            if (cooldown <= 0f) StartAttack();
            else SetState(State.Idle);
            return;
        }

        Vector2 move = (to / dist) * speed + Separation(pos);
        transform.position += (Vector3)(move * Time.deltaTime);
        SetDir(to);
        SetState(State.Walk);
    }

    private Vector2 Separation(Vector2 pos)
    {
        Vector2 push = Vector2.zero;
        for (int i = 0; i < all.Count; i++)
        {
            Zombie_Controller z = all[i];
            if (z == this || z.state == State.Dead) continue;
            Vector2 d = pos - (Vector2)z.transform.position;
            float m = d.magnitude;
            if (m < 0.0001f) push += Random.insideUnitCircle;
            else if (m < separationRadius) push += d / m * (1f - m / separationRadius);
        }
        return push * speed * separationStrength;
    }

    // =========================================================
    private void SetState(State s)
    {
        state = s;
    }

    private void StartAttack()
    {
        state = State.Attack;
        hitDone = false;
        forceRestart = true;                     // animasi serangan selalu mulai dari frame 0
        fallbackAttackTime = 0f;
        cooldown = attackCooldown;
    }

    private void EndAttack()
    {
        state = State.Idle;
    }

    private void DealDamage()
    {
        if (target == null || targetDamage == null || targetDamage.IsDead) return;
        float dist = Vector2.Distance(transform.position, target.position);
        if (dist > attackRange + hitRangeBonus) return;

        int before = targetHealth != null ? targetHealth.CurrentHealth : 0;
        targetDamage.TakeDamage(attackDamage, transform.position);

        if (targetHealth != null)
        {
            // HP tidak berkurang = player sedang kebal: tanpa knockback dan tanpa SFX
            if (targetHealth.CurrentHealth >= before) return;
            if (knockbackSpeed > 0f) targetHealth.Knockback(transform.position, knockbackSpeed);
        }

        PlayHitPlayerSfx();
    }

    /// <summary>Putar SFX pukulan zombie ke player (klip acak, tidak sama dua kali berturut-turut).</summary>
    private void PlayHitPlayerSfx()
    {
        if (hitPlayerSfx == null || hitPlayerSfx.Length == 0) return;

        int index = 0;
        if (hitPlayerSfx.Length > 1)
        {
            // pilih acak, hindari klip yang sama dengan sebelumnya
            do { index = Random.Range(0, hitPlayerSfx.Length); }
            while (index == lastSfxIndex);
        }
        lastSfxIndex = index;

        AudioClip clip = hitPlayerSfx[index];
        if (clip == null) return;

        float pitch = 1f + Random.Range(-hitPlayerSfxPitchRandom, hitPlayerSfxPitchRandom);

        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(clip, hitPlayerSfxVolume, pitch);
        else
            AudioSource.PlayClipAtPoint(clip, transform.position, hitPlayerSfxVolume);   // cadangan
    }

    private void SetDir(Vector2 v)
    {
        if (v.sqrMagnitude < 0.0001f) return;
        float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        int step = Mathf.RoundToInt(angle / 45f);
        step = ((step % 8) + 8) % 8;
        dir = (Dir)StepToDir[step];
    }

    // ===== Pemilihan animasi =====

    private static bool IsLeftSide(Dir d)
    {
        return d == Dir.Left || d == Dir.BackLeft || d == Dir.FrontLeft;
    }

    private static Dir MirrorOf(Dir d)
    {
        switch (d)
        {
            case Dir.Left:      return Dir.Right;
            case Dir.BackLeft:  return Dir.BackRight;
            case Dir.FrontLeft: return Dir.FrontRight;
            default:            return d;
        }
    }

    private static bool Has(SpriteAnim a)
    {
        return a != null && a.HasFrames;
    }

    /// <summary>
    /// Cari animasi untuk arah d dalam satu set, dengan urutan fallback:
    /// 1) slot arah itu sendiri, 2) versi Right yang dibalik (untuk sisi kiri),
    /// 3) untuk diagonal: arah Front/Back, lalu arah Right/Left terdekat.
    /// </summary>
    private SpriteAnim Resolve(DirectionSet set, Dir d, out bool flip)
    {
        flip = false;
        if (set == null) return null;

        SpriteAnim a = set.Get(d);
        if (Has(a)) return a;

        if (mirrorRightForLeft && IsLeftSide(d))
        {
            a = set.Get(MirrorOf(d));
            if (Has(a))
            {
                flip = true;
                return a;
            }
        }

        Dir vertical = Dir.Front, horizontal = Dir.Right;
        bool diagonal = true;

        switch (d)
        {
            case Dir.FrontRight: vertical = Dir.Front; horizontal = Dir.Right; break;
            case Dir.FrontLeft:  vertical = Dir.Front; horizontal = Dir.Left;  break;
            case Dir.BackRight:  vertical = Dir.Back;  horizontal = Dir.Right; break;
            case Dir.BackLeft:   vertical = Dir.Back;  horizontal = Dir.Left;  break;
            default: diagonal = false; break;
        }

        if (diagonal)
        {
            a = Resolve(set, vertical, out flip);
            if (Has(a)) return a;

            a = Resolve(set, horizontal, out flip);
            if (Has(a)) return a;
        }

        flip = false;
        return null;
    }

    private SpriteAnim GetAnim(out bool flip)
    {
        flip = false;
        SpriteAnim a = null;

        // Animasi satu kali (tanpa fallback ke idle, supaya tidak berputar selamanya)
        if (state == State.Attack)
        {
            a = Resolve(attack, dir, out flip);
            return Has(a) ? a : null;
        }
        if (state == State.Hit)
        {
            a = Resolve(hit, dir, out flip);
            return Has(a) ? a : null;
        }
        if (state == State.Dead)
        {
            a = Resolve(death, dir, out flip);
            return Has(a) ? a : null;
        }

        // Stun kosong -> pakai idle
        if (state == State.Stun) a = Resolve(stun, dir, out flip);
        if (state == State.Walk) a = Resolve(walk, dir, out flip);       // walk kosong -> pakai idle
        if (!Has(a)) a = Resolve(idle, dir, out flip);

        return Has(a) ? a : null;
    }

    private float CurrentDelay()
    {
        switch (state)
        {
            case State.Attack: return attackFrameDelay;
            case State.Hit:    return hitFrameDelay;
            case State.Stun:   return stunFrameDelay;
            case State.Dead:   return deathFrameDelay;
            case State.Walk:   return walkFrameDelay;
            default:           return idleFrameDelay;
        }
    }

    // ===== Animasi =====

    private void UpdateAnimation()
    {
        // Death sudah selesai: sprite tertahan di frame terakhir
        if (state == State.Dead && deathDone) return;

        SpriteAnim anim = GetAnim(out bool flip);

        if (anim == null)
        {
            // Tidak ada animasi untuk state ini
            if (state == State.Attack)
            {
                // belum ada animasi serangan: serangan tetap jalan lewat timer
                fallbackAttackTime += Time.deltaTime;
                if (!hitDone && fallbackAttackTime >= 0.25f) { hitDone = true; DealDamage(); }
                if (fallbackAttackTime >= 0.5f) EndAttack();
            }
            else if (state == State.Dead) deathDone = true;      // tanpa animasi death: langsung selesai
            else if (state == State.Hit) state = State.Idle;     // tanpa animasi hit: jangan tersangkut
            return;
        }

        if (anim != currentAnim || state != animState || forceRestart)
        {
            // Ganti status (idle <-> walk <-> attack, dst.) atau animasi pertama kali: mulai dari frame 0.
            // Ganti arah saja: lanjutkan di frame ke-n yang sama (dan timer yang sama).
            bool stateChanged = currentAnim == null || state != animState || forceRestart;

            currentAnim = anim;
            animState = state;
            forceRestart = false;

            if (stateChanged || !keepFrameOnDirectionChange)
            {
                frameIndex = 0;
                timer = 0f;
            }
            else
            {
                frameIndex %= currentAnim.frames.Length;
            }

            ShowFrame();
            CheckHit();
        }

        sr.flipX = flip;

        float delay = CurrentDelay();
        timer += Time.deltaTime;

        bool oneShot = state == State.Attack || state == State.Hit || state == State.Dead;
        bool holdEnd = state == State.Stun && !stunLoop;
        int last = currentAnim.frames.Length - 1;

        while (timer >= delay)
        {
            timer -= delay;

            if (oneShot)
            {
                // diputar sekali
                if (frameIndex >= last)
                {
                    OnOneShotEnd();
                    return;
                }
                frameIndex++;
                ShowFrame();
                CheckHit();
            }
            else if (holdEnd)
            {
                if (frameIndex < last)
                {
                    frameIndex++;
                    ShowFrame();
                }
            }
            else
            {
                frameIndex = (frameIndex + 1) % currentAnim.frames.Length;
                ShowFrame();
            }
        }
    }

    private void OnOneShotEnd()
    {
        switch (state)
        {
            case State.Attack: EndAttack(); break;
            case State.Hit:    state = State.Idle; break;
            case State.Dead:   deathDone = true; break;
        }
    }

    private void CheckHit()
    {
        if (state != State.Attack || hitDone || currentAnim == null) return;
        int hitFrame = Mathf.Clamp(Mathf.RoundToInt(attackHitPoint * (currentAnim.frames.Length - 1)),
                                   0, currentAnim.frames.Length - 1);
        if (frameIndex >= hitFrame)
        {
            hitDone = true;
            DealDamage();
        }
    }

    private void ShowFrame()
    {
        if (currentAnim == null || !currentAnim.HasFrames) return;

        frameIndex = Mathf.Clamp(frameIndex, 0, currentAnim.frames.Length - 1);
        sr.sprite = currentAnim.frames[frameIndex];
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }

    // ===== Editor: isi frames otomatis =====

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (moveSpeed < 0f) moveSpeed = 0f;
        if (idleFrameDelay < 0.01f) idleFrameDelay = 0.01f;
        if (walkFrameDelay < 0.01f) walkFrameDelay = 0.01f;
        if (attackFrameDelay < 0.01f) attackFrameDelay = 0.01f;
        if (hitFrameDelay < 0.01f) hitFrameDelay = 0.01f;
        if (stunFrameDelay < 0.01f) stunFrameDelay = 0.01f;
        if (deathFrameDelay < 0.01f) deathFrameDelay = 0.01f;

        foreach (SpriteAnim a in AllAnims()) a?.Load();
    }

    private SpriteAnim[] AllAnims()
    {
        var list = new List<SpriteAnim>();
        if (idle != null) list.AddRange(idle.All());
        if (walk != null) list.AddRange(walk.All());
        if (attack != null) list.AddRange(attack.All());
        if (hit != null) list.AddRange(hit.All());
        if (stun != null) list.AddRange(stun.All());
        if (death != null) list.AddRange(death.All());
        return list.ToArray();
    }

    [ContextMenu("Muat Ulang Semua Frames")]
    private void ReloadAllFrames()
    {
        foreach (SpriteAnim a in AllAnims()) a?.Load(true);
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[Zombie_Controller] Semua frames dimuat ulang dari sprite sheet.", this);
    }

    /// <summary>
    /// Pasangkan sheet ke slot berdasarkan nama file, contoh:
    /// idle_front_px.png, walk_back_left_px.png, attack_right_px.png,
    /// hit_front_px.png, stun_left_px.png, death_back_right_px.png
    /// (huruf besar/kecil tidak masalah; awalan "zombie_" dan akhiran "_px" boleh ada).
    /// </summary>
    [ContextMenu("Auto Assign dari Daftar Sheet")]
    private void AutoAssignFromList()
    {
        if (sheetsUntukAutoAssign == null || sheetsUntukAutoAssign.Length == 0)
        {
            Debug.LogWarning("[Zombie_Controller] Daftar 'Sheets Untuk Auto Assign' masih kosong.", this);
            return;
        }

        if (idle == null) idle = new DirectionSet();
        if (walk == null) walk = new DirectionSet();
        if (attack == null) attack = new DirectionSet();
        if (hit == null) hit = new DirectionSet();
        if (stun == null) stun = new DirectionSet();
        if (death == null) death = new DirectionSet();

        int assigned = 0;

        foreach (Texture2D tex in sheetsUntukAutoAssign)
        {
            if (tex == null) continue;

            string n = tex.name.ToLowerInvariant();
            if (n.EndsWith("_px")) n = n.Substring(0, n.Length - 3);
            if (n.StartsWith("zombie_")) n = n.Substring(7);

            DirectionSet set;
            string rest;

            if (n.StartsWith("idle_"))        { set = idle;   rest = n.Substring(5); }
            else if (n.StartsWith("walk_"))   { set = walk;   rest = n.Substring(5); }
            else if (n.StartsWith("run_"))    { set = walk;   rest = n.Substring(4); }
            else if (n.StartsWith("attack_")) { set = attack; rest = n.Substring(7); }
            else if (n.StartsWith("hit_"))    { set = hit;    rest = n.Substring(4); }
            else if (n.StartsWith("stun_"))   { set = stun;   rest = n.Substring(5); }
            else if (n.StartsWith("death_"))  { set = death;  rest = n.Substring(6); }
            else
            {
                Debug.LogWarning($"[Zombie_Controller] '{tex.name}' dilewati: nama harus diawali " +
                                 "'idle_', 'walk_', 'attack_', 'hit_', 'stun_' atau 'death_'.", this);
                continue;
            }

            SpriteAnim slot = null;
            switch (rest)
            {
                case "front":        slot = set.front; break;
                case "front_right":  slot = set.frontRight; break;
                case "right":        slot = set.right; break;
                case "back_right":   slot = set.backRight; break;
                case "back":         slot = set.back; break;
                case "back_left":    slot = set.backLeft; break;
                case "left":         slot = set.left; break;
                case "front_left":   slot = set.frontLeft; break;
            }

            if (slot == null)
            {
                Debug.LogWarning($"[Zombie_Controller] '{tex.name}' dilewati: arah '{rest}' tidak dikenali.", this);
                continue;
            }

            slot.sheet = tex;
            slot.Load(true);
            assigned++;
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[Zombie_Controller] {assigned} sheet terpasang otomatis.", this);
    }
#endif
}