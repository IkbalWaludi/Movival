using UnityEngine;
using UnityEngine.UI;

public class player_idle_sprite : MonoBehaviour
{
    [Header("Frames (drag 7 sprite hasil slice)")]
    public Sprite[] frames;

    [Header("Animasi")]
    [Tooltip("Delay antar frame dalam detik. Contoh: 0.1 = 10 FPS.")]
    [Min(0.01f)] public float frameDelay = 0.1f;
    public bool loop = true;
    public bool playOnStart = true;
    public bool useUnscaledTime = false;

    private SpriteRenderer spriteRenderer;
    private Image uiImage;
    private int currentFrame;
    private float timer;
    private bool isPlaying;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        uiImage = GetComponent<Image>();

        if (spriteRenderer == null && uiImage == null)
        {
            Debug.LogError("[player_idle_sprite] Butuh SpriteRenderer atau UI Image.", this);
            enabled = false;
        }
    }

    private void Start()
    {
        if (frames == null || frames.Length == 0) return;
        ShowFrame(0);
        isPlaying = playOnStart;
    }

    private void Update()
    {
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

    private void ShowFrame(int index)
    {
        currentFrame = index;
        Sprite s = frames[index];

        if (spriteRenderer != null) spriteRenderer.sprite = s;
        if (uiImage != null) uiImage.sprite = s;
    }

    public void Play() => isPlaying = true;
    public void Pause() => isPlaying = false;

    public void Stop()
    {
        isPlaying = false;
        timer = 0f;
        if (frames != null && frames.Length > 0) ShowFrame(0);
    }

    public void Restart()
    {
        timer = 0f;
        if (frames != null && frames.Length > 0) ShowFrame(0);
        isPlaying = true;
    }

    private void OnValidate()
    {
        if (frameDelay < 0.01f) frameDelay = 0.01f;
    }
}