using SayaCrafter.Core.Flows;
using SayaCrafter.Core.Items;

namespace SayaCrafter.Core.Tests;

public class ParserTests
{
    private readonly ItemParser _p = new();

    [Fact]
    public void Plain_copy_reads_rarity_and_lines()
    {
        var item = _p.Parse(Samples.PlainZh);
        Assert.Equal(Rarity.Rare, item.Rarity);
        Assert.False(item.HasAffixInfo);
        var eva = item.Mods.Single(m => m.Lines[0].Raw.Contains("閃避值"));
        Assert.Equal([23d], eva.Lines[0].Values);
        var crafted = item.Mods.Single(m => m.Crafted);
        Assert.Equal("增加 25% 最大能量護盾", crafted.Lines[0].Raw);
        Assert.Contains(item.Mods, m => m.Kind == ModKind.Implicit);
    }

    [Fact]
    public void Plain_copy_matches_old_style_condition_text()
    {
        var item = _p.Parse(Samples.PlainZh);
        Assert.True(new ModSpec { Text = "增加%閃避值", Min = 20 }.Matches(item));
        Assert.True(new ModSpec { Text = "增加 % 閃避值", Min = 23, Max = 23 }.Matches(item));
        Assert.False(new ModSpec { Text = "增加%閃避值", Min = 24 }.Matches(item));
        Assert.False(new ModSpec { Text = "不存在的詞綴" }.Matches(item));
    }

    [Fact]
    public void Duplicate_lines_do_not_throw()
    {
        var item = _p.Parse("稀有度: 魔法\nX\n--------\n增加 10% 傷害\n增加 20% 傷害");
        Assert.Equal(2, item.Mods.Count);
        Assert.True(new ModSpec { Text = "增加%傷害", Min = 20 }.Matches(item));
    }

    [Fact]
    public void Advanced_copy_reads_kind_tier_and_strips_ranges()
    {
        var item = _p.Parse(Samples.AdvancedEn("Rare", Samples.Life89, Samples.ColdRes, Samples.Hybrid));
        Assert.True(item.HasAffixInfo);
        Assert.Equal(Rarity.Rare, item.Rarity);
        Assert.Equal(2, item.PrefixCount);
        Assert.Equal(1, item.SuffixCount);

        var life = item.Mods[0];
        Assert.Equal(ModKind.Prefix, life.Kind);
        Assert.Equal(2, life.Tier);
        Assert.Equal("Prime", life.Name);
        Assert.Equal([89d], life.Lines[0].Values);

        Assert.Single(item.Mods[1].Lines); // 說明文字行被忽略
        Assert.Equal(2, item.Mods[2].Lines.Count); // 複合詞兩行屬於同一條詞綴
    }

    [Fact]
    public void Spec_filters_by_kind_tier_and_value()
    {
        var item = _p.Parse(Samples.AdvancedEn("Rare", Samples.Life89, Samples.ColdRes));
        Assert.True(new ModSpec { Text = "+# to maximum Life", Min = 80, Kind = AffixKind.Prefix, MaxTier = 2 }.Matches(item));
        Assert.False(new ModSpec { Text = "+# to maximum Life", Kind = AffixKind.Suffix }.Matches(item));
        Assert.False(new ModSpec { Text = "+# to maximum Life", MaxTier = 1 }.Matches(item));
        Assert.False(new ModSpec { Text = "+# to maximum Life", Min = 90 }.Matches(item));
    }

    [Fact]
    public void Negative_values_are_parsed()
    {
        var item = _p.Parse("Rarity: Magic\nX\n--------\n-10% to Fire Resistance\nAdds 3 to 7 Fire Damage");
        Assert.Equal([-10d], item.Mods[0].Lines[0].Values);
        Assert.Equal([3d, 7d], item.Mods[1].Lines[0].Values);
        Assert.True(new ModSpec { Text = "Adds # to # Fire Damage", Min = 7, ValueIndex = 1 }.Matches(item));
    }

    [Fact]
    public void Empty_text_gives_empty_item()
    {
        Assert.Empty(_p.Parse("").Mods);
        Assert.Empty(_p.Parse(null).Mods);
    }
}
