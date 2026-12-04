using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawn crate PER PULAU. Mendukung dua mode (dipilih otomatis saat Start):
///
/// 1) MODE ROOM (v3.5.18) - kalau ada Island_Room_Manager di scene:
///    - Tiap Island_Room_Manager.RoomEntered, pulau yang sedang tampil diisi crate
///      (jumlah antara Min dan Max, diundi dari Island_Room_Manager.MakeRng(room, salt 1)).
///    - Tiap RoomLeaving (layar sudah hitam), semua crate pulau lama dihapus.
///    - Island_Tracker TIDAK dipakai (di mode room semua pulau adalah region (0,0)).
///    - Golden dijamin di pulau awal memakai room.isStartRoom (bukan island.isStart, yang selalu true di mode room).
///    - v3.5.28: ruangan Giant (Special_Event_Manager.BlocksSpawns) TIDAK diisi crate biasa.
///      Crate di ruangan itu hanya berasal dari Giant_Zombie_Event saat giant mati.
///
/// 2) MODE INFINITE (v3.5.17) - kalau tidak ada Island_Room_Manager:
///    - Saat sebuah pulau pertama kali aktif (Island_Tracker), pulau itu diisi crate.
///
/// Golden Crate:
/// - Di pulau awal, 1 crate dijamin golden (Guarantee Golden On Start Island).
/// - Crate lain punya peluang Golden Chance.
///
/// Isi ulang (opsional, default mati): kalau jumlah crate di sebuah pulau turun di bawah jumlah minimalnya,
/// satu crate dimunculkan lagi tiap Refill Interval (hanya di luar layar).
///
/// Cara pakai: tempelkan di GameObject kosong, isi Crate Prefab (dan Golden Crate Prefab).
/// Jumlah ikut Run_Manager.CrateSpawnMult kalau Use Stage Multiplier aktif.
/// </summary>
public class Crate_Spawner : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("Prefab crate biasa (Crate_Visual, Y_Sort, collider, dll).")]
    public GameObject cratePrefab;
    [Tooltip("Prefab golden crate. Kosong = semua crate biasa.")]
    public GameObject goldenCratePrefab;

    [Header("Jumlah per Pulau")]
    [Tooltip("Jumlah crate minimal di tiap pulau.")]
    [Min(0)] public int minCratesPerIsland = 2;
    [Tooltip("Jumlah crate maksimal di tiap pulau (termasuk).")]
    [Min(0)] public int maxCratesPerIsland = 5;
    [Tooltip("Kalikan jumlah dengan Run_Manager.CrateSpawnMult (pengali kesulitan per stage).")]
    public bool useStageMultiplier = true;

    [Header("Mode Room")]
    [Tooltip("Mode room: isi pulau hanya saat kunjungan pertama. Mati = pulau diisi ulang penuh tiap kali dimasuki.")]
    public bool roomFillOnlyFirstVisit = false;

    [Header("Golden Crate")]
    [Tooltip("Di pulau awal, 1 crate dijamin berubah menjadi golden crate.")]
    public bool guaranteeGoldenOnStartIsland = true;
    [Tooltip("Peluang tiap crate lain menjadi golden crate (0.05 = 5%).")]
    [Range(0f, 1f)] public float goldenChance = 0.05f;

    [Header("Penempatan")]
    [Tooltip("Jarak minimal dari tepi pulau ke dalam (sel). Supaya crate tidak di ujung pantai / air.")]
    [Min(0.5f)] public float islandEdgeInset = 2f;
    [Tooltip("Jarak minimal antar crate di pulau yang sama (unit).")]
    [Min(0f)] public float minCrateDistance = 2.5f;
    [Tooltip("Jarak minimal dari player (unit). Terutama berguna di pulau awal dan saat player baru tiba.")]
    [Min(0f)] public float minPlayerDistance = 3f;
    [Tooltip("Berapa kali mencoba mencari titik per crate sebelum menyerah.")]
    [Min(1)] public int maxAttempts = 40;

    [Header("Isi Ulang (opsional)")]
    [Tooltip("Isi lagi crate di pulau yang jumlahnya turun di bawah minimal.")]
    public bool refill = false;
    [Tooltip("Jeda antar pengecekan isi ulang (detik). Tiap jeda memunculkan satu crate.")]
    [Min(1f)] public float refillInterval = 20f;
    [Tooltip("Jarak tambahan (unit) di luar tepi layar yang dianggap aman untuk isi ulang.")]
    [Min(0f)] public float offscreenMargin = 1.5f;

    [Header("Referensi (opsional)")]
    [Tooltip("Kosong = dicari otomatis (Player_Movement).")]
    public Transform player;

    /// <summary>Dipanggil tiap crate baru muncul.</summary>
    public event System.Action<GameObject> CrateSpawned;

    /// <summary>True kalau spawner berjalan dalam mode room (Island_Room_Manager).</summary>
    public bool IsRoomMode => roomMgr != null;

    /// <summary>Jumlah crate yang masih hidup di semua pulau.</summary>
    public int AliveCount
    {
        get
        {
            int n = 0;
            foreach (IslandCrates ic in islands.Values) { Prune(ic); n += ic.list.Count; }
            return n;
        }
    }

    private const string ContainerName = "Crates";
    private const int SaltCrate = 1;
    private const long RoomKey = 0;

    private class IslandCrates
    {
        public Ground_Generator_Zone.IslandInfo info;
        public readonly List<GameObject> list = new List<GameObject>();
        public int minCount;
    }

    private readonly Dictionary<long, IslandCrates> islands = new Dictionary<long, IslandCrates>();
    private readonly System.Random refillRng = new System.Random();
    private Island_Tracker tracker;
    private Island_Room_Manager roomMgr;
    private Transform container;
    private Camera cam;
    private float refillTimer;
    private int spawnCounter;
    private int filledRoomNumber = -1;   // nomor room yang sudah diisi (mencegah isi dobel)

    private void OnValidate()
    {
        if (maxCratesPerIsland < minCratesPerIsland) maxCratesPerIsland = minCratesPerIsland;
    }

    private void Start()
    {
        if (cratePrefab == null)
        {
            Debug.LogWarning("[Crate_Spawner] Isi 'Crate Prefab' dulu.", this);
            enabled = false;
            return;
        }

        roomMgr = FindRoomManager();
        if (roomMgr != null)
        {
            roomMgr.RoomEntered += OnRoomEntered;
            roomMgr.RoomLeaving += OnRoomLeaving;

            // Kalau room pertama sudah aktif sebelum spawner berlangganan, isi sekarang.
            if (roomMgr.HasRoom) OnRoomEntered(roomMgr.Current);
        }
        else
        {
            tracker = Island_Tracker.Ensure();
            tracker.IslandActivated += OnIslandActivated;
        }

        refillTimer = refillInterval;
    }

    private void OnDestroy()
    {
        if (tracker != null) tracker.IslandActivated -= OnIslandActivated;
        if (roomMgr != null)
        {
            roomMgr.RoomEntered -= OnRoomEntered;
            roomMgr.RoomLeaving -= OnRoomLeaving;
        }
    }

    private void Update()
    {
        if (!refill) return;
        if (roomMgr != null && roomMgr.IsTransitioning) return;

        refillTimer -= Time.deltaTime;
        if (refillTimer > 0f) return;
        refillTimer = refillInterval;

        Refill();
    }

    private static Island_Room_Manager FindRoomManager()
    {
        if (Island_Room_Manager.Instance != null) return Island_Room_Manager.Instance;
#if UNITY_2022_2_OR_NEWER
        return FindFirstObjectByType<Island_Room_Manager>();
#else
        return FindObjectOfType<Island_Room_Manager>();
#endif
    }

    // ===================== MODE ROOM =====================

    private void OnRoomEntered(Island_Room_Manager.RoomInfo room)
    {
        if (cratePrefab == null) return;
        if (filledRoomNumber == room.number) return;   // sudah diisi
        filledRoomNumber = room.number;

        // Bersihkan sisa (jaga-jaga kalau RoomLeaving terlewat).
        ClearAll();
        islands.Clear();

        // v3.5.28 - Special event: ruangan Giant tidak diisi crate biasa.
        // (islands sudah dikosongkan di atas, jadi Refill juga tidak akan mengisi ruangan ini.)
        if (Special_Event_Manager.BlocksSpawns(room))
        {
            Debug.Log($"[Crate_Spawner] Room {room.coord} (ISLAND {room.number}): ruangan special event, tidak diisi.", this);
            return;
        }

        if (roomFillOnlyFirstVisit && !room.isFirstVisit)
        {
            Debug.Log($"[Crate_Spawner] Room {room.coord} (ISLAND {room.number}): kunjungan ulang, tidak diisi.", this);
            return;
        }

        System.Random rng = Island_Room_Manager.MakeRng(room, SaltCrate);
        FillIsland(RoomKey, room.island, rng, room.isStartRoom, $"Room {room.coord} (ISLAND {room.number})");
    }

    private void OnRoomLeaving(Island_Room_Manager.RoomInfo room)
    {
        ClearAll();
        islands.Clear();
        filledRoomNumber = -1;
    }

    // ===================== MODE INFINITE =====================

    private void OnIslandActivated(Ground_Generator_Zone.IslandInfo isl)
    {
        if (cratePrefab == null) return;

        System.Random rng = Island_Tracker.MakeRng(isl, SaltCrate);
        FillIsland(Island_Tracker.KeyOf(isl.regionX, isl.regionY), isl, rng, isl.isStart,
                   $"Pulau ({isl.regionX},{isl.regionY})");
    }

    // ===================== ISI PULAU =====================

    private void FillIsland(long key, Ground_Generator_Zone.IslandInfo isl, System.Random rng, bool isStartIsland, string label)
    {
        IslandCrates ic = new IslandCrates { info = isl };
        islands[key] = ic;

        int mn = Scale(minCratesPerIsland);
        int mx = Mathf.Max(mn, Scale(maxCratesPerIsland));
        int target = rng.Next(mn, mx + 1);
        ic.minCount = mn;

        // Pulau awal: 1 crate dijamin golden. Kalau crate di index terpilih gagal dibuat (tidak ada tempat),
        // jaminan diteruskan ke crate berikutnya yang berhasil.
        bool pendingGolden = guaranteeGoldenOnStartIsland && isStartIsland && goldenCratePrefab != null && target > 0;
        int goldenIndex = pendingGolden ? rng.Next(target) : -1;

        int made = 0, goldens = 0;
        for (int i = 0; i < target; i++)
        {
            bool force = pendingGolden && i >= goldenIndex;
            if (SpawnOnIsland(ic, rng, false, force, out bool wasGolden))
            {
                made++;
                if (wasGolden) { goldens++; pendingGolden = false; }
            }
        }

        Debug.Log($"[Crate_Spawner] {label}: {made}/{target} crate ({goldens} golden).", this);
    }

    private void Refill()
    {
        Transform pl = GetPlayer();
        if (pl == null) return;

        // Mode room: hanya ada satu pulau, jadi tidak perlu cek jarak.
        bool checkDistance = roomMgr == null && tracker != null;
        float maxDist = checkDistance ? tracker.activateDistance * 1.5f : 0f;

        foreach (IslandCrates ic in islands.Values)
        {
            Prune(ic);
            if (ic.list.Count >= ic.minCount) continue;
            if (checkDistance && Vector2.Distance(pl.position, ic.info.centerWorld) > maxDist) continue;

            if (SpawnOnIsland(ic, refillRng, true, false, out _)) return; // satu crate per jeda
        }
    }

    private int Scale(int n)
    {
        float mult = useStageMultiplier ? Run_Manager.CrateSpawnMult : 1f;
        return Mathf.Max(0, Mathf.RoundToInt(n * mult));
    }

    private bool SpawnOnIsland(IslandCrates ic, System.Random rng, bool offscreenOnly, bool forceGolden, out bool wasGolden)
    {
        wasGolden = false;
        if (!TryFindPoint(ic, rng, offscreenOnly, out Vector2 p)) return false;

        GameObject prefab = cratePrefab;
        if (goldenCratePrefab != null && (forceGolden || rng.NextDouble() < goldenChance))
        {
            prefab = goldenCratePrefab;
            wasGolden = true;
        }

        EnsureContainer();
        GameObject go = Instantiate(prefab, new Vector3(p.x, p.y, 0f), Quaternion.identity, container);
        spawnCounter++;
        go.name = $"{prefab.name}_{spawnCounter}";

        ic.list.Add(go);
        CrateSpawned?.Invoke(go);
        return true;
    }

    // ===================== PENEMPATAN =====================

    private Ground_Generator_Zone GetZone()
    {
        if (roomMgr != null) return roomMgr.Zone;
        return tracker != null ? tracker.Zone : null;
    }

    private bool TryFindPoint(IslandCrates ic, System.Random rng, bool offscreenOnly, out Vector2 point)
    {
        point = default;

        Ground_Generator_Zone zone = GetZone();
        if (zone == null) return false;

        Map_Bounds mb = Map_Bounds.Instance;
        Transform pl = GetPlayer();

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            if (!zone.TryGetIslandPoint(ic.info.regionX, ic.info.regionY, rng, islandEdgeInset, out Vector2 p)) continue;
            if (mb != null && !mb.IsDryLand(p)) continue;
            if (offscreenOnly && IsOnScreen(p)) continue;
            if (pl != null && Vector2.Distance(p, pl.position) < minPlayerDistance) continue;
            if (TooCloseToCrate(ic, p)) continue;

            point = p;
            return true;
        }
        return false;
    }

    private bool TooCloseToCrate(IslandCrates ic, Vector2 p)
    {
        float minSqr = minCrateDistance * minCrateDistance;
        foreach (GameObject c in ic.list)
        {
            if (c == null) continue;
            Vector2 d = (Vector2)c.transform.position - p;
            if (d.sqrMagnitude < minSqr) return true;
        }
        return false;
    }

    private bool IsOnScreen(Vector2 p)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        float halfH = cam.orthographicSize + offscreenMargin;
        float halfW = cam.orthographicSize * cam.aspect + offscreenMargin;
        Vector3 c = cam.transform.position;
        return Mathf.Abs(p.x - c.x) < halfW && Mathf.Abs(p.y - c.y) < halfH;
    }

    private Transform GetPlayer()
    {
        if (player != null) return player;
        if (roomMgr != null && roomMgr.Player != null) { player = roomMgr.Player; return player; }
        if (tracker != null && tracker.Player != null) { player = tracker.Player; return player; }

#if UNITY_2022_2_OR_NEWER
        Player_Movement pm = FindFirstObjectByType<Player_Movement>();
#else
        Player_Movement pm = FindObjectOfType<Player_Movement>();
#endif
        if (pm != null) player = pm.transform;
        return player;
    }

    private void EnsureContainer()
    {
        if (container != null) return;
        GameObject go = new GameObject(ContainerName);
        go.transform.SetParent(transform, false);
        container = go.transform;
    }

    private static void Prune(IslandCrates ic)
    {
        ic.list.RemoveAll(c => c == null);
    }

    /// <summary>Hapus semua crate yang masih hidup.</summary>
    [ContextMenu("Clear All")]
    public void ClearAll()
    {
        foreach (IslandCrates ic in islands.Values)
        {
            foreach (GameObject c in ic.list) if (c != null) Destroy(c);
            ic.list.Clear();
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying) return;
        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.6f);
        foreach (IslandCrates ic in islands.Values)
            foreach (GameObject c in ic.list)
                if (c != null) Gizmos.DrawWireSphere(c.transform.position, minCrateDistance * 0.5f);
    }
#endif
}