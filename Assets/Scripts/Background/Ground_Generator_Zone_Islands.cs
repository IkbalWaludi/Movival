using UnityEngine;

/// <summary>
/// Bagian tambahan Ground_Generator_Zone (partial class).
/// - API data pulau untuk spawner (IslandInfo, TryGetIslandPoint, ...).
/// - MODE ROOM (v3.5.19): satu pulau di origin + 4 jalan PENDEK lurus dari tepi pulau (kanan / kiri / atas / bawah).
///   Panjang jalan diatur Island_Room_Manager lewat SetRoomMode (Path Length), tidak lagi bergantung ukuran region.
///   Tiap arah punya "garis keluar" = ujung darat terjauh ke arah itu + Path Length. Garis keluar juga = tepi kamera.
///   Player memicu transisi setelah melewati garis keluar + Exit Margin.
/// Kelas utama harus dideklarasikan: public partial class Ground_Generator_Zone
/// </summary>
public partial class Ground_Generator_Zone
{
    /// <summary>Ringkasan satu pulau (satu pulau per region).</summary>
    public struct IslandInfo
    {
        public int regionX, regionY;
        /// <summary>Pusat pulau, koordinat sel global.</summary>
        public Vector2 centerCell;
        /// <summary>Pusat pulau, posisi dunia.</summary>
        public Vector2 centerWorld;
        /// <summary>Perkiraan radius pulau (sel), dari pusat ke titik terjauh bentuknya.</summary>
        public float radiusCells;
        /// <summary>True untuk region (0,0). Di mode room, pulau yang sedang tampil selalu region (0,0).</summary>
        public bool isStart;
    }

    // ===================== MODE ROOM: STATE =====================

    /// <summary>Jalan diteruskan sejauh ini (sel) setelah titik pemicu, supaya ujungnya tidak terlihat.</summary>
    private const float RoomStubOvershoot = 3f;
    /// <summary>Jalan dimulai dari titik darat yang minimal sejauh ini (sel) dari tepi pulau.</summary>
    private const float RoomSolidInset = 2f;
    /// <summary>Lebar minimal jalan di mode room (sel), supaya gradien air tidak menutup jalan.</summary>
    private const float RoomStubMinWidth = 3f;

    private bool roomMode;
    private float roomPathLength = 3f;
    private float roomExitMargin = 2f;
    private float roomCameraMargin;
    private Vector2 roomViewHalf;
    private bool roomIsStart = true;
    private RoomLayout roomLayout;

    /// <summary>Tata letak jalan keluar pulau di mode room. Index = (int)Room_Dir (0 kanan, 1 kiri, 2 atas, 3 bawah).</summary>
    private class RoomLayout
    {
        public readonly Vector2[] start = new Vector2[4];   // titik awal jalan (sel), di darat
        public readonly Vector2[] end = new Vector2[4];     // ujung jalan (sel), di luar titik pemicu
        public readonly float[] exitLine = new float[4];    // garis keluar: x untuk kanan/kiri, y untuk atas/bawah (sel)
        public float minX, maxX, minY, maxY;                // kotak darat pulau (sel)
        public int cellX0, cellY0, cellX1, cellY1;          // persegi ruangan yang digambar (sel; X1/Y1 eksklusif)
    }

    /// <summary>True kalau generator sedang dalam mode room (Island_Room_Manager).</summary>
    public bool IsRoomMode { get { return roomMode; } }

    /// <summary>Panjang jalan keluar di mode room (sel).</summary>
    public float RoomPathLength { get { return roomPathLength; } }

    /// <summary>
    /// Jarak terjauh (sel) dari origin yang mungkin berisi darat atau jalan di mode room, untuk menghitung chunk
    /// yang harus dimuat. Tidak termasuk tambahan jalan untuk layar lebar (manager menambahkannya sendiri).
    /// </summary>
    public float RoomMaxReachCells
    {
        get { return MaxShapeReach() + roomPathLength + roomExitMargin + RoomStubOvershoot + 2f; }
    }

    /// <summary>
    /// Nyalakan / matikan mode room. Panggil SEBELUM Generate / Regenerate.
    /// pathLengthCells = panjang jalan dari tepi pulau sampai garis keluar (= tepi kamera).
    /// exitMarginCells = player harus melewati garis keluar sejauh ini untuk memicu transisi.
    /// viewHalfCells = setengah area pandang kamera (sel); persegi ruangan minimal seluas layar.
    /// cameraMarginCells = tambahan batas kamera dari garis keluar (sel), sama dengan Camera Margin di manager.
    /// Hanya persegi ruangan (pulau + jalan + area kamera) yang digambar; di luar itu kosong.
    /// </summary>
    public void SetRoomMode(bool on, float pathLengthCells, float exitMarginCells, Vector2 viewHalfCells, float cameraMarginCells = 0f)
    {
        roomMode = on;
        roomPathLength = Mathf.Max(0.5f, pathLengthCells);
        roomExitMargin = Mathf.Max(0f, exitMarginCells);
        roomCameraMargin = cameraMarginCells;
        roomViewHalf = new Vector2(Mathf.Max(0f, viewHalfCells.x), Mathf.Max(0f, viewHalfCells.y));
        roomLayout = null;
        islands.Clear();
        edges.Clear();
    }

    /// <summary>
    /// Mode room: beri tahu apakah pulau berikutnya adalah ruangan awal (0,0). Ruangan awal selalu bentuk Round.
    /// Panggil SEBELUM Regenerate.
    /// </summary>
    public void SetRoomStartIsland(bool isStart)
    {
        if (roomIsStart == isStart) return;
        roomIsStart = isStart;
        roomLayout = null;
        islands.Clear();
    }

    /// <summary>
    /// Mode infinite: batasi dunia ke persegi +/- cells dari origin (di luar = air). 0 = tanpa batas.
    /// Tidak dipakai di mode room (mode room memang hanya punya satu pulau). Tidak direset oleh Clear().
    /// </summary>
    public void SetRoomLimit(float cells)
    {
        roomLimitCells = Mathf.Max(0f, cells);
    }

    // ===================== DATA PULAU =====================

    /// <summary>Seed dunia yang sedang dipakai (di mode room = seed pulau yang sedang tampil).</summary>
    public int WorldSeed { get { return seed; } }

    /// <summary>Ukuran satu region (sel) = jarak antar pusat pulau di mode infinite.</summary>
    public int RegionSizeCells { get { return RegionSize; } }

    /// <summary>Setengah ukuran region (sel).</summary>
    public int RegionHalfCells { get { return RegionSize / 2; } }

    /// <summary>Region tempat posisi dunia berada (region yang pusatnya paling dekat).</summary>
    public Vector2Int RegionAtWorld(Vector2 world)
    {
        if (roomMode) return Vector2Int.zero;

        Vector2 c = WorldToCell(world);
        int S = RegionSize;
        return new Vector2Int(
            FloorDiv(Mathf.FloorToInt(c.x) + S / 2, S),
            FloorDiv(Mathf.FloorToInt(c.y) + S / 2, S));
    }

    /// <summary>Koordinat sel kontinu -> posisi dunia (kebalikan WorldToCell).</summary>
    public Vector2 CellToWorld(Vector2 cell)
    {
        Transform t = rootT != null ? rootT : transform;
        Vector3 w = t.TransformPoint(new Vector3(cell.x * tileSize.x, cell.y * tileSize.y, 0f));
        return new Vector2(w.x, w.y);
    }

    /// <summary>Data pulau di region (rx, ry). Tiap region selalu punya satu pulau.</summary>
    public bool TryGetIslandInfo(int rx, int ry, out IslandInfo info)
    {
        info = default;
        if (!HasGenerated) return false;

        Island s = GetIsland(rx, ry);
        info.regionX = rx;
        info.regionY = ry;
        info.centerCell = new Vector2(s.cx, s.cy);
        info.centerWorld = CellToWorld(info.centerCell);
        info.radiusCells = s.extent;
        info.isStart = rx == 0 && ry == 0;
        return true;
    }

    /// <summary>
    /// Satu percobaan titik acak DI DALAM pulau (rumput atau pasir, bukan jalan / air / danau laguna).
    /// inset = jarak minimal dari tepi pulau ke dalam (sel). 2 = aman dari gradien air.
    /// Dipanggil berulang oleh spawner sampai lolos syarat lain (jarak player, dll).
    /// </summary>
    public bool TryGetIslandPoint(int rx, int ry, System.Random rng, float inset, out Vector2 world)
    {
        world = default;
        if (!HasGenerated || rng == null) return false;

        Island s = GetIsland(rx, ry);
        float r = s.reach;

        float px = s.cx + ((float)rng.NextDouble() * 2f - 1f) * r;
        float py = s.cy + ((float)rng.NextDouble() * 2f - 1f) * r;

        if (IslandElev(s, px, py) < Mathf.Max(0.1f, inset)) return false;

        world = CellToWorld(new Vector2(px, py));
        return true;
    }

    // ===================== MODE ROOM: LAYOUT =====================

    /// <summary>Hitung (sekali per pulau) kotak darat, titik awal jalan, garis keluar, dan ujung jalan.</summary>
    private RoomLayout GetRoomLayout()
    {
        if (roomLayout != null) return roomLayout;

        Island s = GetIsland(0, 0);
        RoomLayout L = new RoomLayout();

        int r = Mathf.CeilToInt(s.reach) + 1;
        int x0 = Mathf.FloorToInt(s.cx) - r, x1 = Mathf.CeilToInt(s.cx) + r;
        int y0 = Mathf.FloorToInt(s.cy) - r, y1 = Mathf.CeilToInt(s.cy) + r;

        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        float[] bestP = { float.MinValue, float.MinValue, float.MinValue, float.MinValue };
        float[] bestS = { float.MinValue, float.MinValue, float.MinValue, float.MinValue };
        bool[] found = new bool[4];
        bool anyLand = false;

        for (int gy = y0; gy <= y1; gy++)
        {
            for (int gx = x0; gx <= x1; gx++)
            {
                float px = gx + 0.5f, py = gy + 0.5f;
                float e = IslandElev(s, px, py);
                if (e < 0f) continue;

                anyLand = true;
                if (gx < minX) minX = gx;
                if (gx + 1 > maxX) maxX = gx + 1;
                if (gy < minY) minY = gy;
                if (gy + 1 > maxY) maxY = gy + 1;

                if (e < RoomSolidInset) continue;

                // Titik awal jalan tiap arah: darat kokoh paling jauh ke arah itu, yang paling dekat ke sumbu pusat
                for (int d = 0; d < 4; d++)
                {
                    float prim, sec;
                    switch (d)
                    {
                        case 0: prim = px; sec = -Mathf.Abs(py - s.cy); break;
                        case 1: prim = -px; sec = -Mathf.Abs(py - s.cy); break;
                        case 2: prim = py; sec = -Mathf.Abs(px - s.cx); break;
                        default: prim = -py; sec = -Mathf.Abs(px - s.cx); break;
                    }

                    if (prim > bestP[d] + 1e-4f || (Mathf.Abs(prim - bestP[d]) <= 1e-4f && sec > bestS[d]))
                    {
                        bestP[d] = prim;
                        bestS[d] = sec;
                        L.start[d] = new Vector2(px, py);
                        found[d] = true;
                    }
                }
            }
        }

        if (!anyLand)
        {
            minX = s.cx - 1f; maxX = s.cx + 1f;
            minY = s.cy - 1f; maxY = s.cy + 1f;
            Debug.LogWarning("[Ground_Generator_Zone] Pulau room tidak punya darat. Cek konstanta bentuk pulau.", this);
        }
        for (int d = 0; d < 4; d++)
            if (!found[d]) L.start[d] = new Vector2(s.cx, s.cy);

        L.minX = minX; L.maxX = maxX; L.minY = minY; L.maxY = maxY;

        // Garis keluar = ujung darat terjauh + panjang jalan
        L.exitLine[(int)Room_Dir.Right] = maxX + roomPathLength;
        L.exitLine[(int)Room_Dir.Left] = minX - roomPathLength;
        L.exitLine[(int)Room_Dir.Up] = maxY + roomPathLength;
        L.exitLine[(int)Room_Dir.Down] = minY - roomPathLength;

        // Persegi kamera = garis keluar +/- Camera Margin, diperlebar kalau lebih kecil dari layar
        float camL = L.exitLine[1] - roomCameraMargin, camR = L.exitLine[0] + roomCameraMargin;
        float camD = L.exitLine[3] - roomCameraMargin, camU = L.exitLine[2] + roomCameraMargin;
        float needW = roomViewHalf.x * 2f + 1f, needH = roomViewHalf.y * 2f + 1f;
        if (camR - camL < needW) { float c = (camL + camR) * 0.5f; camL = c - needW * 0.5f; camR = c + needW * 0.5f; }
        if (camU - camD < needH) { float c = (camU + camD) * 0.5f; camD = c - needH * 0.5f; camU = c + needH * 0.5f; }

        // Persegi ruangan yang digambar = persegi kamera + area jalan sampai titik pemicu (+2 sel untuk badan player)
        float walk = roomExitMargin + 2f;
        L.cellX0 = Mathf.FloorToInt(Mathf.Min(camL, L.exitLine[1] - walk)) - 1;
        L.cellX1 = Mathf.CeilToInt(Mathf.Max(camR, L.exitLine[0] + walk)) + 1;
        L.cellY0 = Mathf.FloorToInt(Mathf.Min(camD, L.exitLine[3] - walk)) - 1;
        L.cellY1 = Mathf.CeilToInt(Mathf.Max(camU, L.exitLine[2] + walk)) + 1;

        // Ujung jalan = sedikit di luar tepi persegi ruangan (bagian di luar persegi tidak digambar)
        L.end[0] = new Vector2(L.cellX1 + RoomStubOvershoot, L.start[0].y);
        L.end[1] = new Vector2(L.cellX0 - RoomStubOvershoot, L.start[1].y);
        L.end[2] = new Vector2(L.start[2].x, L.cellY1 + RoomStubOvershoot);
        L.end[3] = new Vector2(L.start[3].x, L.cellY0 - RoomStubOvershoot);

        roomLayout = L;
        return L;
    }

    /// <summary>True kalau sel (gx, gy) ada di dalam persegi ruangan yang digambar (mode room).</summary>
    private bool InRoomRect(int gx, int gy)
    {
        RoomLayout L = GetRoomLayout();
        return gx >= L.cellX0 && gx < L.cellX1 && gy >= L.cellY0 && gy < L.cellY1;
    }

    /// <summary>Persegi ruangan yang digambar, dalam posisi dunia (mode room). False kalau bukan mode room.</summary>
    public bool TryGetRoomDrawRect(out Rect rect)
    {
        rect = default;
        if (!HasGenerated || !roomMode) return false;

        RoomLayout L = GetRoomLayout();
        Vector2 a = CellToWorld(new Vector2(L.cellX0, L.cellY0));
        Vector2 b = CellToWorld(new Vector2(L.cellX1, L.cellY1));
        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    /// <summary>Elevasi jalan pendek mode room (>= 0 = di atas jalan).</summary>
    private float RoomStubElev(float px, float py)
    {
        RoomLayout L = GetRoomLayout();
        float half = Mathf.Max(pathWidth, RoomStubMinWidth) * 0.5f;
        Vector2 p = new Vector2(px, py);

        float best = float.NegativeInfinity;
        for (int d = 0; d < 4; d++)
        {
            float e = half - SegDist(p, L.start[d], L.end[d]);
            if (e > best) best = e;
        }
        return best;
    }

    /// <summary>Jenis sel di mode room: satu pulau di origin + 4 jalan pendek, sisanya air.</summary>
    private byte ClassifyRoom(int gx, int gy)
    {
        float px = gx + 0.5f, py = gy + 0.5f;

        float e = IslandElev(GetIsland(0, 0), px, py);
        if (e >= 0f) return LandKind(e, gx, gy);

        if (RoomStubElev(px, py) >= 0f) return KPath;
        return KWater;
    }

    // ===================== MODE ROOM: API =====================

    /// <summary>
    /// Persegi dunia satu ruangan. Mode room: dibatasi garis keluar keempat arah (+/- marginCells).
    /// Mode infinite: region (0,0) +/- marginCells. Dipakai untuk batas kamera.
    /// </summary>
    public bool TryGetRoomWorldRect(float marginCells, out Rect rect)
    {
        rect = default;
        if (!HasGenerated) return false;

        Vector2 a, b;
        if (roomMode)
        {
            RoomLayout L = GetRoomLayout();
            a = CellToWorld(new Vector2(L.exitLine[1] - marginCells, L.exitLine[3] - marginCells));
            b = CellToWorld(new Vector2(L.exitLine[0] + marginCells, L.exitLine[2] + marginCells));
        }
        else
        {
            float h = RegionSize / 2 + marginCells;
            a = CellToWorld(new Vector2(-h, -h));
            b = CellToWorld(new Vector2(h, h));
        }

        rect = Rect.MinMaxRect(
            Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y),
            Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    /// <summary>
    /// True kalau posisi dunia sudah melewati garis keluar lebih dari marginCells.
    /// dir = sisi yang dilewati (kalau melewati dua sisi, yang paling jauh).
    /// </summary>
    public bool TryGetRoomExitTriggered(Vector2 world, float marginCells, out Room_Dir dir)
    {
        dir = Room_Dir.Right;
        if (!HasGenerated) return false;

        Vector2 c = WorldToCell(world);

        float limR, limL, limU, limD;
        if (roomMode)
        {
            RoomLayout L = GetRoomLayout();
            limR = L.exitLine[0] + marginCells;
            limL = L.exitLine[1] - marginCells;
            limU = L.exitLine[2] + marginCells;
            limD = L.exitLine[3] - marginCells;
        }
        else
        {
            float lim = RegionSize / 2 + marginCells;
            limR = lim; limL = -lim; limU = lim; limD = -lim;
        }

        float best = 0f;
        bool hit = false;

        if (c.x - limR > best) { best = c.x - limR; dir = Room_Dir.Right; hit = true; }
        if (limL - c.x > best) { best = limL - c.x; dir = Room_Dir.Left; hit = true; }
        if (c.y - limU > best) { best = c.y - limU; dir = Room_Dir.Up; hit = true; }
        if (limD - c.y > best) { best = limD - c.y; dir = Room_Dir.Down; hit = true; }

        return hit;
    }

    /// <summary>
    /// Titik di jalan keluar ke arah dir, sejauh inwardCells di dalam garis keluar (supaya player yang tiba di sini
    /// tidak langsung memicu keluar lagi). world = posisi dunia, inwardWorld = arah menuju pulau (dunia, satuan).
    /// Mode room: selalu ada jalan ke 4 arah. Mode infinite: false kalau tidak ada jalan ke arah itu.
    /// </summary>
    public bool TryGetRoomExit(Room_Dir dir, float inwardCells, out Vector2 world, out Vector2 inwardWorld)
    {
        world = default;
        inwardWorld = Vector2.right;
        if (!HasGenerated) return false;

        if (roomMode) return TryGetRoomExitRoom(dir, inwardCells, out world, out inwardWorld);
        return TryGetRoomExitInfinite(dir, inwardCells, out world, out inwardWorld);
    }

    private bool TryGetRoomExitRoom(Room_Dir dir, float inwardCells, out Vector2 world, out Vector2 inwardWorld)
    {
        RoomLayout L = GetRoomLayout();
        int d = (int)dir;
        Vector2 st = L.start[d];
        Vector2 arrive;
        Vector2 inwardCell;

        // Titik tiba: inwardCells di dalam garis keluar, tapi tidak lebih dalam dari titik awal jalan (darat kokoh)
        switch (dir)
        {
            case Room_Dir.Right:
                arrive = new Vector2(Mathf.Max(st.x, L.exitLine[d] - inwardCells), st.y);
                inwardCell = Vector2.left;
                break;
            case Room_Dir.Left:
                arrive = new Vector2(Mathf.Min(st.x, L.exitLine[d] + inwardCells), st.y);
                inwardCell = Vector2.right;
                break;
            case Room_Dir.Up:
                arrive = new Vector2(st.x, Mathf.Max(st.y, L.exitLine[d] - inwardCells));
                inwardCell = Vector2.down;
                break;
            default:
                arrive = new Vector2(st.x, Mathf.Min(st.y, L.exitLine[d] + inwardCells));
                inwardCell = Vector2.up;
                break;
        }

        world = CellToWorld(arrive);
        Vector2 dw = CellToWorld(arrive + inwardCell) - world;
        inwardWorld = dw.sqrMagnitude > 1e-6f ? dw.normalized : Vector2.right;
        return true;
    }

    private bool TryGetRoomExitInfinite(Room_Dir dir, float inwardCells, out Vector2 world, out Vector2 inwardWorld)
    {
        world = default;
        inwardWorld = Vector2.right;

        float half = RegionSize / 2;
        PathEdge e;
        bool axisX;
        float boundary;
        bool originIsA;

        switch (dir)
        {
            case Room_Dir.Right: e = GetEdge(0, 0, true); axisX = true; boundary = half; originIsA = true; break;
            case Room_Dir.Left: e = GetEdge(-1, 0, true); axisX = true; boundary = -half; originIsA = false; break;
            case Room_Dir.Up: e = GetEdge(0, 0, false); axisX = false; boundary = half; originIsA = true; break;
            default: e = GetEdge(0, -1, false); axisX = false; boundary = -half; originIsA = false; break;
        }

        if (e == null || !e.exists) return false;

        Vector2[] pts = originIsA ? new[] { e.a, e.m, e.b } : new[] { e.b, e.m, e.a };

        int seg = -1;
        Vector2 hit = default;
        for (int i = 0; i < 2; i++)
        {
            float c0 = (axisX ? pts[i].x : pts[i].y) - boundary;
            float c1 = (axisX ? pts[i + 1].x : pts[i + 1].y) - boundary;
            if (c0 * c1 > 0f) continue;
            if (Mathf.Abs(c1 - c0) < 1e-5f) continue;

            float t = Mathf.Clamp01(-c0 / (c1 - c0));
            hit = Vector2.Lerp(pts[i], pts[i + 1], t);
            seg = i;
            break;
        }
        if (seg < 0) return false;

        float[] tries = { inwardCells, inwardCells * 0.5f, 0f };
        Vector2 arrive = hit;
        for (int k = 0; k < tries.Length; k++)
        {
            Vector2 cand = tries[k] > 0.01f ? WalkBack(pts, seg, hit, tries[k]) : hit;
            arrive = cand;

            bool dry = Classify(Mathf.FloorToInt(cand.x), Mathf.FloorToInt(cand.y)) != KWater &&
                       WaterAlphaAtCell(cand.x, cand.y) < 0.45f;
            if (dry) break;
        }

        Vector2 dirCell = arrive - hit;
        if (dirCell.sqrMagnitude < 1e-4f) dirCell = pts[seg] - hit;
        if (dirCell.sqrMagnitude < 1e-6f) dirCell = axisX ? new Vector2(-Mathf.Sign(boundary), 0f) : new Vector2(0f, -Mathf.Sign(boundary));
        dirCell.Normalize();

        Vector2 w0 = CellToWorld(arrive);
        Vector2 w1 = CellToWorld(arrive + dirCell);
        Vector2 dw = w1 - w0;

        world = w0;
        inwardWorld = dw.sqrMagnitude > 1e-6f ? dw.normalized : Vector2.right;
        return true;
    }

    /// <summary>Jalan sejauh dist (sel) dari titik hit pada segmen seg, menyusuri garis jalan ke arah pulau awal.</summary>
    private static Vector2 WalkBack(Vector2[] pts, int seg, Vector2 hit, float dist)
    {
        Vector2 pos = hit;
        int s = seg;
        Vector2 target = pts[s];

        while (dist > 0f)
        {
            Vector2 to = target - pos;
            float len = to.magnitude;
            if (len >= dist) return pos + to / Mathf.Max(len, 1e-5f) * dist;

            pos = target;
            dist -= len;
            if (s == 0) return pos;
            s--;
            target = pts[s];
        }
        return pos;
    }
}