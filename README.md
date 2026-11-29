# SayaCrafterPOE
毫無反應就是個做裝輔助工具

# 免責聲明

使用此程式者請自行承擔所有可能後果和風險（自動化操作違反遊戲服務條款，有封號風險）

> 本程式不會讀取/修改記憶體內容，只送滑鼠鍵盤輸入並讀取剪貼簿

---

## 專案結構

| 路徑 | 內容 |
| --- | --- |
| `src/SayaCrafter.Core` | 物品文字解析、條件、流程引擎。不依賴 Windows，可單元測試 |
| `src/SayaCrafter.App` | WPF 介面與 Win32 輸入層（SendInput、熱鍵、剪貼簿） |
| `tests/SayaCrafter.Core.Tests` | 核心的單元測試 |
| `flows/` | 預設流程檔（JSON），建置時會複製到 exe 旁的 `flows/` |
| `AutoCraft/` | 舊版（.NET Framework 4.7.2 WinForms），僅供參考 |

## 建置

需要 .NET 10 SDK。

```
dotnet test
dotnet publish src/SayaCrafter.App -c Release -r win-x64 --self-contained false -o publish
```

`--self-contained false` 產生的 exe 需要使用者安裝 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)；
改成 `--self-contained true -p:PublishSingleFile=true` 可以打包成免安裝的單一 exe（檔案較大）。

## 使用方式

1. 遊戲用視窗化或無邊框視窗。遊戲若以系統管理員執行，本程式也要以系統管理員執行。
2. **位置**頁：對每一列按「擷取」，把滑鼠移到遊戲內的目標（通貨、做裝物品）上按 F1，最後按「儲存設定」。
3. **設定**頁：在遊戲裡對物品按 Ctrl+Alt+C，再按「解析目前剪貼簿」，確認稀有度與前後綴有被正確辨識。
   辨識不出來時，把遊戲實際顯示的文字加進 `settings.json` 的 `parser` 區塊（見下方）。
4. **流程編輯**頁：選一個預設流程，把 `groups` 裡的詞綴改成自己要的，按「儲存」或「另存新檔」。
5. **執行**頁：選流程，按 F2 開始、F3 停止。

執行中只要遊戲視窗不在前景就會自動中止；無論怎麼結束都會放開 Shift。

## 流程檔格式

流程是一個狀態機。每個步驟先執行動作（使用某種通貨，可省略），讀取物品，
再由上而下檢查 `transitions`，第一個條件成立的決定下一步。

```jsonc
{
  "name": "混沌石",
  "maxActions": 500,              // 最多使用幾次通貨
  "start": "check",               // 起始步驟，省略時為第一個
  "groups": {                     // 具名的詞綴清單，給 count 條件引用
    "stop": [
      { "text": "+ 最大生命", "min": 80 }
    ]
  },
  "steps": [
    {
      "id": "check",              // 沒有 use：只判斷，不使用通貨
      "transitions": [
        { "when": { "type": "count", "group": "stop", "min": 1 }, "goto": "@success" },
        { "goto": "chaos" }       // 沒有 when：無條件成立，放最後當預設
      ]
    },
    {
      "id": "chaos",
      "use": "chaos",             // 對應「位置」頁的代號
      "holdShift": true,          // 按住 Shift 連續使用
      "transitions": [
        { "when": { "type": "count", "group": "stop", "min": 1 }, "goto": "@success" },
        { "goto": "chaos" }
      ]
    }
  ]
}
```

`goto` 填步驟 id，或 `@success`（達成、停止）、`@fail`（失敗、停止）。

### 詞綴需求

| 欄位 | 說明 |
| --- | --- |
| `text` | 詞綴文字。數字、空白、`#` 會被忽略，所以 `增加 23% 閃避值`、`增加%閃避值`、`增加 #% 閃避值` 都一樣。只要詞綴包含這段文字就算符合 |
| `min` / `max` | 數值範圍，省略表示有這條詞綴就好 |
| `valueIndex` | 用該行第幾個數字比較，從 0 起算。例如「附加 3 至 7 火焰傷害」的 7 是 1 |
| `kind` | `prefix` 或 `suffix`，限定前後綴（需要進階複製） |
| `maxTier` | 階級上限，`2` 表示只接受 T1、T2（需要進階複製） |
| `enabled` | `false` 可暫時停用這一條 |

### 條件

| type | 欄位 | 說明 |
| --- | --- | --- |
| `count` | `group`, `min`, `max` | 群組中符合的條數落在範圍內。`min` 預設 1 |
| `mod` | `mod` | 物品上有符合這條需求的詞綴，例如 `{ "type": "mod", "mod": { "text": "+ 最大生命", "min": 80 } }` |
| `rarity` | `is` | 稀有度是 `normal`、`magic`、`rare` 或 `unique` |
| `affixes` | `kind`, `min`, `max` | 前綴（`prefix`）、後綴（`suffix`）或兩者合計（`any`）的數量落在範圍內。需要進階複製 |
| `all` | `of` | 清單中的條件全部成立 |
| `any` | `of` | 清單中的條件任一成立 |
| `not` | `condition` | 條件不成立 |

## 解析關鍵字

物品文字依遊戲語系不同。`settings.json` 的 `parser` 區塊可以覆寫辨識用的關鍵字，
例如稀有度標籤（`rarityLabels`、`rarityNames`）、進階複製標頭裡代表前綴／後綴的字
（`prefixKeywords`、`suffixKeywords`）、階級的 regex（`tierPattern`）。
預設值含英文與繁體中文，其中繁中的進階複製關鍵字是推測值，請用「解析目前剪貼簿」確認。

---

## 後記

新手程序猿當年的練習作品，舊版留在 `AutoCraft/` 當紀念。

你問我為什麼不用AHK寫?因為我想練習C#阿!@#$%^&*
