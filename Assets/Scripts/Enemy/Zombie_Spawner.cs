using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawn zombie PER PULAU. Saat sebuah pulau pertama kali aktif (Island_Tracker), jumlah zombie diundi
/// antara Min dan Max Zombies Per Island lalu ditaruh di dalam pulau itu.
///
/// Beda dengan versi lama: tidak ada lagi spawn berkala di sekitar player (Spawn Interval, Max Alive, dst dihapus).
/// Zombie yang terlalu jauh dari player dihapus (Despawn Distance) supaya dunia infinite tetap ringan.
/// Zombie yang dihapus karena jarak TIDAK dihitung sebagai kill dan tidak muncul lagi (pulaunya sudah aktif).
///
/// Cara pakai: tempelkan di GameObject kosong, isi Zombie Prefabs. Island_Tracker dibuat otomatis.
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

    [Header("Penempatan")]
    [Tooltip("Jarak minimal dari tepi pulau ke dalam (sel).")]
    [Min(0.5f)] public float islandEdgeInset = 1.5f;
    [Tooltip("Jarak minimal dari player (unit), supaya tidak muncul menempel di pulau awal.")]
    [Min(0f)] public float minPlayerDistance = 6f;
    [Tooltip("Utamakan titik di luar layar kamera (separuh percobaan pertama). Kalau tidak ada, titik di layar boleh dipakai.")]
    public bool preferOutsideCamera = true;
    public float cameraMargin = 1.5f;
    [Min(1)] public int maxAttempts = 40;
    public Transform container;              // induk hasil spawn (opsional)

    [Header("Despawn")]
    [Tooltip("Zombie yang lebih jauh dari player dari jarak ini dihapus (unit). 0 = tidak pernah dihapus.")]
    [Min(0f)] public float despawnDistance = 70f;
    [Min(0.2f)] public float despawnCheckInterval = 1f;

    /// <summary>Jumlah zombie yang masih hidup.</summary>
    public int AliveCount
    {
        get { zombies.RemoveAll(z => z == null); return zombies.Count; }
    }

    private const int SaltZombie = 2;

    private readonly List<GameObject> zombies = new List<GameObject>();
    private Island_Tracker tracker;
    private Camera cam;
    private float findTimer;
    private float despawnTimer;

    private void OnValidate()
    {
        if (maxZombiesPerIsland < minZombiesPerIsland) maxZombiesPerIsland = minZombiesPerIsland;
    }

    private void Start()
    {
        ResolvePlayer();
        tracker = Island_Tracker.Ensure();
        tracker.IslandActivated += OnIslandActivated;
        despawnTimer = despawnCheckInterval;
    }

    private void OnDestroy()
    {
        if (tracker != null) tracker.IslandActivated -= OnIslandActivated;
    }

    private void Update()
    {
        if (player == null)
        {
            findTimer -= Time.deltaTime;
            if (findTimer <= 0f) { findTimer = 0.5f; ResolvePlayer(); }
            return;
        }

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
                Destroy(z);
            }
        }
    }

    void ResolvePlayer()
    {
        if (player != null || string.IsNullOrEmpty(playerTag)) return;
        var go = GameObject.FindGameObjectWithTag(playerTag);
        if (go != null) player = go.transform;
    }

    // ===================== PER PULAU =====================

    private void OnIslandActivated(Ground_Generator_Zone.IslandInfo isl)
    {
        if (zombiePrefabs == null || zombiePrefabs.Length == 0) return;
        if (isl.isStart && !spawnOnStartIsland) return;

        ResolvePlayer();

        System.Random rng = Island_Tracker.MakeRng(isl, SaltZombie);
        int mn = Scale(minZombiesPerIsland);
        int mx = Mathf.Max(mn, Scale(maxZombiesPerIsland));
        int target = rng.Next(mn, mx + 1);

        int made = 0;
        for (int i = 0; i < target; i++)
            if (SpawnOnIsland(isl, rng)) made++;

        Debug.Log($"[Zombie_Spawner] Pulau ({isl.regionX},{isl.regionY}): {made}/{target} zombie.", this);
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

    bool TryGetSpawnPosition(Ground_Generator_Zone.IslandInfo isl, System.Random rng, out Vector2 pos)
    {
        pos = Vector2.zero;

        Ground_Generator_Zone zone = tracker != null ? tracker.Zone : null;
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
        tracker = tracker != null ? tracker : Island_Tracker.Ensure();
        if (player == null || tracker.Zone == null || !tracker.Zone.HasGenerated) return;

        Vector2Int r = tracker.Zone.RegionAtWorld(player.position);
        if (tracker.Zone.TryGetIslandInfo(r.x, r.y, out Ground_Generator_Zone.IslandInfo isl))
            SpawnOnIsland(isl, new System.Random());
    }

    void OnDrawGizmosSelected()
    {
        if (player == null || despawnDistance <= 0f) return;
        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.5f);
        Gizmos.DrawWireSphere(player.position, despawnDistance);
    }
}