using System.Globalization;
using UnityEngine;

public enum Upgrade_Type
{
    MaxHealth,          // +max health player (sekaligus mengisi sebesar itu)
    PlayerDamage,       // +damage Klik Kiri (stunned damage ikut naik 2x)
    PlayerAttackSpeed,  // cooldown Klik Kiri dikurangi (value 0.15 = -15%)
    PlayerDashSpeed,    // +kecepatan dash player
    PlayerMoveSpeed,    // +kecepatan jalan player
    AttackRange,        // +Target Range player dan monyet
    MonkeyDamage,       // +damage Klik Kanan (monyet)
    MonkeyStunTime,     // +durasi stun dari monyet (detik)
    MonkeyCooldown,     // cooldown monyet dikurangi (value 0.15 = -15%)
    MonkeyMaxHealth,    // +max health monyet (sekaligus mengisi)
    HealPlayer,         // heal player sebesar value (HP)
    HealMonkey          // heal monyet sebesar value (HP)
}

/// <summary>
/// Data satu jenis upgrade (dipilih acak saat level up). Satu asset = satu upgrade.
/// Project > Create > Movival > Upgrade Data. Daftarkan ke Upgrade_Manager.pool.
/// </summary>
[CreateAssetMenu(fileName = "Upgrade_New", menuName = "Movival/Upgrade Data")]
public class Upgrade_Data : ScriptableObject
{
    public string upgradeName = "New Upgrade";
    [TextArea(2, 4)] public string description;
    public Sprite icon;
    public Color color = new Color(1f, 0.62f, 0.27f);

    [Header("Efek")]
    public Upgrade_Type type;
    public float value = 1f;

    [Header("Undian")]
    [Tooltip("Bobot peluang muncul (makin besar makin sering). 0 = tidak pernah muncul.")]
    [Min(0f)] public float weight = 10f;
    [Tooltip("Batas berapa kali boleh diambil. 0 = tanpa batas.")]
    [Min(0)] public int maxStacks = 0;

    static string N(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
    static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

    /// <summary>Teks statistik singkat untuk kartu UI.</summary>
    public string StatsText
    {
        get
        {
            switch (type)
            {
                case Upgrade_Type.MaxHealth:         return "Max Health +" + Mathf.RoundToInt(value);
                case Upgrade_Type.PlayerDamage:      return "Damage +" + Mathf.Max(1, Mathf.RoundToInt(value));
                case Upgrade_Type.PlayerAttackSpeed: return "Cooldown -" + Pct(value);
                case Upgrade_Type.PlayerDashSpeed:   return "Dash Speed +" + N(value);
                case Upgrade_Type.PlayerMoveSpeed:   return "Move Speed +" + N(value);
                case Upgrade_Type.AttackRange:       return "Range +" + N(value);
                case Upgrade_Type.MonkeyDamage:      return "Monkey Damage +" + Mathf.Max(1, Mathf.RoundToInt(value));
                case Upgrade_Type.MonkeyStunTime:    return "Stun +" + N(value) + "s";
                case Upgrade_Type.MonkeyCooldown:    return "Monkey Cooldown -" + Pct(value);
                case Upgrade_Type.MonkeyMaxHealth:   return "Monkey Health +" + Mathf.RoundToInt(value);
                case Upgrade_Type.HealPlayer:        return "Heal " + Mathf.RoundToInt(value) + " HP";
                case Upgrade_Type.HealMonkey:        return "Heal Monkey " + Mathf.RoundToInt(value) + " HP";
            }
            return string.Empty;
        }
    }
}
