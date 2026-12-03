using UnityEngine;

/// <summary>
/// Menyalin batas kamera dari Map_Bounds ke CameraFollow, supaya kamera tidak menampilkan area kosong.
/// Batas yang dipakai = Map_Bounds.CameraRect: di mode ROOM itu persegi ruangan (kamera berhenti di tepi map,
/// player masih bebas berjalan keluar layar), selain itu sama dengan GroundRect.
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
        m.CameraRectChanged += Apply;
        if (m.IsReady) Apply();
    }

    private void OnDestroy()
    {
        Map_Bounds m = Map_Bounds.Instance;
        if (m == null) return;

        m.BoundsChanged -= Apply;
        m.CameraRectChanged -= Apply;
    }

    private void Apply()
    {
        Map_Bounds m = Map_Bounds.Instance;
        if (m == null || cam == null) return;

        Rect g = m.CameraRect;

        cam.useBounds = true;
        cam.minBounds = g.min;
        cam.maxBounds = g.max;
        cam.clampCameraEdges = true;   // tepi layar (bukan titik tengah kamera) yang dijaga
        cam.SnapToTarget();
    }
}