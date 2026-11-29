namespace SayaCrafter.Core.Items;

/// <summary>
/// 解析用的關鍵字。遊戲文字依語系不同，所以全部可在設定檔覆寫。
/// 預設同時放了英文與繁中（繁中關鍵字為推測值，請用實際複製的文字確認）。
/// </summary>
public sealed class ParserOptions
{
    public string[] RarityLabels { get; set; } = ["Rarity:", "稀有度:", "稀有度："];
    public Dictionary<string, Rarity> RarityNames { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Normal"] = Rarity.Normal, ["Magic"] = Rarity.Magic, ["Rare"] = Rarity.Rare, ["Unique"] = Rarity.Unique,
        ["普通"] = Rarity.Normal, ["魔法"] = Rarity.Magic, ["稀有"] = Rarity.Rare, ["傳奇"] = Rarity.Unique,
    };

    // 進階複製標頭 { ... } 內的關鍵字
    public string[] PrefixKeywords { get; set; } = ["Prefix", "前綴"];
    public string[] SuffixKeywords { get; set; } = ["Suffix", "後綴"];
    public string[] ImplicitKeywords { get; set; } = ["Implicit", "固定", "隱性"];
    public string[] EnchantKeywords { get; set; } = ["Enchant", "附魔"];
    public string[] CraftedKeywords { get; set; } = ["Crafted", "工藝"];
    public string[] FracturedKeywords { get; set; } = ["Fractured", "破裂"];
    /// <summary>抓階級數字的 regex，第一個群組是數字。</summary>
    public string TierPattern { get; set; } = @"(?:Tier|Rank|階級|等階|階)\s*[:：]\s*(\d+)";

    // 一般複製時行尾的標籤，例如 "(implicit)"
    public string[] ImplicitTags { get; set; } = ["(implicit)"];
    public string[] EnchantTags { get; set; } = ["(enchant)"];
    public string[] CraftedTags { get; set; } = ["(crafted)"];
    public string[] FracturedTags { get; set; } = ["(fractured)"];
    public string[] IgnoredTags { get; set; } = ["(augmented)", "(scourge)"];
}
