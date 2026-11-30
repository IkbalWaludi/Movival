using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Di Player. Mencari crate terdekat (yang punya Crate_Openable) dalam jarak interaksi,
/// menampilkan prompt "Open (E)" di atas crate itu, dan membukanya saat tombol ditekan.
///
/// Jarak diukur dari collider kaki Player (Collider2D di GameObject yang sama) ke collider crate.
/// Kalau Player tidak punya Collider2D, dipakai posisi transform.
///
/// Tombol E juga dipakai hotkey Menu di Menu_UI. Menu_UI sudah dipatch supaya E TIDAK membuka
/// menu saat ada crate yang bisa dibuka (lihat BlocksKey).
/// </summary>
public class Crate_Interaction : MonoBehaviour
{
    [Header("Input")]
    public KeyCode interactKey = KeyCode.E;

    [Header("Deteksi")]
    [Tooltip("Jarak maksimal (satuan dunia) dari collider Player ke collider crate.")]
    [Min(0.1f)] public float interactRange = 1.0f;
    [Tooltip("Isi dengan layer 'Crate' supaya pencarian lebih hemat.")]
    public LayerMask crateMask = ~0;
    [Min(0f)] public float scanInterval = 0.05f;

    [Header("Prompt")]
    public string actionLabel = "Open";

    // ===== Info statis (dipakai Menu_UI) =====

    /// <summary>True kalau ada crate yang sedang bisa dibuka.</summary>
    public static bool HasTarget { get; private set; }

    private static KeyCode activeKey = KeyCode.None;
    private static int consumedFrame = -1;

    /// <summary>
    /// True kalau tombol 'key' sedang dipakai interaksi crate (ada target, atau baru dipakai di frame ini).
    /// Dipakai Menu_UI supaya tombol yang sama tidak ikut membuka menu.
    /// </summary>
    public static bool BlocksKey(KeyCode key)
    {
        if (activeKey != key) return false;
        return HasTarget || consumedFrame == Time.frameCount;
    }

    // ===== Internal =====

    private Collider2D feet;
    private Player_Movement movement;
    private Player_Health health;
    private Interact_Prompt_UI prompt;

    private Crate_Openable target;
    private float scanTimer;
    private readonly List<Collider2D> hits = new List<Collider2D>(16);

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
    private Key newKey;
    private bool hasNewKey;
#endif

    private void Awake()
    {
        feet = GetComponent<Collider2D>();
        movement = GetComponent<Player_Movement>();
        health = GetComponent<Player_Health>();

        prompt = FindFirstObjectByType<Interact_Prompt_UI>();
        if (prompt == null)
            prompt = new GameObject("Interact_Prompt_UI").AddComponent<Interact_Prompt_UI>();

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // Input System baru: hanya tombol huruf (A-Z) yang dipetakan otomatis dari KeyCode
        hasNewKey = System.Enum.TryParse(interactKey.ToString(), true, out newKey);
        if (!hasNewKey)
            Debug.LogWarning("[Crate_Interaction] Tombol '" + interactKey + "' tidak bisa dipetakan ke Input System. Pakai tombol huruf (A-Z).", this);
#endif
    }

    private void OnEnable()
    {
        activeKey = interactKey;
    }

    private void OnDisable()
    {
        if (activeKey == interactKey) activeKey = KeyCode.None;
        HasTarget = false;
        target = null;
    }

    private void Update()
    {
        // Tidak boleh interaksi saat mati, saat gerak dikunci, atau saat menu terbuka
        if ((health != null && health.IsDead) ||
            (movement != null && !movement.canMove) ||
            Menu_UI.IsOpen)
        {
            target = null;
            HasTarget = false;
            return;
        }

        scanTimer -= Time.deltaTime;
        if (scanTimer <= 0f)
        {
            scanTimer = scanInterval;
            target = FindNearest();
        }

        // Target bisa sudah dibuka atau dihancurkan oleh script lain
        if (target == null || target.IsOpened)
        {
            target = null;
            HasTarget = false;
            return;
        }

        HasTarget = true;
        prompt.Show(target.PromptWorldPosition, KeyLabel(), actionLabel);

        if (InteractPressed())
        {
            consumedFrame = Time.frameCount;
            Crate_Openable t = target;
            target = null;
            HasTarget = false;
            t.Open(gameObject);
        }
    }

    // ===== Pencarian =====

    private Crate_Openable FindNearest()
    {
        Vector2 origin = feet != null ? (Vector2)feet.bounds.center : (Vector2)transform.position;
        float margin = feet != null ? feet.bounds.extents.magnitude : 0f;

        var filter = new ContactFilter2D();
        filter.useLayerMask = true;
        filter.layerMask = crateMask;
        filter.useTriggers = false;

        Physics2D.OverlapCircle(origin, interactRange + margin, filter, hits);

        Crate_Openable best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < hits.Count; i++)
        {
            Collider2D c = hits[i];
            if (c == null) continue;

            Crate_Openable o = c.GetComponentInParent<Crate_Openable>();
            if (o == null || o.IsOpened) continue;

            float d;
            if (feet != null)
                d = Mathf.Max(0f, feet.Distance(c).distance);
            else
                d = Vector2.Distance(origin, c.ClosestPoint(origin));

            if (d > interactRange) continue;

            if (d < bestDist)
            {
                bestDist = d;
                best = o;
            }
        }

        return best;
    }

    // ===== Input =====

    private bool InteractPressed()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        Keyboard kb = Keyboard.current;
        if (kb == null || !hasNewKey) return false;
        return kb[newKey].wasPressedThisFrame;
#else
        return Input.GetKeyDown(interactKey);
#endif
    }

    private string KeyLabel()
    {
        string n = interactKey.ToString();
        if (n.StartsWith("Alpha")) n = n.Substring(5); // Alpha1 -> 1
        return n.ToUpperInvariant();
    }

    private void OnDrawGizmosSelected()
    {
        Collider2D c = GetComponent<Collider2D>();
        Vector3 center = c != null ? c.bounds.center : transform.position;
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(center, interactRange);
    }
}