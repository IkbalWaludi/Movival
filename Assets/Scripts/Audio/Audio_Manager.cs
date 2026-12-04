using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Pusat audio: volume Master / Music / SFX (tersimpan di PlayerPrefs), musik dengan fade,
/// dan kolam AudioSource untuk SFX (banyak suara sekaligus tanpa saling potong).
///
/// Dua mode:
/// 1) Pakai AudioMixer (disarankan): isi "Mixer", "Music Group", "SFX Group", dan nama parameter
///    yang di-Expose (MasterVol, MusicVol, SFXVol). Volume diubah dalam dB (skala logaritmik).
/// 2) Tanpa AudioMixer: Master lewat AudioListener.volume, Music dan SFX dikalikan di script.
///
/// Pasang di GameObject root di scene pertama. Script lain cukup memanggil
/// Audio_Manager.Instance.PlaySFX(clip) dan Audio_Manager.Instance.PlayMusic(clip).
/// </summary>
public class Audio_Manager : MonoBehaviour
{
    public static Audio_Manager Instance { get; private set; }
    private AudioClip targetClip;   // musik yang sedang dituju (termasuk yang masih fade)

    [Header("Mixer (disarankan)")]
    public AudioMixer mixer;
    public AudioMixerGroup musicGroup;
    public AudioMixerGroup sfxGroup;
    [Tooltip("Nama parameter yang di-Expose di AudioMixer (klik kanan Volume > Expose).")]
    public string masterParam = "MasterVol";
    public string musicParam = "MusicVol";
    public string sfxParam = "SFXVol";

    [Header("Volume Awal (dipakai kalau belum pernah disimpan)")]
    [Range(0f, 1f)] public float defaultMaster = 1f;
    [Range(0f, 1f)] public float defaultMusic = 0.7f;
    [Range(0f, 1f)] public float defaultSfx = 1f;

    [Header("Musik")]
    public AudioClip startMusic;
    [Min(0f)] public float musicFadeTime = 1f;

    [Header("SFX")]
    [Range(4, 32)] public int sfxVoices = 16;
    [Tooltip("Bunyi pendek yang diputar saat slider SFX digeser, supaya terdengar contoh volumenya.")]
    public AudioClip uiPreviewClip;

    // ===== Info dari luar =====
    public float Master => volMaster;
    public float Music => volMusic;
    public float Sfx => volSfx;
    public event Action VolumesChanged;

    private const string KeyMaster = "vol_master";
    private const string KeyMusic = "vol_music";
    private const string KeySfx = "vol_sfx";

    private float volMaster, volMusic, volSfx;
    private AudioSource musicSource;
    private AudioSource[] pool;
    private int nextVoice;
    private float musicFade01 = 1f;
    private Coroutine musicRoutine;
    private float lastPreview = -10f;
    private bool warnedMixer;

    private bool UseMixer => mixer != null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (transform.parent == null) DontDestroyOnLoad(gameObject);

        volMaster = PlayerPrefs.GetFloat(KeyMaster, defaultMaster);
        volMusic = PlayerPrefs.GetFloat(KeyMusic, defaultMusic);
        volSfx = PlayerPrefs.GetFloat(KeySfx, defaultSfx);

        musicSource = CreateSource("Music", musicGroup);
        musicSource.loop = true;

        pool = new AudioSource[Mathf.Max(4, sfxVoices)];
        for (int i = 0; i < pool.Length; i++)
            pool[i] = CreateSource("SFX_" + i, sfxGroup);

        ApplyAll();
    }

    private void Start()
    {
        // SetFloat di AudioMixer paling andal setelah Awake, jadi terapkan lagi di sini.
        ApplyAll();
        if (startMusic != null) PlayMusic(startMusic, 0f);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SaveSettings();
            Instance = null;
        }
    }

    private void OnApplicationPause(bool paused) { if (paused) SaveSettings(); }
    private void OnApplicationQuit() { SaveSettings(); }

    private AudioSource CreateSource(string n, AudioMixerGroup group)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 0f; // 2D
        s.outputAudioMixerGroup = group;
        return s;
    }

    // ===== Volume =====

    public void SetMaster(float v)
    {
        volMaster = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyMaster, volMaster);
        ApplyAll();
        VolumesChanged?.Invoke();
    }

    public void SetMusic(float v)
    {
        volMusic = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyMusic, volMusic);
        ApplyAll();
        VolumesChanged?.Invoke();
    }

    public void SetSfx(float v)
    {
        volSfx = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeySfx, volSfx);
        ApplyAll();
        VolumesChanged?.Invoke();
    }

    public void SaveSettings()
    {
        PlayerPrefs.Save();
    }

    private static float ToDb(float linear)
    {
        return linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
    }

    private void ApplyAll()
    {
        if (UseMixer)
        {
            AudioListener.volume = 1f;
            bool ok = mixer.SetFloat(masterParam, ToDb(volMaster))
                    & mixer.SetFloat(musicParam, ToDb(volMusic))
                    & mixer.SetFloat(sfxParam, ToDb(volSfx));

            if (!ok && !warnedMixer)
            {
                warnedMixer = true;
                Debug.LogWarning("[Audio_Manager] Parameter mixer tidak ditemukan. Pastikan MasterVol, MusicVol, " +
                                 "SFXVol sudah di-Expose dan namanya sama dengan di Inspector.", this);
            }
        }
        else
        {
            AudioListener.volume = volMaster;
        }

        ApplyMusicVolume();
    }

    private void ApplyMusicVolume()
    {
        if (musicSource == null) return;
        musicSource.volume = musicFade01 * (UseMixer ? 1f : volMusic);
    }

    // ===== SFX =====

    /// <summary>Putar SFX 2D. Volume dan pitch relatif terhadap pengaturan pemain.</summary>
    public void PlaySFX(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || pool == null) return;

        AudioSource s = GetVoice();
        s.Stop();
        s.clip = clip;
        s.pitch = pitch;
        s.volume = Mathf.Clamp01(volume) * (UseMixer ? 1f : volSfx);
        s.Play();
    }

    /// <summary>Bunyi contoh untuk slider SFX (dibatasi supaya tidak spam saat slider digeser).</summary>
    public void PlayPreview()
    {
        if (uiPreviewClip == null) return;
        if (Time.unscaledTime - lastPreview < 0.12f) return;
        lastPreview = Time.unscaledTime;
        PlaySFX(uiPreviewClip);
    }

    private AudioSource GetVoice()
    {
        for (int i = 0; i < pool.Length; i++)
        {
            int idx = (nextVoice + i) % pool.Length;
            if (!pool[idx].isPlaying)
            {
                nextVoice = (idx + 1) % pool.Length;
                return pool[idx];
            }
        }

        // Semua sibuk: pakai yang paling lama berputar (round-robin)
        AudioSource s = pool[nextVoice];
        nextVoice = (nextVoice + 1) % pool.Length;
        return s;
    }

    // ===== Musik =====

    /// <summary>Ganti musik dengan fade. fade &lt; 0 = pakai Music Fade Time.</summary>
    public void PlayMusic(AudioClip clip, float fade = -1f)
    {
        if (musicSource == null) return;
        if (clip != null && clip == targetClip && (musicSource.isPlaying || musicRoutine != null)) return;
        targetClip = clip;

        if (fade < 0f) fade = musicFadeTime;
        if (musicRoutine != null) StopCoroutine(musicRoutine);
        musicRoutine = StartCoroutine(SwitchMusic(clip, fade));
    }

    public void StopMusic(float fade = -1f)
    {
        PlayMusic(null, fade);
    }

    private IEnumerator SwitchMusic(AudioClip clip, float fade)
    {
        float dur = Mathf.Max(fade, 0.01f);
        float t;

        // Fade out musik lama
        if (musicSource.isPlaying && fade > 0f)
        {
            float start = musicFade01;
            t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                musicFade01 = Mathf.Lerp(start, 0f, t / dur);
                ApplyMusicVolume();
                yield return null;
            }
        }

        musicSource.Stop();
        musicFade01 = 0f;
        ApplyMusicVolume();

        if (clip == null)
        {
            musicSource.clip = null;
            musicRoutine = null;
            yield break;
        }

        musicSource.clip = clip;
        musicSource.Play();

        // Fade in musik baru
        t = 0f;
        while (t < dur)
        {
            t += fade > 0f ? Time.unscaledDeltaTime : dur;
            musicFade01 = Mathf.Lerp(0f, 1f, t / dur);
            ApplyMusicVolume();
            yield return null;
        }

        musicFade01 = 1f;
        ApplyMusicVolume();
        musicRoutine = null;
    }
}