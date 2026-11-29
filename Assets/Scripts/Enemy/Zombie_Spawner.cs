using UnityEngine;

// Memunculkan zombie secara acak di sekitar player (di luar layar kamera).
// Pasang di GameObject kosong, isi Zombie Prefabs.
public class Zombie_Spawner : MonoBehaviour
{
    [Header("Prefab")]
    public GameObject[] zombiePrefabs;       // kalau lebih dari satu, dipilih acak

    [Header("Target")]
    public Transform player;                 // kosong = dicari lewat Tag
    public string playerTag = "Player";

    [Header("Waktu & jumlah")]
    public float spawnInterval = 3f;
    public float intervalRandom = 1f;        // +/- acak supaya tidak monoton
    public int spawnPerTick = 1;
    public int initialCount = 3;             // langsung muncul saat game mulai
    public int maxAlive = 12;                // batas zombie hidup bersamaan
    public float maxAliveGrowthPerMinute = 2f;   // batas naik tiap menit (0 = tetap)

    [Header("Posisi spawn")]
    public float minDistance = 8f;           // jarak minimum dari player
    public float maxDistance = 12f;
    public bool spawnOutsideCamera = true;   // paksa muncul di luar layar
    public float cameraMargin = 1.5f;
    public bool limitToArea = false;         // batasi dalam area (mis. ukuran tanah)
    public Vector2 areaMin = new Vector2(-50f, -50f);
    public Vector2 areaMax = new Vector2(50f, 50f);
    public Transform[] spawnPoints;          // kalau diisi, spawn hanya di titik-titik ini
    public Transform container;              // induk hasil spawn (opsional, biar Hierarchy rapi)
    public int maxTries = 10;

    int alive;
    float timer;
    float findTimer;

    void Start()
    {
        ResolvePlayer();
        for (int i = 0; i < initialCount; i++) TrySpawn();
        ResetTimer();
    }

    void Update()
    {
        if (player == null)
        {
            findTimer -= Time.deltaTime;
            if (findTimer <= 0f) { findTimer = 0.5f; ResolvePlayer(); }
            return;
        }

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        ResetTimer();

        for (int i = 0; i < spawnPerTick; i++)
            if (!TrySpawn()) break;
    }

    void ResolvePlayer()
    {
        if (player != null || string.IsNullOrEmpty(playerTag)) return;
        var go = GameObject.FindGameObjectWithTag(playerTag);
        if (go != null) player = go.transform;
    }

    void ResetTimer()
    {
        timer = Mathf.Max(0.2f, spawnInterval + Random.Range(-intervalRandom, intervalRandom));
    }

    int CurrentMax()
    {
        return maxAlive + Mathf.FloorToInt(Time.timeSinceLevelLoad / 60f * maxAliveGrowthPerMinute);
    }

    bool TrySpawn()
    {
        if (zombiePrefabs == null || zombiePrefabs.Length == 0) return false;
        if (alive >= CurrentMax()) return false;

        Vector2 pos;
        if (!TryGetSpawnPosition(out pos)) return false;

        var prefab = zombiePrefabs[Random.Range(0, zombiePrefabs.Length)];
        if (prefab == null) return false;

        var go = Instantiate(prefab, new Vector3(pos.x, pos.y, prefab.transform.position.z), Quaternion.identity, container);
        var z = go.GetComponent<Zombie_Controller>();
        if (z != null)
        {
            z.target = player;
            z.Gone += OnZombieGone;
        }
        alive++;
        return true;
    }

    void OnZombieGone(Zombie_Controller z)
    {
        alive = Mathf.Max(0, alive - 1);
    }

    bool TryGetSpawnPosition(out Vector2 pos)
    {
        pos = Vector2.zero;

        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            var p = spawnPoints[Random.Range(0, spawnPoints.Length)];
            if (p == null) return false;
            pos = p.position;
            return true;
        }

        if (player == null) return false;

        float minD = minDistance;
        if (spawnOutsideCamera) minD = Mathf.Max(minD, CameraRadius() + cameraMargin);
        float maxD = Mathf.Max(maxDistance, minD + 1f);

        for (int i = 0; i < maxTries; i++)
        {
            float ang = Random.value * Mathf.PI * 2f;
            float d = Random.Range(minD, maxD);
            Vector2 c = (Vector2)player.position + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * d;
            if (limitToArea && (c.x < areaMin.x || c.x > areaMax.x || c.y < areaMin.y || c.y > areaMax.y))
                continue;
            pos = c;
            return true;
        }
        return false;
    }

    float CameraRadius()
    {
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return 0f;
        float h = cam.orthographicSize;
        float w = h * cam.aspect;
        return Mathf.Sqrt(w * w + h * h);   // jarak dari tengah layar ke sudut
    }

    [ContextMenu("Test: spawn 1 zombie")]
    void TestSpawn() { ResolvePlayer(); TrySpawn(); }

    void OnDrawGizmosSelected()
    {
        if (player == null) return;
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(player.position, minDistance);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(player.position, maxDistance);
        if (limitToArea)
        {
            Gizmos.color = Color.cyan;
            Vector3 c = (areaMin + areaMax) / 2f;
            Vector3 s = areaMax - areaMin;
            Gizmos.DrawWireCube(c, s);
        }
    }
}