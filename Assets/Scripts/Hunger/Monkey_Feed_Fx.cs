using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Efek ikon item melayang dari Player ke Monkey saat monyet diberi makan/minum.
/// Objek DUNIA (SpriteRenderer), jadi ikut bergeser dengan kamera dan tampil di antara
/// karakter. Dibuat lewat Monkey_Feed_Fx.Spawn(...) oleh Player_Inventory.FeedMonkeyAt.
/// Tidak perlu dipasang manual. Berdiri sendiri, waktu memakai unscaledDeltaTime.
///
/// Alur: muncul di tengah sprite Player -> naik sedikit -> melayang melengkung ke Monkey
/// (target diikuti tiap frame karena monyet bergerak) -> tiba: memicu onArrive (efek ke
/// hunger/thirst/health monyet) -> pop kecil lalu memudar.
/// </summary>
public class Monkey_Feed_Fx : MonoBehaviour
{
    [Serializable]
    public class Settings
    {
        [Header("Ukuran")]
        [Tooltip("Ukuran sisi terpanjang icon item di dunia (unit; 1 tile = 1 unit).")]
        [Min(0.05f)] public float itemSize = 0.45f;
        [Tooltip("Skala awal saat baru muncul dari Player (1 = ukuran penuh).")]
        [Range(0f, 1f)] public float startScale = 0.2f;

        [Header("Muncul di Player")]
        [Tooltip("Seberapa tinggi ikon naik dari tengah sprite Player sebelum melayang (unit).")]
        [Min(0f)] public float popHeight = 0.5f;
        [Min(0.01f)] public float popTime = 0.25f;

        [Header("Melayang ke Monkey")]
        [Min(0.1f)] public float flyTime = 0.6f;
        [Tooltip("Tinggi lengkungan lintasan (unit).")]
        [Min(0f)] public float arcHeight = 0.6f;
        [Tooltip("Skala ikon saat tiba di Monkey.")]
        [Range(0.2f, 1f)] public float endScale = 0.6f;

        [Header("Tiba")]
        [Min(0.01f)] public float arriveTime = 0.18f;
        [Tooltip("Seberapa besar ikon membesar sesaat saat tiba, sebelum memudar.")]
        [Range(1f, 2f)] public float arrivePunch = 1.35f;

        [Header("Sorting")]
        [Tooltip("Ditambahkan ke Order sprite Player/Monkey (yang lebih besar) supaya ikon tampil di depan keduanya.")]
        public int sortingOrderOffset = 10;

        /// <summary>Total durasi efek sampai hilang (detik).</summary>
        public float TotalTime { get { return popTime + flyTime + arriveTime; } }
    }

    static Sprite squareSprite;

    /// <summary>
    /// Munculkan ikon dari 'from' (Player) ke 'to' (Monkey). onArrive dipanggil saat ikon tiba
    /// (kalau from/to kosong, dipanggil langsung supaya efeknya tidak hilang).
    /// </summary>
    public static void Spawn(Sprite icon, Color color, Transform from, Transform to,
                             Settings settings, Action onArrive)
    {
        if (from == null || to == null)
        {
            if (onArrive != null) onArrive();
            return;
        }
        if (settings == null) settings = new Settings();

        var go = new GameObject("Monkey_Feed_Fx");
        go.transform.position = from.position;
        var fx = go.AddComponent<Monkey_Feed_Fx>();
        fx.StartCoroutine(fx.Run(icon, color, from, to, settings, onArrive));
    }

    IEnumerator Run(Sprite icon, Color color, Transform from, Transform to, Settings s, Action onArrive)
    {
        SpriteRenderer fromSr = from.GetComponentInChildren<SpriteRenderer>();
        SpriteRenderer toSr = to.GetComponentInChildren<SpriteRenderer>();

        Sprite sp = icon != null ? icon : GetSquare();

        // pemegang (posisi + skala) -> anak berisi sprite yang pivotnya dipusatkan
        Transform holder = new GameObject("Item").transform;
        holder.SetParent(transform, false);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(holder, false);
        visual.transform.localPosition = -sp.bounds.center;
        var sr = visual.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = icon != null ? Color.white : color;
        sr.sortingLayerID = fromSr != null ? fromSr.sortingLayerID : 0;

        float baseScale = s.itemSize / Mathf.Max(0.0001f, Mathf.Max(sp.bounds.size.x, sp.bounds.size.y));

        holder.position = Center(from, fromSr, from.position);
        Vector3 popEnd = holder.position;
        Vector3 lastTo = Center(to, toSr, to.position);

        // 1) muncul dari Player, naik sedikit
        for (float t = 0f; t < s.popTime; )
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / s.popTime);
            float e = 1f - (1f - u) * (1f - u);
            Vector3 p = Center(from, fromSr, holder.position) + Vector3.up * (s.popHeight * e);
            holder.position = p;
            popEnd = p;
            holder.localScale = Vector3.one * (baseScale * Mathf.Lerp(s.startScale, 1f, e));
            Sort(sr, fromSr, toSr, s.sortingOrderOffset);
            yield return null;
        }

        // 2) melayang melengkung ke Monkey (target diikuti tiap frame)
        for (float t = 0f; t < s.flyTime; )
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / s.flyTime);
            float e = u * u * (3f - 2f * u);
            lastTo = Center(to, toSr, lastTo);
            holder.position = Vector3.Lerp(popEnd, lastTo, e) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * s.arcHeight);
            holder.localScale = Vector3.one * (baseScale * Mathf.Lerp(1f, s.endScale, e));
            Sort(sr, fromSr, toSr, s.sortingOrderOffset);
            yield return null;
        }

        // 3) tiba: terapkan efek, lalu pop kecil dan memudar
        if (onArrive != null) onArrive();
        for (float t = 0f; t < s.arriveTime; )
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / s.arriveTime);
            lastTo = Center(to, toSr, lastTo);
            holder.position = lastTo;
            float punch = 1f + (s.arrivePunch - 1f) * Mathf.Sin(u * Mathf.PI);
            holder.localScale = Vector3.one * (baseScale * s.endScale * punch);
            Color c = sr.color; c.a = 1f - u; sr.color = c;
            Sort(sr, fromSr, toSr, s.sortingOrderOffset);
            yield return null;
        }

        Destroy(gameObject);
    }

    // Tengah sprite karakter (bukan pivot kaki), cadangan: posisi transform / posisi terakhir
    static Vector3 Center(Transform t, SpriteRenderer r, Vector3 fallback)
    {
        if (t == null) return fallback;
        if (r != null) return r.bounds.center;
        return t.position;
    }

    // Selalu di depan Player dan Monkey (Order mereka berubah terus karena Y_Sort)
    static void Sort(SpriteRenderer self, SpriteRenderer a, SpriteRenderer b, int offset)
    {
        int order = 0;
        if (a != null) order = a.sortingOrder;
        if (b != null) order = Mathf.Max(order, b.sortingOrder);
        self.sortingOrder = order + offset;
    }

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
}