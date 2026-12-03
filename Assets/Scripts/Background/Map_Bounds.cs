using System.Collections;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Batas map. Ukurannya diambil langsung dari generator tanah, jadi selalu pas dengan tanah.
/// Mendukung Ground_Generator DAN Ground_Generator_Zone.
/// Tempelkan di GameObject kosong (misalnya "MapBounds"). Hanya boleh ada satu di scene.
///
/// Ada dua persegi:
/// - GroundRect : seluruh tanah (dipakai untuk batas kamera).
/// - WalkRect   : area boleh dilalui = GroundRect dikurangi "Walk Inset" (dipakai karakter).
///
/// FITUR BARU - Blokir Air:
/// Kalau Ground_Generator_Zone punya laut, sel air tidak boleh dilalui.
/// - IsWater(posisi)                    : apakah titik dunia sudah melewati garis pantai (transisi pasir -> air).
/// - ResolveMove(dari, delta, out blok) : hitung posisi akhir setelah gerak, tidak menembus air
///                                        (bisa menyusuri pantai kalau Slide Along Water aktif).
///                                        'blok' = true kalau pemain praktis berhenti total.
/// Player_Movement memakai ResolveMove: saat blok, player berhenti dan animasinya berhenti.
///
/// Batas otomatis diperbarui setiap generator selesai generate (termasuk Regenerate).
/// </summary>
[DefaultExecutionOrder(-100)]
public class Map_Bounds : MonoBehaviour
{
    public static Map_Bounds Instance { get; private set; }

    // Urutan nilai dijaga supaya komponen lama di scene tidak berubah sumbernya secara diam-diam
    public enum Source { FromTilemap = 0, Manual = 1, GroundGenerator = 2 }

    [Header("Sumber Batas")]
    [Tooltip("GroundGenerator (disarankan): ukuran persis dari Ground_Generator atau Ground_Generator_Zone.\n" +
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
    [Tooltip("Batas jalan ditarik ke dalam dari tepi tanah (unit). Ruang ini bisa diisi dekorasi pohon/batu di tepi.")]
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
    [Tooltip("Player juga berhenti (animasi ikut berhenti) saat mencapai tepi Walk Rect (batas map).")]
    public bool blockMapBounds = true;
    [Tooltip("Kalau player menabrak air secara miring, ia menyusuri pantai (satu sumbu tetap jalan). " +
             "Kalau mati, player langsung berhenti di semua arah menuju air.")]
    public bool slideAlongWater = true;
    [Tooltip("Gerak dianggap 'berhenti/terblokir' kalau hanya tersisa kurang dari porsi ini dari gerak yang diminta (0..1).")]
    [Range(0.05f, 0.9f)] public float blockedRatio = 0.3f;
    [Tooltip("Gambar sel air di Scene view saat Play (biru).")]
    public bool drawWaterGizmo = true;

    // ===== Info dari luar =====
    public bool IsReady { get; private set; }
    public Rect GroundRect { get; private set; }
    public Rect WalkRect { get; private set; }

    /// <summary>Dipanggil setiap batas selesai dihitung (setelah tanah jadi atau Refresh()).</summary>
    public event System.Action BoundsChanged;

    // Generator yang sedang didengarkan (salah satu saja yang terisi)
    private Ground_Generator_Zone zone;
    private Ground_Generator gen;

    // Generator zona untuk data air (dicari terlepas dari Source)
    private Ground_Generator_Zone waterZone;

    // Hasil pencarian otomatis
    private Ground_Generator_Zone cachedZone;
    private Ground_Generator cachedGen;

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

            if (zone != null) zone.Generated += OnGroundGenerated;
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
        if (zone != null) zone.Generated -= OnGroundGenerated;
        if (gen != null) gen.Generated -= OnGroundGenerated;
        if (Instance == this) Instance = null;
        BoundsChanged = null;
    }

    private void OnGroundGenerated()
    {
        Refresh();
    }

    /// <summary>Hitung ulang batas. Otomatis dipanggil saat generator selesai generate.</summary>
    public void Refresh()
    {
        Rect ground;
        if (!TryGetSourceRect(out ground)) ground = ManualRect();

        GroundRect = ground;
        WalkRect = Inset(ground, walkInset);
        IsReady = true;
        BoundsChanged?.Invoke();
    }

    // ===== Fungsi bantu (bisa dipanggil dari script lain) =====

    /// <summary>Apakah titik ada di dalam area jalan.</summary>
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

    /// <summary>Titik acak di dalam area jalan.</summary>
    public Vector2 RandomPoint()
    {
        Rect r = IsReady ? WalkRect : Inset(PreviewRect(), walkInset);
        return new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax));
    }

    // ===== Air =====

    /// <summary>True kalau ada zona air yang sudah digenerate dan Block Water aktif.</summary>
    public bool HasActiveWater()
    {
        if (!blockWater) return false;
        if (waterZone == null) Resolve(out waterZone, out _); // generator mungkin baru muncul
        return waterZone != null && waterZone.HasGenerated && waterZone.HasWater;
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

    /// <summary>True kalau titik (posisi transform player) di luar Walk Rect. Selalu false kalau Block Map Bounds mati.</summary>
    public bool IsOutsideWalkArea(Vector2 p)
    {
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
        if (!HasActiveWater() && !(blockMapBounds && IsReady)) return from + delta;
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
        Rect r = waterZone.GroundWorldRect;
        int gw = Mathf.Max(5, waterZone.gridWidth);
        int gh = Mathf.Max(5, waterZone.gridHeight);

        float cw = r.width / gw;
        float ch = r.height / gh;
        if (cw <= 0f || ch <= 0f) return false;

        float cx = (p.x - r.xMin) / cw;
        float cy = (p.y - r.yMin) / ch;
        return waterZone.WaterAlphaAtCell(cx, cy) >= waterBlockAlpha; // di luar grid = 0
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

    /// <summary>Persegi untuk preview / sebelum tanah siap: rencana tanah dari generator, atau manual.</summary>
    private Rect PreviewRect()
    {
        if (source == Source.GroundGenerator)
        {
            Resolve(out Ground_Generator_Zone z, out Ground_Generator g);

            if (z != null && z.TryGetPlannedRect(out Rect plannedZone)) return plannedZone;
            if (g != null && g.TryGetPlannedRect(out Rect planned)) return planned;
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

    // ===== Gizmo: hijau = seluruh tanah, kuning = area jalan, biru = sel air (saat Play) =====

    private void OnDrawGizmos()
    {
        Rect g = IsReady ? GroundRect : PreviewRect();
        Rect w = IsReady ? WalkRect : Inset(g, walkInset);

        Gizmos.color = Color.green;
        DrawRect(g);
        Gizmos.color = Color.yellow;
        DrawRect(w);

        if (drawWaterGizmo && Application.isPlaying && waterZone != null && waterZone.HasGenerated && waterZone.HasWater)
        {
            Rect r = waterZone.GroundWorldRect;
            int gw = Mathf.Max(5, waterZone.gridWidth);
            int gh = Mathf.Max(5, waterZone.gridHeight);
            float cw = r.width / gw;
            float ch = r.height / gh;

            RectInt wc = waterZone.WaterCells;
            Gizmos.color = new Color(0.2f, 0.5f, 1f, 0.35f);
            for (int y = wc.yMin; y < wc.yMax; y++)
            {
                for (int x = wc.xMin; x < wc.xMax; x++)
                {
                    if (!waterZone.IsWaterCell(x, y)) continue;
                    Vector3 c = new Vector3(r.xMin + (x + 0.5f) * cw, r.yMin + (y + 0.5f) * ch, 0f);
                    Gizmos.DrawCube(c, new Vector3(cw * 0.95f, ch * 0.95f, 0f));
                }
            }
        }
    }

    private static void DrawRect(Rect r)
    {
        Vector3 c = new Vector3(r.center.x, r.center.y, 0f);
        Gizmos.DrawWireCube(c, new Vector3(r.width, r.height, 0f));
    }
}