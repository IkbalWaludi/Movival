using System.Collections;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Batas map. Mendukung Ground_Generator (map berbatas) DAN Ground_Generator_Zone (map INFINITE).
/// Tempelkan di GameObject kosong (misalnya "MapBounds"). Hanya boleh ada satu di scene.
///
/// MODE INFINITE (otomatis kalau Source = GroundGenerator dan yang dipakai Ground_Generator_Zone):
/// - Tidak ada batas map. Player boleh berjalan ke mana saja, hanya air yang memblokir.
/// - GroundRect / WalkRect = persegi dari chunk yang sedang dimuat (bergerak mengikuti player, diperbarui
///   tiap chunk dimuat/dibuang). Script lama yang memakai WalkRect (Map_Bounds_Clamp, Crate_Spawner)
///   tetap jalan: persegi ini selalu mengelilingi player dengan margin beberapa chunk.
/// - IsOutsideWalkArea selalu false, jadi player tidak pernah berhenti karena "tepi map".
/// - RandomPoint() menghindari air. Untuk spawner ada juga TryGetLandPointAround().
///
/// BATAS KAMERA (v3.5.18, mode ROOM):
/// - CameraRect = batas yang dipakai kamera (lewat Map_Bounds_CameraLink). Defaultnya sama dengan GroundRect.
/// - Island_Room_Manager memanggil SetCameraRect(persegi ruangan), jadi kamera berhenti di tepi ruangan sementara
///   WalkRect (batas jalan player) tetap persegi chunk: player bebas berjalan keluar layar lewat jalan.
/// - ClearCameraRect() mengembalikan CameraRect ke GroundRect.
///
/// Blokir Air:
/// - IsWater(posisi)                    : apakah titik dunia sudah melewati garis pantai (transisi pasir -> air).
/// - ResolveMove(dari, delta, out blok) : hitung posisi akhir setelah gerak, tidak menembus air
///                                        (bisa menyusuri pantai kalau Slide Along Water aktif).
///                                        'blok' = true kalau pemain praktis berhenti total.
///
/// Batas otomatis diperbarui setiap generator selesai generate dan setiap chunk berubah.
/// </summary>
[DefaultExecutionOrder(-100)]
public class Map_Bounds : MonoBehaviour
{
    public static Map_Bounds Instance { get; private set; }

    // Urutan nilai dijaga supaya komponen lama di scene tidak berubah sumbernya secara diam-diam
    public enum Source { FromTilemap = 0, Manual = 1, GroundGenerator = 2 }

    [Header("Sumber Batas")]
    [Tooltip("GroundGenerator (disarankan): ukuran dari Ground_Generator atau Ground_Generator_Zone.\n" +
             "FromTilemap: dari isi Tilemap. Manual: pakai angka di bawah.")]
    public Source source = Source.GroundGenerator;
    [Tooltip("Ground_Generator_Zone yang dipakai. Kosong = dicari otomatis di scene (diutamakan dibanding Ground_Generator).")]
    public Ground_Generator_Zone zoneGenerator;
    [Tooltip("Ground_Generator (versi lama) yang dipakai. Hanya dipakai kalau Zone Generator kosong. Kosong = dicari otomatis.")]
    public Ground_Generator groundGenerator;
    [Tooltip("Hanya untuk Source = FromTilemap. Kosong = Tilemap pertama di scene.")]
    public Tilemap groundTilemap;

    [Header("Manual (Source = Manual, atau cadangan kalau sumber belum siap)")]
    public Vector2 manualCenter = Vector2.zero;
    public Vector2 manualSize = new Vector2(30f, 20f);

    [Header("Area Jalan")]
    [Tooltip("Batas jalan ditarik ke dalam dari tepi tanah (unit). Di mode infinite ini hanya berlaku untuk persegi chunk yang dimuat.")]
    [Min(0f)] public float walkInset = 1f;

    [Header("Blokir Air")]
    [Tooltip("Player tidak boleh masuk sel air (butuh Ground_Generator_Zone dengan Enable Water).")]
    public bool blockWater = true;
    [Tooltip("Batas air = garis pantai yang terlihat (transisi pasir -> air). Nilai ini adalah alpha air di titik player: " +
             "0.5 = tepat di garis pantai. Turunkan (mis. 0.3) kalau mau berhenti sedikit lebih awal di pasir, " +
             "naikkan (mis. 0.7) kalau boleh masuk sedikit ke air dangkal.")]
    [Range(0.05f, 0.95f)] public float waterBlockAlpha = 0.5f;
    [Tooltip("Geser titik cek dari posisi transform player (unit). Isi kalau pivot sprite di tengah badan, " +
             "mis. (0, -0.3) supaya yang dicek adalah kaki. 0 = posisi transform.")]
    public Vector2 waterCheckOffset = Vector2.zero;
    [Tooltip("Player juga berhenti saat mencapai tepi Walk Rect (batas map). TIDAK berlaku di mode infinite.")]
    public bool blockMapBounds = true;
    [Tooltip("Kalau player menabrak air secara miring, ia menyusuri pantai (satu sumbu tetap jalan). " +
             "Kalau mati, player langsung berhenti di semua arah menuju air.")]
    public bool slideAlongWater = true;
    [Tooltip("Gerak dianggap 'berhenti/terblokir' kalau hanya tersisa kurang dari porsi ini dari gerak yang diminta (0..1).")]
    [Range(0.05f, 0.9f)] public float blockedRatio = 0.3f;

    [Header("Spawn di Darat (mode infinite)")]
    [Tooltip("Titik spawn dianggap darat kalau alpha air di titik itu kurang dari nilai ini. Kecil = menjauh dari pantai.")]
    [Range(0f, 0.5f)] public float landMaxWaterAlpha = 0.05f;
    [Tooltip("Jumlah percobaan mencari titik darat acak.")]
    [Range(5, 100)] public int landSearchAttempts = 30;

    [Header("Gizmo")]
    [Tooltip("Gambar sel air di Scene view saat Play (biru), di sekitar kamera.")]
    public bool drawWaterGizmo = true;
    [Tooltip("Radius area gizmo air di sekitar kamera (sel).")]
    [Range(4, 40)] public int gizmoRadiusCells = 16;

    // ===== Info dari luar =====
    public bool IsReady { get; private set; }
    public Rect GroundRect { get; private set; }
    public Rect WalkRect { get; private set; }

    /// <summary>
    /// Batas yang dipakai kamera (Map_Bounds_CameraLink). Sama dengan GroundRect kecuali ada SetCameraRect
    /// (mode ROOM: persegi ruangan). Tidak memengaruhi gerak player (WalkRect tetap).
    /// </summary>
    public Rect CameraRect { get { return hasCameraRect ? cameraRect : GroundRect; } }

    /// <summary>True kalau batas kamera sedang diganti lewat SetCameraRect.</summary>
    public bool HasCameraRectOverride { get { return hasCameraRect; } }

    /// <summary>True kalau memakai Ground_Generator_Zone (map tanpa batas). Tidak ada batas map, hanya air.</summary>
    public bool IsInfinite
    {
        get { return source == Source.GroundGenerator && zone != null && zone.IsInfinite; }
    }

    /// <summary>Dipanggil setiap batas selesai dihitung (tanah jadi, chunk berubah, atau Refresh()).</summary>
    public event System.Action BoundsChanged;

    /// <summary>Dipanggil saat batas kamera diganti (SetCameraRect) atau dikembalikan (ClearCameraRect).</summary>
    public event System.Action CameraRectChanged;

    // Generator yang sedang didengarkan (salah satu saja yang terisi)
    private Ground_Generator_Zone zone;
    private Ground_Generator gen;

    // Generator zona untuk data air (dicari terlepas dari Source)
    private Ground_Generator_Zone waterZone;

    // Hasil pencarian otomatis
    private Ground_Generator_Zone cachedZone;
    private Ground_Generator cachedGen;

    // Batas kamera terpisah (mode ROOM)
    private bool hasCameraRect;
    private Rect cameraRect;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[Map_Bounds] Ada lebih dari satu Map_Bounds di scene. Yang ini diabaikan.", this);
            enabled = false;
            return;
        }
        Instance = this;

        // Generator zona untuk data air
        Resolve(out waterZone, out _);

        if (source == Source.GroundGenerator)
        {
            Resolve(out zone, out gen);

            if (zone != null)
            {
                zone.Generated += OnGroundGenerated;
                zone.ChunksChanged += OnGroundGenerated;
            }
            else if (gen != null) gen.Generated += OnGroundGenerated;
            else Debug.LogWarning("[Map_Bounds] Ground_Generator_Zone / Ground_Generator tidak ditemukan di scene. Memakai ukuran manual.", this);
        }
    }

    private IEnumerator Start()
    {
        if (!enabled) yield break;

        if (source == Source.Manual)
        {
            Refresh();
            yield break;
        }

        if (source == Source.GroundGenerator)
        {
            // Tanah mungkin sudah jadi sebelum Start ini; kalau belum, event Generated akan memanggil Refresh()
            if (GeneratorReady()) Refresh();

            for (int i = 0; i < 60 && !IsReady; i++) yield return null;

            if (!IsReady)
            {
                Debug.LogWarning("[Map_Bounds] Tanah belum digenerate. Memakai ukuran manual sementara; " +
                                 "akan diperbarui otomatis setelah generator selesai.", this);
                Refresh();
            }
            yield break;
        }

        // Source.FromTilemap: tunggu tanah jadi
        for (int i = 0; i < 60; i++)
        {
            yield return null;
            if (TryGetTilemapRect(out _))
            {
                Refresh();
                yield break;
            }
        }

        Debug.LogWarning("[Map_Bounds] Tilemap tanah tidak ditemukan. Memakai ukuran manual.", this);
        Refresh();
    }

    private void OnDestroy()
    {
        if (zone != null)
        {
            zone.Generated -= OnGroundGenerated;
            zone.ChunksChanged -= OnGroundGenerated;
        }
        if (gen != null) gen.Generated -= OnGroundGenerated;
        if (Instance == this) Instance = null;
        BoundsChanged = null;
        CameraRectChanged = null;
    }

    private void OnGroundGenerated()
    {
        Refresh();
    }

    /// <summary>Hitung ulang batas. Otomatis dipanggil saat generator selesai generate / chunk berubah.</summary>
    public void Refresh()
    {
        Rect ground;
        if (!TryGetSourceRect(out ground)) ground = ManualRect();

        GroundRect = ground;
        WalkRect = Inset(ground, walkInset);
        IsReady = true;
        BoundsChanged?.Invoke();
    }

    // ===== Batas kamera (mode ROOM) =====

    /// <summary>
    /// Ganti batas kamera dengan persegi r (posisi dunia). Hanya memengaruhi kamera (CameraRect),
    /// tidak WalkRect / GroundRect, jadi player tetap bebas berjalan di luar persegi ini.
    /// </summary>
    public void SetCameraRect(Rect r)
    {
        hasCameraRect = true;
        cameraRect = r;
        CameraRectChanged?.Invoke();
    }

    /// <summary>Kembalikan batas kamera ke GroundRect.</summary>
    public void ClearCameraRect()
    {
        if (!hasCameraRect) return;
        hasCameraRect = false;
        CameraRectChanged?.Invoke();
    }

    // ===== Fungsi bantu (bisa dipanggil dari script lain) =====

    /// <summary>Apakah titik ada di dalam area jalan (di mode infinite: di dalam persegi chunk yang dimuat).</summary>
    public bool Contains(Vector2 p)
    {
        Rect r = IsReady ? WalkRect : Inset(PreviewRect(), walkInset);
        return p.x >= r.xMin && p.x <= r.xMax && p.y >= r.yMin && p.y <= r.yMax;
    }

    /// <summary>Geser titik ke tepi terdekat kalau berada di luar area jalan.</summary>
    public Vector2 ClampPoint(Vector2 p)
    {
        if (!IsReady) return p;
        Rect r = WalkRect;
        return new Vector2(Mathf.Clamp(p.x, r.xMin, r.xMax), Mathf.Clamp(p.y, r.yMin, r.yMax));
    }

    /// <summary>
    /// Titik acak di dalam area jalan. Di mode infinite titik dicoba beberapa kali supaya jatuh di darat
    /// (bukan air / pantai dangkal).
    /// </summary>
    public Vector2 RandomPoint()
    {
        Rect r = IsReady ? WalkRect : Inset(PreviewRect(), walkInset);
        Vector2 p = new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax));

        if (!IsInfinite || !ZoneHasWater()) return p;

        for (int i = 0; i < landSearchAttempts; i++)
        {
            if (IsDryLand(p)) return p;
            p = new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax));
        }
        return p;
    }

    /// <summary>
    /// Cari titik darat acak di cincin antara minDist dan maxDist dari center (cocok untuk spawn zombie / crate
    /// di sekitar player di map infinite). False kalau semua percobaan jatuh di air.
    /// </summary>
    public bool TryGetLandPointAround(Vector2 center, float minDist, float maxDist, out Vector2 point)
    {
        float lo = Mathf.Max(0f, Mathf.Min(minDist, maxDist));
        float hi = Mathf.Max(lo + 0.01f, maxDist);

        for (int i = 0; i < landSearchAttempts; i++)
        {
            float ang = Random.value * Mathf.PI * 2f;
            float d = Mathf.Lerp(lo, hi, Mathf.Sqrt(Random.value));
            Vector2 p = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * d;

            if (IsDryLand(p))
            {
                point = p;
                return true;
            }
        }

        point = center;
        return false;
    }

    /// <summary>True kalau titik berupa darat kering (bukan air dan tidak di pantai dangkal). True kalau tidak ada air.</summary>
    public bool IsDryLand(Vector2 p)
    {
        if (!ZoneHasWater()) return true;
        return waterZone.WaterAlphaAtWorld(p) < landMaxWaterAlpha;
    }

    // ===== Air =====

    private bool ZoneHasWater()
    {
        if (waterZone == null) Resolve(out waterZone, out _); // generator mungkin baru muncul
        return waterZone != null && waterZone.HasGenerated && waterZone.HasWater;
    }

    /// <summary>True kalau ada zona air yang sudah digenerate dan Block Water aktif.</summary>
    public bool HasActiveWater()
    {
        if (!blockWater) return false;
        return ZoneHasWater();
    }

    /// <summary>
    /// Apakah titik dunia (posisi transform player + Water Check Offset) sudah melewati garis pantai (transisi pasir -> air).
    /// Selalu false kalau Block Water mati atau tidak ada air.
    /// </summary>
    public bool IsWater(Vector2 worldPos)
    {
        if (!HasActiveWater()) return false;
        return WaterAtPoint(worldPos + waterCheckOffset);
    }

    /// <summary>
    /// True kalau titik (posisi transform player) di luar Walk Rect. Selalu false kalau Block Map Bounds mati,
    /// dan selalu false di mode infinite (map tanpa batas).
    /// </summary>
    public bool IsOutsideWalkArea(Vector2 p)
    {
        if (IsInfinite) return false;
        if (!blockMapBounds || !IsReady) return false;

        const float tol = 0.01f; // toleransi kecil supaya player yang tepat di tepi tidak dianggap di luar
        Rect r = WalkRect;
        return p.x < r.xMin - tol || p.x > r.xMax + tol || p.y < r.yMin - tol || p.y > r.yMax + tol;
    }

    /// <summary>True kalau titik tidak boleh dipijak: di air (lewat garis pantai) atau di luar batas map.</summary>
    public bool IsBlockedAt(Vector2 p)
    {
        return IsOutsideWalkArea(p) || IsWater(p);
    }

    /// <summary>
    /// Hitung posisi akhir setelah bergerak sejauh delta dari posisi 'from', tanpa masuk air dan tanpa keluar batas map.
    /// Gerak dipecah jadi langkah kecil supaya tidak menembus sel air walau lag.
    /// blocked = true kalau player praktis berhenti (gerak yang tersisa kurang dari Blocked Ratio dari yang diminta).
    /// Kalau posisi awal sudah di air (mis. spawn), gerak dibiarkan supaya player bisa keluar.
    /// </summary>
    public Vector2 ResolveMove(Vector2 from, Vector2 delta, out bool blocked)
    {
        blocked = false;

        float len = delta.magnitude;
        if (len < 1e-6f) return from + delta;

        bool boundsActive = !IsInfinite && blockMapBounds && IsReady;
        if (!HasActiveWater() && !boundsActive) return from + delta;
        if (IsBlockedAt(from)) return from + delta; // sudah di air / di luar batas: biarkan keluar

        int steps = Mathf.Clamp(Mathf.CeilToInt(len / 0.2f), 1, 25);
        Vector2 stepV = delta / steps;
        Vector2 pos = from;

        for (int i = 0; i < steps; i++)
        {
            Vector2 t = pos + stepV;
            if (!IsBlockedAt(t)) { pos = t; continue; }

            if (!slideAlongWater) break;

            // Menabrak air / tepi map: coba jalan di satu sumbu saja (menyusuri pantai / tepi)
            Vector2 tx = new Vector2(t.x, pos.y);
            Vector2 ty = new Vector2(pos.x, t.y);

            if (Mathf.Abs(stepV.x) > 1e-6f && !IsBlockedAt(tx)) pos = tx;
            else if (Mathf.Abs(stepV.y) > 1e-6f && !IsBlockedAt(ty)) pos = ty;
            else break;
        }

        float moved = (pos - from).magnitude;
        blocked = moved < len * blockedRatio;
        return pos;
    }

    /// <summary>Apakah titik dunia berada di air, menurut alpha air yang digambar generator (garis pantai halus).</summary>
    private bool WaterAtPoint(Vector2 p)
    {
        return waterZone.WaterAlphaAtWorld(p) >= waterBlockAlpha;
    }

    // ===== Perhitungan =====

    private bool GeneratorReady()
    {
        if (zone != null) return zone.HasGenerated;
        return gen != null && gen.HasGenerated;
    }

    private bool TryGetSourceRect(out Rect rect)
    {
        rect = default;

        switch (source)
        {
            case Source.GroundGenerator:
                if (zone != null && zone.HasGenerated)
                {
                    rect = zone.GroundWorldRect;
                    return true;
                }
                if (zone == null && gen != null && gen.HasGenerated)
                {
                    rect = gen.GroundWorldRect;
                    return true;
                }
                return false;

            case Source.FromTilemap:
                return TryGetTilemapRect(out rect);

            default:
                return false;
        }
    }

    /// <summary>
    /// Pilih generator: Zone Generator yang diisi, lalu Ground Generator yang diisi,
    /// lalu cari otomatis (Zone dulu, baru yang lama).
    /// </summary>
    private void Resolve(out Ground_Generator_Zone z, out Ground_Generator g)
    {
        z = null;
        g = null;

        if (zoneGenerator != null) { z = zoneGenerator; return; }
        if (groundGenerator != null) { g = groundGenerator; return; }

        if (cachedZone == null)
        {
#if UNITY_2023_1_OR_NEWER
            cachedZone = FindFirstObjectByType<Ground_Generator_Zone>();
#else
            cachedZone = FindObjectOfType<Ground_Generator_Zone>();
#endif
        }
        if (cachedZone != null) { z = cachedZone; return; }

        if (cachedGen == null)
        {
#if UNITY_2023_1_OR_NEWER
            cachedGen = FindFirstObjectByType<Ground_Generator>();
#else
            cachedGen = FindObjectOfType<Ground_Generator>();
#endif
        }
        g = cachedGen;
    }

    /// <summary>Persegi untuk preview / sebelum tanah siap: rencana tanah dari generator lama, atau manual.</summary>
    private Rect PreviewRect()
    {
        if (source == Source.GroundGenerator)
        {
            Resolve(out Ground_Generator_Zone z, out Ground_Generator g);

            // Generator zona infinite tidak punya rencana ukuran tetap: pakai manual sampai chunk pertama jadi
            if (z == null && g != null && g.TryGetPlannedRect(out Rect planned)) return planned;
        }
        return ManualRect();
    }

    private Rect ManualRect()
    {
        Vector2 size = new Vector2(Mathf.Max(0.1f, manualSize.x), Mathf.Max(0.1f, manualSize.y));
        return new Rect(manualCenter - size * 0.5f, size);
    }

    private static Rect Inset(Rect r, float inset)
    {
        float ix = Mathf.Min(inset, r.width * 0.49f);
        float iy = Mathf.Min(inset, r.height * 0.49f);
        return Rect.MinMaxRect(r.xMin + ix, r.yMin + iy, r.xMax - ix, r.yMax - iy);
    }

    private Tilemap FindTilemap()
    {
        if (groundTilemap != null) return groundTilemap;
#if UNITY_2023_1_OR_NEWER
        return FindFirstObjectByType<Tilemap>();
#else
        return FindObjectOfType<Tilemap>();
#endif
    }

    private bool TryGetTilemapRect(out Rect rect)
    {
        rect = default;

        Tilemap tm = FindTilemap();
        if (tm == null) return false;

        tm.CompressBounds();
        BoundsInt cb = tm.cellBounds;
        if (cb.size.x <= 0 || cb.size.y <= 0) return false;

        Vector3 a = tm.CellToWorld(new Vector3Int(cb.xMin, cb.yMin, 0));
        Vector3 b = tm.CellToWorld(new Vector3Int(cb.xMax, cb.yMax, 0));

        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    // ===== Gizmo: hijau = tanah yang dimuat, kuning = area jalan, cyan = batas kamera (mode ROOM),
    //              biru = air di sekitar kamera (saat Play) =====

    private void OnDrawGizmos()
    {
        Rect g = IsReady ? GroundRect : PreviewRect();
        Rect w = IsReady ? WalkRect : Inset(g, walkInset);

        Gizmos.color = Color.green;
        DrawRect(g);
        Gizmos.color = Color.yellow;
        DrawRect(w);

        if (hasCameraRect)
        {
            Gizmos.color = Color.cyan;
            DrawRect(cameraRect);
        }

        if (!drawWaterGizmo || !Application.isPlaying) return;
        if (waterZone == null || !waterZone.HasGenerated || !waterZone.HasWater) return;

        // Pusat gizmo: kamera kalau ada, kalau tidak tengah persegi tanah
        Vector2 center = Camera.main != null ? (Vector2)Camera.main.transform.position : g.center;

        // Ukuran sel dalam unit dunia, dihitung dari konversi dunia -> sel (tanpa perlu akses internal generator)
        Vector2 c0 = waterZone.WorldToCell(center);
        Vector2 cx = waterZone.WorldToCell(center + Vector2.right);
        Vector2 cy = waterZone.WorldToCell(center + Vector2.up);
        float perUnitX = cx.x - c0.x, perUnitY = cy.y - c0.y;
        if (Mathf.Abs(perUnitX) < 1e-5f || Mathf.Abs(perUnitY) < 1e-5f) return;

        float csx = 1f / perUnitX, csy = 1f / perUnitY;
        int baseX = Mathf.FloorToInt(c0.x), baseY = Mathf.FloorToInt(c0.y);
        int R = gizmoRadiusCells;

        Gizmos.color = new Color(0.2f, 0.5f, 1f, 0.35f);
        for (int y = baseY - R; y <= baseY + R; y++)
        {
            for (int x = baseX - R; x <= baseX + R; x++)
            {
                Vector2 wp = center + new Vector2((x + 0.5f - c0.x) * csx, (y + 0.5f - c0.y) * csy);
                if (waterZone.WaterAlphaAtWorld(wp) < waterBlockAlpha) continue;
                Gizmos.DrawCube(new Vector3(wp.x, wp.y, 0f), new Vector3(csx * 0.95f, csy * 0.95f, 0f));
            }
        }
    }

    private static void DrawRect(Rect r)
    {
        Vector3 c = new Vector3(r.center.x, r.center.y, 0f);
        Gizmos.DrawWireCube(c, new Vector3(r.width, r.height, 0f));
    }
}