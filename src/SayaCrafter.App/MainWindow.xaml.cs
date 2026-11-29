using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using SayaCrafter.Core.Engine;
using SayaCrafter.Core.Flows;
using SayaCrafter.Core.Items;

namespace SayaCrafter.App;

public sealed class PositionRow : INotifyPropertyChanged
{
    private string _key = "", _label = "";
    private double _x, _y;
    public string Key { get => _key; set => Set(ref _key, value); }
    public string Label { get => _label; set => Set(ref _label, value); }
    public double X { get => _x; set => Set(ref _x, value); }
    public double Y { get => _y; set => Set(ref _y, value); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

public partial class MainWindow : Window
{
    private const int HotkeyStart = 1, HotkeyStop = 2, HotkeyCapture = 3;
    private const int MaxLogLines = 1000;

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly ObservableCollection<PositionRow> _positions = [];
    private nint _hwnd;
    private CancellationTokenSource? _cts;
    private PositionRow? _capturing;

    public MainWindow()
    {
        InitializeComponent();
        foreach (var p in _settings.Positions)
            _positions.Add(new PositionRow { Key = p.Key, Label = p.Label, X = p.X, Y = p.Y });
        PositionGrid.ItemsSource = _positions;
        SettingsToUi();
        Native.InputFailed += msg => Dispatcher.BeginInvoke(() => Log(msg));
        Loaded += (_, _) => RefreshFlows();
    }

    // ---------- 熱鍵 ----------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)!.AddHook(WndProc);
        if (!Native.RegisterHotKey(_hwnd, HotkeyStart, Native.VK_F2)) Log("F2 熱鍵註冊失敗（可能被其他程式佔用），請改用按鈕開始");
        if (!Native.RegisterHotKey(_hwnd, HotkeyStop, Native.VK_F3)) Log("F3 熱鍵註冊失敗（可能被其他程式佔用），請改用按鈕停止");
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts?.Cancel();
        Native.UnregisterHotKey(_hwnd, HotkeyStart);
        Native.UnregisterHotKey(_hwnd, HotkeyStop);
        Native.UnregisterHotKey(_hwnd, HotkeyCapture);
        base.OnClosed(e);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != Native.WM_HOTKEY) return 0;
        handled = true;
        switch ((int)wParam)
        {
            case HotkeyStart: StartRun(); break;
            case HotkeyStop: StopRun(); break;
            case HotkeyCapture: FinishCapture(); break;
        }
        return 0;
    }

    // ---------- 執行 ----------

    private string? SelectedFlowPath =>
        FlowCombo.SelectedItem is string name ? Path.Combine(AppSettings.FlowDir, name) : null;

    private void RefreshFlows()
    {
        Directory.CreateDirectory(AppSettings.FlowDir);
        var files = Directory.GetFiles(AppSettings.FlowDir, "*.json").Select(Path.GetFileName).Order().ToList();
        var keep = FlowCombo.SelectedItem as string ?? _settings.LastFlow;
        FlowCombo.ItemsSource = files;
        FlowCombo.SelectedItem = files.Contains(keep) ? keep : files.FirstOrDefault();
    }

    private void RefreshFlows_Click(object sender, RoutedEventArgs e) => RefreshFlows();

    private void FlowCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        EditorMessage.Text = "";
        if (SelectedFlowPath is not { } path || !File.Exists(path))
        {
            FlowEditor.Text = "";
            FlowInfo.Text = "";
            return;
        }
        var json = File.ReadAllText(path);
        FlowEditor.Text = json;
        SaveAsName.Text = Path.GetFileNameWithoutExtension(path);
        FlowInfo.Text = Describe(json);
    }

    private static string Describe(string json)
    {
        try
        {
            var f = Flow.FromJson(json);
            var currencies = f.Steps.Where(s => s.Use is not null).Select(s => s.Use!).Distinct();
            return $"{f.Name}｜{f.Steps.Count} 個步驟｜上限 {f.MaxActions} 次｜使用通貨：{string.Join("、", currencies)}";
        }
        catch (FlowException ex)
        {
            return "流程檔有問題：" + ex.Message;
        }
    }

    private void Start_Click(object sender, RoutedEventArgs e) => StartRun();
    private void Stop_Click(object sender, RoutedEventArgs e) => StopRun();
    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogList.Items.Clear();

    private void StartRun()
    {
        if (_cts is not null || _capturing is not null) return;
        if (SelectedFlowPath is not { } path) { Log("沒有選擇流程"); return; }

        Flow flow;
        try
        {
            flow = Flow.FromJson(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is FlowException or IOException)
        {
            Log("流程無法載入：" + ex.Message);
            return;
        }
        if (!UiToSettings()) return;

        var game = Native.FindWindow(_settings.WindowTitle);
        if (game == 0) { Log($"找不到標題為「{_settings.WindowTitle}」的視窗"); return; }
        Native.SetForegroundWindow(game);

        _settings.LastFlow = Path.GetFileName(path);
        var cts = _cts = new CancellationTokenSource();
        SetRunning(true, $"執行中：{flow.Name}");
        Log($"開始：{flow.Name}");

        // 獨立的 STA 執行緒：UI 不會被卡住，剪貼簿也能直接在上面讀
        var thread = new Thread(() =>
        {
            RunResult result;
            try
            {
                cts.Token.WaitHandle.WaitOne(300); // 等遊戲視窗切到前景
                var driver = new Win32Driver(_settings, LogFromWorker);
                result = new FlowRunner(flow, driver, new ItemParser(_settings.Parser), LogFromWorker).Run(cts.Token);
            }
            catch (Exception ex)
            {
                result = new RunResult(RunOutcome.Failed, "未預期的錯誤：" + ex, 0, new Dictionary<string, int>(), null);
                LogFromWorker(result.Message);
            }
            Dispatcher.BeginInvoke(() => OnRunFinished(result));
        })
        { IsBackground = true, Name = "FlowRunner" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private void StopRun() => _cts?.Cancel();

    private void OnRunFinished(RunResult r)
    {
        _cts?.Dispose();
        _cts = null;
        var used = string.Join("、", r.CurrencyUsed.Select(kv => $"{kv.Key}×{kv.Value}"));
        Log($"共使用通貨 {r.Actions} 次{(used.Length > 0 ? $"（{used}）" : "")}");
        SetRunning(false, r.Outcome switch
        {
            RunOutcome.Success => "完成：" + r.Message,
            RunOutcome.Cancelled => "已中止",
            RunOutcome.LimitReached => r.Message,
            _ => "失敗：" + r.Message,
        });
    }

    private void SetRunning(bool running, string status)
    {
        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
        StatusText.Text = status;
    }

    private void LogFromWorker(string message) => Dispatcher.BeginInvoke(() => Log(message));

    private void Log(string message)
    {
        if (LogList.Items.Count >= MaxLogLines) LogList.Items.RemoveAt(0);
        LogList.Items.Add($"{DateTime.Now:HH:mm:ss.fff}  {message}");
        LogList.ScrollIntoView(LogList.Items[^1]);
    }

    // ---------- 流程編輯 ----------

    private bool ValidateEditor()
    {
        try
        {
            Flow.FromJson(FlowEditor.Text);
            EditorMessage.Foreground = System.Windows.Media.Brushes.Green;
            EditorMessage.Text = "流程格式正確";
            return true;
        }
        catch (FlowException ex)
        {
            EditorMessage.Foreground = System.Windows.Media.Brushes.Firebrick;
            EditorMessage.Text = ex.Message;
            return false;
        }
    }

    private void ValidateFlow_Click(object sender, RoutedEventArgs e) => ValidateEditor();

    private void SaveFlow_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFlowPath is { } path) SaveEditorTo(path);
    }

    private void SaveFlowAs_Click(object sender, RoutedEventArgs e)
    {
        var name = SaveAsName.Text.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            EditorMessage.Foreground = System.Windows.Media.Brushes.Firebrick;
            EditorMessage.Text = "檔名不合法";
            return;
        }
        SaveEditorTo(Path.Combine(AppSettings.FlowDir, name + ".json"));
    }

    private void SaveEditorTo(string path)
    {
        if (!ValidateEditor()) return;
        var text = FlowEditor.Text;
        File.WriteAllText(path, text);
        _settings.LastFlow = Path.GetFileName(path);
        RefreshFlows();
        FlowCombo.SelectedItem = Path.GetFileName(path);
        FlowInfo.Text = Describe(text);
        EditorMessage.Foreground = System.Windows.Media.Brushes.Green;
        EditorMessage.Text = "已儲存 " + Path.GetFileName(path);
    }

    // ---------- 位置 ----------

    private void AddPosition_Click(object sender, RoutedEventArgs e) =>
        _positions.Add(new PositionRow { Key = "new-currency", Label = "新通貨" });

    private void RemovePosition_Click(object sender, RoutedEventArgs e)
    {
        if (PositionGrid.SelectedItem is PositionRow row && row.Key != AppSettings.ItemKey) _positions.Remove(row);
    }

    private void Capture_Click(object sender, RoutedEventArgs e)
    {
        if (_cts is not null || _capturing is not null) return;
        if (((FrameworkElement)sender).DataContext is not PositionRow row) return;
        if (!Native.RegisterHotKey(_hwnd, HotkeyCapture, Native.VK_F1))
        {
            StatusText.Text = "F1 熱鍵註冊失敗（可能被其他程式佔用）";
            return;
        }
        _capturing = row;
        StatusText.Text = $"擷取「{row.Label}」：把滑鼠移到遊戲內的目標上按 F1";
        var game = Native.FindWindow(WindowTitleBox.Text);
        if (game != 0) Native.SetForegroundWindow(game);
    }

    private void FinishCapture()
    {
        Native.UnregisterHotKey(_hwnd, HotkeyCapture);
        var row = _capturing;
        _capturing = null;
        if (row is null) return;

        var game = Native.FindWindow(WindowTitleBox.Text);
        if (game == 0) { StatusText.Text = "找不到遊戲視窗，擷取取消"; return; }
        var size = Native.ClientSize(game);
        var p = Native.ScreenToClient(game, Native.CursorPos);
        if (size.Width <= 0 || size.Height <= 0 || p.X < 0 || p.Y < 0 || p.X >= size.Width || p.Y >= size.Height)
        {
            StatusText.Text = "滑鼠不在遊戲畫面內，擷取取消";
            return;
        }
        row.X = (double)p.X / size.Width;
        row.Y = (double)p.Y / size.Height;
        StatusText.Text = $"已擷取「{row.Label}」（記得按儲存設定）";
        Activate();
    }

    // ---------- 設定 ----------

    private void SettingsToUi()
    {
        WindowTitleBox.Text = _settings.WindowTitle;
        AfterMoveBox.Text = _settings.AfterMoveMs.ToString();
        PressBox.Text = _settings.PressMs.ToString();
        AfterClickBox.Text = _settings.AfterClickMs.ToString();
        CopyTimeoutBox.Text = _settings.CopyTimeoutMs.ToString();
        ChangeTimeoutBox.Text = _settings.ChangeTimeoutMs.ToString();
        AdvancedCopyBox.IsChecked = _settings.AdvancedCopy;
    }

    private bool UiToSettings()
    {
        PositionGrid.CommitEdit(DataGridEditingUnit.Row, true);
        bool Num(TextBox box, int min, int max, out int value) =>
            int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;

        if (!Num(AfterMoveBox, 0, 5000, out var move) || !Num(PressBox, 1, 5000, out var press) ||
            !Num(AfterClickBox, 0, 5000, out var click) || !Num(CopyTimeoutBox, 20, 10000, out var copy) ||
            !Num(ChangeTimeoutBox, 0, 30000, out var change))
        {
            StatusText.Text = "設定頁的時間數值不合法";
            Log("設定頁的時間數值不合法");
            return false;
        }
        _settings.WindowTitle = WindowTitleBox.Text;
        _settings.AfterMoveMs = move;
        _settings.PressMs = press;
        _settings.AfterClickMs = click;
        _settings.CopyTimeoutMs = copy;
        _settings.ChangeTimeoutMs = change;
        _settings.AdvancedCopy = AdvancedCopyBox.IsChecked == true;
        _settings.Positions = _positions.Select(p => new PositionEntry { Key = p.Key.Trim(), Label = p.Label, X = p.X, Y = p.Y }).ToList();
        return true;
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!UiToSettings()) return;
        try
        {
            _settings.Save();
            StatusText.Text = "設定已儲存";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = "設定儲存失敗：" + ex.Message;
        }
    }

    private void ParseClipboard_Click(object sender, RoutedEventArgs e)
    {
        string text;
        try
        {
            text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ParseOutput.Text = "剪貼簿被其他程式佔用，請再按一次";
            return;
        }
        if (text.Length == 0) { ParseOutput.Text = "剪貼簿沒有文字"; return; }

        var item = new ItemParser(_settings.Parser).Parse(text);
        var sb = new StringBuilder();
        sb.AppendLine($"稀有度：{item.Rarity}");
        sb.AppendLine(item.HasAffixInfo
            ? $"進階複製：前綴 {item.PrefixCount}、後綴 {item.SuffixCount}"
            : "一般複製（沒有前後綴資訊，affixes 條件與 kind／maxTier 限制無法使用）");
        foreach (var mod in item.Mods)
        {
            sb.AppendLine(mod.ToString());
            foreach (var line in mod.Lines)
                sb.AppendLine($"    比對字串「{line.Key}」 數值 [{string.Join(", ", line.Values)}]");
        }
        ParseOutput.Text = sb.ToString();
    }
}
