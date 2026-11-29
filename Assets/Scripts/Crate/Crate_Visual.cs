using System.Linq;
using UnityEngine;

/// <summary>
/// Memilih sprite crate dari 8 arah. Tempelkan di prefab crate (satu object dengan SpriteRenderer).
///
/// Mode arah:
/// - Random: arah dipilih acak sekali saat crate muncul (tiap crate terlihat berbeda).
/// - Fixed: selalu memakai Fixed Direction.
/// - FacePlayer: crate menghadap player, arah diperbarui berkala.
///
/// Cara cepat: slice PNG crate (8 sprite), drag PNG induk ke "Sheet". Sprite terisi otomatis urut _0 .. _7
/// dengan urutan arah: Front, FrontRight, Right, BackRight, Back, BackLeft, Left, FrontLeft.
/// Kalau urutan sheet-mu beda, susun ulang isi "Sprites" secara manual.
/// Pivot sprite sebaiknya di bawah (Bottom) supaya Y_Sort pas.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class Crate_Visual : MonoBehaviour
{
    public enum Dir { Front, FrontRight, Right, BackRight, Back, BackLeft, Left, FrontLeft }
    public enum FacingMode { Random, Fixed, FacePlayer }

    [Header("Sprite (8 arah)")]
    [Tooltip("PNG induk yang sudah di-slice (8 sprite, urut _0 .. _7). Terisi otomatis ke 'Sprites'.")]
    public Texture2D sheet;
    [Tooltip("Urutan: 0 Front, 1 FrontRight, 2 Right, 3 BackRight, 4 Back, 5 BackLeft, 6 Left, 7 FrontLeft.")]
    public Sprite[] sprites = new Sprite[8];
    [Tooltip("Kosong = SpriteRenderer di object ini.")]
    public SpriteRenderer target;

    [Header("Arah")]
    public FacingMode mode = FacingMode.Random;
    [Tooltip("Dipakai kalau mode = Fixed.")]
    public Dir fixedDirection = Dir.Front;
    [Tooltip("Mode FacePlayer: jeda pembaruan arah (detik).")]
    [Min(0.02f)] public float faceUpdateInterval = 0.1f;
    [Tooltip("Mode FacePlayer: kosong = dicari otomatis (Player_Movement).")]
    public Transform player;

    /// <summary>Arah yang sedang ditampilkan.</summary>
    public Dir CurrentDirection { get; private set; }

    // Dari sudut (0 = kanan, berlawanan jarum jam, per 45 derajat) ke indeks Dir
    private static readonly int[] SectorToDir = { 2, 3, 4, 5, 6, 7, 0, 1 };

    private float nextUpdate;

    private void Awake()
    {
        if (target == null) target = GetComponent<SpriteRenderer>();
    }

    private void Start()
    {
        switch (mode)
        {
            case FacingMode.Random:
                SetDirection((Dir)Random.Range(0, 8));
                break;
            case FacingMode.Fixed:
                SetDirection(fixedDirection);
                break;
            case FacingMode.FacePlayer:
                FacePlayerNow();
                break;
        }
    }

    private void Update()
    {
        if (mode != FacingMode.FacePlayer) return;
        if (Time.time < nextUpdate) return;

        nextUpdate = Time.time + faceUpdateInterval;
        FacePlayerNow();
    }

    /// <summary>Ganti arah secara manual (bisa dipanggil dari script lain).</summary>
    public void SetDirection(Dir d)
    {
        int idx = (int)d;
        Sprite s = (sprites != null && idx < sprites.Length) ? sprites[idx] : null;

        CurrentDirection = d;
        if (s != null && target != null) target.sprite = s;
    }

    private void FacePlayerNow()
    {
        Transform pl = GetPlayer();
        if (pl == null) return;

        Vector2 to = (Vector2)pl.position - (Vector2)transform.position;
        if (to.sqrMagnitude < 0.0001f) return;

        float angle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg; // -180..180, 0 = kanan
        if (angle < 0f) angle += 360f;

        int sector = Mathf.RoundToInt(angle / 45f) % 8;
        Dir d = (Dir)SectorToDir[sector];

        if (d != CurrentDirection) SetDirection(d);
    }

    private Transform GetPlayer()
    {
        if (player != null) return player;

#if UNITY_2022_2_OR_NEWER
        Player_Movement pm = FindFirstObjectByType<Player_Movement>();
#else
        Player_Movement pm = FindObjectOfType<Player_Movement>();
#endif
        if (pm != null) player = pm.transform;
        return player;
    }

#if UNITY_EDITOR
    private bool warnedCount;

    private void OnValidate()
    {
        LoadFromSheet(false);
    }

    [ContextMenu("Muat Ulang Sprite dari Sheet")]
    private void ReloadFromSheet()
    {
        LoadFromSheet(true);
        UnityEditor.EditorUtility.SetDirty(this);
    }

    private void LoadFromSheet(bool force)
    {
        if (sheet == null) return;

        string path = UnityEditor.AssetDatabase.GetAssetPath(sheet);

        if (!force && sprites != null && sprites.Length == 8 &&
            sprites.All(s => s != null && UnityEditor.AssetDatabase.GetAssetPath(s) == path))
            return;

        Sprite[] loaded = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(sp =>
            {
                int i = sp.name.LastIndexOf('_');
                return (i >= 0 && int.TryParse(sp.name.Substring(i + 1), out int n)) ? n : 0;
            })
            .ToArray();

        if (loaded.Length != 8)
        {
            if (force || !warnedCount)
            {
                Debug.LogWarning($"[Crate_Visual] {sheet.name} berisi {loaded.Length} sprite, seharusnya 8. " +
                                 "Pastikan Sprite Mode = Multiple, sudah di-Slice, lalu Apply.", this);
                warnedCount = true;
            }
            return;
        }

        sprites = loaded;
    }
#endif
}