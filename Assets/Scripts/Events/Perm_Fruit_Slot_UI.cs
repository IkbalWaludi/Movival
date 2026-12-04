using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UI_Style;

/// <summary>
/// Static helper UI (pola sama seperti Log_Page): bagian "Permanent Fruits" di tab Backpack (v3.5.28).
///
/// - BuildSlots : baris kotak KECIL (3 kolom, mirip slot item) di bawah grid item dan SEBELUM kartu detail.
///                Muncul kalau pemain sudah punya minimal 1 buah permanen; selalu menampilkan minimal 3 kotak
///                (kotak kosong = belum dimiliki). Klik kotak = pilih (callback onSelect).
///                Kotak buah yang sedang aktif diberi huruf P (Player) atau M (Monkey) di pojok kanan atas.
/// - BuildDetail: kartu detail buah yang dipilih (gaya sama dengan kartu detail item) dengan tombol Player dan Monkey.
///
/// Aturan: satu buah hanya aktif di SATU target (Player ATAU Monkey).
/// v3.5.29: setelah buah dimakan di run ini (ke Player ATAU Monkey), buah itu TERKUNCI: tidak bisa
/// dipindah ke target lain lagi sampai run berikutnya. Catatan "sudah dimakan" direset lewat ResetRun()
/// (dipanggil Menu_UI saat dibuat / dihancurkan, jadi otomatis tiap run / scene baru).
/// Animasi dan SFX mengikuti consumable. Buah tidak habis.
/// Tidak dihitung di "used / total slots" dan tidak masuk quickbar.
/// </summary>
public static class Perm_Fruit_Slot_UI
{
    /// <summary>Jumlah kotak minimum yang tampil (kalau pemain punya >= 1 buah permanen).</summary>
    public const int MinSlots = 3;

    const int Cols = 3;
    const float Cell = 56f;     // ukuran kotak (grid item sekitar 98 px)
    const float Gap = 6f;
    const float TitleH = 22f;

    // v3.5.29: buah permanen yang sudah dimakan di run ini (terkunci, tidak bisa switch target)
    static readonly HashSet<Item_Data> eatenThisRun = new HashSet<Item_Data>();

    /// <summary>True kalau pemain punya minimal satu buah permanen (bagian ini ditampilkan).</summary>
    public static bool HasAny { get { return Perm_Fruit_Store.Owned().Count > 0; } }

    /// <summary>True kalau buah ini sudah dimakan di run ini (terkunci).</summary>
    public static bool IsEatenThisRun(Item_Data it) { return it != null && eatenThisRun.Contains(it); }

    /// <summary>Tandai buah sudah dimakan di run ini. Dipanggil otomatis saat tombol Player / Monkey berhasil.</summary>
    public static void MarkEaten(Item_Data it) { if (it != null) eatenThisRun.Add(it); }

    /// <summary>Reset catatan run (dipanggil Menu_UI saat run / scene baru).</summary>
    public static void ResetRun() { eatenThisRun.Clear(); }

    public static void BuildSlots(RectTransform content, TMP_FontAsset font, Player_Inventory inv,
                                  Item_Data selected, Action<Item_Data> onSelect)
    {
        if (content == null || inv == null) return;

        var items = Perm_Fruit_Store.Owned();
        if (items.Count == 0) return;

        int total = Mathf.Max(MinSlots, items.Count);
        int rows = Mathf.CeilToInt(total / (float)Cols);
        float gridH = rows * Cell + (rows - 1) * Gap;

        var wrap = R("PermFruitWrap", content);
        wrap.gameObject.AddComponent<LayoutElement>().preferredHeight = TitleH + gridH;

        var title = Txt(wrap, font, "Permanent Fruits", 12f, cText, TextAlignmentOptions.TopLeft, true, 1.5f);
        Place(title.rectTransform, TL, TL, new Vector2(2f, 0f), new Vector2(200f, 18f));
        var cap = Txt(wrap, font, "Never used up", 11f, cTextMute, TextAlignmentOptions.TopRight, false);
        Place(cap.rectTransform, TR, TR, new Vector2(-2f, -1f), new Vector2(200f, 18f));

        var grid = R("Grid", wrap);
        Place(grid, TL, TL, new Vector2(0f, -TitleH), new Vector2(Cols * Cell + (Cols - 1) * Gap, gridH));
        var g = grid.gameObject.AddComponent<GridLayoutGroup>();
        g.cellSize = new Vector2(Cell, Cell);
        g.spacing = new Vector2(Gap, Gap);
        g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        g.constraintCount = Cols;
        g.childAlignment = TextAnchor.UpperLeft;

        for (int i = 0; i < total; i++)
            BuildCell(grid, font, inv, i < items.Count ? items[i] : null, selected, onSelect);
    }

    static void BuildCell(Transform parent, TMP_FontAsset font, Player_Inventory inv, Item_Data it,
                          Item_Data selected, Action<Item_Data> onSelect)
    {
        bool filled = it != null;
        bool isSel = filled && it == selected;

        var cell = Box(parent, filled ? "PermSlot_" + it.name : "PermSlotEmpty", W(0.05f), isSel ? cAccent : W(0.09f), 6);
        if (!filled) return;
        if (isSel) AddRing(cell.rectTransform, "Glow", 8, 2, Hex(255, 200, 70, 0.40f), 2f);

        if (it.icon != null)
        {
            if (it.icon.texture != null) it.icon.texture.filterMode = FilterMode.Point;
            var ir = R("Icon", cell.transform);
            Stretch(ir, 9f, 9f, 9f, 9f);
            var img = ir.gameObject.AddComponent<Image>();
            img.sprite = it.icon;
            img.preserveAspect = true;
            img.raycastTarget = false;
        }
        else
        {
            string letter = string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper();
            Txt(cell.transform, font, letter, 20f, cText);
        }

        // Penanda target aktif: P = Player (hijau), M = Monkey (oranye)
        bool onPlayer = inv.PermActiveOnPlayer(it);
        bool onMonkey = !onPlayer && inv.PermActiveOnMonkey(it);
        if (onPlayer || onMonkey)
        {
            var tag = Txt(cell.transform, font, onPlayer ? "P" : "M", 10f, onPlayer ? cGreen : cOrange,
                          TextAlignmentOptions.TopRight, true, 1.5f);
            Stretch(tag.rectTransform, 0, 0, 5, 3);
        }

        Item_Data captured = it;
        Hoverable(cell, W(0.10f), W(0.22f), 0.96f);
        Click(cell, () => { if (onSelect != null) onSelect(captured); });
    }

    /// <summary>
    /// Kartu detail buah permanen (gaya sama dengan kartu detail item di Menu_UI).
    /// refresh = gambar ulang tab Backpack. fedMonkey = dipanggil setelah buah dikirim ke monyet
    /// (Menu_UI menutup menu kalau Close Menu On Feed aktif, supaya animasi ikon terlihat).
    /// Setelah buah dimakan (Player / Monkey), kedua tombol terkunci untuk sisa run.
    /// </summary>
    public static void BuildDetail(RectTransform content, TMP_FontAsset font, Player_Inventory inv, Item_Data it,
                                   Action refresh, Action fedMonkey)
    {
        if (content == null || inv == null || it == null) return;
        const float textW = 222f;

        var card = Box(content, "PermDetail", W(0.05f), W(0.09f), 8);
        card.gameObject.AddComponent<LayoutElement>().preferredHeight = 96f;

        var ico = Box(card.transform, "Ico", W(0.07f), Color.clear, 6);
        Place(ico.rectTransform, TL, TL, new Vector2(12f, -12f), new Vector2(50f, 50f));
        if (it.icon != null)
        {
            var ir = R("Icon", ico.transform);
            Stretch(ir, 8f, 8f, 8f, 8f);
            var img = ir.gameObject.AddComponent<Image>();
            img.sprite = it.icon;
            img.preserveAspect = true;
            img.raycastTarget = false;
        }
        else
        {
            string letter = string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper();
            Txt(ico.transform, font, letter, 24f, cText);
        }

        var nm = Txt(card.transform, font, it.itemName + "  <size=12><color=#bea078>Permanent</color></size>", 14f, cText,
                     TextAlignmentOptions.TopLeft, true, 1.5f);
        Place(nm.rectTransform, TL, TL, new Vector2(74f, -12f), new Vector2(textW, 20f));
        var ds = Txt(card.transform, font, it.description, 12f, cTextDim, TextAlignmentOptions.TopLeft, false, 1.5f, 20f);
        Place(ds.rectTransform, TL, TL, new Vector2(74f, -34f), new Vector2(textW, 52f));

        bool onPlayer = inv.PermActiveOnPlayer(it);
        bool onMonkey = inv.PermActiveOnMonkey(it);

        // v3.5.29: terkunci kalau sudah dimakan di run ini (atau sedang aktif di salah satu target)
        bool locked = IsEatenThisRun(it) || onPlayer || onMonkey;

        bool canPlayer = !locked && inv.CanUsePermanent(it);
        bool canMonkey = !locked && inv.CanFeedMonkeyPermanent(it);

        string playerLabel = onPlayer ? "Active" : (locked ? "Locked" : "Player");
        string monkeyLabel = onMonkey ? "Active"
                           : (locked ? "Locked"
                           : (!inv.MonkeyAlive ? "—" : "Monkey"));

        Item_Data captured = it;
        DetailButton(card.transform, font, playerLabel, cGreen, !canPlayer, 18.5f,
            () =>
            {
                if (inv.UsePermanent(captured))
                {
                    MarkEaten(captured);
                    if (refresh != null) refresh();
                }
            });
        DetailButton(card.transform, font, monkeyLabel, cOrange, !canMonkey, -18.5f,
            () =>
            {
                if (inv.FeedMonkeyPermanent(captured))
                {
                    MarkEaten(captured);
                    if (fedMonkey != null) fedMonkey();
                }
            });
    }

    static void DetailButton(Transform parent, TMP_FontAsset font, string text, Color col, bool disabled, float y, Action click)
    {
        var b = Box(parent, "Btn", disabled ? W(0.07f) : col, Color.clear, 6);
        Place(b.rectTransform, MR, MR, new Vector2(-12f, y), new Vector2(92f, 32f));
        Txt(b.transform, font, text, 12f, disabled ? cTextMute : cInk, TextAlignmentOptions.Center, true, 2.5f);
        if (disabled) return;
        Hoverable(b, Brighten(col), Color.clear, 0.96f);
        Click(b, () => click());
    }
}