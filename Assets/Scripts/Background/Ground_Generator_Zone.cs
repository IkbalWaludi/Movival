using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Generator pulau: pulau (rumput + pantai pasir) yang dikelilingi air.
///
/// DUA MODE
///  - MODE INFINITE (lama): dunia dibagi "region" (36 sel). Tiap region punya satu pulau, dihubungkan jalan kecil
///    di atas air. Map dibangun per chunk di sekitar player (streaming).
///  - MODE ROOM (v3.5.18+, diatur Island_Room_Manager lewat SetRoomMode): hanya SATU pulau di origin, dengan
///    4 jalan PENDEK (kanan / kiri / atas / bawah) dari tepi pulau. Tidak ada pulau tetangga.
///
/// BENTUK PULAU (HARDCODED, v3.5.19)
///  - Bentuk dipilih dari daftar tetap di kode: Round, Oval, Peanut, LShape, Cross, Crescent, Lagoon, Clover, Slab.
///  - Ukuran, peluang tiap bentuk, kekasaran tepi, lebar pantai: semuanya konstanta di bagian
///    "BENTUK PULAU (HARDCODED)" di bawah, sengaja TIDAK tampil di Inspector.
///  - Bentuk, ukuran, rotasi, dan cermin diundi dari hash(seed, region), jadi seed sama = pulau sama.
///  - Pulau awal (region 0,0 di mode infinite; ruangan (0,0) di mode room) selalu bentuk Round, supaya player
///    tidak pernah mulai di air / danau.
///  - Tiap bentuk ditulis sebagai signed distance field (SDF), jadi IslandElev = jarak (sel) ke tepi pulau.
///
/// Butuh sprite sheet:
///  - Rumput    : di-slice 3 x 3 (1-2 sheet)
///  - Pasir     : di-slice 3 x 3
///  - Peralihan : 9 tile pinggiran rumput-pasir
///  - Jalan     : (opsional) sheet tile jalan di-slice, kalau kosong jalan memakai tile pasir
///  - Air       : SATU gambar utuh (mis. 1536 x 1356 px, 256 PPU), dipotong otomatis saat runtime per sel
///
/// Koordinat sel: sel (0,0) = sel yang kiri-bawahnya ada di posisi GameObject ini. Sel bisa negatif.
/// Untuk Map_Bounds pakai WaterAlphaAtWorld(Vector2) / IsWaterAtWorld(Vector2).
/// </summary>
public partial class Ground_Generator_Zone : MonoBehaviour
{
    [System.Serializable]
    public class WeightedSprite
    {
        public string label;
        public Sprite sprite;
        [Range(0f, 100f)] public float percent = 10f;
    }

    private const string RootName = "Ground_Generated";
    private const string OverlayName = "Ground_WaterOverlay";
    private const int CleanIter = 3;

    private const byte KWater = 0, KSand = 1, KGrass = 2, KPath = 3;

    // ===================== BENTUK PULAU (HARDCODED) =====================
    // Semua angka di bawah sengaja tidak tampil di Inspector. Ubah langsung di sini kalau perlu.

    /// <summary>Daftar bentuk pulau.</summary>
    public enum IslandShape { Round, Oval, Peanut, LShape, Cross, Crescent, Lagoon, Clover, Slab }

    /// <summary>Jarak antar pusat pulau di mode infinite (sel, genap).</summary>
    private const int RegionSizeConst = 36;
    /// <summary>Radius dasar pulau (sel). Dikali ShapeSize per bentuk.</summary>
    private const float MinRadius = 9f;
    private const float MaxRadius = 11.5f;
    /// <summary>Posisi radius pulau awal di antara Min dan Max (0..1).</summary>
    private const float StartRadiusT = 0.75f;
    /// <summary>Bentuk pulau awal.</summary>
    private const IslandShape StartShape = IslandShape.Round;
    /// <summary>Seberapa bergelombang tepi pulau (sel, ke dalam dan ke luar).</summary>
    private const float Roughness = 1.2f;
    /// <summary>Frekuensi noise tepi (makin besar makin rapat gelombangnya).</summary>
    private const float NoiseFreq = 0.12f;
    /// <summary>Pergeseran acak pusat pulau di mode infinite (bagian dari ukuran region).</summary>
    private const float CenterJitter = 0.1f;
    /// <summary>Lebar minimal pantai pasir antara rumput dan air (sel).</summary>
    private const int SandMargin = 3;
    /// <summary>Tambahan lebar pantai acak (sel).</summary>
    private const float BeachVariation = 1.5f;

    // Per bentuk (urutan sama dengan enum IslandShape):
    /// <summary>Jarak terjauh bentuk dari pusat, dalam satuan radius (tanpa noise).</summary>
    private static readonly float[] ShapeExtent = { 1.00f, 1.35f, 1.30f, 1.60f, 1.25f, 1.10f, 1.15f, 1.20f, 1.32f };
    /// <summary>Pengali radius supaya luas tiap bentuk kira-kira setara.</summary>
    private static readonly float[] ShapeSize = { 1.00f, 0.90f, 0.95f, 0.85f, 0.95f, 1.05f, 1.05f, 1.00f, 0.95f };
    /// <summary>Bobot peluang tiap bentuk muncul.</summary>
    private static readonly int[] ShapeWeight = { 2, 2, 2, 1, 1, 1, 1, 1, 2 };

    // ===================== INSPECTOR =====================

    [Header("Sprite Sheet (PNG induk, di-slice 3 x 3)")]
    public Texture2D sheetGrass;
    [Tooltip("Rumput sheet 2 (opsional). Variasinya digabung dengan sheet 1.")]
    public Texture2D sheetGrass2;
    public Texture2D sheetSand;
    public Texture2D sheetTransition;
    [Tooltip("Opsional: tile untuk jalan penghubung antar pulau (di-slice). Kosong = jalan memakai tile pasir.")]
    public Texture2D sheetPath;

    [Header("Variasi (terisi otomatis dari sheet)")]
    public List<WeightedSprite> grass = new List<WeightedSprite>();
    public List<WeightedSprite> sand = new List<WeightedSprite>();
    public List<WeightedSprite> pathTiles = new List<WeightedSprite>();

    [Tooltip("9 tile peralihan. Urutan: 0 kiri-atas, 1 atas, 2 kanan-atas, 3 kiri, 4 tengah (tidak dipakai), " +
             "5 kanan, 6 kiri-bawah, 7 bawah, 8 kanan-bawah. Tile 'atas' = rumput di atas, pasir di bawah.")]
    public Sprite[] transition = new Sprite[9];

    [Header("Infinite Streaming")]
    [Tooltip("Ukuran satu chunk (sel). Makin kecil makin ringan per chunk, tapi makin banyak chunk.")]
    [Range(8, 32)] public int chunkSize = 16;
    [Tooltip("Jumlah chunk yang dimuat di sekitar target ke segala arah. 3 = area 7 x 7 chunk. Di mode room dihitung otomatis.")]
    [Range(1, 8)] public int loadRadius = 3;
    [Tooltip("Maksimal chunk yang dibuat per frame (supaya tidak patah-patah saat berjalan).")]
    [Range(1, 8)] public int maxChunksPerFrame = 2;
    [Tooltip("Target yang diikuti (biasanya player). Kosong = dicari otomatis (Player_Movement), lalu Camera.main.")]
    public Transform followTarget;
    [Tooltip("Pindahkan generator ke posisi player saat generate, jadi pulau awal selalu tepat di bawah player.")]
    public bool alignOriginToPlayer = true;

    [Header("Jalan")]
    [Tooltip("Lebar jalan (sel). Minimal 2 supaya tidak tertutup air akibat gradien pantai. Di mode room minimal 3.")]
    [Range(2f, 5f)] public float pathWidth = 2f;
    [Tooltip("Mode infinite: seberapa melengkung jalan (bagian dari panjang jalan). 0 = lurus.")]
    [Range(0f, 0.4f)] public float pathWiggle = 0.15f;
    [Tooltip("Mode infinite: peluang jalan ekstra (percabangan/loop) selain jalan wajib.")]
    [Range(0f, 1f)] public float extraConnectionChance = 0.35f;

    [Header("Air")]
    public bool enableWater = true;
    [Tooltip("Gambar air utuh (single image, tidak perlu di-slice). Contoh: 1536 x 1356 px.")]
    public Texture2D sheetWater;
    [Tooltip("Pixel per unit gambar air. 256 = satu sel 1 unit memakai potongan 256 x 256 px.")]
    public float waterPixelsPerUnit = 256f;
    [Tooltip("Gambar air diulang dengan dicerminkan supaya sambungannya mulus. Matikan kalau gambar air memang tileable.")]
    public bool mirrorWaterRepeat = true;

    [Header("Gradien Pantai (pasir <-> air, halus seperti blur)")]
    public bool enableShoreBlend = true;
    [Tooltip("Lebar area pudar dari pasir penuh sampai air penuh (sel). Disarankan lebih kecil dari lebar pantai (3).")]
    [Range(0.4f, 4f)] public float shoreFadeWidth = 1.5f;
    [Tooltip("1 = normal. Di atas 1 = air lebih transparan. Di bawah 1 = air lebih dominan.")]
    [Range(0.5f, 2f)] public float shoreFadeCurve = 1f;
    [Tooltip("Resolusi field halus per sel. Makin besar makin halus tapi makin berat.")]
    [Range(4, 16)] public int shoreFieldResolution = 8;
    [Tooltip("Resolusi maksimal (piksel) texture air di sel pantai. Hemat memori. 0 = pakai resolusi asli.")]
    [Range(0, 256)] public int shoreBakeResolution = 128;

    [Header("Efek Gelombang Air (subtle)")]
    public bool enableWaves = true;
    [Tooltip("Shader Ground/WaterWave. Terisi otomatis di Editor kalau Ground_WaterWave.shader ada di project.")]
    public Shader waveShader;
    [Range(0f, 0.06f)] public float waveAmplitude = 0.015f;
    [Range(0.3f, 4f)] public float waveFrequency = 1.2f;
    [Range(0f, 3f)] public float waveSpeed = 0.5f;
    [Range(0f, 0.3f)] public float shimmerStrength = 0.08f;
    [Range(0f, 0.4f)] public float shoreWaveAmount = 0.12f;
    [Range(0.02f, 0.4f)] public float waveEdgeFade = 0.12f;

    [Header("Random")]
    public int seed = 12345;
    public bool randomSeedEachPlay = true;
    [Tooltip("Balik tile rumput/pasir secara acak. Tile peralihan tidak pernah dibalik.")]
    public bool randomFlip = false;

    [Header("Peralihan Seamless")]
    public bool autoDetectTransition = true;
    public bool synthesizeInnerCorners = true;

    [Header("Output")]
    public string sortingLayerName = "Default";
    public int sortingOrder = -100;
    public bool generateOnStart = true;

    // ===================== INFO / API =====================

    public bool HasGenerated { get; private set; }

    /// <summary>Persegi world dari semua chunk yang sedang dimuat.</summary>
    public Rect GroundWorldRect { get; private set; }

    /// <summary>Selalu true: map ini tidak punya batas persegi tetap.</summary>
    public bool IsInfinite { get { return true; } }

    public bool HasWater { get { return WaterActive; } }

    /// <summary>Jumlah sel pantai bergradien di chunk yang sedang dimuat.</summary>
    public int ShoreCellCount { get; private set; }

    /// <summary>Bentuk pulau di region (0,0) (di mode room = pulau yang sedang tampil).</summary>
    public IslandShape CurrentIslandShape { get { return GetIsland(0, 0).shape; } }

    /// <summary>Dipanggil sekali setelah generate awal selesai.</summary>
    public event System.Action Generated;

    /// <summary>Dipanggil tiap kali ada chunk yang dimuat/dibuang.</summary>
    public event System.Action ChunksChanged;

    // ===================== STATE =====================

    private class Chunk
    {
        public int cx, cy, size;
        public int fieldX0, fieldY0, fieldW, S;
        public float[] field;
        public int shoreCells;
        public readonly List<Object> assets = new List<Object>();
        public readonly List<Vector3Int> flipGround = new List<Vector3Int>();
        public readonly List<Vector3Int> flipWater = new List<Vector3Int>();
    }

    private class Island
    {
        public float cx, cy;        // pusat (sel global)
        public float scale;         // radius dasar (sel)
        public float cos, sin;      // rotasi
        public bool flip;           // dicerminkan
        public IslandShape shape;
        public float extent;        // jarak terjauh bentuk dari pusat (sel, tanpa noise)
        public float reach;         // radius pembatas (sel); di luar ini pasti air
        public float ox, oy;        // offset noise tepi
    }

    private class PathEdge
    {
        public bool exists;
        public Vector2 a, m, b;
    }

    private class ShoreSource
    {
        public Color32[] px;
        public int w, h;
        public float ppu;
        public FilterMode filter;
    }

    private readonly Dictionary<long, Chunk> chunks = new Dictionary<long, Chunk>();
    private readonly Dictionary<long, Island> islands = new Dictionary<long, Island>();
    private readonly Dictionary<long, PathEdge> edges = new Dictionary<long, PathEdge>();
    private readonly Dictionary<Sprite, Tile> sharedTiles = new Dictionary<Sprite, Tile>();
    private readonly Dictionary<Sprite, ShoreSource> shoreSources = new Dictionary<Sprite, ShoreSource>();
    private readonly List<Object> createdAssets = new List<Object>();
    private readonly List<Vector2Int> missing = new List<Vector2Int>();
    private readonly List<long> toRemove = new List<long>();

    private GameObject rootGO;
    private Transform rootT;
    private Grid gridComp;
    private Tilemap groundTm, waterTm;
    private Vector2 tileSize = Vector2.one;
    private Material waveMaterial;

    private Transform followT;
    private float nextFindTime;
    private Vector2Int lastCenter = new Vector2Int(int.MinValue, int.MinValue);
    private bool streamDirty;

    // Batas dunia (sel) dari origin untuk mode infinite. 0 = tanpa batas. Tidak direset oleh Clear().
    private float roomLimitCells;

    // Variasi yang valid (dihitung saat generate)
    private WeightedSprite[] validGrass, validSand, validPath;
    private float totalGrass, totalSand, totalPath;

    // Peran tile peralihan
    private readonly Sprite[] roleSprite = new Sprite[9];
    private readonly Color32[][] rolePx = new Color32[9][];
    private Color32[] sandBasePx;
    private int texW, texH;
    private float ppu;
    private bool useSynth;
    private readonly Dictionary<int, Sprite> composites = new Dictionary<int, Sprite>();

    // Potongan air
    private Sprite[] waterSubs;
    private int waterCols, waterRows, waterOffX, waterOffY;
    private bool waterReady;

    private bool WaterActive { get { return enableWater && waterReady; } }

    private bool ShoreBlendActive
    {
        get
        {
            return enableShoreBlend &&
                   SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        }
    }

    private int RegionSize { get { return RegionSizeConst; } }
    private int Pad { get { return Mathf.Max(CleanIter + 1, Mathf.CeilToInt(shoreFadeWidth) + 2); } }

    // ===================== UNITY =====================

    private void Start()
    {
        if (!generateOnStart) return;
        if (randomSeedEachPlay) seed = Random.Range(0, int.MaxValue);
        Generate();
    }

    private void Update()
    {
        if (!HasGenerated) return;
        ResolveTarget();
        UpdateStreaming(false);
    }

    private void OnDestroy()
    {
        Clear();
    }

    // ===================== PUBLIC API =====================

    /// <summary>Posisi world -> koordinat sel kontinu (sel (0,0) mulai di posisi generator).</summary>
    public Vector2 WorldToCell(Vector2 world)
    {
        Transform t = rootT != null ? rootT : transform;
        Vector3 local = t.InverseTransformPoint(new Vector3(world.x, world.y, t.position.z));
        return new Vector2(local.x / tileSize.x, local.y / tileSize.y);
    }

    /// <summary>True kalau sel (x, y) adalah air.</summary>
    public bool IsWaterCell(int x, int y)
    {
        if (!HasGenerated || !WaterActive) return false;
        return Classify(x, y) == KWater;
    }

    /// <summary>True kalau sel (x, y) adalah pasir atau jalan (bukan rumput, bukan air).</summary>
    public bool IsSandCell(int x, int y)
    {
        if (!HasGenerated) return false;
        byte k = Classify(x, y);
        return k == KSand || k == KPath;
    }

    public bool IsWaterAtWorld(Vector2 world)
    {
        Vector2 c = WorldToCell(world);
        return IsWaterCell(Mathf.FloorToInt(c.x), Mathf.FloorToInt(c.y));
    }

    /// <summary>
    /// Alpha air (0 = darat, 1 = air penuh) di titik world. Sama persis dengan yang digambar (gradien pantai),
    /// jadi alpha 0.5 = garis pantai yang terlihat. Pakai ini di Map_Bounds.
    /// </summary>
    public float WaterAlphaAtWorld(Vector2 world)
    {
        Vector2 c = WorldToCell(world);
        return WaterAlphaAtCell(c.x, c.y);
    }

    /// <summary>Alpha air di titik (gx, gy) dalam satuan sel (kontinu, boleh negatif).</summary>
    public float WaterAlphaAtCell(float gx, float gy)
    {
        if (!HasGenerated || !WaterActive) return 0f;

        int ix = Mathf.FloorToInt(gx), iy = Mathf.FloorToInt(gy);
        int ccx = FloorDiv(ix, chunkSize), ccy = FloorDiv(iy, chunkSize);

        if (chunks.TryGetValue(Key(ccx, ccy), out Chunk ch) && ch.field != null)
        {
            int S = ch.S;
            int fw = ch.fieldW * S, fh = fw;

            float fx = (gx - ch.fieldX0) * S - 0.5f;
            float fy = (gy - ch.fieldY0) * S - 0.5f;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;

            int x0c = Mathf.Clamp(x0, 0, fw - 1), x1c = Mathf.Clamp(x0 + 1, 0, fw - 1);
            int row0 = Mathf.Clamp(y0, 0, fh - 1) * fw;
            int row1 = Mathf.Clamp(y0 + 1, 0, fh - 1) * fw;

            float v0 = Mathf.Lerp(ch.field[row0 + x0c], ch.field[row0 + x1c], tx);
            float v1 = Mathf.Lerp(ch.field[row1 + x0c], ch.field[row1 + x1c], tx);
            return ShoreAlpha(Mathf.Lerp(v0, v1, ty));
        }

        return Classify(ix, iy) == KWater ? 1f : 0f;
    }

    public void Regenerate(int newSeed)
    {
        seed = newSeed;
        Generate();
    }

    // ===================== GENERATE =====================

    [ContextMenu("Generate Ground")]
    public void Generate()
    {
        if (!Validate()) return;

        Clear();

        if (alignOriginToPlayer)
        {
            Transform p = FindPlayer();
            if (p != null) transform.position = new Vector3(p.position.x, p.position.y, transform.position.z);
        }

        PrepareTransition();
        PrepareLists();

        tileSize = grass.First(v => v != null && v.sprite != null).sprite.bounds.size;

        waterReady = enableWater && sheetWater != null && PrepareWater(tileSize);

        CreateRoot();
        PrepareWaveMaterial();
        if (waterTm != null && waveMaterial != null)
            waterTm.GetComponent<TilemapRenderer>().sharedMaterial = waveMaterial;

        ResolveTarget();
        lastCenter = new Vector2Int(int.MinValue, int.MinValue);
        UpdateStreaming(true);

        HasGenerated = true;

        Debug.Log($"[Ground_Generator_Zone] Selesai. Chunk dimuat: {chunks.Count}. Seed {seed}. " +
                  $"Pulau (0,0): {GetIsland(0, 0).shape}. " +
                  (WaterActive ? "Air aktif." : "Tanpa air (Sheet Water kosong / Enable Water mati).") +
                  (roomMode ? $" Mode room, jalan {roomPathLength:0.#} sel." : "") +
                  (!roomMode && roomLimitCells > 0f ? $" Batas: +/-{roomLimitCells:0.#} sel." : ""), this);
        Generated?.Invoke();
    }

    private bool Validate()
    {
        if (!grass.Any(v => v != null && v.sprite != null))
        {
            Debug.LogWarning("[Ground_Generator_Zone] Sprite rumput belum ada. Isi 'Sheet Grass' (sudah di-slice).", this);
            return false;
        }
        if (!sand.Any(v => v != null && v.sprite != null))
        {
            Debug.LogWarning("[Ground_Generator_Zone] Sprite pasir belum ada. Isi 'Sheet Sand' (sudah di-slice).", this);
            return false;
        }
        if (transition == null || transition.Length != 9 || transition.Any(s => s == null))
        {
            Debug.LogWarning("[Ground_Generator_Zone] Tile peralihan harus 9 sprite. Isi 'Sheet Transition' (slice 3 x 3).", this);
            return false;
        }
        if (enableWater && sheetWater == null)
            Debug.LogWarning("[Ground_Generator_Zone] 'Enable Water' aktif tapi 'Sheet Water' kosong. Map dibuat tanpa air.", this);
        if (shoreFadeWidth > SandMargin)
            Debug.LogWarning($"[Ground_Generator_Zone] 'Shore Fade Width' lebih besar dari lebar pantai ({SandMargin}), gradien bisa mengenai rumput.", this);

        return true;
    }

    private void PrepareLists()
    {
        validGrass = grass.Where(v => v != null && v.sprite != null).ToArray();
        validSand = sand.Where(v => v != null && v.sprite != null).ToArray();
        validPath = sheetPath != null
            ? pathTiles.Where(v => v != null && v.sprite != null).ToArray()
            : new WeightedSprite[0];

        totalGrass = validGrass.Sum(v => Mathf.Max(0f, v.percent));
        totalSand = validSand.Sum(v => Mathf.Max(0f, v.percent));
        totalPath = validPath.Sum(v => Mathf.Max(0f, v.percent));
    }

    private void CreateRoot()
    {
        rootGO = new GameObject(RootName);
        rootGO.hideFlags = HideFlags.DontSave;
        rootT = rootGO.transform;
        rootT.SetParent(transform, false);

        gridComp = rootGO.AddComponent<Grid>();
        gridComp.cellSize = new Vector3(tileSize.x, tileSize.y, 0f);

        GameObject g = new GameObject("GroundTilemap");
        g.hideFlags = HideFlags.DontSave;
        g.transform.SetParent(rootT, false);
        groundTm = g.AddComponent<Tilemap>();
        TilemapRenderer gr = g.AddComponent<TilemapRenderer>();
        gr.sortingLayerName = sortingLayerName;
        gr.sortingOrder = sortingOrder;

        GameObject w = new GameObject(OverlayName);
        w.hideFlags = HideFlags.DontSave;
        w.transform.SetParent(rootT, false);
        waterTm = w.AddComponent<Tilemap>();
        TilemapRenderer wr = w.AddComponent<TilemapRenderer>();
        wr.sortingLayerName = sortingLayerName;
        wr.sortingOrder = sortingOrder + 1;
    }

    // ===================== STREAMING =====================

    private Transform FindPlayer()
    {
        if (followTarget != null) return followTarget;
#if UNITY_2023_1_OR_NEWER
        Player_Movement pm = FindFirstObjectByType<Player_Movement>();
#else
        Player_Movement pm = FindObjectOfType<Player_Movement>();
#endif
        return pm != null ? pm.transform : null;
    }

    private void ResolveTarget()
    {
        if (followTarget != null) { followT = followTarget; return; }
        if (followT != null) return;
        if (Time.unscaledTime < nextFindTime) return;
        nextFindTime = Time.unscaledTime + 1f;

        followT = FindPlayer();
        if (followT == null && Camera.main != null) followT = Camera.main.transform;
    }

    private Vector2Int CenterChunk()
    {
        Vector3 wp = followT != null ? followT.position : transform.position;
        Vector3Int cell = gridComp.WorldToCell(wp);
        return new Vector2Int(FloorDiv(cell.x, chunkSize), FloorDiv(cell.y, chunkSize));
    }

    private void UpdateStreaming(bool all)
    {
        if (gridComp == null) return;

        // Mode ROOM: hanya chunk yang menutupi persegi ruangan (pulau + jalan + area kamera), tanpa streaming
        if (roomMode)
        {
            UpdateRoomChunks(all);
            return;
        }

        Vector2Int c = CenterChunk();
        if (!all && c == lastCenter && !streamDirty) return;

        lastCenter = c;
        int R = loadRadius;

        // Buang chunk yang jauh
        toRemove.Clear();
        foreach (KeyValuePair<long, Chunk> kv in chunks)
        {
            Chunk ch = kv.Value;
            if (Mathf.Abs(ch.cx - c.x) > R + 1 || Mathf.Abs(ch.cy - c.y) > R + 1) toRemove.Add(kv.Key);
        }
        bool changed = toRemove.Count > 0;
        foreach (long k in toRemove) UnloadChunk(k);

        // Chunk yang belum ada, dari yang terdekat
        missing.Clear();
        for (int dy = -R; dy <= R; dy++)
            for (int dx = -R; dx <= R; dx++)
                if (!chunks.ContainsKey(Key(c.x + dx, c.y + dy)))
                    missing.Add(new Vector2Int(c.x + dx, c.y + dy));

        missing.Sort((a, b) =>
            ((a.x - c.x) * (a.x - c.x) + (a.y - c.y) * (a.y - c.y))
            .CompareTo((b.x - c.x) * (b.x - c.x) + (b.y - c.y) * (b.y - c.y)));

        int budget = all ? int.MaxValue : Mathf.Max(1, maxChunksPerFrame);
        int built = 0;
        for (int k = 0; k < missing.Count && built < budget; k++)
        {
            BuildChunk(missing[k].x, missing[k].y);
            built++;
        }
        streamDirty = missing.Count > built;

        if (built > 0 || changed)
        {
            UpdateRect();
            RecountShore();
            if (!all) ChunksChanged?.Invoke();
        }
    }

    private void UpdateRoomChunks(bool all)
    {
        if (!all && !streamDirty) return;

        RoomLayout L = GetRoomLayout();
        int C = chunkSize;
        int cx0 = FloorDiv(L.cellX0, C), cx1 = FloorDiv(L.cellX1 - 1, C);
        int cy0 = FloorDiv(L.cellY0, C), cy1 = FloorDiv(L.cellY1 - 1, C);

        missing.Clear();
        for (int cy = cy0; cy <= cy1; cy++)
            for (int cx = cx0; cx <= cx1; cx++)
                if (!chunks.ContainsKey(Key(cx, cy)))
                    missing.Add(new Vector2Int(cx, cy));

        int budget = all ? int.MaxValue : Mathf.Max(1, maxChunksPerFrame);
        int built = 0;
        for (int k = 0; k < missing.Count && built < budget; k++)
        {
            BuildChunk(missing[k].x, missing[k].y);
            built++;
        }
        streamDirty = missing.Count > built;

        if (built > 0)
        {
            UpdateRect();
            RecountShore();
            if (!all) ChunksChanged?.Invoke();
        }
    }

    private void UpdateRect()
    {
        if (chunks.Count == 0 || rootT == null) return;

        // Mode ROOM: persegi tanah = persegi ruangan (bukan persegi chunk), dipakai Map_Bounds sebagai WalkRect
        if (roomMode)
        {
            RoomLayout L = GetRoomLayout();
            Vector2 ra = CellToWorld(new Vector2(L.cellX0, L.cellY0));
            Vector2 rb = CellToWorld(new Vector2(L.cellX1, L.cellY1));
            GroundWorldRect = Rect.MinMaxRect(Mathf.Min(ra.x, rb.x), Mathf.Min(ra.y, rb.y), Mathf.Max(ra.x, rb.x), Mathf.Max(ra.y, rb.y));
            return;
        }

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (Chunk ch in chunks.Values)
        {
            if (ch.cx < minX) minX = ch.cx;
            if (ch.cy < minY) minY = ch.cy;
            if (ch.cx > maxX) maxX = ch.cx;
            if (ch.cy > maxY) maxY = ch.cy;
        }

        int C = chunkSize;
        Vector3 a = rootT.TransformPoint(new Vector3(minX * C * tileSize.x, minY * C * tileSize.y, 0f));
        Vector3 b = rootT.TransformPoint(new Vector3((maxX + 1) * C * tileSize.x, (maxY + 1) * C * tileSize.y, 0f));
        GroundWorldRect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    private void RecountShore()
    {
        int n = 0;
        foreach (Chunk ch in chunks.Values) n += ch.shoreCells;
        ShoreCellCount = n;
    }

    private void UnloadChunk(long key)
    {
        if (!chunks.TryGetValue(key, out Chunk ch)) return;

        int C = ch.size;
        BoundsInt b = new BoundsInt(ch.cx * C, ch.cy * C, 0, C, C, 1);
        if (groundTm != null)
        {
            groundTm.SetTilesBlock(b, new TileBase[C * C]);
            foreach (Vector3Int p in ch.flipGround) groundTm.SetTransformMatrix(p, Matrix4x4.identity);
        }
        if (waterTm != null)
        {
            waterTm.SetTilesBlock(b, new TileBase[C * C]);
            foreach (Vector3Int p in ch.flipWater) waterTm.SetTransformMatrix(p, Matrix4x4.identity);
        }

        foreach (Object o in ch.assets) DestroyObj(o);
        chunks.Remove(key);
    }

    // ===================== BUILD CHUNK =====================

    private void BuildChunk(int ccx, int ccy)
    {
        int C = chunkSize, P = Pad, W = C + 2 * P;
        int S = Mathf.Clamp(shoreFieldResolution, 4, 16);
        int x0 = ccx * C - P, y0 = ccy * C - P;

        // 1) Jenis sel untuk area chunk + tepi (padding), supaya tile di batas chunk sambung mulus
        byte[] kind = new byte[W * W];
        for (int j = 0; j < W; j++)
            for (int i = 0; i < W; i++)
                kind[i + j * W] = Classify(x0 + i, y0 + j);

        CleanupGrass(kind, W);

        Chunk ch = new Chunk { cx = ccx, cy = ccy, size = C, fieldX0 = x0, fieldY0 = y0, fieldW = W, S = S };

        // 2) Field air halus (blur) untuk gradien pantai
        float[] field = null;
        int fw = W * S;
        if (WaterActive && ShoreBlendActive)
        {
            bool[] water = new bool[W * W];
            for (int i = 0; i < water.Length; i++) water[i] = kind[i] == KWater;
            field = BuildWaterField(water, W, S);
            ch.field = field;
        }

        // 3) Tentukan sprite tanah (ground) dan layer air (over) untuk tiap sel chunk
        Sprite[] ground = new Sprite[C * C];
        int[] gFlip = new int[C * C];
        Sprite[] over = new Sprite[C * C];
        int[] oFlip = new int[C * C];
        HashSet<Sprite> baked = new HashSet<Sprite>();

        for (int cj = 0; cj < C; cj++)
        {
            for (int ci = 0; ci < C; ci++)
            {
                int i = P + ci, j = P + cj;
                int gx = ccx * C + ci, gy = ccy * C + cj;
                int idx = ci + cj * C;
                byte k = kind[i + j * W];

                // Mode ROOM: sel di luar persegi ruangan tidak digambar sama sekali
                if (roomMode && !InRoomRect(gx, gy)) continue;

                if (k == KGrass)
                {
                    ground[idx] = PickAt(validGrass, totalGrass, gx, gy, 10, out gFlip[idx]);
                    continue;
                }

                bool isWater = k == KWater;
                if (isWater && !WaterActive) continue; // tanpa air: dibiarkan kosong

                float minA, maxA;
                if (field != null)
                {
                    minA = 1f; maxA = 0f;
                    for (int sy = 0; sy < S; sy++)
                    {
                        for (int sx = 0; sx < S; sx++)
                        {
                            float a = ShoreAlpha(field[(i * S + sx) + (j * S + sy) * fw]);
                            if (a < minA) minA = a;
                            if (a > maxA) maxA = a;
                        }
                    }
                }
                else
                {
                    minA = maxA = isWater ? 1f : 0f;
                }

                // Darat biasa, jauh dari air
                if (!isWater && maxA <= 0.004f)
                {
                    ground[idx] = LandSprite(kind, W, i, j, gx, gy, out gFlip[idx]);
                    continue;
                }

                bool deep = minA >= 0.996f;

                if (!isWater) ground[idx] = LandSprite(kind, W, i, j, gx, gy, out gFlip[idx]);
                else if (!deep) ground[idx] = PickAt(validSand, totalSand, gx, gy, 20, out gFlip[idx]);

                if (deep)
                {
                    over[idx] = WaterSpriteFor(gx, gy, out oFlip[idx]);
                }
                else
                {
                    Sprite wsp = WaterSpriteFor(gx, gy, out int wf);
                    Sprite b = BakeWaterShore(wsp, wf, field, fw, fw, i, j, S, ch.assets, gx, gy);
                    if (b != null)
                    {
                        over[idx] = b;
                        oFlip[idx] = 0;
                        baked.Add(b);
                        ch.shoreCells++;
                    }
                    else if (isWater)
                    {
                        over[idx] = wsp;
                        oFlip[idx] = wf;
                    }
                }
            }
        }

        ApplyLayer(groundTm, ccx * C, ccy * C, ground, gFlip, C, baked, ch.assets, ch.flipGround);
        ApplyLayer(waterTm, ccx * C, ccy * C, over, oFlip, C, baked, ch.assets, ch.flipWater);

        chunks[Key(ccx, ccy)] = ch;
    }

    private void ApplyLayer(Tilemap tm, int bx, int by, Sprite[] sprites, int[] flip, int C,
                            HashSet<Sprite> baked, List<Object> owned, List<Vector3Int> flipped)
    {
        TileBase[] block = new TileBase[C * C];
        for (int i = 0; i < block.Length; i++)
        {
            Sprite s = sprites[i];
            if (s == null) continue;

            if (baked.Contains(s))
            {
                Tile t = MakeTile(s);
                owned.Add(t);
                block[i] = t;
            }
            else
            {
                if (!sharedTiles.TryGetValue(s, out Tile t))
                {
                    t = MakeTile(s);
                    sharedTiles[s] = t;
                }
                block[i] = t;
            }
        }

        tm.SetTilesBlock(new BoundsInt(bx, by, 0, C, C, 1), block);

        for (int i = 0; i < flip.Length; i++)
        {
            if (flip[i] == 0 || sprites[i] == null) continue;
            Vector3Int pos = new Vector3Int(bx + i % C, by + i / C, 0);
            Vector3 scale = new Vector3((flip[i] & 1) != 0 ? -1f : 1f, (flip[i] & 2) != 0 ? -1f : 1f, 1f);
            tm.SetTransformMatrix(pos, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, scale));
            flipped.Add(pos);
        }
    }

    private static Tile MakeTile(Sprite s)
    {
        Tile t = ScriptableObject.CreateInstance<Tile>();
        t.sprite = s;
        t.colliderType = Tile.ColliderType.None;
        t.hideFlags = HideFlags.DontSave;
        return t;
    }

    /// <summary>Sprite tanah untuk sel pasir/jalan, termasuk tile peralihan ke rumput dan sudut dalam.</summary>
    private Sprite LandSprite(byte[] kind, int W, int i, int j, int gx, int gy, out int f)
    {
        f = 0;
        byte k = kind[i + j * W];

        if (k == KPath && validPath.Length > 0)
            return PickAt(validPath, totalPath, gx, gy, 30, out f);

        bool gl = kind[(i - 1) + j * W] == KGrass;
        bool gr = kind[(i + 1) + j * W] == KGrass;
        bool gt = kind[i + (j + 1) * W] == KGrass;
        bool gb = kind[i + (j - 1) * W] == KGrass;

        int col = (gl && !gr) ? 0 : (gr && !gl) ? 2 : 1;
        int row = (gt && !gb) ? 0 : (gb && !gt) ? 2 : 1; // baris 0 = atas

        int notch = 0;
        if (!gl && !gt && kind[(i - 1) + (j + 1) * W] == KGrass) notch |= 1;
        if (!gr && !gt && kind[(i + 1) + (j + 1) * W] == KGrass) notch |= 2;
        if (!gl && !gb && kind[(i - 1) + (j - 1) * W] == KGrass) notch |= 4;
        if (!gr && !gb && kind[(i + 1) + (j - 1) * W] == KGrass) notch |= 8;

        bool plain = col == 1 && row == 1;

        if (notch != 0 && useSynth) return GetComposite(plain ? 9 : row * 3 + col, notch);
        if (plain) return PickAt(validSand, totalSand, gx, gy, 20, out f);
        return roleSprite[row * 3 + col];
    }

    // ===================== DUNIA (deterministik) =====================

    private static long Key(int x, int y)
    {
        unchecked { return ((long)x << 32) | (long)(uint)y; }
    }

    private static int FloorDiv(int a, int b)
    {
        int q = a / b;
        if ((a % b != 0) && ((a < 0) != (b < 0))) q--;
        return q;
    }

    private static int FloorMod(int a, int b)
    {
        int m = a % b;
        return m < 0 ? m + b : m;
    }

    private uint HashU(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA6Bu; h = (h << 13) | (h >> 19); h *= 0xC2B2AE35u;
            h ^= (uint)y * 0x27D4EB2Fu; h = (h << 15) | (h >> 17); h *= 0x165667B1u;
            h ^= (uint)salt * 0x9E3779B9u;
            h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
            return h;
        }
    }

    private float Hash01(int x, int y, int salt)
    {
        return (HashU(x, y, salt) & 0xFFFFFFu) / 16777216f;
    }

    /// <summary>Value noise halus 0..1, aman untuk koordinat sangat besar (infinite).</summary>
    private float ValueNoise(float x, float y, int salt)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash01(x0, y0, salt), b = Hash01(x0 + 1, y0, salt);
        float c = Hash01(x0, y0 + 1, salt), d = Hash01(x0 + 1, y0 + 1, salt);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    // ===================== BENTUK PULAU =====================

    private static IslandShape PickShape(float h)
    {
        int total = 0;
        for (int i = 0; i < ShapeWeight.Length; i++) total += Mathf.Max(0, ShapeWeight[i]);
        if (total <= 0) return IslandShape.Round;

        float r = h * total;
        int acc = 0;
        for (int i = 0; i < ShapeWeight.Length; i++)
        {
            acc += Mathf.Max(0, ShapeWeight[i]);
            if (r < acc) return (IslandShape)i;
        }
        return (IslandShape)(ShapeWeight.Length - 1);
    }

    /// <summary>Radius pembatas terbesar dari semua bentuk (sel), dipakai untuk menghitung area yang harus dimuat.</summary>
    private static float MaxShapeReach()
    {
        float best = 0f;
        for (int i = 0; i < ShapeExtent.Length; i++)
            best = Mathf.Max(best, ShapeExtent[i] * ShapeSize[i] * MaxRadius);
        return best + Roughness + 1.5f;
    }

    private Island GetIsland(int rx, int ry)
    {
        long key = Key(rx, ry);
        if (islands.TryGetValue(key, out Island isl)) return isl;

        int S = RegionSize;
        bool origin = rx == 0 && ry == 0;
        float jr = roomMode ? 0f : S * CenterJitter;

        isl = new Island();
        isl.cx = rx * S + (origin ? 0f : (Hash01(rx, ry, 1) * 2f - 1f) * jr);
        isl.cy = ry * S + (origin ? 0f : (Hash01(rx, ry, 2) * 2f - 1f) * jr);

        // Pulau awal: mode infinite = region (0,0); mode room = ruangan (0,0) (diberi tahu lewat SetRoomStartIsland)
        bool isStart = origin && (!roomMode || roomIsStart);

        IslandShape shape = isStart ? StartShape : PickShape(Hash01(rx, ry, 8));
        int si = (int)shape;

        float t = isStart ? StartRadiusT : Hash01(rx, ry, 3);
        float radius = Mathf.Lerp(MinRadius, MaxRadius, t) * ShapeSize[si];

        // Mode infinite: pulau tidak boleh menempel ke pulau tetangga
        if (!roomMode)
        {
            float allowed = (S * 0.5f - jr - 1f - Roughness) / ShapeExtent[si];
            radius = Mathf.Min(radius, allowed);
        }

        float ang = isStart ? 0f : Hash01(rx, ry, 5) * Mathf.PI * 2f;

        isl.shape = shape;
        isl.scale = radius;
        isl.cos = Mathf.Cos(ang);
        isl.sin = Mathf.Sin(ang);
        isl.flip = !isStart && Hash01(rx, ry, 4) < 0.5f;
        isl.extent = ShapeExtent[si] * radius;
        isl.reach = isl.extent + Roughness + 1.5f;
        isl.ox = 10f + Hash01(rx, ry, 6) * 100f;
        isl.oy = 10f + Hash01(rx, ry, 7) * 100f;

        islands[key] = isl;
        return isl;
    }

    /// <summary>Jarak (sel) dari titik ke tepi pulau. Positif = di dalam pulau, negatif = di luar.</summary>
    private float IslandElev(Island s, float px, float py)
    {
        float dx = px - s.cx, dy = py - s.cy;
        if (dx * dx + dy * dy > s.reach * s.reach) return float.NegativeInfinity;

        float u = (dx * s.cos + dy * s.sin) / s.scale;
        float v = (-dx * s.sin + dy * s.cos) / s.scale;
        if (s.flip) v = -v;

        float d = ShapeSdf(s.shape, u, v) * s.scale; // negatif = di dalam

        float n = ValueNoise(s.ox + px * NoiseFreq, s.oy + py * NoiseFreq, 95) * 0.7f +
                  ValueNoise(s.ox * 1.3f + px * NoiseFreq * 2.3f, s.oy * 1.3f + py * NoiseFreq * 2.3f, 96) * 0.3f;

        return -d + Roughness * (n - 0.5f) * 2f;
    }

    /// <summary>
    /// Signed distance tiap bentuk dalam satuan radius (negatif = di dalam). Semua bentuk didefinisikan di sini.
    /// Lengan / sabit sengaja dibuat cukup lebar (minimal ~0.65 radius) supaya tidak habis dimakan pantai.
    /// </summary>
    private static float ShapeSdf(IslandShape shape, float u, float v)
    {
        switch (shape)
        {
            case IslandShape.Oval:
                return SdEllipse(u, v, 1.35f, 0.8f);

            case IslandShape.Peanut:
                return SmoothUnion(SdCircle(u, v, -0.62f, 0f, 0.68f), SdCircle(u, v, 0.62f, 0.06f, 0.6f), 0.35f);

            case IslandShape.LShape:
                return SmoothUnion(SdBox(u, v, -0.45f, 0.1f, 0.45f, 1.0f, 0.3f),
                                   SdBox(u, v, 0.25f, -0.5f, 1.0f, 0.45f, 0.3f), 0.2f);

            case IslandShape.Cross:
                return SmoothUnion(SdBox(u, v, 0f, 0f, 1.15f, 0.45f, 0.3f),
                                   SdBox(u, v, 0f, 0f, 0.45f, 1.15f, 0.3f), 0.25f);

            case IslandShape.Crescent:
                return Mathf.Max(SdCircle(u, v, 0f, 0f, 1.1f), -SdCircle(u, v, 0.7f, 0.05f, 0.72f));

            case IslandShape.Lagoon:
                return Mathf.Max(SdCircle(u, v, 0f, 0f, 1.15f), -SdCircle(u, v, 0.12f, 0.08f, 0.34f));

            case IslandShape.Clover:
            {
                float a = SmoothUnion(SdCircle(u, v, 0f, 0.6f, 0.58f), SdCircle(u, v, -0.52f, -0.3f, 0.58f), 0.3f);
                a = SmoothUnion(a, SdCircle(u, v, 0.52f, -0.3f, 0.58f), 0.3f);
                return Mathf.Min(a, SdCircle(u, v, 0f, 0f, 0.5f));
            }

            case IslandShape.Slab:
                return SdBox(u, v, 0f, 0f, 1.05f, 0.8f, 0.45f);

            default: // Round
                return SdCircle(u, v, 0f, 0f, 1f);
        }
    }

    private static float SdCircle(float x, float y, float cx, float cy, float r)
    {
        float dx = x - cx, dy = y - cy;
        return Mathf.Sqrt(dx * dx + dy * dy) - r;
    }

    /// <summary>Elips (perkiraan, konservatif).</summary>
    private static float SdEllipse(float x, float y, float a, float b)
    {
        float nx = x / a, ny = y / b;
        return (Mathf.Sqrt(nx * nx + ny * ny) - 1f) * Mathf.Min(a, b);
    }

    /// <summary>Kotak dengan sudut bulat (hx, hy = setengah ukuran, r = radius sudut).</summary>
    private static float SdBox(float x, float y, float cx, float cy, float hx, float hy, float r)
    {
        float qx = Mathf.Abs(x - cx) - hx + r;
        float qy = Mathf.Abs(y - cy) - hy + r;
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    private static float SmoothUnion(float a, float b, float k)
    {
        float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
        return Mathf.Lerp(b, a, h) - k * h * (1f - h);
    }

    // ===================== JALAN (MODE INFINITE) =====================

    /// <summary>True kalau jalan wajib region A menuju region T (menuju pulau awal, jadi semua pulau terhubung).</summary>
    private bool MandatoryEdge(int ax, int ay, int tx, int ty)
    {
        if (ax == 0 && ay == 0) return false;

        int dirx = ax == 0 ? 0 : (ax > 0 ? -1 : 1);
        int diry = ay == 0 ? 0 : (ay > 0 ? -1 : 1);

        bool horiz;
        if (ay == 0) horiz = true;
        else if (ax == 0) horiz = false;
        else horiz = Hash01(ax, ay, 50) < 0.5f;

        return horiz ? (tx == ax + dirx && ty == ay) : (tx == ax && ty == ay + diry);
    }

    /// <summary>Jalan dari region (rx,ry) ke kanan (horiz) atau ke atas.</summary>
    private PathEdge GetEdge(int rx, int ry, bool horiz)
    {
        long key = Key(rx, ry) ^ (horiz ? 0L : 0x4000000000000000L);
        if (edges.TryGetValue(key, out PathEdge e)) return e;

        e = new PathEdge();
        int bx = horiz ? rx + 1 : rx;
        int by = horiz ? ry : ry + 1;

        e.exists = MandatoryEdge(rx, ry, bx, by) || MandatoryEdge(bx, by, rx, ry) ||
                   Hash01(rx, ry, horiz ? 60 : 61) < extraConnectionChance;

        if (e.exists)
        {
            Island A = GetIsland(rx, ry), B = GetIsland(bx, by);
            e.a = new Vector2(A.cx, A.cy);
            e.b = new Vector2(B.cx, B.cy);

            Vector2 d = e.b - e.a;
            float len = d.magnitude;
            Vector2 perp = len > 0.001f ? new Vector2(-d.y, d.x) / len : Vector2.zero;
            float off = (Hash01(rx, ry, horiz ? 70 : 71) * 2f - 1f) * len * pathWiggle;
            e.m = (e.a + e.b) * 0.5f + perp * off;
        }

        edges[key] = e;
        return e;
    }

    private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float l2 = ab.sqrMagnitude;
        float t = l2 < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
        return (p - (a + ab * t)).magnitude;
    }

    private float PathElev(float px, float py, int rx, int ry)
    {
        float half = pathWidth * 0.5f;
        Vector2 p = new Vector2(px, py);
        float best = float.NegativeInfinity;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int h = 0; h < 2; h++)
                {
                    PathEdge e = GetEdge(rx + dx, ry + dy, h == 0);
                    if (!e.exists) continue;

                    float d = Mathf.Min(SegDist(p, e.a, e.m), SegDist(p, e.m, e.b));
                    float elev = half - d;
                    if (elev > best) best = elev;
                }
            }
        }
        return best;
    }

    // ===================== KLASIFIKASI SEL =====================

    /// <summary>Rumput atau pasir untuk sel darat dengan jarak elev (sel) dari tepi pulau.</summary>
    private byte LandKind(float elev, int gx, int gy)
    {
        float th = SandMargin + BeachVariation * ValueNoise(gx * 0.25f, gy * 0.25f, 90);
        return elev >= th ? KGrass : KSand;
    }

    /// <summary>Jenis sel di koordinat sel global (gx, gy): air, pasir, rumput, atau jalan. Murni fungsi dari seed.</summary>
    private byte Classify(int gx, int gy)
    {
        // Mode ROOM: satu pulau + 4 jalan pendek (lihat Ground_Generator_Zone_Islands.cs)
        if (roomMode) return ClassifyRoom(gx, gy);

        float px = gx + 0.5f, py = gy + 0.5f;

        if (roomLimitCells > 0f && (Mathf.Abs(px) > roomLimitCells || Mathf.Abs(py) > roomLimitCells))
            return KWater;

        int S = RegionSize;
        int rx = FloorDiv(gx + S / 2, S), ry = FloorDiv(gy + S / 2, S);

        float best = float.NegativeInfinity;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                float e = IslandElev(GetIsland(rx + dx, ry + dy), px, py);
                if (e > best) best = e;
            }
        }

        if (best >= 0f) return LandKind(best, gx, gy);
        if (PathElev(px, py, rx, ry) >= 0f) return KPath;
        return KWater;
    }

    /// <summary>
    /// Buang bentuk rumput yang tidak bisa digambar dengan 9 tile (ujung runcing, pita 1 sel, celah 1 sel).
    /// Dihitung di area chunk + padding, jadi hasilnya sama di semua chunk (tanpa sambungan).
    /// </summary>
    private static void CleanupGrass(byte[] kind, int W)
    {
        for (int it = 0; it < CleanIter; it++)
        {
            bool[] g = new bool[W * W];
            for (int i = 0; i < g.Length; i++) g[i] = kind[i] == KGrass;
            bool changed = false;

            for (int y = 0; y < W; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int i = x + y * W;
                    bool l = GAt(g, W, x - 1, y), r = GAt(g, W, x + 1, y);
                    bool t = GAt(g, W, x, y + 1), b = GAt(g, W, x, y - 1);
                    int n = (l ? 1 : 0) + (r ? 1 : 0) + (t ? 1 : 0) + (b ? 1 : 0);

                    if (g[i])
                    {
                        if (n <= 1 || (!l && !r) || (!t && !b)) { kind[i] = KSand; changed = true; }
                    }
                    else if (kind[i] == KSand)
                    {
                        if (n >= 3 || (l && r) || (t && b)) { kind[i] = KGrass; changed = true; }
                    }
                }
            }
            if (!changed) break;
        }
    }

    private static bool GAt(bool[] g, int W, int x, int y)
    {
        x = Mathf.Clamp(x, 0, W - 1);
        y = Mathf.Clamp(y, 0, W - 1);
        return g[x + y * W];
    }

    // ===================== PILIH VARIASI (deterministik per sel) =====================

    private Sprite PickAt(WeightedSprite[] list, float total, int gx, int gy, int salt, out int f)
    {
        f = randomFlip ? Mathf.Min(3, (int)(Hash01(gx, gy, salt + 11) * 4f)) : 0;

        if (list.Length == 1) return list[0].sprite;

        float h = Hash01(gx, gy, salt);
        if (total <= 0.0001f)
            return list[Mathf.Min(list.Length - 1, (int)(h * list.Length))].sprite;

        float r = h * total;
        float acc = 0f;
        foreach (WeightedSprite v in list)
        {
            acc += Mathf.Max(0f, v.percent);
            if (r < acc) return v.sprite;
        }
        return list[list.Length - 1].sprite;
    }

    // ===================== AIR =====================

    private bool PrepareWater(Vector2 ts)
    {
        waterSubs = null;
        waterCols = 0;
        waterRows = 0;

        if (sheetWater == null) return false;

        float ppuWater = Mathf.Max(1f, waterPixelsPerUnit);
        int cellW = Mathf.Max(1, Mathf.RoundToInt(ts.x * ppuWater));
        int cellH = Mathf.Max(1, Mathf.RoundToInt(ts.y * ppuWater));

        waterCols = sheetWater.width / cellW;
        waterRows = sheetWater.height / cellH;

        if (waterCols < 1 || waterRows < 1)
        {
            Debug.LogWarning($"[Ground_Generator_Zone] Gambar air ({sheetWater.width}x{sheetWater.height}) lebih kecil dari satu sel ({cellW}x{cellH} px). " +
                             "Periksa 'Water Pixels Per Unit'. Air dilewati.", this);
            return false;
        }

        float spritePpu = cellW / Mathf.Max(0.0001f, ts.x);
        waterSubs = new Sprite[waterCols * waterRows];

        for (int r = 0; r < waterRows; r++)
        {
            for (int c = 0; c < waterCols; c++)
            {
                Rect rect = new Rect(c * cellW, r * cellH, cellW, cellH);
                Sprite sp = Sprite.Create(sheetWater, rect, new Vector2(0.5f, 0.5f), spritePpu, 0, SpriteMeshType.FullRect);
                sp.name = "Water_" + c + "_" + r;
                sp.hideFlags = HideFlags.DontSave;
                createdAssets.Add(sp);
                waterSubs[c + r * waterCols] = sp;
            }
        }

        waterOffX = (int)(Hash01(7, 7, 901) * waterCols * 2f);
        waterOffY = (int)(Hash01(8, 8, 902) * waterRows * 2f);
        return true;
    }

    /// <summary>Potongan gambar air untuk sel global (gx, gy), berkesinambungan lintas chunk (juga untuk koordinat negatif).</summary>
    private Sprite WaterSpriteFor(int gx, int gy, out int f)
    {
        int ax = gx + waterOffX, ay = gy + waterOffY;
        int cx = FloorMod(ax, waterCols), cy = FloorMod(ay, waterRows);
        f = 0;

        if (mirrorWaterRepeat)
        {
            if ((FloorDiv(ax, waterCols) & 1) == 1) { cx = waterCols - 1 - cx; f |= 1; }
            if ((FloorDiv(ay, waterRows) & 1) == 1) { cy = waterRows - 1 - cy; f |= 2; }
        }

        return waterSubs[cx + cy * waterCols];
    }

    // ===================== GRADIEN PANTAI =====================

    /// <summary>Field air halus (0 = darat, 1 = air dalam): mask air di-blur Gaussian, S sampel per sel.</summary>
    private float[] BuildWaterField(bool[] water, int W, int S)
    {
        int fw = W * S;
        float[] a = new float[fw * fw];
        for (int y = 0; y < fw; y++)
            for (int x = 0; x < fw; x++)
                a[x + y * fw] = water[(x / S) + (y / S) * W] ? 1f : 0f;

        float sigma = Mathf.Max(0.5f, shoreFadeWidth / 3f * S);
        int radius = Mathf.CeilToInt(sigma * 3f);
        float[] k = new float[radius * 2 + 1];
        float sum = 0f;
        for (int i = 0; i < k.Length; i++)
        {
            float d = i - radius;
            k[i] = Mathf.Exp(-(d * d) / (2f * sigma * sigma));
            sum += k[i];
        }
        for (int i = 0; i < k.Length; i++) k[i] /= sum;

        float[] b = new float[a.Length];

        for (int y = 0; y < fw; y++)
        {
            int row = y * fw;
            for (int x = 0; x < fw; x++)
            {
                float acc = 0f;
                for (int j = -radius; j <= radius; j++)
                    acc += a[row + Mathf.Clamp(x + j, 0, fw - 1)] * k[j + radius];
                b[row + x] = acc;
            }
        }

        for (int x = 0; x < fw; x++)
        {
            for (int y = 0; y < fw; y++)
            {
                float acc = 0f;
                for (int j = -radius; j <= radius; j++)
                    acc += b[x + Mathf.Clamp(y + j, 0, fw - 1) * fw] * k[j + radius];
                a[x + y * fw] = acc;
            }
        }
        return a;
    }

    private float ShoreAlpha(float f)
    {
        float t = Mathf.Clamp01((f - 0.03f) / 0.94f);
        float a = t * t * (3f - 2f * t);
        if (Mathf.Abs(shoreFadeCurve - 1f) > 0.001f) a = Mathf.Pow(a, Mathf.Max(0.05f, shoreFadeCurve));
        return a;
    }

    private ShoreSource GetShoreSource(Sprite s)
    {
        if (shoreSources.TryGetValue(s, out ShoreSource cached)) return cached;

        Color32[] px = ReadSprite(s, out int sw, out int sh);
        ShoreSource src = null;
        if (px != null)
        {
            src = new ShoreSource
            {
                px = px,
                w = sw,
                h = sh,
                ppu = s.pixelsPerUnit,
                filter = s.texture != null ? s.texture.filterMode : FilterMode.Bilinear
            };
        }
        shoreSources[s] = src;
        return src;
    }

    /// <summary>
    /// Bakar satu sprite air dengan alpha dari field halus. (ci, cj) = indeks sel di area chunk + padding.
    /// Texture hasil dimiliki chunk (dibuang saat chunk di-unload).
    /// </summary>
    private Sprite BakeWaterShore(Sprite src, int f, float[] field, int fw, int fh, int ci, int cj, int S,
                                  List<Object> owner, int gx, int gy)
    {
        if (src == null) return null;
        ShoreSource ss = GetShoreSource(src);
        if (ss == null) return null;

        int sw = ss.w, sh = ss.h;
        int ow = sw, oh = sh;
        if (shoreBakeResolution > 0 && sw > shoreBakeResolution)
        {
            ow = shoreBakeResolution;
            oh = Mathf.Max(1, Mathf.RoundToInt(sh * (float)ow / sw));
        }

        Color32[] outPx = new Color32[ow * oh];

        int[] x0s = new int[ow], x1s = new int[ow], sxs = new int[ow];
        float[] txs = new float[ow];
        for (int px = 0; px < ow; px++)
        {
            float fx = (ci + (px + 0.5f) / ow) * S - 0.5f;
            int x0 = Mathf.FloorToInt(fx);
            txs[px] = fx - x0;
            x0s[px] = Mathf.Clamp(x0, 0, fw - 1);
            x1s[px] = Mathf.Clamp(x0 + 1, 0, fw - 1);

            int sx = Mathf.Min(sw - 1, (int)((px + 0.5f) * sw / ow));
            sxs[px] = (f & 1) != 0 ? sw - 1 - sx : sx;
        }

        for (int py = 0; py < oh; py++)
        {
            float fy = (cj + (py + 0.5f) / oh) * S - 0.5f;
            int y0 = Mathf.FloorToInt(fy);
            float ty = fy - y0;
            int row0 = Mathf.Clamp(y0, 0, fh - 1) * fw;
            int row1 = Mathf.Clamp(y0 + 1, 0, fh - 1) * fw;

            int sy = Mathf.Min(sh - 1, (int)((py + 0.5f) * sh / oh));
            int srcY = (f & 2) != 0 ? sh - 1 - sy : sy;

            for (int px = 0; px < ow; px++)
            {
                float tx = txs[px];
                float v0 = Mathf.Lerp(field[row0 + x0s[px]], field[row0 + x1s[px]], tx);
                float v1 = Mathf.Lerp(field[row1 + x0s[px]], field[row1 + x1s[px]], tx);
                float a = ShoreAlpha(Mathf.Lerp(v0, v1, ty));

                Color32 c = ss.px[srcY * sw + sxs[px]];
                c.a = (byte)Mathf.RoundToInt(c.a * a);
                outPx[py * ow + px] = c;
            }
        }

        Texture2D tex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
        tex.filterMode = ss.filter;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.DontSave;
        tex.SetPixels32(outPx);
        tex.Apply(false, true);

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, ow, oh), new Vector2(0.5f, 0.5f), ss.ppu * ow / sw, 0, SpriteMeshType.FullRect);
        sp.name = "WaterShore_" + gx + "_" + gy;
        sp.hideFlags = HideFlags.DontSave;

        owner.Add(tex);
        owner.Add(sp);
        return sp;
    }

    // ===================== GELOMBANG =====================

    private void PrepareWaveMaterial()
    {
        waveMaterial = null;
        if (!WaterActive || !enableWaves) return;

        Shader sh = waveShader != null ? waveShader : Shader.Find("Ground/WaterWave");
        if (sh == null)
        {
            Debug.LogWarning("[Ground_Generator_Zone] Efek gelombang dilewati: shader 'Ground/WaterWave' tidak ditemukan. " +
                             "Taruh Ground_WaterWave.shader di folder Assets lalu assign ke field 'Wave Shader'.", this);
            return;
        }
        if (!sh.isSupported)
        {
            Debug.LogWarning("[Ground_Generator_Zone] Shader gelombang tidak didukung di platform ini. Air dibuat tanpa animasi.", this);
            return;
        }

        Vector3 o = rootT.position;
        Vector3 sc = rootT.lossyScale;

        Material m = new Material(sh);
        m.name = "WaterWave_Runtime";
        m.hideFlags = HideFlags.DontSave;
        m.SetVector("_GridOrigin", new Vector4(o.x, o.y, 0f, 0f));
        m.SetVector("_CellSize", new Vector4(tileSize.x * Mathf.Abs(sc.x), tileSize.y * Mathf.Abs(sc.y), 0f, 0f));
        m.SetFloat("_WaveAmp", waveAmplitude);
        m.SetFloat("_WaveFreq", waveFrequency);
        m.SetFloat("_WaveSpeed", waveSpeed);
        m.SetFloat("_Shimmer", shimmerStrength);
        m.SetFloat("_ShoreWave", shoreWaveAmount);
        m.SetFloat("_EdgeFade", waveEdgeFade);

        createdAssets.Add(m);
        waveMaterial = m;
    }

    // ===================== PERALIHAN SEAMLESS =====================

    private static readonly string[] RoleNames =
        { "kiri-atas", "atas", "kanan-atas", "kiri", "tengah", "kanan", "kiri-bawah", "bawah", "kanan-bawah" };

    private static readonly float[][] ExpectedEdges =
    {
        new float[] { 1f, .5f, 1f, .5f },  // kiri-atas
        new float[] { 1f, 0f, .5f, .5f },  // atas
        new float[] { 1f, .5f, .5f, 1f },  // kanan-atas
        new float[] { .5f, .5f, 1f, 0f },  // kiri
        new float[] { 0f, 0f, 0f, 0f },    // tengah
        new float[] { .5f, .5f, 0f, 1f },  // kanan
        new float[] { .5f, 1f, 1f, .5f },  // kiri-bawah
        new float[] { 0f, 1f, .5f, .5f },  // bawah
        new float[] { .5f, 1f, .5f, 1f },  // kanan-bawah
    };

    private static readonly int[] NotchA = { 1, 1, 7, 7 };
    private static readonly int[] NotchB = { 3, 5, 3, 5 };

    private static bool IsGrass(Color32 c) { return c.g > c.r + 8; }

    private void PrepareTransition()
    {
        useSynth = false;
        sandBasePx = null;
        for (int i = 0; i < 9; i++) { roleSprite[i] = transition[i]; rolePx[i] = null; }

        if (!autoDetectTransition && !synthesizeInnerCorners) return;
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;

        Color32[][] px = new Color32[9][];
        int w = 0, h = 0;
        for (int i = 0; i < 9; i++)
        {
            px[i] = ReadSprite(transition[i], out int sw, out int sh);
            if (px[i] == null) return;

            if (i == 0) { w = sw; h = sh; }
            else if (sw != w || sh != h)
            {
                Debug.LogWarning("[Ground_Generator_Zone] Ukuran 9 tile peralihan tidak sama. Deteksi otomatis dan sudut dalam dilewati.", this);
                return;
            }
        }

        int[] map = { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
        float[][] feat = new float[9][];
        for (int i = 0; i < 9; i++) feat[i] = EdgeFeature(px[i], w, h);

        if (autoDetectTransition)
        {
            int[] cur = new int[9];
            bool[] used = new bool[9];
            float bestCost = float.MaxValue;
            AssignRoles(0, 0f, feat, used, cur, map, ref bestCost);

            bool changed = false;
            for (int role = 0; role < 9; role++) if (map[role] != role) changed = true;
            if (changed)
                Debug.Log("[Ground_Generator_Zone] Urutan tile peralihan tidak sesuai isi gambarnya, disusun ulang otomatis (array di Inspector tidak diubah).", this);
        }

        List<string> bad = new List<string>();
        for (int role = 0; role < 9; role++)
        {
            roleSprite[role] = transition[map[role]];
            rolePx[role] = px[map[role]];

            float[] f = feat[map[role]];
            for (int k = 0; k < 4; k++)
            {
                float e = ExpectedEdges[role][k];
                if ((e >= 1f && f[k] < 0.7f) || (e <= 0f && f[k] > 0.3f)) { bad.Add(RoleNames[role]); break; }
            }
        }
        if (bad.Count > 0)
            Debug.LogWarning($"[Ground_Generator_Zone] Tepi tile peralihan ({string.Join(", ", bad)}) tidak seperti yang diharapkan " +
                             "(sisi luar harus rumput penuh, sisi dalam harus pasir penuh). Kalau di game ada garis lurus, periksa gambar tile ini.", this);

        texW = w;
        texH = h;
        ppu = roleSprite[0].pixelsPerUnit;

        if (!synthesizeInnerCorners) return;

        Sprite sandSprite = sand.Where(v => v != null && v.sprite != null).Select(v => v.sprite).First();
        sandBasePx = ReadSprite(sandSprite, out int sandW, out int sandH);
        if (sandBasePx != null && sandW == w && sandH == h) useSynth = true;
        else Debug.LogWarning("[Ground_Generator_Zone] Ukuran sprite pasir berbeda dari tile peralihan. Sudut dalam tidak dibuat.", this);
    }

    private static void AssignRoles(int role, float cost, float[][] feat, bool[] used, int[] cur, int[] best, ref float bestCost)
    {
        if (cost >= bestCost) return;
        if (role == 9)
        {
            bestCost = cost;
            System.Array.Copy(cur, best, 9);
            return;
        }

        for (int t = 0; t < 9; t++)
        {
            if (used[t]) continue;

            float c = 0f;
            for (int k = 0; k < 4; k++)
            {
                float d = feat[t][k] - ExpectedEdges[role][k];
                c += d * d;
            }

            used[t] = true;
            cur[role] = t;
            AssignRoles(role + 1, cost + c, feat, used, cur, best, ref bestCost);
            used[t] = false;
        }
    }

    private static float[] EdgeFeature(Color32[] px, int w, int h)
    {
        int band = Mathf.Max(2, Mathf.Min(w, h) / 64);
        int cT = 0, cB = 0, cL = 0, cR = 0;

        for (int b = 0; b < band; b++)
        {
            for (int x = 0; x < w; x++)
            {
                if (IsGrass(px[(h - 1 - b) * w + x])) cT++;
                if (IsGrass(px[b * w + x])) cB++;
            }
            for (int y = 0; y < h; y++)
            {
                if (IsGrass(px[y * w + b])) cL++;
                if (IsGrass(px[y * w + (w - 1 - b)])) cR++;
            }
        }

        float nH = band * w, nV = band * h;
        return new[] { cT / nH, cB / nH, cL / nV, cR / nV };
    }

    /// <summary>Baca piksel sebuah sprite lewat GPU, jadi tidak perlu Read/Write Enabled di texture.</summary>
    private static Color32[] ReadSprite(Sprite s, out int w, out int h)
    {
        w = 0;
        h = 0;
        if (s == null || s.texture == null) return null;

        Rect r = s.textureRect;
        w = Mathf.RoundToInt(r.width);
        h = Mathf.RoundToInt(r.height);

        Texture2D src = s.texture;
        RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        Texture2D tmp = new Texture2D(w, h, TextureFormat.RGBA32, false);

        try
        {
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            tmp.ReadPixels(new Rect(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), w, h), 0, 0);
            return tmp.GetPixels32();
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            DestroyObj(tmp);
        }
    }

    private Sprite GetComposite(int baseId, int notch)
    {
        int key = baseId * 16 + notch;
        if (composites.TryGetValue(key, out Sprite cached) && cached != null) return cached;

        Color32[] basePx = baseId < 9 ? rolePx[baseId] : sandBasePx;
        Color32[] outPx = (Color32[])basePx.Clone();

        for (int i = 0; i < outPx.Length; i++)
        {
            for (int k = 0; k < 4; k++)
            {
                if ((notch & (1 << k)) == 0) continue;

                Color32 a = rolePx[NotchA[k]][i];
                if (IsGrass(a) && IsGrass(rolePx[NotchB[k]][i])) { outPx[i] = a; break; }
            }
        }

        Texture2D tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false);
        tex.filterMode = roleSprite[0].texture.filterMode;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.DontSave;
        tex.SetPixels32(outPx);
        tex.Apply(false, true);

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, texW, texH), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
        sp.name = "InnerCorner_" + baseId + "_" + notch;
        sp.hideFlags = HideFlags.DontSave;

        createdAssets.Add(tex);
        createdAssets.Add(sp);
        composites[key] = sp;
        return sp;
    }

    // ===================== CLEAR =====================

    [ContextMenu("Clear Ground")]
    public void Clear()
    {
        HasGenerated = false;
        ShoreCellCount = 0;
        waterReady = false;
        streamDirty = false;
        lastCenter = new Vector2Int(int.MinValue, int.MinValue);

        foreach (Chunk ch in chunks.Values)
            foreach (Object o in ch.assets) DestroyObj(o);
        chunks.Clear();

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c != null && c.name == RootName)
            {
                c.name = RootName + "_old";
                DestroyObj(c.gameObject);
            }
        }
        rootGO = null;
        rootT = null;
        gridComp = null;
        groundTm = null;
        waterTm = null;

        foreach (Tile t in sharedTiles.Values) DestroyObj(t);
        sharedTiles.Clear();

        foreach (Object o in createdAssets) DestroyObj(o);
        createdAssets.Clear();
        composites.Clear();
        shoreSources.Clear();
        waveMaterial = null;
        waterSubs = null;

        islands.Clear();
        edges.Clear();
        roomLayout = null;
    }

    private static void DestroyObj(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    // ===================== EDITOR =====================

    private void OnValidate()
    {
        if (waterPixelsPerUnit < 1f) waterPixelsPerUnit = 1f;

#if UNITY_EDITOR
        LoadAll(false);
#endif
    }

#if UNITY_EDITOR
    [ContextMenu("Muat Ulang Semua Sprite dari Sheet")]
    private void ReloadAll()
    {
        LoadAll(true);
        UnityEditor.EditorUtility.SetDirty(this);
    }

    private void LoadAll(bool force)
    {
        if (waveShader == null)
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets("Ground_WaterWave t:Shader");
            if (guids.Length > 0)
                waveShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        grass = LoadVariants(new[] { sheetGrass, sheetGrass2 }, grass, force);
        sand = LoadVariants(new[] { sheetSand }, sand, force);
        pathTiles = LoadVariants(new[] { sheetPath }, pathTiles, force);

        if (sheetTransition != null)
        {
            string path = UnityEditor.AssetDatabase.GetAssetPath(sheetTransition);
            bool ok = transition != null && transition.Length == 9 && transition.All(s => s != null) &&
                      UnityEditor.AssetDatabase.GetAssetPath(transition[0]) == path;

            if (force || !ok)
            {
                Sprite[] loaded = LoadSprites(sheetTransition);
                if (loaded.Length >= 9) transition = loaded.Take(9).ToArray();
                else if (loaded.Length > 0)
                    Debug.LogWarning($"[Ground_Generator_Zone] Sheet peralihan hanya punya {loaded.Length} sprite, butuh 9 (slice 3 x 3).", this);
            }
        }
    }

    private Sprite[] LoadSprites(Texture2D sheet)
    {
        string path = UnityEditor.AssetDatabase.GetAssetPath(sheet);
        return UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(sp =>
            {
                int i = sp.name.LastIndexOf('_');
                return (i >= 0 && int.TryParse(sp.name.Substring(i + 1), out int n)) ? n : 0;
            })
            .ToArray();
    }

    private List<WeightedSprite> LoadVariants(Texture2D[] sheetsIn, List<WeightedSprite> current, bool force)
    {
        List<Texture2D> sheets = new List<Texture2D>();
        foreach (Texture2D s in sheetsIn)
            if (s != null && !sheets.Contains(s)) sheets.Add(s);
        if (sheets.Count == 0) return current;

        List<string> paths = sheets.Select(s => UnityEditor.AssetDatabase.GetAssetPath(s)).ToList();

        if (!force && current != null && current.Count > 0 &&
            current.All(v => v != null && v.sprite != null && paths.Contains(UnityEditor.AssetDatabase.GetAssetPath(v.sprite))) &&
            paths.All(p => current.Any(v => v != null && v.sprite != null && UnityEditor.AssetDatabase.GetAssetPath(v.sprite) == p)))
            return current;

        List<Sprite[]> perSheet = new List<Sprite[]>();
        foreach (Texture2D s in sheets)
        {
            Sprite[] loaded = LoadSprites(s);
            if (loaded.Length == 0)
            {
                Debug.LogWarning($"[Ground_Generator_Zone] Tidak ada sprite di {s.name}. Pastikan Sprite Mode = Multiple, sudah di-Slice, lalu Apply.", this);
                continue;
            }
            perSheet.Add(loaded);
        }
        if (perSheet.Count == 0) return current;

        Dictionary<string, float> old = new Dictionary<string, float>();
        if (current != null)
            foreach (WeightedSprite v in current)
                if (v != null && v.sprite != null && !old.ContainsKey(v.sprite.name)) old[v.sprite.name] = v.percent;

        float sheetShare = 100f / perSheet.Count;
        List<WeightedSprite> result = new List<WeightedSprite>();
        foreach (Sprite[] loaded in perSheet)
        {
            float others = loaded.Length > 1 ? sheetShare * 0.6f / (loaded.Length - 1) : sheetShare;
            for (int i = 0; i < loaded.Length; i++)
            {
                float def = (i == 0 && loaded.Length > 1) ? sheetShare * 0.4f : others;
                result.Add(new WeightedSprite
                {
                    label = loaded[i].name,
                    sprite = loaded[i],
                    percent = old.TryGetValue(loaded[i].name, out float p) ? p : def
                });
            }
        }
        return result;
    }
#endif
}