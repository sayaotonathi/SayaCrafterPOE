using System.Text.Json.Serialization;
using SayaCrafter.Core.Items;

namespace SayaCrafter.Core.Flows;

public enum AffixKind { Any, Prefix, Suffix }

/// <summary>一條詞綴需求：文字（數字與空白會被忽略）加上數值範圍等限制。</summary>
public sealed class ModSpec
{
    public string Text { get; set; } = "";
    public double? Min { get; set; }
    public double? Max { get; set; }
    /// <summary>用該行第幾個數字比較（0 起算）。</summary>
    public int ValueIndex { get; set; }
    /// <summary>限定前綴或後綴（需要進階複製）。</summary>
    public AffixKind Kind { get; set; } = AffixKind.Any;
    /// <summary>階級上限，例如 2 表示只接受 T1、T2（需要進階複製）。</summary>
    public int? MaxTier { get; set; }
    public bool Enabled { get; set; } = true;

    private string? _key, _keySource;

    public bool Matches(Item item)
    {
        if (!ReferenceEquals(_keySource, Text)) { _key = ItemParser.NormalizeKey(Text); _keySource = Text; }
        if (string.IsNullOrEmpty(_key)) return false;

        foreach (var mod in item.Mods)
        {
            if (Kind == AffixKind.Prefix && mod.Kind != ModKind.Prefix) continue;
            if (Kind == AffixKind.Suffix && mod.Kind != ModKind.Suffix) continue;
            if (MaxTier is { } mt && !(mod.Tier <= mt)) continue;
            foreach (var line in mod.Lines)
            {
                if (!line.Key.Contains(_key, StringComparison.OrdinalIgnoreCase)) continue;
                if (Min is null && Max is null) return true;
                if (ValueIndex >= line.Values.Count) continue;
                var v = line.Values[ValueIndex];
                if ((Min is null || v >= Min) && (Max is null || v <= Max)) return true;
            }
        }
        return false;
    }
}

public sealed record EvalContext(Item Item, Flow Flow);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CountCondition), "count")]
[JsonDerivedType(typeof(ModCondition), "mod")]
[JsonDerivedType(typeof(RarityCondition), "rarity")]
[JsonDerivedType(typeof(AffixCountCondition), "affixes")]
[JsonDerivedType(typeof(AllCondition), "all")]
[JsonDerivedType(typeof(AnyCondition), "any")]
[JsonDerivedType(typeof(NotCondition), "not")]
public abstract class Condition
{
    public abstract bool Evaluate(EvalContext ctx);
    public virtual IEnumerable<Condition> Children => [];
}

/// <summary>某個詞綴群組中，符合的條數落在 [Min, Max]。</summary>
public sealed class CountCondition : Condition
{
    public string Group { get; set; } = "";
    public int Min { get; set; } = 1;
    public int? Max { get; set; }

    public override bool Evaluate(EvalContext ctx)
    {
        if (!ctx.Flow.Groups.TryGetValue(Group, out var specs))
            throw new FlowException($"找不到詞綴群組「{Group}」");
        int n = specs.Count(s => s.Enabled && s.Matches(ctx.Item));
        return n >= Min && (Max is null || n <= Max);
    }
}

/// <summary>物品上有符合指定需求的詞綴。</summary>
public sealed class ModCondition : Condition
{
    public ModSpec Mod { get; set; } = new();
    public override bool Evaluate(EvalContext ctx) => Mod.Matches(ctx.Item);
}

public sealed class RarityCondition : Condition
{
    public Rarity Is { get; set; }
    public override bool Evaluate(EvalContext ctx)
    {
        if (ctx.Item.Rarity == Rarity.Unknown)
            throw new FlowException("無法辨識物品稀有度，請檢查解析關鍵字設定（parser.rarityLabels / rarityNames）");
        return ctx.Item.Rarity == Is;
    }
}

/// <summary>前綴／後綴／兩者合計的數量落在 [Min, Max]。需要進階複製。</summary>
public sealed class AffixCountCondition : Condition
{
    public AffixKind Kind { get; set; } = AffixKind.Any;
    public int? Min { get; set; }
    public int? Max { get; set; }

    public override bool Evaluate(EvalContext ctx)
    {
        if (!ctx.Item.HasAffixInfo)
            throw new FlowException("「affixes」條件需要進階複製（Ctrl+Alt+C）才能計算前後綴數量");
        int n = Kind switch
        {
            AffixKind.Prefix => ctx.Item.PrefixCount,
            AffixKind.Suffix => ctx.Item.SuffixCount,
            _ => ctx.Item.PrefixCount + ctx.Item.SuffixCount,
        };
        return (Min is null || n >= Min) && (Max is null || n <= Max);
    }
}

public sealed class AllCondition : Condition
{
    public List<Condition> Of { get; set; } = [];
    public override bool Evaluate(EvalContext ctx) => Of.All(c => c.Evaluate(ctx));
    public override IEnumerable<Condition> Children => Of;
}

public sealed class AnyCondition : Condition
{
    public List<Condition> Of { get; set; } = [];
    public override bool Evaluate(EvalContext ctx) => Of.Any(c => c.Evaluate(ctx));
    public override IEnumerable<Condition> Children => Of;
}

public sealed class NotCondition : Condition
{
    public Condition? Condition { get; set; }
    public override bool Evaluate(EvalContext ctx) => !(Condition?.Evaluate(ctx) ?? false);
    public override IEnumerable<Condition> Children => Condition is null ? [] : [Condition];
}
