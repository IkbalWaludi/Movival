using UnityEngine;

/// <summary>
/// Kamera mengikuti player dengan smooth follow.
/// Tempelkan di GameObject Camera, lalu drag object player ke field "Target".
/// Kalau Target kosong, script mencari object ber-tag "Player" otomatis.
/// </summary>
[DisallowMultipleComponent]
public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Object player yang diikuti. Kosong = cari object ber-tag 'Player'.")]
    public Transform target;

    [Tooltip("Geser posisi kamera dari target (X, Y). Z diatur terpisah di bawah.")]
    public Vector2 offset = Vector2.zero;

    [Header("Smooth Follow")]
    [Tooltip("Waktu (detik) kamera mengejar target. Makin kecil makin cepat, 0 = langsung menempel.")]
    [Min(0f)] public float smoothTime = 0.15f;

    [Tooltip("Batas kecepatan maksimum kamera (unit per detik). Biarkan besar kalau tidak perlu dibatasi.")]
    [Min(0.01f)] public float maxSpeed = 100f;

    [Tooltip("Langsung pindah ke posisi target saat Start (tanpa meluncur dari posisi awal).")]
    public bool snapOnStart = true;

    [Header("Kunci Sumbu")]
    public bool followX = true;
    public bool followY = true;

    [Header("Posisi Z Kamera")]
    [Tooltip("Z kamera. Untuk 2D biasanya -10.")]
    public float cameraZ = -10f;

    [Header("Batas Kamera (opsional)")]
    [Tooltip("Aktifkan agar kamera tidak keluar dari area peta.")]
    public bool useBounds = false;
    public Vector2 minBounds = new Vector2(-50f, -50f);
    public Vector2 maxBounds = new Vector2(50f, 50f);
    [Tooltip("Kalau aktif, batas dihitung untuk tepi kamera (Orthographic), bukan titik tengah kamera.")]
    public bool clampCameraEdges = true;

    private Vector3 velocity;
    private Camera cam;

    private void Awake()
    {
        cam = GetComponent<Camera>();
    }

    private void Start()
    {
        FindTargetIfNeeded();

        if (snapOnStart && target != null)
        {
            transform.position = ApplyBounds(GetDesiredPosition(transform.position));
        }
    }

    // LateUpdate: berjalan setelah semua gerakan player selesai, supaya kamera tidak bergetar
    private void LateUpdate()
    {
        if (target == null)
        {
            FindTargetIfNeeded();
            if (target == null) return;
        }

        Vector3 current = transform.position;
        Vector3 desired = GetDesiredPosition(current);

        Vector3 next;
        if (smoothTime <= 0f)
        {
            next = desired;
        }
        else
        {
            next = Vector3.SmoothDamp(current, desired, ref velocity, smoothTime, maxSpeed, Time.deltaTime);
        }

        transform.position = ApplyBounds(next);
    }

    private void FindTargetIfNeeded()
    {
        if (target != null) return;

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null)
        {
            target = p.transform;
        }
        else
        {
            Debug.LogWarning("[CameraFollow] Target belum diisi dan tidak ada object ber-tag 'Player'.", this);
        }
    }

    /// <summary>Posisi tujuan kamera (sumbu yang tidak di-follow tetap di posisi sekarang).</summary>
    private Vector3 GetDesiredPosition(Vector3 current)
    {
        float x = followX ? target.position.x + offset.x : current.x;
        float y = followY ? target.position.y + offset.y : current.y;
        return new Vector3(x, y, cameraZ);
    }

    private Vector3 ApplyBounds(Vector3 pos)
    {
        if (!useBounds) return pos;

        float halfH = 0f;
        float halfW = 0f;

        if (clampCameraEdges && cam != null && cam.orthographic)
        {
            halfH = cam.orthographicSize;
            halfW = halfH * cam.aspect;
        }

        float minX = minBounds.x + halfW;
        float maxX = maxBounds.x - halfW;
        float minY = minBounds.y + halfH;
        float maxY = maxBounds.y - halfH;

        // Kalau area lebih kecil dari layar kamera, kamera diletakkan di tengah area
        pos.x = (minX > maxX) ? (minBounds.x + maxBounds.x) * 0.5f : Mathf.Clamp(pos.x, minX, maxX);
        pos.y = (minY > maxY) ? (minBounds.y + maxBounds.y) * 0.5f : Mathf.Clamp(pos.y, minY, maxY);

        return pos;
    }

    // ===== Kontrol dari script lain =====

    /// <summary>Ganti target yang diikuti. Kalau snap = true, kamera langsung pindah tanpa meluncur.</summary>
    public void SetTarget(Transform newTarget, bool snap = false)
    {
        target = newTarget;
        velocity = Vector3.zero;

        if (snap && target != null)
        {
            transform.position = ApplyBounds(GetDesiredPosition(transform.position));
        }
    }

    /// <summary>Pindahkan kamera langsung ke target tanpa smooth (misalnya setelah teleport).</summary>
    public void SnapToTarget()
    {
        if (target == null) return;
        velocity = Vector3.zero;
        transform.position = ApplyBounds(GetDesiredPosition(transform.position));
    }

    private void OnDrawGizmosSelected()
    {
        if (!useBounds) return;

        Gizmos.color = Color.yellow;
        Vector3 center = new Vector3((minBounds.x + maxBounds.x) * 0.5f, (minBounds.y + maxBounds.y) * 0.5f, 0f);
        Vector3 size = new Vector3(maxBounds.x - minBounds.x, maxBounds.y - minBounds.y, 0f);
        Gizmos.DrawWireCube(center, size);
    }
}