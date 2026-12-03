using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Serialization;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Gerak player + animasi idle & run 8 arah dari sprite hasil slice Unity.
/// Pasang di GameObject yang punya SpriteRenderer (atau UI Image).
/// Jangan pasang bersama player_idle_sprite di GameObject yang sama (keduanya mengatur sprite).
///
/// Saat arah berganti, frame ke-n dipertahankan supaya transisi mulus.
///
/// Pasang cepat: isi daftar "Sheets Untuk Auto Assign" dengan semua PNG (idle_* dan run_*),
/// lalu klik kanan komponen > "Auto Assign dari Daftar Sheet".
///
/// Event OnRunFrame(frameIndex) aktif tiap frame animasi lari berganti (dipakai Player_Footsteps).
/// SetDashing(true) dipakai Player_Combat (lompat + pukul): input gerak dimatikan, animasi DIBEKUKAN
/// (tidak ada pergantian frame dan OnRunFrame tidak terpicu, jadi tanpa bunyi langkah di udara).
/// Sprite selama serangan dipegang Combat_Pose. Begitu SetDashing(false), animasi dimulai ulang
/// dari frame 0 sesuai status idle / run.
///
/// FITUR BARU - Blokir Air (butuh Map_Bounds di scene):
/// Kalau player berjalan ke arah air, Map_Bounds.ResolveMove menahan posisinya. Player berhenti,
/// menghadap ke arah air, animasi lari berhenti (jadi idle frame pertama, tidak berganti frame),
/// dan OnRunFrame tidak terpicu (tanpa bunyi langkah). IsBlocked = true selama ditahan.
/// </summary>
public class Player_Movement : MonoBehaviour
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
                Debug.LogWarning($"[Player_Movement] Tidak ada sprite di {sheet.name}. " +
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

    [Header("Gerak")]
    [Min(0f)] public float moveSpeed = 3f;
    [Tooltip("Matikan kalau hanya boleh gerak kiri/kanan (side view).")]
    public bool allowVerticalMove = true;
    [Tooltip("Gerak diagonal tidak lebih cepat dari gerak lurus.")]
    public bool normalizeDiagonal = true;
    [Tooltip("Matikan kalau hanya mau 4 arah (diagonal memakai sprite arah lurus terdekat).")]
    public bool useEightDirections = true;
    public bool canMove = true;

    [Header("Air & Batas Map")]
    [Tooltip("Player berhenti di garis pantai dan di tepi batas map (memakai Map_Bounds.ResolveMove). Butuh Map_Bounds di scene.")]
    [FormerlySerializedAs("blockWater")]
    public bool useMapBlocking = true;
    [Tooltip("Saat ditahan air / batas map: animasi dibekukan di idle frame pertama. Matikan kalau mau animasi idle tetap jalan.")]
    public bool freezeAnimWhenBlocked = true;

    [Header("Arah Awal")]
    public Dir startFacing = Dir.Front;

    [Header("Idle (8 arah)")]
    public DirectionSet idle;
    [Min(0.01f)] public float idleFrameDelay = 0.15f;

    [Header("Run (8 arah)")]
    public DirectionSet run;
    [Min(0.01f)] public float runFrameDelay = 0.08f;

    [Header("Transisi Arah")]
    [Tooltip("Saat ganti arah, lanjutkan di frame ke-n yang sama (tidak mulai dari frame 0). " +
             "Cocok kalau semua arah punya jumlah frame sama.")]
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
    public bool IsMoving => isMoving;
    public bool IsDashing => dashing;

    /// <summary>True selama player mencoba berjalan tapi ditahan air / batas map (berhenti total).</summary>
    public bool IsBlocked => blocked;

    /// <summary>
    /// Dipanggil setiap frame animasi LARI berganti (parameter = index frame yang baru tampil, mulai dari 0).
    /// Dipakai Player_Footsteps untuk memicu bunyi langkah kaki.
    /// Tidak terpicu selama SetDashing(true) (lompat / pukul) maupun saat ditahan air.
    /// </summary>
    public event System.Action<int> OnRunFrame;

    private SpriteRenderer spriteRenderer;
    private Image uiImage;
    private Rigidbody2D rb;

    private Vector2 moveInput;
    private bool isMoving;
    private bool dashing;
    private bool blocked;
    private bool frozenShown;
    private Dir facing;

    private SpriteAnim currentAnim;
    private bool currentIsRun;
    private bool currentFlip;
    private int frameIndex;
    private float timer;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        uiImage = GetComponent<Image>();
        rb = GetComponent<Rigidbody2D>();

        if (spriteRenderer == null && uiImage == null)
        {
            Debug.LogError("[Player_Movement] Butuh SpriteRenderer atau UI Image pada GameObject ini.", this);
            enabled = false;
            return;
        }

        facing = startFacing;
    }

    private void Update()
    {
        ReadMovement();
        UpdateBlocked();
        UpdateAnimation();

        // Tanpa Rigidbody2D: gerak langsung lewat transform
        if (rb == null && isMoving && !dashing)
        {
            Vector2 step = FilterMove(transform.position, moveInput * moveSpeed * Time.deltaTime);
            transform.position += (Vector3)step;
        }
    }

    private void FixedUpdate()
    {
        // Dengan Rigidbody2D: gerak lewat physics
        if (rb != null && isMoving && !dashing)
        {
            Vector2 step = FilterMove(rb.position, moveInput * moveSpeed * Time.fixedDeltaTime);
            rb.MovePosition(rb.position + step);
        }
    }

    // ===== Blokir air =====

    /// <summary>Kembalikan gerak yang diizinkan (nol kalau ditahan air, bisa sebagian kalau menyusuri pantai).</summary>
    private Vector2 FilterMove(Vector2 pos, Vector2 delta)
    {
        if (!useMapBlocking) return delta;

        Map_Bounds mb = Map_Bounds.Instance;
        if (mb == null) return delta;

        Vector2 target = mb.ResolveMove(pos, delta, out bool stop);
        return stop ? Vector2.zero : target - pos;
    }

    /// <summary>
    /// Cek apakah gerak frame ini ditahan air. Kalau ya: isMoving dimatikan, jadi animasi lari berhenti
    /// (arah hadap tetap ke arah air).
    /// </summary>
    private void UpdateBlocked()
    {
        blocked = false;

        if (!useMapBlocking || dashing || !isMoving) return;

        Map_Bounds mb = Map_Bounds.Instance;
        if (mb == null) return;

        Vector2 pos = rb != null ? rb.position : (Vector2)transform.position;
        mb.ResolveMove(pos, moveInput * moveSpeed * Time.deltaTime, out bool stop);

        if (stop)
        {
            blocked = true;
            isMoving = false;
        }
    }

    // ===== Input & arah =====

    private void ReadMovement()
    {
        // Saat dash (lompat + pukul): gerak dipegang Player_Combat. Input diabaikan,
        // arah hadap diatur lewat SetFacing, animasi dibekukan (lihat UpdateAnimation).
        if (dashing)
        {
            moveInput = Vector2.zero;
            isMoving = true;
            return;
        }

        Vector2 input = canMove ? ReadInput() : Vector2.zero;

        if (!allowVerticalMove) input.y = 0f;
        if (normalizeDiagonal && input.sqrMagnitude > 1f) input.Normalize();

        moveInput = input;
        isMoving = input.sqrMagnitude > 0.01f;

        // Saat diam, arah hadap terakhir dipertahankan
        if (isMoving) facing = DirFromVector(input);
    }

    private Dir DirFromVector(Vector2 v)
    {
        // Sudut: kanan = 0, atas = 90 (atas = membelakangi kamera)
        float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;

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

    private Vector2 ReadInput()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        Keyboard kb = Keyboard.current;
        if (kb == null) return Vector2.zero;

        float x = ((kb.dKey.isPressed || kb.rightArrowKey.isPressed) ? 1f : 0f)
                - ((kb.aKey.isPressed || kb.leftArrowKey.isPressed) ? 1f : 0f);
        float y = ((kb.wKey.isPressed || kb.upArrowKey.isPressed) ? 1f : 0f)
                - ((kb.sKey.isPressed || kb.downArrowKey.isPressed) ? 1f : 0f);
        return new Vector2(x, y);
#else
        return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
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

        // Diagonal kosong -> coba arah vertikal, lalu arah horizontal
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

        if (isMoving) a = Resolve(run, facing, out flip);   // run kosong -> pakai idle
        if (!Has(a)) a = Resolve(idle, facing, out flip);

        return Has(a) ? a : null;
    }

    // ===== Animasi =====

    private void UpdateAnimation()
    {
        // Selama lompat + pukul: animasi dibekukan. Sprite dan flip dipegang Combat_Pose.
        // currentAnim di-reset supaya begitu serangan selesai, animasi mulai ulang dari frame 0
        // (sprite pose langsung diganti, tidak tertinggal).
        if (dashing)
        {
            currentAnim = null;
            frozenShown = false;
            return;
        }

        SpriteAnim anim = GetAnim(out bool flip);
        if (anim == null) return;

        if (anim != currentAnim)
        {
            // Ganti status (idle <-> run) atau animasi pertama kali: mulai dari frame 0.
            // Ganti arah saja: lanjutkan di frame ke-n yang sama (dan timer yang sama).
            bool stateChanged = currentAnim == null || isMoving != currentIsRun;

            currentAnim = anim;
            currentIsRun = isMoving;

            if (stateChanged || !keepFrameOnDirectionChange)
            {
                frameIndex = 0;
                timer = 0f;
            }
            else
            {
                // Modulo untuk jaga-jaga kalau jumlah frame antar arah berbeda
                frameIndex %= currentAnim.frames.Length;
            }

            ShowFrame();
        }

        currentFlip = flip;
        ApplyFlip(currentFlip);

        // Ditahan air: animasi berhenti di idle frame pertama (arah hadap tetap mengikuti input)
        if (blocked && freezeAnimWhenBlocked)
        {
            if (!frozenShown)
            {
                frameIndex = 0;
                timer = 0f;
                ShowFrame();
                frozenShown = true;
            }
            return;
        }
        frozenShown = false;

        float delay = isMoving ? runFrameDelay : idleFrameDelay;
        timer += Time.deltaTime;

        while (timer >= delay)
        {
            timer -= delay;
            frameIndex = (frameIndex + 1) % currentAnim.frames.Length;
            ShowFrame();

            // Beri tahu pendengar (mis. Player_Footsteps) bahwa frame lari baru tampil
            if (isMoving && currentIsRun) OnRunFrame?.Invoke(frameIndex);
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

    // ===== Kontrol dari script lain =====

    public void SetFacing(Dir d)
    {
        facing = d;
    }

    public void SetCanMove(bool value)
    {
        canMove = value;
    }

    /// <summary>
    /// Dipakai Player_Combat: true = gerak dipegang script lain (lompat + pukul),
    /// animasi dibekukan dan sprite dipegang Combat_Pose.
    /// </summary>
    public void SetDashing(bool on)
    {
        dashing = on;
        if (on) moveInput = Vector2.zero;
    }

    // ===== Editor: isi frames otomatis =====

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (moveSpeed < 0f) moveSpeed = 0f;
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
        Debug.Log("[Player_Movement] Semua frames dimuat ulang dari sprite sheet.", this);
    }

    /// <summary>
    /// Pasangkan sheet ke slot berdasarkan nama file, contoh:
    /// idle_front_px.png, run_back_left_px.png, Idle_right_px.png (huruf besar/kecil tidak masalah).
    /// </summary>
    [ContextMenu("Auto Assign dari Daftar Sheet")]
    private void AutoAssignFromList()
    {
        if (sheetsUntukAutoAssign == null || sheetsUntukAutoAssign.Length == 0)
        {
            Debug.LogWarning("[Player_Movement] Daftar 'Sheets Untuk Auto Assign' masih kosong.", this);
            return;
        }

        if (idle == null) idle = new DirectionSet();
        if (run == null) run = new DirectionSet();

        int assigned = 0;

        foreach (Texture2D tex in sheetsUntukAutoAssign)
        {
            if (tex == null) continue;

            string n = tex.name.ToLowerInvariant();
            if (n.EndsWith("_px")) n = n.Substring(0, n.Length - 3);

            DirectionSet set;
            string rest;

            if (n.StartsWith("idle_"))     { set = idle; rest = n.Substring(5); }
            else if (n.StartsWith("run_")) { set = run;  rest = n.Substring(4); }
            else
            {
                Debug.LogWarning($"[Player_Movement] '{tex.name}' dilewati: nama harus diawali 'idle_' atau 'run_'.", this);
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
                Debug.LogWarning($"[Player_Movement] '{tex.name}' dilewati: arah '{rest}' tidak dikenali.", this);
                continue;
            }

            slot.sheet = tex;
            slot.Load(true);
            assigned++;
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[Player_Movement] {assigned} sheet terpasang otomatis.", this);
    }
#endif
}