using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Serangan monyet: Klik Kanan -> melompat ke kepala zombie (target terdekat dari kursor), memberi damage + stun,
/// lompat tinggi ke udara, lalu jatuh ke tanah di sisi player. Pasang di Monkey (bersama Monkey_Movement).
/// Semua angka bisa diatur di Inspector. Field yang juga diubah script lain (Upgrade_Manager) memakai nilai
/// Inspector sebagai nilai awal, lalu naik selama game berjalan. Jump_Visual ditambahkan otomatis;
/// Jump_Trail OPSIONAL: tambahkan manual lewat Add Component kalau ingin trail.
/// Jarak target diukur dari PLAYER (Monkey_Movement.target).
/// v3.5.31: Auto Fight. Saat toggle Menu_UI.AutoFight aktif, monyet menyerang zombie terdekat dari PLAYER
/// secara otomatis setiap cooldown selesai. Klik Kanan manual tetap berfungsi.
/// </summary>
[RequireComponent(typeof(Monkey_Movement))]
[RequireComponent(typeof(Jump_Visual))]
public class Monkey_Combat : MonoBehaviour
{
    // ---- Target (dibaca juga oleh Upgrade_Manager) ----
    [Header("Target")]
    [Tooltip("Zombie hanya bisa ditarget kalau jaraknya dari PLAYER tidak lebih dari ini. Juga diubah upgrade Attack Range.")]
    [Min(0f)] public float targetRange = 4f;
    [Tooltip("Zombie harus berada sedekat ini dari kursor untuk dibidik. 0 = tanpa batas.")]
    [Min(0f)] public float maxCursorDistance = 3f;
    [Tooltip("Layer zombie yang bisa ditarget. Default: Everything.")]
    public LayerMask enemyMask = ~0;
    [Tooltip("Kosong = Camera.main.")]
    public Camera cam;
    [Tooltip("Klik di atas UI tidak memicu serangan.")]
    public bool blockWhenPointerOverUI = true;

    // ---- Auto Fight ----
    [Header("Auto Fight")]
    [Tooltip("Jeda antar pencarian target saat Auto Fight aktif (detik). Mengurangi beban OverlapCircle.")]
    [Min(0.02f)] public float autoScanInterval = 0.1f;

    // ---- Serangan ----
    [Header("Serangan")]
    [Tooltip("Damage pukulan di kepala. Juga diubah upgrade Monkey Damage.")]
    [Min(0)] public int damage = 1;
    [Tooltip("Lama zombie stun (detik). Juga diubah upgrade Monkey Stun Time.")]
    [Min(0f)] public float stunDuration = 2f;
    [Tooltip("Jeda antar serangan (detik), dihitung sejak urutan serang SELESAI. Juga diubah upgrade Monkey Cooldown.")]
    [Min(0f)] public float cooldown = 1.5f;

    // ---- Fase 1: lompat ke kepala ----
    [Header("Fase 1: Lompat ke Kepala")]
    [Tooltip("Kecepatan horizontal lompat ke zombie (unit/detik). Menentukan lama lompat, dijepit Min/Max Approach Time.")]
    [Min(0.1f)] public float jumpSpeed = 7f;
    [Tooltip("Tinggi kepala zombie (tempat mendarat), unit dunia.")]
    [Min(0f)] public float headHeight = 0.9f;
    [Tooltip("Lengkung tambahan saat lompat ke kepala.")]
    [Min(0f)] public float approachArc = 0.8f;
    [Tooltip("Batas bawah lama lompat ke kepala (detik).")]
    [Min(0.05f)] public float minApproachTime = 0.3f;
    [Tooltip("Batas atas lama lompat ke kepala (detik).")]
    [Min(0.05f)] public float maxApproachTime = 0.6f;

    // ---- Fase 2: pukul ----
    [Header("Fase 2: Pukul di Kepala")]
    [Tooltip("Lama monyet diam menempel di kepala saat memukul (detik).")]
    [Min(0f)] public float hitPause = 0.12f;
    [Tooltip("Gepeng saat memukul (0.3 = 30%).")]
    [Range(0f, 0.6f)] public float hitSquash = 0.3f;

    // ---- Fase 3: lompat ke udara & mendarat ----
    [Header("Fase 3: Lompat ke Udara dan Mendarat")]
    [Tooltip("Puncak lompatan setelah memukul (unit dunia).")]
    [Min(0f)] public float airHeight = 2.5f;
    [Tooltip("Lama melayang sampai mendarat (detik).")]
    [Min(0.05f)] public float airTime = 0.55f;
    [Tooltip("Jarak titik mendarat dari zombie, ke arah player.")]
    [Min(0f)] public float landOffset = 1.2f;
    [Tooltip("Jeda sesaat setelah mendarat (detik).")]
    [Min(0f)] public float landRecovery = 0.12f;
    [Tooltip("Gepeng saat mendarat (0.35 = 35%).")]
    [Range(0f, 0.6f)] public float landSquash = 0.35f;

    /// <summary>True selama seluruh urutan serang berlangsung.</summary>
    public bool IsJumping { get; private set; }
    /// <summary>Sengaja selalu false supaya afterimage / debu dash di Combat_Fx mati. Pakai IsJumping untuk status sebenarnya.</summary>
    public bool IsDashing => false;

    public event Action<Zombie_Health> Stunned;
    public event Action Jumped;
    public event Action Landed;
    // ---- Untuk Cooldown_UI ----
    public float CooldownDuration => cooldown;
    // Cooldown monyet baru mulai setelah urutan serang selesai, jadi selama menyerang dianggap penuh.
    public float CooldownRemaining => IsJumping ? cooldown : Mathf.Max(0f, nextAllowed - Time.time);
    public bool CooldownTicking => !IsJumping && Time.time < nextAllowed;
    public bool IsReady => !IsJumping && Time.time >= nextAllowed;
    Monkey_Movement movement;
    IDamageable selfHealth;
    IDamageable playerHealth;   // dicari sekali, dipakai Auto Fight
    Rigidbody2D rb;
    Jump_Visual jump;
    Collider2D[] ownCols;
    readonly List<Collider2D> ignored = new List<Collider2D>();
    float nextAllowed;
    float nextAutoScan;

    Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;

    void Awake()
    {
        movement = GetComponent<Monkey_Movement>();
        selfHealth = GetComponent<IDamageable>();   // Monkey_Health
        rb = GetComponent<Rigidbody2D>();
        jump = GetComponent<Jump_Visual>();
        if (jump == null) jump = gameObject.AddComponent<Jump_Visual>();
        // Jump_Trail sengaja TIDAK ditambahkan otomatis: pasang manual lewat Add Component kalau ingin trail.
        ownCols = GetComponentsInChildren<Collider2D>();
    }

    void OnValidate()
    {
        if (maxApproachTime < minApproachTime) maxApproachTime = minApproachTime;
    }

    void Update()
    {
        if (IsJumping || Time.time < nextAllowed) return;
        if (selfHealth != null && selfHealth.IsDead) return;
        if (Menu_UI.IsOpen) return;

        Vector2 origin = movement.target != null ? (Vector2)movement.target.position : Position;
        Zombie_Health z = null;

        if (Combat_Util.RightClickDown())
        {
            // Manual: zombie terdekat dari kursor (perilaku lama).
            if (blockWhenPointerOverUI && Combat_Util.PointerOverUI()) return;

            Camera c = cam != null ? cam : Camera.main;
            z = Combat_Util.FindEnemy(origin, targetRange, Combat_Util.CursorWorld(c),
                                      maxCursorDistance, enemyMask);
        }
        else if (Menu_UI.AutoFight)
        {
            // Auto: zombie terdekat dari PLAYER, otomatis tiap cooldown selesai.
            if (Time.timeScale <= 0f) return;                    // pause (kartu upgrade, toko, dll.)
            if (Time.unscaledTime < nextAutoScan) return;
            nextAutoScan = Time.unscaledTime + autoScanInterval;

            if (playerHealth == null && movement.target != null)
                playerHealth = movement.target.GetComponent<IDamageable>();
            if (playerHealth != null && playerHealth.IsDead) return;

            // Titik bidik = posisi player, jadi "terdekat dari kursor" = "terdekat dari player".
            z = Combat_Util.FindEnemy(origin, targetRange, origin, targetRange, enemyMask);
        }

        if (z == null) return;
        StartCoroutine(AttackRoutine(z));
    }

    IEnumerator AttackRoutine(Zombie_Health enemy)
    {
        IsJumping = true;
        movement.SetOverride(true);
        IgnoreEnemy(enemy, true);
        Jumped?.Invoke();

        var wait = new WaitForFixedUpdate();

        // ---- Fase 1: lompat ke kepala zombie ----
        Vector2 start = Position;
        float dist0 = ((Vector2)enemy.transform.position - start).magnitude;
        float dur = Mathf.Clamp(dist0 / Mathf.Max(0.1f, jumpSpeed), minApproachTime, maxApproachTime);
        float t = 0f;

        while (t < dur)
        {
            if (enemy == null || enemy.IsDead) break;
            if (selfHealth != null && selfHealth.IsDead) break;

            float p = t / dur;
            Vector2 ePos = enemy.transform.position;
            MoveTo(Vector2.Lerp(start, ePos, p));
            SetHeight(Mathf.Lerp(0f, headHeight, p) + 4f * approachArc * p * (1f - p));
            Face(ePos - Position);

            t += Time.fixedDeltaTime;
            yield return wait;
        }
        bool reached = t >= dur;

        // ---- Fase 2: hit di kepala ----
        if (reached && enemy != null && !enemy.IsDead)
        {
            MoveTo(enemy.transform.position);
            SetHeight(headHeight);
            enemy.TakeDamage(damage, Position);
            enemy.Stun(stunDuration);
            Stunned?.Invoke(enemy);
            if (jump != null && hitSquash > 0f) jump.Squash(hitSquash, 0.15f);

            float h = 0f;
            while (h < hitPause)
            {
                if (enemy == null || enemy.IsDead) break;
                MoveTo(enemy.transform.position);   // menempel di kepala
                h += Time.fixedDeltaTime;
                yield return wait;
            }
        }

        // ---- Fase 3: lompat ke udara, jatuh ke tanah ----
        Vector2 from = Position;
        float fromH = jump != null ? jump.Height : 0f;
        Vector2 center = enemy != null ? (Vector2)enemy.transform.position : from;
        Vector2 playerPos = movement.target != null ? (Vector2)movement.target.position : from;
        Vector2 side = playerPos - center;
        side = side.sqrMagnitude > 0.0001f ? side.normalized : Vector2.down;
        Vector2 land = center + side * landOffset;

        float u = 0f;
        while (u < airTime)
        {
            if (selfHealth != null && selfHealth.IsDead) break;

            float p = u / airTime;
            MoveTo(Vector2.Lerp(from, land, p));
            float baseH = Mathf.Lerp(fromH, 0f, p);
            SetHeight(baseH + 4f * (airHeight - fromH * 0.5f) * p * (1f - p));
            Face(land - Position);

            u += Time.fixedDeltaTime;
            yield return wait;
        }

        SetHeight(0f);
        if (jump != null && landSquash > 0f) jump.Squash(landSquash, 0.18f);
        Landed?.Invoke();

        if (landRecovery > 0f) yield return new WaitForSeconds(landRecovery);

        EndAttack();
    }

    void Face(Vector2 v)
    {
        if (v.sqrMagnitude < 0.0001f) return;
        movement.SetFacing((Monkey_Movement.Dir)Combat_Util.DirIndex(v.normalized));
    }

    void SetHeight(float h) { if (jump != null) jump.SetHeight(h); }

    void MoveTo(Vector2 p)
    {
        if (rb != null) rb.MovePosition(p);
        else transform.position = new Vector3(p.x, p.y, transform.position.z);
    }

    // Abaikan tabrakan monyet <-> zombie selama lompatan (monyet boleh berada di atas kepala zombie)
    void IgnoreEnemy(Zombie_Health enemy, bool ignore)
    {
        if (enemy == null) return;
        foreach (Collider2D b in enemy.GetComponentsInChildren<Collider2D>())
        {
            if (b == null) continue;
            foreach (Collider2D a in ownCols)
            {
                if (a == null) continue;
                Physics2D.IgnoreCollision(a, b, ignore);
            }
            if (ignore) ignored.Add(b);
        }
    }

    void RestoreCollisions()
    {
        foreach (Collider2D b in ignored)
        {
            if (b == null) continue;
            foreach (Collider2D a in ownCols)
                if (a != null) Physics2D.IgnoreCollision(a, b, false);
        }
        ignored.Clear();
    }

    void EndAttack()
    {
        RestoreCollisions();
        SetHeight(0f);
        movement.SetOverride(false);
        IsJumping = false;
        nextAllowed = Time.time + cooldown;
    }

    void OnDisable()
    {
        if (IsJumping && movement != null) EndAttack();
    }
}