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

    // ===== Info dari luar =====
    public bool IsReady { get; private set; }
    public Rect GroundRect { get; private set; }
    public Rect WalkRect { get; private set; }

    /// <summary>Dipanggil setiap batas selesai dihitung (setelah tanah jadi atau Refresh()).</summary>
    public event System.Action BoundsChanged;

    // Generator yang sedang didengarkan (salah satu saja yang terisi)
    private Ground_Generator_Zone zone;
    private Ground_Generator gen;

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

    // ===== Gizmo: hijau = seluruh tanah, kuning = area jalan (terlihat di Scene view tanpa Play) =====

    private void OnDrawGizmos()
    {
        Rect g = IsReady ? GroundRect : PreviewRect();
        Rect w = IsReady ? WalkRect : Inset(g, walkInset);

        Gizmos.color = Color.green;
        DrawRect(g);
        Gizmos.color = Color.yellow;
        DrawRect(w);
    }

    private static void DrawRect(Rect r)
    {
        Vector3 c = new Vector3(r.center.x, r.center.y, 0f);
        Gizmos.DrawWireCube(c, new Vector3(r.width, r.height, 0f));
    }
}