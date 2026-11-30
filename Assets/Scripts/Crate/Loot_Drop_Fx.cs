using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Efek item keluar dari crate sebagai objek DUNIA (SpriteRenderer), jadi diam di tanah
/// dan ikut bergeser saat kamera bergerak (bukan menempel di layar).
/// Alur: muncul dari dalam crate -> terlontar -> mendarat -> bounce -> diam sebentar.
/// Setelah itu diserahkan ke Menu_UI.FlyToBackpack, yang meluncur ke ikon Backpack di layar.
///
/// Dibuat lewat Loot_Drop_Fx.Spawn(...) oleh Crate_Loot. Tidak perlu dipasang manual.
/// Objek ini berdiri sendiri, jadi tetap hidup walau crate sudah di-Destroy.
/// Menyimulasikan "tinggi" item (h) untuk top-down: posisi tanah + h ke atas layar.
/// </summary>
public class Loot_Drop_Fx : MonoBehaviour
{
    [Serializable]
    public class Settings
    {
        [Header("Ukuran & asal")]
        [Tooltip("Ukuran sisi terpanjang icon item di dunia (unit; 1 tile = 1 unit).")]
        [Min(0.05f)] public float itemSize = 0.45f;
        [Tooltip("Ketinggian awal item di dalam crate, sebagai pecahan tinggi crate. 0 = dasar peti, 0.5 = tengah peti.")]
        [Range(0f, 1f)] public float startHeightFraction = 0.5f;
        [Tooltip("Skala awal saat baru muncul dari dalam crate (1 = ukuran penuh).")]
        [Range(0f, 1f)] public float startScale = 0.2f;
        [Tooltip("Lama membesar dari skala awal ke penuh (detik).")]
        [Min(0.01f)] public float popInTime = 0.15f;

        [Header("Lontaran")]
        [Tooltip("Tinggi lengkung lontaran pertama (unit).")]
        [Min(0f)] public float popHeight = 0.7f;
        [Tooltip("Durasi lontaran pertama sampai menyentuh tanah (detik).")]
        [Min(0.1f)] public float popTime = 0.5f;
        [Tooltip("Jarak mendarat minimum dari crate (unit).")]
        [Min(0f)] public float scatterMin = 0.35f;
        [Tooltip("Jarak mendarat maksimum dari crate (unit).")]
        [Min(0f)] public float scatterMax = 0.9f;
        [Tooltip("Pengali sumbu Y untuk sebaran (top-down: < 1 supaya lebih pipih).")]
        [Range(0.2f, 1f)] public float scatterYFactor = 0.6f;

        [Header("Pantulan di tanah")]
        [Range(0, 4)] public int bounces = 2;
        [Tooltip("Tiap pantulan setinggi pantulan sebelumnya x nilai ini.")]
        [Range(0.1f, 0.8f)] public float bounceDamping = 0.45f;

        [Header("Diam di tanah")]
        [Tooltip("Lama item diam sebelum meluncur ke Backpack (detik).")]
        [Min(0f)] public float holdTime = 0.35f;

        [Header("Bayangan")]
        public bool showShadow = true;
        [Range(0f, 1f)] public float shadowAlpha = 0.35f;
        [Tooltip("Lebar bayangan relatif terhadap Item Size.")]
        [Range(0.3f, 2f)] public float shadowWidth = 0.9f;

        [Header("Sorting")]
        [Tooltip("Ditambahkan ke Order sprite crate supaya item tampil di depan serpihan crate.")]
        public int sortingOrderOffset = 3;
    }

    static Sprite squareSprite, shadowSprite;

    /// <summary>
    /// Munculkan satu ikon item dari crate.
    /// ground = titik dasar crate (dunia), crateHeight = tinggi sprite crate (unit).
    /// </summary>
    public static void Spawn(Sprite icon, Color color, Vector3 ground, float crateHeight,
                             int sortingLayerId, int sortingOrder, Settings settings, float delay = 0f)
    {
        if (settings == null) settings = new Settings();
        var go = new GameObject("Loot_Drop_Fx");
        go.transform.position = ground;
        var fx = go.AddComponent<Loot_Drop_Fx>();
        fx.StartCoroutine(fx.Run(icon, color, ground, crateHeight, sortingLayerId, sortingOrder, settings, delay));
    }

    Transform holder, shadow;
    SpriteRenderer shadowSr;
    float baseScale, shadowBase, zPos, shadowDrop;
    Settings cfg;

    IEnumerator Run(Sprite icon, Color color, Vector3 ground, float crateHeight,
                    int layerId, int order, Settings s, float delay)
    {
        cfg = s;
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);

        zPos = ground.z;
        Sprite sp = icon != null ? icon : GetSquare();

        // pemegang (posisi + skala) -> anak berisi sprite yang pivotnya dipusatkan
        holder = new GameObject("Item").transform;
        holder.SetParent(transform, false);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(holder, false);
        visual.transform.localPosition = -sp.bounds.center;
        var sr = visual.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = icon != null ? Color.white : color;
        sr.sortingLayerID = layerId;
        sr.sortingOrder = order + s.sortingOrderOffset;

        baseScale = s.itemSize / Mathf.Max(0.0001f, Mathf.Max(sp.bounds.size.x, sp.bounds.size.y));

        if (s.showShadow)
        {
            var sh = new GameObject("Shadow");
            sh.transform.SetParent(transform, false);
            shadow = sh.transform;
            shadowSr = sh.AddComponent<SpriteRenderer>();
            shadowSr.sprite = GetShadow();
            shadowSr.sortingLayerID = layerId;
            shadowSr.sortingOrder = order + s.sortingOrderOffset - 1;
            shadowBase = s.itemSize * s.shadowWidth;
            shadowDrop = s.itemSize * 0.4f;
        }

        // arah & jarak mendarat acak
        float ang = UnityEngine.Random.value * Mathf.PI * 2f;
        float dist = UnityEngine.Random.Range(s.scatterMin, Mathf.Max(s.scatterMin, s.scatterMax));
        Vector2 origin = new Vector2(ground.x, ground.y);
        Vector2 landing = origin + new Vector2(Mathf.Cos(ang) * dist, Mathf.Sin(ang) * dist * s.scatterYFactor);
        float startH = Mathf.Max(0f, crateHeight) * s.startHeightFraction;

        // 1) terlontar dari dalam crate
        for (float t = 0f; t < s.popTime; )
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / s.popTime);
            float e = 1f - (1f - u) * (1f - u);
            Vector2 g = Vector2.Lerp(origin, landing, e);
            float h = Mathf.Lerp(startH, 0f, u) + s.popHeight * 4f * u * (1f - u);
            float sc = Mathf.Lerp(s.startScale, 1f, Mathf.Clamp01(t / s.popInTime));
            Apply(g, h, sc);
            yield return null;
        }
        Apply(landing, 0f, 1f);

        // 2) pantulan di tanah (makin kecil)
        float bh = s.popHeight, bt = s.popTime;
        for (int i = 0; i < s.bounces; i++)
        {
            bh *= s.bounceDamping;
            bt *= Mathf.Sqrt(s.bounceDamping);
            for (float t = 0f; t < bt; )
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / bt);
                Apply(landing, bh * 4f * u * (1f - u), 1f);
                yield return null;
            }
            Apply(landing, 0f, 1f);
        }

        // 3) diam sebentar di tanah
        if (s.holdTime > 0f) yield return new WaitForSecondsRealtime(s.holdTime);

        // 4) serahkan ke UI: meluncur ke ikon Backpack
        Vector3 handoff = holder.position;
        if (Menu_UI.Instance != null)
            Menu_UI.Instance.FlyToBackpack(icon, color, handoff, s.itemSize);

        Destroy(gameObject);
    }

    // g = titik tanah, h = tinggi di atas tanah (unit), sc = skala animasi
    void Apply(Vector2 g, float h, float sc)
    {
        holder.position = new Vector3(g.x, g.y + h, zPos);
        holder.localScale = Vector3.one * (baseScale * sc);

        if (shadow == null) return;
        float k = 1f / (1f + h * 1.5f);   // makin tinggi, bayangan makin kecil dan pudar
        shadow.position = new Vector3(g.x, g.y - shadowDrop, zPos);
        shadow.localScale = new Vector3(shadowBase * k * sc, shadowBase * k * sc, 1f);
        shadowSr.color = new Color(0f, 0f, 0f, cfg.shadowAlpha * k * sc);
    }

    // ---------- sprite buatan kode (tanpa asset) ----------
    static Sprite GetSquare()
    {
        if (squareSprite != null) return squareSprite;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = Color.white;
        tex.SetPixels(px); tex.Apply();
        squareSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f), 4f);
        return squareSprite;
    }

    // Elips lembut, lebar 1 unit, tinggi 0.5 unit
    static Sprite GetShadow()
    {
        if (shadowSprite != null) return shadowSprite;
        const int W = 32, H = 16;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float nx = (x + .5f - W / 2f) / (W / 2f);
                float ny = (y + .5f - H / 2f) / (H / 2f);
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                px[y * W + x] = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 2.5f));
            }
        tex.SetPixels(px); tex.Apply();
        shadowSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(.5f, .5f), W);
        return shadowSprite;
    }
}