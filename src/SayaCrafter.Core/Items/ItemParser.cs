using System.Globalization;
using System.Text.RegularExpressions;

namespace SayaCrafter.Core.Items;

/// <summary>
/// 把遊戲複製出來的物品文字解析成 <see cref="Item"/>。
/// 支援進階複製（Ctrl+Alt+C，有 { 前綴/後綴 } 標頭）與一般複製（Ctrl+C）。
/// </summary>
public sealed partial class ItemParser(ParserOptions? options = null)
{
    private readonly ParserOptions _o = options ?? new ParserOptions();
    private Regex? _tier;

    // 進階複製的數值範圍，例如 35(30-39)、-5(-10--3)、1.5(1.2–1.8)
    [GeneratedRegex(@"\(\s*-?\d+(?:\.\d+)?\s*[-–—]\s*-?\d+(?:\.\d+)?\s*\)")]
    private static partial Regex RangeRegex();

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"[\d\.\s#]+")]
    private static partial Regex KeyStripRegex();

    [GeneratedRegex(@"^-{4,}\s*$")]
    private static partial Regex SeparatorRegex();

    /// <summary>比對用正規化：去掉範圍、數字、空白、#。使用者輸入的條件文字也用同一個函式處理。</summary>
    public static string NormalizeKey(string text) =>
        KeyStripRegex().Replace(RangeRegex().Replace(text, ""), "");

    public Item Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new Item();

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var sections = new List<List<string>> { new() };
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (SeparatorRegex().IsMatch(line)) sections.Add([]);
            else if (line.Length > 0) sections[^1].Add(line);
        }
        sections.RemoveAll(s => s.Count == 0);

        var rarity = Rarity.Unknown;
        foreach (var line in sections.SelectMany(s => s))
        {
            var label = _o.RarityLabels.FirstOrDefault(l => line.StartsWith(l, StringComparison.OrdinalIgnoreCase));
            if (label is null) continue;
            _o.RarityNames.TryGetValue(line[label.Length..].Trim(), out rarity);
            break;
        }

        bool advanced = sections.Any(s => s.Any(IsHeader));
        var mods = advanced ? ParseAdvanced(sections) : ParsePlain(sections);
        return new Item { RawText = text, Rarity = rarity, HasAffixInfo = advanced, Mods = mods };
    }

    private static bool IsHeader(string line) => line.StartsWith('{') && line.EndsWith('}');

    private List<Mod> ParseAdvanced(List<List<string>> sections)
    {
        var mods = new List<Mod>();
        foreach (var section in sections)
        {
            Mod? current = null;
            foreach (var line in section)
            {
                if (IsHeader(line))
                {
                    current = CreateFromHeader(line);
                    mods.Add(current);
                }
                else if (current is not null && !(line.StartsWith('(') && line.EndsWith(')'))) // 括號行是遊戲的說明文字
                {
                    current.Lines.Add(MakeLine(StripTags(line, out _, out _, out _)));
                }
            }
        }
        return mods;
    }

    private Mod CreateFromHeader(string header)
    {
        bool Has(string[] keys) => keys.Any(k => header.Contains(k, StringComparison.OrdinalIgnoreCase));
        var kind = Has(_o.PrefixKeywords) ? ModKind.Prefix
                 : Has(_o.SuffixKeywords) ? ModKind.Suffix
                 : Has(_o.ImplicitKeywords) ? ModKind.Implicit
                 : Has(_o.EnchantKeywords) ? ModKind.Enchant
                 : ModKind.Other;
        _tier ??= new Regex(_o.TierPattern, RegexOptions.IgnoreCase);
        var tm = _tier.Match(header);
        var q1 = header.IndexOf('"');
        var q2 = q1 >= 0 ? header.IndexOf('"', q1 + 1) : -1;
        return new Mod
        {
            Kind = kind,
            Name = q2 > q1 ? header[(q1 + 1)..q2] : null,
            Tier = tm.Success ? int.Parse(tm.Groups[1].Value, CultureInfo.InvariantCulture) : null,
            Crafted = Has(_o.CraftedKeywords),
            Fractured = Has(_o.FracturedKeywords),
        };
    }

    /// <summary>
    /// 一般複製沒有前後綴資訊：第一個區塊（名稱）以外的每一行都當成候選詞綴，種類為 Unknown。
    /// 條件以文字比對，所以需求、物品等級等行不會誤中，除非使用者刻意寫了那些文字。
    /// </summary>
    private List<Mod> ParsePlain(List<List<string>> sections)
    {
        var mods = new List<Mod>();
        foreach (var line in sections.Skip(1).SelectMany(s => s))
        {
            var text = StripTags(line, out var kind, out var crafted, out var fractured);
            mods.Add(new Mod { Kind = kind, Crafted = crafted, Fractured = fractured, Lines = [MakeLine(text)] });
        }
        return mods;
    }

    private string StripTags(string line, out ModKind kind, out bool crafted, out bool fractured)
    {
        kind = ModKind.Unknown; crafted = false; fractured = false;
        bool changed = true;
        while (changed)
        {
            changed = false;
            if (TryStrip(ref line, _o.ImplicitTags)) { kind = ModKind.Implicit; changed = true; }
            if (TryStrip(ref line, _o.EnchantTags)) { kind = ModKind.Enchant; changed = true; }
            if (TryStrip(ref line, _o.CraftedTags)) { crafted = true; changed = true; }
            if (TryStrip(ref line, _o.FracturedTags)) { fractured = true; changed = true; }
            if (TryStrip(ref line, _o.IgnoredTags)) changed = true;
        }
        return line;
    }

    private static bool TryStrip(ref string line, string[] tags)
    {
        foreach (var tag in tags)
        {
            if (!line.EndsWith(tag, StringComparison.OrdinalIgnoreCase)) continue;
            line = line[..^tag.Length].TrimEnd();
            return true;
        }
        return false;
    }

    private static ModLine MakeLine(string text)
    {
        var noRange = RangeRegex().Replace(text, "");
        var values = new List<double>();
        foreach (Match m in NumberRegex().Matches(noRange))
        {
            var v = double.Parse(m.Value, CultureInfo.InvariantCulture);
            // 緊貼數字前的 '-' 視為負號（例如 "-10% 火焰抗性"）
            if (m.Index > 0 && noRange[m.Index - 1] == '-' && (m.Index == 1 || !char.IsLetterOrDigit(noRange[m.Index - 2])))
                v = -v;
            values.Add(v);
        }
        return new ModLine(noRange, NormalizeKey(noRange), values);
    }
}
