using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Minimap di pojok kiri atas. Menampilkan bentuk pulau (darat dan air) dan
/// posisi crate, zombie, kapal Secret Shop, player, dan monyet. UI dibuat lewat kode di canvas sendiri
/// "MinimapCanvas" (Sorting Order 45: di atas MenuCanvas 40, di bawah EXPCanvas 50,
/// RunCanvas 60, dan RoomTransitionCanvas 100).
///
/// Pasang di GameObject kosong mana saja. Semua referensi dicari otomatis.
/// Mode ROOM: peta = persegi ruangan (Ground_Generator_Zone.TryGetRoomDrawRect), dibuat ulang
/// otomatis saat pulau berganti. Mode INFINITE: peta = area di sekitar player, dibuat ulang
/// saat player sudah bergeser cukup jauh.
///
/// v3.5.29: peta hanya 2 warna (darat dan air), tanpa pembedaan rumput / pasir.
/// Kapal Secret Shop (Secret_Shop_Ship) ditampilkan sebagai penanda belah ketupat.
/// </summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class Minimap_UI : MonoBehaviour
{
    [Header("References (auto)")]
    public Ground_Generator_Zone zone;
    public Transform player;

    [Header("Layout")]
    [Tooltip("Same idea as Menu_UI uiScale: reference resolution = 1920/uiScale x 1080/uiScale.")]
    [Min(0.5f)] public float uiScale = 1.6f;
    [Tooltip("Maximum map size (canvas units). The map keeps the island aspect ratio inside this box.")]
    public Vector2 mapSize = new Vector2(150f, 150f);
    [Tooltip("Distance from the top-left corner of the screen.")]
    public Vector2 margin = new Vector2(12f, 12f);
    [Min(0f)] public float framePadding = 5f;
    [Min(1)] public int sortingOrder = 45;

    [Header("Map Texture")]
    [Tooltip("Pixels per tile on the map texture.")]
    [Range(1, 8)] public int pixelsPerCell = 3;
    [Tooltip("On = smooth shoreline. Off = blocky pixel look.")]
    public bool smoothFilter = true;
    [Tooltip("Infinite mode only: map width/height in tiles around the player.")]
    [Min(10)] public int infiniteViewCells = 48;
    [Tooltip("Infinite mode only: rebuild the map after the player moved this many tiles.")]
    [Min(1)] public int infiniteRebuildMove = 8;

    [Header("Colors")]
    public Color frameColor = new Color(0.17f, 0.11f, 0.06f, 0.95f);
    public Color frameOutline = new Color(0.05f, 0.03f, 0.02f, 1f);
    [Tooltip("Warna darat (rumput, pasir, jalan jadi satu warna).")]
    [UnityEngine.Serialization.FormerlySerializedAs("grassColor")]
    public Color landColor = new Color(0.36f, 0.62f, 0.27f, 1f);
    public Color waterColor = new Color(0.20f, 0.47f, 0.72f, 1f);

    [Header("Markers")]
    public Color playerColor = new Color(1f, 1f, 1f, 1f);
    public Color monkeyColor = new Color(1f, 0.62f, 0.20f, 1f);
    public Color zombieColor = new Color(0.92f, 0.22f, 0.20f, 1f);
    public Color crateColor = new Color(0.72f, 0.48f, 0.25f, 1f);
    public Color goldenCrateColor = new Color(1f, 0.84f, 0.15f, 1f);
    [Min(1f)] public float playerSize = 9f;
    [Min(1f)] public float monkeySize = 7f;
    [Min(1f)] public float zombieSize = 6f;
    [Min(1f)] public float crateSize = 6f;
    [Tooltip("A crate counts as Golden if its GameObject name contains this text (case-insensitive). Empty = never.")]
    public string goldenNameContains = "gold";
    [Tooltip("Dark outline around each marker.")]
    public bool markerOutline = true;

    [Header("Secret Shop (v3.5.29)")]
    [Tooltip("Tampilkan penanda kapal Secret Shop di minimap.")]
    public bool showSecretShop = true;
    [Tooltip("Warna penanda kapal Secret Shop (belah ketupat).")]
    public Color shopColor = new Color(0.30f, 0.95f, 0.95f, 1f);
    [Min(1f)] public float shopSize = 9f;

    [Header("Behaviour")]
    [Tooltip("How often the list of crates / zombies is refreshed (seconds). Positions still update every frame.")]
    [Min(0.05f)] public float scanInterval = 0.25f;
    [Tooltip("How often the island shape is checked for changes (seconds).")]
    [Min(0.05f)] public float mapCheckInterval = 0.25f;
    public bool hideWhenMenuOpen = false;
    [Tooltip("Show / hide the map with this key. None = no toggle key.")]
    public KeyCode toggleKey = KeyCode.M;

    // ---------- runtime ----------
    RectTransform root;        // frame
    RectTransform mapRect;     // RawImage area (markers are children)
    RawImage mapImage;
    Texture2D mapTex;
    Sprite dotSprite;
    Sprite diamondSprite;
    CanvasGroup group;
    bool userVisible = true;

    Rect worldRect;            // world area shown on the map
    bool hasMap;
    int lastSeed = int.MinValue;
    Rect lastRect;
    Vector2Int lastBuildCell;
    float nextMapCheck;
    float nextScan;

    class Marker
    {
        public Transform target;
        public RectTransform rt;
        public Image img;
        public Image outline;
    }

    readonly List<Marker> crateMarkers = new List<Marker>();
    readonly List<Marker> zombieMarkers = new List<Marker>();
    readonly List<Marker> shopMarkers = new List<Marker>();
    Marker playerMarker, monkeyMarker;
    Monkey_Health monkey;

    // =====================================================================

    void Awake()
    {
        dotSprite = MakeDotSprite(32);
        diamondSprite = MakeDiamondSprite(32);
        BuildUI();
    }

    void Start()
    {
        FindRefs();
        playerMarker = MakeMarker(playerColor, playerSize, 3, dotSprite);
        monkeyMarker = MakeMarker(monkeyColor, monkeySize, 2, dotSprite);
    }

    void OnDestroy()
    {
        if (mapTex != null) Destroy(mapTex);
        if (dotSprite != null)
        {
            Destroy(dotSprite.texture);
            Destroy(dotSprite);
        }
        if (diamondSprite != null)
        {
            Destroy(diamondSprite.texture);
            Destroy(diamondSprite);
        }
        if (root != null) Destroy(root.root.gameObject);
    }

    void FindRefs()
    {
        if (zone == null) zone = FindFirstObjectByType<Ground_Generator_Zone>();
        if (player == null)
        {
            var pm = FindFirstObjectByType<Player_Movement>();
            if (pm != null) player = pm.transform;
        }
        if (monkey == null) monkey = FindFirstObjectByType<Monkey_Health>();
    }

    void Update()
    {
        if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
            userVisible = !userVisible;

        bool show = userVisible && hasMap && !(hideWhenMenuOpen && Menu_UI.IsOpen);
        group.alpha = show ? 1f : 0f;

        if (zone == null || player == null) FindRefs();
        if (zone == null || !zone.HasGenerated) return;

        // unscaled: the map should still update during the room transition (timeScale = 0)
        if (Time.unscaledTime >= nextMapCheck)
        {
            nextMapCheck = Time.unscaledTime + mapCheckInterval;
            CheckRebuild();
        }

        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + scanInterval;
            ScanObjects();
        }
    }

    void LateUpdate()
    {
        if (!hasMap) return;

        foreach (var m in crateMarkers) Place(m);
        foreach (var m in shopMarkers) Place(m);
        foreach (var m in zombieMarkers) Place(m);
        Place(monkeyMarker);
        Place(playerMarker);
    }

    // =====================================================================
    // MAP TEXTURE

    void CheckRebuild()
    {
        Rect r;
        if (zone.IsRoomMode)
        {
            if (!zone.TryGetRoomDrawRect(out r)) return;
            // The room changes when the seed or the room rect changes.
            if (hasMap && zone.WorldSeed == lastSeed && r == lastRect) return;
        }
        else
        {
            if (player == null) return;
            Vector2Int pc = CellOf(player.position);
            if (hasMap && zone.WorldSeed == lastSeed &&
                Mathf.Abs(pc.x - lastBuildCell.x) < infiniteRebuildMove &&
                Mathf.Abs(pc.y - lastBuildCell.y) < infiniteRebuildMove) return;

            float half = infiniteViewCells * 0.5f;
            Vector3 o = zone.transform.position;
            r = new Rect(o.x + pc.x + 0.5f - half, o.y + pc.y + 0.5f - half,
                         infiniteViewCells, infiniteViewCells);
            lastBuildCell = pc;
        }

        lastSeed = zone.WorldSeed;
        lastRect = r;
        BuildTexture(r);
    }

    Vector2Int CellOf(Vector2 world)
    {
        // Cell (0,0) starts at the generator position, 1 tile = 1 unit.
        Vector3 o = zone.transform.position;
        return new Vector2Int(Mathf.FloorToInt(world.x - o.x), Mathf.FloorToInt(world.y - o.y));
    }

    void BuildTexture(Rect r)
    {
        int w = Mathf.Clamp(Mathf.CeilToInt(r.width * pixelsPerCell), 4, 1024);
        int h = Mathf.Clamp(Mathf.CeilToInt(r.height * pixelsPerCell), 4, 1024);

        if (mapTex == null || mapTex.width != w || mapTex.height != h)
        {
            if (mapTex != null) Destroy(mapTex);
            mapTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            mapTex.wrapMode = TextureWrapMode.Clamp;
            mapTex.hideFlags = HideFlags.DontSave;
        }
        mapTex.filterMode = smoothFilter ? FilterMode.Bilinear : FilterMode.Point;

        var px = new Color32[w * h];
        float sx = r.width / w;
        float sy = r.height / h;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Vector2 world = new Vector2(r.xMin + (x + 0.5f) * sx, r.yMin + (y + 0.5f) * sy);

                // Hanya 2 warna: darat dan air (alpha air 0..1 memberi pantai yang halus)
                float a = Mathf.Clamp01(zone.WaterAlphaAtWorld(world));
                px[y * w + x] = Color.Lerp(landColor, waterColor, a);
            }
        }

        mapTex.SetPixels32(px);
        mapTex.Apply(false);
        mapImage.texture = mapTex;

        worldRect = r;
        hasMap = true;
        FitMapSize();
    }

    void FitMapSize()
    {
        // Keep the island aspect ratio inside mapSize.
        float aspect = worldRect.width / Mathf.Max(0.01f, worldRect.height);
        Vector2 size = mapSize;
        if (aspect >= mapSize.x / mapSize.y) size.y = mapSize.x / aspect;
        else size.x = mapSize.y * aspect;

        mapRect.sizeDelta = size;
        root.sizeDelta = size + Vector2.one * framePadding * 2f;
    }

    // =====================================================================
    // OBJECTS

    void ScanObjects()
    {
        // Crates (not opened yet)
        var crates = FindObjectsByType<Crate_Openable>(FindObjectsSortMode.None);
        int n = 0;
        foreach (var c in crates)
        {
            if (c == null || c.IsOpened) continue;
            bool golden = IsGolden(c.gameObject);
            Marker m = GetMarker(crateMarkers, n++, crateSize, 0, dotSprite);
            m.target = c.transform;
            m.img.color = golden ? goldenCrateColor : crateColor;
        }
        HideExtra(crateMarkers, n);

        // Secret Shop ship (v3.5.29): belah ketupat, tidak hilang saat dibuka (kapal bisa dibuka berkali-kali)
        n = 0;
        if (showSecretShop)
        {
            var ships = FindObjectsByType<Secret_Shop_Ship>(FindObjectsSortMode.None);
            foreach (var s in ships)
            {
                if (s == null) continue;
                Marker m = GetMarker(shopMarkers, n++, shopSize, 0, diamondSprite);
                m.target = s.transform;
                m.img.color = shopColor;
            }
        }
        HideExtra(shopMarkers, n);

        // Zombies (alive)
        var zombies = FindObjectsByType<Zombie_Health>(FindObjectsSortMode.None);
        n = 0;
        foreach (var z in zombies)
        {
            if (z == null || z.IsDead) continue;
            Marker m = GetMarker(zombieMarkers, n++, zombieSize, 1, dotSprite);
            m.target = z.transform;
            m.img.color = zombieColor;
        }
        HideExtra(zombieMarkers, n);

        // Player and monkey (a dead monkey is deactivated, so it disappears from the map)
        playerMarker.target = player;
        if (monkey == null) monkey = FindFirstObjectByType<Monkey_Health>();
        monkeyMarker.target = (monkey != null && !monkey.IsDead && monkey.gameObject.activeInHierarchy)
            ? monkey.transform : null;
    }

    bool IsGolden(GameObject go)
    {
        if (string.IsNullOrEmpty(goldenNameContains)) return false;
        return go.name.IndexOf(goldenNameContains, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    Marker GetMarker(List<Marker> list, int index, float size, int layer, Sprite sprite)
    {
        while (list.Count <= index) list.Add(MakeMarker(Color.white, size, layer, sprite));
        return list[index];
    }

    void HideExtra(List<Marker> list, int used)
    {
        for (int i = used; i < list.Count; i++) list[i].target = null;
    }

    void Place(Marker m)
    {
        if (m == null) return;
        // Destroyed objects compare equal to null in Unity
        if (m.target == null || !m.target.gameObject.activeInHierarchy)
        {
            if (m.rt.gameObject.activeSelf) m.rt.gameObject.SetActive(false);
            return;
        }

        Vector2 p = m.target.position;
        Vector2 n = new Vector2((p.x - worldRect.xMin) / worldRect.width,
                                (p.y - worldRect.yMin) / worldRect.height);
        bool inside = n.x >= 0f && n.x <= 1f && n.y >= 0f && n.y <= 1f;
        if (m.rt.gameObject.activeSelf != inside) m.rt.gameObject.SetActive(inside);
        if (!inside) return;

        Vector2 size = mapRect.sizeDelta;
        m.rt.anchoredPosition = new Vector2(n.x * size.x, n.y * size.y);
    }

    // =====================================================================
    // UI CONSTRUCTION

    void BuildUI()
    {
        var canvasGo = new GameObject("MinimapCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f / uiScale, 1080f / uiScale);
        scaler.matchWidthOrHeight = 1f;
        group = canvasGo.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 0f;

        // Frame (top-left)
        root = NewRect("Minimap", canvasGo.transform);
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0f, 1f);
        root.anchoredPosition = new Vector2(margin.x, -margin.y);
        root.sizeDelta = mapSize + Vector2.one * framePadding * 2f;
        var frame = root.gameObject.AddComponent<Image>();
        frame.color = frameColor;
        frame.raycastTarget = false;
        var ol = root.gameObject.AddComponent<Outline>();
        ol.effectColor = frameOutline;
        ol.effectDistance = new Vector2(2f, -2f);

        // Map image (markers are placed inside, clipped by RectMask2D)
        mapRect = NewRect("Map", root);
        mapRect.anchorMin = mapRect.anchorMax = new Vector2(0.5f, 0.5f);
        mapRect.pivot = new Vector2(0.5f, 0.5f);
        mapRect.anchoredPosition = Vector2.zero;
        mapRect.sizeDelta = mapSize;
        mapImage = mapRect.gameObject.AddComponent<RawImage>();
        mapImage.color = Color.white;
        mapImage.raycastTarget = false;
        mapRect.gameObject.AddComponent<RectMask2D>();
    }

    Marker MakeMarker(Color color, float size, int layer, Sprite sprite)
    {
        var m = new Marker();
        m.rt = NewRect("Marker", mapRect);
        m.rt.anchorMin = m.rt.anchorMax = Vector2.zero;   // bottom-left of the map = worldRect.min
        m.rt.pivot = new Vector2(0.5f, 0.5f);
        m.rt.sizeDelta = Vector2.one * size;

        if (markerOutline)
        {
            var o = NewRect("Outline", m.rt);
            o.anchorMin = Vector2.zero;
            o.anchorMax = Vector2.one;
            o.offsetMin = Vector2.one * -1.5f;
            o.offsetMax = Vector2.one * 1.5f;
            m.outline = o.gameObject.AddComponent<Image>();
            m.outline.sprite = sprite;
            m.outline.color = new Color(0f, 0f, 0f, 0.75f);
            m.outline.raycastTarget = false;
        }

        var fill = NewRect("Fill", m.rt);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        m.img = fill.gameObject.AddComponent<Image>();
        m.img.sprite = sprite;
        m.img.color = color;
        m.img.raycastTarget = false;

        // Draw order: crates / shop (0) under zombies (1) under monkey (2) under player (3)
        m.rt.SetSiblingIndex(Mathf.Min(mapRect.childCount - 1, CountLayerBelow(layer)));
        m.rt.gameObject.name = "Marker_" + layer;
        m.rt.gameObject.SetActive(false);
        return m;
    }

    int CountLayerBelow(int layer)
    {
        int count = 0;
        for (int i = 0; i < mapRect.childCount; i++)
        {
            string nm = mapRect.GetChild(i).name;
            if (nm.StartsWith("Marker_") && int.TryParse(nm.Substring(7), out int l) && l <= layer) count++;
        }
        return count;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static Sprite MakeDotSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.DontSave;
        float r = size * 0.5f;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                byte a = (byte)(Mathf.Clamp01(r - d) * 255f);   // 1 px anti-aliased edge
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px);
        tex.Apply(false);
        var s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        s.hideFlags = HideFlags.DontSave;
        return s;
    }

    // Belah ketupat (diamond) untuk penanda Secret Shop supaya beda bentuk dari titik bulat
    static Sprite MakeDiamondSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.DontSave;
        float r = size * 0.5f;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // jarak Manhattan dari tengah: |dx| + |dy| <= r  -> belah ketupat
                float d = Mathf.Abs(x + 0.5f - r) + Mathf.Abs(y + 0.5f - r);
                byte a = (byte)(Mathf.Clamp01((r - d) * 0.7f + 0.5f) * 255f);   // tepi halus
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px);
        tex.Apply(false);
        var s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        s.hideFlags = HideFlags.DontSave;
        return s;
    }

    [ContextMenu("Rebuild Map Now")]
    void RebuildNow()
    {
        hasMap = false;
        lastSeed = int.MinValue;
        if (zone != null && zone.HasGenerated) CheckRebuild();
    }
}