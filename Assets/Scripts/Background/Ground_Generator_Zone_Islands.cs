using UnityEngine;

/// <summary>
/// Bagian tambahan Ground_Generator_Zone (partial class): API data pulau untuk spawner.
/// File ini hanya membaca data pulau yang sudah ada (GetIsland / IslandElev), tidak mengubah cara map dibuat.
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
        /// <summary>True untuk pulau awal (region 0,0) tempat player mulai.</summary>
        public bool isStart;
    }

    /// <summary>Seed dunia yang sedang dipakai.</summary>
    public int WorldSeed { get { return seed; } }

    /// <summary>Ukuran satu region (sel) = jarak antar pusat pulau.</summary>
    public int RegionSizeCells { get { return RegionSize; } }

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
}