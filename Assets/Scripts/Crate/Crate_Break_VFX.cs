using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// VFX peti hancur, dibuat sepenuhnya lewat kode (tanpa asset): serpihan pixel yang terlempar
/// lalu jatuh ke tanah (disimulasikan dengan "tinggi" z untuk sudut pandang top-down),
/// ditambah debu yang mengembang dan memudar. Objek menghapus dirinya sendiri setelah selesai.
///
/// Dipanggil lewat Crate_Break_VFX.Play(...) dari Crate_Openable.
/// </summary>
public class Crate_Break_VFX : MonoBehaviour
{
    [System.Serializable]
    public class Settings
    {
        [Header("Serpihan")]
        [Min(0)] public int chunkCount = 12;
        public Color[] chunkColors =
        {
            new Color(0.55f, 0.36f, 0.20f),
            new Color(0.42f, 0.27f, 0.15f),
            new Color(0.70f, 0.50f, 0.30f)
        };
        [Tooltip("Ukuran serpihan dalam satuan dunia (1 tile = 1 unit).")]
        [Min(0.01f)] public float chunkSize = 0.09f;
        [Tooltip("Kecepatan lempar ke samping.")]
        [Min(0f)] public float launchSpeed = 1.6f;
        [Tooltip("Kecepatan lempar ke atas.")]
        [Min(0f)] public float launchUp = 3.2f;
        [Min(0.1f)] public float gravity = 12f;
        [Tooltip("Lama serpihan diam di tanah sebelum memudar.")]
        [Min(0f)] public float stayTime = 0.5f;
        [Min(0.05f)] public float fadeTime = 0.5f;

        [Header("Debu")]
        [Min(0)] public int dustCount = 5;
        public Color dustColor = new Color(0.85f, 0.78f, 0.65f, 0.7f);
        [Min(0.05f)] public float dustSize = 0.5f;
        [Min(0.05f)] public float dustLife = 0.45f;
    }

    private class Chunk
    {
        public Transform t;
        public SpriteRenderer sr;
        public Vector2 ground;   // posisi di tanah (x, y)
        public Vector2 vel;      // kecepatan di bidang tanah
        public float z, vz;      // tinggi di atas tanah dan kecepatan vertikal
        public Color color;
        public bool landed, done;
        public float landedAt;
    }

    private class Puff
    {
        public Transform t;
        public SpriteRenderer sr;
        public Vector3 start;
        public float age;
        public bool done;
    }

    private static Sprite pixelSprite;
    private static Sprite circleSprite;

    private readonly List<Chunk> chunks = new List<Chunk>();
    private readonly List<Puff> puffs = new List<Puff>();
    private Settings s;
    private float age;
    private float baseZ;

    // ===== API =====

    /// <param name="groundCenter">Titik dasar peti (tengah bawah).</param>
    /// <param name="halfSize">Setengah lebar dan tinggi sprite peti (bounds.extents).</param>
    public static void Play(Vector3 groundCenter, Vector2 halfSize, int sortingLayerId, int sortingOrder, Settings settings)
    {
        var go = new GameObject("Crate_Break_VFX");
        go.transform.position = groundCenter;
        var fx = go.AddComponent<Crate_Break_VFX>();
        fx.Init(groundCenter, halfSize, sortingLayerId, sortingOrder, settings ?? new Settings());
    }

    // ===== Setup =====

    private void Init(Vector3 groundCenter, Vector2 halfSize, int layerId, int order, Settings settings)
    {
        s = settings;
        baseZ = groundCenter.z;

        float width = Mathf.Max(halfSize.x * 2f, 0.1f);
        float height = Mathf.Max(halfSize.y * 2f, 0.1f);

        // Serpihan kayu
        for (int i = 0; i < s.chunkCount; i++)
        {
            var c = new Chunk();
            c.t = NewRenderer("Chunk", GetPixelSprite(), layerId, order + 1, out c.sr);
            c.t.localScale = Vector3.one * s.chunkSize;

            float dx = Random.Range(-0.4f, 0.4f) * width;
            float depth = Random.Range(-0.15f, 0.15f) * width;
            c.ground = new Vector2(groundCenter.x + dx, groundCenter.y + depth);
            c.z = Random.Range(0.1f, 0.9f) * height;

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float speed = Random.Range(0.4f, 1f) * s.launchSpeed;
            // Gerak di sumbu Y bidang tanah dibuat lebih kecil (perspektif top-down)
            c.vel = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * 0.5f);
            c.vz = Random.Range(0.5f, 1.1f) * s.launchUp;

            Color col = (s.chunkColors != null && s.chunkColors.Length > 0)
                ? s.chunkColors[Random.Range(0, s.chunkColors.Length)]
                : Color.white;
            c.color = col;
            c.sr.color = col;

            chunks.Add(c);
        }

        // Debu
        for (int i = 0; i < s.dustCount; i++)
        {
            var p = new Puff();
            p.t = NewRenderer("Dust", GetCircleSprite(), layerId, order + 2, out p.sr);
            p.start = new Vector3(
                groundCenter.x + Random.Range(-0.4f, 0.4f) * width,
                groundCenter.y + Random.Range(0.05f, 0.45f) * height,
                baseZ);
            p.t.position = p.start;
            p.t.localScale = Vector3.one * s.dustSize * 0.5f;
            p.sr.color = s.dustColor;
            puffs.Add(p);
        }
    }

    private Transform NewRenderer(string n, Sprite sprite, int layerId, int order, out SpriteRenderer sr)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = layerId;
        sr.sortingOrder = order;
        return go.transform;
    }

    private static Sprite GetPixelSprite()
    {
        if (pixelSprite != null) return pixelSprite;

        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        pixelSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return pixelSprite;
    }

    private static Sprite GetCircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        const int size = 16;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point; // sisi keras, cocok untuk pixel art
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                tex.SetPixel(x, y, (dx * dx + dy * dy) <= r * r ? Color.white : Color.clear);
            }
        }
        tex.Apply();
        circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return circleSprite;
    }

    // ===== Animasi =====

    private void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        bool alive = false;

        for (int i = 0; i < chunks.Count; i++)
        {
            Chunk c = chunks[i];
            if (c.done) continue;

            if (!c.landed)
            {
                c.vz -= s.gravity * dt;
                c.z += c.vz * dt;
                c.ground += c.vel * dt;

                if (c.z <= 0f)
                {
                    c.z = 0f;
                    c.landed = true;
                    c.landedAt = age;
                }
            }

            float a = 1f;
            if (c.landed)
            {
                float t = age - c.landedAt - s.stayTime;
                if (t > 0f) a = 1f - t / s.fadeTime;
                if (a <= 0f)
                {
                    c.sr.enabled = false;
                    c.done = true;
                    continue;
                }
            }

            alive = true;
            c.t.position = new Vector3(c.ground.x, c.ground.y + c.z, baseZ);
            Color col = c.color;
            col.a *= a;
            c.sr.color = col;
        }

        for (int i = 0; i < puffs.Count; i++)
        {
            Puff p = puffs[i];
            if (p.done) continue;

            p.age += dt;
            float t = p.age / s.dustLife;
            if (t >= 1f)
            {
                p.sr.enabled = false;
                p.done = true;
                continue;
            }

            alive = true;
            p.t.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.4f, t) * s.dustSize;
            p.t.position = p.start + Vector3.up * (t * 0.3f);
            Color col = s.dustColor;
            col.a *= 1f - t;
            p.sr.color = col;
        }

        if (!alive) Destroy(gameObject);
    }
}