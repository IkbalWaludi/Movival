using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Generator tanah: rumput + satu area pasir, atau (kalau Enable Water aktif) rumput + pantai pasir + laut besar.
///
/// Mode air: laut besar di satu sisi atau pojok map. Pasir menjadi pantai yang mengelilingi laut
/// di sisi daratan, jadi urutannya: rumput -> peralihan -> pasir -> air (di ujung map).
/// Rumput tidak pernah menyentuh air (selalu ada pasir minimal Sand Margin sel di antaranya).
///
/// FITUR - Gradien Pantai (Shore Blend), versi halus:
/// Garis pantai dihitung sebagai field halus (water mask di-blur Gaussian), BUKAN per tile, jadi tepinya bulat dan
/// tidak bertangga. Air digambar dengan alpha yang memudar perlahan ke arah pasir (pasir selalu ada di bawahnya),
/// jadi pasir -> air menyatu seperti blur lembut tanpa garis tajam.
///
/// FITUR - Efek Gelombang Air (subtle), butuh file Ground_WaterWave.shader:
/// Air digambar di layer sendiri dengan shader yang memberi riak UV halus, kilau lembut, dan garis pantai yang
/// maju-mundur pelan. Rumput dan pasir tidak ikut bergelombang.
///
/// FITUR BARU - Area Aman Player:
/// Saat generate, air tidak akan dibuat di dekat posisi player (Keep Water Away From Player). Bentuk zona
/// diundi ulang sampai air jauh dari player, jadi player tidak pernah mulai di dalam air.
///
/// FITUR BARU - Deteksi garis pantai halus:
/// WaterAlphaAtCell(cx, cy) memberi alpha air di titik mana pun (sama persis dengan yang digambar), dipakai
/// Map_Bounds supaya player berhenti tepat di transisi pasir -> air.
///
/// Butuh sprite sheet:
///  - Rumput    : di-slice 3 x 3 (variasi dipilih acak sesuai persentase)
///  - Pasir     : di-slice 3 x 3
///  - Peralihan : 9 tile pinggiran rumput-pasir (urutan Unity: kiri-atas, atas, kanan-atas, kiri, tengah, kanan, kiri-bawah, bawah, kanan-bawah)
///  - Air       : SATU gambar utuh (tidak perlu di-slice), mis. 1536 x 1356 px, 256 pixel per unit.
///                Dipotong otomatis saat runtime per sel (256 x 256 px = 1 unit = 1 sel).
///
/// Cara pakai: tempel di GameObject kosong, drag PNG ke field Sheet, lalu Play
/// (atau klik kanan komponen > Generate Ground).
///
/// GroundWorldRect / HasGenerated / Generated sama seperti Ground_Generator, jadi Map_Bounds tetap bisa dipakai.
/// Tambahan: WaterCells dan IsWaterCell(x, y) supaya player/zombie bisa dilarang masuk air.
/// </summary>
public class Ground_Generator_Zone : MonoBehaviour
{
    public enum OutputMode { Tilemap, GameObjects }
    public enum SandPlacement { Random, Side, Corner, Center }
    public enum ShapeStyle { Natural, Rectangle }

    [System.Serializable]
    public class WeightedSprite
    {
        public string label;
        public Sprite sprite;
        [Range(0f, 100f)] public float percent = 10f;
    }

    private const string RootName = "Ground_Generated";
    private const string OverlayName = "Ground_WaterOverlay";

    [Header("Sprite Sheet (PNG induk, di-slice 3 x 3)")]
    [Tooltip("Rumput sheet 1.")]
    public Texture2D sheetGrass;
    [Tooltip("Rumput sheet 2 (opsional): PNG rumput kedua. Variasinya digabung dengan sheet 1.")]
    public Texture2D sheetGrass2;
    public Texture2D sheetSand;
    public Texture2D sheetTransition;

    [Header("Variasi (terisi otomatis dari sheet)")]
    public List<WeightedSprite> grass = new List<WeightedSprite>();
    public List<WeightedSprite> sand = new List<WeightedSprite>();

    [Tooltip("9 tile peralihan. Urutan: 0 kiri-atas, 1 atas, 2 kanan-atas, 3 kiri, 4 tengah (tidak dipakai), " +
             "5 kanan, 6 kiri-bawah, 7 bawah, 8 kanan-bawah. Tile 'atas' = rumput di atas, pasir di bawah.")]
    public Sprite[] transition = new Sprite[9];

    [Header("Area Map")]
    [Min(5)] public int gridWidth = 30;
    [Min(5)] public int gridHeight = 20;
    public bool centerOnThis = true;

    [Header("Area Pasir / Zona Pantai")]
    [Tooltip("Posisi zona pasir (atau zona laut kalau air aktif). Kalau air aktif, Center otomatis dipakai sebagai Side karena laut harus di ujung map.")]
    public SandPlacement placement = SandPlacement.Random;
    [Tooltip("Ukuran minimal area pasir sebagai bagian dari ukuran map (0.3 = 30%). Tidak dipakai kalau air aktif (pakai Min Water Zone Fraction).")]
    [Range(0.1f, 0.9f)] public float minSizeFraction = 0.3f;
    [Tooltip("Ukuran maksimal area pasir sebagai bagian dari ukuran map. Tidak dipakai kalau air aktif.")]
    [Range(0.1f, 0.9f)] public float maxSizeFraction = 0.6f;

    [Header("Bentuk Area Pasir / Laut")]
    [Tooltip("Natural = bentuk organik (miring/melengkung/bergelombang). Rectangle = persegi panjang.")]
    public ShapeStyle shape = ShapeStyle.Natural;
    [Tooltip("Seberapa bergelombang tepi. 0 = halus, makin besar makin tidak beraturan.")]
    [Range(0f, 0.6f)] public float edgeRoughness = 0.25f;
    [Tooltip("Kemiringan acak maksimal (derajat). Tiap generate dipilih acak antara -nilai dan +nilai, jadi kadang lurus kadang miring.")]
    [Range(0f, 45f)] public float maxTiltDegrees = 30f;
    [Tooltip("0 = cenderung bulat/oval, 1 = cenderung kotak dengan sisi lurus. Nilai acak antara 0 dan angka ini dipakai tiap generate.")]
    [Range(0f, 1f)] public float squareness = 0.5f;

    [Header("Zona Air (laut + pantai)")]
    [Tooltip("Aktifkan laut besar di satu sisi atau pojok map. Pasir menjadi pantai yang mengelilingi laut di sisi daratan.")]
    public bool enableWater = true;
    [Tooltip("Gambar air utuh (single image, tidak perlu di-slice). Contoh: 1536 x 1356 px.")]
    public Texture2D sheetWater;
    [Tooltip("Pixel per unit gambar air. 256 = satu sel 1 unit memakai potongan 256 x 256 px.")]
    public float waterPixelsPerUnit = 256f;
    [Tooltip("Ukuran minimal zona laut + pantai sebagai bagian dari ukuran map. Makin besar, makin banyak air.")]
    [Range(0.2f, 0.95f)] public float minWaterZoneFraction = 0.45f;
    [Tooltip("Ukuran maksimal zona laut + pantai sebagai bagian dari ukuran map.")]
    [Range(0.2f, 0.95f)] public float maxWaterZoneFraction = 0.7f;
    [Tooltip("Lebar minimal pantai pasir antara rumput dan air (dalam sel). 3 = 1 tile peralihan + 2 sel pasir biasa. Air tidak akan pernah menyentuh rumput.")]
    [Range(1, 6)] public int sandMargin = 3;
    [Tooltip("Tambahan lebar pantai secara acak (dalam sel), supaya pantai tidak seragam. 0 = lebar pantai selalu sama.")]
    [Range(0f, 6f)] public float beachVariation = 2f;
    [Tooltip("Kalau zona air lebih besar dari gambar (6 x 5 sel), gambar diulang dengan dicerminkan supaya sambungannya mulus. Matikan kalau gambar air memang tileable.")]
    public bool mirrorWaterRepeat = true;

    [Header("Area Aman Player (tanpa air saat mulai)")]
    [Tooltip("Air tidak dibuat di dekat player. Bentuk laut diundi ulang sampai air jauh dari posisi player saat generate.")]
    public bool keepWaterAwayFromPlayer = true;
    [Tooltip("Transform player. Kosong = dicari otomatis (komponen Player_Movement di scene).")]
    public Transform playerTransform;
    [Tooltip("Jarak aman dari player ke air (dalam sel). Sudah ditambah otomatis dengan lebar gradien pantai.")]
    [Range(0f, 12f)] public float playerSafeRadius = 3f;

    [Header("Gradien Pantai (pasir <-> air, halus seperti blur)")]
    [Tooltip("Air memudar halus ke pasir. Garis pantai dibulatkan otomatis (tidak bertangga per tile).")]
    public bool enableShoreBlend = true;
    [Tooltip("Lebar area pudar dari pasir penuh sampai air penuh (dalam sel). Makin besar makin lembut/blur. Disarankan lebih kecil dari Sand Margin.")]
    [Range(0.4f, 4f)] public float shoreFadeWidth = 2f;
    [Tooltip("Bentuk kurva pudar. 1 = normal. Di atas 1 = air lebih transparan (pasir lebih dominan). Di bawah 1 = air lebih dominan.")]
    [Range(0.5f, 2f)] public float shoreFadeCurve = 1f;
    [Tooltip("Resolusi field halus per sel. Makin besar makin halus tapi makin berat saat generate (map besar: pakai 4-8).")]
    [Range(4, 16)] public int shoreFieldResolution = 8;

    [Header("Efek Gelombang Air (subtle)")]
    [Tooltip("Aktifkan animasi gelombang pada air. Butuh Wave Shader (Ground_WaterWave.shader).")]
    public bool enableWaves = true;
    [Tooltip("Shader Ground/WaterWave. Terisi otomatis di Editor kalau file Ground_WaterWave.shader ada di project. " +
             "Assign manual supaya pasti ikut di build.")]
    public Shader waveShader;
    [Tooltip("Kekuatan riak (dalam satuan sel). 0.015 = sangat halus. Naikkan pelan-pelan kalau mau lebih terlihat.")]
    [Range(0f, 0.06f)] public float waveAmplitude = 0.015f;
    [Tooltip("Kerapatan gelombang (jumlah gelombang per sel). Kecil = gelombang lebar dan tenang.")]
    [Range(0.3f, 4f)] public float waveFrequency = 1.2f;
    [Tooltip("Kecepatan animasi. 0 = diam.")]
    [Range(0f, 3f)] public float waveSpeed = 0.5f;
    [Tooltip("Kilau putih lembut yang bergerak di permukaan air. 0 = mati.")]
    [Range(0f, 0.3f)] public float shimmerStrength = 0.08f;
    [Tooltip("Seberapa jauh garis pantai maju-mundur (hanya di area gradien pantai). 0 = diam.")]
    [Range(0f, 0.4f)] public float shoreWaveAmount = 0.12f;
    [Tooltip("Lebar area di dekat batas sel (satuan sel) di mana riak diredam ke 0, supaya sambungan antar tile tidak terlihat.")]
    [Range(0.02f, 0.4f)] public float waveEdgeFade = 0.12f;

    [Header("Random")]
    public int seed = 12345;
    public bool randomSeedEachPlay = true;
    [Tooltip("Balik tile rumput/pasir secara acak. Tile peralihan tidak pernah dibalik.")]
    public bool randomFlip = false;
    [Tooltip("Usahakan tile rumput/pasir yang sama persis tidak bersebelahan (kiri/atas).")]
    public bool avoidAdjacentRepeat = true;

    [Header("Peralihan Seamless")]
    [Tooltip("Kenali otomatis posisi tiap tile peralihan dari isi gambarnya (tepi mana yang rumput), jadi urutan slice yang beda tidak masalah.")]
    public bool autoDetectTransition = true;
    [Tooltip("Buat tile sudut dalam otomatis dari tile peralihan, supaya tepi yang cekung/bertangga tidak terpotong lurus.")]
    public bool synthesizeInnerCorners = true;

    [Header("Output")]
    public OutputMode mode = OutputMode.Tilemap;
    [Tooltip("Opsional (mode Tilemap): pakai Tilemap milik sendiri. Kosong = dibuat otomatis.")]
    public Tilemap tilemap;
    public bool saveInScene = false;
    public string sortingLayerName = "Default";
    public int sortingOrder = -100;
    public bool generateOnStart = true;

    // ===== Info hasil generate =====

    public bool HasGenerated { get; private set; }

    /// <summary>Persegi world yang ditutupi tanah.</summary>
    public Rect GroundWorldRect { get; private set; }

    /// <summary>Kotak pembatas zona pasir + air (seluruh zona non-rumput) dalam koordinat sel (0,0 = kiri-bawah map). Valid kalau HasGenerated.</summary>
    public RectInt SandCells { get; private set; }

    /// <summary>Kotak pembatas zona air dalam koordinat sel. Ukuran 0 kalau tidak ada air.</summary>
    public RectInt WaterCells { get; private set; }

    /// <summary>True kalau generate terakhir menghasilkan zona air.</summary>
    public bool HasWater { get { return waterMask != null; } }

    /// <summary>Jumlah sel pasir yang diberi gradien ke air pada generate terakhir.</summary>
    public int ShoreCellCount { get; private set; }

    public event System.Action Generated;

    private readonly List<Tile> createdTiles = new List<Tile>();

    // Peran tile peralihan (hasil deteksi) + piksel untuk membuat sudut dalam
    private readonly Sprite[] roleSprite = new Sprite[9];
    private readonly Color32[][] rolePx = new Color32[9][];
    private Color32[] sandBasePx;
    private int texW, texH;
    private float ppu;
    private bool useSynth;
    private readonly Dictionary<int, Sprite> composites = new Dictionary<int, Sprite>();
    private readonly List<Object> createdAssets = new List<Object>();

    private bool[] sandMask;   // seluruh zona non-rumput (pasir + air)
    private bool[] waterMask;  // hanya air
    private int maskW, maskH;

    // Field air halus (hasil blur) dari generate terakhir, dipakai juga untuk deteksi garis pantai
    private float[] shoreField;
    private int shoreFieldS;

    // Potongan gambar air (dibuat saat runtime dari satu texture)
    private Sprite[] waterSubs;
    private int waterCols, waterRows;
    private int waterOffX, waterOffY;

    // Gradien pantai
    private class ShoreSource
    {
        public Color32[] px;
        public int w, h;
        public float ppu;
        public FilterMode filter;
    }
    private readonly Dictionary<Sprite, ShoreSource> shoreSources = new Dictionary<Sprite, ShoreSource>();
    private GameObject overlayGO; // layer air (tilemap terpisah di atas tanah, hanya dipakai mode Tilemap)
    private Material waveMaterial;   // material shader gelombang (null = air tanpa animasi)

    private bool WaterActive { get { return enableWater && sheetWater != null; } }

    private bool ShoreBlendActive
    {
        get
        {
            return enableShoreBlend &&
                   SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                   !(mode == OutputMode.GameObjects && saveInScene);
        }
    }

    /// <summary>True kalau sel (x, y) adalah pasir (air tidak dihitung). (0,0) = kiri-bawah map. Valid setelah generate.</summary>
    public bool IsSandCell(int x, int y)
    {
        if (sandMask == null || x < 0 || y < 0 || x >= maskW || y >= maskH) return false;
        int i = x + y * maskW;
        return sandMask[i] && !(waterMask != null && waterMask[i]);
    }

    /// <summary>True kalau sel (x, y) adalah air. (0,0) = kiri-bawah map. Valid setelah generate.</summary>
    public bool IsWaterCell(int x, int y)
    {
        if (waterMask == null || x < 0 || y < 0 || x >= maskW || y >= maskH) return false;
        return waterMask[x + y * maskW];
    }

    /// <summary>
    /// Alpha air (0 = pasir, 1 = air penuh) di titik (cx, cy) dalam satuan sel, kontinu (0,0 = pojok kiri-bawah map).
    /// Nilainya sama persis dengan alpha air yang digambar (gradien pantai), jadi alpha 0.5 = garis pantai yang terlihat.
    /// Kalau gradien pantai mati, nilainya 0 atau 1 sesuai sel air. 0 di luar map atau kalau tidak ada air.
    /// </summary>
    public float WaterAlphaAtCell(float cx, float cy)
    {
        if (waterMask == null || cx < 0f || cy < 0f || cx >= maskW || cy >= maskH) return 0f;

        if (shoreField == null)
            return waterMask[Mathf.FloorToInt(cx) + Mathf.FloorToInt(cy) * maskW] ? 1f : 0f;

        int S = shoreFieldS;
        int fw = maskW * S, fh = maskH * S;

        float fx = cx * S - 0.5f;
        float fy = cy * S - 0.5f;
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0, ty = fy - y0;

        int x0c = Mathf.Clamp(x0, 0, fw - 1), x1c = Mathf.Clamp(x0 + 1, 0, fw - 1);
        int row0 = Mathf.Clamp(y0, 0, fh - 1) * fw;
        int row1 = Mathf.Clamp(y0 + 1, 0, fh - 1) * fw;

        float v0 = Mathf.Lerp(shoreField[row0 + x0c], shoreField[row0 + x1c], tx);
        float v1 = Mathf.Lerp(shoreField[row1 + x0c], shoreField[row1 + x1c], tx);
        return ShoreAlpha(Mathf.Lerp(v0, v1, ty));
    }

    private void Start()
    {
        if (!generateOnStart) return;
        if (randomSeedEachPlay) seed = Random.Range(0, int.MaxValue);
        Generate();
    }

    private void OnDestroy()
    {
        foreach (Tile t in createdTiles) if (t != null) Destroy(t);
        createdTiles.Clear();
        ClearComposites();
        if (overlayGO != null) Destroy(overlayGO);
        overlayGO = null;
    }

    // ===================== GENERATE =====================

    [ContextMenu("Generate Ground")]
    public void Generate()
    {
        if (!Validate()) return;

        Clear();

        int w = Mathf.Max(5, gridWidth);
        int h = Mathf.Max(5, gridHeight);
        System.Random rng = new System.Random(seed);

        PrepareTransition();

        Vector2 tileSize = grass.First(v => v.sprite != null).sprite.bounds.size;

        if (WaterActive && placement == SandPlacement.Center)
            Debug.Log("[Ground_Generator_Zone] Zona air aktif, jadi laut tidak bisa di tengah map (harus di ujung map). Placement Center dipakai sebagai Side.", this);

        // Posisi player (dalam sel) supaya air tidak dibuat di dekatnya
        Vector2 spawn = Vector2.zero;
        bool hasSpawn = WaterActive && keepWaterAwayFromPlayer && TryGetPlayerCell(w, h, out spawn);
        float safeRadius = playerSafeRadius + (enableShoreBlend ? shoreFadeWidth * 0.5f : 0f);

        // Bentuk zona (pasir + air) lalu air di dalamnya. Kalau air kurang besar atau terlalu dekat player, bentuk diundi ulang.
        bool[] mask = null;
        bool[] water = null;
        bool rejectedBySpawn = false;
        int attempts = WaterActive ? (hasSpawn ? 40 : 10) : 1;
        for (int a = 0; a < attempts; a++)
        {
            mask = shape == ShapeStyle.Rectangle ? RectMask(w, h, rng) : NaturalMask(w, h, rng);
            if (!WaterActive) break;
            water = BuildWater(mask, w, h, rng);
            if (water == null) continue;

            if (hasSpawn && WaterNearPoint(water, w, h, spawn, safeRadius))
            {
                rejectedBySpawn = true;
                water = null;
                continue;
            }
            break;
        }

        if (WaterActive && water == null)
        {
            if (rejectedBySpawn)
                Debug.LogWarning("[Ground_Generator_Zone] Zona air tidak dibuat: semua bentuk laut terlalu dekat dengan player. " +
                                 "Kecilkan 'Player Safe Radius', perbesar map, atau pindahkan player.", this);
            else
                Debug.LogWarning("[Ground_Generator_Zone] Zona air tidak dibuat: zona terlalu kecil atau tidak menempel ke tepi map. " +
                                 "Naikkan 'Min Water Zone Fraction', kecilkan 'Sand Margin', atau perbesar map.", this);
        }

        if (water != null && !PrepareWater(tileSize)) water = null;

        sandMask = mask;
        waterMask = water;
        maskW = w;
        maskH = h;
        SandCells = BoundsOf(mask, w, h);
        WaterCells = water != null ? BoundsOf(water, w, h) : new RectInt(0, 0, 0, 0);
        RectInt zone = SandCells;

        int missedNotches = 0;
        Sprite[] sprites = new Sprite[w * h];
        int[] flip = new int[w * h]; // bit0 = flipX, bit1 = flipY

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = x + y * w;

                if (water != null && water[i]) continue; // diisi di ApplyWater

                if (!mask[i])
                {
                    PickVariant(grass, sprites, flip, i, w, rng);
                    continue;
                }

                // Sel pasir: lihat tetangga rumput (di luar map dianggap sama dengan sel tepi, jadi tidak ada peralihan di tepi map)
                // Sel air termasuk "bukan rumput", jadi tidak memicu tile peralihan.
                bool gl = !At(mask, w, h, x - 1, y);
                bool gr = !At(mask, w, h, x + 1, y);
                bool gt = !At(mask, w, h, x, y + 1);
                bool gb = !At(mask, w, h, x, y - 1);

                int col = (gl && !gr) ? 0 : (gr && !gl) ? 2 : 1;
                int row = (gt && !gb) ? 0 : (gb && !gt) ? 2 : 1; // baris 0 = atas

                // Sudut dalam: rumput hanya di diagonal, kedua tetangga sampingnya pasir
                int notch = 0;
                if (!gl && !gt && !At(mask, w, h, x - 1, y + 1)) notch |= 1;
                if (!gr && !gt && !At(mask, w, h, x + 1, y + 1)) notch |= 2;
                if (!gl && !gb && !At(mask, w, h, x - 1, y - 1)) notch |= 4;
                if (!gr && !gb && !At(mask, w, h, x + 1, y - 1)) notch |= 8;

                bool plain = col == 1 && row == 1;

                if (notch != 0 && useSynth)
                {
                    sprites[i] = GetComposite(plain ? 9 : row * 3 + col, notch);
                    flip[i] = 0; // tile sudut dalam tidak boleh dibalik
                }
                else
                {
                    if (notch != 0) missedNotches++;
                    if (plain) PickVariant(sand, sprites, flip, i, w, rng);
                    else sprites[i] = roleSprite[row * 3 + col];
                }
            }
        }

        // Air + gradien pantai (layer air transparan di atas pasir, tepinya memudar halus)
        Sprite[] over = null;
        int[] overFlip = null;
        ShoreCellCount = 0;

        if (water != null)
        {
            ApplyWater(water, sprites, flip, w, h, rng);
            if (ShoreBlendActive)
            {
                if (shoreFadeWidth > sandMargin)
                    Debug.LogWarning("[Ground_Generator_Zone] 'Shore Fade Width' lebih besar dari 'Sand Margin', gradien bisa mengenai rumput. Kecilkan fade atau naikkan Sand Margin.", this);
                ShoreCellCount = BuildShore(water, mask, sprites, flip, w, h, rng, out over, out overFlip);
            }
        }

        // Pindahkan sel air biasa (air dalam) ke layer air, supaya seluruh air memakai satu layer/material
        // dan rumput + pasir tidak ikut bergelombang. Sel pantai sudah ada di layer ini dari BuildShore.
        if (water != null)
        {
            if (over == null)
            {
                over = new Sprite[w * h];
                overFlip = new int[w * h];
            }
            for (int i = 0; i < over.Length; i++)
            {
                if (!water[i] || over[i] != null) continue;
                over[i] = sprites[i];
                overFlip[i] = flip[i];
                sprites[i] = null;
                flip[i] = 0;
            }
        }

        if (missedNotches > 0)
            Debug.LogWarning($"[Ground_Generator_Zone] {missedNotches} sudut dalam memakai tile pasir biasa, jadi ada potongan lurus. " +
                             "Aktifkan 'Synthesize Inner Corners' (dan pastikan ukuran sprite pasir = ukuran tile peralihan).", this);

        bool hasRect = TryGetPlannedRect(out Rect planned);
        PrepareWaveMaterial(planned, w, h, water != null && hasRect);

        if (mode == OutputMode.Tilemap) GenerateTilemap(sprites, flip, over, overFlip, w, h, tileSize);
        else GenerateObjects(sprites, flip, over, overFlip, w, h, tileSize);

        if (hasRect) GroundWorldRect = planned;
        HasGenerated = true;

        string waterInfo = water != null
            ? $" Air di sel x{WaterCells.xMin}-{WaterCells.xMax - 1}, y{WaterCells.yMin}-{WaterCells.yMax - 1}. Sel pantai bergradien: {ShoreCellCount}."
            : " Tanpa air.";
        Debug.Log($"[Ground_Generator_Zone] Selesai. Zona pasir/air di sel x{zone.xMin}-{zone.xMax - 1}, y{zone.yMin}-{zone.yMax - 1}.{waterInfo} Seed {seed}.", this);
        Generated?.Invoke();
    }

    public void Regenerate(int newSeed)
    {
        seed = newSeed;
        Generate();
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

        return true;
    }

    // ---------- Area aman player ----------

    /// <summary>
    /// Posisi player dalam satuan sel (kontinu, 0,0 = pojok kiri-bawah map). False kalau player tidak ketemu
    /// atau jauh di luar map (lebih dari radius aman dari tepi).
    /// </summary>
    private bool TryGetPlayerCell(int w, int h, out Vector2 cell)
    {
        cell = Vector2.zero;

        Transform p = playerTransform;
        if (p == null)
        {
#if UNITY_2023_1_OR_NEWER
            Player_Movement pm = FindFirstObjectByType<Player_Movement>();
#else
            Player_Movement pm = FindObjectOfType<Player_Movement>();
#endif
            if (pm != null) p = pm.transform;
        }
        if (p == null) return false;

        if (!TryGetPlannedRect(out Rect r)) return false;
        if (r.width <= 0f || r.height <= 0f) return false;

        float cw = r.width / w;
        float ch = r.height / h;
        cell = new Vector2((p.position.x - r.xMin) / cw, (p.position.y - r.yMin) / ch);

        float m = playerSafeRadius + 2f;
        return cell.x > -m && cell.y > -m && cell.x < w + m && cell.y < h + m;
    }

    /// <summary>True kalau ada sel air yang jaraknya (dari titik tengah sel) kurang dari radius ke titik p (satuan sel).</summary>
    private static bool WaterNearPoint(bool[] water, int w, int h, Vector2 p, float radius)
    {
        float r2 = radius * radius;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(p.x - radius - 1f));
        int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(p.x + radius + 1f));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(p.y - radius - 1f));
        int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(p.y + radius + 1f));

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!water[x + y * w]) continue;
                float dx = x + 0.5f - p.x;
                float dy = y + 0.5f - p.y;
                if (dx * dx + dy * dy <= r2) return true;
            }
        }
        return false;
    }

    // ---------- Bentuk zona (mask) ----------

    private static float R(System.Random rng) { return (float)rng.NextDouble(); }

    private static bool At(bool[] m, int w, int h, int x, int y)
    {
        x = Mathf.Clamp(x, 0, w - 1);
        y = Mathf.Clamp(y, 0, h - 1);
        return m[x + y * w];
    }

    private static RectInt BoundsOf(bool[] m, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (m[x + y * w])
                {
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
        return x1 < 0 ? new RectInt(0, 0, 0, 0) : new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    private static int CountTrue(bool[] m)
    {
        int n = 0;
        foreach (bool b in m) if (b) n++;
        return n;
    }

    /// <summary>Ukuran zona (bagian dari ukuran map): zona laut + pantai kalau air aktif, kalau tidak zona pasir.</summary>
    private void GetZoneFractions(out float lo, out float hi)
    {
        float a = WaterActive ? minWaterZoneFraction : minSizeFraction;
        float b = WaterActive ? maxWaterZoneFraction : maxSizeFraction;
        lo = Mathf.Min(a, b);
        hi = Mathf.Max(a, b);
    }

    /// <summary>Tentukan Side/Corner/Center. Kalau air aktif, Center tidak boleh (laut harus di ujung map).</summary>
    private SandPlacement ResolvePlacement(System.Random rng)
    {
        SandPlacement p = placement;
        if (p == SandPlacement.Random)
        {
            int r = rng.Next(3);
            p = r == 0 ? SandPlacement.Side : r == 1 ? SandPlacement.Corner : SandPlacement.Center;
        }
        if (WaterActive && p == SandPlacement.Center) p = SandPlacement.Side;
        return p;
    }

    private bool[] RectMask(int w, int h, System.Random rng)
    {
        RectInt z = PlanSand(w, h, rng);
        bool[] m = new bool[w * h];
        for (int y = z.yMin; y < z.yMax; y++)
            for (int x = z.xMin; x < z.xMax; x++)
                m[x + y * w] = true;
        return m;
    }

    private bool[] NaturalMask(int w, int h, System.Random rng)
    {
        int minCells = Mathf.Max(12, w * h / 20);

        for (int attempt = 0; attempt < 12; attempt++)
        {
            bool[] m = ShapeField(w, h, rng);
            Refine(m, w, h);
            if (CountTrue(m) >= minCells && IsValidMask(m, w, h)) return m;
        }
        return RectMask(w, h, rng); // cadangan kalau bentuk acak gagal
    }

    /// <summary>Oval / superellipse yang dimiringkan, tepinya diberi noise, lalu dipotong tepi map.</summary>
    private bool[] ShapeField(int w, int h, System.Random rng)
    {
        GetZoneFractions(out float f0, out float f1);
        float rx = Mathf.Lerp(f0, f1, R(rng)) * w * 0.5f;
        float ry = Mathf.Lerp(f0, f1, R(rng)) * h * 0.5f;

        SandPlacement p = ResolvePlacement(rng);

        // Sisi/pojok sebagian terpotong tepi map, jadi dibuat lebih besar
        if (p != SandPlacement.Center) { rx *= 1.4f; ry *= 1.4f; }

        float cx, cy;
        switch (p)
        {
            case SandPlacement.Corner:
            {
                int c = rng.Next(4);
                float ix = Mathf.Lerp(-0.1f, 0.2f, R(rng)) * rx;
                float iy = Mathf.Lerp(-0.1f, 0.2f, R(rng)) * ry;
                cx = (c & 1) == 0 ? ix : w - ix;
                cy = (c & 2) == 0 ? iy : h - iy;
                break;
            }
            case SandPlacement.Side:
            {
                int s = rng.Next(4);
                float inX = Mathf.Lerp(-0.1f, 0.25f, R(rng)) * rx;
                float inY = Mathf.Lerp(-0.1f, 0.25f, R(rng)) * ry;
                float along = Mathf.Lerp(0.25f, 0.75f, R(rng));
                if (s == 0) { cx = inX; cy = along * h; }
                else if (s == 1) { cx = w - inX; cy = along * h; }
                else if (s == 2) { cy = inY; cx = along * w; }
                else { cy = h - inY; cx = along * w; }
                break;
            }
            default: // Center
            {
                float mx = rx * (1f + edgeRoughness) + 1f;
                float my = ry * (1f + edgeRoughness) + 1f;
                cx = mx * 2f >= w ? w * 0.5f : Mathf.Lerp(mx, w - mx, R(rng));
                cy = my * 2f >= h ? h * 0.5f : Mathf.Lerp(my, h - my, R(rng));
                break;
            }
        }

        float tilt = (R(rng) * 2f - 1f) * maxTiltDegrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(tilt), sin = Mathf.Sin(tilt);
        float pExp = Mathf.Lerp(2f, 4.5f, squareness * R(rng)); // 2 = oval, makin besar makin kotak
        float ox = 10f + R(rng) * 100f, oy = 10f + R(rng) * 100f;

        bool[] m = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;

                float u = dx * cos + dy * sin;
                float v = -dx * sin + dy * cos;
                float nu = u / Mathf.Max(0.5f, rx);
                float nv = v / Mathf.Max(0.5f, ry);

                float ang = Mathf.Atan2(nv, nu);
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                float n = Mathf.PerlinNoise(ox + ca * 1.5f, oy + sa * 1.5f) * 0.65f +
                          Mathf.PerlinNoise(ox * 1.7f + ca * 3.5f, oy * 1.7f + sa * 3.5f) * 0.35f;
                float limit = 1f + edgeRoughness * (n - 0.5f) * 2f;

                float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(nu), pExp) + Mathf.Pow(Mathf.Abs(nv), pExp), 1f / pExp);
                m[x + y * w] = d <= limit;
            }
        }
        return m;
    }

    /// <summary>Haluskan tepi, buang bagian terlalu tipis, sisakan satu area saja, tutup lubang.</summary>
    private static void Refine(bool[] m, int w, int h)
    {
        Smooth(m, w, h);
        Cleanup(m, w, h, 8);
        KeepLargest(m, w, h);
        FillHoles(m, w, h);
        Cleanup(m, w, h, 16);
        KeepLargest(m, w, h);
    }

    private static void Smooth(bool[] m, int w, int h)
    {
        bool[] src = (bool[])m.Clone();
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int n = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if ((dx != 0 || dy != 0) && At(src, w, h, x + dx, y + dy)) n++;

                if (n >= 5) m[x + y * w] = true;
                else if (n <= 3) m[x + y * w] = false;
            }
        }
    }

    /// <summary>
    /// Buang bentuk yang tidak bisa digambar dengan 9 tile: pasir yang terjepit rumput
    /// (ujung runcing atau pita selebar 1 sel) dan celah rumput sempit.
    /// </summary>
    private static void Cleanup(bool[] m, int w, int h, int iterations)
    {
        for (int it = 0; it < iterations; it++)
        {
            bool[] src = (bool[])m.Clone();
            bool changed = false;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = x + y * w;
                    bool l = At(src, w, h, x - 1, y), r = At(src, w, h, x + 1, y);
                    bool t = At(src, w, h, x, y + 1), b = At(src, w, h, x, y - 1);
                    int n = (l ? 1 : 0) + (r ? 1 : 0) + (t ? 1 : 0) + (b ? 1 : 0);

                    bool v = src[i];
                    bool nv = v;
                    if (v) { if (n <= 1 || (!l && !r) || (!t && !b)) nv = false; }
                    else { if (n >= 3 || (l && r) || (t && b)) nv = true; }

                    if (nv != v) { m[i] = nv; changed = true; }
                }
            }
            if (!changed) break;
        }
    }

    private static void KeepLargest(bool[] m, int w, int h)
    {
        int[] label = new int[w * h];
        List<int> sizes = new List<int> { 0 };
        Stack<int> stack = new Stack<int>();

        for (int s = 0; s < m.Length; s++)
        {
            if (!m[s] || label[s] != 0) continue;

            int id = sizes.Count;
            int size = 0;
            label[s] = id;
            stack.Push(s);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                size++;
                int cx = c % w, cy = c / w;
                TryVisit(m, label, stack, w, h, cx - 1, cy, id);
                TryVisit(m, label, stack, w, h, cx + 1, cy, id);
                TryVisit(m, label, stack, w, h, cx, cy - 1, id);
                TryVisit(m, label, stack, w, h, cx, cy + 1, id);
            }
            sizes.Add(size);
        }

        if (sizes.Count <= 2) return; // 0 atau 1 area saja

        int best = 1;
        for (int k = 2; k < sizes.Count; k++) if (sizes[k] > sizes[best]) best = k;
        for (int i = 0; i < m.Length; i++) if (m[i] && label[i] != best) m[i] = false;
    }

    private static void TryVisit(bool[] m, int[] label, Stack<int> stack, int w, int h, int x, int y, int id)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        int n = x + y * w;
        if (!m[n] || label[n] != 0) return;
        label[n] = id;
        stack.Push(n);
    }

    /// <summary>Rumput yang terkurung pasir (tidak tersambung ke tepi map) diubah jadi pasir.</summary>
    private static void FillHoles(bool[] m, int w, int h)
    {
        bool[] reach = new bool[w * h];
        Stack<int> stack = new Stack<int>();

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (x != 0 && y != 0 && x != w - 1 && y != h - 1) continue;
                int i = x + y * w;
                if (!m[i] && !reach[i]) { reach[i] = true; stack.Push(i); }
            }
        }

        while (stack.Count > 0)
        {
            int c = stack.Pop();
            int cx = c % w, cy = c / w;
            for (int k = 0; k < 4; k++)
            {
                int nx = cx + (k == 0 ? -1 : k == 1 ? 1 : 0);
                int ny = cy + (k == 2 ? -1 : k == 3 ? 1 : 0);
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int n = nx + ny * w;
                if (m[n] || reach[n]) continue;
                reach[n] = true;
                stack.Push(n);
            }
        }

        for (int i = 0; i < m.Length; i++) if (!m[i] && !reach[i]) m[i] = true;
    }

    /// <summary>True kalau semua sel bisa digambar rapi: tidak ada pasir terjepit rumput dan tidak ada celah rumput 1 sel.</summary>
    private static bool IsValidMask(bool[] m, int w, int h)
    {
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool l = At(m, w, h, x - 1, y), r = At(m, w, h, x + 1, y);
                bool t = At(m, w, h, x, y + 1), b = At(m, w, h, x, y - 1);

                if (m[x + y * w])
                {
                    int grassSides = (l ? 0 : 1) + (r ? 0 : 1) + (t ? 0 : 1) + (b ? 0 : 1);
                    if ((!l && !r) || (!t && !b) || grassSides >= 3) return false;
                }
                else
                {
                    if ((l && r) || (t && b)) return false;
                }
            }
        }
        return true;
    }

    // ---------- Zona air (laut + pantai) ----------

    /// <summary>
    /// Buat mask air di dalam zona (mask). Air mengisi hampir seluruh zona; yang tersisa untuk pasir hanyalah
    /// pita pantai di sisi daratan selebar sandMargin sampai sandMargin + beachVariation sel (jarak 8 arah dari rumput).
    /// Jadi rumput tidak pernah menyentuh air. Return null kalau air kurang besar atau tidak menempel ke tepi map.
    /// </summary>
    private bool[] BuildWater(bool[] m, int w, int h, System.Random rng)
    {
        int margin = Mathf.Max(1, sandMargin);
        int[] dist = DistanceToGrass(m, w, h);

        float o1 = 10f + R(rng) * 100f, o2 = 10f + R(rng) * 100f;
        bool[] water = new bool[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = x + y * w;
                if (!m[i]) continue;

                float n = Mathf.PerlinNoise(o1 + x * 0.18f, o2 + y * 0.18f);
                float threshold = margin + beachVariation * n;
                water[i] = dist[i] > threshold;
            }
        }

        // Haluskan garis pantai, tapi air tetap di luar pita pantai minimum
        for (int pass = 0; pass < 2; pass++)
        {
            Cleanup(water, w, h, 8);
            for (int i = 0; i < water.Length; i++) water[i] = water[i] && m[i] && dist[i] > margin;
        }
        KeepLargest(water, w, h);

        int count = 0;
        bool touchesEdge = false;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (!water[x + y * w]) continue;
                count++;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) touchesEdge = true;
            }
        }

        int zoneCells = CountTrue(m);
        if (!touchesEdge || count < Mathf.Max(12, Mathf.RoundToInt(zoneCells * 0.35f))) return null;
        return water;
    }

    /// <summary>
    /// Jarak (Chebyshev, 8 arah) tiap sel zona ke sel rumput terdekat. Rumput = 0.
    /// Tepi map tidak dihitung sebagai rumput, jadi air bisa sampai ke ujung map.
    /// </summary>
    private static int[] DistanceToGrass(bool[] m, int w, int h)
    {
        int[] dist = new int[w * h];
        Queue<int> q = new Queue<int>();

        for (int i = 0; i < dist.Length; i++)
        {
            if (!m[i]) { dist[i] = 0; q.Enqueue(i); }
            else dist[i] = -1;
        }

        while (q.Count > 0)
        {
            int c = q.Dequeue();
            int cx = c % w, cy = c / w;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int n = nx + ny * w;
                    if (dist[n] >= 0) continue;
                    dist[n] = dist[c] + 1;
                    q.Enqueue(n);
                }
            }
        }

        for (int i = 0; i < dist.Length; i++) if (dist[i] < 0) dist[i] = int.MaxValue / 2; // tidak ada rumput sama sekali
        return dist;
    }

    /// <summary>
    /// Potong gambar air utuh jadi sprite per sel (1 sel = tileSize unit = tileSize * waterPixelsPerUnit piksel).
    /// Contoh 1536 x 1356 px di 256 PPU: 6 kolom x 5 baris, sisa 76 px di atas tidak dipakai.
    /// </summary>
    private bool PrepareWater(Vector2 tileSize)
    {
        waterSubs = null;
        waterCols = 0;
        waterRows = 0;

        if (sheetWater == null) return false;

        if (mode == OutputMode.GameObjects && saveInScene)
        {
            Debug.LogWarning("[Ground_Generator_Zone] Air dilewati: sprite potongan air dibuat saat runtime, tidak bisa disimpan di scene (mode GameObjects + Save In Scene).", this);
            return false;
        }

        float ppuWater = Mathf.Max(1f, waterPixelsPerUnit);
        int cellW = Mathf.Max(1, Mathf.RoundToInt(tileSize.x * ppuWater));
        int cellH = Mathf.Max(1, Mathf.RoundToInt(tileSize.y * ppuWater));

        waterCols = sheetWater.width / cellW;
        waterRows = sheetWater.height / cellH;

        if (waterCols < 1 || waterRows < 1)
        {
            Debug.LogWarning($"[Ground_Generator_Zone] Gambar air ({sheetWater.width}x{sheetWater.height}) lebih kecil dari satu sel ({cellW}x{cellH} px). " +
                             "Periksa 'Water Pixels Per Unit'. Air dilewati.", this);
            return false;
        }

        float spritePpu = cellW / Mathf.Max(0.0001f, tileSize.x);
        waterSubs = new Sprite[waterCols * waterRows];

        for (int r = 0; r < waterRows; r++)
        {
            for (int c = 0; c < waterCols; c++)
            {
                Rect rect = new Rect(c * cellW, r * cellH, cellW, cellH); // r = 0 baris paling bawah
                Sprite sp = Sprite.Create(sheetWater, rect, new Vector2(0.5f, 0.5f), spritePpu, 0, SpriteMeshType.FullRect);
                sp.name = "Water_" + c + "_" + r;
                sp.hideFlags = HideFlags.DontSave;
                createdAssets.Add(sp);
                waterSubs[c + r * waterCols] = sp;
            }
        }
        return true;
    }

    /// <summary>Sprite air (potongan gambar) untuk sel (x, y), plus flip-nya. Dipakai sel air dan layer air di bawah pasir pantai.</summary>
    private Sprite WaterSpriteFor(int x, int y, out int f)
    {
        int gx = x + waterOffX, gy = y + waterOffY;
        int cx = gx % waterCols, cy = gy % waterRows;
        f = 0;

        if (mirrorWaterRepeat)
        {
            if (((gx / waterCols) & 1) == 1) { cx = waterCols - 1 - cx; f |= 1; }
            if (((gy / waterRows) & 1) == 1) { cy = waterRows - 1 - cy; f |= 2; }
        }

        return waterSubs[cx + cy * waterCols];
    }

    /// <summary>
    /// Isi sel air dengan potongan gambar air yang berkesinambungan.
    /// Kalau zona lebih besar dari gambar, gambar diulang (dicerminkan kalau Mirror Water Repeat aktif, supaya sambungannya mulus).
    /// </summary>
    private void ApplyWater(bool[] water, Sprite[] sprites, int[] flip, int w, int h, System.Random rng)
    {
        waterOffX = rng.Next(waterCols * 2);
        waterOffY = rng.Next(waterRows * 2);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = x + y * w;
                if (!water[i]) continue;

                sprites[i] = WaterSpriteFor(x, y, out int f);
                flip[i] = f;
            }
        }
    }

    // ---------- Gradien pantai (air memudar halus ke pasir) ----------

    /// <summary>
    /// Hitung field air yang halus (0 = pasir/darat, 1 = air dalam) dengan mem-blur mask air secara Gaussian.
    /// Resolusi field = S sampel per sel. Tepi map dianggap menerus, jadi air di ujung map tidak memudar di tepi map.
    /// </summary>
    private float[] BuildWaterField(bool[] water, int w, int h, int S)
    {
        int fw = w * S, fh = h * S;
        float[] a = new float[fw * fh];
        for (int y = 0; y < fh; y++)
            for (int x = 0; x < fw; x++)
                a[x + y * fw] = water[(x / S) + (y / S) * w] ? 1f : 0f;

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

        // Pass horizontal: a -> b
        for (int y = 0; y < fh; y++)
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

        // Pass vertikal: b -> a
        for (int x = 0; x < fw; x++)
        {
            for (int y = 0; y < fh; y++)
            {
                float acc = 0f;
                for (int j = -radius; j <= radius; j++)
                    acc += b[x + Mathf.Clamp(y + j, 0, fh - 1) * fw] * k[j + radius];
                a[x + y * fw] = acc;
            }
        }
        return a;
    }

    /// <summary>Ubah nilai field (0..1) jadi alpha air yang halus (smoothstep). Garis pantai = field 0.5 = alpha 0.5.</summary>
    private float ShoreAlpha(float f)
    {
        float t = Mathf.Clamp01((f - 0.03f) / 0.94f);
        float a = t * t * (3f - 2f * t);
        if (Mathf.Abs(shoreFadeCurve - 1f) > 0.001f) a = Mathf.Pow(a, Mathf.Max(0.05f, shoreFadeCurve));
        return a;
    }

    /// <summary>
    /// Buat layer air bergradien. Untuk tiap sel di zona pasir/air yang berada dalam jangkauan gradien:
    /// sprite air dibakar dengan alpha dari field halus (layer atas). Kalau selnya sel air, sprite utamanya diganti
    /// pasir supaya ada pasir di bawah air yang transparan. Sel air dalam tetap air biasa. Return jumlah sel bergradien.
    /// </summary>
    private int BuildShore(bool[] water, bool[] zone, Sprite[] sprites, int[] flip, int w, int h, System.Random rng,
                           out Sprite[] over, out int[] overFlip)
    {
        over = new Sprite[w * h];
        overFlip = new int[w * h];

        int S = Mathf.Clamp(shoreFieldResolution, 4, 16);
        int fw = w * S, fh = h * S;
        float[] field = BuildWaterField(water, w, h, S);

        // Simpan field untuk deteksi garis pantai (WaterAlphaAtCell)
        shoreField = field;
        shoreFieldS = S;

        int count = 0;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = x + y * w;
                if (!zone[i]) continue; // rumput tidak disentuh

                float minA = 1f, maxA = 0f;
                for (int sy = 0; sy < S; sy++)
                {
                    for (int sx = 0; sx < S; sx++)
                    {
                        float a = ShoreAlpha(field[(x * S + sx) + (y * S + sy) * fw]);
                        if (a < minA) minA = a;
                        if (a > maxA) maxA = a;
                    }
                }

                if (maxA <= 0.004f) continue; // jauh dari air: pasir biasa
                if (minA >= 0.996f) continue; // air dalam: air biasa

                Sprite waterSp = WaterSpriteFor(x, y, out int wf);
                Sprite baked = BakeWaterShore(waterSp, wf, field, fw, fh, x, y, S);
                if (baked == null) continue;

                over[i] = baked;

                // Sel air di dekat pantai: sediakan pasir di bawah air yang transparan
                if (water[i]) PickVariant(sand, sprites, flip, i, w, rng);
                count++;
            }
        }
        return count;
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
    /// Bakar satu sprite air dengan alpha dari field halus (sampel bilinear per piksel, jadi mulus lintas tile).
    /// Flip tile air dibakar ke piksel, jadi sprite hasil tidak perlu dibalik lagi.
    /// </summary>
    private Sprite BakeWaterShore(Sprite src, int f, float[] field, int fw, int fh, int cx, int cy, int S)
    {
        if (src == null) return null;
        ShoreSource ss = GetShoreSource(src);
        if (ss == null) return null;

        int sw = ss.w, sh = ss.h;
        Color32[] outPx = new Color32[sw * sh];

        // Koordinat horizontal dihitung sekali per kolom
        int[] x0s = new int[sw], x1s = new int[sw];
        float[] txs = new float[sw];
        for (int px = 0; px < sw; px++)
        {
            float fx = (cx + (px + 0.5f) / sw) * S - 0.5f;
            int x0 = Mathf.FloorToInt(fx);
            txs[px] = fx - x0;
            x0s[px] = Mathf.Clamp(x0, 0, fw - 1);
            x1s[px] = Mathf.Clamp(x0 + 1, 0, fw - 1);
        }

        for (int py = 0; py < sh; py++)
        {
            float fy = (cy + (py + 0.5f) / sh) * S - 0.5f;
            int y0 = Mathf.FloorToInt(fy);
            float ty = fy - y0;
            int row0 = Mathf.Clamp(y0, 0, fh - 1) * fw;
            int row1 = Mathf.Clamp(y0 + 1, 0, fh - 1) * fw;
            int srcY = (f & 2) != 0 ? sh - 1 - py : py;

            for (int px = 0; px < sw; px++)
            {
                float tx = txs[px];
                float v0 = Mathf.Lerp(field[row0 + x0s[px]], field[row0 + x1s[px]], tx);
                float v1 = Mathf.Lerp(field[row1 + x0s[px]], field[row1 + x1s[px]], tx);
                float a = ShoreAlpha(Mathf.Lerp(v0, v1, ty));

                int srcX = (f & 1) != 0 ? sw - 1 - px : px;
                Color32 c = ss.px[srcY * sw + srcX];
                c.a = (byte)Mathf.RoundToInt(c.a * a);
                outPx[py * sw + px] = c;
            }
        }

        Texture2D tex = new Texture2D(sw, sh, TextureFormat.RGBA32, false);
        tex.filterMode = ss.filter;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.DontSave;
        tex.SetPixels32(outPx);
        tex.Apply(false, true);

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, sw, sh), new Vector2(0.5f, 0.5f), ss.ppu, 0, SpriteMeshType.FullRect);
        sp.name = "WaterShore_" + cx + "_" + cy;
        sp.hideFlags = HideFlags.DontSave;

        createdAssets.Add(tex);
        createdAssets.Add(sp);
        return sp;
    }

    // ---------- Efek gelombang air ----------

    /// <summary>
    /// Buat material shader gelombang. Grid world (origin + ukuran sel) dikirim ke shader supaya gelombang
    /// dihitung di world space dan sambungan antar sel diredam.
    /// </summary>
    private void PrepareWaveMaterial(Rect rect, int w, int h, bool needed)
    {
        waveMaterial = null;
        if (!needed || !enableWaves) return;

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

        Material m = new Material(sh);
        m.name = "WaterWave_Runtime";
        m.hideFlags = HideFlags.DontSave;
        m.SetVector("_GridOrigin", new Vector4(rect.xMin, rect.yMin, 0f, 0f));
        m.SetVector("_CellSize", new Vector4(rect.width / Mathf.Max(1, w), rect.height / Mathf.Max(1, h), 0f, 0f));
        m.SetFloat("_WaveAmp", waveAmplitude);
        m.SetFloat("_WaveFreq", waveFrequency);
        m.SetFloat("_WaveSpeed", waveSpeed);
        m.SetFloat("_Shimmer", shimmerStrength);
        m.SetFloat("_ShoreWave", shoreWaveAmount);
        m.SetFloat("_EdgeFade", waveEdgeFade);

        createdAssets.Add(m);
        waveMaterial = m;
    }

    // ---------- Peralihan seamless: kenali peran tile + buat sudut dalam ----------

    private static readonly string[] RoleNames =
        { "kiri-atas", "atas", "kanan-atas", "kiri", "tengah", "kanan", "kiri-bawah", "bawah", "kanan-bawah" };

    // Porsi rumput yang diharapkan di tepi tile (atas, bawah, kiri, kanan) untuk tiap peran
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

    // Sudut dalam (bit 1 = kiri-atas, 2 = kanan-atas, 4 = kiri-bawah, 8 = kanan-bawah):
    // rumput hanya di irisan dua tile tepi (atas+kiri, atas+kanan, bawah+kiri, bawah+kanan)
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
        if (mode == OutputMode.GameObjects && saveInScene) return; // sprite buatan runtime tidak bisa disimpan di scene

        Sprite sandSprite = sand.Where(v => v != null && v.sprite != null).Select(v => v.sprite).First();
        sandBasePx = ReadSprite(sandSprite, out int sandW, out int sandH);
        if (sandBasePx != null && sandW == w && sandH == h) useSynth = true;
        else Debug.LogWarning("[Ground_Generator_Zone] Ukuran sprite pasir berbeda dari tile peralihan. Sudut dalam tidak dibuat.", this);
    }

    /// <summary>Cari penugasan tile -> peran dengan selisih tepi terkecil (semua 9! kemungkinan, dipangkas).</summary>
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

    /// <summary>Porsi piksel rumput di tiap tepi tile: atas, bawah, kiri, kanan.</summary>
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

    /// <summary>
    /// Tile dasar (peran 0-8, atau 9 = pasir biasa) ditambah satu/lebih sudut dalam.
    /// Piksel rumput sudut dalam diambil dari irisan dua tile tepi, jadi sambungannya pas dengan tile tetangga.
    /// </summary>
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

    /// <summary>Hapus semua sprite/texture buatan runtime (sudut dalam, gradien pantai, potongan air). Texture sheet air asli tidak disentuh.</summary>
    private void ClearComposites()
    {
        foreach (Object o in createdAssets) DestroyObj(o);
        createdAssets.Clear();
        composites.Clear();
        shoreSources.Clear();
        shoreField = null;
        waveMaterial = null;
        waterSubs = null;
    }

    // ---------- Penempatan zona (persegi panjang, dipakai mode Rectangle / cadangan) ----------

    private RectInt PlanSand(int w, int h, System.Random rng)
    {
        int sw = SizeAlong(w, rng);
        int sh = SizeAlong(h, rng);

        SandPlacement p = ResolvePlacement(rng);

        int x, y;
        switch (p)
        {
            case SandPlacement.Corner:
            {
                int c = rng.Next(4);
                x = (c & 1) == 0 ? 0 : w - sw;
                y = (c & 2) == 0 ? 0 : h - sh;
                break;
            }
            case SandPlacement.Side:
            {
                int s = rng.Next(4);
                if (s == 0) { x = 0; y = rng.Next(1, Mathf.Max(2, h - sh)); }          // kiri
                else if (s == 1) { x = w - sw; y = rng.Next(1, Mathf.Max(2, h - sh)); } // kanan
                else if (s == 2) { y = 0; x = rng.Next(1, Mathf.Max(2, w - sw)); }      // bawah
                else { y = h - sh; x = rng.Next(1, Mathf.Max(2, w - sw)); }             // atas
                break;
            }
            default: // Center
                x = rng.Next(1, Mathf.Max(2, w - sw));
                y = rng.Next(1, Mathf.Max(2, h - sh));
                break;
        }

        return new RectInt(x, y, sw, sh);
    }

    private int SizeAlong(int dim, System.Random rng)
    {
        GetZoneFractions(out float lo, out float hi);
        float f = Mathf.Lerp(lo, hi, (float)rng.NextDouble());
        int size = Mathf.RoundToInt(f * dim);
        return Mathf.Clamp(size, 3, Mathf.Max(3, dim - 2)); // min 3 supaya ada tile peralihan + isi, sisakan rumput di sisi lawan
    }

    // ---------- Pilih variasi ----------

    private void PickVariant(List<WeightedSprite> list, Sprite[] sprites, int[] flip, int i, int w, System.Random rng)
    {
        List<WeightedSprite> valid = list.Where(v => v != null && v.sprite != null).ToList();
        float total = valid.Sum(v => Mathf.Max(0f, v.percent));

        Sprite chosen = valid[0].sprite;
        int f = 0;

        int tries = avoidAdjacentRepeat ? 8 : 1;
        for (int t = 0; t < tries; t++)
        {
            if (total <= 0.0001f)
            {
                chosen = valid[rng.Next(valid.Count)].sprite;
            }
            else
            {
                float r = (float)rng.NextDouble() * total;
                float acc = 0f;
                chosen = valid[valid.Count - 1].sprite;
                foreach (WeightedSprite v in valid)
                {
                    acc += Mathf.Max(0f, v.percent);
                    if (r < acc) { chosen = v.sprite; break; }
                }
            }

            f = randomFlip ? rng.Next(4) : 0;

            bool same = false;
            if (i % w > 0 && sprites[i - 1] == chosen && flip[i - 1] == f) same = true;
            if (i >= w && sprites[i - w] == chosen && flip[i - w] == f) same = true;
            if (!same) break;
        }

        sprites[i] = chosen;
        flip[i] = f;
    }

    // ---------- Area yang ditutupi ----------

    public bool TryGetPlannedRect(out Rect rect)
    {
        rect = default;

        Sprite first = grass.Where(v => v != null && v.sprite != null).Select(v => v.sprite).FirstOrDefault();
        if (first == null) return false;

        Vector2 ts = first.bounds.size;
        int w = Mathf.Max(5, gridWidth);
        int h = Mathf.Max(5, gridHeight);

        Vector3 a, b;

        if (mode == OutputMode.Tilemap)
        {
            Vector3Int off = centerOnThis ? new Vector3Int(-w / 2, -h / 2, 0) : Vector3Int.zero;

            if (tilemap != null)
            {
                Vector3Int s = tilemap.WorldToCell(transform.position) + off;
                a = tilemap.CellToWorld(s);
                b = tilemap.CellToWorld(s + new Vector3Int(w, h, 0));
            }
            else
            {
                a = transform.TransformPoint(new Vector3(off.x * ts.x, off.y * ts.y, 0f));
                b = transform.TransformPoint(new Vector3((off.x + w) * ts.x, (off.y + h) * ts.y, 0f));
            }
        }
        else
        {
            float offX = centerOnThis ? -w * ts.x * 0.5f : 0f;
            float offY = centerOnThis ? -h * ts.y * 0.5f : 0f;
            a = transform.TransformPoint(new Vector3(offX, offY, 0f));
            b = transform.TransformPoint(new Vector3(offX + w * ts.x, offY + h * ts.y, 0f));
        }

        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    // ---------- Mode Tilemap ----------

    private void GenerateTilemap(Sprite[] sprites, int[] flip, Sprite[] over, int[] overFlip, int w, int h, Vector2 tileSize)
    {
        Tilemap tm = tilemap;
        Vector3Int start;
        Transform underParent;
        string layerName = sortingLayerName;
        int order = sortingOrder;

        if (tm == null)
        {
            GameObject root = new GameObject(RootName);
            root.hideFlags = HideFlags.DontSave;
            root.transform.SetParent(transform, false);

            Grid grid = root.AddComponent<Grid>();
            grid.cellSize = new Vector3(tileSize.x, tileSize.y, 0f);

            GameObject tmGo = new GameObject("GroundTilemap");
            tmGo.hideFlags = HideFlags.DontSave;
            tmGo.transform.SetParent(root.transform, false);

            tm = tmGo.AddComponent<Tilemap>();
            TilemapRenderer r = tmGo.AddComponent<TilemapRenderer>();
            r.sortingLayerName = sortingLayerName;
            r.sortingOrder = sortingOrder;

            start = centerOnThis ? new Vector3Int(-w / 2, -h / 2, 0) : Vector3Int.zero;
            underParent = root.transform;
        }
        else
        {
            start = tm.WorldToCell(transform.position) + (centerOnThis ? new Vector3Int(-w / 2, -h / 2, 0) : Vector3Int.zero);
            underParent = tm.transform.parent != null ? tm.transform.parent : tm.transform;

            TilemapRenderer ur = tm.GetComponent<TilemapRenderer>();
            if (ur != null)
            {
                layerName = ur.sortingLayerName;
                order = ur.sortingOrder;
            }
        }

        Dictionary<Sprite, Tile> tileOf = new Dictionary<Sprite, Tile>();

        FillTilemap(tm, start, sprites, flip, w, h, tileOf);

        // Layer air: tilemap terpisah di atas tanah. Berisi air dalam + air bergradien di pantai (alpha halus).
        // Pasir di bawahnya terlihat menembus bagian air yang transparan.
        if (over != null)
        {
            overlayGO = new GameObject(OverlayName);
            overlayGO.hideFlags = HideFlags.DontSave;
            overlayGO.transform.SetParent(underParent, false);
            overlayGO.transform.localPosition = tm.transform.localPosition;
            overlayGO.transform.localRotation = tm.transform.localRotation;
            overlayGO.transform.localScale = tm.transform.localScale;

            Tilemap otm = overlayGO.AddComponent<Tilemap>();
            TilemapRenderer orr = overlayGO.AddComponent<TilemapRenderer>();
            orr.sortingLayerName = layerName;
            orr.sortingOrder = order + 1;
            if (waveMaterial != null) orr.sharedMaterial = waveMaterial;

            FillTilemap(otm, start, over, overFlip, w, h, tileOf);
        }
    }

    /// <summary>Isi satu Tilemap dengan array sprite (sprite null = sel dikosongkan), termasuk flip lewat transform matrix.</summary>
    private void FillTilemap(Tilemap tm, Vector3Int start, Sprite[] sprites, int[] flip, int w, int h, Dictionary<Sprite, Tile> tileOf)
    {
        TileBase[] block = new TileBase[w * h];
        for (int i = 0; i < block.Length; i++)
        {
            Sprite s = sprites[i];
            if (s == null) continue;

            if (!tileOf.TryGetValue(s, out Tile t))
            {
                t = ScriptableObject.CreateInstance<Tile>();
                t.sprite = s;
                t.colliderType = Tile.ColliderType.None;
                t.hideFlags = HideFlags.DontSave;
                tileOf[s] = t;
                createdTiles.Add(t);
            }
            block[i] = t;
        }

        tm.SetTilesBlock(new BoundsInt(start.x, start.y, 0, w, h, 1), block);

        // Flip dipakai oleh variasi rumput/pasir (Random Flip) dan oleh air (Mirror Water Repeat)
        for (int i = 0; i < flip.Length; i++)
        {
            if (flip[i] == 0 || sprites[i] == null) continue;
            Vector3Int pos = new Vector3Int(start.x + i % w, start.y + i / w, 0);
            Vector3 scale = new Vector3((flip[i] & 1) != 0 ? -1f : 1f, (flip[i] & 2) != 0 ? -1f : 1f, 1f);
            tm.SetTransformMatrix(pos, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, scale));
        }
    }

    // ---------- Mode GameObjects ----------

    private void GenerateObjects(Sprite[] sprites, int[] flip, Sprite[] over, int[] overFlip, int w, int h, Vector2 tileSize)
    {
        if (w * h > 3000)
            Debug.LogWarning($"[Ground_Generator_Zone] {w * h} GameObject itu banyak. Pertimbangkan mode Tilemap.", this);

        HideFlags flags = saveInScene ? HideFlags.None : HideFlags.DontSave;

        GameObject root = new GameObject(RootName);
        root.hideFlags = flags;
        root.transform.SetParent(transform, false);

        float offX = centerOnThis ? -w * tileSize.x * 0.5f : 0f;
        float offY = centerOnThis ? -h * tileSize.y * 0.5f : 0f;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = x + y * w;
                Vector3 localPos = new Vector3(offX + (x + 0.5f) * tileSize.x,
                                               offY + (y + 0.5f) * tileSize.y, 0f);

                // Tanah (rumput / pasir). Sel air murni dikosongkan, airnya ada di layer air.
                if (sprites[i] != null)
                {
                    GameObject go = new GameObject($"Tile_{x}_{y}");
                    go.hideFlags = flags;
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = localPos;

                    SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = sprites[i];
                    sr.flipX = (flip[i] & 1) != 0;
                    sr.flipY = (flip[i] & 2) != 0;
                    sr.sortingLayerName = sortingLayerName;
                    sr.sortingOrder = sortingOrder;
                }

                // Layer air (di atas tanah, bergelombang kalau material tersedia)
                if (over != null && over[i] != null)
                {
                    GameObject og = new GameObject($"Water_{x}_{y}");
                    og.hideFlags = flags;
                    og.transform.SetParent(root.transform, false);
                    og.transform.localPosition = localPos;

                    SpriteRenderer osr = og.AddComponent<SpriteRenderer>();
                    osr.sprite = over[i];
                    osr.flipX = (overFlip[i] & 1) != 0;
                    osr.flipY = (overFlip[i] & 2) != 0;
                    osr.sortingLayerName = sortingLayerName;
                    osr.sortingOrder = sortingOrder + 1;
                    if (waveMaterial != null) osr.sharedMaterial = waveMaterial;
                }
            }
        }
    }

    // ===================== CLEAR =====================

    [ContextMenu("Clear Ground")]
    public void Clear()
    {
        HasGenerated = false;
        waterMask = null;
        shoreField = null;
        WaterCells = new RectInt(0, 0, 0, 0);
        ShoreCellCount = 0;

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c != null && c.name == RootName)
            {
                c.name = RootName + "_old";
                DestroyObj(c.gameObject);
            }
        }

        if (overlayGO != null)
        {
            overlayGO.name = OverlayName + "_old";
            DestroyObj(overlayGO);
            overlayGO = null;
        }

        foreach (Tile t in createdTiles) DestroyObj(t);
        createdTiles.Clear();
        ClearComposites();

        if (tilemap != null)
        {
            int w = Mathf.Max(5, gridWidth);
            int h = Mathf.Max(5, gridHeight);
            Vector3Int start = tilemap.WorldToCell(transform.position) + (centerOnThis ? new Vector3Int(-w / 2, -h / 2, 0) : Vector3Int.zero);
            tilemap.SetTilesBlock(new BoundsInt(start.x, start.y, 0, w, h, 1), new TileBase[w * h]);
        }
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
        if (gridWidth < 5) gridWidth = 5;
        if (gridHeight < 5) gridHeight = 5;
        if (maxSizeFraction < minSizeFraction) maxSizeFraction = minSizeFraction;
        if (maxWaterZoneFraction < minWaterZoneFraction) maxWaterZoneFraction = minWaterZoneFraction;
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

    /// <summary>Muat variasi dari 1-2 sheet (null diabaikan, tanpa duplikat), digabung jadi satu daftar.</summary>
    private List<WeightedSprite> LoadVariants(Texture2D[] sheetsIn, List<WeightedSprite> current, bool force)
    {
        List<Texture2D> sheets = new List<Texture2D>();
        foreach (Texture2D s in sheetsIn)
            if (s != null && !sheets.Contains(s)) sheets.Add(s);
        if (sheets.Count == 0) return current;

        List<string> paths = sheets.Select(s => UnityEditor.AssetDatabase.GetAssetPath(s)).ToList();

        // Lewati kalau variasi sudah persis berasal dari sheet-sheet ini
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

        // Pertahankan persentase lama untuk sprite bernama sama
        Dictionary<string, float> old = new Dictionary<string, float>();
        if (current != null)
            foreach (WeightedSprite v in current)
                if (v != null && v.sprite != null && !old.ContainsKey(v.sprite.name)) old[v.sprite.name] = v.percent;

        // Default: tiap sheet dapat jatah sama rata; di dalam sheet, sprite pertama 40% dari jatah, sisanya berbagi 60%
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