using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Halaman "Log" untuk tab Menu (v3.5.24). Static helper: isi sub-halaman Log dengan daftar run.
/// Dipakai dari Menu_UI:  Log_Page.Populate(contentRT, font);
/// Teks UI berbahasa Inggris (sesuai konvensi v3.5.9). Waktu memakai unscaled (menu bisa terbuka saat timeScale 0).
/// </summary>
public static class Log_Page
{
    const string RootName = "Log_Root";

    /// <summary>
    /// Bangun ulang isi halaman Log di dalam <paramref name="content"/> (mis. content ScrollRect modal).
    /// Aman dipanggil berkali-kali; root lama dibuang. Mengembalikan root baru.
    /// </summary>
    public static RectTransform Populate(RectTransform content, TMP_FontAsset font = null)
    {
        Transform old = content.Find(RootName);
        if (old != null)
        {
            old.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(old.gameObject);
        }

        RectTransform root = NewRect(RootName, content);
        root.anchorMin = new Vector2(0f, 1f);
        root.anchorMax = new Vector2(1f, 1f);
        root.pivot = new Vector2(0.5f, 1f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = Vector2.zero;

        var v = root.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 8f;
        v.childAlignment = TextAnchor.UpperCenter;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        // Kalau content sudah punya LayoutGroup (mis. Menu_UI), tingginya diatur olehnya.
        // Kalau tidak, root mengatur tingginya sendiri lewat ContentSizeFitter.
        if (content.GetComponent<LayoutGroup>() == null)
        {
            var fit = root.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        Action rebuild = () => Populate(content, font);

        BuildHeader(root, font, rebuild);

        if (Run_Log.Count == 0)
        {
            RectTransform empty = NewRect("Empty", root);
            var le = empty.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 80f;
            AddText(empty, "Label", "No runs yet.\nFinish a run and it will show up here.",
                    13f, UI_Style.cTextDim, FontStyles.Normal, font, TextAlignmentOptions.Center, true);
        }
        else
        {
            var entries = Run_Log.Entries;
            for (int i = 0; i < entries.Count; i++)
                BuildRow(root, entries[i], font, rebuild);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(root);

        // Kalau content tidak punya layout sendiri, tinggikan manual supaya ScrollRect bisa scroll.
        if (content.GetComponent<LayoutGroup>() == null && content.GetComponent<ContentSizeFitter>() == null)
            content.sizeDelta = new Vector2(content.sizeDelta.x, root.rect.height);

        return root;
    }

    // ---------------------------------------------------------------- header

    static void BuildHeader(RectTransform root, TMP_FontAsset font, Action rebuild)
    {
        RectTransform bar = NewRect("Header", root);
        var h = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(2, 2, 0, 0);
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        var barLE = bar.gameObject.AddComponent<LayoutElement>();
        barLE.minHeight = 32f;

        RectTransform titleBox = NewRect("Title", bar);
        var tle = titleBox.gameObject.AddComponent<LayoutElement>();
        tle.flexibleWidth = 1f;
        string title = "RUN LOG  (" + Run_Log.Count + "/" + Run_Log.MaxEntries + ")";
        AddText(titleBox, "Label", title, 15f, UI_Style.cText, FontStyles.Bold, font,
                TextAlignmentOptions.MidlineLeft, false);

        if (Run_Log.Count > 0)
        {
            AddConfirmButton(bar, "ClearAll", "Clear All", 84f, 28f, font, () =>
            {
                Run_Log.Clear();
                rebuild();
            });
        }
    }

    // ---------------------------------------------------------------- row

    static void BuildRow(RectTransform root, Run_Entry e, TMP_FontAsset font, Action rebuild)
    {
        RectTransform row = NewRect("Row", root);
        var bg = row.gameObject.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.28f);
        bg.raycastTarget = false;

        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(10, 8, 8, 8);
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        var rowLE = row.gameObject.AddComponent<LayoutElement>();
        rowLE.minHeight = 60f;

        // --- kolom info
        RectTransform info = NewRect("Info", row);
        var infoLE = info.gameObject.AddComponent<LayoutElement>();
        infoLE.flexibleWidth = 1f;
        var v = info.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 2f;
        v.childAlignment = TextAnchor.MiddleLeft;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;

        Color tc = e.victory ? UI_Style.cGreen : UI_Style.cRed;
        AddText(info, "Result", e.victory ? "VICTORY" : "GAME OVER", 15f, tc, FontStyles.Bold, font,
                TextAlignmentOptions.MidlineLeft, false);

        string stats = "Stage " + e.stageReached + "/" + e.totalStages
                     + "  |  " + FormatTime(e.duration)
                     + "  |  " + e.kills + " kills"
                     + "  |  Lv " + e.level;
        AddText(info, "Stats", stats, 12f, UI_Style.cText, FontStyles.Normal, font,
                TextAlignmentOptions.MidlineLeft, false);

        string meta = e.LocalTime.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture)
                    + "  |  Seed " + e.seed.ToString(CultureInfo.InvariantCulture);
        AddText(info, "Meta", meta, 11f, UI_Style.cTextDim, FontStyles.Normal, font,
                TextAlignmentOptions.MidlineLeft, false);

        // --- tombol delete (tekan dua kali)
        string id = e.id;
        AddConfirmButton(row, "Delete", "Delete", 64f, 28f, font, () =>
        {
            Run_Log.Delete(id);
            rebuild();
        });
    }

    // ---------------------------------------------------------------- helpers

    static string FormatTime(float seconds)
    {
        int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
        int m = s / 60;
        int r = s % 60;
        return m.ToString(CultureInfo.InvariantCulture) + ":" + r.ToString("00", CultureInfo.InvariantCulture);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        return rt;
    }

    static TextMeshProUGUI AddText(RectTransform parent, string name, string text, float size, Color color,
                                   FontStyles style, TMP_FontAsset font, TextAlignmentOptions align, bool stretch)
    {
        RectTransform rt = NewRect(name, parent);
        if (stretch)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = align;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static void AddConfirmButton(RectTransform parent, string name, string label, float w, float h,
                                 TMP_FontAsset font, Action onConfirm)
    {
        RectTransform rt = NewRect(name, parent);
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = w;
        le.preferredHeight = h;
        le.minWidth = w;
        le.minHeight = h;

        Color idle = new Color(0.30f, 0.22f, 0.16f, 1f);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = idle;

        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        cb.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        cb.selectedColor = Color.white;
        btn.colors = cb;

        TextMeshProUGUI txt = AddText(rt, "Label", label, 12f, UI_Style.cText, FontStyles.Bold, font,
                                      TextAlignmentOptions.Center, true);

        var c = rt.gameObject.AddComponent<Log_ConfirmButton>();
        c.Init(btn, img, txt, label, idle, new Color(0.62f, 0.16f, 0.14f, 1f), onConfirm);
    }
}

/// <summary>
/// Tombol dua-tap: tap pertama berubah jadi "Sure?" (merah), tap kedua menjalankan aksi.
/// Kembali normal sendiri setelah 2.5 detik (waktu unscaled).
/// </summary>
public class Log_ConfirmButton : MonoBehaviour
{
    Button btn;
    Image img;
    TextMeshProUGUI label;
    string idleText;
    Color idleColor, armColor;
    Action onConfirm;
    bool armed;
    float until;

    public void Init(Button b, Image i, TextMeshProUGUI l, string idleLabel,
                     Color idle, Color arm, Action confirm)
    {
        btn = b; img = i; label = l; idleText = idleLabel;
        idleColor = idle; armColor = arm; onConfirm = confirm;
        btn.onClick.AddListener(OnClick);
    }

    void OnClick()
    {
        if (!armed)
        {
            armed = true;
            until = Time.unscaledTime + 2.5f;
            label.text = "Sure?";
            img.color = armColor;
            return;
        }
        armed = false;
        if (onConfirm != null) onConfirm();
    }

    void Update()
    {
        if (armed && Time.unscaledTime > until) Disarm();
    }

    void OnDisable() { Disarm(); }

    void Disarm()
    {
        armed = false;
        if (label != null) label.text = idleText;
        if (img != null) img.color = idleColor;
    }
}