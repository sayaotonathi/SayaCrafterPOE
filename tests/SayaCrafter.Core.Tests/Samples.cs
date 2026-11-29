namespace SayaCrafter.Core.Tests;

internal static class Samples
{
    // 舊版原始碼註解裡的一般複製（Ctrl+C）範例
    public const string PlainZh = """
        稀有度: 稀有
        暴風 護頸索
        簡純護身符
        --------
        品質 (生命和魔力詞綴): +20% (augmented)
        --------
        需求:
        等級: 60
        --------
        物品等級: 85
        --------
        配置 起源 (enchant)
        --------
        允許前綴 -1 (implicit)
        允許後綴 -1 (implicit)
        --------
        獲得等級 22 的清晰技能
        增加 23% 閃避值
        減少 7% 魔力保留
        增加 25% 最大能量護盾 (crafted)
        --------
        塑者之物
        """;

    public static string AdvancedEn(string rarity, params string[] modBlocks) => $"""
        Item Class: Body Armours
        Rarity: {rarity}
        Test Item
        Vaal Regalia
        --------
        Item Level: 86
        --------
        {string.Join("\n", modBlocks)}
        """;

    public const string Life89 = "{ Prefix Modifier \"Prime\" (Tier: 2) — Life }\n+89(80-89) to maximum Life";
    public const string Life45 = "{ Prefix Modifier \"Hale\" (Tier: 6) — Life }\n+45(40-49) to maximum Life";
    public const string ColdRes = "{ Suffix Modifier \"of the Yeti\" (Tier: 4) — Elemental, Cold, Resistance }\n+30(24-29) to Cold Resistance\n(Hint text)";
    public const string Evasion = "{ Suffix Modifier \"of Test\" (Tier: 1) — Defences }\n25(20-26)% increased Evasion Rating";
    public const string Hybrid = "{ Prefix Modifier \"Mammoth's\" (Tier: 3) — Defences, Life }\n30(27-32)% increased Energy Shield\n+25(23-28) to maximum Life";
}
