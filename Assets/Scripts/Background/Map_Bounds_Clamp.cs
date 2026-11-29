using UnityEngine;

/// <summary>
/// Menjaga object tetap di dalam area jalan Map_Bounds.
/// Tempelkan di Player, Monkey, dan prefab Zombie.
/// Dijepit per sumbu, jadi karakter meluncur di sepanjang tepi (tidak macet di sudut).
/// </summary>
[DisallowMultipleComponent]
public class Map_Bounds_Clamp : MonoBehaviour
{
    [Tooltip("Jarak tambahan dari tepi (unit), misalnya setengah lebar badan karakter.")]
    [Min(0f)] public float radius = 0.3f;

    private Rigidbody2D rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    // Dengan Rigidbody2D: jepit juga setelah langkah physics
    private void FixedUpdate()
    {
        if (rb != null) ClampNow();
    }

    // Dijepit sebelum frame digambar, jadi tidak terlihat melewati batas
    private void LateUpdate()
    {
        ClampNow();
    }

    private void ClampNow()
    {
        Map_Bounds m = Map_Bounds.Instance;
        if (m == null || !m.IsReady) return;

        Rect r = m.WalkRect;
        float rx = Mathf.Min(radius, r.width * 0.5f);
        float ry = Mathf.Min(radius, r.height * 0.5f);

        Vector2 p = rb != null ? rb.position : (Vector2)transform.position;
        Vector2 c = new Vector2(
            Mathf.Clamp(p.x, r.xMin + rx, r.xMax - rx),
            Mathf.Clamp(p.y, r.yMin + ry, r.yMax - ry));

        if ((c - p).sqrMagnitude < 0.0000001f) return;

        if (rb != null) rb.position = c;
        transform.position = new Vector3(c.x, c.y, transform.position.z);
    }
}