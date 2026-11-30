using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Serangan player: Klik Kiri -> dash ke zombie terdekat dari kursor, lalu memberi damage.
/// Damage normal = 1; kalau zombie sedang stun = 2 (combo dengan Monkey_Combat).
/// Pasang di Player (satu GameObject dengan Player_Movement).
///
/// Deteksi "sampai" memakai jarak antar-collider (bukan hanya jarak pivot),
/// jadi dash dari atas ke bawah, samping, maupun bawah sama-sama mengenai.
/// </summary>
[RequireComponent(typeof(Player_Movement))]
public class Player_Combat : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Hanya zombie dalam jarak ini dari player yang bisa jadi target dash.")]
    [Min(0.5f)] public float targetRange = 6f;
    [Tooltip("Kursor harus sedekat ini dengan zombie. 0 = tanpa batas (selalu ambil zombie terdekat kursor).")]
    [Min(0f)] public float maxCursorDistance = 3f;
    public LayerMask enemyMask = ~0;
    [Tooltip("Kosong = Camera.main.")]
    public Camera cam;

    [Header("Dash")]
    [Min(1f)] public float dashSpeed = 18f;
    [Tooltip("Cadangan: dash dianggap sampai kalau jarak pivot sudah segini.")]
    [Min(0.1f)] public float stopDistance = 0.7f;
    [Tooltip("Dash dianggap sampai kalau jarak antar-collider sudah sekecil ini (utama).")]
    [Min(0f)] public float hitGap = 0.15f;
    [Tooltip("Kalau dash habis waktu / macet tapi collider masih sedekat ini, tetap kena.")]
    [Min(0f)] public float fallbackGap = 0.35f;
    [Tooltip("Batas waktu dash (kalau terhalang crate, dll).")]
    [Min(0.1f)] public float maxDashTime = 0.5f;
    [Min(0f)] public float cooldown = 0.35f;

    [Header("Damage")]
    public int normalDamage = 1;
    public int stunnedDamage = 2;

    [Header("Input")]
    [Tooltip("Abaikan klik saat kursor di atas UI (tombol HUD / menu).")]
    public bool blockWhenPointerOverUI = true;

    [Header("Debug")]
    public bool debugLog = false;

    public bool IsDashing { get; private set; }

    /// <summary>(zombie, damage yang diberikan). Berguna untuk SFX / VFX / hit-stop nanti.</summary>
    public event Action<Zombie_Health, int> Hit;

    Player_Movement movement;
    IDamageable selfHealth;
    Rigidbody2D rb;
    Collider2D[] ownCols;
    float nextAllowed;

    Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;

    void Awake()
    {
        movement = GetComponent<Player_Movement>();
        selfHealth = GetComponent<IDamageable>();
        rb = GetComponent<Rigidbody2D>();
        ownCols = GetComponentsInChildren<Collider2D>();
    }

    void Update()
    {
        if (IsDashing || Time.time < nextAllowed) return;
        if (!Combat_Util.LeftClickDown()) return;
        if (selfHealth != null && selfHealth.IsDead) return;
        if (Menu_UI.IsOpen) return;
        if (blockWhenPointerOverUI && Combat_Util.PointerOverUI()) return;

        Camera c = cam != null ? cam : Camera.main;
        Zombie_Health z = Combat_Util.FindEnemy(Position, targetRange, Combat_Util.CursorWorld(c),
                                                maxCursorDistance, enemyMask);
        if (z == null) return;

        StartCoroutine(DashRoutine(z));
    }

    // Jarak terdekat antara collider (non-trigger) player dan zombie. false = tidak bisa dihitung.
    bool TryGetGap(Collider2D[] enemyCols, out float gap)
    {
        gap = float.MaxValue;
        bool found = false;

        for (int i = 0; i < ownCols.Length; i++)
        {
            Collider2D a = ownCols[i];
            if (a == null || !a.enabled || a.isTrigger) continue;

            for (int j = 0; j < enemyCols.Length; j++)
            {
                Collider2D b = enemyCols[j];
                if (b == null || !b.enabled || b.isTrigger) continue;

                ColliderDistance2D d = a.Distance(b);
                if (!d.isValid) continue;

                if (d.distance < gap) gap = d.distance;
                found = true;
            }
        }
        return found;
    }

    IEnumerator DashRoutine(Zombie_Health enemy)
    {
        IsDashing = true;
        movement.SetDashing(true);

        Collider2D[] enemyCols = enemy.GetComponentsInChildren<Collider2D>();

        var wait = new WaitForFixedUpdate();
        float t = 0f;
        bool arrived = false;

        while (t < maxDashTime)
        {
            if (enemy == null || enemy.IsDead) break;
            if (selfHealth != null && selfHealth.IsDead) break;

            Vector2 pos = Position;
            Vector2 to = (Vector2)enemy.transform.position - pos;
            float pivotDist = to.magnitude;

            bool hasGap = TryGetGap(enemyCols, out float gap);

            // Sampai: collider sudah menempel, atau pivot sudah dekat (cadangan)
            if ((hasGap && gap <= hitGap) || pivotDist <= stopDistance) { arrived = true; break; }

            Vector2 dir = pivotDist > 0.0001f ? to / pivotDist : Vector2.down;
            movement.SetFacing((Player_Movement.Dir)Combat_Util.DirIndex(dir));

            // Langkah dibatasi supaya tidak menembus / menekan zombie
            float room = hasGap ? gap - hitGap * 0.5f : pivotDist - stopDistance;
            float step = Mathf.Min(dashSpeed * Time.fixedDeltaTime, Mathf.Max(0f, room));
            MoveTo(pos + dir * step);

            t += Time.fixedDeltaTime;
            yield return wait;
        }

        // Fallback: habis waktu / macet, tapi collider masih sangat dekat -> tetap kena
        if (!arrived && enemy != null && !enemy.IsDead)
        {
            if (TryGetGap(enemyCols, out float g) && g <= fallbackGap) arrived = true;
        }

        if (debugLog && enemy != null)
        {
            TryGetGap(enemyCols, out float g2);
            Debug.Log($"[Player_Combat] arrived={arrived} gap={g2:F2} " +
                      $"pivot={Vector2.Distance(Position, enemy.transform.position):F2} t={t:F2}", this);
        }

        if (arrived && enemy != null && !enemy.IsDead)
        {
            // Dicek saat mengenai (bukan saat klik): kalau monyet baru saja men-stun, tetap dapat bonus
            int dmg = enemy.IsStunned ? stunnedDamage : normalDamage;
            enemy.TakeDamage(dmg, Position);
            Hit?.Invoke(enemy, dmg);
        }

        EndDash();
    }

    void MoveTo(Vector2 p)
    {
        if (rb != null) rb.MovePosition(p);
        else transform.position = new Vector3(p.x, p.y, transform.position.z);
    }

    void EndDash()
    {
        movement.SetDashing(false);
        IsDashing = false;
        nextAllowed = Time.time + cooldown;
    }

    void OnDisable()
    {
        if (IsDashing && movement != null) EndDash();
    }
}