using UnityEngine;

/// <summary>
/// Status terbakar di zombie. Dipasang otomatis oleh Burn_Status.Apply (dari Fire Apple dan Fire_Patch).
/// Tiap tick memberi damage lewat Zombie_Health.TakeStatusDamage (tanpa knockback dan tanpa animasi Hit,
/// supaya zombie tidak tersendat). Memanggil Apply lagi saat masih terbakar hanya memperpanjang durasi.
/// </summary>
[DisallowMultipleComponent]
public class Burn_Status : MonoBehaviour
{
    Zombie_Health hp;
    SpriteRenderer sr;
    float until, nextTick, nextEmber;
    float interval = 0.5f;
    int damage = 1;
    Color fireColor = new Color(1f, 0.5f, 0.1f, 1f);

    public bool IsBurning { get { return hp != null && !hp.IsDead && Time.time < until; } }

    public static Burn_Status Apply(Zombie_Health z, int damage, float tick, float duration, Color fireColor)
    {
        if (z == null || z.IsDead) return null;

        var b = z.GetComponent<Burn_Status>();
        bool fresh = b == null || Time.time >= b.until;
        if (b == null) b = z.gameObject.AddComponent<Burn_Status>();

        b.hp = z;
        b.sr = z.GetComponentInChildren<SpriteRenderer>();
        b.damage = damage;
        b.interval = Mathf.Max(0.05f, tick);
        b.fireColor = fireColor;
        if (fresh) b.nextTick = Time.time + b.interval;
        b.until = Mathf.Max(b.until, Time.time + duration);
        return b;
    }

    void Update()
    {
        if (hp == null || hp.IsDead || Time.time >= until)
        {
            Destroy(this);
            return;
        }

        if (Time.time >= nextTick)
        {
            nextTick += interval;
            if (nextTick < Time.time) nextTick = Time.time + interval;
            if (damage > 0) hp.TakeStatusDamage(damage);
            if (hp.IsDead) { Destroy(this); return; }
        }

        if (sr != null && Time.time >= nextEmber)
        {
            nextEmber = Time.time + 0.1f;
            Bounds b = sr.bounds;
            Vector2 p = new Vector2(Random.Range(b.min.x, b.max.x), Random.Range(b.center.y, b.max.y));
            Power_Fruit_Fx.Ember(p, fireColor, sr.sortingLayerID, sr.sortingOrder + 2);
        }
    }
}
