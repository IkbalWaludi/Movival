using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bayangan (after image) player milik Shadow Berry. Alur:
///  1) Setelah pukulan player kena musuh, bayangan muncul DARI BELAKANG player (menjauhi musuh).
///  2) Sebentar menunggu, lalu melesat ke musuh.
///  3) Begitu tiba, memukul: area damage di sekitar musuh (termasuk musuh yang baru dipukul player).
///  4) Memudar lalu hilang.
/// Dibuat lewat Shadow_Afterimage.Spawn(...), tidak perlu dipasang manual.
/// </summary>
public class Shadow_Afterimage : MonoBehaviour
{
    Power_Fruit_Controller owner;
    Zombie_Health target;
    SpriteRenderer sr, src;
    Vector2 srOffset;

    public static void Spawn(Power_Fruit_Controller owner, Zombie_Health target)
    {
        if (owner == null || target == null) return;
        SpriteRenderer src = owner.BodyRenderer;
        if (src == null || src.sprite == null) return;

        var go = new GameObject("Shadow_Afterimage");
        var a = go.AddComponent<Shadow_Afterimage>();
        a.owner = owner;
        a.target = target;
        a.src = src;
        a.StartCoroutine(a.Run());
    }

    static int OrderAt(float y) { return -Mathf.RoundToInt(y * 100f) + 1; }

    // p = posisi pivot (kaki) bayangan, sama seperti pivot player
    void SetPos(Vector2 p)
    {
        transform.position = new Vector3(p.x + srOffset.x, p.y + srOffset.y, 0f);
        sr.sortingOrder = OrderAt(p.y);
    }

    void SetAlpha(Color tint, float a)
    {
        sr.color = new Color(tint.r, tint.g, tint.b, a);
    }

    IEnumerator Run()
    {
        var s = owner.shadow;
        Vector2 playerPos = owner.transform.position;
        Vector2 lastEnemyPos = target.transform.position;
        Vector2 dir = owner.BehindDirection(lastEnemyPos);   // menjauhi musuh = dari belakang
        

        srOffset = (Vector2)src.transform.position - playerPos;
        Vector2 from = playerPos + dir * s.behindDistance;

        sr = gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = src.sprite;
        sr.flipX = src.flipX;
        sr.flipY = src.flipY;
        sr.sortingLayerID = src.sortingLayerID;
        transform.localScale = src.transform.lossyScale;

        Color tint = s.shadowColor;
        float maxA = tint.a;
        SetPos(from);
        SetAlpha(tint, 0f);

        // 1) muncul
        for (float t = 0f; t < s.appearTime; t += Time.deltaTime)
        {
            SetAlpha(tint, maxA * Mathf.Clamp01(t / Mathf.Max(0.0001f, s.appearTime)));
            yield return null;
        }
        SetAlpha(tint, maxA);

        // 2) bersiap
        for (float t = 0f; t < s.windup; t += Time.deltaTime) yield return null;

        // 3) melesat ke musuh
        float trailTimer = 0f;
        for (float t = 0f; t < s.lungeTime; t += Time.deltaTime)
        {
            if (target != null) lastEnemyPos = target.transform.position;
            Vector2 to = lastEnemyPos + dir * s.strikeStandOff;

            float u = Mathf.Clamp01(t / Mathf.Max(0.0001f, s.lungeTime));
            u = u * u;                                           // makin cepat di ujung
            SetPos(Vector2.Lerp(from, to, u));

            trailTimer -= Time.deltaTime;
            if (trailTimer <= 0f) { trailTimer = 0.03f; SpawnTrail(tint, maxA * 0.5f); }
            yield return null;
        }
        if (target != null) lastEnemyPos = target.transform.position;
        SetPos(lastEnemyPos + dir * s.strikeStandOff);

        // 4) pukul + area damage
        Strike(lastEnemyPos, s);

        // 5) memudar
        for (float t = 0f; t < s.fadeTime; t += Time.deltaTime)
        {
            SetAlpha(tint, maxA * (1f - Mathf.Clamp01(t / Mathf.Max(0.0001f, s.fadeTime))));
            yield return null;
        }
        Destroy(gameObject);
    }

    void SpawnTrail(Color tint, float alpha)
    {
        Color c = new Color(tint.r, tint.g, tint.b, alpha);
        Vector3 sc = transform.localScale;
        var t = Power_Fruit_Fx.Make(null, "Shadow_Trail", sr.sprite, c, transform.position,
                                    new Vector2(sc.x, sc.y), 0f, sr.sortingLayerID, sr.sortingOrder - 1);
        t.flipX = sr.flipX;
        t.flipY = sr.flipY;
        t.gameObject.AddComponent<Fx_Fade>().life = 0.25f;
    }

    void Strike(Vector2 center, Power_Fruit_Controller.ShadowSettings s)
    {
        Color burst = new Color(s.shadowColor.r, s.shadowColor.g, s.shadowColor.b, 1f);
        Power_Fruit_Fx.Burst(center, s.radius, burst, sr.sortingLayerID, OrderAt(center.y) - 40, 0.35f);

        var seen = new HashSet<Zombie_Health>();
        var cols = Physics2D.OverlapCircleAll(center, s.radius, owner.EnemyMask);
        for (int i = 0; i < cols.Length; i++)
        {
            Zombie_Health z = cols[i].GetComponentInParent<Zombie_Health>();
            if (z == null || z.IsDead || !seen.Add(z)) continue;
            z.TakeDamage(s.damage, center);
        }
    }
}
