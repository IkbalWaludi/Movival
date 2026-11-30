using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// Semua VFX serangan (versi Unity dari EnemyFX + DashAimClient Roblox) dalam satu komponen.
/// Pasang di satu GameObject di scene (mis. "Combat_Fx"). Tidak mengubah Player_Combat / Monkey_Combat:
///  - Dash: dideteksi dari IsDashing (afterimage trail + debu saat mulai + zoom-out kamera).
///  - Hit : berlangganan Player_Combat.Hit dan Monkey_Combat.Stunned
///          (sprite sheet hit, angka damage melayang, bouncy zombie, zoom punch, SFX, efek hancur).
/// </summary>
public class Combat_Fx : MonoBehaviour
{
    [Serializable]
    public class SheetAnim
    {
        [Tooltip("PNG sheet yang sudah di-slice (Sprite Mode Multiple). Frames terisi otomatis (urut _0, _1, ...).")]
        public Texture2D sheet;
        public Sprite[] frames;
        [Min(1f)] public float fps = 16f;
        [Tooltip("Ukuran tampil di dunia (unit). 1 unit = 1 tile.")]
        [Min(0.05f)] public float size = 1.2f;
        public Vector2 offset = new Vector2(0f, 0.5f);
        public bool randomRotate = true;
        [Min(0f)] public float fadeTime = 0.1f;
        public bool HasFrames => frames != null && frames.Length > 0;

#if UNITY_EDITOR
        public void Load()
        {
            if (sheet == null) return;
            string path = UnityEditor.AssetDatabase.GetAssetPath(sheet);
            if (HasFrames && frames.All(s => s != null && UnityEditor.AssetDatabase.GetAssetPath(s) == path)) return;
            var loaded = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                .OrderBy(s => { int i = s.name.LastIndexOf('_'); return (i >= 0 && int.TryParse(s.name.Substring(i + 1), out int n)) ? n : 0; })
                .ToArray();
            if (loaded.Length > 0) frames = loaded;
        }
#endif
    }

    [Header("Sumber")]
    public Player_Combat player;
    public Monkey_Combat monkey;
    [Tooltip("Kosong = Camera.main.")]
    public Camera cam;
    [Tooltip("Sorting tambahan di atas SpriteRenderer target.")]
    public int sortingOffset = 5;

    [Header("Dash: afterimage (pengganti Trail kaki)")]
    public bool dashGhosts = true;
    [Min(0.01f)] public float ghostInterval = 0.03f;
    [Min(0.05f)] public float ghostLife = 0.25f;
    public Color playerGhostColor = new Color(0.47f, 0.78f, 1f, 0.55f);
    public Color monkeyGhostColor = new Color(1f, 0.85f, 0.4f, 0.55f);

    [Header("Dash: debu saat mulai")]
    [Min(0)] public int dashDustCount = 8;
    public Color dustColor = new Color(0.9f, 0.94f, 1f, 0.7f);
    [Min(0.05f)] public float dustSize = 0.35f;
    [Min(0.05f)] public float dustLife = 0.4f;

    [Header("Kamera (pengganti FOV boost)")]
    [Tooltip("Orthographic size bertambah saat player dash (zoom out sedikit).")]
    public float dashZoomOut = 0.35f;
    [Tooltip("Orthographic size berkurang sesaat saat hit (zoom punch).")]
    public float hitZoomPunch = 0.18f;
    [Min(0.1f)] public float punchRecoverSpeed = 1.2f;
    [Min(0.01f)] public float zoomSmooth = 0.1f;

    [Header("Efek hit: sprite sheet")]
    public SheetAnim hitAnim = new SheetAnim { fps = 16f, size = 1.2f };
    [Header("Efek hancur (zombie mati): sprite sheet")]
    public SheetAnim destroyAnim = new SheetAnim { fps = 16f, size = 2.2f };

    [Header("Efek hit: percikan pixel")]
    [Min(0)] public int hitSparkCount = 8;
    public Color sparkColor = new Color(1f, 0.85f, 0.5f, 1f);
    [Min(0.01f)] public float sparkSize = 0.08f;
    [Min(0.1f)] public float sparkSpeed = 3f;

    [Header("Angka damage")]
    public bool showDamageNumber = true;
    public Color damageColor = new Color(1f, 0.35f, 0.27f, 1f);
    public Color stunnedDamageColor = new Color(1f, 0.85f, 0.2f, 1f);
    [Min(0.5f)] public float damageFontSize = 4f;
    [Min(0f)] public float damageRise = 0.9f;
    [Min(0.1f)] public float damageLife = 0.7f;
    [Tooltip("Damage yang ditampilkan untuk pukulan monyet (tidak terbaca dari event Stunned).")]
    public int monkeyDamageDisplay = 1;

    [Header("Bouncy zombie saat kena")]
    public bool bouncy = true;
    public float hitKick = 3.5f;
    public float springStiffness = 180f;
    public float springDamping = 10f;

    [Header("Audio (via Audio_Manager)")]
    public AudioClip dashSfx;
    public AudioClip hitSfx;
    public AudioClip destroySfx;
    [Range(0f, 1f)] public float sfxVolume = 0.9f;
    [Range(0f, 0.3f)] public float pitchVariation = 0.08f;

    // ---------- internal ----------
    class Tracker
    {
        public Func<bool> isDashing;
        public SpriteRenderer sr;
        public Color ghostColor;
        public bool was;
        public float nextGhost;
        public bool zoomsCamera;
    }

    class Spring { public Transform t; public Vector3 baseScale; public float x, v; }

    readonly List<Tracker> trackers = new List<Tracker>();
    readonly List<Spring> springs = new List<Spring>();
    static Sprite pixelSprite, circleSprite;

    float baseOrtho, zoomCur, zoomVel, punch;

    void Awake()
    {
        if (player == null) player = FindFirstObjectByType<Player_Combat>();
        if (monkey == null) monkey = FindFirstObjectByType<Monkey_Combat>();
        if (cam == null) cam = Camera.main;
    }

    void OnEnable()
    {
        if (player != null) player.Hit += OnPlayerHit;
        if (monkey != null) monkey.Stunned += OnMonkeyStunned;
    }

    void OnDisable()
    {
        if (player != null) player.Hit -= OnPlayerHit;
        if (monkey != null) monkey.Stunned -= OnMonkeyStunned;
    }

    void Start()
    {
        if (cam != null && cam.orthographic) baseOrtho = cam.orthographicSize;

        if (player != null)
            trackers.Add(new Tracker { isDashing = () => player.IsDashing, sr = player.GetComponentInChildren<SpriteRenderer>(),
                                       ghostColor = playerGhostColor, zoomsCamera = true });
        if (monkey != null)
            trackers.Add(new Tracker { isDashing = () => monkey.IsDashing, sr = monkey.GetComponentInChildren<SpriteRenderer>(),
                                       ghostColor = monkeyGhostColor });
    }

    // ================= UPDATE =================

    void Update()
    {
        float dt = Time.deltaTime;

        // dash
        foreach (var tr in trackers)
        {
            if (tr.sr == null) continue;
            bool d = tr.isDashing();
            if (d && !tr.was)
            {
                DashStart(tr);
            }
            if (d && dashGhosts && Time.time >= tr.nextGhost)
            {
                tr.nextGhost = Time.time + ghostInterval;
                StartCoroutine(Ghost(tr.sr, tr.ghostColor));
            }
            tr.was = d;
        }

        // spring bouncy
        for (int i = springs.Count - 1; i >= 0; i--)
        {
            Spring s = springs[i];
            if (s.t == null) { springs.RemoveAt(i); continue; }

            dt = Mathf.Min(dt, 1f / 30f);
            s.v += (-springStiffness * s.x - springDamping * s.v) * dt;
            s.x += s.v * dt;

            if (Mathf.Abs(s.x) < 0.002f && Mathf.Abs(s.v) < 0.02f)
            {
                s.t.localScale = s.baseScale;
                springs.RemoveAt(i);
                continue;
            }
            // squash & stretch: tinggi naik, lebar sedikit menyempit
            s.t.localScale = new Vector3(s.baseScale.x * (1f - s.x * 0.5f), s.baseScale.y * (1f + s.x), s.baseScale.z);
        }
    }

    void LateUpdate()
    {
        if (cam == null || !cam.orthographic || baseOrtho <= 0f) return;

        bool playerDashing = player != null && player.IsDashing;
        float target = playerDashing ? dashZoomOut : 0f;
        zoomCur = Mathf.SmoothDamp(zoomCur, target, ref zoomVel, zoomSmooth);
        punch = Mathf.MoveTowards(punch, 0f, punchRecoverSpeed * Time.deltaTime);

        cam.orthographicSize = Mathf.Max(0.5f, baseOrtho + zoomCur + punch);
    }

    // ================= DASH =================

    void DashStart(Tracker tr)
    {
        PlaySfx(dashSfx);
        Vector3 feet = tr.sr.transform.position;
        Burst(feet, dustColor, dashDustCount, 1.2f, dustSize, dustLife, true, tr.sr);
    }

    IEnumerator Ghost(SpriteRenderer src, Color color)
    {
        if (src == null || src.sprite == null) yield break;

        var go = new GameObject("Dash_Ghost");
        go.transform.position = src.transform.position;
        go.transform.rotation = src.transform.rotation;
        go.transform.localScale = src.transform.lossyScale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = src.sprite;
        sr.flipX = src.flipX;
        sr.flipY = src.flipY;
        sr.sortingLayerID = src.sortingLayerID;
        sr.sortingOrder = src.sortingOrder - 1;
        sr.color = color;

        float t = 0f;
        while (t < ghostLife)
        {
            t += Time.deltaTime;
            var c = color; c.a = color.a * (1f - t / ghostLife);
            sr.color = c;
            yield return null;
        }
        Destroy(go);
    }

    // ================= HIT =================

    void OnPlayerHit(Zombie_Health z, int damage)
    {
        bool combo = damage > player.normalDamage;
        HitFx(z, damage, combo);
    }

    void OnMonkeyStunned(Zombie_Health z)
    {
        HitFx(z, monkeyDamageDisplay, false);
    }

    void HitFx(Zombie_Health z, int damage, bool combo)
    {
        if (z == null) return;

        SpriteRenderer zsr = z.GetComponentInChildren<SpriteRenderer>();
        int layer = zsr != null ? zsr.sortingLayerID : 0;
        int order = zsr != null ? zsr.sortingOrder + sortingOffset : sortingOffset;
        Vector3 pos = z.transform.position;

        PlayAnim(hitAnim, pos, layer, order);
        Burst(pos + (Vector3)hitAnim.offset, sparkColor, hitSparkCount, sparkSpeed, sparkSize, 0.3f, false, zsr);
        if (showDamageNumber) StartCoroutine(DamageNumber(pos, damage, combo ? stunnedDamageColor : damageColor, layer, order + 1));
        PlaySfx(hitSfx);
        punch -= hitZoomPunch;
        punch = Mathf.Max(punch, -hitZoomPunch * 1.5f);

        if (z.IsDead)
        {
            PlayAnim(destroyAnim, pos, layer, order + 1);
            PlaySfx(destroySfx);
        }
        else if (bouncy)
        {
            Kick(z.transform, hitKick);
        }
    }

    void Kick(Transform t, float impulse)
    {
        Spring s = springs.Find(x => x.t == t);
        if (s == null)
        {
            s = new Spring { t = t, baseScale = t.localScale };
            springs.Add(s);
        }
        s.v += impulse;
    }

    // ================= SPRITE SHEET & ANGKA =================

    void PlayAnim(SheetAnim a, Vector3 pos, int layerId, int order)
    {
        if (a == null || !a.HasFrames) return;
        StartCoroutine(AnimRoutine(a, pos, layerId, order));
    }

    IEnumerator AnimRoutine(SheetAnim a, Vector3 pos, int layerId, int order)
    {
        var go = new GameObject("Fx_Sheet");
        go.transform.position = pos + (Vector3)a.offset;
        if (a.randomRotate) go.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerID = layerId;
        sr.sortingOrder = order;

        float frameTime = 1f / a.fps;
        for (int i = 0; i < a.frames.Length; i++)
        {
            sr.sprite = a.frames[i];
            // skala supaya sisi terpanjang frame = a.size unit
            Vector2 sz = sr.sprite.bounds.size;
            float m = Mathf.Max(sz.x, sz.y);
            go.transform.localScale = Vector3.one * (m > 0f ? a.size / m : 1f);
            yield return new WaitForSeconds(frameTime);
        }

        float t = 0f;
        while (t < a.fadeTime)
        {
            t += Time.deltaTime;
            var c = sr.color; c.a = 1f - t / Mathf.Max(0.01f, a.fadeTime);
            sr.color = c;
            yield return null;
        }
        Destroy(go);
    }

    IEnumerator DamageNumber(Vector3 pos, int damage, Color color, int layerId, int order)
    {
        var go = new GameObject("Fx_Damage");
        Vector3 start = pos + new Vector3(UnityEngine.Random.Range(-0.2f, 0.2f), 1.3f, 0f);
        go.transform.position = start;

        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = "-" + damage;
        tmp.fontSize = damageFontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.outlineWidth = 0.25f;
        tmp.outlineColor = Color.black;
        var mr = tmp.GetComponent<MeshRenderer>();
        mr.sortingLayerID = layerId;
        mr.sortingOrder = order;

        float t = 0f;
        while (t < damageLife)
        {
            t += Time.deltaTime;
            float k = t / damageLife;
            go.transform.position = start + Vector3.up * (damageRise * (1f - (1f - k) * (1f - k))); // ease out
            var c = color; c.a = 1f - k * k;
            tmp.color = c;
            yield return null;
        }
        Destroy(go);
    }

    // ================= PARTIKEL KODE =================

    void Burst(Vector3 origin, Color color, int count, float speed, float size, float life, bool soft, SpriteRenderer layerSrc)
    {
        int layer = layerSrc != null ? layerSrc.sortingLayerID : 0;
        int order = layerSrc != null ? layerSrc.sortingOrder + sortingOffset - 1 : 0;
        for (int i = 0; i < count; i++) StartCoroutine(Particle(origin, color, speed, size, life, soft, layer, order));
    }

    IEnumerator Particle(Vector3 origin, Color color, float speed, float size, float life, bool soft, int layerId, int order)
    {
        var go = new GameObject("Fx_Particle");
        go.transform.position = origin;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = soft ? CircleSprite() : PixelSprite();
        sr.sortingLayerID = layerId;
        sr.sortingOrder = order;
        sr.color = color;

        float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        Vector2 vel = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.6f) * UnityEngine.Random.Range(0.4f, 1f) * speed;
        float s0 = size * UnityEngine.Random.Range(0.7f, 1.2f);

        float t = 0f;
        while (t < life)
        {
            t += Time.deltaTime;
            float k = t / life;
            vel *= 1f - Mathf.Min(1f, 4f * Time.deltaTime); // drag
            go.transform.position += (Vector3)(vel * Time.deltaTime);
            go.transform.localScale = Vector3.one * (soft ? Mathf.Lerp(s0 * 0.5f, s0 * 1.4f, k) : s0 * (1f - k * 0.5f));
            var c = color; c.a = color.a * (1f - k);
            sr.color = c;
            yield return null;
        }
        Destroy(go);
    }

    static Sprite PixelSprite()
    {
        if (pixelSprite != null) return pixelSprite;
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white); tex.Apply();
        pixelSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return pixelSprite;
    }

    static Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;
        const int size = 16;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                tex.SetPixel(x, y, dx * dx + dy * dy <= r * r ? Color.white : Color.clear);
            }
        tex.Apply();
        circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return circleSprite;
    }

    // ================= AUDIO =================

    void PlaySfx(AudioClip clip)
    {
        if (clip == null) return;
        float pitch = 1f + UnityEngine.Random.Range(-pitchVariation, pitchVariation);
        if (Audio_Manager.Instance != null) Audio_Manager.Instance.PlaySFX(clip, sfxVolume, pitch);
        else AudioSource.PlayClipAtPoint(clip, cam != null ? cam.transform.position : Vector3.zero, sfxVolume);
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        hitAnim?.Load();
        destroyAnim?.Load();
    }
#endif
}