using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// AI monyet yang mengikuti player, dengan animasi idle & run 8 arah dari sprite hasil slice Unity.
/// Pasang di GameObject yang punya SpriteRenderer (atau UI Image). Rigidbody2D opsional.
///
/// Gerakan dibuat natural:
/// - Tidak langsung lari: ada jeda reaksi acak sebelum mulai mengikuti.
/// - Berhenti di jarak tertentu dari player (bukan menempel), lalu menghadap player saat idle.
/// - Percepatan / perlambatan halus, melambat saat mendekati player, ngebut saat tertinggal jauh.
/// - Jalur sedikit meliuk (wobble) dan belokan halus, bukan garis lurus kaku.
/// - Arah sprite tidak berkedip-kedip di batas antar arah (hysteresis).
/// - Opsional: menghindari rintangan (isi Obstacle Mask).
///
/// SetOverride(true) dipakai Monkey_Combat: AI follow berhenti, gerak dipegang script lain (dash),
/// animasi run ditahan di AirFrame (tidak maju frame).
///
/// Pasang cepat: isi daftar "Sheets Untuk Auto Assign" dengan semua PNG (idle_* dan run_*),
/// lalu klik kanan komponen > "Auto Assign dari Daftar Sheet".
/// Target: drag player ke field Target, atau beri Tag "Player" pada player (dicari otomatis).
/// </summary>
public class Monkey_Movement : MonoBehaviour
{
    // Urutan searah jarum jam, mulai dari menghadap kamera
    public enum Dir { Front, FrontRight, Right, BackRight, Back, BackLeft, Left, FrontLeft }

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
                Debug.LogWarning($"[Monkey_Movement] Tidak ada sprite di {sheet.name}. " +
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
        public SpriteAnim front;
        public SpriteAnim frontRight;
        public SpriteAnim right;
        public SpriteAnim backRight;
        public SpriteAnim back;
        public SpriteAnim backLeft;
        public SpriteAnim left;
        public SpriteAnim frontLeft;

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

    // ===================== INSPECTOR =====================

    [Header("Target")]
    [Tooltip("Yang diikuti (player). Kosong = dicari otomatis lewat Tag di bawah.")]
    public Transform target;
    [Tooltip("Tag untuk mencari player otomatis kalau Target kosong.")]
    public string targetTag = "Player";

    [Header("Jarak Ikut")]
    [Tooltip("Monyet berhenti kalau sudah sedekat ini dengan player.")]
    [Min(0f)] public float stopDistance = 1.5f;
    [Tooltip("Monyet mulai mengikuti lagi kalau player lebih jauh dari ini. " +
             "Harus lebih besar dari Stop Distance supaya tidak bolak-balik jalan/berhenti.")]
    [Min(0f)] public float startFollowDistance = 2.5f;
    [Tooltip("Di jarak ini (atau lebih) monyet berlari dengan kecepatan maksimum (Catch Up Speed).")]
    [Min(0f)] public float catchUpDistance = 7f;
    [Tooltip("Kalau player lebih jauh dari ini, monyet langsung muncul di dekat player. 0 = mati.")]
    [Min(0f)] public float teleportDistance = 0f;

    [Header("Kecepatan")]
    [Tooltip("Kecepatan saat player baru sedikit menjauh.")]
    [Min(0f)] public float followSpeed = 2.5f;
    [Tooltip("Kecepatan saat tertinggal jauh (menyusul player).")]
    [Min(0f)] public float catchUpSpeed = 4.5f;
    [Tooltip("Seberapa cepat monyet mencapai kecepatan lari (unit/detik^2).")]
    [Min(0.1f)] public float acceleration = 10f;
    [Tooltip("Seberapa cepat monyet mengerem (unit/detik^2).")]
    [Min(0.1f)] public float deceleration = 14f;
    [Tooltip("Jarak sebelum Stop Distance di mana monyet mulai melambat.")]
    [Min(0.01f)] public float arriveSlowDistance = 1.2f;

    [Header("Perilaku Natural")]
    [Tooltip("Jeda reaksi acak (min, max detik) sebelum monyet mulai mengikuti.")]
    public Vector2 reactionDelay = new Vector2(0.1f, 0.45f);
    [Tooltip("Seberapa besar jalur meliuk (derajat). 0 = lurus.")]
    [Range(0f, 45f)] public float wobbleAngle = 12f;
    [Tooltip("Seberapa cepat liukan berubah.")]
    [Min(0f)] public float wobbleSpeed = 0.6f;
    [Tooltip("Makin besar makin tajam belokannya. Makin kecil makin melengkung halus.")]
    [Min(0.1f)] public float turnSharpness = 8f;
    [Tooltip("Saat diam, monyet menoleh ke arah player.")]
    public bool faceTargetWhenIdle = true;
    public bool canMove = true;

    [Header("Hindari Rintangan (opsional)")]
    [Tooltip("Layer rintangan. Kosong (Nothing) = tidak menghindar. " +
             "Jangan sertakan layer monyet sendiri dan layer player.")]
    public LayerMask obstacleMask;
    [Min(0.01f)] public float avoidRadius = 0.25f;
    [Min(0.1f)] public float avoidLookAhead = 0.8f;
    [Range(10f, 90f)] public float avoidStep = 40f;

    [Header("Arah")]
    [Tooltip("Matikan kalau hanya mau 4 arah (diagonal memakai sprite arah lurus terdekat).")]
    public bool useEightDirections = true;
    public Dir startFacing = Dir.Front;
    [Tooltip("Tambahan derajat sebelum arah sprite berganti, supaya tidak berkedip di batas antar arah.")]
    [Range(0f, 20f)] public float facingHysteresis = 10f;

    [Header("Idle (8 arah)")]
    public DirectionSet idle;
    [Min(0.01f)] public float idleFrameDelay = 0.2f;

    [Header("Run (8 arah)")]
    public DirectionSet run;
    [Min(0.01f)] public float runFrameDelay = 0.08f;
    [Tooltip("Animasi lari ikut menyesuaikan kecepatan (lebih cepat saat menyusul).")]
    public bool scaleRunAnimBySpeed = true;

    [Header("Di Udara (saat dash)")]
    [Tooltip("Frame animasi lari yang ditahan selama dash/di udara (mulai dari 0). " +
             "Kalau lebih besar dari jumlah frame, otomatis dipakai frame terakhir.")]
    [Min(0)] public int airFrame = 0;

    [Header("Transisi Arah")]
    [Tooltip("Saat ganti arah, lanjutkan di frame ke-n yang sama (tidak mulai dari frame 0).")]
    public bool keepFrameOnDirectionChange = true;

    [Header("Mirror")]
    [Tooltip("Kalau slot Left / Back Left / Front Left kosong, pakai versi Right yang dibalik.")]
    public bool mirrorRightForLeft = true;

#if UNITY_EDITOR
    [Header("Pasang Cepat (khusus Editor)")]
    [Tooltip("Drag SEMUA PNG sekaligus (idle_* dan run_*). Lalu klik kanan komponen > Auto Assign dari Daftar Sheet.")]
    [SerializeField] private Texture2D[] sheetsUntukAutoAssign;
#endif

    // ===== Info dari luar =====
    public Dir CurrentFacing => facing;
    public bool IsMoving => isRunning;
    public bool IsFollowing => following;
    public bool IsOverridden => overridden;
    public Vector2 Velocity => velocity;

    // ===== State internal =====
    private const float RunStartSpeed = 0.2f;   // di atas ini: mulai animasi run
    private const float RunStopSpeed = 0.08f;   // di bawah ini: kembali ke idle
    private const float WobbleFadeDistance = 2f; // liukan memudar saat dekat player
    private SpriteRenderer spriteRenderer;
    private Image uiImage;
    private Rigidbody2D rb;

    private Vector2 velocity;
    private Vector2 moveDir;
    private bool following;
    private bool overridden;
    private float reactionTimer = -1f;
    private float noiseSeed;
    private float findTimer;
    private int avoidSide = 1;
    private bool warnedTag;

    private bool isRunning;
    private Dir facing;

    private SpriteAnim currentAnim;
    private bool currentIsRun;
    private int frameIndex;
    private float timer;

    private Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        uiImage = GetComponent<Image>();
        rb = GetComponent<Rigidbody2D>();

        if (spriteRenderer == null && uiImage == null)
        {
            Debug.LogError("[Monkey_Movement] Butuh SpriteRenderer atau UI Image pada GameObject ini.", this);
            enabled = false;
            return;
        }

        facing = startFacing;
        noiseSeed = Random.value * 100f;
        avoidSide = Random.value < 0.5f ? -1 : 1;
    }

    private void Update()
    {
        // Dipegang script lain (dash Monkey_Combat): AI & gerak berhenti, animasi run ditahan di AirFrame
        if (overridden)
        {
            isRunning = true;
            UpdateAnimation(followSpeed);
            return;
        }

        ResolveTarget();

        bool hasTarget = target != null;
        Vector2 pos = Position;
        Vector2 toTarget = hasTarget ? (Vector2)target.position - pos : Vector2.zero;
        float dist = toTarget.magnitude;

        // Terlalu jauh: langsung susul
        if (hasTarget && canMove && teleportDistance > 0f && dist > teleportDistance)
        {
            TeleportNearTarget();
            pos = Position;
            toTarget = (Vector2)target.position - pos;
            dist = toTarget.magnitude;
        }

        UpdateFollowState(hasTarget, dist, toTarget);

        // Kecepatan yang diinginkan
        Vector2 desiredVelocity = Vector2.zero;
        if (following)
        {
            Vector2 dir = toTarget / Mathf.Max(dist, 0.0001f);

            // Liukan halus (Perlin noise), memudar saat sudah dekat
            float fade = Mathf.Clamp01((dist - stopDistance) / WobbleFadeDistance);
            float noise = (Mathf.PerlinNoise(noiseSeed, Time.time * wobbleSpeed) - 0.5f) * 2f;
            dir = Rotate(dir, noise * wobbleAngle * fade);
            dir = Avoid(pos, dir);

            // Belokan halus, bukan patah
            float turn = 1f - Mathf.Exp(-turnSharpness * Time.deltaTime);
            moveDir = Vector2.Lerp(moveDir, dir, turn);
            moveDir = moveDir.sqrMagnitude < 0.0001f ? dir : moveDir.normalized;

            // Makin jauh makin cepat; melambat saat mendekati jarak berhenti
            float far = Mathf.InverseLerp(startFollowDistance, Mathf.Max(catchUpDistance, startFollowDistance + 0.01f), dist);
            float speed = Mathf.Lerp(followSpeed, catchUpSpeed, far);
            float arrive = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01((dist - stopDistance) / arriveSlowDistance));
            desiredVelocity = moveDir * speed * arrive;
        }

        float rate = desiredVelocity.sqrMagnitude > velocity.sqrMagnitude ? acceleration : deceleration;
        velocity = Vector2.MoveTowards(velocity, desiredVelocity, rate * Time.deltaTime);

        // Tanpa Rigidbody2D: gerak langsung lewat transform
        if (rb == null && velocity.sqrMagnitude > 0f)
        {
            transform.position += (Vector3)(velocity * Time.deltaTime);
        }

        // Status animasi (dengan hysteresis supaya tidak berkedip idle <-> run)
        float currentSpeed = velocity.magnitude;
        if (!isRunning && currentSpeed > RunStartSpeed) isRunning = true;
        else if (isRunning && currentSpeed < RunStopSpeed) isRunning = false;

        // Arah hadap
        if (isRunning) UpdateFacing(velocity);
        else if (faceTargetWhenIdle && hasTarget && dist > 0.1f) UpdateFacing(toTarget);

        UpdateAnimation(currentSpeed);
    }

    private void FixedUpdate()
    {
        // Dengan Rigidbody2D: gerak lewat physics
        if (rb != null && velocity.sqrMagnitude > 0f)
        {
            rb.MovePosition(rb.position + velocity * Time.fixedDeltaTime);
        }
    }

    // ===================== AI =====================

    private void ResolveTarget()
    {
        if (target != null || string.IsNullOrEmpty(targetTag)) return;

        findTimer -= Time.deltaTime;
        if (findTimer > 0f) return;
        findTimer = 1f;

        try
        {
            GameObject go = GameObject.FindWithTag(targetTag);
            if (go != null) target = go.transform;
        }
        catch (UnityException)
        {
            if (!warnedTag)
            {
                warnedTag = true;
                Debug.LogWarning($"[Monkey_Movement] Tag '{targetTag}' belum ada di project. " +
                                 "Isi field Target secara manual atau buat tag tersebut.", this);
            }
        }
    }

    private void UpdateFollowState(bool hasTarget, float dist, Vector2 toTarget)
    {
        if (!hasTarget || !canMove)
        {
            following = false;
            reactionTimer = -1f;
            return;
        }

        if (following)
        {
            // Sudah cukup dekat: berhenti
            if (dist <= stopDistance)
            {
                following = false;
                reactionTimer = -1f;
            }
            return;
        }

        if (dist > Mathf.Max(startFollowDistance, stopDistance))
        {
            // Player menjauh: tunggu sebentar dulu (jeda reaksi) baru mengikuti
            if (reactionTimer < 0f)
                reactionTimer = Random.Range(Mathf.Min(reactionDelay.x, reactionDelay.y), Mathf.Max(reactionDelay.x, reactionDelay.y));

            reactionTimer -= Time.deltaTime;
            if (reactionTimer <= 0f)
            {
                following = true;
                reactionTimer = -1f;
                moveDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector2.zero;
            }
        }
        else
        {
            reactionTimer = -1f;
        }
    }

    private void TeleportNearTarget()
    {
        Vector2 offset = Random.insideUnitCircle.normalized * Mathf.Max(stopDistance, 0.5f) * 1.5f;
        Vector2 newPos = (Vector2)target.position + offset;

        if (rb != null) rb.position = newPos;
        transform.position = new Vector3(newPos.x, newPos.y, transform.position.z);

        velocity = Vector2.zero;
        moveDir = Vector2.zero;
        following = false;
        reactionTimer = -1f;
    }

    // ----- Hindari rintangan -----

    private bool IsBlocked(Vector2 pos, Vector2 dir)
    {
        return Physics2D.CircleCast(pos, avoidRadius, dir, avoidLookAhead, obstacleMask).collider != null;
    }

    private Vector2 Avoid(Vector2 pos, Vector2 dir)
    {
        if (obstacleMask.value == 0 || !IsBlocked(pos, dir)) return dir;

        // Coba belok bertahap ke satu sisi, lalu sisi lain; ingat sisi yang berhasil
        for (int i = 1; i <= 3; i++)
        {
            float a = avoidStep * i;

            Vector2 first = Rotate(dir, a * avoidSide);
            if (!IsBlocked(pos, first)) return first;

            Vector2 second = Rotate(dir, -a * avoidSide);
            if (!IsBlocked(pos, second))
            {
                avoidSide = -avoidSide;
                return second;
            }
        }
        return dir;
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    // ===================== ARAH =====================

    // Sudut tiap arah: kanan = 0, atas = 90 (atas = membelakangi kamera)
    private static float AngleOf(Dir d)
    {
        switch (d)
        {
            case Dir.Right:      return 0f;
            case Dir.BackRight:  return 45f;
            case Dir.Back:       return 90f;
            case Dir.BackLeft:   return 135f;
            case Dir.Left:       return 180f;
            case Dir.FrontLeft:  return -135f;
            case Dir.Front:      return -90f;
            default:             return -45f; // FrontRight
        }
    }

    private Dir DirFromAngle(float angle)
    {
        if (useEightDirections)
        {
            int s = ((Mathf.RoundToInt(angle / 45f) % 8) + 8) % 8;
            switch (s)
            {
                case 0:  return Dir.Right;
                case 1:  return Dir.BackRight;
                case 2:  return Dir.Back;
                case 3:  return Dir.BackLeft;
                case 4:  return Dir.Left;
                case 5:  return Dir.FrontLeft;
                case 6:  return Dir.Front;
                default: return Dir.FrontRight;
            }
        }
        else
        {
            int s = ((Mathf.RoundToInt(angle / 90f) % 4) + 4) % 4;
            switch (s)
            {
                case 0:  return Dir.Right;
                case 1:  return Dir.Back;
                case 2:  return Dir.Left;
                default: return Dir.Front;
            }
        }
    }

    /// <summary>Ganti arah hadap hanya kalau sudah melewati batas sektor + hysteresis (anti berkedip).</summary>
    private void UpdateFacing(Vector2 v)
    {
        if (v.sqrMagnitude < 0.0001f) return;

        float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        float step = useEightDirections ? 45f : 90f;

        float diff = Mathf.Abs(Mathf.DeltaAngle(angle, AngleOf(facing)));
        if (diff <= step * 0.5f + facingHysteresis) return;

        facing = DirFromAngle(angle);
    }

    // ===================== PEMILIHAN ANIMASI =====================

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

        if (isRunning) a = Resolve(run, facing, out flip);   // run kosong -> pakai idle
        if (!Has(a)) a = Resolve(idle, facing, out flip);

        return Has(a) ? a : null;
    }

    // ===================== ANIMASI =====================

    private void UpdateAnimation(float currentSpeed)
    {
        SpriteAnim anim = GetAnim(out bool flip);
        if (anim == null) return;

        if (anim != currentAnim)
        {
            // Ganti status (idle <-> run) atau animasi pertama kali: mulai dari frame 0.
            // Ganti arah saja: lanjutkan di frame ke-n yang sama (dan timer yang sama).
            bool stateChanged = currentAnim == null || isRunning != currentIsRun;

            currentAnim = anim;
            currentIsRun = isRunning;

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
        }

        ApplyFlip(flip);

        // Di udara (dash/override): tahan satu frame, tidak maju frame
        if (overridden)
        {
            frameIndex = Mathf.Min(airFrame, currentAnim.frames.Length - 1);
            ShowFrame();
            timer = 0f;
            return;
        }

        float delay = idleFrameDelay;
        if (isRunning)
        {
            delay = runFrameDelay;
            if (scaleRunAnimBySpeed && followSpeed > 0.01f)
            {
                // Lebih cepat saat menyusul, lebih lambat saat melangkah pelan
                delay *= Mathf.Clamp(followSpeed / Mathf.Max(currentSpeed, 0.01f), 0.6f, 1.5f);
            }
        }

        timer += Time.deltaTime;
        while (timer >= delay)
        {
            timer -= delay;
            frameIndex = (frameIndex + 1) % currentAnim.frames.Length;
            ShowFrame();
        }
    }

    private void ShowFrame()
    {
        if (currentAnim == null || !currentAnim.HasFrames) return;

        frameIndex = Mathf.Clamp(frameIndex, 0, currentAnim.frames.Length - 1);
        Sprite s = currentAnim.frames[frameIndex];

        if (spriteRenderer != null) spriteRenderer.sprite = s;
        if (uiImage != null) uiImage.sprite = s;
    }

    private void ApplyFlip(bool flip)
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = flip;
        }
        else if (uiImage != null)
        {
            Vector3 sc = uiImage.rectTransform.localScale;
            sc.x = Mathf.Abs(sc.x) * (flip ? -1f : 1f);
            uiImage.rectTransform.localScale = sc;
        }
    }

    // ===================== KONTROL DARI SCRIPT LAIN =====================

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
    }

    public void SetCanMove(bool value)
    {
        canMove = value;
    }

    public void SetFacing(Dir d)
    {
        facing = d;
    }

    /// <summary>
    /// Dipakai Monkey_Combat: true = AI follow berhenti dan gerak dipegang script lain (dash).
    /// false = monyet kembali mengikuti player seperti biasa.
    /// </summary>
    public void SetOverride(bool on)
    {
        overridden = on;
        if (on)
        {
            velocity = Vector2.zero;
            moveDir = Vector2.zero;
            following = false;
            reactionTimer = -1f;
        }
    }

    // ===================== GIZMOS =====================

    private void OnDrawGizmosSelected()
    {
        Vector3 p = transform.position;

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(p, stopDistance);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(p, startFollowDistance);
        Gizmos.color = new Color(1f, 0.4f, 0.2f);
        Gizmos.DrawWireSphere(p, catchUpDistance);

        if (obstacleMask.value != 0 && Application.isPlaying && moveDir.sqrMagnitude > 0.01f)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(p, p + (Vector3)(moveDir * avoidLookAhead));
        }
    }

    // ===================== EDITOR: ISI FRAMES OTOMATIS =====================

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (startFollowDistance < stopDistance) startFollowDistance = stopDistance + 0.5f;
        if (catchUpDistance < startFollowDistance) catchUpDistance = startFollowDistance + 1f;
        if (catchUpSpeed < followSpeed) catchUpSpeed = followSpeed;
        if (reactionDelay.x < 0f) reactionDelay.x = 0f;
        if (reactionDelay.y < reactionDelay.x) reactionDelay.y = reactionDelay.x;
        if (idleFrameDelay < 0.01f) idleFrameDelay = 0.01f;
        if (runFrameDelay < 0.01f) runFrameDelay = 0.01f;

        foreach (SpriteAnim a in AllAnims()) a?.Load();
    }

    private SpriteAnim[] AllAnims()
    {
        var list = new System.Collections.Generic.List<SpriteAnim>();
        if (idle != null) list.AddRange(idle.All());
        if (run != null) list.AddRange(run.All());
        return list.ToArray();
    }

    [ContextMenu("Muat Ulang Semua Frames")]
    private void ReloadAllFrames()
    {
        foreach (SpriteAnim a in AllAnims()) a?.Load(true);
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[Monkey_Movement] Semua frames dimuat ulang dari sprite sheet.", this);
    }

    /// <summary>
    /// Pasangkan sheet ke slot berdasarkan nama file, contoh:
    /// idle_front_px.png, run_back_left_px.png, monkey_idle_right.png (huruf besar/kecil tidak masalah).
    /// Nama harus mengandung "idle" atau "run"/"walk", dan salah satu arah:
    /// front, front_right, right, back_right, back, back_left, left, front_left.
    /// </summary>
    [ContextMenu("Auto Assign dari Daftar Sheet")]
    private void AutoAssignFromList()
    {
        if (sheetsUntukAutoAssign == null || sheetsUntukAutoAssign.Length == 0)
        {
            Debug.LogWarning("[Monkey_Movement] Daftar 'Sheets Untuk Auto Assign' masih kosong.", this);
            return;
        }

        if (idle == null) idle = new DirectionSet();
        if (run == null) run = new DirectionSet();

        int assigned = 0;

        foreach (Texture2D tex in sheetsUntukAutoAssign)
        {
            if (tex == null) continue;

            string n = tex.name.ToLowerInvariant();

            DirectionSet set;
            if (n.Contains("idle")) set = idle;
            else if (n.Contains("run") || n.Contains("walk")) set = run;
            else
            {
                Debug.LogWarning($"[Monkey_Movement] '{tex.name}' dilewati: nama harus mengandung 'idle' atau 'run'.", this);
                continue;
            }

            // Cek yang paling panjang dulu (front_right sebelum right / front)
            SpriteAnim slot = null;
            if (n.Contains("front_right"))      slot = set.frontRight;
            else if (n.Contains("front_left"))  slot = set.frontLeft;
            else if (n.Contains("back_right"))  slot = set.backRight;
            else if (n.Contains("back_left"))   slot = set.backLeft;
            else if (n.Contains("front"))       slot = set.front;
            else if (n.Contains("back"))        slot = set.back;
            else if (n.Contains("right"))       slot = set.right;
            else if (n.Contains("left"))        slot = set.left;

            if (slot == null)
            {
                Debug.LogWarning($"[Monkey_Movement] '{tex.name}' dilewati: arah tidak dikenali di nama file.", this);
                continue;
            }

            slot.sheet = tex;
            slot.Load(true);
            assigned++;
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[Monkey_Movement] {assigned} sheet terpasang otomatis.", this);
    }
#endif
}