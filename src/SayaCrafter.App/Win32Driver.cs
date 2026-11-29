using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using SayaCrafter.Core.Engine;
using SayaCrafter.Core.Flows;

namespace SayaCrafter.App;

/// <summary>用真的滑鼠鍵盤操作遊戲。必須在 STA 執行緒上使用（讀剪貼簿需要）。</summary>
internal sealed class Win32Driver(AppSettings settings, Action<string> log) : IGameDriver
{
    private nint _hwnd;
    private bool _shiftDown;
    private string? _heldCurrency;

    public void UseCurrency(string currency, bool holdShift, CancellationToken ct)
    {
        EnsureGameActive();
        var item = Resolve(AppSettings.ItemKey, "做裝物品");

        // Shift 還按著、手上還是同一種通貨：直接再點一次物品
        if (holdShift && _shiftDown && _heldCurrency == currency)
        {
            MoveTo(item, ct);
            Click(right: false, ct);
            return;
        }

        ReleaseShift();
        var pos = Resolve(currency, currency);
        MoveTo(pos, ct);
        Click(right: true, ct);

        if (holdShift)
        {
            Native.Key(Native.VK_LSHIFT, down: true);
            _shiftDown = true;
            _heldCurrency = currency;
            Wait(settings.PressMs, ct);
        }

        MoveTo(item, ct);
        Click(right: false, ct);
    }

    public string? ReadItemText(string? previousText, CancellationToken ct)
    {
        EnsureGameActive();
        MoveTo(Resolve(AppSettings.ItemKey, "做裝物品"), ct);

        // 使用通貨後物品要等伺服器回應才會變：重複複製直到文字不同，或超過上限
        var sw = Stopwatch.StartNew();
        string? last = null;
        while (true)
        {
            var text = CopyOnce(ct);
            if (text is not null)
            {
                last = text;
                if (previousText is null || text != previousText) return text;
            }
            if (sw.ElapsedMilliseconds >= settings.ChangeTimeoutMs) return last;
            Wait(30, ct);
        }
    }

    public void ReleaseAll()
    {
        try
        {
            ReleaseShift();
            Native.Key(Native.VK_LCONTROL, down: false);
            Native.Key(Native.VK_LMENU, down: false);
        }
        catch (Exception ex)
        {
            log($"放開按鍵時發生錯誤：{ex.Message}");
        }
    }

    private void ReleaseShift()
    {
        if (_shiftDown) Native.Key(Native.VK_LSHIFT, down: false);
        _shiftDown = false;
        _heldCurrency = null;
    }

    /// <summary>送一次複製，等剪貼簿序號變化後讀取。逾時回傳 null。</summary>
    private string? CopyOnce(CancellationToken ct)
    {
        uint before = Native.ClipboardSequence;

        Native.Key(Native.VK_LCONTROL, down: true);
        if (settings.AdvancedCopy) Native.Key(Native.VK_LMENU, down: true);
        try
        {
            Wait(15, ct);
            Native.Key(Native.VK_C, down: true);
            Wait(settings.PressMs, ct);
        }
        finally
        {
            Native.Key(Native.VK_C, down: false);
            if (settings.AdvancedCopy) Native.Key(Native.VK_LMENU, down: false);
            Native.Key(Native.VK_LCONTROL, down: false);
        }

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < settings.CopyTimeoutMs)
        {
            if (Native.ClipboardSequence != before) return ReadClipboard(ct);
            Wait(5, ct);
        }
        return null;
    }

    /// <summary>剪貼簿同時只能被一個程式開啟，被佔用時稍等重試。</summary>
    private static string? ReadClipboard(CancellationToken ct)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                return System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : null;
            }
            catch (ExternalException)
            {
                Wait(10, ct);
            }
        }
        return null;
    }

    private void EnsureGameActive()
    {
        if (!Native.IsWindow(_hwnd))
        {
            _hwnd = Native.FindWindow(settings.WindowTitle);
            if (_hwnd == 0) throw new FlowException($"找不到標題為「{settings.WindowTitle}」的視窗");
        }
        // 遊戲不在前景就停：避免使用者切到別的視窗時還在亂點
        if (Native.GetForegroundWindow() != _hwnd)
            throw new FlowException("遊戲視窗不在前景，已中止");
    }

    private Point Resolve(string key, string label)
    {
        var rel = settings.Find(key) ?? throw new FlowException($"尚未設定「{label}」的位置");
        var size = Native.ClientSize(_hwnd);
        return Native.ClientToScreen(_hwnd, new Point((int)Math.Round(rel.X * size.Width), (int)Math.Round(rel.Y * size.Height)));
    }

    private void MoveTo(Point screen, CancellationToken ct)
    {
        // SendInput 的絕對座標有 1px 左右的捨入誤差，已經在目標上就不必再移
        var cur = Native.CursorPos;
        if (Math.Abs(cur.X - screen.X) <= 2 && Math.Abs(cur.Y - screen.Y) <= 2) return;
        Native.MoveMouse(screen);
        Wait(settings.AfterMoveMs, ct);
    }

    private void Click(bool right, CancellationToken ct)
    {
        Native.MouseButton(right, down: true);
        try { Wait(settings.PressMs, ct); }
        finally { Native.MouseButton(right, down: false); }
        Wait(settings.AfterClickMs, ct);
    }

    /// <summary>可被中止的等待：按下停止時立刻醒來。</summary>
    private static void Wait(int ms, CancellationToken ct)
    {
        if (ms > 0) ct.WaitHandle.WaitOne(ms);
        ct.ThrowIfCancellationRequested();
    }
}
