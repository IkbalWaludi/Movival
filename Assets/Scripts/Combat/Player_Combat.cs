using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Basic attack player (port dari DashAimClient Roblox, "LOMPAT + PUKUL"):
///  1) Klik Kiri -> player MELOMPAT ke zombie terdekat dari kursor, lintasan parabola dalam waktu TETAP.
///  2) Mendarat -> langsung memukul (damage normal 1, atau 2 kalau zombie sedang stun).
///  3) HOLD: diam sejenak; tombol gerak (setelah Hold Skip Min Time) memutus jeda.
/// Semua angka bisa diatur di Inspector. Field yang juga diubah script lain (Upgrade_Manager) memakai nilai
/// Inspector sebagai nilai awal, lalu naik selama game berjalan. Jump_Visual ditambahkan otomatis;
/// Jump_Trail OPSIONAL: tambahkan manual lewat Add Component kalau ingin trail.
/// </summary>
[RequireComponent(typeof(Player_Movement))]
[RequireComponent(typeof(Jump_Visual))]
public class Player_Combat : MonoBehaviour
{
    // ---- Target (dibaca juga oleh Combat_Aim_Fx dan Upgrade_Manager) ----
    [Header("Target")]
    [Tooltip("Zombie hanya bisa diserang kalau jaraknya dari player tidak lebih dari ini. Juga diubah upgrade Attack Range.")]
    [Min(0f)] public float targetRange = 4f;
    [Tooltip("Zombie harus berada sedekat ini dari kursor untuk dibidik. 0 = tanpa batas.")]
    [Min(0f)] public float maxCursorDistance = 3f;
    [Tooltip("Layer zombie yang bisa ditarget. Default: Everything.")]
    public LayerMask enemyMask = ~0;
    [Tooltip("Kosong = Camera.main.")]
    public Camera cam;
    [Tooltip("Klik di atas UI tidak memicu serangan.")]
    public bool blockWhenPointerOverUI = true;

    // ---- Lompat ----
    [Header("Lompat")]
    [Tooltip("Lama lompatan (detik). Tetap walau jaraknya beda. Makin kecil makin cepat (DASH_TIME Roblox).")]
    [Min(0.05f)] public float jumpTime = 0.35f;
    [Tooltip("Kecepatan dasar untuk upgrade Dash Speed: makin besar, lompat makin singkat. " +
             "Waktu lompat = Jump Time x kecepatan awal / Dash Speed (minimal 0.15 detik).")]
    [Min(0.1f)] public float dashSpeed = 6f;
    [Tooltip("Tinggi puncak lompatan = jarak x faktor ini.")]
    [Min(0f)] public float heightFactor = 0.2f;
    [Tooltip("Batas bawah tinggi lompatan (unit dunia).")]
    [Min(0f)] public float minHeight = 0.2f;
    [Tooltip("Batas atas tinggi lompatan (unit dunia).")]
    [Min(0f)] public float maxHeight = 0.55f;
    [Tooltip("Jarak pivot player dari pivot zombie saat mendarat.")]
    [Min(0f)] public float stopDistance = 0.7f;
    [Tooltip("Gepeng saat mendarat (0.25 = 25%). 0 = tanpa gepeng.")]
    [Range(0f, 0.6f)] public float landSquash = 0.25f;

    // ---- Serangan ----
    [Header("Serangan")]
    [Tooltip("Damage pukulan normal. Juga diubah upgrade Player Damage.")]
    [Min(0)] public int normalDamage = 1;
    [Tooltip("Damage kalau zombie sedang stun (combo dengan monyet). Juga diubah upgrade Player Damage.")]
    [Min(0)] public int stunnedDamage = 2;
    [Tooltip("Pukulan kena kalau jarak antar-collider saat mendarat <= nilai ini " +
             "(atau jarak pivot <= Stop Distance + 0.3).")]
    [Min(0f)] public float fallbackGap = 0.45f;
    [Tooltip("Jeda antar serangan (detik), dihitung sejak lompatan mulai. Juga diubah upgrade Attack Speed.")]
    [Min(0f)] public float cooldown = 0.6f;

    // ---- Hold ----
    [Header("Hold (diam setelah memukul)")]
    [Tooltip("Lama player diam setelah memukul (ATTACK_HOLD_TIME). 0 = tanpa jeda.")]
    [Min(0f)] public float attackHold = 0.4f;
    [Tooltip("Tombol gerak boleh memutus jeda setelah waktu ini.")]
    [Min(0f)] public float holdSkipMinTime = 0.25f;
    [Tooltip("Kalau aktif, menekan tombol gerak memutus jeda hold.")]
    public bool holdSkipOnMoveInput = true;

    // ---- Debug ----
    [Header("Debug")]
    [Tooltip("Cetak arrived, gap, pivot, dan t ke Console tiap lompatan selesai.")]
    public bool debugLog = false;

    /// <summary>True selama LOMPAT berlangsung.</summary>
    public bool IsJumping { get; private set; }
    /// <summary>
    /// Sengaja selalu false: Combat_Fx mendeteksi dash lewat properti ini (afterimage, debu, zoom-out kamera),
    /// jadi dengan false semua efek dash itu mati tanpa mengubah Combat_Fx. Efek hit tetap jalan lewat event Hit.
    /// Pakai IsJumping untuk status lompat sebenarnya.
    /// </summary>
    public bool IsDashing => false;
    /// <summary>True selama jeda hold setelah mendarat.</summary>
    public bool IsHolding { get; private set; }

    public event Action<Zombie_Health, int> Hit;
    public event Action Landed;
    public event Action Jumped;

    // ---- Untuk Cooldown_UI ----
    public float CooldownDuration => cooldown;
    public float CooldownRemaining => Mathf.Max(0f, nextAllowed - Time.time);
    public bool CooldownTicking => Time.time < nextAllowed;
    public bool IsReady => !IsJumping && !IsHolding && Time.time >= nextAllowed;

    Player_Movement movement;
    IDamageable selfHealth;
    Rigidbody2D rb;
    Jump_Visual jump;
    Collider2D[] ownCols;
    float nextAllowed;
    float baseDashSpeed;

    Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;

    float EffectiveJumpTime => Mathf.Max(0.15f, jumpTime * baseDashSpeed / Mathf.Max(1f, dashSpeed));

    void Awake()
    {
        movement = GetComponent<Player_Movement>();
        selfHealth = GetComponent<IDamageable>();
        rb = GetComponent<Rigidbody2D>();
        jump = GetComponent<Jump_Visual>();
        if (jump == null) jump = gameObject.AddComponent<Jump_Visual>();
        // Jump_Trail sengaja TIDAK ditambahkan otomatis: pasang manual lewat Add Component kalau ingin trail.
        ownCols = GetComponentsInChildren<Collider2D>();
        baseDashSpeed = Mathf.Max(1f, dashSpeed);
    }

    void OnValidate()
    {
        if (maxHeight < minHeight) maxHeight = minHeight;
        if (stunnedDamage < normalDamage) stunnedDamage = normalDamage;
    }

    void Update()
    {
        if (IsJumping || IsHolding || Time.time < nextAllowed) return;
        if (!Combat_Util.LeftClickDown()) return;
        if (selfHealth != null && selfHealth.IsDead) return;
        if (Menu_UI.IsOpen) return;
        if (blockWhenPointerOverUI && Combat_Util.PointerOverUI()) return;

        Camera c = cam != null ? cam : Camera.main;
        Zombie_Health z = Combat_Util.FindEnemy(Position, targetRange, Combat_Util.CursorWorld(c),
                                                maxCursorDistance, enemyMask);
        if (z == null) return;

        StartCoroutine(AttackRoutine(z));
    }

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

    Vector2 LandingPoint(Vector2 start, Vector2 enemyPos, out Vector2 dir)
    {
        Vector2 to = enemyPos - start;
        float d = to.magnitude;
        dir = d > 0.0001f ? to / d : Vector2.down;
        return d <= stopDistance ? start : enemyPos - dir * stopDistance;
    }

    IEnumerator AttackRoutine(Zombie_Health enemy)
    {
        IsJumping = true;
        movement.SetDashing(true);
        nextAllowed = Time.time + cooldown;
        Jumped?.Invoke();

        Collider2D[] enemyCols = enemy.GetComponentsInChildren<Collider2D>();

        Vector2 start = Position;
        float flat0 = ((Vector2)enemy.transform.position - start).magnitude;
        float height = Mathf.Clamp(flat0 * heightFactor, minHeight, maxHeight);
        float dur = EffectiveJumpTime;

        var wait = new WaitForFixedUpdate();
        float t = 0f;
        bool cancelled = false;

        while (t < dur)
        {
            if (enemy == null || enemy.IsDead) { cancelled = true; break; }
            if (selfHealth != null && selfHealth.IsDead) { cancelled = true; break; }

            float a = t / dur;
            Vector2 dest = LandingPoint(start, enemy.transform.position, out Vector2 dir);

            MoveTo(Vector2.Lerp(start, dest, a));                       // horizontal linear
            if (jump != null) jump.SetHeight(4f * height * a * (1f - a)); // tinggi parabola
            movement.SetFacing((Player_Movement.Dir)Combat_Util.DirIndex(dir));

            t += Time.fixedDeltaTime;
            yield return wait;
        }

        if (!cancelled && enemy != null && !enemy.IsDead)
            MoveTo(LandingPoint(start, enemy.transform.position, out _));

        if (jump != null)
        {
            jump.SetHeight(0f);
            if (!cancelled && landSquash > 0f) jump.Squash(landSquash, 0.18f);
        }
        IsJumping = false;
        Landed?.Invoke();

        if (!cancelled && enemy != null && !enemy.IsDead)
        {
            float pivot = Vector2.Distance(Position, enemy.transform.position);
            bool hasGap = TryGetGap(enemyCols, out float gap);
            bool arrived = (hasGap && gap <= fallbackGap) || pivot <= stopDistance + 0.3f;

            if (debugLog)
                Debug.Log($"[Player_Combat] arrived={arrived} gap={(hasGap ? gap : -1f):F2} pivot={pivot:F2} t={t:F2}/{dur:F2}", this);

            if (arrived)
            {
                int dmg = enemy.IsStunned ? stunnedDamage : normalDamage;
                enemy.TakeDamage(dmg, Position);
                Hit?.Invoke(enemy, dmg);
            }
        }

        if (!cancelled && attackHold > 0f)
        {
            IsHolding = true;
            float h0 = Time.time;
            while (Time.time - h0 < attackHold)
            {
                if (selfHealth != null && selfHealth.IsDead) break;
                if (holdSkipOnMoveInput && Time.time - h0 >= holdSkipMinTime && MoveInputHeld()) break;
                yield return null;
            }
        }

        EndAttack();
    }

    static bool MoveInputHeld()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.1f || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.1f)
            return true;
#endif
#if ENABLE_INPUT_SYSTEM
        var k = UnityEngine.InputSystem.Keyboard.current;
        if (k != null && (k.wKey.isPressed || k.aKey.isPressed || k.sKey.isPressed || k.dKey.isPressed ||
                          k.upArrowKey.isPressed || k.downArrowKey.isPressed ||
                          k.leftArrowKey.isPressed || k.rightArrowKey.isPressed))
            return true;
#endif
        return false;
    }

    void MoveTo(Vector2 p)
    {
        if (rb != null) rb.MovePosition(p);
        else transform.position = new Vector3(p.x, p.y, transform.position.z);
    }

    void EndAttack()
    {
        if (jump != null) jump.SetHeight(0f);
        movement.SetDashing(false);
        IsJumping = false;
        IsHolding = false;
        nextAllowed = Mathf.Max(nextAllowed, Time.time);
    }

    void OnDisable()
    {
        if ((IsJumping || IsHolding) && movement != null) EndAttack();
    }
}