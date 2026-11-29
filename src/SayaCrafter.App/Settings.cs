using System.IO;
using System.Text.Json;
using SayaCrafter.Core.Flows;
using SayaCrafter.Core.Items;

namespace SayaCrafter.App;

/// <summary>遊戲視窗 client 區域內的相對位置（0~1），換解析度不必重設。</summary>
public sealed record RelPoint(double X, double Y);

public sealed class PositionEntry
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class AppSettings
{
    public const string ItemKey = "@item";

    public string WindowTitle { get; set; } = "Path of Exile";
    /// <summary>true 用 Ctrl+Alt+C（有前後綴與階級資訊），false 用 Ctrl+C。</summary>
    public bool AdvancedCopy { get; set; } = true;

    /// <summary>滑鼠移動後等待（毫秒）。</summary>
    public int AfterMoveMs { get; set; } = 40;
    /// <summary>按鍵／滑鼠按下到放開的時間。太短遊戲可能在同一幀內看不到。</summary>
    public int PressMs { get; set; } = 40;
    /// <summary>每次點擊後等待。</summary>
    public int AfterClickMs { get; set; } = 40;
    /// <summary>送出複製後，等剪貼簿更新的上限。</summary>
    public int CopyTimeoutMs { get; set; } = 300;
    /// <summary>使用通貨後，等物品文字變化的上限（要大於網路延遲）。</summary>
    public int ChangeTimeoutMs { get; set; } = 600;

    public string? LastFlow { get; set; }
    public ParserOptions Parser { get; set; } = new();

    public List<PositionEntry> Positions { get; set; } =
    [
        new() { Key = ItemKey, Label = "做裝物品" },
        new() { Key = "transmutation", Label = "蛻變石" },
        new() { Key = "alteration", Label = "改造石" },
        new() { Key = "augmentation", Label = "增幅石" },
        new() { Key = "regal", Label = "富豪石" },
        new() { Key = "scouring", Label = "重鑄石" },
        new() { Key = "chaos", Label = "混沌石" },
        new() { Key = "alchemy", Label = "點金石" },
        new() { Key = "chance", Label = "機會石" },
    ];

    public RelPoint? Find(string key)
    {
        var e = Positions.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
        return e is null || (e.X == 0 && e.Y == 0) ? null : new RelPoint(e.X, e.Y);
    }

    public static string BaseDir => AppContext.BaseDirectory;
    public static string FlowDir => Path.Combine(BaseDir, "flows");
    private static string FilePath => Path.Combine(BaseDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Flow.JsonOptions) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // 設定檔壞掉就用預設值，原檔留著讓使用者自己看
        }
        return new();
    }

    public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Flow.JsonOptions));
}
