using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// VFX bidikan (aim) saat kursor berada di zombie. Versi Unity dari reticle DashAimClient Roblox.
/// Satu komponen di scene (GameObject kosong "Combat_Aim_Fx"), tidak mengubah script lain.
///
/// Target yang ditampilkan SAMA dengan yang akan kena saat Klik Kiri: memakai Combat_Util.FindEnemy
/// dengan Target Range / Max Cursor Distance / Enemy Mask milik Player_Combat.
///
/// - Reticle: 4 sudut siku-siku berputar, cincin dalam yang "bernapas", titik tengah.
/// - Warna: hijau = dalam jangkauan, merah = terlalu jauh (kena kalau lebih dekat), putih sekilas saat pukulan mengenai.
/// - Animasi kunci: reticle mengecil dari besar + sedikit berputar + fade-in, plus suara klik.
/// - Pengganti Highlight Roblox: cincin elips di tanah (kaki zombie) yang ikut warna reticle.
/// - Label jarak di bawah reticle ("3.2 m" / "TOO FAR").
/// - Semua visual dibuat lewat kode (tanpa prefab / asset). Sorting = sprite zombie + Sorting Offset.
/// </summary>
[DefaultExecutionOrder(200)]   // setelah Y_Sort / Zombie_Health.LateUpdate supaya sorting mengikuti
public class Combat_Aim_Fx : MonoBehaviour
{
    [Header("Referensi (kosong = dicari otomatis)")]
    public Player_Combat player;
    [Tooltip("Kosong = Player_Combat.cam, lalu Camera.main.")]
    public Camera cam;

    [Header("Target")]
    [Tooltip("Zombie di luar Target Range tapi masih sejauh ini tetap dibidik (warna merah, TOO FAR). 0 = matikan.")]
    [Min(0f)] public float previewExtraRange = 4f;
    [Tooltip("Selama player dash, reticle tetap mengunci zombie yang sedang diserang.")]
    public bool keepTargetWhileDashing = true;

    [Header("Ukuran")]
    [Tooltip("Ukuran reticle mengikuti ukuran sprite zombie.")]
    public bool autoSize = true;
    [Min(0.1f)] public float autoSizeScale = 0.6f;
    [Min(0.1f)] public float minSize = 0.9f;
    [Min(0.1f)] public float maxSize = 3f;
    [Tooltip("Dipakai kalau Auto Size mati (unit dunia).")]
    [Min(0.1f)] public float fixedSize = 1.2f;
    [Tooltip("Geser pusat reticle dari tengah sprite zombie (unit dunia).")]
    public Vector2 centerOffset = Vector2.zero;

    [Header("Warna")]
    public Color inRangeColor = new Color(80f / 255f, 1f, 140f / 255f, 1f);
    public Color outRangeColor = new Color(1f, 80f / 255f, 80f / 255f, 1f);
    public Color flashColor = Color.white;
    [Min(0f)] public float flashTime = 0.1f;

    [Header("Animasi")]
    [Tooltip("Lama animasi kunci (detik).")]
    [Min(0.01f)] public float lockTime = 0.3f;
    [Tooltip("Tambahan skala awal saat kunci (1 = mulai 2x lebih besar lalu mengecil).")]
    [Min(0f)] public float lockStartExtraScale = 1f;
    [Tooltip("Putaran tambahan (derajat) yang mereda saat animasi kunci.")]
    public float lockSpinDegrees = 90f;
    [Tooltip("Kecepatan putar reticle (derajat/detik) selama dalam jangkauan.")]
    public float spinSpeed = 50f;
    [Range(0f, 0.5f)] public float breathAmount = 0.1f;
    [Min(0f)] public float breathSpeed = 8f;
    [Tooltip("Reticle mengecil sesaat saat pukulan mengenai.")]
    [Range(0f, 0.8f)] public float punchStrength = 0.35f;
    [Min(0.01f)] public float punchTime = 0.25f;

    [Header("Cincin tanah (pengganti Highlight)")]
    public bool showGroundRing = true;
    [Tooltip("Lebar cincin relatif terhadap ukuran reticle.")]
    [Min(0.1f)] public float groundRingScale = 0.9f;
    [Tooltip("Tinggi / lebar elips (top-down).")]
    [Range(0.1f, 1f)] public float groundRingSquash = 0.45f;
    [Range(0f, 1f)] public float groundRingAlpha = 0.75f;

    [Header("Label jarak")]
    public bool showDistanceLabel = true;
    [Tooltip("Format string untuk jarak dari player (unit dunia).")]
    public string distanceFormat = "{0:0.0} m";
    public string tooFarText = "TOO FAR";
    [Min(0.1f)] public float labelFontSize = 2.5f;
    [Min(0f)] public float labelGap = 0.3f;

    [Header("Sorting")]
    [Tooltip("Order = Order sprite zombie + nilai ini (health bar zombie memakai +1 / +2, Combat_Fx +5).")]
    public int sortingOffset = 6;

    [Header("Suara")]
    public AudioClip lockSfx;
    [Range(0f, 1f)] public float lockSfxVolume = 0.25f;
    [Range(0.5f, 3f)] public float lockSfxPitch = 1.5f;

    // ---- rasio dari desain Roblox (holder 64 px, cincin 20 px, titik 5 px, sudut 16 x 3 px) ----
    const float InnerRingRatio = 20f / 64f;
    const float DotRatio = 5f / 64f;
    const float ArmLength = 16f / 64f;
    const float ArmThickness = 3f / 64f;

    static Sprite whiteSprite, ringSprite, discSprite, groundSprite;

    Player_Combat bound;
    IDamageable selfHealth;

    Zombie_Health target;
    SpriteRenderer targetSr;
    bool inRange;
    float lockStart = -10f;
    float punchT = -10f;
    float spin;

    Transform root, holder;
    SpriteRenderer innerRing, dot, ground;
    readonly List<SpriteRenderer> tinted = new List<SpriteRenderer>();   // bar sudut + cincin dalam + titik
    TextMeshPro label;
    int lastTenths = -1;
    bool lastLabelInRange;

    // ================= siklus hidup =================

    void Awake()
    {
        Build();
    }

    void OnDisable()
    {
        if (bound != null) bound.Hit -= OnHit;
        bound = null;
        Hide();
    }

    // ================= input / pemilihan target =================

    void Update()
    {
        if (player == null) player = FindFirstObjectByType<Player_Combat>();
        Bind();
        if (player == null) { SetTarget(null, true); return; }

        Camera c = cam != null ? cam : (player.cam != null ? player.cam : Camera.main);
        if (c == null) { SetTarget(null, true); return; }

        // Sama dengan syarat Player_Combat.Update: menu terbuka / kursor di UI / player mati = tidak membidik
        bool blocked = Menu_UI.IsOpen
                       || (player.blockWhenPointerOverUI && Combat_Util.PointerOverUI())
                       || (selfHealth != null && selfHealth.IsDead);
        if (blocked) { SetTarget(null, true); return; }

        // Saat dash, tetap kunci zombie yang sedang diserang
        if (keepTargetWhileDashing && player.IsDashing && target != null && !target.IsDead) return;

        Vector2 origin = player.transform.position;
        Vector2 cursor = Combat_Util.CursorWorld(c);

        // 1) Zombie yang AKAN kena kalau klik sekarang (dalam Target Range) -> hijau
        Zombie_Health found = Combat_Util.FindEnemy(origin, player.targetRange, cursor,
                                                    player.maxCursorDistance, player.enemyMask);
        bool inR = found != null;

        // 2) Tidak ada: cari yang sedikit lebih jauh -> merah (TOO FAR)
        if (found == null && previewExtraRange > 0f)
        {
            found = Combat_Util.FindEnemy(origin, player.targetRange + previewExtraRange, cursor,
                                          player.maxCursorDistance, player.enemyMask);
        }

        SetTarget(found, inR);
    }

    void Bind()
    {
        if (bound == player) return;
        if (bound != null) bound.Hit -= OnHit;
        bound = player;
        if (bound != null)
        {
            bound.Hit += OnHit;
            selfHealth = bound.GetComponent<IDamageable>();
        }
        else
        {
            selfHealth = null;
        }
    }

    void OnHit(Zombie_Health z, int damage)
    {
        punchT = Time.unscaledTime;
    }

    void SetTarget(Zombie_Health z, bool inR)
    {
        inRange = inR;

        if (z == null)
        {
            if (target != null) Hide();
            return;
        }

        if (z == target) return;

        target = z;
        targetSr = z.GetComponentInChildren<SpriteRenderer>();
        lockStart = Time.unscaledTime;
        lastTenths = -1;
        PlayLockSfx();

        if (root != null) root.gameObject.SetActive(targetSr != null);
    }

    void Hide()
    {
        target = null;
        targetSr = null;
        if (root != null) root.gameObject.SetActive(false);
    }

    void PlayLockSfx()
    {
        if (lockSfx == null) return;

        if (Audio_Manager.Instance != null)
            Audio_Manager.Instance.PlaySFX(lockSfx, lockSfxVolume, lockSfxPitch);
        else
            AudioSource.PlayClipAtPoint(lockSfx, transform.position, lockSfxVolume);
    }

    // ================= tampilan =================

    void LateUpdate()
    {
        // target hancur / mati / dihapus
        if (target == null || target.IsDead || targetSr == null)
        {
            if (root != null && root.gameObject.activeSelf) Hide();
            return;
        }

        float now = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;

        Bounds b = targetSr.bounds;
        Vector2 center = (Vector2)b.center + centerOffset;
        float baseSize = autoSize
            ? Mathf.Clamp(Mathf.Max(b.size.x, b.size.y) * autoSizeScale, minSize, maxSize)
            : fixedSize;
        float z = targetSr.transform.position.z;

        // ---- animasi ----
        float sincePunch = now - punchT;
        float a = Mathf.Clamp01((now - lockStart) / lockTime);
        float lockScale = 1f + lockStartExtraScale * (1f - EaseOutBack(a));
        float punch = 1f - punchStrength * Mathf.Pow(1f - Mathf.Clamp01(sincePunch / punchTime), 2f);
        float alpha = Mathf.Min(a * 4f, 1f);
        if (inRange) spin += spinSpeed * dt;

        Color col = inRange ? inRangeColor : outRangeColor;
        if (sincePunch < flashTime) col = flashColor;

        // ---- reticle ----
        root.position = new Vector3(center.x, center.y, z);
        holder.localScale = Vector3.one * (baseSize * lockScale * punch);
        holder.localRotation = Quaternion.Euler(0f, 0f, -(spin + (1f - EaseOutQuint(a)) * lockSpinDegrees));

        float breath = InnerRingRatio * (1f + breathAmount * Mathf.Sin(now * breathSpeed));
        innerRing.transform.localScale = Vector3.one * (baseSize * breath * punch);
        dot.transform.localScale = Vector3.one * (baseSize * DotRatio);

        // ---- sorting mengikuti sprite zombie ----
        int layer = targetSr.sortingLayerID;
        int order = targetSr.sortingOrder + sortingOffset;
        for (int i = 0; i < tinted.Count; i++)
        {
            tinted[i].sortingLayerID = layer;
            tinted[i].sortingOrder = order;
        }

        // ---- cincin tanah di kaki (pivot zombie) ----
        if (ground != null)
        {
            ground.gameObject.SetActive(showGroundRing);
            if (showGroundRing)
            {
                float w = baseSize * groundRingScale * lockScale * (1f + 0.06f * Mathf.Sin(now * 6f));
                Vector3 feet = target.transform.position;
                ground.transform.position = new Vector3(feet.x, feet.y, z);
                ground.transform.localScale = new Vector3(w, w * groundRingSquash, 1f);
                ground.sortingLayerID = layer;
                ground.sortingOrder = targetSr.sortingOrder - 1;
            }
        }

        // ---- label jarak ----
        if (label != null)
        {
            label.gameObject.SetActive(showDistanceLabel);
            if (showDistanceLabel)
            {
                float d = Vector2.Distance(player.transform.position, target.transform.position);
                int tenths = Mathf.RoundToInt(d * 10f);
                if (tenths != lastTenths || inRange != lastLabelInRange)
                {
                    lastTenths = tenths;
                    lastLabelInRange = inRange;
                    label.text = inRange ? string.Format(distanceFormat, tenths / 10f) : tooFarText;
                }

                label.transform.position = new Vector3(center.x, center.y - (baseSize * 0.5f * lockScale + labelGap), z);
                label.fontSize = labelFontSize;
                label.sortingLayerID = layer;
                label.sortingOrder = order + 1;
            }
        }

        ApplyColor(col, alpha);
    }

    void ApplyColor(Color c, float alpha)
    {
        c.a = alpha;
        for (int i = 0; i < tinted.Count; i++) tinted[i].color = c;

        if (ground != null)
        {
            Color g = c;
            g.a = alpha * groundRingAlpha;
            ground.color = g;
        }

        if (label != null) label.color = c;
    }

    // ================= membangun visual lewat kode =================

    void Build()
    {
        EnsureSprites();

        root = new GameObject("AimFx").transform;
        root.SetParent(transform, false);

        holder = new GameObject("Holder").transform;
        holder.SetParent(root, false);

        // 4 sudut siku-siku (koordinat lokal holder: sisi = 1, pusat = 0)
        float vLen = ArmLength - ArmThickness;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                AddBar(new Vector2(sx * (0.5f - ArmLength * 0.5f), sy * (0.5f - ArmThickness * 0.5f)),
                       new Vector2(ArmLength, ArmThickness));
                AddBar(new Vector2(sx * (0.5f - ArmThickness * 0.5f), sy * (0.5f - ArmThickness - vLen * 0.5f)),
                       new Vector2(ArmThickness, vLen));
            }
        }

        innerRing = MakeSr("InnerRing", root, ringSprite);
        tinted.Add(innerRing);

        dot = MakeSr("CenterDot", root, discSprite);
        tinted.Add(dot);

        ground = MakeSr("GroundRing", root, groundSprite);

        var labelGo = new GameObject("DistanceLabel");
        labelGo.transform.SetParent(root, false);
        label = labelGo.AddComponent<TextMeshPro>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.fontSize = labelFontSize;
        label.text = "";

        root.gameObject.SetActive(false);
    }

    void AddBar(Vector2 localPos, Vector2 size)
    {
        SpriteRenderer r = MakeSr("Bar", holder, whiteSprite);
        r.transform.localPosition = new Vector3(localPos.x, localPos.y, 0f);
        r.transform.localScale = new Vector3(size.x, size.y, 1f);
        tinted.Add(r);
    }

    static SpriteRenderer MakeSr(string objName, Transform parent, Sprite sprite)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        var r = go.AddComponent<SpriteRenderer>();
        r.sprite = sprite;
        return r;
    }

    static void EnsureSprites()
    {
        if (whiteSprite == null)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.filterMode = FilterMode.Point;
            tex.Apply();
            whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        }
        if (ringSprite == null) ringSprite = MakeCircleSprite(128, 0.80f);      // cincin tipis
        if (discSprite == null) discSprite = MakeCircleSprite(64, 0f);          // lingkaran penuh
        if (groundSprite == null) groundSprite = MakeCircleSprite(128, 0.86f);  // cincin tanah
    }

    // Lingkaran / cincin prosedural, lebar 1 unit dunia pada skala 1. innerRatio 0 = penuh.
    static Sprite MakeCircleSprite(int res, float innerRatio)
    {
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        var px = new Color32[res * res];
        float c = (res - 1) * 0.5f;
        float outer = res * 0.5f - 1f;
        float inner = outer * innerRatio;

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float dx = x - c;
                float dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);

                float alpha = Mathf.Clamp01(outer - d + 0.5f);
                if (innerRatio > 0f) alpha *= Mathf.Clamp01(d - inner + 0.5f);

                px[y * res + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), res);
    }

    // ================= easing =================

    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    static float EaseOutQuint(float t)
    {
        return 1f - Mathf.Pow(1f - t, 5f);
    }
}