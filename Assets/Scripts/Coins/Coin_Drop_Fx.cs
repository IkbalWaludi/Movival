using System.Collections;
using UnityEngine;

/// <summary>
/// Coin yang jatuh dari crate (objek dunia). Tidak dipasang manual: dibuat kode oleh Crate_Loot
/// lewat Coin_Drop_Fx.Spawn(...) dan menghapus dirinya sendiri.
/// Alur: muncul kecil dari crate -> terlontar -> mendarat -> bounce -> diam -> terbang LANGSUNG ke
/// ikon coin di HUD (Menu_UI.FlyToCoin). Angka coin di HUD naik saat ikon tiba.
/// Semua ukuran bisa diatur lewat Settings (terutama Item Size).
/// Waktu memakai unscaledDeltaTime (tetap jalan saat panel upgrade membuka pause).
/// </summary>
public class Coin_Drop_Fx : MonoBehaviour
{
    [System.Serializable]
    public class Settings
    {
        [Header("Ukuran")]
        [Tooltip("Ukuran coin yang jatuh di dunia (unit, sisi terpanjang sprite). Makin besar = coin makin besar.")]
        [Min(0.05f)] public float itemSize = 0.4f;
        [Tooltip("Skala awal saat baru muncul dari crate (x ukuran penuh).")]
        [Range(0.05f, 1f)] public float startScale = 0.3f;

        [Header("Muncul dari crate")]
        [Tooltip("Tinggi awal coin dari dasar crate, sebagai pecahan tinggi crate (0 = dasar, 1 = puncak).")]
        [Range(0f, 1f)] public float startHeightFraction = 0.5f;
        [Tooltip("Lama coin membesar di dalam crate sebelum terlontar (detik).")]
        [Min(0f)] public float popInTime = 0.12f;

        [Header("Lontaran")]
        [Tooltip("Tinggi lengkung lontaran (unit).")]
        [Min(0f)] public float popHeight = 0.9f;
        [Tooltip("Lama terlontar sampai mendarat (detik).")]
        [Min(0.05f)] public float popTime = 0.45f;
        [Tooltip("Jarak sebaran minimum dari crate (unit).")]
        [Min(0f)] public float scatterMin = 0.4f;
        [Tooltip("Jarak sebaran maksimum dari crate (unit).")]
        [Min(0f)] public float scatterMax = 1.0f;
        [Tooltip("Pengali sebaran vertikal (1 = sama dengan horizontal, kecil = lebih pipih).")]
        [Range(0f, 1f)] public float scatterYFactor = 0.6f;

        [Header("Pantulan")]
        [Range(0, 5)] public int bounces = 2;
        [Range(0f, 0.9f)] public float bounceDamping = 0.5f;

        [Header("Diam sebelum terbang ke ikon coin")]
        [Min(0f)] public float holdTime = 0.35f;

        [Header("Bayangan")]
        public bool showShadow = true;
        [Range(0f, 1f)] public float shadowAlpha = 0.35f;
        [Tooltip("Lebar bayangan sebagai kelipatan Item Size.")]
        [Min(0f)] public float shadowWidth = 0.9f;

        [Header("Sorting")]
        [Tooltip("Order coin = Order crate + nilai ini. Bayangan satu Order di bawah coin.")]
        public int sortingOrderOffset = 3;
    }

    static Sprite disc;

    Transform coinTr, shadowTr;
    SpriteRenderer coinSr, shadowSr;
    float baseScale = 1f;
    float restLift;
    Settings s;

    /// <summary>Lingkaran putih kecil (1 x 1 unit), dipakai kalau Coin Icon kosong dan sebagai bayangan.</summary>
    public static Sprite Disc()
    {
        if (disc != null) return disc;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        float c = (n - 1) * 0.5f, r = n * 0.5f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                if (d > r - 0.5f) tex.SetPixel(x, y, new Color(0f, 0f, 0f, 0f));
                else if (d > r - 3f) tex.SetPixel(x, y, new Color(0.55f, 0.55f, 0.55f, 1f));
                else tex.SetPixel(x, y, Color.white);
            }
        }
        tex.Apply();
        disc = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return disc;
    }

    /// <summary>
    /// Munculkan satu coin. amount = jumlah coin yang dibawa ikon ini (angka HUD naik sebesar ini saat tiba).
    /// ground = titik dasar crate, crateHeight = tinggi sprite crate, layerId/order = sorting crate.
    /// </summary>
    public static void Spawn(Sprite icon, Color color, int amount, Vector3 ground, float crateHeight,
                             int layerId, int order, Settings settings, float delay)
    {
        var go = new GameObject("Coin_Drop_Fx");
        go.transform.position = ground;
        var fx = go.AddComponent<Coin_Drop_Fx>();
        fx.StartCoroutine(fx.Run(icon, color, amount, ground, crateHeight, layerId, order,
                                 settings != null ? settings : new Settings(), delay));
    }

    IEnumerator Run(Sprite icon, Color color, int amount, Vector3 ground, float crateHeight,
                    int layerId, int order, Settings settings, float delay)
    {
        s = settings;
        Sprite spr = icon != null ? icon : Disc();
        Color tint = icon != null ? Color.white : color;

        // koin
        var coinGo = new GameObject("Coin");
        coinTr = coinGo.transform;
        coinTr.SetParent(transform, false);
        coinSr = coinGo.AddComponent<SpriteRenderer>();
        coinSr.sprite = spr;
        coinSr.color = tint;
        coinSr.sortingLayerID = layerId;
        coinSr.sortingOrder = order + s.sortingOrderOffset;

        Vector2 sz = spr.bounds.size;
        float big = Mathf.Max(sz.x, sz.y);
        baseScale = big > 0.0001f ? s.itemSize / big : 1f;
        restLift = s.itemSize * 0.5f;

        // bayangan
        if (s.showShadow)
        {
            var shGo = new GameObject("Shadow");
            shadowTr = shGo.transform;
            shadowTr.SetParent(transform, false);
            shadowSr = shGo.AddComponent<SpriteRenderer>();
            shadowSr.sprite = Disc();
            shadowSr.color = new Color(0f, 0f, 0f, s.shadowAlpha);
            shadowSr.sortingLayerID = layerId;
            shadowSr.sortingOrder = order + s.sortingOrderOffset - 1;
        }

        // titik mendarat (acak). Memakai System.Random supaya tidak mengganggu seed run (UnityEngine.Random).
        var rnd = new System.Random();
        double ang = rnd.NextDouble() * Mathf.PI * 2.0;
        float dist = Mathf.Lerp(s.scatterMin, Mathf.Max(s.scatterMin, s.scatterMax), (float)rnd.NextDouble());
        Vector3 land = ground + new Vector3(Mathf.Cos((float)ang) * dist,
                                            Mathf.Sin((float)ang) * dist * s.scatterYFactor, 0f);
        float h0 = crateHeight * s.startHeightFraction;

        // jeda antar coin / item
        SetVisible(false);
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        SetVisible(true);

        // 1) membesar di crate
        for (float e = 0f; e < s.popInTime; e += Time.unscaledDeltaTime)
        {
            Apply(ground, h0, Mathf.Lerp(s.startScale, 1f, e / s.popInTime));
            yield return null;
        }

        // 2) terlontar
        for (float e = 0f; e < s.popTime; e += Time.unscaledDeltaTime)
        {
            float t = e / s.popTime;
            Vector3 g = Vector3.Lerp(ground, land, t);
            float h = Mathf.Lerp(h0, 0f, t) + Mathf.Sin(t * Mathf.PI) * s.popHeight;
            Apply(g, h, 1f);
            yield return null;
        }
        Apply(land, 0f, 1f);

        // 3) pantulan
        float bh = s.popHeight, bt = s.popTime;
        for (int i = 0; i < s.bounces; i++)
        {
            bh *= s.bounceDamping;
            bt = Mathf.Max(0.1f, bt * 0.6f);
            for (float e = 0f; e < bt; e += Time.unscaledDeltaTime)
            {
                Apply(land, Mathf.Sin(e / bt * Mathf.PI) * bh * 0.5f, 1f);
                yield return null;
            }
        }
        Apply(land, 0f, 1f);

        // 4) diam sebentar
        if (s.holdTime > 0f) yield return new WaitForSecondsRealtime(s.holdTime);

        // 5) terbang langsung ke ikon coin di HUD
        if (Menu_UI.Instance != null)
            Menu_UI.Instance.FlyToCoin(spr, tint, coinTr.position, s.itemSize, amount);

        Destroy(gameObject);
    }

    void SetVisible(bool on)
    {
        if (coinSr != null) coinSr.enabled = on;
        if (shadowSr != null) shadowSr.enabled = on;
    }

    // g = titik di tanah, h = tinggi visual di atas tanah, scale = pengali ukuran
    void Apply(Vector3 g, float h, float scale)
    {
        coinTr.position = g + Vector3.up * (h + restLift * scale);
        coinTr.localScale = Vector3.one * (baseScale * scale);

        if (shadowTr != null)
        {
            float k = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(h / Mathf.Max(0.01f, s.popHeight + 0.01f)));
            float w = s.itemSize * s.shadowWidth * k * scale;
            shadowTr.position = g;
            shadowTr.localScale = new Vector3(w, w * 0.4f, 1f);
        }
    }
}