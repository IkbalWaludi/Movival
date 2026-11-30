using System;
using UnityEngine;

/// <summary>
/// Di prefab crate. Membuat crate bisa dibuka: saat Open() dipanggil, collider mati,
/// VFX hancur diputar, lalu crate di-Destroy (Crate_Spawner otomatis menghitungnya hilang).
///
/// Pakai event "Opened" nanti untuk loot / item (belum dipakai sekarang).
/// </summary>
[DisallowMultipleComponent]
public class Crate_Openable : MonoBehaviour
{
    [Header("Prompt")]
    [Tooltip("Geser posisi prompt dari puncak peti (satuan dunia, 1 tile = 1 unit).")]
    public Vector2 promptOffset = new Vector2(0f, 0.15f);

    [Header("VFX hancur")]
    [Tooltip("Pengaturan VFX bawaan (serpihan pixel + debu), dibuat lewat kode, tanpa asset.")]
    public Crate_Break_VFX.Settings vfx = new Crate_Break_VFX.Settings();
    [Tooltip("Opsional: kalau diisi, prefab ini dimunculkan MENGGANTIKAN VFX bawaan.")]
    public GameObject customVfxPrefab;
    [Min(0.1f)] public float customVfxLifetime = 2f;

    [Header("Suara (opsional)")]
    public AudioClip openSfx;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    public bool IsOpened { get; private set; }

    /// <summary>Dipanggil tepat sebelum crate dihancurkan. Parameter: crate, objek yang membuka.</summary>
    public event Action<Crate_Openable, GameObject> Opened;

    private SpriteRenderer sr;

    private void Awake()
    {
        sr = GetComponentInChildren<SpriteRenderer>();
    }

    /// <summary>Posisi dunia untuk prompt "Open" (tengah atas peti).</summary>
    public Vector3 PromptWorldPosition
    {
        get
        {
            Bounds b = GetBounds();
            return new Vector3(b.center.x + promptOffset.x, b.max.y + promptOffset.y, transform.position.z);
        }
    }

    public bool Open(GameObject opener)
    {
        if (IsOpened) return false;
        IsOpened = true;

        // Matikan collider segera supaya player tidak tertahan selama frame ini
        foreach (Collider2D c in GetComponentsInChildren<Collider2D>()) c.enabled = false;

        PlayVfx();
        PlaySfx();

        Opened?.Invoke(this, opener);
        Destroy(gameObject);
        return true;
    }

    private Bounds GetBounds()
    {
        if (sr != null) return sr.bounds;

        Collider2D col = GetComponentInChildren<Collider2D>();
        if (col != null) return col.bounds;

        return new Bounds(transform.position, new Vector3(0.5f, 0.5f, 0f));
    }

    private void PlayVfx()
    {
        Bounds b = GetBounds();

        if (customVfxPrefab != null)
        {
            GameObject fx = Instantiate(customVfxPrefab, b.center, Quaternion.identity);
            Destroy(fx, customVfxLifetime);
            return;
        }

        int layerId = sr != null ? sr.sortingLayerID : 0;
        int order = sr != null ? sr.sortingOrder : 0;

        // Titik dasar peti (pivot sprite di bawah), tinggi/lebar diambil dari ukuran sprite
        Vector3 ground = new Vector3(b.center.x, b.min.y, transform.position.z);
        Crate_Break_VFX.Play(ground, b.extents, layerId, order, vfx);
    }

    private void PlaySfx()
    {
        if (openSfx == null) return;

        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(openSfx, sfxVolume);
        else
            AudioSource.PlayClipAtPoint(openSfx, transform.position, sfxVolume);
    }
}