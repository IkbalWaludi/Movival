using TMPro;
using UnityEngine;

/// <summary>
/// Komponen Inspector untuk menghubungkan tekstur eksternal, font TMP,
/// dan multiplier ukuran ikon ke static class UI_Style.
/// </summary>
[DefaultExecutionOrder(-100)]
public class UI_StyleConfig : MonoBehaviour
{
    [Header("Tekstur UI (Drag dari Project)")]
    public Texture2D woodTexture;
    public Texture2D parchmentTexture;

    [Header("Font Default TMP")]
    public TMP_FontAsset defaultFont;

    [Header("Pengaturan Tampilan")]
    [Range(0.5f, 5f)] public float woodTileScale = 2.0f;
    [Range(0f, 1f)] public float woodTextureAlpha = 0.42f;
    [Range(1f, 3f)] public float iconScaleMultiplier = 2.0f;

    void Awake()
    {
        SyncToStyle();
    }

    void OnValidate()
    {
        SyncToStyle();
    }

    public void SyncToStyle()
    {
        UI_Style.ApplyInspectorConfig(
            woodTexture,
            parchmentTexture,
            defaultFont,
            woodTileScale,
            woodTextureAlpha,
            iconScaleMultiplier
        );
    }
}