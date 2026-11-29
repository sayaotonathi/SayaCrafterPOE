using SayaCrafter.Core.Flows;
using SayaCrafter.Core.Items;

namespace SayaCrafter.Core.Engine;

/// <summary>流程引擎對遊戲的全部需求。實作可以是真的滑鼠鍵盤，也可以是測試用的模擬器。</summary>
public interface IGameDriver
{
    /// <summary>對物品使用一次通貨。</summary>
    void UseCurrency(string currency, bool holdShift, CancellationToken ct);

    /// <summary>
    /// 複製物品文字。<paramref name="previousText"/> 不為 null 時，會等到文字與它不同（或逾時）才回傳，
    /// 避免在伺服器回應前讀到舊物品。讀不到時回傳 null。
    /// </summary>
    string? ReadItemText(string? previousText, CancellationToken ct);

    /// <summary>放開所有按住的按鍵。無論流程如何結束都會被呼叫。</summary>
    void ReleaseAll();
}

public enum RunOutcome { Success, Failed, LimitReached, Cancelled }

public sealed record RunResult(RunOutcome Outcome, string Message, int Actions, IReadOnlyDictionary<string, int> CurrencyUsed, Item? LastItem);

public sealed class FlowRunner(Flow flow, IGameDriver driver, ItemParser parser, Action<string>? log = null)
{
    /// <summary>連續幾次使用通貨後物品文字都沒變就中止（通常代表沒點到，或通貨用完）。</summary>
    public int MaxStaleReads { get; set; } = 3;

    public RunResult Run(CancellationToken ct)
    {
        var used = new Dictionary<string, int>();
        int actions = 0;
        Item? item = null;

        RunResult End(RunOutcome o, string msg)
        {
            log?.Invoke($"結束（{o}）：{msg}");
            return new RunResult(o, msg, actions, used, item);
        }

        try
        {
            flow.Validate();
            var text = driver.ReadItemText(null, ct);
            if (string.IsNullOrWhiteSpace(text)) return End(RunOutcome.Failed, "讀不到物品文字，請確認做裝位置上有物品");
            item = parser.Parse(text);

            var stepId = flow.StartId;
            int idle = 0, stale = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var step = flow.GetStep(stepId);

                if (step.Use is { } currency)
                {
                    if (actions >= flow.MaxActions)
                        return End(RunOutcome.LimitReached, $"已達通貨使用上限 {flow.MaxActions} 次");

                    driver.UseCurrency(currency, step.HoldShift, ct);
                    actions++;
                    used[currency] = used.GetValueOrDefault(currency) + 1;

                    var newText = driver.ReadItemText(text, ct);
                    if (string.IsNullOrWhiteSpace(newText)) return End(RunOutcome.Failed, "使用通貨後讀不到物品文字");
                    if (newText == text)
                    {
                        stale++;
                        log?.Invoke($"#{actions} {currency}：物品文字沒有變化（{stale}/{MaxStaleReads}）");
                        if (stale >= MaxStaleReads)
                            return End(RunOutcome.Failed, $"連續 {stale} 次使用通貨後物品都沒變化，可能沒點到、通貨用完或位置設定錯誤");
                    }
                    else stale = 0;

                    text = newText;
                    item = parser.Parse(text);
                    idle = 0;
                    log?.Invoke($"#{actions} {currency} → {Summarize(item)}");
                }
                else if (++idle > flow.Steps.Count)
                {
                    return End(RunOutcome.Failed, $"流程在不使用通貨的步驟間無限循環（停在「{step.Id}」）");
                }

                var ctx = new EvalContext(item, flow);
                var next = step.Transitions.FirstOrDefault(t => t.When is null || t.When.Evaluate(ctx));
                if (next is null) return End(RunOutcome.Failed, $"步驟「{step.Id}」沒有任何條件成立，也沒有預設的 goto");
                if (next.Goto == Flow.Success) return End(RunOutcome.Success, $"在步驟「{step.Id}」達成條件");
                if (next.Goto == Flow.Fail) return End(RunOutcome.Failed, $"在步驟「{step.Id}」走到 @fail");
                stepId = next.Goto;
            }
        }
        catch (OperationCanceledException)
        {
            return End(RunOutcome.Cancelled, "使用者中止");
        }
        catch (FlowException ex)
        {
            return End(RunOutcome.Failed, ex.Message);
        }
        finally
        {
            driver.ReleaseAll();
        }
    }

    private static string Summarize(Item item)
    {
        var mods = item.HasAffixInfo ? item.Mods.Where(m => m.IsAffix) : item.Mods.Where(m => m.Kind == ModKind.Unknown);
        return $"{item.Rarity}: " + string.Join(" | ", mods.Select(m => string.Join(" / ", m.Lines.Select(l => l.Raw))));
    }
}
