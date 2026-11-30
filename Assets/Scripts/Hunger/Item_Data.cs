using UnityEngine;

/// <summary>
/// Data satu jenis item (ScriptableObject). Buat lewat:
/// Project > klik kanan > Create > Movival > Item Data.
/// Tipe Food muncul di Backpack > Food, tipe Drink di Backpack > Drink.
/// Efeknya dipakai apa adanya, jadi satu item boleh memulihkan hunger, thirst, dan HP sekaligus
/// (mis. semangka: hunger 10 + thirst 15).
/// </summary>
public enum Item_Type { Food, Drink }

[CreateAssetMenu(menuName = "Movival/Item Data", fileName = "Item_New")]
public class Item_Data : ScriptableObject
{
    [Header("Umum")]
    public string itemName = "Food";
    [TextArea] public string description = "Makanan.";
    public Sprite icon;
    public Color color = new Color(.27f, .88f, .63f);
    [Tooltip("Food = tab Food di Backpack, Drink = tab Drink. Menentukan juga hotkey: X (Food) / V (Drink).")]
    public Item_Type type = Item_Type.Food;
    [Min(1)] public int maxStack = 5;

    [Header("Efek")]
    [Tooltip("Hunger yang dipulihkan saat dipakai (0 = tidak ada). Untuk minuman biasanya 0.")]
    [Min(0)] public int hungerRestore = 25;
    [Tooltip("Thirst yang dipulihkan saat dipakai (0 = tidak ada). Untuk makanan biasanya 0.")]
    [Min(0)] public int thirstRestore = 0;
    [Tooltip("Health yang dipulihkan saat dipakai (0 = tidak ada).")]
    [Min(0)] public int healAmount = 0;

    [Header("Suara (opsional)")]
    public AudioClip useSfx;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    /// <summary>Teks statistik singkat untuk kartu di UI.</summary>
    public string StatsText
    {
        get
        {
            string s = "";
            if (hungerRestore > 0) s += "Hunger +" + hungerRestore;
            if (thirstRestore > 0) s += (s.Length > 0 ? "  |  " : "") + "Thirst +" + thirstRestore;
            if (healAmount > 0) s += (s.Length > 0 ? "  |  " : "") + "HP +" + healAmount;
            return s.Length > 0 ? s : "-";
        }
    }
}