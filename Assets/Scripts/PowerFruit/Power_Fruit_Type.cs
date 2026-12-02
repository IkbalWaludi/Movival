/// <summary>
/// Jenis kekuatan Power Fruit. Dipilih di Item_Data (tipe PowerFruit).
/// </summary>
public enum Power_Fruit_Type
{
    None = 0,
    ElectricBanana = 1,
    FireApple = 2,
    ShadowBerry = 3
}

/// <summary>Teks bantu untuk UI / info Power Fruit.</summary>
public static class Power_Fruit_Info
{
    public static string DisplayName(Power_Fruit_Type t)
    {
        switch (t)
        {
            case Power_Fruit_Type.ElectricBanana: return "Electric Banana";
            case Power_Fruit_Type.FireApple: return "Fire Apple";
            case Power_Fruit_Type.ShadowBerry: return "Shadow Berry";
        }
        return "-";
    }

    public static string ShortText(Power_Fruit_Type t, float duration)
    {
        string s;
        switch (t)
        {
            case Power_Fruit_Type.ElectricBanana: s = "Zap chain"; break;
            case Power_Fruit_Type.FireApple: s = "Burn + fire trail"; break;
            case Power_Fruit_Type.ShadowBerry: s = "Shadow strike"; break;
            default: return "-";
        }
        return s + (duration > 0f ? "  |  " + duration.ToString("0.#") + "s" : "  |  Until replaced");
    }
}
