using UnityEngine;

/// <summary>
/// Menyalin batas tanah dari Map_Bounds ke CameraFollow, supaya kamera tidak menampilkan area kosong.
/// Tempelkan di GameObject kamera (yang punya CameraFollow). Hapus file ini kalau tidak memakai CameraFollow.
/// </summary>
[RequireComponent(typeof(CameraFollow))]
public class Map_Bounds_CameraLink : MonoBehaviour
{
    private CameraFollow cam;

    private void Awake()
    {
        cam = GetComponent<CameraFollow>();
    }

    private void Start()
    {
        Map_Bounds m = Map_Bounds.Instance;
        if (m == null)
        {
            Debug.LogWarning("[Map_Bounds_CameraLink] Map_Bounds tidak ditemukan di scene.", this);
            return;
        }

        m.BoundsChanged += Apply;
        if (m.IsReady) Apply();
    }

    private void OnDestroy()
    {
        if (Map_Bounds.Instance != null) Map_Bounds.Instance.BoundsChanged -= Apply;
    }

    private void Apply()
    {
        Rect g = Map_Bounds.Instance.GroundRect;

        cam.useBounds = true;
        cam.minBounds = g.min;
        cam.maxBounds = g.max;
        cam.clampCameraEdges = true;   // tepi layar (bukan titik tengah kamera) yang dijaga
        cam.SnapToTarget();
    }
}