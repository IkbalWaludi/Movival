using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Layar hitam yang menggeser masuk (menutup layar) lalu menggeser keluar (membuka layar), dipakai Island_Room_Manager
/// saat pindah pulau. Arah geser mengikuti arah jalan player: kalau player keluar ke kanan, layar hitam masuk dari kanan
/// dan keluar ke kiri. Semua animasi memakai waktu unscaled karena Time.timeScale = 0 selama transisi.
///
/// UI dibuat lewat kode di Canvas sendiri (Screen Space Overlay, Sorting Order 100, di atas Run_Canvas 60).
/// Dibuat otomatis lewat Room_Transition_UI.Ensure(), tidak perlu dipasang manual.
///
/// Font label: field "font" (kalau diisi), lalu font Menu_UI (Fredoka), lalu default TMP.
/// Font dicek ulang setiap SetLabel() sehingga tidak bergantung urutan Awake antar script.
/// </summary>
[DefaultExecutionOrder(-150)]
public class Room_Transition_UI : MonoBehaviour
{
    public static Room_Transition_UI Instance { get; private set; }

    [Header("Tampilan")]
    public Color panelColor = Color.black;
    [Tooltip("Di atas RunCanvas (60), EXPCanvas (50), MenuCanvas (40).")]
    public int sortingOrder = 100;
    [Tooltip("Font TMP untuk teks label. Kosong = pakai font Menu_UI (Fredoka), lalu font default TMP.")]
    public TMP_FontAsset font;
    [Tooltip("Ukuran teks pada layar 1080 px tinggi. Otomatis diskalakan mengikuti tinggi layar.")]
    public float labelFontSize = 56f;
    public Color labelColor = new Color(1f, 1f, 1f, 0.9f);

    /// <summary>True kalau layar sedang tertutup penuh.</summary>
    public bool IsCovered { get; private set; }

    private RectTransform panel;
    private TextMeshProUGUI label;

    public static Room_Transition_UI Ensure()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("Room_Transition_UI");
        return go.AddComponent<Room_Transition_UI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Build();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Build()
    {
        GameObject cgo = new GameObject("RoomTransitionCanvas");
        cgo.transform.SetParent(transform, false);

        Canvas cv = cgo.AddComponent<Canvas>();
        cv.renderMode = RenderMode.ScreenSpaceOverlay;
        cv.sortingOrder = sortingOrder;
        cgo.AddComponent<GraphicRaycaster>(); // panel menahan klik selama transisi

        GameObject pgo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        pgo.transform.SetParent(cgo.transform, false);
        panel = pgo.GetComponent<RectTransform>();
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);

        Image img = pgo.GetComponent<Image>();
        img.color = panelColor;
        img.raycastTarget = true;

        GameObject lgo = new GameObject("Label", typeof(RectTransform));
        lgo.transform.SetParent(pgo.transform, false);
        label = lgo.AddComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.color = labelColor;
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;   // Unity 6 / TMP 3.2+: ganti dengan label.textWrappingMode = TextWrappingModes.NoWrap;
        ApplyFont();

        RectTransform lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;

        pgo.SetActive(false);
    }

    /// <summary>Pasang font: field sendiri, lalu font Menu_UI, terakhir biarkan default TMP.</summary>
    private void ApplyFont()
    {
        if (label == null) return;

        TMP_FontAsset f = font;
        if (f == null && Menu_UI.Instance != null) f = Menu_UI.Instance.font;
        if (f != null && label.font != f) label.font = f;
    }

    /// <summary>Atur font label dari luar (opsional).</summary>
    public void SetFont(TMP_FontAsset f)
    {
        font = f;
        ApplyFont();
    }

    /// <summary>Teks di tengah layar hitam. Kosong = tanpa teks.</summary>
    public void SetLabel(string text)
    {
        if (label == null) return;
        ApplyFont();   // cek ulang: Menu_UI.Instance mungkin baru ada setelah Build()
        label.text = text ?? "";
        label.fontSize = labelFontSize * Mathf.Max(0.5f, Screen.height / 1080f);
        label.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    /// <summary>Layar hitam masuk dari sisi arah dir (dir = arah gerak player) sampai menutup penuh.</summary>
    public IEnumerator SlideIn(Vector2 dir, float time)
    {
        Fit();
        panel.gameObject.SetActive(true);

        Vector2 from = new Vector2(dir.x * panel.sizeDelta.x, dir.y * panel.sizeDelta.y);
        yield return Move(from, Vector2.zero, time);
        IsCovered = true;
    }

    /// <summary>Layar hitam terus bergerak ke arah yang sama sampai keluar dari layar (sisi seberang).</summary>
    public IEnumerator SlideOut(Vector2 dir, float time)
    {
        Fit();

        Vector2 to = new Vector2(-dir.x * panel.sizeDelta.x, -dir.y * panel.sizeDelta.y);
        yield return Move(Vector2.zero, to, time);

        IsCovered = false;
        panel.gameObject.SetActive(false);
    }

    private void Fit()
    {
        // Sedikit lebih besar dari layar supaya tidak ada celah di tepi
        panel.sizeDelta = new Vector2(Screen.width + 4f, Screen.height + 4f);
    }

    private IEnumerator Move(Vector2 a, Vector2 b, float time)
    {
        time = Mathf.Max(0.01f, time);
        float t = 0f;
        panel.anchoredPosition = a;

        while (t < 1f)
        {
            // dt dibatasi supaya hitch (mis. saat generate pulau) tidak melompati animasi
            t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) / time;
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            panel.anchoredPosition = Vector2.LerpUnclamped(a, b, e);
            yield return null;
        }

        panel.anchoredPosition = b;
    }
}