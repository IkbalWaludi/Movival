using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Fungsi bantu bersama untuk Player_Combat dan Monkey_Combat:
/// baca klik mouse (Input lama / baru), posisi kursor di dunia, cari zombie, arah 8-way.
/// </summary>
public static class Combat_Util
{
    static readonly Collider2D[] buffer = new Collider2D[48];

    // sudut (kelipatan 45, 0 = kanan, berlawanan jarum jam) -> index enum Dir
    // (Front=0, FrontRight=1, Right=2, BackRight=3, Back=4, BackLeft=5, Left=6, FrontLeft=7)
    static readonly int[] StepToDir = { 2, 3, 4, 5, 6, 7, 0, 1 };

    // ---------- input ----------
    public static bool LeftClickDown()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }

    public static bool RightClickDown()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(1);
#endif
    }

    public static Vector2 CursorWorld(Camera cam)
    {
        if (cam == null) return Vector2.zero;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        Vector3 sp = Mouse.current != null ? (Vector3)Mouse.current.position.ReadValue() : Vector3.zero;
#else
        Vector3 sp = Input.mousePosition;
#endif
        sp.z = Mathf.Abs(cam.transform.position.z);
        return cam.ScreenToWorldPoint(sp);
    }

    public static bool PointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    // ---------- target ----------
    /// <summary>
    /// Zombie hidup dalam <paramref name="range"/> dari <paramref name="origin"/> yang paling dekat dengan kursor.
    /// maxCursorDistance &lt;= 0 = tanpa batas jarak kursor ke zombie.
    /// </summary>
    public static Zombie_Health FindEnemy(Vector2 origin, float range, Vector2 cursor,
                                          float maxCursorDistance, LayerMask mask)
    {
        var filter = new ContactFilter2D();
        filter.useLayerMask = true;
        filter.layerMask = mask;
        filter.useTriggers = true;

        int n = Physics2D.OverlapCircle(origin, range, filter, buffer);

        Zombie_Health best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < n; i++)
        {
            Zombie_Health z = buffer[i].GetComponentInParent<Zombie_Health>();
            if (z == null || z.IsDead) continue;

            float d = Vector2.Distance(cursor, z.transform.position);
            if (maxCursorDistance > 0f && d > maxCursorDistance) continue;
            if (d < bestDist) { bestDist = d; best = z; }
        }
        return best;
    }

    // ---------- arah ----------
    public static int DirIndex(Vector2 v)
    {
        float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        int step = ((Mathf.RoundToInt(angle / 45f) % 8) + 8) % 8;
        return StepToDir[step];
    }
}