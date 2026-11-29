using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SayaCrafter.Core.Flows;

public sealed class FlowException(string message) : Exception(message);

/// <summary>
/// 一份做裝流程：由步驟組成的狀態機。
/// 每個步驟先執行動作（使用某種通貨，可省略），讀取物品，再依序檢查 transitions，
/// 第一個條件成立的決定下一步。
/// </summary>
public sealed class Flow
{
    public const string Success = "@success";
    public const string Fail = "@fail";

    public string Name { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>起始步驟 id；省略時為第一個步驟。</summary>
    public string? Start { get; set; }
    /// <summary>最多使用幾次通貨。</summary>
    public int MaxActions { get; set; } = 500;
    /// <summary>具名的詞綴清單，供 count 條件引用。</summary>
    public Dictionary<string, List<ModSpec>> Groups { get; set; } = [];
    public List<Step> Steps { get; set; } = [];

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        AllowOutOfOrderMetadataProperties = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static Flow FromJson(string json)
    {
        Flow flow;
        try
        {
            flow = JsonSerializer.Deserialize<Flow>(json, JsonOptions) ?? throw new FlowException("流程檔是空的");
        }
        catch (JsonException ex)
        {
            throw new FlowException($"流程 JSON 格式錯誤：{ex.Message}");
        }
        flow.Validate();
        return flow;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public string StartId => Start ?? Steps.FirstOrDefault()?.Id ?? throw new FlowException("流程沒有任何步驟");

    public Step GetStep(string id) =>
        Steps.FirstOrDefault(s => s.Id == id) ?? throw new FlowException($"找不到步驟「{id}」");

    /// <summary>檢查流程結構，有問題時丟出列出所有錯誤的 <see cref="FlowException"/>。</summary>
    public void Validate()
    {
        var errors = new List<string>();
        if (Steps.Count == 0) errors.Add("流程沒有任何步驟");
        if (MaxActions <= 0) errors.Add("maxActions 必須大於 0");

        var ids = new HashSet<string>();
        foreach (var s in Steps)
        {
            if (string.IsNullOrWhiteSpace(s.Id)) errors.Add("有步驟沒有 id");
            else if (s.Id.StartsWith('@')) errors.Add($"步驟 id「{s.Id}」不能以 @ 開頭");
            else if (!ids.Add(s.Id)) errors.Add($"步驟 id「{s.Id}」重複");
        }
        if (Start is not null && !ids.Contains(Start)) errors.Add($"起始步驟「{Start}」不存在");

        foreach (var s in Steps)
        {
            if (s.Transitions.Count == 0) errors.Add($"步驟「{s.Id}」沒有任何 transitions");
            foreach (var t in s.Transitions)
            {
                if (t.Goto is not (Success or Fail) && !ids.Contains(t.Goto))
                    errors.Add($"步驟「{s.Id}」跳往不存在的步驟「{t.Goto}」");
                foreach (var c in Flatten(t.When))
                {
                    if (c is CountCondition cc && !Groups.ContainsKey(cc.Group))
                        errors.Add($"步驟「{s.Id}」引用不存在的詞綴群組「{cc.Group}」");
                    if (c is ModCondition mc && string.IsNullOrWhiteSpace(mc.Mod.Text))
                        errors.Add($"步驟「{s.Id}」的 mod 條件沒有填 text");
                    if (c is NotCondition { Condition: null })
                        errors.Add($"步驟「{s.Id}」的 not 條件沒有填 condition");
                }
            }
        }
        foreach (var (name, specs) in Groups)
            if (specs.Any(m => string.IsNullOrWhiteSpace(m.Text)))
                errors.Add($"詞綴群組「{name}」有空白的 text");

        if (errors.Count > 0) throw new FlowException(string.Join("\n", errors));
    }

    private static IEnumerable<Condition> Flatten(Condition? c)
    {
        if (c is null) yield break;
        yield return c;
        foreach (var child in c.Children.SelectMany(Flatten)) yield return child;
    }
}

public sealed class Step
{
    public string Id { get; set; } = "";
    /// <summary>要使用的通貨名稱（對應位置設定）；省略表示這一步只做判斷。</summary>
    public string? Use { get; set; }
    /// <summary>按住 Shift 連續使用（下一步若還是同一種通貨就不必重拿）。</summary>
    public bool HoldShift { get; set; }
    public List<Transition> Transitions { get; set; } = [];
}

public sealed class Transition
{
    /// <summary>成立條件；省略表示無條件成立（通常放最後當預設）。</summary>
    public Condition? When { get; set; }
    /// <summary>下一個步驟 id，或 "@success"／"@fail"。</summary>
    public string Goto { get; set; } = Flow.Fail;
}
