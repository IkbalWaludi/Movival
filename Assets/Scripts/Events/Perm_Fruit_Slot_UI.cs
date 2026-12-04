using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UI_Style;

/// <summary>
/// Static helper UI (pola sama seperti Log_Page): slot khusus Power Fruit PERMANEN di tab Backpack (v3.5.28).
/// Dipanggil Menu_UI.FillBackpack tepat di bawah slot coin. Tidak dihitung di "used / total slots" dan tidak masuk quickbar.
/// Tiap buah punya tombol Player dan Monkey: memanggil Power_Fruit_Controller.Equip. Buah TIDAK habis dan bisa dipasang
/// ulang kapan saja (mis. setelah diganti buah lain). Kalau belum punya buah permanen, tidak menggambar apa pun.
/// </summary>
public static class Perm_Fruit_Slot_UI
{
    const float RowH = 46f;
    const float HeaderH = 30f;

    public static void Build(RectTransform content, TMP_FontAsset font, Player_Inventory inv, Action refresh)
    {
        if (content == null || inv == null) return;

        var items = Perm_Fruit_Store.Owned();
        if (items.Count == 0) return;

        var card = Box(content, "PermFruitSlot", W(0.05f), W(0.09f), 8);
        card.gameObject.AddComponent<LayoutElement>().preferredHeight = HeaderH + RowH * items.Count + 8f;

        var title = Txt(card.transform, font, "Permanent Fruits", 13f, cText, TextAlignmentOptions.TopLeft, true, 1.5f);
        Place(title.rectTransform, TL, TL, new Vector2(12f, -9f), new Vector2(200f, 20f));
        var cap = Txt(card.transform, font, "Not in quickbar, never used up", 11f, cTextMute, TextAlignmentOptions.TopRight, false);
        Place(cap.rectTransform, TR, TR, new Vector2(-12f, -10f), new Vector2(200f, 18f));

        float rowW = MainModalSize.x - 28f - 16f;   // lebar isi modal (440 - 2 x 14) dikurangi padding kartu
        bool monkeyAlive = inv.MonkeyAlive;
        Power_Fruit_Controller playerPf = inv.GetComponent<Power_Fruit_Controller>();
        Power_Fruit_Controller monkeyPf = (monkeyAlive && inv.monkeyHealth != null) ? inv.monkeyHealth.GetComponent<Power_Fruit_Controller>() : null;

        for (int i = 0; i < items.Count; i++)
        {
            Item_Data it = items[i];

            var row = R("Row", card.transform);
            Place(row, TL, TL, new Vector2(8f, -HeaderH - i * RowH), new Vector2(rowW, RowH - 4f));

            var ico = Box(row, "Ico", W(0.07f), Color.clear, 6);
            Place(ico.rectTransform, ML, ML, new Vector2(2f, 0f), new Vector2(36f, 36f));
            if (it.icon != null)
            {
                var ir = R("Icon", ico.transform);
                Stretch(ir, 3f, 3f, 3f, 3f);
                var img = ir.gameObject.AddComponent<Image>();
                img.sprite = it.icon;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            else
            {
                string letter = string.IsNullOrEmpty(it.itemName) ? "?" : it.itemName.Substring(0, 1).ToUpper();
                Txt(ico.transform, font, letter, 16f, cText);
            }

            var nm = Txt(row, font, it.itemName, 13f, cText, TextAlignmentOptions.Left, true, 1.5f);
            Place(nm.rectTransform, ML, ML, new Vector2(46f, 0f), new Vector2(150f, 20f));

            bool playerActive = playerPf != null && playerPf.Active == it.powerFruit && it.powerDuration <= 0f;
            bool monkeyActive = monkeyPf != null && monkeyPf.Active == it.powerFruit && it.powerDuration <= 0f;

            Item_Data captured = it;
            SmallButton(row, font, playerActive ? "Active" : "Player", cGreen, playerActive, -76f,
                () => { EquipPlayer(inv, captured); if (refresh != null) refresh(); });
            SmallButton(row, font, !monkeyAlive ? "—" : (monkeyActive ? "Active" : "Monkey"), cOrange, !monkeyAlive || monkeyActive, 0f,
                () => { EquipMonkey(inv, captured); if (refresh != null) refresh(); });
        }
    }

    static void SmallButton(Transform parent, TMP_FontAsset font, string text, Color col, bool disabled, float x, Action click)
    {
        var b = Box(parent, "Btn", disabled ? W(0.07f) : col, Color.clear, 6);
        Place(b.rectTransform, MR, MR, new Vector2(x, 0f), new Vector2(70f, 28f));
        Txt(b.transform, font, text, 11f, disabled ? cTextMute : cInk, TextAlignmentOptions.Center, true, 1.5f);
        if (disabled) return;
        Hoverable(b, Brighten(col), Color.clear, 0.96f);
        Click(b, () => click());
    }

    static void EquipPlayer(Player_Inventory inv, Item_Data it)
    {
        if (inv == null || it == null) return;
        var pf = inv.GetComponent<Power_Fruit_Controller>();
        if (pf == null) pf = inv.gameObject.AddComponent<Power_Fruit_Controller>();
        pf.Equip(it);
    }

    static void EquipMonkey(Player_Inventory inv, Item_Data it)
    {
        if (inv == null || it == null || !inv.MonkeyAlive || inv.monkeyHealth == null) return;
        var pf = inv.monkeyHealth.GetComponent<Power_Fruit_Controller>();
        if (pf == null) pf = inv.monkeyHealth.gameObject.AddComponent<Power_Fruit_Controller>();
        pf.Equip(it);
    }
}
