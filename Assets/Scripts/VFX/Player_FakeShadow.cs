using UnityEngine;

/// <summary>
/// Bayangan palsu berbentuk lingkaran/elips di bawah player.
/// Tempelkan di GameObject player. Script membuat sendiri child "FakeShadow"
/// (sprite lingkaran dibuat lewat kode, tidak perlu file gambar).
/// Semua pengaturan bisa diubah di Inspector, dan hasilnya terlihat langsung tanpa Play.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class Player_FakeShadow : MonoBehaviour
{
    private const string ShadowName = "FakeShadow";

    [Header("Bentuk")]
    [Tooltip("Lebar bayangan (unit world).")]
    [Min(0.01f)] public float width = 0.8f;
    [Tooltip("Tinggi bayangan (unit world). Lebih kecil dari lebar = elips pipih.")]
    [Min(0.01f)] public float height = 0.35f;
    [Tooltip("Geser posisi bayangan dari pivot player (X, Y). Pivot kaki = bawah tengah.")]
    public Vector2 offset = new Vector2(0f, 0.05f);

    [Header("Tampilan")]
    [Tooltip("Warna dan transparansi bayangan (atur Alpha untuk gelap/terang).")]
    public Color color = new Color(0f, 0f, 0f, 0.4f);
    [Tooltip("0 = tepi tegas, 1 = tepi sangat lembut (gradasi sampai ke tengah).")]
    [Range(0f, 1f)] public float softness = 0.5f;
    [Tooltip("Resolusi texture lingkaran (px). Makin besar makin halus.")]
    [Range(16, 256)] public int textureSize = 64;
    public bool visible = true;

    [Header("Sorting")]
    [Tooltip("SpriteRenderer player sebagai acuan urutan gambar. Kosong = dicari otomatis di player.")]
    public SpriteRenderer playerRenderer;
    [Tooltip("Bayangan memakai Sorting Layer yang sama dengan player.")]
    public bool matchPlayerSortingLayer = true;
    [Tooltip("Selisih Order in Layer terhadap player. -1 = tepat di belakang player.")]
    public int sortingOrderOffset = -1;
    [Tooltip("Dipakai kalau Player Renderer tidak ditemukan.")]
    public string fallbackSortingLayer = "Default";
    public int fallbackSortingOrder = -1;

    [Header("Skala")]
    [Tooltip("Ukuran bayangan tidak ikut membesar/mengecil mengikuti scale player.")]
    public bool ignoreParentScale = true;

    private GameObject shadowObj;
    private SpriteRenderer shadowRenderer;
    private Texture2D texture;
    private Sprite sprite;

    // Parameter terakhir yang dipakai membuat texture (rebuild hanya kalau berubah)
    private int builtSize = -1;
    private float builtSoftness = -1f;

    private void OnEnable()
    {
        RemoveLeftovers();
        Build();
        Apply();
    }

    private void OnDisable()
    {
        Cleanup();
    }

    private void LateUpdate()
    {
        if (shadowObj == null) Build();
        Apply();
    }

    private void Build()
    {
        if (shadowObj != null) return;

        if (playerRenderer == null) playerRenderer = GetComponentInChildren<SpriteRenderer>();

        shadowObj = new GameObject(ShadowName);
        shadowObj.hideFlags = HideFlags.DontSave; // tidak ikut tersimpan di scene/build
        shadowObj.transform.SetParent(transform, false);

        shadowRenderer = shadowObj.AddComponent<SpriteRenderer>();
        RebuildSprite();
    }

    /// <summary>Buat texture lingkaran dengan tepi lembut sesuai pengaturan.</summary>
    private void RebuildSprite()
    {
        DestroyObj(sprite);
        DestroyObj(texture);

        int n = Mathf.Clamp(textureSize, 16, 256);

        texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            name = "FakeShadowTexture",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        };

        Color32[] px = new Color32[n * n];
        float center = (n - 1) * 0.5f;
        float radius = n * 0.5f;
        float inner = 1f - softness; // radius (0..1) tempat gradasi mulai

        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x - center) / radius;
                float dy = (y - center) / radius;
                float d = Mathf.Sqrt(dx * dx + dy * dy);

                float a;
                if (softness <= 0.001f)
                {
                    // Tepi tegas dengan anti-alias 1 pixel
                    a = Mathf.Clamp01((1f - d) * radius);
                }
                else
                {
                    float t = Mathf.Clamp01((d - inner) / Mathf.Max(0.0001f, 1f - inner));
                    a = 1f - t * t * (3f - 2f * t); // smoothstep terbalik
                }

                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        texture.SetPixels32(px);
        texture.Apply(false, true);

        // Pixels Per Unit = ukuran texture, jadi sprite berukuran tepat 1 x 1 unit (mudah diskalakan)
        sprite = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        sprite.name = "FakeShadowSprite";
        sprite.hideFlags = HideFlags.DontSave;

        shadowRenderer.sprite = sprite;

        builtSize = n;
        builtSoftness = softness;
    }

    private void Apply()
    {
        if (shadowObj == null || shadowRenderer == null) return;

        // Rebuild texture hanya kalau resolusi / kelembutan berubah
        if (builtSize != Mathf.Clamp(textureSize, 16, 256) || !Mathf.Approximately(builtSoftness, softness))
        {
            RebuildSprite();
        }

        shadowRenderer.enabled = visible;
        shadowRenderer.color = color;

        // Posisi & ukuran (dikompensasi scale parent supaya ukuran tetap sesuai angka di Inspector)
        Vector3 ls = transform.lossyScale;
        float sx = ignoreParentScale ? Mathf.Max(0.0001f, Mathf.Abs(ls.x)) : 1f;
        float sy = ignoreParentScale ? Mathf.Max(0.0001f, Mathf.Abs(ls.y)) : 1f;

        Transform t = shadowObj.transform;
        t.localPosition = new Vector3(offset.x / sx, offset.y / sy, 0f);
        t.localScale = new Vector3(width / sx, height / sy, 1f);
        t.rotation = Quaternion.identity; // bayangan selalu datar walau player berputar

        // Sorting
        if (playerRenderer != null && playerRenderer != shadowRenderer)
        {
            if (matchPlayerSortingLayer) shadowRenderer.sortingLayerID = playerRenderer.sortingLayerID;
            shadowRenderer.sortingOrder = playerRenderer.sortingOrder + sortingOrderOffset;
        }
        else
        {
            shadowRenderer.sortingLayerName = fallbackSortingLayer;
            shadowRenderer.sortingOrder = fallbackSortingOrder;
        }
    }

    // ===== Kontrol dari script lain =====

    public void SetVisible(bool value)
    {
        visible = value;
        Apply();
    }

    public void SetAlpha(float alpha)
    {
        color.a = Mathf.Clamp01(alpha);
        Apply();
    }

    public void SetSize(float newWidth, float newHeight)
    {
        width = Mathf.Max(0.01f, newWidth);
        height = Mathf.Max(0.01f, newHeight);
        Apply();
    }

    // ===== Bersih-bersih =====

    /// <summary>Hapus child bayangan sisa (misalnya setelah recompile).</summary>
    private void RemoveLeftovers()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c != null && c.name == ShadowName) DestroyObj(c.gameObject);
        }
    }

    private void Cleanup()
    {
        DestroyObj(shadowObj);
        DestroyObj(sprite);
        DestroyObj(texture);

        shadowObj = null;
        shadowRenderer = null;
        sprite = null;
        texture = null;
        builtSize = -1;
    }

    private static void DestroyObj(Object o)
    {
        if (o == null) return;

        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    private void OnValidate()
    {
        if (width < 0.01f) width = 0.01f;
        if (height < 0.01f) height = 0.01f;
        textureSize = Mathf.Clamp(textureSize, 16, 256);

#if UNITY_EDITOR
        // Supaya perubahan di Inspector langsung terlihat saat tidak Play
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
    }
}