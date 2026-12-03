using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Arah keluar dari sebuah pulau (room).</summary>
public enum Room_Dir { Right = 0, Left = 1, Up = 2, Down = 3 }

/// <summary>
/// Mengubah dunia pulau infinite menjadi RUANGAN ala roguelike dungeon.
///
/// - Hanya SATU pulau yang ada pada satu waktu (pulau + potongan jalan di tepinya). Tidak ada streaming chunk
///   saat player berjalan, jadi tepi map tidak pernah di-generate realtime di depan mata player.
/// - Tiap pulau punya jalan keluar ke 4 arah (kanan / kiri / atas / bawah). Saat player berjalan lewat tepi
///   jalan itu: layar hitam menggeser masuk, pulau berikutnya digenerate saat layar tertutup, player dipindah ke
///   ujung jalan di sisi seberang, lalu layar hitam menggeser keluar.
/// - Pulau ditentukan oleh koordinat grid (x, y) dan seed run: kembali ke pulau yang sama menghasilkan pulau yang sama.
///   Pulau awal = (0, 0).
/// - Selama transisi: Time.timeScale = 0, gerak player dan serangan dimatikan.
///
/// Spawner (Crate_Spawner, Zombie_Spawner) mendengarkan RoomEntered / RoomLeaving.
/// Cara pakai: tempelkan di GameObject kosong (disarankan). Kalau tidak ada, spawner membuatnya otomatis lewat Ensure().
/// Generator tanah (Ground_Generator_Zone) diatur otomatis: Follow Target jadi jangkar tetap, Load Radius dihitung
/// supaya satu pulau + jalannya termuat penuh, Align Origin To Player dimatikan (origin dipasang saat Awake).
/// </summary>
[DefaultExecutionOrder(-200)]
public class Island_Room_Manager : MonoBehaviour
{
    public static Island_Room_Manager Instance { get; private set; }

    /// <summary>Data satu ruangan (pulau).</summary>
    public struct RoomInfo
    {
        /// <summary>Koordinat grid ruangan. (0,0) = pulau awal.</summary>
        public Vector2Int coord;
        /// <summary>Nomor pulau (urut kunjungan pertama, mulai 1). Stabil untuk pulau yang sama.</summary>
        public int number;
        /// <summary>True kalau ini kunjungan pertama ke ruangan ini.</summary>
        public bool isFirstVisit;
        /// <summary>True untuk ruangan (0,0).</summary>
        public bool isStartRoom;
        /// <summary>Seed pulau ini.</summary>
        public int seed;
        /// <summary>Data pulau di generator (selalu region 0,0 di mode room).</summary>
        public Ground_Generator_Zone.IslandInfo island;
    }

    [Header("Referensi (opsional, kosong = dicari otomatis)")]
    public Ground_Generator_Zone zone;
    public Transform player;

    [Header("Jalan Keluar")]
    [Tooltip("Player memicu transisi saat melewati tepi region sejauh ini (sel).")]
    [Min(0f)] public float exitMargin = 1.5f;
    [Tooltip("Player muncul sejauh ini (sel) di dalam tepi region saat tiba di pulau baru. Lebih besar dari 0 supaya tidak langsung memicu keluar lagi.")]
    [Min(0f)] public float arrivalInset = 3f;
    [Tooltip("Tanah tambahan di luar tepi region yang ikut dimuat (sel), supaya tepi tanah tidak pernah terlihat kamera.")]
    [Min(2f)] public float roomMargin = 6f;

    [Header("Transisi")]
    [Tooltip("Lama layar hitam menggeser masuk dan keluar (detik).")]
    [Range(0.1f, 1.5f)] public float slideTime = 0.4f;
    [Tooltip("Lama layar tetap hitam penuh setelah pulau baru siap (detik).")]
    [Range(0f, 2f)] public float holdTime = 0.25f;
    [Tooltip("Tampilkan teks \"ISLAND n\" saat layar tertutup.")]
    public bool showLabel = true;

    /// <summary>Dipanggil sekali saat sebuah pulau mulai tampil (termasuk pulau pertama).</summary>
    public event System.Action<RoomInfo> RoomEntered;

    /// <summary>Dipanggil saat layar sudah tertutup dan pulau lama akan dibuang.</summary>
    public event System.Action<RoomInfo> RoomLeaving;

    public RoomInfo Current { get; private set; }
    public bool HasRoom { get; private set; }
    public bool IsTransitioning { get; private set; }
    public int VisitedCount { get { return numbers.Count; } }
    public int RunSeed { get { return runSeed; } }
    public Ground_Generator_Zone Zone { get { return zone; } }
    public Transform Player { get { return player; } }

    private readonly Dictionary<Vector2Int, int> numbers = new Dictionary<Vector2Int, int>();

    private Transform anchor;
    private bool needRegenerate;
    private int runSeed;
    private float nextResolve;

    private Player_Movement playerMove;
    private Player_Combat playerCombat;
    private Player_Health playerHealth;
    private Monkey_Movement monkeyMove;
    private Monkey_Combat monkeyCombat;
    private CameraFollow camFollow;

    /// <summary>Ambil manager yang ada, atau buat baru kalau belum ada.</summary>
    public static Island_Room_Manager Ensure()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("Island_Room_Manager");
        return go.AddComponent<Island_Room_Manager>();
    }

    /// <summary>
    /// Random deterministik per pulau (seed pulau + salt), supaya jumlah dan posisi isi pulau selalu sama untuk pulau yang sama.
    /// Beda salt = beda rangkaian (1 = crate, 2 = zombie; pakai angka baru untuk spawner baru).
    /// </summary>
    public static System.Random MakeRng(RoomInfo room, int salt)
    {
        unchecked
        {
            int h = room.seed;
            h = h * 31 + room.coord.x * 73856093;
            h = h * 31 + room.coord.y * 19349663;
            h = h * 31 + salt * 83492791;
            return new System.Random(h);
        }
    }

    // ===================== UNITY =====================

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        ResolveRefs();
        if (zone == null)
        {
            Debug.LogWarning("[Island_Room_Manager] Ground_Generator_Zone tidak ditemukan di scene.", this);
            return;
        }

        needRegenerate = zone.HasGenerated; // generator sudah jalan dalam mode lama (manager dibuat terlambat)

        // Belum digenerate: pasang origin generator di posisi player, jadi pulau pertama tepat di bawah player.
        if (!needRegenerate && player != null)
            zone.transform.position = new Vector3(player.position.x, player.position.y, zone.transform.position.z);

        zone.alignOriginToPlayer = false; // origin tetap, semua pulau dibuat di posisi dunia yang sama

        // Jangkar tetap (anak generator, ikut kalau generator pindah) menggantikan player sebagai pusat chunk
        GameObject a = new GameObject("Room_Anchor");
        anchor = a.transform;
        anchor.SetParent(zone.transform, false);
        anchor.localPosition = new Vector3(0.1f, 0.1f, 0f);
        zone.followTarget = anchor;

        // Chunk yang dimuat harus menutupi region (0,0) + margin ke segala arah
        float need = zone.RegionHalfCells + roomMargin + 1f;
        zone.loadRadius = Mathf.Clamp(Mathf.CeilToInt(need / Mathf.Max(1, zone.chunkSize)), 1, 8);
    }

    private IEnumerator Start()
    {
        if (zone == null) yield break;

        if (needRegenerate) zone.Regenerate(zone.WorldSeed);

        float waited = 0f;
        bool warned = false;
        while (!(zone.HasGenerated && Map_Bounds.Instance != null && Map_Bounds.Instance.IsReady))
        {
            waited += Time.unscaledDeltaTime;
            if (!warned && waited > 5f)
            {
                warned = true;
                Debug.LogWarning("[Island_Room_Manager] Menunggu tanah / Map_Bounds lebih dari 5 detik.", this);
            }
            yield return null;
        }
        yield return null;

        ResolveRefs();
        runSeed = zone.WorldSeed;

        numbers[Vector2Int.zero] = 1;
        Current = BuildInfo(Vector2Int.zero, true, 1);
        HasRoom = true;
        RoomEntered?.Invoke(Current);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        RoomEntered = null;
        RoomLeaving = null;
    }

    private void Update()
    {
        if (!HasRoom || IsTransitioning || zone == null || !zone.HasGenerated) return;

        if (player == null || playerMove == null)
        {
            if (Time.unscaledTime >= nextResolve)
            {
                nextResolve = Time.unscaledTime + 0.5f;
                ResolveRefs();
            }
            if (player == null) return;
        }

        if (Run_Manager.Instance != null && Run_Manager.Instance.Ended) return;
        if (playerHealth != null && playerHealth.IsDead) return;
        if (playerCombat != null && (playerCombat.IsJumping || playerCombat.IsHolding)) return; // tunggu serangan selesai

        if (zone.TryGetRoomExitTriggered(player.position, exitMargin, out Room_Dir dir))
            StartCoroutine(Transition(dir));
    }

    // ===================== TRANSISI =====================

    private IEnumerator Transition(Room_Dir dir)
    {
        IsTransitioning = true;

        Vector2Int from = Current.coord;
        Vector2Int to = from + Step(dir);
        Vector2 d = DirVector(dir);

        bool firstVisit = !numbers.ContainsKey(to);
        int number = firstVisit ? numbers.Count + 1 : numbers[to];

        float prevScale = Time.timeScale;
        bool pcWas = playerCombat != null && playerCombat.enabled;
        bool mcWas = monkeyCombat != null && monkeyCombat.enabled;

        Time.timeScale = 0f;
        if (playerMove != null) playerMove.SetCanMove(false);
        if (pcWas) playerCombat.enabled = false;
        if (mcWas) monkeyCombat.enabled = false;

        Room_Transition_UI ui = Room_Transition_UI.Ensure();
        ui.SetLabel(showLabel ? "ISLAND " + number : "");

        try
        {
            // 1) Layar hitam menutup
            yield return ui.SlideIn(d, slideTime);

            // 2) Buang pulau lama, buat pulau baru (semua chunk sekaligus, tertutup layar hitam)
            RoomLeaving?.Invoke(Current);

            zone.Regenerate(SeedFor(to));
            yield return null;

            if (!zone.HasGenerated)
                Debug.LogError("[Island_Room_Manager] Generate pulau baru gagal. Cek Console untuk peringatan Ground_Generator_Zone.", this);

            // 3) Pindahkan player (dan monyet) ke ujung jalan di sisi seberang
            Room_Dir arrive = Opposite(dir);
            Vector2 pos;
            Vector2 inward;
            if (!zone.TryGetRoomExit(arrive, arrivalInset, out pos, out inward))
            {
                pos = zone.CellToWorld(Vector2.zero); // cadangan: pusat pulau
                inward = Vector2.right;
            }

            Teleport(player, pos);
            if (monkeyMove != null) Teleport(monkeyMove.transform, pos + inward * 1.2f);
            Physics2D.SyncTransforms();
            if (camFollow != null) camFollow.SnapToTarget();

            // 4) Pulau baru resmi aktif
            numbers[to] = number;
            Current = BuildInfo(to, firstVisit, number);
            RoomEntered?.Invoke(Current);

            yield return null;
            if (holdTime > 0f) yield return new WaitForSecondsRealtime(holdTime);

            // 5) Layar hitam membuka
            yield return ui.SlideOut(d, slideTime);
        }
        finally
        {
            Time.timeScale = prevScale;
            if (playerMove != null && (playerHealth == null || !playerHealth.IsDead)) playerMove.SetCanMove(true);
            if (pcWas && playerCombat != null) playerCombat.enabled = true;
            if (mcWas && monkeyCombat != null) monkeyCombat.enabled = true;
            IsTransitioning = false;
        }
    }

    private static void Teleport(Transform t, Vector2 pos)
    {
        if (t == null) return;

        t.position = new Vector3(pos.x, pos.y, t.position.z);

        Rigidbody2D rb = t.GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.position = pos;
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector2.zero;
#else
            rb.velocity = Vector2.zero;
#endif
        }
    }

    // ===================== DATA =====================

    private RoomInfo BuildInfo(Vector2Int coord, bool first, int number)
    {
        RoomInfo r = new RoomInfo();
        r.coord = coord;
        r.number = number;
        r.isFirstVisit = first;
        r.isStartRoom = coord == Vector2Int.zero;
        r.seed = zone.WorldSeed;
        zone.TryGetIslandInfo(0, 0, out r.island);
        return r;
    }

    /// <summary>Seed pulau di koordinat grid c. (0,0) memakai seed run, yang lain di-hash dari seed run + koordinat.</summary>
    private int SeedFor(Vector2Int c)
    {
        if (c == Vector2Int.zero) return runSeed;

        unchecked
        {
            uint h = (uint)runSeed * 0x9E3779B1u;
            h ^= (uint)c.x * 0x85EBCA6Bu; h = (h << 13) | (h >> 19); h *= 0xC2B2AE35u;
            h ^= (uint)c.y * 0x27D4EB2Fu; h = (h << 15) | (h >> 17); h *= 0x165667B1u;
            h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
            return (int)(h & 0x7fffffffu);
        }
    }

    private static Vector2Int Step(Room_Dir d)
    {
        switch (d)
        {
            case Room_Dir.Right: return new Vector2Int(1, 0);
            case Room_Dir.Left: return new Vector2Int(-1, 0);
            case Room_Dir.Up: return new Vector2Int(0, 1);
            default: return new Vector2Int(0, -1);
        }
    }

    private static Vector2 DirVector(Room_Dir d)
    {
        Vector2Int s = Step(d);
        return new Vector2(s.x, s.y);
    }

    private static Room_Dir Opposite(Room_Dir d)
    {
        switch (d)
        {
            case Room_Dir.Right: return Room_Dir.Left;
            case Room_Dir.Left: return Room_Dir.Right;
            case Room_Dir.Up: return Room_Dir.Down;
            default: return Room_Dir.Up;
        }
    }

    // ===================== REFERENSI =====================

    private static T FindOne<T>() where T : Object
    {
#if UNITY_2022_2_OR_NEWER
        return FindFirstObjectByType<T>();
#else
        return FindObjectOfType<T>();
#endif
    }

    private void ResolveRefs()
    {
        if (zone == null) zone = FindOne<Ground_Generator_Zone>();

        if (playerMove == null) playerMove = FindOne<Player_Movement>();
        if (player == null && playerMove != null) player = playerMove.transform;

        if (playerCombat == null) playerCombat = FindOne<Player_Combat>();
        if (playerHealth == null) playerHealth = FindOne<Player_Health>();
        if (monkeyMove == null) monkeyMove = FindOne<Monkey_Movement>();
        if (monkeyCombat == null) monkeyCombat = FindOne<Monkey_Combat>();
        if (camFollow == null) camFollow = FindOne<CameraFollow>();
    }
}