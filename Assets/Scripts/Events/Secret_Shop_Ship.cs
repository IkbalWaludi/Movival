using UnityEngine;

/// <summary>
/// Kapal Secret Shop (v3.5.28), dibuat oleh Secret_Shop_Event. Tidak hancur dan bisa dibuka berkali-kali selama ruangan aktif.
/// - Mengapung pelan (bobbing + miring) di anak "Visual" (kalau ada), Y_Sort, bayangan opsional.
/// - Prompt "Open (E)" lewat Interact_Prompt_UI, pola sama seperti Crate_Interaction. Crate_Interaction hanya mengenal
///   Crate_Openable (yang menghancurkan dirinya), jadi kapal punya interaksi sendiri dan mengalah kalau ada crate yang sedang
///   memakai tombol yang sama (Crate_Interaction.BlocksKey). DefaultExecutionOrder(10) supaya jalan setelah Crate_Interaction.
/// - Jarak diukur dari collider kaki player ke kotak sprite kapal (kapal tidak butuh collider; player berhenti di garis pantai).
/// </summary>
[DefaultExecutionOrder(10)]
public class Secret_Shop_Ship : MonoBehaviour
{
    Secret_Shop_Event cfg;
    Island_Room_Manager.RoomInfo room;

    Transform visual;
    Vector3 visualBasePos;
    float phase;

    Transform player;
    Collider2D feet;
    Player_Health health;
    Player_Movement move;
    Interact_Prompt_UI prompt;
    float nextResolve;
    bool warnedNoUi;

    /// <summary>Dipanggil Secret_Shop_Event setelah kapal dibuat.</summary>
    public void Init(Secret_Shop_Event config, Island_Room_Manager.RoomInfo r)
    {
        cfg = config;
        room = r;

        visual = transform.Find("Visual");
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
        if (visual != null) visualBasePos = visual.localPosition;

        // System.Random supaya tidak mengganggu seed run (UnityEngine.Random).
        phase = (float)(new System.Random().NextDouble() * Mathf.PI * 2.0);

        if (GetComponent<Y_Sort>() == null) gameObject.AddComponent<Y_Sort>();   // setelah anak dibuat: Y_Sort mengumpulkan renderer di Awake
    }

    void Update()
    {
        if (cfg == null) return;

        Bob();
        ResolveRefs();
        if (player == null) return;

        if (Menu_UI.IsOpen || Time.timeScale <= 0f) return;
        if (health != null && health.IsDead) return;
        if (move != null && !move.canMove) return;

        Secret_Shop_UI ui = Secret_Shop_UI.Instance;
        if (ui == null)
        {
            if (!warnedNoUi)
            {
                warnedNoUi = true;
                Debug.LogWarning("[Secret_Shop_Ship] Secret_Shop_UI tidak ada di scene.", this);
            }
            return;
        }
        if (!ui.CanOpen) return;
        if (Crate_Interaction.BlocksKey(cfg.interactKey)) return;   // crate punya prioritas
        if (DistanceToPlayer() > cfg.interactRange) return;

        if (prompt == null) prompt = FindOrCreatePrompt();
        prompt.Show(PromptWorldPosition(), KeyLabel(), cfg.promptLabel);

        if (Secret_Shop_UI.KeyPressed(cfg.interactKey))
        {
            PlaySfx();
            ui.Open(room);
        }
    }

    // ===================== MENGAPUNG =====================

    void Bob()
    {
        if (visual == null) return;

        float t = Time.time * cfg.bobSpeed + phase;
        visual.localPosition = visualBasePos + new Vector3(0f, Mathf.Sin(t) * cfg.bobAmplitude, 0f);
        visual.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.8f + 1.3f) * cfg.tiltDegrees);
    }

    // ===================== JARAK / PROMPT =====================

    Bounds GetBounds()
    {
        SpriteRenderer[] rs = GetComponentsInChildren<SpriteRenderer>();
        bool any = false;
        Bounds b = new Bounds(transform.position, new Vector3(0.5f, 0.5f, 0f));
        for (int i = 0; i < rs.Length; i++)
        {
            if (rs[i].gameObject.name == "Shadow") continue;
            if (!any) { b = rs[i].bounds; any = true; }
            else b.Encapsulate(rs[i].bounds);
        }
        return b;
    }

    float DistanceToPlayer()
    {
        Vector2 origin = feet != null ? (Vector2)feet.bounds.center : (Vector2)player.position;
        float foot = feet != null ? Mathf.Min(feet.bounds.extents.x, feet.bounds.extents.y) : 0f;

        Bounds b = GetBounds();
        Vector2 closest = b.ClosestPoint(origin);
        return Mathf.Max(0f, Vector2.Distance(origin, closest) - foot);
    }

    Vector3 PromptWorldPosition()
    {
        Bounds b = GetBounds();
        return new Vector3(b.center.x, b.max.y + 0.15f, transform.position.z);
    }

    string KeyLabel()
    {
        string n = cfg.interactKey.ToString();
        if (n.StartsWith("Alpha")) n = n.Substring(5);
        return n.ToUpperInvariant();
    }

    static Interact_Prompt_UI FindOrCreatePrompt()
    {
        Interact_Prompt_UI p = FindFirstObjectByType<Interact_Prompt_UI>();
        if (p == null) p = new GameObject("Interact_Prompt_UI").AddComponent<Interact_Prompt_UI>();
        return p;
    }

    void PlaySfx()
    {
        if (cfg.openSfx == null) return;
        if (Audio_Manager.Instance != null) Audio_Manager.Instance.PlaySFX(cfg.openSfx, cfg.openSfxVolume, 1f);
        else AudioSource.PlayClipAtPoint(cfg.openSfx, transform.position, cfg.openSfxVolume);
    }

    void ResolveRefs()
    {
        if (player != null && move != null) return;
        if (Time.unscaledTime < nextResolve) return;
        nextResolve = Time.unscaledTime + 0.5f;

        move = FindFirstObjectByType<Player_Movement>();
        if (move == null) return;
        player = move.transform;
        feet = move.GetComponent<Collider2D>();
        health = move.GetComponent<Player_Health>();
    }
}
