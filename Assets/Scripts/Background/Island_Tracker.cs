using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Memantau player dan memberi tahu spawner saat sebuah pulau pertama kali "aktif" (player cukup dekat).
/// Tiap pulau hanya diaktifkan SEKALI per sesi, walau chunk-nya dibuang lalu dimuat lagi.
///
/// Catatan jarak: Activate Distance + radius pulau harus lebih kecil dari Load Radius x Chunk Size
/// (di Ground_Generator_Zone), supaya titik spawn masih berada di tanah yang sudah dimuat
/// (Map_Bounds_Clamp menjepit objek ke WalkRect). Default 28 aman untuk Load Radius 3 + Chunk Size 16.
///
/// Dibuat otomatis oleh Crate_Spawner / Zombie_Spawner lewat Island_Tracker.Ensure() kalau belum ada.
/// </summary>
[DefaultExecutionOrder(-200)]
public class Island_Tracker : MonoBehaviour
{
    public static Island_Tracker Instance { get; private set; }

    [Header("Referensi (opsional, kosong = dicari otomatis)")]
    public Ground_Generator_Zone zone;
    public Transform player;

    [Header("Aktivasi Pulau")]
    [Tooltip("Pulau diaktifkan saat pusatnya lebih dekat dari jarak ini ke player (unit).")]
    [Min(5f)] public float activateDistance = 28f;
    [Tooltip("Seberapa sering mengecek (detik).")]
    [Range(0.05f, 2f)] public float checkInterval = 0.25f;
    [Tooltip("Berapa region di sekitar player yang dicek (2 = 5 x 5 region).")]
    [Range(1, 4)] public int scanRegions = 2;

    /// <summary>Dipanggil sekali per pulau saat pertama kali aktif.</summary>
    public event System.Action<Ground_Generator_Zone.IslandInfo> IslandActivated;

    public Ground_Generator_Zone Zone { get { return zone; } }
    public Transform Player { get { return player; } }
    public int ActivatedCount { get { return activated.Count; } }

    private readonly Dictionary<long, Ground_Generator_Zone.IslandInfo> activated =
        new Dictionary<long, Ground_Generator_Zone.IslandInfo>();
    private float timer;

    /// <summary>Ambil tracker yang ada, atau buat baru kalau belum ada.</summary>
    public static Island_Tracker Ensure()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("Island_Tracker");
        return go.AddComponent<Island_Tracker>();
    }

    public static long KeyOf(int rx, int ry)
    {
        unchecked { return ((long)rx << 32) | (long)(uint)ry; }
    }

    /// <summary>
    /// Random deterministik per pulau (seed dunia + region + salt), supaya jumlah dan posisi
    /// untuk seed yang sama selalu sama. Beda salt = beda rangkaian (crate, zombie, dst).
    /// </summary>
    public static System.Random MakeRng(Ground_Generator_Zone.IslandInfo isl, int salt)
    {
        int worldSeed = (Instance != null && Instance.zone != null) ? Instance.zone.WorldSeed : 0;
        unchecked
        {
            int h = worldSeed;
            h = h * 31 + isl.regionX * 73856093;
            h = h * 31 + isl.regionY * 19349663;
            h = h * 31 + salt * 83492791;
            return new System.Random(h);
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = checkInterval;

        ResolveRefs();
        if (zone == null || !zone.HasGenerated || player == null) return;

        Map_Bounds mb = Map_Bounds.Instance;
        if (mb == null || !mb.IsReady) return;

        Vector2 pp = player.position;
        Vector2Int home = zone.RegionAtWorld(pp);
        float sqr = activateDistance * activateDistance;

        for (int dy = -scanRegions; dy <= scanRegions; dy++)
        {
            for (int dx = -scanRegions; dx <= scanRegions; dx++)
            {
                int rx = home.x + dx, ry = home.y + dy;
                long k = KeyOf(rx, ry);
                if (activated.ContainsKey(k)) continue;

                if (!zone.TryGetIslandInfo(rx, ry, out Ground_Generator_Zone.IslandInfo info)) continue;
                if ((info.centerWorld - pp).sqrMagnitude > sqr) continue;

                activated[k] = info;
                IslandActivated?.Invoke(info);
            }
        }
    }

    private void ResolveRefs()
    {
        if (zone == null)
        {
#if UNITY_2022_2_OR_NEWER
            zone = FindFirstObjectByType<Ground_Generator_Zone>();
#else
            zone = FindObjectOfType<Ground_Generator_Zone>();
#endif
        }
        if (player == null)
        {
#if UNITY_2022_2_OR_NEWER
            Player_Movement pm = FindFirstObjectByType<Player_Movement>();
#else
            Player_Movement pm = FindObjectOfType<Player_Movement>();
#endif
            if (pm != null) player = pm.transform;
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (player == null) return;
        Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.6f);
        Gizmos.DrawWireSphere(player.position, activateDistance);
    }
}