using UnityEngine;

/// <summary>
/// Efek singkat berbasis sprite: memudar, bisa membesar / mengecil, bisa melayang, lalu menghancurkan dirinya.
/// Dipakai oleh Power_Fruit_Fx (petir, ledakan, bara). Tidak perlu dipasang manual.
/// </summary>
public class Fx_Fade : MonoBehaviour
{
    public float life = 0.25f;
    public float fromScale = 1f;
    public float toScale = 1f;
    public Vector2 velocity;

    SpriteRenderer[] srs;
    float[] alpha0;
    Vector3 scale0;
    float t;
    bool ready;

    void Init()
    {
        srs = GetComponentsInChildren<SpriteRenderer>();
        alpha0 = new float[srs.Length];
        for (int i = 0; i < srs.Length; i++) alpha0[i] = srs[i].color.a;
        scale0 = transform.localScale;
        ready = true;
    }

    void Update()
    {
        if (!ready) Init();

        t += Time.deltaTime;
        float u = life <= 0f ? 1f : Mathf.Clamp01(t / life);

        if (velocity != Vector2.zero) transform.position += (Vector3)(velocity * Time.deltaTime);
        transform.localScale = scale0 * Mathf.Lerp(fromScale, toScale, u);

        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            Color c = srs[i].color;
            c.a = alpha0[i] * (1f - u);
            srs[i].color = c;
        }

        if (u >= 1f) Destroy(gameObject);
    }
}
