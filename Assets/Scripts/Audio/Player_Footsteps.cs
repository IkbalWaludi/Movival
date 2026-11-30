using UnityEngine;

/// <summary>
/// SFX langkah kaki, dipicu frame animasi lari dari Player_Movement.OnRunFrame.
/// Pasang di GameObject yang sama dengan Player_Movement.
///
/// Tiap pemicu memutar SATU klip acak (tidak sama dua kali berturut-turut)
/// dengan variasi pitch dan volume kecil.
/// Saat player berhenti, satu langkah tambahan diputar (kaki terakhir menapak).
/// </summary>
[RequireComponent(typeof(Player_Movement))]
public class Player_Footsteps : MonoBehaviour
{
    [Header("Klip")]
    [Tooltip("4-6 variasi, masing-masing berisi SATU langkah.")]
    public AudioClip[] clips;

    [Header("Pemicu")]
    [Tooltip("Index frame (mulai dari 0) saat kaki menapak. Frame ke-3 dan ke-6 = 2 dan 5.")]
    public int[] footstepFrames = { 2, 5 };

    [Header("Berhenti")]
    [Tooltip("Putar satu langkah tambahan saat player berhenti berlari.")]
    public bool playOnStop = true;
    [Tooltip("Pengali volume untuk langkah saat berhenti (lebih pelan = lebih natural).")]
    [Range(0f, 1f)] public float stopVolumeMultiplier = 0.7f;
    [Tooltip("Jeda setelah berhenti sebelum langkah terakhir berbunyi (detik).")]
    [Min(0f)] public float stopStepDelay = 0.05f;
    [Tooltip("Player harus berlari minimal selama ini (detik) supaya langkah berhenti berbunyi. " +
             "Mencegah bunyi saat hanya menekan tombol sekilas.")]
    [Min(0f)] public float minRunTimeForStopStep = 0.15f;

    [Header("Suara")]
    [Range(0f, 1f)] public float volume = 0.8f;
    [Tooltip("Volume diacak turun sebesar 0..nilai ini.")]
    [Range(0f, 0.5f)] public float volumeVariation = 0.15f;
    public Vector2 pitchRange = new Vector2(0.92f, 1.08f);
    [Tooltip("Batas jarak minimal antar langkah (detik), mencegah bunyi dobel.")]
    [Min(0f)] public float minInterval = 0.05f;

    private Player_Movement movement;
    private int lastClip = -1;
    private float lastTime = -10f;

    private bool wasMoving;
    private float runTime;
    private float stopTimer = -1f;

    private void Awake()
    {
        movement = GetComponent<Player_Movement>();
    }

    private void OnEnable()
    {
        if (movement != null) movement.OnRunFrame += HandleRunFrame;
        wasMoving = false;
        runTime = 0f;
        stopTimer = -1f;
    }

    private void OnDisable()
    {
        if (movement != null) movement.OnRunFrame -= HandleRunFrame;
    }

    private void Update()
    {
        if (movement == null) return;

        bool moving = movement.IsMoving;

        if (moving)
        {
            runTime += Time.deltaTime;
            stopTimer = -1f; // jalan lagi sebelum langkah berhenti berbunyi: batalkan
        }
        else
        {
            // Baru saja berhenti setelah berlari cukup lama
            if (wasMoving && playOnStop && runTime >= minRunTimeForStopStep)
                stopTimer = stopStepDelay;

            runTime = 0f;
        }

        if (stopTimer >= 0f)
        {
            stopTimer -= Time.deltaTime;
            if (stopTimer <= 0f)
            {
                stopTimer = -1f;
                PlayStep(stopVolumeMultiplier);
            }
        }

        wasMoving = moving;
    }

    private void HandleRunFrame(int frame)
    {
        if (footstepFrames == null) return;

        bool hit = false;
        for (int i = 0; i < footstepFrames.Length; i++)
        {
            if (footstepFrames[i] == frame) { hit = true; break; }
        }
        if (!hit) return;

        PlayStep();
    }

    public void PlayStep(float volumeMultiplier = 1f)
    {
        if (clips == null || clips.Length == 0) return;
        if (Time.time - lastTime < minInterval) return;
        lastTime = Time.time;

        int idx = Random.Range(0, clips.Length);
        if (clips.Length > 1 && idx == lastClip) idx = (idx + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
        lastClip = idx;

        float v = volume * volumeMultiplier * (1f - Random.Range(0f, volumeVariation));
        float p = Random.Range(pitchRange.x, pitchRange.y);

        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(clips[idx], v, p);
        else
            AudioSource.PlayClipAtPoint(clips[idx], transform.position, v); // cadangan kalau belum ada Audio_Manager
    }
}