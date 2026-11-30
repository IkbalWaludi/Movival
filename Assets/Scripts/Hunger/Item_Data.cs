using UnityEngine;

/// <summary>
/// Data satu jenis item (ScriptableObject). Buat lewat:
/// Project > klik kanan > Create > Movival > Item Data.
/// Saat ini hanya tipe Food. Tipe lain bisa ditambah di enum Item_Type.
/// </summary>
public enum Item_Type { Food }

[CreateAssetMenu(menuName = "Movival/Item Data", fileName = "Item_New")]
public class Item_Data : ScriptableObject
{
    [Header("Umum")]
    public string itemName = "Food";
    [TextArea] public string description = "Makanan.";
    public Sprite icon;
    public Color color = new Color(.27f, .88f, .63f);
    public Item_Type type = Item_Type.Food;
    [Min(1)] public int maxStack = 5;

    [Header("Efek Food")]
    [Tooltip("Hunger yang dipulihkan saat dimakan.")]
    [Min(0)] public int hungerRestore = 25;
    [Tooltip("Health yang dipulihkan saat dimakan (0 = tidak ada).")]
    [Min(0)] public int healAmount = 0;

    [Header("Suara (opsional)")]
    public AudioClip useSfx;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    /// <summary>Teks statistik singkat untuk kartu di UI.</summary>
    public string StatsText
    {
        get
        {
            string s = "Hunger +" + hungerRestore;
            if (healAmount > 0) s += "  |  HP +" + healAmount;
            return s;
        }
    }
}