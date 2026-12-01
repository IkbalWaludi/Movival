using UnityEngine;

/// <summary>
/// Mengangkat sprite secara VISUAL (tinggi "h" di atas tanah) tanpa menggeser posisi tanah karakter.
/// Posisi root (collider, Y_Sort, Map_Bounds_Clamp) tetap di tanah; hanya sprite yang naik.
/// Tidak ada pengaturan Inspector: ditambahkan otomatis oleh Player_Combat / Monkey_Combat.
///
/// - Sprite di CHILD  : child itu yang diangkat.
/// - Sprite di ROOT   : dibuatkan child cermin ("Visual (auto)") yang menyalin sprite, warna, flip, dan sorting
///                      dari SpriteRenderer asli; renderer asli tetap aktif tapi tidak digambar.
/// Bayangan (child bernama mengandung "Shadow") tetap di tanah dan hanya mengecil / memudar saat tinggi.
///
/// VisualTransform / VisualRenderer dipakai Jump_Trail untuk menempelkan trail ke sprite yang terangkat.
/// </summary>
[DefaultExecutionOrder(300)] // setelah Y_Sort dan script lain
[DisallowMultipleComponent]
public class Jump_Visual : MonoBehaviour
{
    const float ShadowShrink = 0.2f;
    const float ShadowMinScale = 0.5f;

    /// <summary>Tinggi saat ini (unit dunia). 0 = di tanah.</summary>
    public float Height { get; private set; }

    /// <summary>Transform sprite yang diangkat (child cermin atau child sprite). Null kalau tidak ada sprite.</summary>
    public Transform VisualTransform => visual;

    /// <summary>Renderer yang benar-benar tampil (cermin, atau sprite child). Sorting-nya sudah mengikuti karakter.</summary>
    public SpriteRenderer VisualRenderer => dst != null ? dst : childSr;

    Transform visual;
    SpriteRenderer src, dst;       // mode cermin (sprite asli di root)
    SpriteRenderer childSr;        // mode child (sprite asli di child)
    Vector3 baseLocal, baseScale = Vector3.one;

    Transform shadow;
    SpriteRenderer shadowSr;
    Vector3 shadowBaseScale = Vector3.one;
    Color shadowBaseColor = Color.white;

    float sqAmount, sqTime, sqLeft;

    void Awake()
    {
        // 1) sprite di ROOT (Player_Movement / Monkey_Movement mewajibkan ini) -> child cermin.
        //    Diutamakan dulu supaya child lain (health bar, bayangan) tidak salah terpilih.
        src = GetComponent<SpriteRenderer>();
        if (src != null)
        {
            var go = new GameObject("Visual (auto)");
            go.transform.SetParent(transform, false);
            dst = go.AddComponent<SpriteRenderer>();
            visual = go.transform;
            SyncMirror();
        }
        else
        {
            // 2) sprite di child (bukan bayangan)
            foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr.transform != transform && !sr.name.ToLower().Contains("shadow"))
                {
                    visual = sr.transform;
                    childSr = sr;
                    break;
                }
            }
        }

        if (visual == null)
        {
            Debug.LogWarning("[Jump_Visual] Tidak ada SpriteRenderer di objek ini, lompatan tidak akan terlihat.", this);
        }
        else
        {
            baseLocal = visual.localPosition;
            baseScale = visual.localScale;
        }

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t != transform && t != visual && t.name.ToLower().Contains("shadow")) { shadow = t; break; }
        }
        if (shadow != null)
        {
            shadowBaseScale = shadow.localScale;
            shadowSr = shadow.GetComponent<SpriteRenderer>();
            if (shadowSr != null) shadowBaseColor = shadowSr.color;
        }
    }

    public void SetHeight(float h) { Height = Mathf.Max(0f, h); }

    /// <summary>Gepeng sesaat (lebar naik, tinggi turun) lalu pulih. amount 0.3 = 30%. Pivot sprite sebaiknya di kaki.</summary>
    public void Squash(float amount, float time)
    {
        sqAmount = amount;
        sqTime = Mathf.Max(0.01f, time);
        sqLeft = sqTime;
    }

    void SyncMirror()
    {
        if (src == null || dst == null) return;
        dst.sprite = src.sprite;
        dst.color = src.color;
        dst.flipX = src.flipX;
        dst.flipY = src.flipY;
        dst.sharedMaterial = src.sharedMaterial;
        dst.sortingLayerID = src.sortingLayerID;
        dst.sortingOrder = src.sortingOrder;
        src.forceRenderingOff = true;
    }

    void LateUpdate()
    {
        SyncMirror();

        if (visual != null)
        {
            visual.localPosition = baseLocal + Vector3.up * Height;

            float s = 0f;
            if (sqLeft > 0f)
            {
                sqLeft -= Time.deltaTime;
                s = sqAmount * Mathf.Clamp01(sqLeft / sqTime);
            }
            visual.localScale = new Vector3(baseScale.x * (1f + s), baseScale.y * (1f - s), baseScale.z);
        }

        if (shadow != null)
        {
            float k = Mathf.Max(ShadowMinScale, 1f / (1f + Height * ShadowShrink));
            shadow.localScale = shadowBaseScale * k;
            if (shadowSr != null)
            {
                Color c = shadowBaseColor;
                c.a *= k;
                shadowSr.color = c;
            }
        }
    }

    void OnDisable()
    {
        Height = 0f;
        sqLeft = 0f;
        if (src != null) src.forceRenderingOff = false;
        if (visual != null)
        {
            visual.localPosition = baseLocal;
            visual.localScale = baseScale;
        }
    }
}