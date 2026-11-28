using UnityEngine;

/// <summary>
/// Urutan gambar otomatis berdasarkan posisi Y (top-down): yang lebih bawah di layar tampil di depan.
/// Pasang di player, monyet, pohon, batu, dan object lain yang bisa saling tumpang tindih.
///
/// Syarat: semua object yang saling diurutkan memakai Sorting Layer yang sama.
/// Tanah (Ground_Generator) sebaiknya diberi Order in Layer jauh di bawah, mis. -30000,
/// atau dipisah ke Sorting Layer sendiri yang berada di bawah.
/// </summary>
[DisallowMultipleComponent]
public class Y_Sort : MonoBehaviour
{
    [Tooltip("Geser titik urut dari pivot (unit world). Pivot di tengah badan? isi negatif, " +
             "mis. -0.5 supaya titik urut ada di kaki. Kalau pivot sudah di kaki, biarkan 0.")]
    public float yOffset = 0f;

    [Tooltip("Ketelitian urutan. 100 = beda 0,01 unit sudah dianggap beda urutan.")]
    [Min(1)] public int precision = 100;

    [Tooltip("Tambahan urutan manual (mis. +1 supaya selalu sedikit di depan).")]
    public int orderOffset = 0;

    [Tooltip("Centang untuk object yang tidak bergerak (pohon, batu): diurutkan sekali saja.")]
    public bool isStatic = false;

    private SpriteRenderer[] renderers;
    private int[] baseOrders;

    private void Awake()
    {
        renderers = GetComponentsInChildren<SpriteRenderer>(true);
        baseOrders = new int[renderers.Length];
        for (int i = 0; i < renderers.Length; i++) baseOrders[i] = renderers[i].sortingOrder;
    }

    private void Start()
    {
        Apply();
        if (isStatic) enabled = false;
    }

    private void LateUpdate()
    {
        Apply();
    }

    private void Apply()
    {
        int order = -Mathf.RoundToInt((transform.position.y + yOffset) * precision) + orderOffset;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null) renderers[i].sortingOrder = order + baseOrders[i];
        }
    }

    private void OnDrawGizmosSelected()
    {
        // Garis kuning = titik urut (tempat "kaki" object)
        Vector3 p = transform.position + new Vector3(0f, yOffset, 0f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(p + Vector3.left * 0.4f, p + Vector3.right * 0.4f);
    }
}