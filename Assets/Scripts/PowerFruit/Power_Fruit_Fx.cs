using UnityEngine;

/// <summary>
/// Pembuat efek visual Power Fruit lewat kode (tanpa asset), sama seperti Loot_Drop_Fx / Crate_Break_VFX:
/// petir bergerigi, ledakan area (cincin + isi), dan bara api.
/// </summary>
public static class Power_Fruit_Fx
{
    /// <summary>Urutan tampil efek yang harus di atas semua unit (Y_Sort memakai kira-kira -Y x 100).</summary>
    public const int TopOrder = 20000;

    static Sprite squareSprite, discSprite, ringSprite;

    // ---------- sprite buatan kode ----------
    public static Sprite Square()
    {
        if (squareSprite != null) return squareSprite;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = Color.white;
        tex.SetPixels(px); tex.Apply();
        squareSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);   // 1 unit
        return squareSprite;
    }

    public static Sprite Disc()
    {
        if (discSprite == null) discSprite = BuildRound(false);
        return discSprite;
    }

    public static Sprite Ring()
    {
        if (ringSprite == null) ringSprite = BuildRound(true);
        return ringSprite;
    }

    // Lingkaran berdiameter 1 unit
    static Sprite BuildRound(bool ring)
    {
        const int N = 64;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float nx = (x + 0.5f - N / 2f) / (N / 2f);
                float ny = (y + 0.5f - N / 2f) / (N / 2f);
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Clamp01((1f - d) * 10f);
                if (ring) a *= Mathf.Clamp01((d - 0.78f) * 12f);
                px[y * N + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
    }

    // ---------- bantu ----------
    /// <summary>Titik tengah badan sebuah unit (dari sprite-nya), dipakai sebagai titik sambar petir.</summary>
    public static Vector2 CenterOf(Component c)
    {
        if (c == null) return Vector2.zero;
        var sr = c.GetComponentInChildren<SpriteRenderer>();
        if (sr != null && sr.sprite != null) return sr.bounds.center;
        return (Vector2)c.transform.position + Vector2.up * 0.5f;
    }

    public static int LayerOf(SpriteRenderer sr)
    {
        return sr != null ? sr.sortingLayerID : 0;
    }

    public static SpriteRenderer Make(Transform parent, string name, Sprite sp, Color col, Vector2 pos,
                                      Vector2 scale, float rotZ, int layerId, int order)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(pos.x, pos.y, 0f);
        go.transform.rotation = Quaternion.Euler(0f, 0f, rotZ);
        go.transform.localScale = new Vector3(scale.x, scale.y, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingLayerID = layerId;
        sr.sortingOrder = order;
        return sr;
    }

    // ---------- petir ----------
    /// <summary>Petir bergerigi dari titik a ke titik b. Memudar sendiri dalam [life] detik.</summary>
    public static void Lightning(Vector2 a, Vector2 b, Color glow, int layerId, float life = 0.2f)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        if (len < 0.02f) return;

        Vector2 dir = d / len;
        Vector2 perp = new Vector2(-dir.y, dir.x);
        int segs = Mathf.Clamp(Mathf.CeilToInt(len / 0.3f), 2, 14);

        var pts = new Vector2[segs + 1];
        pts[0] = a;
        pts[segs] = b;
        for (int i = 1; i < segs; i++)
            pts[i] = a + dir * (len * i / segs) + perp * Random.Range(-0.14f, 0.14f);

        var root = new GameObject("Lightning_Fx");
        root.transform.position = new Vector3(a.x, a.y, 0f);

        Color core = Color.white;
        Color halo = glow; halo.a = 0.45f;

        for (int i = 0; i < segs; i++)
        {
            Vector2 p0 = pts[i], p1 = pts[i + 1];
            Vector2 mid = (p0 + p1) * 0.5f;
            Vector2 seg = p1 - p0;
            float ang = Mathf.Atan2(seg.y, seg.x) * Mathf.Rad2Deg;
            float l = seg.magnitude;

            Make(root.transform, "Halo", Square(), halo, mid, new Vector2(l + 0.12f, 0.17f), ang, layerId, TopOrder);
            Make(root.transform, "Core", Square(), core, mid, new Vector2(l + 0.06f, 0.05f), ang, layerId, TopOrder + 1);
        }

        // percikan di titik sambar
        Make(root.transform, "Spark", Disc(), halo, b, new Vector2(0.45f, 0.45f), 0f, layerId, TopOrder);

        var fade = root.AddComponent<Fx_Fade>();
        fade.life = life;
    }

    // ---------- ledakan area ----------
    /// <summary>Cincin + isi yang membesar lalu memudar, tepat selebar radius damage.</summary>
    public static void Burst(Vector2 center, float radius, Color col, int layerId, int order, float life = 0.35f)
    {
        var root = new GameObject("Burst_Fx");
        root.transform.position = new Vector3(center.x, center.y, 0f);

        Color fill = col; fill.a = 0.35f;
        Color edge = col; edge.a = 0.9f;
        Vector2 size = new Vector2(radius * 2f, radius * 2f);

        Make(root.transform, "Fill", Disc(), fill, center, size, 0f, layerId, order);
        Make(root.transform, "Ring", Ring(), edge, center, size, 0f, layerId, order + 1);

        var fade = root.AddComponent<Fx_Fade>();
        fade.life = life;
        fade.fromScale = 0.35f;
        fade.toScale = 1f;
    }

    // ---------- bara api ----------
    public static void Ember(Vector2 pos, Color col, int layerId, int order, float size = 0.1f,
                             float life = 0.45f, float rise = 1.1f)
    {
        var sr = Make(null, "Ember", Disc(), col, pos, new Vector2(size, size), 0f, layerId, order);
        var fade = sr.gameObject.AddComponent<Fx_Fade>();
        fade.life = life;
        fade.fromScale = 1f;
        fade.toScale = 0.2f;
        fade.velocity = new Vector2(Random.Range(-0.2f, 0.2f), rise);
    }
}
