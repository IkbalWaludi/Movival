using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Animasi idle dari sprite hasil slice Unity.
/// Cukup drag PNG induknya (yang sudah di-slice di Sprite Editor) ke field "Sprite Sheet",
/// semua frame terisi otomatis (urut berdasarkan angka di akhir nama: _0, _1, ...).
/// Pasang di GameObject yang punya SpriteRenderer atau UI Image.
/// </summary>
[ExecuteAlways]
public class player_idle_sprite : MonoBehaviour
{
    [Header("Sprite Sheet (PNG induk yang sudah di-slice)")]
    [Tooltip("Drag PNG induk ke sini. Frames terisi otomatis.")]
    public Texture2D spriteSheet;

    [Header("Frames (terisi otomatis, jangan diubah manual)")]
    [SerializeField] private Sprite[] frames;

    [Header("Animasi")]
    [Tooltip("Delay antar frame dalam detik. Contoh: 0.1 = 10 FPS.")]
    [Min(0.01f)] public float frameDelay = 0.1f;
    public bool loop = true;
    public bool playOnStart = true;
    [Tooltip("Tetap berjalan walau Time.timeScale = 0.")]
    public bool useUnscaledTime = false;

    [Header("Preview (tanpa Play)")]
    [Tooltip("Ubah angka ini di Inspector untuk melihat tiap frame di Scene/Game view.")]
    [Min(0)] public int previewFrame = 0;

    private SpriteRenderer spriteRenderer;
    private Image uiImage;
    private int currentFrame;
    private float timer;
    private bool isPlaying;

    private void Awake()
    {
        CacheComponents();

        if (Application.isPlaying && spriteRenderer == null && uiImage == null)
        {
            Debug.LogError("[player_idle_sprite] Butuh SpriteRenderer atau UI Image.", this);
            enabled = false;
        }
    }

    private void Start()
    {
        if (!Application.isPlaying) return;

        if (frames == null || frames.Length == 0)
        {
            Debug.LogError("[player_idle_sprite] Frames kosong. Isi Sprite Sheet di Inspector " +
                           "(pastikan PNG sudah di-slice: Sprite Mode = Multiple).", this);
            return;
        }

        ShowFrame(0);
        isPlaying = playOnStart;
    }

    private void Update()
    {
        // Di edit mode tidak dianimasikan, hanya preview manual
        if (!Application.isPlaying) return;
        if (!isPlaying || frames == null || frames.Length <= 1) return;

        timer += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

        while (timer >= frameDelay)
        {
            timer -= frameDelay;
            currentFrame++;

            if (currentFrame >= frames.Length)
            {
                if (loop)
                {
                    currentFrame = 0;
                }
                else
                {
                    currentFrame = frames.Length - 1;
                    isPlaying = false;
                    ShowFrame(currentFrame);
                    return;
                }
            }

            ShowFrame(currentFrame);
        }
    }

    private void CacheComponents()
    {
        if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        if (uiImage == null) uiImage = GetComponent<Image>();
    }

    private void ShowFrame(int index)
    {
        if (frames == null || frames.Length == 0) return;

        index = Mathf.Clamp(index, 0, frames.Length - 1);
        currentFrame = index;

        CacheComponents();
        Sprite s = frames[index];

        if (spriteRenderer != null) spriteRenderer.sprite = s;
        if (uiImage != null) uiImage.sprite = s;
    }

    // ===== Kontrol dari script lain =====

    public void Play() => isPlaying = true;
    public void Pause() => isPlaying = false;

    public void Stop()
    {
        isPlaying = false;
        timer = 0f;
        ShowFrame(0);
    }

    public void Restart()
    {
        timer = 0f;
        ShowFrame(0);
        isPlaying = true;
    }

    // ===== Editor: isi frames otomatis + preview =====

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (frameDelay < 0.01f) frameDelay = 0.01f;

        // Isi ulang frames kalau Sprite Sheet diganti / frames masih kosong
        if (spriteSheet != null && (frames == null || frames.Length == 0 || FramesNotFromSheet()))
        {
            LoadFramesFromSheet();
        }

        if (frames != null && frames.Length > 0)
        {
            previewFrame = Mathf.Clamp(previewFrame, 0, frames.Length - 1);
            if (!Application.isPlaying) ShowFrame(previewFrame);
        }
    }

    /// <summary>True kalau sprite di frames bukan berasal dari spriteSheet saat ini.</summary>
    private bool FramesNotFromSheet()
    {
        string path = UnityEditor.AssetDatabase.GetAssetPath(spriteSheet);
        if (string.IsNullOrEmpty(path)) return false;

        foreach (Sprite s in frames)
        {
            if (s == null || UnityEditor.AssetDatabase.GetAssetPath(s) != path) return true;
        }
        return false;
    }

    [ContextMenu("Muat Ulang Frames dari Sprite Sheet")]
    private void LoadFramesFromSheet()
    {
        if (spriteSheet == null)
        {
            Debug.LogWarning("[player_idle_sprite] Isi dulu field Sprite Sheet.", this);
            return;
        }

        string path = UnityEditor.AssetDatabase.GetAssetPath(spriteSheet);

        // Ambil semua sprite hasil slice, urutkan berdasarkan angka di akhir nama (_0, _1, ...)
        Sprite[] loaded = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(s =>
            {
                int i = s.name.LastIndexOf('_');
                return (i >= 0 && int.TryParse(s.name.Substring(i + 1), out int n)) ? n : 0;
            })
            .ToArray();

        if (loaded.Length == 0)
        {
            Debug.LogWarning($"[player_idle_sprite] Tidak ada sprite di {spriteSheet.name}. " +
                             "Pastikan Sprite Mode = Multiple dan sudah di-Slice + Apply.", this);
            return;
        }

        frames = loaded;
        previewFrame = 0;
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[player_idle_sprite] {frames.Length} frame terisi dari {spriteSheet.name}.", this);
    }

    [ContextMenu("Preview Frame Berikutnya")]
    private void PreviewNext()
    {
        if (frames == null || frames.Length == 0) return;
        previewFrame = (previewFrame + 1) % frames.Length;
        ShowFrame(previewFrame);
    }
#else
    private void OnValidate()
    {
        if (frameDelay < 0.01f) frameDelay = 0.01f;
    }
#endif
}