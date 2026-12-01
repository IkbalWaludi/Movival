using UnityEngine;

/// <summary>
/// Trail (jejak) yang menempel pada sprite yang sedang terangkat oleh Jump_Visual, hanya muncul saat melompat.
/// - Player : trail di KAKI (pivot sprite, yang ikut naik saat melompat).
/// - Monyet : trail di TUBUH (tengah sprite).
/// Anchor = Auto memilih otomatis: ada Monkey_Combat di objek ini -> BodyCenter, selain itu -> Feet.
///
/// Ditambahkan otomatis oleh Player_Combat / Monkey_Combat. Untuk objek yang sudah ada di scene,
/// komponen ini juga dibuat saat Play; supaya pengaturannya bisa diedit di Inspector, tambahkan manual
/// lewat Add Component > Jump_Trail.
/// Trail dibuat dari satu child "Jump Trail (auto)" berisi TrailRenderer, tanpa prefab atau asset.
/// Trail muncul selama Jump_Visual.Height > Min Height, jadi otomatis hanya saat di udara.
/// </summary>
[DefaultExecutionOrder(310)] // setelah Jump_Visual (300)
[DisallowMultipleComponent]
[RequireComponent(typeof(Jump_Visual))]
public class Jump_Trail : MonoBehaviour
{
    public enum Anchor { Auto, Feet, BodyCenter }

    [Header("Umum")]
    [Tooltip("Matikan untuk menghilangkan trail.")]
    public bool trailEnabled = true;
    [Tooltip("Auto: monyet (ada Monkey_Combat) = BodyCenter, selain itu = Feet.")]
    public Anchor anchor = Anchor.Auto;
    [Tooltip("Trail aktif selama tinggi lompatan di atas nilai ini.")]
    [Min(0f)] public float minHeight = 0.02f;

    [Header("Offset")]
    [Tooltip("Geser titik trail (unit dunia) saat Anchor = Feet. X = kanan, Y = atas.")]
    public Vector2 feetOffset = Vector2.zero;
    [Tooltip("Geser titik trail (unit dunia) saat Anchor = BodyCenter. X = kanan, Y = atas.")]
    public Vector2 bodyOffset = Vector2.zero;
    [Tooltip("Kalau sprite sedang dibalik (flip, mis. menghadap kiri), nilai X offset ikut dibalik.")]
    public bool mirrorOffsetWhenFlipped = true;

    [Header("Tampilan")]
    [Tooltip("Berapa lama jejak bertahan sebelum hilang (detik).")]
    [Min(0.01f)] public float time = 0.25f;
    [Tooltip("Lebar jejak di ujung baru (unit dunia).")]
    [Min(0.001f)] public float startWidth = 0.2f;
    [Tooltip("Lebar jejak di ujung lama (0 = meruncing).")]
    [Min(0f)] public float endWidth = 0f;
    public Color startColor = new Color(1f, 1f, 1f, 0.7f);
    public Color endColor = new Color(1f, 1f, 1f, 0f);
    [Tooltip("Jarak minimal antar titik jejak. Makin kecil makin halus.")]
    [Min(0.001f)] public float minVertexDistance = 0.02f;
    [Tooltip("Order relatif terhadap sprite karakter. Negatif = di belakang karakter.")]
    public int sortingOffset = -1;
    [Tooltip("Opsional. Kosong = Sprites/Default (tanpa cahaya).")]
    public Material material;

    Jump_Visual jump;
    Anchor resolved;
    GameObject trailGo;
    TrailRenderer tr;
    bool emitting;

    void Awake()
    {
        // Pengaman: kalau ada lebih dari satu Jump_Trail di objek ini, hanya yang pertama dipakai
        // (kalau tidak, tiap komponen membuat TrailRenderer sendiri sehingga trail terlihat dobel).
        Jump_Trail[] all = GetComponents<Jump_Trail>();
        if (all.Length > 1 && all[0] != this)
        {
            Debug.LogWarning("[Jump_Trail] Ada lebih dari satu Jump_Trail di objek ini. Hapus yang berlebih; " +
                             "komponen ini diabaikan.", this);
            enabled = false;
            return;
        }

        jump = GetComponent<Jump_Visual>();
        resolved = ResolveAnchor();

        trailGo = new GameObject("Jump Trail (auto)");
        trailGo.transform.SetParent(transform, false);
        tr = trailGo.AddComponent<TrailRenderer>();
        tr.emitting = false;
        tr.autodestruct = false;
        tr.numCapVertices = 2;
        tr.alignment = LineAlignment.View;
        tr.textureMode = LineTextureMode.Stretch;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.sharedMaterial = material != null ? material : DefaultMaterial();
        ApplyStyle();
    }

    static Material DefaultMaterial()
    {
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        return sh != null ? new Material(sh) : null;
    }

    void ApplyStyle()
    {
        if (tr == null) return;

        tr.time = time;
        tr.startWidth = startWidth;
        tr.endWidth = endWidth;
        tr.minVertexDistance = minVertexDistance;

        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(startColor, 0f),
                new GradientColorKey(endColor, 1f)
            },
            new[]
            {
                new GradientAlphaKey(startColor.a, 0f),
                new GradientAlphaKey(endColor.a, 1f)
            });
        tr.colorGradient = g;
    }

    void OnValidate()
    {
        // Perubahan di Inspector saat Play langsung terlihat
        if (Application.isPlaying) ApplyStyle();
    }

    Anchor ResolveAnchor()
    {
        if (anchor != Anchor.Auto) return anchor;
        return GetComponent<Monkey_Combat>() != null ? Anchor.BodyCenter : Anchor.Feet;
    }

    Vector2 CurrentOffset(SpriteRenderer r)
    {
        Vector2 o = resolved == Anchor.BodyCenter ? bodyOffset : feetOffset;
        if (mirrorOffsetWhenFlipped && r != null && r.flipX) o.x = -o.x;
        return o;
    }

    Vector3 AnchorWorld()
    {
        Vector3 p;
        Transform v = jump.VisualTransform;

        if (resolved == Anchor.BodyCenter)
        {
            SpriteRenderer r = jump.VisualRenderer;
            p = (r != null && r.sprite != null)
                ? r.bounds.center
                : transform.position + Vector3.up * jump.Height;
        }
        else
        {
            p = v != null ? v.position : transform.position + Vector3.up * jump.Height;
        }

        p += (Vector3)CurrentOffset(jump.VisualRenderer);
        p.z = transform.position.z;
        return p;
    }

    void LateUpdate()
    {
        if (tr == null || jump == null) return;

        trailGo.transform.position = AnchorWorld();

        // Sorting mengikuti sprite karakter (Y_Sort mengubahnya tiap frame)
        SpriteRenderer r = jump.VisualRenderer;
        if (r != null)
        {
            tr.sortingLayerID = r.sortingLayerID;
            tr.sortingOrder = r.sortingOrder + sortingOffset;
        }

        bool want = trailEnabled && jump.Height > minHeight;
        if (want && !emitting)
        {
            tr.Clear();            // jangan tarik garis dari posisi lama
            tr.emitting = true;
            emitting = true;
        }
        else if (!want && emitting)
        {
            tr.emitting = false;   // jejak yang ada memudar sendiri
            emitting = false;
        }
    }

    // Titik trail ditampilkan (lingkaran kuning) saat objek dipilih, supaya offset mudah diatur
    void OnDrawGizmosSelected()
    {
        Vector3 p;
        if (Application.isPlaying && jump != null)
        {
            p = AnchorWorld();
        }
        else
        {
            Anchor a = ResolveAnchor();
            Vector2 o = a == Anchor.BodyCenter ? bodyOffset : feetOffset;
            p = transform.position + (Vector3)o;
        }

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(p, Mathf.Max(0.05f, startWidth * 0.5f));
    }

    void OnDisable()
    {
        emitting = false;
        if (tr != null)
        {
            tr.emitting = false;
            tr.Clear();
        }
    }
}