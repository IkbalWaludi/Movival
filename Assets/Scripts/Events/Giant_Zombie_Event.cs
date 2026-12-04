using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Event Giant Zombie (v3.5.28). Dipanggil Special_Event_Manager (komponen di GameObject yang sama).
/// - Ruangan event tidak diisi zombie biasa dan crate biasa (dimatikan lewat Special_Event_Manager.BlocksSpawns di spawner).
/// - Spawn SATU zombie raksasa di titik darat pulau. Prefab boleh sama dengan zombie biasa (pengali skala / health / damage / speed).
///   Zombie dibuat di bawah parent nonaktif lalu diaktifkan setelah field diatur, karena Zombie_Controller (speed) dan
///   Zombie_Health (CurrentHealth) membaca field-nya di Awake. Dengan begitu script lama tidak perlu diubah.
/// - Saat Zombie_Health.Died: muncul Crate Count crate (Crate Prefab) tersebar di darat pulau dengan jarak aman antar-crate dan
///   dari tepi / air. Crate memakai prefab biasa, jadi Crate_Interaction dan Crate_Loot bekerja normal.
/// - Giant dihitung sebagai 1 kill oleh Run_Manager dan memberi Exp Reward lewat Zombie_Health.AnyDied (perilaku normal).
/// - Meninggalkan ruangan = semua objek event dihapus langsung (bukan kill, tanpa EXP).
/// </summary>
[DisallowMultipleComponent]
public class Giant_Zombie_Event : MonoBehaviour
{
    [Header("Giant Zombie")]
    [Tooltip("Prefab zombie untuk giant. Kosong = pakai Zombie Prefabs[0] dari Zombie_Spawner di scene.")]
    public GameObject giantPrefab;
    [Tooltip("Pengali ukuran (localScale prefab x nilai ini). Health bar, collider, dan sorting ikut membesar.")]
    [Min(1f)] public float scaleMultiplier = 2f;
    [Tooltip("Pengali Zombie_Health.maxHealth prefab. Dipakai kalau Use Fixed Max Health mati.")]
    [Min(0.1f)] public float healthMultiplier = 10f;
    [Tooltip("Aktif = pakai Max Health di bawah, mengabaikan Health Multiplier.")]
    public bool useFixedMaxHealth = false;
    [Min(1)] public int maxHealth = 300;
    [Tooltip("Pengali Zombie_Controller.attackDamage prefab.")]
    [Min(0.1f)] public float damageMultiplier = 2f;
    [Tooltip("Pengali Zombie_Controller.moveSpeed prefab.")]
    [Min(0.1f)] public float moveSpeedMultiplier = 0.8f;
    [Tooltip("Pengali Zombie_Controller.attackRange prefab (badan lebih besar = jangkauan lebih jauh).")]
    [Min(0.1f)] public float attackRangeMultiplier = 1.5f;
    [Tooltip("EXP yang didapat player saat giant mati.")]
    [Min(0)] public int expReward = 100;
    [Tooltip("Health bar giant selalu tampil (tidak disembunyikan saat penuh).")]
    public bool alwaysShowHealthBar = true;

    [Header("Penempatan Giant")]
    [Tooltip("Jarak minimal dari tepi pulau ke dalam (sel).")]
    [Min(0.5f)] public float islandEdgeInset = 2.5f;
    [Tooltip("Jarak minimal dari player saat giant muncul (unit).")]
    [Min(0f)] public float minPlayerDistance = 8f;
    [Min(1)] public int maxAttempts = 60;

    [Header("Hadiah Crate (saat giant mati)")]
    [Tooltip("Prefab crate. Kosong = pakai Crate Prefab dari Crate_Spawner di scene.")]
    public GameObject cratePrefab;
    [Min(0)] public int crateCount = 20;
    [Tooltip("Jarak minimal dari tepi pulau ke dalam (sel).")]
    [Min(0.5f)] public float crateEdgeInset = 2f;
    [Tooltip("Jarak minimal antar-crate (unit). Kalau pulau terlalu kecil, jarak dikecilkan bertahap sampai batas bawah.")]
    [Min(0.5f)] public float minCrateDistance = 2f;
    [Tooltip("Batas bawah jarak antar-crate saat dikecilkan (unit).")]
    [Min(0.5f)] public float minCrateDistanceFloor = 1.1f;
    [Tooltip("Pengali pengecilan jarak tiap kali satu putaran percobaan gagal.")]
    [Range(0.5f, 0.99f)] public float spacingShrink = 0.85f;
    [Tooltip("Jarak minimal crate dari player (unit).")]
    [Min(0f)] public float minCratePlayerDistance = 1.5f;
    [Tooltip("Percobaan per putaran jarak.")]
    [Min(1)] public int attemptsPerStep = 40;

    [Header("Efek Muncul Crate")]
    [Tooltip("Lama animasi pop (scale 0 ke 1 dengan overshoot), detik. Memakai waktu unscaled.")]
    [Min(0.05f)] public float popTime = 0.3f;
    [Tooltip("Jeda antar crate yang muncul berurutan (detik).")]
    [Min(0f)] public float staggerTime = 0.06f;

    /// <summary>True kalau giant sudah muncul dan belum mati.</summary>
    public bool GiantAlive { get { return giantHealth != null && !giantHealth.IsDead; } }

    GameObject holder;      // parent nonaktif untuk mengatur field sebelum Awake
    GameObject container;   // induk giant + crate hadiah (dihapus saat ruangan ditinggalkan)
    Zombie_Health giantHealth;
    System.Action onDefeated;
    Island_Room_Manager.RoomInfo room;

    void OnValidate()
    {
        if (minCrateDistanceFloor > minCrateDistance) minCrateDistanceFloor = minCrateDistance;
    }

    void OnDestroy()
    {
        End();
    }

    // ===================== API =====================

    /// <summary>Mulai event di ruangan ini. Mengembalikan false kalau gagal (prefab kosong, generator belum siap).</summary>
    public bool Begin(Island_Room_Manager.RoomInfo r, System.Action defeated)
    {
        End();

        Island_Room_Manager mgr = Island_Room_Manager.Instance;
        if (mgr == null || mgr.Zone == null || !mgr.Zone.HasGenerated) return false;

        GameObject prefab = giantPrefab != null ? giantPrefab : FallbackZombiePrefab();
        if (prefab == null)
        {
            Debug.LogWarning("[Giant_Zombie_Event] Giant Prefab kosong dan Zombie_Spawner tidak punya prefab.", this);
            return false;
        }

        room = r;
        onDefeated = defeated;

        System.Random rng = Island_Room_Manager.MakeRng(r, Special_Event_Manager.SaltGiantPos);
        Vector2 pos = FindGiantPoint(mgr, r, rng);

        EnsureHolder();
        container = new GameObject("Special_Event_Giant");

        // Instantiate di bawah parent NONAKTIF: Awake belum jalan, jadi field bisa diatur dulu.
        GameObject go = Instantiate(prefab, new Vector3(pos.x, pos.y, prefab.transform.position.z), Quaternion.identity, holder.transform);
        go.name = "Giant_Zombie";
        go.transform.localScale = prefab.transform.localScale * scaleMultiplier;

        Zombie_Health zh = go.GetComponent<Zombie_Health>();
        Zombie_Controller zc = go.GetComponent<Zombie_Controller>();

        if (zh != null)
        {
            zh.maxHealth = useFixedMaxHealth ? Mathf.Max(1, maxHealth) : Mathf.Max(1, Mathf.RoundToInt(zh.maxHealth * healthMultiplier));
            zh.expReward = expReward;
            if (alwaysShowHealthBar) zh.hideBarWhenFull = false;
        }
        else
        {
            Debug.LogWarning("[Giant_Zombie_Event] Prefab tidak punya Zombie_Health: giant tidak bisa mati / memberi hadiah.", this);
        }

        if (zc != null)
        {
            zc.moveSpeed *= moveSpeedMultiplier;
            zc.attackDamage = Mathf.Max(1, Mathf.RoundToInt(zc.attackDamage * damageMultiplier));
            zc.attackRange *= attackRangeMultiplier;
            zc.target = mgr.Player;
        }

        // Aktifkan: pindah ke container aktif (Awake / OnEnable / Start jalan dengan field baru).
        go.transform.SetParent(container.transform, true);

        giantHealth = zh;
        if (zh != null) zh.Died += OnGiantDied;

        Debug.Log("[Giant_Zombie_Event] Giant Zombie muncul di " + pos + " (HP " + (zh != null ? zh.maxHealth : 0) + ").", this);
        return true;
    }

    /// <summary>Hapus semua objek event (giant + crate hadiah). Langsung Destroy: bukan kill, tanpa EXP.</summary>
    public void End()
    {
        StopAllCoroutines();
        if (giantHealth != null) giantHealth.Died -= OnGiantDied;
        giantHealth = null;
        onDefeated = null;
        if (container != null) Destroy(container);
        container = null;
    }

    // ===================== GIANT MATI =====================

    void OnGiantDied()
    {
        if (giantHealth != null) giantHealth.Died -= OnGiantDied;

        System.Action cb = onDefeated;
        onDefeated = null;
        if (cb != null) cb();

        StartCoroutine(CrateRewardRoutine());
    }

    IEnumerator CrateRewardRoutine()
    {
        GameObject prefab = cratePrefab != null ? cratePrefab : FallbackCratePrefab();
        if (prefab == null)
        {
            Debug.LogWarning("[Giant_Zombie_Event] Crate Prefab kosong dan Crate_Spawner tidak punya prefab. Tidak ada hadiah.", this);
            yield break;
        }

        Island_Room_Manager mgr = Island_Room_Manager.Instance;
        if (mgr == null || container == null) yield break;

        System.Random rng = Island_Room_Manager.MakeRng(room, Special_Event_Manager.SaltGiantCrates);
        List<Vector2> points = PlanCratePoints(mgr, rng);

        for (int i = 0; i < points.Count; i++)
        {
            if (container == null) yield break;

            GameObject c = Instantiate(prefab, new Vector3(points[i].x, points[i].y, 0f), Quaternion.identity, container.transform);
            c.name = prefab.name + "_Giant_" + (i + 1);

            Vector3 baseScale = c.transform.localScale;
            c.transform.localScale = Vector3.zero;
            StartCoroutine(Pop(c, baseScale));

            if (staggerTime > 0f) yield return new WaitForSecondsRealtime(staggerTime);
        }
    }

    // Pop sederhana: scale 0 -> 1 dengan overshoot (ease-out-back). Waktu unscaled.
    IEnumerator Pop(GameObject go, Vector3 baseScale)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;

        float t = 0f;
        float dur = Mathf.Max(0.05f, popTime);
        while (t < dur)
        {
            if (go == null) yield break;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            float s = 1f + c3 * Mathf.Pow(k - 1f, 3f) + c1 * Mathf.Pow(k - 1f, 2f);
            go.transform.localScale = baseScale * Mathf.Max(0f, s);
            yield return null;
        }
        if (go != null) go.transform.localScale = baseScale;
    }

    // ===================== PENEMPATAN =====================

    Vector2 FindGiantPoint(Island_Room_Manager mgr, Island_Room_Manager.RoomInfo r, System.Random rng)
    {
        Ground_Generator_Zone zone = mgr.Zone;
        Map_Bounds mb = Map_Bounds.Instance;
        Transform pl = mgr.Player;

        for (int i = 0; i < maxAttempts; i++)
        {
            Vector2 p;
            if (!zone.TryGetIslandPoint(r.island.regionX, r.island.regionY, rng, islandEdgeInset, out p)) continue;
            if (mb != null && !mb.IsDryLand(p)) continue;
            if (pl != null && Vector2.Distance(p, pl.position) < minPlayerDistance) continue;
            return p;
        }

        // Cadangan: pusat pulau.
        return r.island.centerWorld;
    }

    List<Vector2> PlanCratePoints(Island_Room_Manager mgr, System.Random rng)
    {
        List<Vector2> result = new List<Vector2>();
        Ground_Generator_Zone zone = mgr.Zone;
        Map_Bounds mb = Map_Bounds.Instance;
        Transform pl = mgr.Player;

        float spacing = minCrateDistance;
        int guard = 0;

        while (result.Count < crateCount && guard < 5000)
        {
            bool placed = false;
            for (int a = 0; a < attemptsPerStep; a++)
            {
                guard++;
                Vector2 p;
                if (!zone.TryGetIslandPoint(room.island.regionX, room.island.regionY, rng, crateEdgeInset, out p)) continue;
                if (mb != null && !mb.IsDryLand(p)) continue;
                if (pl != null && Vector2.Distance(p, pl.position) < minCratePlayerDistance) continue;
                if (TooClose(result, p, spacing)) continue;

                result.Add(p);
                placed = true;
                break;
            }

            if (placed) continue;

            // Tidak ada tempat dengan jarak ini: kecilkan jarak bertahap sampai batas bawah, lalu menyerah.
            if (spacing <= minCrateDistanceFloor + 0.001f) break;
            spacing = Mathf.Max(minCrateDistanceFloor, spacing * spacingShrink);
        }

        Debug.Log("[Giant_Zombie_Event] Crate hadiah: " + result.Count + "/" + crateCount + " (jarak akhir " + spacing.ToString("0.##") + ").", this);
        return result;
    }

    static bool TooClose(List<Vector2> list, Vector2 p, float spacing)
    {
        float sqr = spacing * spacing;
        for (int i = 0; i < list.Count; i++)
            if ((list[i] - p).sqrMagnitude < sqr) return true;
        return false;
    }

    // ===================== HELPER =====================

    void EnsureHolder()
    {
        if (holder != null) return;
        holder = new GameObject("Giant_Spawn_Holder");
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);
    }

    static GameObject FallbackZombiePrefab()
    {
        Zombie_Spawner zs = FindFirstObjectByType<Zombie_Spawner>();
        if (zs == null || zs.zombiePrefabs == null) return null;
        for (int i = 0; i < zs.zombiePrefabs.Length; i++)
            if (zs.zombiePrefabs[i] != null) return zs.zombiePrefabs[i];
        return null;
    }

    static GameObject FallbackCratePrefab()
    {
        Crate_Spawner cs = FindFirstObjectByType<Crate_Spawner>();
        return cs != null ? cs.cratePrefab : null;
    }
}
