using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawn prefab crate (peti) acak di dalam area jalan map (Map_Bounds.WalkRect).
/// Tampilan crate (sprite 8 arah) diurus script Crate_Visual di prefab. Spawner hanya menaruh prefab.
/// Crate yang dihancurkan (Destroy) otomatis dihitung hilang, lalu spawner mengisi lagi pelan-pelan
/// sampai jumlah maksimal. Sistem loot belum ada di script ini.
///
/// Golden Crate:
/// - Saat spawn awal, tepat 1 crate dijamin menjadi Golden Crate (Guarantee One Golden).
/// - Crate lainnya punya peluang Golden Chance (default 5%) menjadi Golden Crate.
/// - Peluang yang sama berlaku untuk crate hasil respawn.
///
/// Cara pakai:
/// 1. Tempelkan di GameObject kosong di scene.
/// 2. Drag prefab crate ke "Crate Prefab" dan prefab golden ke "Golden Crate Prefab".
/// 3. Atur jumlah awal, jumlah maksimal, dan jarak. Isi "Player" kalau mau (kalau kosong dicari otomatis).
///
/// Titik spawn selalu lolos Map_Bounds.Instance.Contains(p), jauh dari tepi (Edge Margin),
/// dari player, dan dari crate lain. Respawn secara default hanya di luar layar supaya tidak muncul tiba-tiba.
///
/// Kesiapan map dibaca dari Map_Bounds.IsReady, jadi berlaku untuk Ground_Generator maupun Ground_Generator_Zone.
/// </summary>
public class Crate_Spawner : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("Prefab crate biasa yang di-spawn (isi dengan Crate_Visual, Y_Sort, collider, dll).")]
    public GameObject cratePrefab;
    [Tooltip("Prefab golden crate. Menggantikan crate biasa sesuai aturan di bawah.")]
    public GameObject goldenCratePrefab;

    [Header("Golden Crate")]
    [Tooltip("Saat spawn awal, 1 crate dijamin berubah menjadi golden crate.")]
    public bool guaranteeOneGolden = true;
    [Tooltip("Peluang tiap crate lain menjadi golden crate (0.05 = 5%).")]
    [Range(0f, 1f)] public float goldenChance = 0.05f;

    [Header("Jumlah")]
    [Tooltip("Jumlah crate saat game mulai.")]
    [Min(0)] public int initialCount = 12;
    [Tooltip("Batas jumlah crate yang hidup bersamaan.")]
    [Min(1)] public int maxAlive = 15;
    public bool spawnOnStart = true;

    [Header("Respawn")]
    [Tooltip("Isi lagi crate yang sudah hancur sampai Max Alive.")]
    public bool respawn = true;
    [Tooltip("Jeda antar respawn (detik). Tiap jeda memunculkan satu crate.")]
    [Min(0.5f)] public float respawnInterval = 10f;
    [Tooltip("Respawn hanya di luar layar kamera supaya tidak muncul tiba-tiba.")]
    public bool respawnOffscreenOnly = true;
    [Tooltip("Jarak tambahan (unit) di luar tepi layar yang dianggap aman untuk respawn.")]
    [Min(0f)] public float offscreenMargin = 1.5f;

    [Header("Penempatan")]
    [Tooltip("Jarak minimal dari tepi WalkRect (unit), supaya crate tidak menempel dinding semak.")]
    [Min(0f)] public float edgeMargin = 1.5f;
    [Tooltip("Jarak minimal antar crate (unit).")]
    [Min(0f)] public float minCrateDistance = 3f;
    [Tooltip("Jarak minimal dari player (unit).")]
    [Min(0f)] public float minPlayerDistance = 4f;
    [Tooltip("Berapa kali mencoba mencari titik sebelum menyerah (per crate).")]
    [Min(1)] public int maxAttempts = 30;

    [Header("Referensi (opsional)")]
    [Tooltip("Kosong = dicari otomatis (Player_Movement).")]
    public Transform player;

    [Header("Random")]
    [Tooltip("Pakai seed tetap supaya posisi crate sama tiap Play.")]
    public bool useFixedSeed = false;
    public int seed = 1234;

    /// <summary>Dipanggil tiap crate baru muncul.</summary>
    public event System.Action<GameObject> CrateSpawned;

    /// <summary>Jumlah crate yang masih hidup.</summary>
    public int AliveCount
    {
        get { Prune(); return crates.Count; }
    }

    private const string ContainerName = "Crates";

    private readonly List<GameObject> crates = new List<GameObject>();
    private Transform container;
    private Camera cam;
    private System.Random rng;
    private int spawnCounter;
    private bool pendingGuaranteedGolden;

    private void Awake()
    {
        rng = useFixedSeed ? new System.Random(seed) : new System.Random();
    }

    private IEnumerator Start()
    {
        if (cratePrefab == null)
        {
            Debug.LogWarning("[Crate_Spawner] Isi 'Crate Prefab' dulu.", this);
            yield break;
        }

        // Tunggu tanah dan batas map selesai dibuat (generator tanah -> Map_Bounds)
        float waited = 0f;
        bool warned = false;
        while (!MapReady())
        {
            waited += Time.unscaledDeltaTime;
            if (!warned && waited > 5f)
            {
                warned = true;
                Debug.LogWarning("[Crate_Spawner] Menunggu Map_Bounds siap lebih dari 5 detik. Pastikan ada Map_Bounds di scene " +
                                 "dan generator tanahnya (Ground_Generator_Zone / Ground_Generator) aktif dan sudah generate.", this);
            }
            yield return null;
        }
        yield return null; // satu frame ekstra supaya script lain sempat memproses event Generated

        if (spawnOnStart) SpawnInitial();
        if (!respawn) yield break;

        while (true)
        {
            yield return new WaitForSeconds(respawnInterval);
            if (!respawn) continue;
            if (AliveCount < maxAlive) SpawnOne(respawnOffscreenOnly);
        }
    }

    // ===================== API =====================

    /// <summary>Spawn crate awal sebanyak Initial Count (dibatasi Max Alive).</summary>
    [ContextMenu("Spawn Initial")]
    public void SpawnInitial()
    {
        if (!CanSpawn()) return;

        int target = Mathf.Min(initialCount, maxAlive);
        int made = 0;
        int goldens = 0;

        // Pilih urutan spawn mana yang dijamin golden.
        pendingGuaranteedGolden = guaranteeOneGolden && goldenCratePrefab != null && target > 0;
        int guaranteedIndex = target > 0 ? rng.Next(target) : -1;

        for (int i = 0; i < target; i++)
        {
            // i >= guaranteedIndex: kalau spawn di index terpilih gagal (tidak ada tempat),
            // jaminan golden diteruskan ke crate berikutnya yang berhasil dibuat.
            bool forceGolden = pendingGuaranteedGolden && i >= guaranteedIndex;
            if (SpawnOne(false, forceGolden, out bool wasGolden))
            {
                made++;
                if (wasGolden) goldens++;
            }
        }

        Debug.Log($"[Crate_Spawner] {made}/{target} crate awal dibuat ({goldens} golden).", this);
    }

    /// <summary>Spawn satu crate di titik acak yang valid. Mengembalikan false kalau tidak ada tempat.</summary>
    [ContextMenu("Spawn One")]
    public bool SpawnOne()
    {
        return SpawnOne(false);
    }

    public bool SpawnOne(bool offscreenOnly)
    {
        return SpawnOne(offscreenOnly, false, out _);
    }

    private bool SpawnOne(bool offscreenOnly, bool forceGolden, out bool wasGolden)
    {
        wasGolden = false;
        if (!CanSpawn()) return false;

        Prune();
        if (crates.Count >= maxAlive) return false;

        if (!TryFindPoint(offscreenOnly, out Vector2 p)) return false;

        GameObject prefab = PickPrefab(forceGolden, out wasGolden);
        if (forceGolden && wasGolden) pendingGuaranteedGolden = false;

        EnsureContainer();
        GameObject go = Instantiate(prefab, new Vector3(p.x, p.y, 0f), Quaternion.identity, container);
        spawnCounter++;
        go.name = $"{prefab.name}_{spawnCounter}";

        crates.Add(go);
        CrateSpawned?.Invoke(go);
        return true;
    }

    /// <summary>Hapus semua crate yang masih hidup.</summary>
    [ContextMenu("Clear All")]
    public void ClearAll()
    {
        foreach (GameObject c in crates)
        {
            if (c != null) Destroy(c);
        }
        crates.Clear();
    }

    // ===================== GOLDEN =====================

    /// <summary>Pilih prefab: golden kalau dipaksa, atau lolos peluang Golden Chance.</summary>
    private GameObject PickPrefab(bool forceGolden, out bool golden)
    {
        golden = false;
        if (goldenCratePrefab == null) return cratePrefab;

        if (forceGolden || rng.NextDouble() < goldenChance)
        {
            golden = true;
            return goldenCratePrefab;
        }

        return cratePrefab;
    }

    // ===================== PENEMPATAN =====================

    private bool CanSpawn()
    {
        if (!Application.isPlaying) return false;
        if (cratePrefab == null) return false;
        return MapReady();
    }

    /// <summary>
    /// Map siap kalau Map_Bounds sudah menghitung batas (IsReady), yaitu setelah generator tanah yang
    /// dipakai Map_Bounds (Ground_Generator_Zone atau Ground_Generator) selesai generate.
    /// Tidak lagi mencari Ground_Generator sendiri, jadi tidak tersangkut kalau ada generator lama yang tidak aktif di scene.
    /// </summary>
    private static bool MapReady()
    {
        Map_Bounds mb = Map_Bounds.Instance;
        if (mb == null || !mb.IsReady) return false;
        return mb.WalkRect.width > 0f && mb.WalkRect.height > 0f;
    }

    private bool TryFindPoint(bool offscreenOnly, out Vector2 point)
    {
        point = default;

        Map_Bounds mb = Map_Bounds.Instance;
        if (mb == null) return false;

        Rect walk = mb.WalkRect;
        Rect area = Rect.MinMaxRect(walk.xMin + edgeMargin, walk.yMin + edgeMargin,
                                    walk.xMax - edgeMargin, walk.yMax - edgeMargin);
        if (area.width <= 0f || area.height <= 0f) area = walk; // map terlalu kecil untuk margin

        Transform pl = GetPlayer();

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            Vector2 p = new Vector2(
                area.xMin + (float)rng.NextDouble() * area.width,
                area.yMin + (float)rng.NextDouble() * area.height);

            if (!mb.Contains(p)) continue;
            if (offscreenOnly && IsOnScreen(p)) continue;
            if (pl != null && Vector2.Distance(p, pl.position) < minPlayerDistance) continue;
            if (TooCloseToCrate(p)) continue;

            point = p;
            return true;
        }

        return false;
    }

    private bool TooCloseToCrate(Vector2 p)
    {
        float minSqr = minCrateDistance * minCrateDistance;
        foreach (GameObject c in crates)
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
        if (cam == null) return false; // tanpa kamera, anggap di luar layar

        float halfH = cam.orthographicSize + offscreenMargin;
        float halfW = cam.orthographicSize * cam.aspect + offscreenMargin;
        Vector3 c = cam.transform.position;

        return Mathf.Abs(p.x - c.x) < halfW && Mathf.Abs(p.y - c.y) < halfH;
    }

    private Transform GetPlayer()
    {
        if (player != null) return player;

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

    private void Prune()
    {
        crates.RemoveAll(c => c == null);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || Map_Bounds.Instance == null) return;

        Rect walk = Map_Bounds.Instance.WalkRect;
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.9f);
        Vector2 size = new Vector2(Mathf.Max(0f, walk.width - 2f * edgeMargin), Mathf.Max(0f, walk.height - 2f * edgeMargin));
        Gizmos.DrawWireCube(walk.center, size);

        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.6f);
        foreach (GameObject c in crates)
        {
            if (c != null) Gizmos.DrawWireSphere(c.transform.position, minCrateDistance * 0.5f);
        }
    }
#endif
}