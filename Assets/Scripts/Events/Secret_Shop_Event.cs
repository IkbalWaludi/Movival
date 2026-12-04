using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Event Secret Shop (v3.5.28): menaruh KAPAL yang mengapung di air dekat tepi pulau. Dipanggil Special_Event_Manager.
/// Zombie dan crate biasa tetap spawn normal di ruangan ini (spawner tidak dimatikan).
///
/// Penempatan (deterministik lewat Island_Room_Manager.MakeRng(room, SaltShipPos)):
/// - Dari pusat pulau, tembak sinar ke Angle Samples arah. Pada tiap sinar cari garis pantai (alpha air 0,5 = garis tempat
///   player berhenti), lalu taruh kapal Shore Offset di luar garis itu.
/// - Syarat titik: seluruh kotak kapal di atas air, di dalam CameraRect (dikurangi Camera Inset), dan di luar koridor
///   keempat jalan keluar (Road Half Width + Exit Clearance), jadi tidak menghalangi jalan keluar ruangan.
/// - Kalau tidak ada yang cocok, syarat dilonggarkan bertahap (clearance, lalu inset kamera).
/// Kapal dibuat dari Ship Prefab (opsional, boleh membawa Secret_Shop_Ship sendiri) atau dari Ship Sprite / kotak berwarna.
/// </summary>
[DisallowMultipleComponent]
public class Secret_Shop_Event : MonoBehaviour
{
    [Header("Kapal (visual)")]
    [Tooltip("Opsional: prefab kapal. Kosong = dibuat dari Ship Sprite (atau kotak berwarna). Kalau berisi anak bernama 'Visual', anak itu yang bobbing.")]
    public GameObject shipPrefab;
    [Tooltip("Sprite kapal (slot sementara). Kosong = kotak berwarna.")]
    public Sprite shipSprite;
    [Tooltip("Ukuran kapal dalam unit dunia (dipakai kotak fallback dan cek penempatan di atas air).")]
    public Vector2 shipSize = new Vector2(2.6f, 1.5f);
    public Color shipColor = new Color(0.55f, 0.34f, 0.18f, 1f);
    public Color sailColor = new Color(0.93f, 0.9f, 0.8f, 1f);

    [Header("Mengapung")]
    [Tooltip("Naik-turun pelan (unit). 0 = diam.")]
    [Min(0f)] public float bobAmplitude = 0.07f;
    [Min(0f)] public float bobSpeed = 1.3f;
    [Tooltip("Miring pelan (derajat). 0 = tidak miring.")]
    [Range(0f, 10f)] public float tiltDegrees = 1.5f;

    [Header("Bayangan (opsional)")]
    public bool showShadow = true;
    public Color shadowColor = new Color(0f, 0f, 0f, 0.25f);

    [Header("Penempatan")]
    [Tooltip("Jarak pusat kapal dari garis pantai (unit). Cukup dekat supaya player yang berhenti di pantai bisa membukanya.")]
    [Min(0.2f)] public float shoreOffset = 1.5f;
    [Tooltip("Setengah lebar koridor jalan keluar (unit). Jalan keluar selebar Path Width, minimal 3.")]
    [Min(0.5f)] public float roadHalfWidth = 2f;
    [Tooltip("Jarak aman tambahan dari koridor jalan keluar (unit).")]
    [Min(0f)] public float exitClearance = 2.5f;
    [Tooltip("Kapal harus berada sejauh ini di dalam tepi CameraRect (unit), supaya selalu terlihat.")]
    [Min(0f)] public float cameraInset = 1.5f;
    [Range(12, 120)] public int angleSamples = 48;
    [Min(10f)] public float maxSearchRadius = 40f;

    [Header("Interaksi")]
    [Tooltip("Jarak maksimal (unit) dari kaki player ke kotak kapal untuk memunculkan prompt.")]
    [Min(0.3f)] public float interactRange = 1.3f;
    public string promptLabel = "Open";
    public KeyCode interactKey = KeyCode.E;

    [Header("SFX (opsional, kosong = tanpa suara)")]
    public AudioClip openSfx;
    [Range(0f, 1f)] public float openSfxVolume = 1f;

    GameObject container;
    static Sprite squareSprite;
    static Sprite discSprite;

    void OnDestroy()
    {
        End();
    }

    // ===================== API =====================

    /// <summary>Taruh kapal di ruangan ini. False kalau tidak ketemu titik air yang cocok.</summary>
    public bool Begin(Island_Room_Manager.RoomInfo room)
    {
        End();

        Island_Room_Manager mgr = Island_Room_Manager.Instance;
        if (mgr == null || mgr.Zone == null || !mgr.Zone.HasGenerated || Map_Bounds.Instance == null) return false;

        System.Random rng = Island_Room_Manager.MakeRng(room, Special_Event_Manager.SaltShipPos);
        Vector2 pos;
        if (!TryFindShipPosition(mgr, room, rng, out pos))
        {
            Debug.LogWarning("[Secret_Shop_Event] Tidak ada titik air yang cocok untuk kapal di ruangan ini. Shop dilewati.", this);
            return false;
        }

        container = new GameObject("Special_Event_Shop");

        GameObject go;
        if (shipPrefab != null)
        {
            go = Instantiate(shipPrefab, new Vector3(pos.x, pos.y, 0f), Quaternion.identity, container.transform);
            go.name = "Secret_Shop_Ship";
        }
        else
        {
            go = BuildDefaultShip(pos);
        }

        Secret_Shop_Ship ship = go.GetComponent<Secret_Shop_Ship>();
        if (ship == null) ship = go.AddComponent<Secret_Shop_Ship>();
        ship.Init(this, room);

        Debug.Log("[Secret_Shop_Event] Kapal Secret Shop di " + pos + ".", this);
        return true;
    }

    public void End()
    {
        if (container != null) Destroy(container);
        container = null;
    }

    // ===================== PENEMPATAN =====================

    bool TryFindShipPosition(Island_Room_Manager mgr, Island_Room_Manager.RoomInfo room, System.Random rng, out Vector2 pos)
    {
        pos = default(Vector2);

        Ground_Generator_Zone zone = mgr.Zone;
        Map_Bounds mb = Map_Bounds.Instance;
        Vector2 center = room.island.centerWorld;
        Rect cam = mb.CameraRect;

        Vector2[] exitPts = new Vector2[4];
        bool[] hasExit = new bool[4];
        for (int d = 0; d < 4; d++)
        {
            Vector2 inward;
            hasExit[d] = zone.TryGetRoomExit((Room_Dir)d, 0f, out exitPts[d], out inward);
        }

        // Tiga putaran: normal, clearance dikecilkan, lalu tanpa inset kamera.
        for (int pass = 0; pass < 3; pass++)
        {
            float clearance = pass == 0 ? exitClearance : (pass == 1 ? exitClearance * 0.4f : 0f);
            float inset = pass == 2 ? 0f : cameraInset;

            List<Vector2> valid = new List<Vector2>();
            float a0 = (float)(rng.NextDouble() * 360.0);

            for (int i = 0; i < angleSamples; i++)
            {
                float ang = (a0 + i * 360f / angleSamples) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));

                // Garis pantai = alpha air 0,5 (tempat player berhenti).
                float shoreT = -1f;
                for (float t = 0f; t <= maxSearchRadius; t += 0.25f)
                {
                    if (zone.WaterAlphaAtWorld(center + dir * t) >= 0.5f) { shoreT = t; break; }
                }
                if (shoreT < 0f) continue;

                Vector2 p = center + dir * (shoreT + shoreOffset);
                if (!FitsOnWater(zone, p)) continue;
                if (!InsideCamera(cam, p, inset)) continue;
                if (InExitCorridor(p, center, exitPts, hasExit, clearance)) continue;

                valid.Add(p);
            }

            if (valid.Count > 0)
            {
                pos = valid[rng.Next(valid.Count)];
                return true;
            }
        }
        return false;
    }

    // Titik tengah dan keempat sudut kotak kapal harus di atas air.
    bool FitsOnWater(Ground_Generator_Zone zone, Vector2 p)
    {
        float hx = shipSize.x * 0.45f;
        float hy = shipSize.y * 0.45f;
        const float minAlpha = 0.55f;

        if (zone.WaterAlphaAtWorld(p) < minAlpha) return false;
        if (zone.WaterAlphaAtWorld(p + new Vector2(hx, hy)) < minAlpha) return false;
        if (zone.WaterAlphaAtWorld(p + new Vector2(-hx, hy)) < minAlpha) return false;
        if (zone.WaterAlphaAtWorld(p + new Vector2(hx, -hy)) < minAlpha) return false;
        if (zone.WaterAlphaAtWorld(p + new Vector2(-hx, -hy)) < minAlpha) return false;
        return true;
    }

    bool InsideCamera(Rect cam, Vector2 p, float inset)
    {
        float hx = shipSize.x * 0.5f;
        float hy = shipSize.y * 0.5f;
        return p.x - hx >= cam.xMin + inset && p.x + hx <= cam.xMax - inset &&
               p.y - hy >= cam.yMin + inset && p.y + hy <= cam.yMax - inset;
    }

    // Koridor jalan keluar: jalan lurus dari pulau ke arah keluar. Titik jalan (exitPts) memberi koordinat sumbunya.
    bool InExitCorridor(Vector2 p, Vector2 center, Vector2[] exitPts, bool[] hasExit, float clearance)
    {
        for (int d = 0; d < 4; d++)
        {
            if (!hasExit[d]) continue;

            Vector2 e = exitPts[d];
            bool horizontal = d == (int)Room_Dir.Right || d == (int)Room_Dir.Left;
            float limit = roadHalfWidth + clearance + (horizontal ? shipSize.y : shipSize.x) * 0.5f;

            switch ((Room_Dir)d)
            {
                case Room_Dir.Right: if (p.x > center.x && Mathf.Abs(p.y - e.y) < limit) return true; break;
                case Room_Dir.Left:  if (p.x < center.x && Mathf.Abs(p.y - e.y) < limit) return true; break;
                case Room_Dir.Up:    if (p.y > center.y && Mathf.Abs(p.x - e.x) < limit) return true; break;
                case Room_Dir.Down:  if (p.y < center.y && Mathf.Abs(p.x - e.x) < limit) return true; break;
            }
        }
        return false;
    }

    // ===================== KAPAL FALLBACK =====================

    GameObject BuildDefaultShip(Vector2 pos)
    {
        GameObject root = new GameObject("Secret_Shop_Ship");
        root.transform.SetParent(container.transform, false);
        root.transform.position = new Vector3(pos.x, pos.y, 0f);

        int layerId = PlayerSortingLayerId();

        Transform vis = new GameObject("Visual").transform;
        vis.SetParent(root.transform, false);

        if (showShadow)
        {
            // Bayangan di luar Visual supaya tidak ikut bobbing.
            Transform sh = new GameObject("Shadow").transform;
            sh.SetParent(root.transform, false);
            sh.localPosition = new Vector3(0f, -shipSize.y * 0.3f, 0f);
            sh.localScale = new Vector3(shipSize.x * 1.1f, shipSize.y * 0.6f, 1f);
            AddRenderer(sh, DiscSprite(), shadowColor, layerId, -2);
        }

        if (shipSprite != null)
        {
            AddRenderer(vis, shipSprite, Color.white, layerId, 0);
        }
        else
        {
            // Kotak berwarna: lambung, tiang, layar.
            MakeBox(vis, "Hull", new Vector2(0f, -shipSize.y * 0.3f), new Vector2(shipSize.x, shipSize.y * 0.4f), shipColor, layerId, 0);
            MakeBox(vis, "Mast", new Vector2(0f, shipSize.y * 0.05f), new Vector2(shipSize.x * 0.06f, shipSize.y * 0.7f), shipColor * 0.65f, layerId, 1);
            MakeBox(vis, "Sail", new Vector2(shipSize.x * 0.2f, shipSize.y * 0.12f), new Vector2(shipSize.x * 0.35f, shipSize.y * 0.5f), sailColor, layerId, 2);
        }

        return root;
    }

    static void MakeBox(Transform parent, string name, Vector2 localPos, Vector2 size, Color color, int layerId, int order)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(localPos.x, localPos.y, 0f);
        t.localScale = new Vector3(size.x, size.y, 1f);
        color.a = 1f;
        AddRenderer(t, SquareSprite(), color, layerId, order);
    }

    static SpriteRenderer AddRenderer(Transform t, Sprite sprite, Color color, int layerId, int order)
    {
        SpriteRenderer sr = t.gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingLayerID = layerId;
        sr.sortingOrder = order;
        return sr;
    }

    // Sorting layer sama dengan player supaya Y_Sort kapal bercampur benar dengan unit lain.
    static int PlayerSortingLayerId()
    {
        Player_Movement pm = FindFirstObjectByType<Player_Movement>();
        SpriteRenderer sr = pm != null ? pm.GetComponentInChildren<SpriteRenderer>() : null;
        return sr != null ? sr.sortingLayerID : 0;
    }

    static Sprite SquareSprite()
    {
        if (squareSprite != null) return squareSprite;
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, Color.white);
        tex.filterMode = FilterMode.Point;
        tex.Apply();
        squareSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return squareSprite;
    }

    static Sprite DiscSprite()
    {
        if (discSprite != null) return discSprite;
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r;
                float dy = y + 0.5f - r;
                float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        discSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return discSprite;
    }
}
