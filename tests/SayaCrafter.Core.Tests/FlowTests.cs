using SayaCrafter.Core.Engine;
using SayaCrafter.Core.Flows;
using SayaCrafter.Core.Items;
using static SayaCrafter.Core.Tests.Samples;

namespace SayaCrafter.Core.Tests;

/// <summary>照劇本回傳物品文字的假遊戲：每用一次通貨就換成下一段文字。</summary>
internal sealed class ScriptedDriver(string initial, params string[] afterEachUse) : IGameDriver
{
    private readonly Queue<string> _next = new(afterEachUse);
    private string _current = initial;
    public List<string> Used { get; } = [];
    public List<bool> Shift { get; } = [];
    public bool Released { get; private set; }

    public void UseCurrency(string currency, bool holdShift, CancellationToken ct)
    {
        Used.Add(currency);
        Shift.Add(holdShift);
        if (_next.Count > 0) _current = _next.Dequeue();
    }

    public string? ReadItemText(string? previousText, CancellationToken ct) => _current;
    public void ReleaseAll() => Released = true;
}

public class FlowTests
{
    private static Flow Load(string name) =>
        Flow.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "flows", name)));

    private static RunResult Run(Flow flow, ScriptedDriver d) => new FlowRunner(flow, d, new ItemParser()).Run(default);

    public static TheoryData<string> PresetFiles() =>
        new(Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "flows"), "*.json").Select(Path.GetFileName)!);

    [Theory, MemberData(nameof(PresetFiles))]
    public void Presets_load_validate_and_roundtrip(string file)
    {
        var flow = Load(file);
        Flow.FromJson(flow.ToJson());
    }

    private static Flow EnglishAltFlow()
    {
        var flow = Load("alt-aug-regal.json");
        flow.Groups["stop"] = [new() { Text = "+# to maximum Life", Min = 80 }, new() { Text = "#% increased Evasion Rating", Min = 20 }];
        flow.Groups["aug"] = [new() { Text = "+# to maximum Life", Min = 80 }];
        flow.Groups["regal"] = [new() { Text = "+# to maximum Life", Min = 80 }, new() { Text = "#% increased Evasion Rating", Min = 20 }];
        return flow;
    }

    [Fact]
    public void Alt_aug_regal_full_path()
    {
        var d = new ScriptedDriver(
            AdvancedEn("Normal"),
            AdvancedEn("Magic", Life45),                    // 蛻變：沒中
            AdvancedEn("Magic", ColdRes),                   // 改造：沒中
            AdvancedEn("Magic", Life89),                    // 改造：中一條且有空詞綴 → 增幅
            AdvancedEn("Magic", Life89, ColdRes),           // 增幅：沒中第二條 → 繼續改造
            AdvancedEn("Magic", Life89, Evasion),           // 改造：兩條都中
            "unused");
        var r = Run(EnglishAltFlow(), d);

        Assert.Equal(RunOutcome.Success, r.Outcome);
        Assert.Equal(["transmutation", "alteration", "alteration", "augmentation", "alteration"], d.Used);
        Assert.True(d.Shift[1]);
        Assert.False(d.Shift[3]);
        Assert.True(d.Released);
    }

    [Fact]
    public void Alt_aug_regal_regal_miss_scours_and_restarts()
    {
        var flow = EnglishAltFlow();
        flow.Groups["regal"] = [new() { Text = "+# to maximum Life", Min = 80 }];
        ((CountCondition)flow.GetStep("judge").Transitions[1].When!).Min = 1;
        flow.MaxActions = 4;

        var d = new ScriptedDriver(
            AdvancedEn("Magic", Life89, ColdRes),           // 起始：符合富豪條件
            AdvancedEn("Rare", Life89, ColdRes, Hybrid),    // 富豪：沒中
            AdvancedEn("Normal"),                           // 重鑄
            AdvancedEn("Magic", Life45),                    // 蛻變
            AdvancedEn("Magic", ColdRes));                  // 改造 → 之後達上限
        var r = Run(flow, d);

        Assert.Equal(["regal", "scouring", "transmutation", "alteration"], d.Used);
        Assert.Equal(RunOutcome.LimitReached, r.Outcome);
    }

    [Fact]
    public void Already_matching_item_uses_nothing()
    {
        var d = new ScriptedDriver(AdvancedEn("Rare", Life89, Evasion));
        var r = Run(EnglishAltFlow(), d);
        Assert.Equal(RunOutcome.Success, r.Outcome);
        Assert.Empty(d.Used);
    }

    [Fact]
    public void Chance_flow_stops_on_unique()
    {
        var d = new ScriptedDriver(AdvancedEn("Magic", Life45), AdvancedEn("Normal"), AdvancedEn("Rare", Life45), AdvancedEn("Normal"), AdvancedEn("Unique"));
        var r = Run(Load("chance-scour.json"), d);
        Assert.Equal(RunOutcome.Success, r.Outcome);
        Assert.Equal(["scouring", "chance", "scouring", "chance"], d.Used);
    }

    [Fact]
    public void Unchanged_item_aborts_instead_of_clicking_forever()
    {
        var flow = Load("chaos.json");
        var d = new ScriptedDriver(PlainZh);
        var r = Run(flow, d);
        Assert.Equal(RunOutcome.Failed, r.Outcome);
        Assert.Equal(3, r.Actions);
        Assert.True(d.Released);
    }

    [Fact]
    public void Affix_condition_without_advanced_copy_fails_clearly()
    {
        var flow = Load("alt-aug-regal.json");
        flow.Groups["aug"] = [new() { Text = "增加%閃避值" }];
        var r = Run(flow, new ScriptedDriver("稀有度: 魔法\nX\n--------\n增加 23% 閃避值"));
        Assert.Equal(RunOutcome.Failed, r.Outcome);
        Assert.Contains("進階複製", r.Message);
    }

    [Fact]
    public void Cancellation_releases_keys()
    {
        var d = new ScriptedDriver(AdvancedEn("Normal"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = new FlowRunner(Load("chance-scour.json"), d, new ItemParser()).Run(cts.Token);
        Assert.Equal(RunOutcome.Cancelled, r.Outcome);
        Assert.True(d.Released);
    }

    [Fact]
    public void Idle_loop_is_detected()
    {
        var flow = Flow.FromJson("""
            { "steps": [
                { "id": "a", "transitions": [ { "goto": "b" } ] },
                { "id": "b", "transitions": [ { "goto": "a" } ] } ] }
            """);
        Assert.Equal(RunOutcome.Failed, Run(flow, new ScriptedDriver(PlainZh)).Outcome);
    }

    [Theory]
    [InlineData("""{ "steps": [] }""", "沒有任何步驟")]
    [InlineData("""{ "steps": [ { "id": "a", "transitions": [ { "goto": "nope" } ] } ] }""", "不存在的步驟")]
    [InlineData("""{ "steps": [ { "id": "a", "transitions": [ { "when": { "type": "count", "group": "g" }, "goto": "@success" } ] } ] }""", "不存在的詞綴群組")]
    [InlineData("""{ "steps": [ { "id": "a", "transitions": [] }, { "id": "a", "transitions": [ { "goto": "@fail" } ] } ] }""", "重複")]
    [InlineData("""{ "steps": [ """, "JSON 格式錯誤")]
    public void Invalid_flows_are_rejected(string json, string expected)
    {
        var ex = Assert.Throws<FlowException>(() => Flow.FromJson(json));
        Assert.Contains(expected, ex.Message);
    }
}
