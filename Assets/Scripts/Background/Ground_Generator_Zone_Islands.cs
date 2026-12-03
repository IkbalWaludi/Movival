using UnityEngine;

/// <summary>
/// Bagian tambahan Ground_Generator_Zone (partial class).
/// - API data pulau untuk spawner (IslandInfo, TryGetIslandPoint, ...).
/// - API mode ROOM (v3.5.18): titik keluar / masuk pulau lewat jalan di tepi region, dipakai Island_Room_Manager.
/// File ini hanya membaca data yang sudah ada (GetIsland / GetEdge / Classify), tidak mengubah cara map dibuat.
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
        /// <summary>Perkiraan radius pulau (sel). Memakai sumbu terpanjang.</summary>
        public float radiusCells;
        /// <summary>True untuk region (0,0). Di mode room, pulau yang sedang tampil selalu region (0,0).</summary>
        public bool isStart;
    }

    /// <summary>Seed dunia yang sedang dipakai (di mode room = seed pulau yang sedang tampil).</summary>
    public int WorldSeed { get { return seed; } }

    /// <summary>Ukuran satu region (sel) = jarak antar pusat pulau.</summary>
    public int RegionSizeCells { get { return RegionSize; } }

    /// <summary>Setengah ukuran region (sel). Tepi region (0,0) ada di +/- nilai ini.</summary>
    public int RegionHalfCells { get { return RegionSize / 2; } }

    /// <summary>Region tempat posisi dunia berada (region yang pusatnya paling dekat).</summary>
    public Vector2Int RegionAtWorld(Vector2 world)
    {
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
        info.radiusCells = Mathf.Max(s.ax, s.ay);
        info.isStart = rx == 0 && ry == 0;
        return true;
    }

    /// <summary>
    /// Satu percobaan titik acak DI DALAM pulau (rumput atau pasir, bukan jalan / air).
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

    // ===================== MODE ROOM =====================

    /// <summary>
    /// True kalau posisi dunia sudah melewati tepi region (0,0) lebih dari marginCells, yaitu player keluar lewat
    /// salah satu jalan. dir = sisi yang dilewati (kalau melewati dua sisi, yang paling jauh).
    /// </summary>
    public bool TryGetRoomExitTriggered(Vector2 world, float marginCells, out Room_Dir dir)
    {
        dir = Room_Dir.Right;
        if (!HasGenerated) return false;

        Vector2 c = WorldToCell(world);
        float lim = RegionSize / 2 + marginCells;

        float best = 0f;
        bool hit = false;

        if (c.x - lim > best) { best = c.x - lim; dir = Room_Dir.Right; hit = true; }
        if (-lim - c.x > best) { best = -lim - c.x; dir = Room_Dir.Left; hit = true; }
        if (c.y - lim > best) { best = c.y - lim; dir = Room_Dir.Up; hit = true; }
        if (-lim - c.y > best) { best = -lim - c.y; dir = Room_Dir.Down; hit = true; }

        return hit;
    }

    /// <summary>
    /// Titik di jalan yang keluar dari pulau (region 0,0) ke arah dir, digeser inwardCells ke arah pulau
    /// (supaya player yang tiba di sini tidak langsung memicu keluar lagi). world = posisi dunia,
    /// inwardWorld = arah menuju pulau (dunia, satuan). False kalau tidak ada jalan ke arah itu.
    /// Pulau awal selalu punya jalan ke 4 arah (jalan wajib tetangga menuju pulau awal).
    /// </summary>
    public bool TryGetRoomExit(Room_Dir dir, float inwardCells, out Vector2 world, out Vector2 inwardWorld)
    {
        world = default;
        inwardWorld = Vector2.right;
        if (!HasGenerated) return false;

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

        // Titik jalan, urut dari pulau awal ke luar
        Vector2[] pts = originIsA ? new[] { e.a, e.m, e.b } : new[] { e.b, e.m, e.a };

        // Persilangan pertama dengan tepi region (dihitung dari sisi pulau awal)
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

        // Geser ke dalam (menyusuri jalan menuju pulau). Kalau hasilnya air, coba lebih dekat ke tepi.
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