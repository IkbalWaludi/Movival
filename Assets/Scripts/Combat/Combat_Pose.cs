using UnityEngine;

/// <summary>
/// Pose sprite saat serangan lompat + pukul (player).
/// Pasang di Player (satu GameObject dengan Player_Movement dan Player_Combat).
///
/// - Selama Player_Combat.IsJumping                      -> sprite JUMP (1 frame per arah)
/// - Selama IsHolding (atau Min Punch Time sejak mendarat) -> sprite PUNCH (1 frame per arah)
///
/// Berjalan setelah Player_Movement (order 0) dan sebelum Jump_Visual (order 300), jadi sprite yang
/// ditimpa di sini ikut disalin ke child cermin "Visual (auto)" (squash, tinggi, flash merah tetap jalan).
///
/// ARAH (sama dengan enum Player_Movement.Dir; "kamera" = penonton, bawah layar = menghadap kamera):
///
///          Back (atas layar, membelakangi kamera)
///   BackLeft     |     BackRight
///   Left  ------ + ------ Right
///   FrontLeft    |     FrontRight
///          Front (bawah layar, menghadap kamera)
///
/// Nama file untuk Auto Assign: jump_front_px, jump_front_right_px, jump_right_px, jump_back_right_px,
/// jump_back_px, jump_back_left_px, jump_left_px, jump_front_left_px (dan punch_* dengan pola sama).
/// Slot BackLeft / Left / FrontLeft boleh kosong: dipakai versi kanan yang dibalik (Mirror Right For Left).
/// </summary>
[DefaultExecutionOrder(250)]
[RequireComponent(typeof(Player_Movement))]
[RequireComponent(typeof(Player_Combat))]
public class Combat_Pose : MonoBehaviour
{
    /// <summary>Satu sprite per arah, dengan nama field yang sama dengan enum Dir.</summary>
    [System.Serializable]
    public class DirSprites
    {
        [Tooltip("Front: menghadap kamera (bawah layar)")]
        public Sprite front;
        [Tooltip("Front Right: kanan bawah layar")]
        public Sprite frontRight;
        [Tooltip("Right: kanan")]
        public Sprite right;
        [Tooltip("Back Right: kanan atas layar")]
        public Sprite backRight;
        [Tooltip("Back: membelakangi kamera (atas layar)")]
        public Sprite back;
        [Tooltip("Back Left: kiri atas layar (kosong = Back Right dibalik)")]
        public Sprite backLeft;
        [Tooltip("Left: kiri (kosong = Right dibalik)")]
        public Sprite left;
        [Tooltip("Front Left: kiri bawah layar (kosong = Front Right dibalik)")]
        public Sprite frontLeft;

        public Sprite Get(Player_Movement.Dir d)
        {
            switch (d)
            {
                case Player_Movement.Dir.Front:      return front;
                case Player_Movement.Dir.FrontRight: return frontRight;
                case Player_Movement.Dir.Right:      return right;
                case Player_Movement.Dir.BackRight:  return backRight;
                case Player_Movement.Dir.Back:       return back;
                case Player_Movement.Dir.BackLeft:   return backLeft;
                case Player_Movement.Dir.Left:       return left;
                default:                             return frontLeft;
            }
        }

#if UNITY_EDITOR
        /// <summary>Isi slot dari nama arah ("front", "front_right", ...). False kalau nama tidak dikenali.</summary>
        public bool SetByName(string dirName, Sprite s)
        {
            switch (dirName)
            {
                case "front":       front = s; return true;
                case "front_right": frontRight = s; return true;
                case "right":       right = s; return true;
                case "back_right":  backRight = s; return true;
                case "back":        back = s; return true;
                case "back_left":   backLeft = s; return true;
                case "left":        left = s; return true;
                case "front_left":  frontLeft = s; return true;
            }
            return false;
        }
#endif
    }

    [Header("Jump (saat melompat)")]
    public DirSprites jump = new DirSprites();

    [Header("Punch (setelah mendarat sampai hold selesai)")]
    public DirSprites punch = new DirSprites();

    [Header("Pengaturan")]
    [Tooltip("Slot kiri yang kosong memakai sprite kanan yang dibalik.")]
    public bool mirrorRightForLeft = true;
    [Tooltip("Pose punch minimal tampil selama ini sejak mendarat (detik), walau Attack Hold pendek / 0.")]
    [Min(0f)] public float minPunchTime = 0.2f;

    [Header("Debug")]
    [Tooltip("Cetak arah hadap, jenis pose, dan flip ke Console tiap pose berganti.")]
    public bool debugLog = false;

#if UNITY_EDITOR
    [Header("Pasang Cepat (khusus Editor)")]
    [Tooltip("Drag SEMUA 16 sprite sekaligus (jump_* dan punch_*). Lalu klik kanan komponen > Auto Assign dari Daftar Sprite.")]
    [SerializeField] private Sprite[] spritesUntukAutoAssign;
#endif

    Player_Movement movement;
    Player_Combat combat;
    SpriteRenderer sr;
    float punchUntil;
    int lastPose;                       // 0 = tidak ada, 1 = jump, 2 = punch (hanya untuk debug log)
    Player_Movement.Dir lastDir;

    void Awake()
    {
        movement = GetComponent<Player_Movement>();
        combat = GetComponent<Player_Combat>();
        sr = GetComponent<SpriteRenderer>();
        if (sr == null)
        {
            Debug.LogError("[Combat_Pose] Butuh SpriteRenderer di GameObject ini.", this);
            enabled = false;
        }
    }

    void OnEnable()
    {
        if (combat == null) combat = GetComponent<Player_Combat>();
        combat.Landed += OnLanded;
    }

    void OnDisable()
    {
        if (combat != null) combat.Landed -= OnLanded;
    }

    void OnLanded()
    {
        punchUntil = Time.time + minPunchTime;
    }

    void LateUpdate()
    {
        DirSprites set = null;
        int pose = 0;

        if (combat.IsJumping)
        {
            set = jump;
            pose = 1;
        }
        else if (combat.IsHolding || Time.time < punchUntil)
        {
            set = punch;
            pose = 2;
        }

        Player_Movement.Dir dir = movement.CurrentFacing;

        if (debugLog && (pose != lastPose || (pose != 0 && dir != lastDir)))
        {
            Debug.Log($"[Combat_Pose] pose={(pose == 1 ? "JUMP" : pose == 2 ? "PUNCH" : "-")} arah={dir}", this);
        }
        lastPose = pose;
        lastDir = dir;

        if (set == null) return;

        Sprite s = Pick(set, dir, out bool flip);
        if (s == null) return;

        sr.sprite = s;
        sr.flipX = flip;
    }

    Sprite Pick(DirSprites set, Player_Movement.Dir d, out bool flip)
    {
        flip = false;
        if (set == null) return null;

        Sprite s = set.Get(d);
        if (s != null) return s;

        if (mirrorRightForLeft)
        {
            Player_Movement.Dir mirrored;
            switch (d)
            {
                case Player_Movement.Dir.Left:      mirrored = Player_Movement.Dir.Right; break;
                case Player_Movement.Dir.BackLeft:  mirrored = Player_Movement.Dir.BackRight; break;
                case Player_Movement.Dir.FrontLeft: mirrored = Player_Movement.Dir.FrontRight; break;
                default: return null;
            }

            s = set.Get(mirrored);
            if (s != null)
            {
                flip = true;
                return s;
            }
        }
        return null;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Nama file: jump_front_px, jump_front_right_px, punch_back_left_px, dst
    /// (huruf besar/kecil tidak masalah, akhiran _px opsional).
    /// </summary>
    [ContextMenu("Auto Assign dari Daftar Sprite")]
    void AutoAssignFromList()
    {
        if (spritesUntukAutoAssign == null || spritesUntukAutoAssign.Length == 0)
        {
            Debug.LogWarning("[Combat_Pose] Daftar 'Sprites Untuk Auto Assign' masih kosong.", this);
            return;
        }

        if (jump == null) jump = new DirSprites();
        if (punch == null) punch = new DirSprites();

        int assigned = 0;

        foreach (Sprite sp in spritesUntukAutoAssign)
        {
            if (sp == null) continue;

            string n = sp.name.ToLowerInvariant();
            if (n.EndsWith("_px")) n = n.Substring(0, n.Length - 3);

            DirSprites set;
            string rest;
            if (n.StartsWith("jump_"))       { set = jump;  rest = n.Substring(5); }
            else if (n.StartsWith("punch_")) { set = punch; rest = n.Substring(6); }
            else
            {
                Debug.LogWarning($"[Combat_Pose] '{sp.name}' dilewati: nama harus diawali 'jump_' atau 'punch_'.", this);
                continue;
            }

            if (!set.SetByName(rest, sp))
            {
                Debug.LogWarning($"[Combat_Pose] '{sp.name}' dilewati: arah '{rest}' tidak dikenali.", this);
                continue;
            }
            assigned++;
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[Combat_Pose] {assigned} sprite terpasang otomatis.", this);
    }
#endif
}