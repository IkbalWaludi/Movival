using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Semua VFX serangan dalam satu komponen. Pasang di satu GameObject di scene (mis. "Combat_Fx").
/// Tidak mengubah Player_Combat / Monkey_Combat.
///
/// Empat jenis hit, masing-masing punya VFX/SFX sendiri:
///  1. Player Basic : player memukul zombie biasa                (Player_Combat.Hit, damage <= Normal Damage)
///  2. Player Stun  : player memukul zombie yang sedang stun     (Player_Combat.Hit, damage >  Normal Damage) = "combo"
///  3. Monkey Basic : serangan biasa monyet                      (slot disiapkan; menunggu event Hit di Monkey_Combat)
///  4. Monkey Stun  : monyet memukul kepala + men-stun zombie    (Monkey_Combat.Stunned)
///
/// Saat zombie mati TIDAK ada VFX/SFX hancur khusus lagi: yang tampil adalah VFX hit sesuai jenis serangan
/// yang membunuhnya (Basic / Stun).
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

    [Header("Dash: afterimage (tidak aktif sejak lompat, dibiarkan untuk kompatibilitas)")]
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

    [Header("Kamera")]
    [Tooltip("Orthographic size bertambah saat player dash (zoom out sedikit).")]
    public float dashZoomOut = 0.35f;
    [Tooltip("Zoom punch kamera saat hit Basic (player maupun monyet) dan Monkey Stun.")]
    public float hitZoomPunch = 0.18f;
    [Tooltip("Kalau MATI: Player Stun (memukul zombie stun) tidak menggerakkan kamera sama sekali.")]
    public bool enableStunAttackZoom = false;
    [Tooltip("Zoom punch kamera untuk Player Stun. Hanya dipakai kalau Enable Stun Attack Zoom aktif.")]
    [FormerlySerializedAs("comboZoomPunch")]
    public float stunAttackZoomPunch = 0.3f;
    [Min(0.1f)] public float punchRecoverSpeed = 1.2f;
    [Min(0.01f)] public float zoomSmooth = 0.1f;

    // ---------------- 1. PLAYER BASIC ----------------
    [Header("1. Player Basic (player memukul zombie biasa)")]
    public SheetAnim hitAnim = new SheetAnim { fps = 16f, size = 1.2f };
    public Color sparkColor = new Color(1f, 0.85f, 0.5f, 1f);
    [Min(0)] public int hitSparkCount = 8;

    // ---------------- 2. PLAYER STUN ATTACK ----------------
    [Header("2. Player Stun Attack (player memukul zombie yang sedang stun)")]
    [Tooltip("Sprite sheet khusus. Kosong = pakai Hit Anim (Player Basic).")]
    public SheetAnim comboAnim = new SheetAnim { fps = 18f, size = 1.8f };
    public Color comboSparkColor = new Color(1f, 0.3f, 0.2f, 1f);
    [Min(0)] public int comboSparkCount = 16;
    [Tooltip("Pengali ukuran angka damage.")]
    [Min(0.5f)] public float comboDamageScale = 1.5f;
    [Tooltip("Pengali dorongan bouncy zombie.")]
    [Min(0f)] public float comboKickMultiplier = 1.6f;

    // ---------------- 3. MONKEY BASIC ----------------
    [Header("3. Monkey Basic (serangan biasa monyet)")]
    [Tooltip("Sprite sheet khusus. Kosong = pakai Hit Anim (Player Basic).")]
    public SheetAnim monkeyBasicAnim = new SheetAnim { fps = 16f, size = 1.0f };
    public Color monkeyBasicSparkColor = new Color(1f, 0.75f, 0.3f, 1f);
    [Tooltip("Damage yang ditampilkan untuk serangan biasa monyet.")]
    public int monkeyBasicDamageDisplay = 1;

    // ---------------- 4. MONKEY STUN ----------------
    [Header("4. Monkey Stun (monyet memukul kepala dan men-stun)")]
    [Tooltip("Sprite sheet khusus. Kosong = pakai Hit Anim (Player Basic).")]
    [FormerlySerializedAs("stunAnim")]
    public SheetAnim monkeyStunAnim = new SheetAnim { fps = 16f, size = 1.2f };
    [FormerlySerializedAs("stunSparkColor")]
    public Color monkeyStunSparkColor = new Color(0.55f, 0.85f, 1f, 1f);
    [Tooltip("Damage yang ditampilkan untuk pukulan stun monyet (tidak terbaca dari event Stunned).")]
    [FormerlySerializedAs("monkeyDamageDisplay")]
    public int monkeyStunDamageDisplay = 1;

    [Header("Percikan pixel (umum)")]
    [Min(0.01f)] public float sparkSize = 0.08f;
    [Min(0.1f)] public float sparkSpeed = 3f;

    [Header("Angka damage")]
    public bool showDamageNumber = true;
    public Color damageColor = new Color(1f, 0.35f, 0.27f, 1f);
    public Color stunnedDamageColor = new Color(1f, 0.85f, 0.2f, 1f);
    [Min(0.5f)] public float damageFontSize = 4f;
    [Min(0f)] public float damageRise = 0.9f;
    [Min(0.1f)] public float damageLife = 0.7f;

    [Header("Bouncy zombie saat kena (hanya kalau zombie masih hidup)")]
    public bool bouncy = true;
    public float hitKick = 3.5f;
    public float springStiffness = 180f;
    public float springDamping = 10f;

    [Header("Audio Player (via Audio_Manager)")]
    [Tooltip("Diputar saat player mulai melompat (event Player_Combat.Jumped).")]
    public AudioClip playerJumpSfx;
    [Tooltip("Diputar saat player mendarat (event Player_Combat.Landed).")]
    public AudioClip playerLandSfx;
    [Tooltip("Player Basic: pukulan player kena zombie biasa.")]
    [FormerlySerializedAs("hitSfx")]
    public AudioClip playerHitSfx;
    [Tooltip("Player Stun Attack: player memukul zombie stun. Kosong = pakai Player Hit Sfx.")]
    public AudioClip comboHitSfx;
    [Tooltip("Kalau aktif, Player Hit Sfx tetap ikut diputar bersama Combo Hit Sfx (bertumpuk).")]
    public bool comboAlsoPlaysHitSfx = false;

    [Header("Audio Monkey (via Audio_Manager)")]
    [Tooltip("Diputar saat monyet mulai melompat (event Monkey_Combat.Jumped).")]
    public AudioClip monkeyJumpSfx;
    [Tooltip("Diputar saat monyet mendarat (event Monkey_Combat.Landed).")]
    public AudioClip monkeyLandSfx;
    [Tooltip("Monkey Basic: serangan biasa monyet. Kosong = pakai Monkey Hit Sfx.")]
    public AudioClip monkeyBasicSfx;
    [Tooltip("Monkey Stun: monyet memukul kepala dan men-stun (event Monkey_Combat.Stunned).")]
    public AudioClip monkeyHitSfx;

    [Header("Audio Umum")]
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
        if (player != null)
        {
            player.Hit += OnPlayerHit;
            player.Jumped += OnPlayerJumped;
            player.Landed += OnPlayerLanded;
        }
        if (monkey != null)
        {
            monkey.Stunned += OnMonkeyStunned;
            monkey.Jumped += OnMonkeyJumped;
            monkey.Landed += OnMonkeyLanded;
        }
    }

    void OnDisable()
    {
        if (player != null)
        {
            player.Hit -= OnPlayerHit;
            player.Jumped -= OnPlayerJumped;
            player.Landed -= OnPlayerLanded;
        }
        if (monkey != null)
        {
            monkey.Stunned -= OnMonkeyStunned;
            monkey.Jumped -= OnMonkeyJumped;
            monkey.Landed -= OnMonkeyLanded;
        }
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

        // dash (sejak v3.5.0 IsDashing selalu false, jadi bagian ini tidak aktif)
        foreach (var tr in trackers)
        {
            if (tr.sr == null) continue;
            bool d = tr.isDashing();
            if (d && !tr.was) DashStart(tr);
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

    // ================= LOMPAT / MENDARAT =================

    void OnPlayerJumped() { PlaySfx(playerJumpSfx); }
    void OnPlayerLanded() { PlaySfx(playerLandSfx); }
    void OnMonkeyJumped() { PlaySfx(monkeyJumpSfx); }
    void OnMonkeyLanded() { PlaySfx(monkeyLandSfx); }

    // ================= HIT =================

    enum HitKind { PlayerBasic, PlayerStun, MonkeyBasic, MonkeyStun }

    // Gaya VFX/SFX yang sudah di-resolve untuk satu jenis hit.
    struct HitStyle
    {
        public SheetAnim anim;
        public Color spark;
        public int sparkCount;
        public float zoom;
        public Color dmgColor;
        public float dmgScale;
        public float kick;
        public int dmgDisplay; // < 0 = pakai damage dari event
    }

    void OnPlayerHit(Zombie_Health z, int damage)
    {
        // Player memukul zombie yang sedang stun -> damage lebih besar dari Normal Damage
        bool onStunned = damage > player.normalDamage;
        HitFx(z, damage, onStunned ? HitKind.PlayerStun : HitKind.PlayerBasic);
    }

    void OnMonkeyStunned(Zombie_Health z)
    {
        HitFx(z, monkeyStunDamageDisplay, HitKind.MonkeyStun);
    }

    /// <summary>
    /// Titik sambung serangan biasa monyet. Panggil dari event Monkey_Combat (mis. Hit) kalau sudah ada.
    /// </summary>
    public void PlayMonkeyBasicHit(Zombie_Health z)
    {
        HitFx(z, monkeyBasicDamageDisplay, HitKind.MonkeyBasic);
    }

    HitStyle GetStyle(HitKind kind)
    {
        switch (kind)
        {
            case HitKind.PlayerStun:
                return new HitStyle
                {
                    anim = (comboAnim != null && comboAnim.HasFrames) ? comboAnim : hitAnim,
                    spark = comboSparkColor,
                    sparkCount = comboSparkCount,
                    zoom = enableStunAttackZoom ? stunAttackZoomPunch : 0f,
                    dmgColor = stunnedDamageColor,
                    dmgScale = comboDamageScale,
                    kick = comboKickMultiplier,
                    dmgDisplay = -1
                };
            case HitKind.MonkeyBasic:
                return new HitStyle
                {
                    anim = (monkeyBasicAnim != null && monkeyBasicAnim.HasFrames) ? monkeyBasicAnim : hitAnim,
                    spark = monkeyBasicSparkColor,
                    sparkCount = hitSparkCount,
                    zoom = hitZoomPunch,
                    dmgColor = damageColor,
                    dmgScale = 1f,
                    kick = 1f,
                    dmgDisplay = monkeyBasicDamageDisplay
                };
            case HitKind.MonkeyStun:
                return new HitStyle
                {
                    anim = (monkeyStunAnim != null && monkeyStunAnim.HasFrames) ? monkeyStunAnim : hitAnim,
                    spark = monkeyStunSparkColor,
                    sparkCount = hitSparkCount,
                    zoom = hitZoomPunch,
                    dmgColor = damageColor,
                    dmgScale = 1f,
                    kick = 1f,
                    dmgDisplay = monkeyStunDamageDisplay
                };
            default: // PlayerBasic
                return new HitStyle
                {
                    anim = hitAnim,
                    spark = sparkColor,
                    sparkCount = hitSparkCount,
                    zoom = hitZoomPunch,
                    dmgColor = damageColor,
                    dmgScale = 1f,
                    kick = 1f,
                    dmgDisplay = -1
                };
        }
    }

    void HitFx(Zombie_Health z, int damage, HitKind kind)
    {
        if (z == null) return;

        HitStyle st = GetStyle(kind);
        if (st.dmgDisplay >= 0) damage = st.dmgDisplay;

        SpriteRenderer zsr = z.GetComponentInChildren<SpriteRenderer>();
        int layer = zsr != null ? zsr.sortingLayerID : 0;
        int order = zsr != null ? zsr.sortingOrder + sortingOffset : sortingOffset;
        Vector3 pos = z.transform.position;

        // VFX hit sesuai jenis serangan. Ini juga yang tampil kalau zombie mati (tanpa VFX hancur khusus).
        PlayAnim(st.anim, pos, layer, order);
        Burst(pos + (Vector3)st.anim.offset, st.spark, st.sparkCount, sparkSpeed, sparkSize, 0.3f, false, zsr);
        if (showDamageNumber)
            StartCoroutine(DamageNumber(pos, damage, st.dmgColor, layer, order + 1, st.dmgScale));

        PlayHitSfx(kind);

        if (st.zoom > 0f)
        {
            punch -= st.zoom;
            punch = Mathf.Max(punch, -st.zoom * 1.5f);
        }

        // Zombie mati: tidak ada VFX/SFX hancur tambahan dan tidak di-bouncy.
        if (!z.IsDead && bouncy)
            Kick(z.transform, hitKick * st.kick);
    }

    void PlayHitSfx(HitKind kind)
    {
        switch (kind)
        {
            case HitKind.PlayerStun:
                if (comboHitSfx != null)
                {
                    PlaySfx(comboHitSfx);
                    if (comboAlsoPlaysHitSfx) PlaySfx(playerHitSfx);
                }
                else PlaySfx(playerHitSfx);
                break;
            case HitKind.MonkeyBasic:
                PlaySfx(monkeyBasicSfx != null ? monkeyBasicSfx : monkeyHitSfx);
                break;
            case HitKind.MonkeyStun:
                PlaySfx(monkeyHitSfx);
                break;
            default:
                PlaySfx(playerHitSfx);
                break;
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

    IEnumerator DamageNumber(Vector3 pos, int damage, Color color, int layerId, int order, float scale)
    {
        var go = new GameObject("Fx_Damage");
        Vector3 start = pos + new Vector3(UnityEngine.Random.Range(-0.2f, 0.2f), 1.3f, 0f);
        go.transform.position = start;

        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = "-" + damage;
        tmp.fontSize = damageFontSize * scale;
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
        comboAnim?.Load();
        monkeyBasicAnim?.Load();
        monkeyStunAnim?.Load();
    }
#endif
}