using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawn zombie PER PULAU. Mendukung dua mode (dipilih otomatis saat Start):
///
/// 1) MODE ROOM (v3.5.18) - kalau ada Island_Room_Manager di scene:
///    - Tiap Island_Room_Manager.RoomEntered, pulau yang sedang tampil diisi zombie
///      (jumlah antara Min dan Max, diundi dari Island_Room_Manager.MakeRng(room, salt 2)).
///    - Tiap RoomLeaving (layar sudah hitam), semua zombie pulau lama dihapus
///      (langsung Destroy: TIDAK dihitung kill, tidak memberi EXP).
///    - Island_Tracker TIDAK dipakai. "Pulau awal" memakai room.isStartRoom
///      (island.isStart selalu true di mode room).
///    - Despawn karena jarak dimatikan di mode ini (pulau selalu di posisi dunia yang sama).
///    - v3.5.28: ruangan Giant (Special_Event_Manager.BlocksSpawns) TIDAK diisi zombie biasa.
///
/// 2) MODE INFINITE (v3.5.17) - kalau tidak ada Island_Room_Manager:
///    - Saat sebuah pulau pertama kali aktif (Island_Tracker), pulau itu diisi zombie.
///    - Zombie yang terlalu jauh dari player dihapus (Despawn Distance); tidak dihitung kill.
///
/// Cara pakai: tempelkan di GameObject kosong, isi Zombie Prefabs.
/// Jumlah ikut Run_Manager.ZombieSpawnMult kalau Use Stage Multiplier aktif.
/// </summary>
public class Zombie_Spawner : MonoBehaviour
{
    [Header("Prefab")]
    public GameObject[] zombiePrefabs;       // kalau lebih dari satu, dipilih acak

    [Header("Target")]
    public Transform player;                 // kosong = dicari lewat Tag
    public string playerTag = "Player";

    [Header("Jumlah per Pulau")]
    [Tooltip("Jumlah zombie minimal di tiap pulau.")]
    [Min(0)] public int minZombiesPerIsland = 2;
    [Tooltip("Jumlah zombie maksimal di tiap pulau (termasuk).")]
    [Min(0)] public int maxZombiesPerIsland = 5;
    [Tooltip("Kalikan jumlah dengan Run_Manager.ZombieSpawnMult (pengali kesulitan per stage).")]
    public bool useStageMultiplier = true;
    [Tooltip("Pulau awal (tempat player mulai) ikut diisi zombie.")]
    public bool spawnOnStartIsland = true;

    [Header("Mode Room")]
    [Tooltip("Mode room: isi pulau hanya saat kunjungan pertama. Mati = pulau diisi ulang penuh tiap kali dimasuki.")]
    public bool roomFillOnlyFirstVisit = false;

    [Header("Penempatan")]
    [Tooltip("Jarak minimal dari tepi pulau ke dalam (sel).")]
    [Min(0.5f)] public float islandEdgeInset = 1.5f;
    [Tooltip("Jarak minimal dari player (unit), supaya tidak muncul menempel dengan player yang baru tiba.")]
    [Min(0f)] public float minPlayerDistance = 6f;
    [Tooltip("Utamakan titik di luar layar kamera (separuh percobaan pertama). Kalau tidak ada, titik di layar boleh dipakai.")]
    public bool preferOutsideCamera = true;
    public float cameraMargin = 1.5f;
    [Min(1)] public int maxAttempts = 40;
    public Transform container;              // induk hasil spawn (opsional)

    [Header("Despawn (mode infinite saja)")]
    [Tooltip("Zombie yang lebih jauh dari player dari jarak ini dihapus (unit). 0 = tidak pernah dihapus. Diabaikan di mode room.")]
    [Min(0f)] public float despawnDistance = 70f;
    [Min(0.2f)] public float despawnCheckInterval = 1f;

    /// <summary>True kalau spawner berjalan dalam mode room (Island_Room_Manager).</summary>
    public bool IsRoomMode => roomMgr != null;

    /// <summary>Jumlah zombie yang masih hidup.</summary>
    public int AliveCount
    {
        get { zombies.RemoveAll(z => z == null); return zombies.Count; }
    }

    private const int SaltZombie = 2;

    private readonly List<GameObject> zombies = new List<GameObject>();
    private Island_Tracker tracker;
    private Island_Room_Manager roomMgr;
    private Camera cam;
    private float findTimer;
    private float despawnTimer;
    private int filledRoomNumber = -1;   // nomor room yang sudah diisi (mencegah isi dobel)

    private void OnValidate()
    {
        if (maxZombiesPerIsland < minZombiesPerIsland) maxZombiesPerIsland = minZombiesPerIsland;
    }

    private void Start()
    {
        ResolvePlayer();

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

        despawnTimer = despawnCheckInterval;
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
        if (player == null)
        {
            findTimer -= Time.deltaTime;
            if (findTimer <= 0f) { findTimer = 0.5f; ResolvePlayer(); }
            return;
        }

        // Mode room: zombie dibersihkan lewat RoomLeaving, bukan lewat jarak.
        if (roomMgr != null) return;
        if (despawnDistance <= 0f) return;

        despawnTimer -= Time.deltaTime;
        if (despawnTimer > 0f) return;
        despawnTimer = despawnCheckInterval;

        float sqr = despawnDistance * despawnDistance;
        for (int i = zombies.Count - 1; i >= 0; i--)
        {
            GameObject z = zombies[i];
            if (z == null) { zombies.RemoveAt(i); continue; }

            if (((Vector2)z.transform.position - (Vector2)player.position).sqrMagnitude > sqr)
            {
                zombies.RemoveAt(i);
                Unhook(z);
                Destroy(z);
            }
        }
    }

    void ResolvePlayer()
    {
        if (player != null) return;
        if (roomMgr != null && roomMgr.Player != null) { player = roomMgr.Player; return; }
        if (string.IsNullOrEmpty(playerTag)) return;
        var go = GameObject.FindGameObjectWithTag(playerTag);
        if (go != null) player = go.transform;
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
        if (filledRoomNumber == room.number) return;   // sudah diisi
        filledRoomNumber = room.number;

        // Bersihkan sisa (jaga-jaga kalau RoomLeaving terlewat).
        ClearAll();

        // v3.5.28/29 - Special event: ruangan Giant dan Secret Shop tidak diisi zombie biasa.
        if (Special_Event_Manager.BlocksZombies(room))
        {
            Debug.Log($"[Zombie_Spawner] Room {room.coord} (ISLAND {room.number}): ruangan special event, tidak diisi.", this);
            return;
        }

        if (room.isStartRoom && !spawnOnStartIsland) return;
        if (roomFillOnlyFirstVisit && !room.isFirstVisit)
        {
            Debug.Log($"[Zombie_Spawner] Room {room.coord} (ISLAND {room.number}): kunjungan ulang, tidak diisi.", this);
            return;
        }

        System.Random rng = Island_Room_Manager.MakeRng(room, SaltZombie);
        FillIsland(room.island, rng, $"Room {room.coord} (ISLAND {room.number})");
    }

    private void OnRoomLeaving(Island_Room_Manager.RoomInfo room)
    {
        ClearAll();
        filledRoomNumber = -1;
    }

    // ===================== MODE INFINITE =====================

    private void OnIslandActivated(Ground_Generator_Zone.IslandInfo isl)
    {
        if (isl.isStart && !spawnOnStartIsland) return;

        System.Random rng = Island_Tracker.MakeRng(isl, SaltZombie);
        FillIsland(isl, rng, $"Pulau ({isl.regionX},{isl.regionY})");
    }

    // ===================== ISI PULAU =====================

    private void FillIsland(Ground_Generator_Zone.IslandInfo isl, System.Random rng, string label)
    {
        if (zombiePrefabs == null || zombiePrefabs.Length == 0) return;

        ResolvePlayer();

        int mn = Scale(minZombiesPerIsland);
        int mx = Mathf.Max(mn, Scale(maxZombiesPerIsland));
        int target = rng.Next(mn, mx + 1);

        int made = 0;
        for (int i = 0; i < target; i++)
            if (SpawnOnIsland(isl, rng)) made++;

        Debug.Log($"[Zombie_Spawner] {label}: {made}/{target} zombie.", this);
    }

    private int Scale(int n)
    {
        float mult = useStageMultiplier ? Run_Manager.ZombieSpawnMult : 1f;
        return Mathf.Max(0, Mathf.RoundToInt(n * mult));
    }

    private bool SpawnOnIsland(Ground_Generator_Zone.IslandInfo isl, System.Random rng)
    {
        if (!TryGetSpawnPosition(isl, rng, out Vector2 pos)) return false;

        GameObject prefab = zombiePrefabs[rng.Next(zombiePrefabs.Length)];
        if (prefab == null) return false;

        var go = Instantiate(prefab, new Vector3(pos.x, pos.y, prefab.transform.position.z), Quaternion.identity, container);
        var z = go.GetComponent<Zombie_Controller>();
        if (z != null)
        {
            z.target = player;
            z.Gone += OnZombieGone;
        }
        zombies.Add(go);
        return true;
    }

    void OnZombieGone(Zombie_Controller z)
    {
        if (z != null) zombies.Remove(z.gameObject);
    }

    void Unhook(GameObject go)
    {
        if (go == null) return;
        var z = go.GetComponent<Zombie_Controller>();
        if (z != null) z.Gone -= OnZombieGone;
    }

    /// <summary>
    /// Hapus semua zombie yang masih hidup. Langsung Destroy (bukan TakeDamage),
    /// jadi tidak memicu Zombie_Health.AnyDied, tidak dihitung kill, dan tidak memberi EXP.
    /// </summary>
    [ContextMenu("Clear All")]
    public void ClearAll()
    {
        for (int i = zombies.Count - 1; i >= 0; i--)
        {
            GameObject z = zombies[i];
            if (z == null) continue;
            Unhook(z);
            Destroy(z);
        }
        zombies.Clear();
    }

    // ===================== PENEMPATAN =====================

    private Ground_Generator_Zone GetZone()
    {
        if (roomMgr != null) return roomMgr.Zone;
        return tracker != null ? tracker.Zone : null;
    }

    bool TryGetSpawnPosition(Ground_Generator_Zone.IslandInfo isl, System.Random rng, out Vector2 pos)
    {
        pos = Vector2.zero;

        Ground_Generator_Zone zone = GetZone();
        if (zone == null) return false;

        Map_Bounds mb = Map_Bounds.Instance;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            if (!zone.TryGetIslandPoint(isl.regionX, isl.regionY, rng, islandEdgeInset, out Vector2 p)) continue;
            if (mb != null && !mb.IsDryLand(p)) continue;
            if (player != null && Vector2.Distance(p, player.position) < minPlayerDistance) continue;

            // Separuh percobaan pertama: utamakan di luar layar. Sisanya: terima titik mana pun yang valid.
            if (preferOutsideCamera && attempt < maxAttempts / 2 && OnScreen(p)) continue;

            pos = p;
            return true;
        }
        return false;
    }

    bool OnScreen(Vector2 p)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null || !cam.orthographic) return false;

        float halfH = cam.orthographicSize + cameraMargin;
        float halfW = cam.orthographicSize * cam.aspect + cameraMargin;
        Vector3 c = cam.transform.position;
        return Mathf.Abs(p.x - c.x) < halfW && Mathf.Abs(p.y - c.y) < halfH;
    }

    [ContextMenu("Test: spawn 1 zombie di pulau player")]
    void TestSpawn()
    {
        ResolvePlayer();
        Ground_Generator_Zone zone = GetZone();
        if (zone == null)
        {
            if (FindRoomManager() == null) tracker = tracker != null ? tracker : Island_Tracker.Ensure();
            zone = roomMgr != null ? roomMgr.Zone : (tracker != null ? tracker.Zone : null);
        }
        if (player == null || zone == null || !zone.HasGenerated) return;

        // Mode room: pulau yang tampil selalu region (0,0).
        Vector2Int r = roomMgr != null ? Vector2Int.zero : zone.RegionAtWorld(player.position);
        if (zone.TryGetIslandInfo(r.x, r.y, out Ground_Generator_Zone.IslandInfo isl))
            SpawnOnIsland(isl, new System.Random());
    }

    void OnDrawGizmosSelected()
    {
        if (roomMgr != null || player == null || despawnDistance <= 0f) return;
        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.5f);
        Gizmos.DrawWireSphere(player.position, despawnDistance);
    }
}