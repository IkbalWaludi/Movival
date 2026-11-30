using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Serangan player: Klik Kiri -> dash ke zombie terdekat dari kursor, lalu memberi damage.
/// Damage normal = 1; kalau zombie sedang stun = 2 (combo dengan Monkey_Combat).
/// Pasang di Player (satu GameObject dengan Player_Movement).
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
    [Tooltip("Dash berhenti sejauh ini dari zombie, lalu pukulan mengenai.")]
    [Min(0.1f)] public float stopDistance = 0.7f;
    [Tooltip("Batas waktu dash (kalau terhalang crate, dll).")]
    [Min(0.1f)] public float maxDashTime = 0.5f;
    [Min(0f)] public float cooldown = 0.35f;

    [Header("Damage")]
    public int normalDamage = 1;
    public int stunnedDamage = 2;

    [Header("Input")]
    [Tooltip("Abaikan klik saat kursor di atas UI (tombol HUD / menu).")]
    public bool blockWhenPointerOverUI = true;

    public bool IsDashing { get; private set; }

    /// <summary>(zombie, damage yang diberikan). Berguna untuk SFX / VFX / hit-stop nanti.</summary>
    public event Action<Zombie_Health, int> Hit;

    Player_Movement movement;
    IDamageable selfHealth;
    Rigidbody2D rb;
    float nextAllowed;

    Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;

    void Awake()
    {
        movement = GetComponent<Player_Movement>();
        selfHealth = GetComponent<IDamageable>();
        rb = GetComponent<Rigidbody2D>();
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

    IEnumerator DashRoutine(Zombie_Health enemy)
    {
        IsDashing = true;
        movement.SetDashing(true);

        var wait = new WaitForFixedUpdate();
        float t = 0f;
        bool arrived = false;

        while (t < maxDashTime)
        {
            if (enemy == null || enemy.IsDead) break;
            if (selfHealth != null && selfHealth.IsDead) break;

            Vector2 pos = Position;
            Vector2 to = (Vector2)enemy.transform.position - pos;
            float dist = to.magnitude;

            if (dist <= stopDistance) { arrived = true; break; }

            Vector2 dir = to / dist;
            movement.SetFacing((Player_Movement.Dir)Combat_Util.DirIndex(dir));

            float step = Mathf.Min(dashSpeed * Time.fixedDeltaTime, dist - stopDistance);
            MoveTo(pos + dir * step);

            t += Time.fixedDeltaTime;
            yield return wait;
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