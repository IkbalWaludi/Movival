using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Serangan monyet: Klik Kanan -> monyet dash ke zombie (yang terdekat dari kursor),
/// memberi damage 1 dan men-stun zombie. Pasang di Monkey (bersama Monkey_Movement).
/// Jarak target diukur dari PLAYER (Monkey_Movement.target), jadi target tetap yang ada di sekitar player.
/// </summary>
[RequireComponent(typeof(Monkey_Movement))]
public class Monkey_Combat : MonoBehaviour
{
    [Header("Target")]
    [Min(0.5f)] public float targetRange = 6f;
    [Min(0f)] public float maxCursorDistance = 3f;
    public LayerMask enemyMask = ~0;
    public Camera cam;

    [Header("Dash")]
    [Min(1f)] public float dashSpeed = 16f;
    [Min(0.1f)] public float stopDistance = 0.6f;
    [Min(0.1f)] public float maxDashTime = 0.7f;
    [Min(0f)] public float cooldown = 1.5f;

    [Header("Serangan")]
    public int damage = 1;
    [Min(0.1f)] public float stunDuration = 2f;

    [Header("Input")]
    public bool blockWhenPointerOverUI = true;

    public bool IsDashing { get; private set; }

    public event Action<Zombie_Health> Stunned;

    Monkey_Movement movement;
    IDamageable selfHealth;
    Rigidbody2D rb;
    float nextAllowed;

    Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;

    void Awake()
    {
        movement = GetComponent<Monkey_Movement>();
        selfHealth = GetComponent<IDamageable>();   // Monkey_Health
        rb = GetComponent<Rigidbody2D>();
    }

    void Update()
    {
        if (IsDashing || Time.time < nextAllowed) return;
        if (!Combat_Util.RightClickDown()) return;
        if (selfHealth != null && selfHealth.IsDead) return;
        if (Menu_UI.IsOpen) return;
        if (blockWhenPointerOverUI && Combat_Util.PointerOverUI()) return;

        Camera c = cam != null ? cam : Camera.main;
        Vector2 origin = movement.target != null ? (Vector2)movement.target.position : Position;

        Zombie_Health z = Combat_Util.FindEnemy(origin, targetRange, Combat_Util.CursorWorld(c),
                                                maxCursorDistance, enemyMask);
        if (z == null) return;

        StartCoroutine(DashRoutine(z));
    }

    IEnumerator DashRoutine(Zombie_Health enemy)
    {
        IsDashing = true;
        movement.SetOverride(true);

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
            movement.SetFacing((Monkey_Movement.Dir)Combat_Util.DirIndex(dir));

            float step = Mathf.Min(dashSpeed * Time.fixedDeltaTime, dist - stopDistance);
            MoveTo(pos + dir * step);

            t += Time.fixedDeltaTime;
            yield return wait;
        }

        if (arrived && enemy != null && !enemy.IsDead)
        {
            enemy.TakeDamage(damage, Position);
            enemy.Stun(stunDuration);
            Stunned?.Invoke(enemy);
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
        movement.SetOverride(false);
        IsDashing = false;
        nextAllowed = Time.time + cooldown;
    }

    void OnDisable()
    {
        if (IsDashing && movement != null) EndDash();
    }
}