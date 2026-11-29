using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Generator tanah dari beberapa gambar (sprite hasil slice Unity), dengan persentase muncul per gambar.
/// Tempelkan di GameObject kosong (posisi object = pusat area tanah).
/// Mode Tilemap (disarankan, ringan) atau GameObjects (satu SpriteRenderer per tile).
///
/// Cara cepat: slice PNG di Sprite Editor (Grid By Cell Size 512 x 512, Pivot Center),
/// drag PNG induk ke field "Sheet" (dan PNG kedua ke "Sheet 2" kalau mau dua sheet berbeda),
/// atur persentase, lalu Play (atau klik kanan komponen > Generate Ground).
/// Semua sheet sebaiknya memakai ukuran cell yang sama (mis. 512 x 512).
///
/// Setelah generate, ukuran tanah bisa dibaca lewat GroundWorldRect (dipakai Map_Bounds).
/// </summary>
public class Ground_Generator : MonoBehaviour
{
    public enum OutputMode { Tilemap, GameObjects }

    [System.Serializable]
    public class GroundVariant
    {
        [Tooltip("Nama variasi (terisi otomatis dari nama sprite).")]
        public string label;
        public Sprite sprite;
        [Tooltip("Peluang tile ini muncul (%). Total tidak harus 100, otomatis dinormalkan.")]
        [Range(0f, 100f)] public float percent = 10f;
    }

    private const string RootName = "Ground_Generated";

    [Header("Sprite Sheet (PNG induk yang sudah di-slice)")]
    [Tooltip("Sheet 1: drag PNG induk di sini. Variasi terisi otomatis (urut _0, _1, ...).")]
    public Texture2D sheet;
    [Tooltip("Sheet 2 (opsional): PNG induk kedua yang berbeda. Variasinya digabung dengan Sheet 1.")]
    public Texture2D sheet2;

    [Header("Variasi + Persentase")]
    public List<GroundVariant> variants = new List<GroundVariant>();

    [Tooltip("Hasil persentase setelah dinormalkan (hanya informasi, terisi otomatis).")]
    [TextArea(2, 8)]
    [SerializeField] private string infoPersentaseEfektif;

    [Header("Area")]
    [Tooltip("Jumlah tile ke samping.")]
    [Min(1)] public int gridWidth = 30;
    [Tooltip("Jumlah tile ke atas.")]
    [Min(1)] public int gridHeight = 20;
    [Tooltip("Area dipusatkan di posisi object ini. Mati = area mulai dari posisi object ke kanan-atas.")]
    public bool centerOnThis = true;

    [Header("Random")]
    public int seed = 12345;
    [Tooltip("Seed baru setiap Play (hasil berbeda tiap main).")]
    public bool randomSeedEachPlay = false;
    [Tooltip("Persentase dipenuhi persis (jumlah tiap tile dibagi sesuai %, lalu diacak). " +
             "Mati = tiap tile diundi mandiri, hasil bisa meleset dari persentase.")]
    public bool exactPercentages = true;
    [Tooltip("Balik tile secara acak (X/Y) supaya pola tidak terlalu terlihat berulang. Tidak mengubah persentase.")]
    public bool randomFlip = false;
    [Tooltip("Usahakan tile yang sama persis tidak bersebelahan (kiri/atas). Persentase tetap terjaga.")]
    public bool avoidAdjacentRepeat = true;

    [Header("Output")]
    public OutputMode mode = OutputMode.Tilemap;
    [Tooltip("Opsional (mode Tilemap): pakai Tilemap milik sendiri. Kosong = dibuat otomatis.")]
    public Tilemap tilemap;
    [Tooltip("Mode GameObjects: simpan semua tile ke scene. Mati = dibuat ulang tiap generate dan tidak tersimpan.")]
    public bool saveInScene = false;
    public string sortingLayerName = "Default";
    [Tooltip("Makin kecil makin di belakang. Pakai nilai di bawah Order in Layer player.")]
    public int sortingOrder = -100;
    public bool generateOnStart = true;

    // ===== Info hasil generate (dipakai Map_Bounds dan script lain) =====

    /// <summary>True kalau tanah sudah selesai dibuat.</summary>
    public bool HasGenerated { get; private set; }

    /// <summary>Persegi world yang ditutupi tanah (tepi luar tile terluar). Valid kalau HasGenerated = true.</summary>
    public Rect GroundWorldRect { get; private set; }

    /// <summary>Dipanggil setiap tanah selesai dibuat (termasuk Regenerate).</summary>
    public event System.Action Generated;

    // Tile runtime yang dibuat untuk mode Tilemap (dibersihkan saat Clear)
    private readonly List<Tile> createdTiles = new List<Tile>();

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
    }

    // ===================== GENERATE =====================

    [ContextMenu("Generate Ground")]
    public void Generate()
    {
        // Variasi yang valid (punya sprite)
        List<int> valid = new List<int>();
        for (int i = 0; i < variants.Count; i++)
            if (variants[i] != null && variants[i].sprite != null) valid.Add(i);

        if (valid.Count == 0)
        {
            Debug.LogWarning("[Ground_Generator] Belum ada sprite. Isi 'Sheet' (PNG yang sudah di-slice) atau isi Variants manual.", this);
            return;
        }

        Clear();

        int w = Mathf.Max(1, gridWidth);
        int h = Mathf.Max(1, gridHeight);
        int cells = w * h;

        // Bobot yang dinormalkan jadi total 1
        float[] weight = new float[valid.Count];
        float total = 0f;
        for (int k = 0; k < valid.Count; k++)
        {
            weight[k] = Mathf.Max(0f, variants[valid[k]].percent);
            total += weight[k];
        }
        if (total <= 0.0001f)
        {
            for (int k = 0; k < weight.Length; k++) weight[k] = 1f;
            total = weight.Length;
        }
        for (int k = 0; k < weight.Length; k++) weight[k] /= total;

        System.Random rng = new System.Random(seed);

        int[] pick = exactPercentages ? BuildExact(weight, cells, rng) : BuildRandom(weight, cells, rng);
        int[] flip = new int[cells];
        if (randomFlip) for (int i = 0; i < cells; i++) flip[i] = rng.Next(4); // bit0 = flipX, bit1 = flipY
        if (avoidAdjacentRepeat) FixAdjacent(pick, flip, w, rng);

        // Ukuran 1 tile dalam unit world (dari sprite pertama)
        Sprite first = variants[valid[0]].sprite;
        Vector2 tileSize = first.bounds.size;
        CheckSprites(valid, tileSize);

        if (mode == OutputMode.Tilemap) GenerateTilemap(valid, pick, flip, w, h, tileSize);
        else GenerateObjects(valid, pick, flip, w, h, tileSize);

        // Simpan ukuran tanah yang baru jadi, lalu kabari script lain (mis. Map_Bounds)
        if (TryGetPlannedRect(out Rect planned)) GroundWorldRect = planned;
        HasGenerated = true;

        Debug.Log($"[Ground_Generator] {cells} tile dibuat ({mode}), seed {seed}.", this);
        Generated?.Invoke();
    }

    /// <summary>Generate ulang dengan seed baru (bisa dipanggil dari script lain).</summary>
    public void Regenerate(int newSeed)
    {
        seed = newSeed;
        Generate();
    }

    /// <summary>
    /// Persegi world yang AKAN ditutupi tanah berdasarkan pengaturan sekarang (tanpa perlu generate).
    /// Hasilnya sama dengan GroundWorldRect setelah generate. Dipakai untuk preview di Scene view.
    /// </summary>
    public bool TryGetPlannedRect(out Rect rect)
    {
        rect = default;

        Sprite first = null;
        foreach (GroundVariant v in variants)
        {
            if (v != null && v.sprite != null) { first = v.sprite; break; }
        }
        if (first == null) return false;

        Vector2 ts = first.bounds.size;
        int w = Mathf.Max(1, gridWidth);
        int h = Mathf.Max(1, gridHeight);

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
                // Grid otomatis berada di posisi object ini dengan cell = ukuran 1 tile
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

    private void GenerateTilemap(List<int> valid, int[] pick, int[] flip, int w, int h, Vector2 tileSize)
    {
        Tilemap tm = tilemap;
        Vector3Int start;

        if (tm == null)
        {
            // Buat Grid + Tilemap otomatis sebagai child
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

            // Grid berada tepat di posisi object ini, jadi sel (0,0) = posisi object
            start = centerOnThis ? new Vector3Int(-w / 2, -h / 2, 0) : Vector3Int.zero;
        }
        else
        {
            start = tm.WorldToCell(transform.position) + (centerOnThis ? new Vector3Int(-w / 2, -h / 2, 0) : Vector3Int.zero);
        }

        // Satu Tile per variasi
        Tile[] tiles = new Tile[valid.Count];
        for (int k = 0; k < valid.Count; k++)
        {
            Tile t = ScriptableObject.CreateInstance<Tile>();
            t.sprite = variants[valid[k]].sprite;
            t.colliderType = Tile.ColliderType.None;
            t.hideFlags = HideFlags.DontSave;
            tiles[k] = t;
            createdTiles.Add(t);
        }

        TileBase[] block = new TileBase[w * h];
        for (int i = 0; i < block.Length; i++) block[i] = tiles[pick[i]];

        tm.SetTilesBlock(new BoundsInt(start.x, start.y, 0, w, h, 1), block);

        if (randomFlip)
        {
            for (int i = 0; i < flip.Length; i++)
            {
                if (flip[i] == 0) continue;

                Vector3Int pos = new Vector3Int(start.x + i % w, start.y + i / w, 0);
                Vector3 scale = new Vector3((flip[i] & 1) != 0 ? -1f : 1f, (flip[i] & 2) != 0 ? -1f : 1f, 1f);
                tm.SetTransformMatrix(pos, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, scale));
            }
        }
    }

    // ---------- Mode GameObjects ----------

    private void GenerateObjects(List<int> valid, int[] pick, int[] flip, int w, int h, Vector2 tileSize)
    {
        int count = w * h;
        if (count > 3000)
        {
            Debug.LogWarning($"[Ground_Generator] {count} GameObject itu banyak. Pertimbangkan mode Tilemap agar lebih ringan.", this);
        }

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

                GameObject go = new GameObject($"Tile_{x}_{y}");
                go.hideFlags = flags;
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(offX + (x + 0.5f) * tileSize.x,
                                                         offY + (y + 0.5f) * tileSize.y, 0f);

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = variants[valid[pick[i]]].sprite;
                sr.flipX = (flip[i] & 1) != 0;
                sr.flipY = (flip[i] & 2) != 0;
                sr.sortingLayerName = sortingLayerName;
                sr.sortingOrder = sortingOrder;
            }
        }
    }

    // ===================== CLEAR =====================

    [ContextMenu("Clear Ground")]
    public void Clear()
    {
        HasGenerated = false;

        // Hapus child hasil generate sebelumnya (termasuk sisa setelah recompile)
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c != null && c.name == RootName)
            {
                c.name = RootName + "_old"; // supaya tidak tertukar saat Destroy tertunda di Play
                DestroyObj(c.gameObject);
            }
        }

        foreach (Tile t in createdTiles) DestroyObj(t);
        createdTiles.Clear();

        // Tilemap milik sendiri: kosongkan hanya area yang dipakai generator
        if (tilemap != null)
        {
            int w = Mathf.Max(1, gridWidth);
            int h = Mathf.Max(1, gridHeight);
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

    // ===================== LOGIKA RANDOM =====================

    /// <summary>Jumlah tiap variasi dibagi persis sesuai persentase (metode sisa terbesar), lalu diacak.</summary>
    private static int[] BuildExact(float[] weight, int cells, System.Random rng)
    {
        int k = weight.Length;
        int[] counts = new int[k];
        float[] frac = new float[k];
        int used = 0;

        for (int i = 0; i < k; i++)
        {
            float e = weight[i] * cells;
            counts[i] = Mathf.FloorToInt(e);
            frac[i] = e - counts[i];
            used += counts[i];
        }

        int left = Mathf.Max(0, cells - used);
        int[] order = Enumerable.Range(0, k).OrderByDescending(i => frac[i]).ToArray();
        for (int t = 0; t < left; t++) counts[order[t % k]]++;

        int[] pick = new int[cells];
        int p = 0;
        for (int i = 0; i < k; i++)
            for (int c = 0; c < counts[i] && p < cells; c++) pick[p++] = i;
        while (p < cells) pick[p++] = order[0];

        // Fisher-Yates shuffle
        for (int i = cells - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            int tmp = pick[i]; pick[i] = pick[j]; pick[j] = tmp;
        }
        return pick;
    }

    /// <summary>Tiap tile diundi mandiri berdasarkan bobot.</summary>
    private static int[] BuildRandom(float[] weight, int cells, System.Random rng)
    {
        int[] pick = new int[cells];
        for (int i = 0; i < cells; i++)
        {
            float r = (float)rng.NextDouble();
            float acc = 0f;
            int chosen = weight.Length - 1;
            for (int k = 0; k < weight.Length; k++)
            {
                acc += weight[k];
                if (r < acc) { chosen = k; break; }
            }
            pick[i] = chosen;
        }
        return pick;
    }

    private static int Sig(int[] pick, int[] flip, int i)
    {
        return pick[i] * 4 + flip[i];
    }

    private static bool Conflicts(int[] pick, int[] flip, int w, int i)
    {
        int s = Sig(pick, flip, i);
        if (i % w > 0 && Sig(pick, flip, i - 1) == s) return true;   // kiri
        if (i >= w && Sig(pick, flip, i - w) == s) return true;      // atas
        return false;
    }

    /// <summary>Tukar tile yang bentrok dengan tile lain (jumlah per variasi tetap sama).</summary>
    private static void FixAdjacent(int[] pick, int[] flip, int w, System.Random rng)
    {
        int n = pick.Length;
        for (int i = 0; i < n; i++)
        {
            if (!Conflicts(pick, flip, w, i)) continue;
            if (i + 1 >= n) break;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                int j = rng.Next(i + 1, n);
                if (Sig(pick, flip, j) == Sig(pick, flip, i)) continue;

                Swap(pick, flip, i, j);
                if (!Conflicts(pick, flip, w, i) && !Conflicts(pick, flip, w, j)) break;
                Swap(pick, flip, i, j); // batal
            }
        }
    }

    private static void Swap(int[] pick, int[] flip, int a, int b)
    {
        int t = pick[a]; pick[a] = pick[b]; pick[b] = t;
        t = flip[a]; flip[a] = flip[b]; flip[b] = t;
    }

    private void CheckSprites(List<int> valid, Vector2 tileSize)
    {
        foreach (int idx in valid)
        {
            Sprite s = variants[idx].sprite;

            Vector2 size = s.bounds.size;
            if (Mathf.Abs(size.x - tileSize.x) > 0.001f || Mathf.Abs(size.y - tileSize.y) > 0.001f)
            {
                Debug.LogWarning($"[Ground_Generator] Ukuran sprite '{s.name}' berbeda dari sprite pertama. Semua sprite sebaiknya sama besar.", this);
            }

            if (Mathf.Abs(s.pivot.x - s.rect.width * 0.5f) > 0.5f || Mathf.Abs(s.pivot.y - s.rect.height * 0.5f) > 0.5f)
            {
                Debug.LogWarning($"[Ground_Generator] Pivot sprite '{s.name}' tidak di tengah. Slice ulang dengan Pivot: Center agar tile rapat.", this);
            }
        }
    }

    // ===================== INFO & EDITOR =====================

    private void OnValidate()
    {
        if (gridWidth < 1) gridWidth = 1;
        if (gridHeight < 1) gridHeight = 1;

#if UNITY_EDITOR
        // Variasi terisi otomatis saat PNG induk diisi / diganti
        LoadVariantsFromSheet(false);
#endif
        UpdateInfo();
    }

    private void UpdateInfo()
    {
        var list = variants.Where(v => v != null && v.sprite != null).ToList();
        if (list.Count == 0)
        {
            infoPersentaseEfektif = "Belum ada variasi.";
            return;
        }

        float total = list.Sum(v => Mathf.Max(0f, v.percent));
        if (total <= 0.0001f)
        {
            infoPersentaseEfektif = "Semua persentase 0, dipakai pembagian rata.";
            return;
        }

        string lines = string.Join("\n", list.Select(v =>
            $"{(string.IsNullOrEmpty(v.label) ? v.sprite.name : v.label)}: {Mathf.Max(0f, v.percent) / total * 100f:0.#}%"));

        infoPersentaseEfektif = $"Total input {total:0.#}% -> dinormalkan jadi 100%\n{lines}";
    }

    [ContextMenu("Normalkan Persentase jadi 100%")]
    private void NormalizePercentages()
    {
        float total = variants.Where(v => v != null && v.sprite != null).Sum(v => Mathf.Max(0f, v.percent));
        if (total <= 0.0001f) return;

        foreach (GroundVariant v in variants)
        {
            if (v != null && v.sprite != null) v.percent = Mathf.Max(0f, v.percent) / total * 100f;
        }
        UpdateInfo();
    }

#if UNITY_EDITOR
    [ContextMenu("Muat Ulang Variasi dari Sprite Sheet")]
    private void ReloadVariants()
    {
        LoadVariantsFromSheet(true);
        UnityEditor.EditorUtility.SetDirty(this);
    }

    private void LoadVariantsFromSheet(bool force)
    {
        // Kumpulkan sheet yang terisi (maksimal 2, tanpa duplikat)
        List<Texture2D> sheets = new List<Texture2D>();
        if (sheet != null) sheets.Add(sheet);
        if (sheet2 != null && sheet2 != sheet) sheets.Add(sheet2);
        if (sheets.Count == 0) return;

        List<string> paths = sheets.Select(s => UnityEditor.AssetDatabase.GetAssetPath(s)).ToList();

        // Lewati kalau variasi sudah persis berasal dari sheet-sheet ini
        if (!force && variants.Count > 0 &&
            variants.All(v => v != null && v.sprite != null && paths.Contains(UnityEditor.AssetDatabase.GetAssetPath(v.sprite))) &&
            paths.All(p => variants.Any(v => v != null && v.sprite != null && UnityEditor.AssetDatabase.GetAssetPath(v.sprite) == p)))
            return;

        // Muat sprite tiap sheet (urut _0, _1, ...)
        List<Sprite[]> loadedPerSheet = new List<Sprite[]>();
        for (int s = 0; s < sheets.Count; s++)
        {
            Sprite[] loaded = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(paths[s])
                .OfType<Sprite>()
                .OrderBy(sp =>
                {
                    int i = sp.name.LastIndexOf('_');
                    return (i >= 0 && int.TryParse(sp.name.Substring(i + 1), out int n)) ? n : 0;
                })
                .ToArray();

            if (loaded.Length == 0)
            {
                Debug.LogWarning($"[Ground_Generator] Tidak ada sprite di {sheets[s].name}. " +
                                 "Pastikan Sprite Mode = Multiple, sudah di-Slice, lalu Apply.", this);
                continue;
            }
            loadedPerSheet.Add(loaded);
        }

        if (loadedPerSheet.Count == 0) return;

        // Pertahankan persentase lama untuk sprite dengan nama yang sama
        Dictionary<string, float> old = new Dictionary<string, float>();
        foreach (GroundVariant v in variants)
        {
            if (v != null && v.sprite != null && !old.ContainsKey(v.sprite.name)) old[v.sprite.name] = v.percent;
        }

        // Default: tiap sheet dapat jatah sama rata; di dalam sheet, sprite pertama 50% dan sisanya berbagi 50%
        float sheetShare = 100f / loadedPerSheet.Count;

        variants = new List<GroundVariant>();
        foreach (Sprite[] loaded in loadedPerSheet)
        {
            float others = loaded.Length > 1 ? sheetShare * 0.5f / (loaded.Length - 1) : sheetShare;
            for (int i = 0; i < loaded.Length; i++)
            {
                float defaultPercent = (i == 0 && loaded.Length > 1) ? sheetShare * 0.5f : others;
                variants.Add(new GroundVariant
                {
                    label = loaded[i].name,
                    sprite = loaded[i],
                    percent = old.TryGetValue(loaded[i].name, out float p) ? p : defaultPercent
                });
            }
        }
    }
#endif
}