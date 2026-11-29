namespace SayaCrafter.Core.Items;

public enum Rarity { Unknown, Normal, Magic, Rare, Unique }

public enum ModKind { Unknown, Prefix, Suffix, Implicit, Enchant, Other }

/// <summary>一條詞綴（進階複製時，複合詞的多行會合併在同一個 Mod）。</summary>
public sealed class Mod
{
    public ModKind Kind { get; init; } = ModKind.Unknown;
    public string? Name { get; init; }
    public int? Tier { get; init; }
    public bool Crafted { get; init; }
    public bool Fractured { get; init; }
    public List<ModLine> Lines { get; init; } = [];

    /// <summary>是否佔用前/後綴欄位（一般前後綴與工藝詞）。</summary>
    public bool IsAffix => Kind is ModKind.Prefix or ModKind.Suffix;

    public override string ToString() =>
        $"[{Kind}{(Tier is { } t ? $" T{t}" : "")}] {string.Join(" / ", Lines.Select(l => l.Raw))}";
}

/// <summary>詞綴的一行文字。</summary>
/// <param name="Raw">原始文字（已去除範圍標示與尾端標籤）。</param>
/// <param name="Key">比對用字串：去掉數字與空白。</param>
/// <param name="Values">行內出現的數字，依序。</param>
public sealed record ModLine(string Raw, string Key, IReadOnlyList<double> Values);

public sealed class Item
{
    public string RawText { get; init; } = "";
    public Rarity Rarity { get; init; } = Rarity.Unknown;
    /// <summary>true 表示來源是進階複製（Ctrl+Alt+C），前後綴資訊可信。</summary>
    public bool HasAffixInfo { get; init; }
    public List<Mod> Mods { get; init; } = [];

    public int PrefixCount => Mods.Count(m => m.Kind == ModKind.Prefix);
    public int SuffixCount => Mods.Count(m => m.Kind == ModKind.Suffix);
}
