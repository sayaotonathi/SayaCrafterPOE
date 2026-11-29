# SayaCrafterPOE

Path of Exile 的做裝輔助工具：對物品重複使用通貨、讀取剪貼簿上的物品文字、依條件決定下一步。
只送滑鼠鍵盤輸入與讀剪貼簿，不讀寫遊戲記憶體。

## 專案目標

舊版（`AutoCraft/`，.NET Framework 4.7.2 WinForms，Win7 時代寫的）邏輯寫死、難維護，
而且在 Win10/Win11 上按鍵會中途失效或完全不生效。目標是把它修好並改成可維護的架構：

1. **在 Win11 上穩定運作**，不只在作者的電腦上能跑。
2. **操作步驟可自訂順序與條件**，不再是四個寫死的腳本。
3. **好維護**：新增一種通貨或條件不必改十幾個地方；核心邏輯可以不開遊戲就測試。

作者有 C#、JavaScript、SQL 經驗，不是初學者。回覆與程式註解用繁體中文。

## 現況

- 已用 .NET 10 重寫，第一階段完成：編譯通過、核心單元測試通過。
- **WPF 介面與輸入層尚未在 Windows 或遊戲裡實測過**（開發環境是 Linux，只能編譯）。
- 舊版 `AutoCraft/` 以及已進 git 的 `bin/`、`obj/`、`packages/`、`.vs/` 都保留未動，是否刪除由作者決定。

### 待作者實測／確認

- 繁中版進階複製（Ctrl+Alt+C）標頭裡「前綴／後綴／階級」的實際用字。
  `ParserOptions` 的繁中預設值是推測的，拿到實際複製的文字後要修正預設值並補測試。
- 按住 Shift 連續使用時送出的是 Ctrl+Alt+Shift+C，遊戲是否仍會複製。
- `SendInput`（scan code）遊戲是否吃得到。

### 尚未做

- 圖形化的流程編輯器（目前是 JSON 文字框加驗證）。等流程格式確認合用後再做。
- 熱鍵自訂（目前固定 F1 擷取位置、F2 開始、F3 停止）。

## 架構

| 路徑 | 內容 |
| --- | --- |
| `src/SayaCrafter.Core` | 物品解析（`Items/`）、流程與條件模型（`Flows/`）、流程引擎（`Engine/`）。`net10.0`，不依賴 Windows |
| `src/SayaCrafter.App` | WPF 介面、Win32 輸入層。`net10.0-windows` |
| `tests/SayaCrafter.Core.Tests` | xunit 測試 |
| `flows/` | 預設流程 JSON，建置時複製到輸出目錄 |
| `AutoCraft/` | 舊版，僅供參考，不要修改 |

流程是 JSON 狀態機：每個步驟先使用通貨（可省略），讀物品，再依序檢查 `transitions`，
第一個成立的決定下一步。格式說明在 `README.md`。

引擎只透過 `IGameDriver` 接觸遊戲；`Win32Driver` 是真實作，測試用 `ScriptedDriver` 模擬。

## 設計決定（不要改回去）

這些是針對舊版實際出過的問題做的決定：

- **不用鍵盤鉤子**（`WH_KEYBOARD_LL`）。熱鍵用 `RegisterHotKey`。
  舊版的鉤子因為 UI 執行緒被卡住而逾時、被系統靜默移除，是按鍵失效的主因。
- **流程跑在獨立的 STA 背景執行緒**，不可以 `Invoke` 回 UI 執行緒執行。
  UI 更新只用 `Dispatcher.BeginInvoke`。停止用 `CancellationToken`，等待用 `ct.WaitHandle.WaitOne`，不用 `Thread.Sleep` 或 `Thread.Abort`。
- **輸入一律用 `SendInput` 加 scan code**，不用 `keybd_event`、`mouse_event`、`SendKeys`。
  按下與放開要成對並間隔一段時間；`SendInput` 的回傳值要檢查。
- **Win32 宣告由 CsWin32 產生**（`NativeMethods.txt`），集中在 `Native.cs`，不手寫結構。
- **剪貼簿不靠固定延遲**：送出複製後輪詢 `GetClipboardSequenceNumber`；使用通貨後要等物品文字改變或逾時，
  避免讀到伺服器回應前的舊物品而把洗到的詞綴蓋掉。
- **無論流程如何結束都要放開按鍵**（`IGameDriver.ReleaseAll` 在 `finally` 呼叫）。
- **遊戲視窗不在前景就中止**，不要繼續送輸入。
- **座標用遊戲 client 區域的比例儲存**，程式宣告 PerMonitorV2 DPI 感知。
- **遊戲文字依語系不同**，辨識用的關鍵字都放在 `ParserOptions`，可由 `settings.json` 覆寫，不要寫死在解析邏輯裡。
- 條件需要的資訊不足時（例如一般複製卻要算前後綴數量）要丟 `FlowException` 明確失敗，不要默默當成不符合。

## 建置與測試

需要 .NET 10 SDK。根目錄同時有舊的 `AutoCraft.sln`，所以指令要指定 `SayaCrafter.slnx`。

```
dotnet build SayaCrafter.slnx
dotnet test SayaCrafter.slnx
dotnet publish src/SayaCrafter.App -c Release -r win-x64 --self-contained false -o publish
```

`Directory.Build.props` 設了 `EnableWindowsTargeting`，所以在 Linux 上也能編譯 WPF 專案，但無法執行。
改動核心邏輯要補測試；改動 `SayaCrafter.App` 後要說明這部分沒有實際執行過。
