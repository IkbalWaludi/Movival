using UnityEngine;

/// <summary>
/// Tiga bar kecil (health, hunger, thirst) di atas kepala monyet, dibuat sepenuhnya lewat kode
/// (tanpa asset). Pasang di Monkey. Sumber data dicari otomatis di GameObject yang sama.
/// Sorting mengikuti SpriteRenderer monyet (ikut Y_Sort), bar selalu di depan sprite monyet.
/// </summary>
[DisallowMultipleComponent]
public class Monkey_StatBars : MonoBehaviour
{
    [Header("Sumber (kosong = dicari otomatis)")]
    public Monkey_Health health;
    public Monkey_Hunger hunger;
    public Monkey_Thirst thirst;

    [Header("Tampilan")]
    [Tooltip("Posisi bar relatif ke pivot monyet (unit dunia).")]
    public Vector2 offset = new Vector2(0f, 1.3f);
    public Vector2 barSize = new Vector2(0.6f, 0.07f);
    [Min(0f)] public float spacing = 0.03f;
    [Tooltip("Sembunyikan semua bar kalau health, hunger, dan thirst masih penuh.")]
    public bool hideWhenAllFull = false;

    [Header("Warna")]
    public Color healthColor = new Color(0.90f, 0.25f, 0.25f);
    public Color hungerColor = new Color(0.95f, 0.60f, 0.15f);
    public Color thirstColor = new Color(0.30f, 0.65f, 0.95f);
    public Color backColor = new Color(0f, 0f, 0f, 0.6f);

    const int BarCount = 3;

    SpriteRenderer ownerSr;
    Transform root;
    Sprite pixel;
    readonly SpriteRenderer[] backs = new SpriteRenderer[BarCount];
    readonly SpriteRenderer[] fills = new SpriteRenderer[BarCount];

    void Awake()
    {
        if (health == null) health = GetComponent<Monkey_Health>();
        if (hunger == null) hunger = GetComponent<Monkey_Hunger>();
        if (thirst == null) thirst = GetComponent<Monkey_Thirst>();
        ownerSr = GetComponentInChildren<SpriteRenderer>();

        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        tex.filterMode = FilterMode.Point;
        // Pivot kiri-tengah, 1 px = 1 unit: lebar bar diatur lewat localScale.x
        pixel = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0f, 0.5f), 1f);

        root = new GameObject("StatBars").transform;
        root.SetParent(transform, false);

        Color[] colors = { healthColor, hungerColor, thirstColor };
        for (int i = 0; i < BarCount; i++)
        {
            backs[i] = MakeBar("Back" + i, backColor);
            fills[i] = MakeBar("Fill" + i, colors[i]);
        }
    }

    SpriteRenderer MakeBar(string objName, Color color)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(root, false);
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = pixel;
        r.color = color;
        return r;
    }

    void LateUpdate()
    {
        float[] values =
        {
            health != null ? Fraction(health.CurrentHealth, health.maxHealth) : 1f,
            hunger != null ? Fraction(hunger.CurrentHunger, hunger.maxHunger) : 1f,
            thirst != null ? Fraction(thirst.CurrentThirst, thirst.maxThirst) : 1f,
        };
        bool[] present = { health != null, hunger != null, thirst != null };

        bool allFull = true;
        for (int i = 0; i < BarCount; i++)
            if (present[i] && values[i] < 0.999f) allFull = false;

        bool visible = !(hideWhenAllFull && allFull) && !(health != null && health.IsDead);
        root.gameObject.SetActive(visible);
        if (!visible) return;

        root.localPosition = new Vector3(offset.x, offset.y, 0f);

        int layerId = ownerSr != null ? ownerSr.sortingLayerID : 0;
        int order = ownerSr != null ? ownerSr.sortingOrder : 0;

        int row = 0;
        for (int i = 0; i < BarCount; i++)
        {
            bool on = present[i];
            backs[i].gameObject.SetActive(on);
            fills[i].gameObject.SetActive(on);
            if (!on) continue;

            float y = -row * (barSize.y + spacing);
            float left = -barSize.x * 0.5f;
            row++;

            backs[i].transform.localPosition = new Vector3(left, y, 0f);
            backs[i].transform.localScale = new Vector3(barSize.x, barSize.y, 1f);
            backs[i].sortingLayerID = layerId;
            backs[i].sortingOrder = order + 1;

            fills[i].transform.localPosition = new Vector3(left, y, 0f);
            fills[i].transform.localScale = new Vector3(barSize.x * values[i], barSize.y, 1f);
            fills[i].sortingLayerID = layerId;
            fills[i].sortingOrder = order + 2;
        }
    }

    static float Fraction(float now, float max)
    {
        return max <= 0f ? 0f : Mathf.Clamp01(now / max);
    }
}