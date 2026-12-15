# 簡單PDF編輯器（SimplePdfEditor）

![License](https://img.shields.io/badge/license-MIT-green.svg)
![.NET](https://img.shields.io/badge/.NET-10-512BD4.svg)
![WinUI 3](https://img.shields.io/badge/WinUI_3-Windows_App_SDK_1.8-0078D4.svg)
![Platform](https://img.shields.io/badge/platform-Windows_11_x64-0078D4.svg)

專為 Windows 11 設計的輕量、快速 PDF 瀏覽與編輯桌面應用程式，採用 **.NET 10** 與 **WinUI 3（Windows App SDK）** 開發。所有檔案皆於本機離線處理，不上傳任何資料；Phase 1 以 Windows 內建 `Windows.Data.Pdf` 渲染頁面，無須額外原生 PDF 函式庫。

## 功能特色

### 檔案與多頁籤瀏覽
- **多頁籤**：以 `TabView` 同時開啟多份 PDF，同一檔案不會重複開啟。
- **多種開檔方式**：系統選單、工具列、空白頁按鈕、拖放（Drag & Drop）、命令列參數與 `.pdf` 檔案關聯。
- **連續多頁檢視**：垂直連續無外圍間距捲動，可視範圍優先渲染並預載上下緩衝頁。
- **縮圖側邊欄**：左側縮圖預覽、快速跳頁與收合；上方頁碼控制項可點擊開啟跳頁清單並直接跳至指定頁面。
- **縮放與平移**：`Ctrl` + 滑鼠滾輪以指標所在位置為中心縮放；點擊縮放百分比可符合視窗寬度；瀏覽模式按住左鍵拖曳平移頁面（顯示 grabbing 握拳游標）。

### 頁面管理
- 單頁向左／向右旋轉 90°。
- 頁面往前／往後移動調整順序。
- 插入空白頁（A4）與刪除頁面（附二次確認，不可刪除最後一頁）。
- 合併多個 PDF 為新檔案。
- 匯出目前頁面為新 PDF。

### 非破壞性標註編輯
- **文字方塊**：支援繁體中文系統字型、自訂顏色／字級（8～72 pt）／粗體；新增時自動聚焦輸入框，縮放外框時字級貼合外框。
- **螢光筆與白色遮罩**：按住滑鼠左鍵拖曳選取範圍，放開即建立。
- **手繪畫筆、矩形外框、橢圓外框**：拖曳即時預覽，可自訂顏色與線寬（1.5、2.5、4、6、8、10 pt）。
- **馬賽克**：拖曳選取範圍，對原始頁面渲染內容套用方格馬賽克後覆蓋；可選取、移動、縮放、刪除與匯出。
- **插入圖片／電子簽名**：支援 PNG / JPG，點擊工具立即開啟原生檔案對話框，選檔後依比例置中插入目前頁面。
- **批次浮水印與頁碼**：可為單頁或全部頁面加入斜角半透明浮水印，或自動於每頁底部加入「第 X / N 頁」。
- **再編輯**：文字、螢光筆、白色遮罩、矩形、橢圓、圖片與馬賽克標註可在任何工具模式下點擊選取、拖曳移動、四角縮放，雙擊或右鍵編輯文字／更換圖片、刪除；工具列提供刪除標註圖示按鈕。
- **情境式樣式列**：僅顯示與目前工具或選取標註相關的選項；顏色收合為單一圖示，點擊展開 4×5 共 20 色色盤。
- **Undo / Redo**：所有頁面與標註操作均支援復原與重做（每份文件保留 50 步）。

### 桌面體驗
- **系統選單與工具列**：完整 `MenuBar`、兩層式 `CommandBar`（主工具列 + `...` 次要選單）與常用快捷鍵。
- **顯示模式與主題**：支援跟隨系統／淺色／深色，以及黃色護眼、經典藍、森林綠、暮色紫、中性灰五款主題色彩。
- **視窗狀態記憶**：關閉時保存視窗位置、大小與最大化狀態，啟動時檢查螢幕工作區邊界後還原。
- **未儲存保護**：分頁與視窗關閉前提醒儲存；分頁標題以 `*` 標示未儲存變更。
- **檔案關聯**：於設定對話框註冊／解除 `.pdf` 檔案關聯（寫入 `HKCU`，免系統管理員權限），並可一鍵開啟 Windows 11 預設應用程式設定。

## 系統需求

| 項目 | 需求 |
| --- | --- |
| 作業系統 | Windows 11（Build 22000 以上） |
| 架構 | x64（不支援 ARM64） |
| 建置環境 | .NET 10 SDK |

## 快速開始

```powershell
# 建置（Debug x64）
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64

# 執行單元測試
dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64

# 啟動應用程式（開發模式）
dotnet run --project src/SimplePdfEditor/SimplePdfEditor.csproj -c Debug -p:Platform=x64
```

建置後執行檔位於 `src/SimplePdfEditor/bin/x64/Debug/net10.0-windows10.0.22000.0/SimplePdfEditor.exe`。詳細操作請見 [使用指南](docs/USER_GUIDE.md)。

### 發佈（僅限明確需要時）

```powershell
dotnet publish src/SimplePdfEditor/SimplePdfEditor.csproj -c Release -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None
```

## 鍵盤快捷鍵

| 快捷鍵 | 功能 |
| --- | --- |
| `Ctrl+O` | 開啟 PDF |
| `Ctrl+S` | 儲存 |
| `Ctrl+Shift+S` | 另存新檔 |
| `Ctrl+W` | 關閉目前分頁 |
| `Ctrl+Z` / `Ctrl+Y` | 復原／重做 |
| `Ctrl++` / `Ctrl+-` / `Ctrl+0` | 放大／縮小／重設為 100% |
| `Ctrl` + 滑鼠滾輪 | 以指標為中心縮放 |
| `Delete` | 刪除選取的標註 |
| `Esc` | 取消選取標註 |

## 專案結構

```text
SimplePdfEditor.sln
Directory.Build.props          # 共用編譯設定與版本
Directory.Packages.props       # 集中式 NuGet 套件版本管理
src/SimplePdfEditor/
  Views/                       # MainWindow.xaml(.cs)
  ViewModels/                  # MainViewModel、DocumentTabViewModel、PageThumbnailViewModel
  Models/                      # PdfPageModel、PageAnnotation、UserSettings、AppOptions 等
  Services/                    # PDF 渲染、PDF 編輯、馬賽克、設定、檔案關聯、資源、Undo/Redo
  Helpers/                     # 版面計算、主題、視窗狀態、馬賽克、縮放計算、原生對話框與游標等
  Styles/                      # Controls.xaml 與 Themes/DefaultColors.xaml
  Strings/zh-Hant/             # Resources.resw（繁體中文介面字串）
  Assets/                      # AppIcon.ico / AppIcon.png / Cursors/PanGrabbing.cur
  App.xaml(.cs)                # DI Host、命令列開檔
  appsettings.json             # AppOptions 預設值
tests/SimplePdfEditor.Tests/   # xUnit 單元測試
docs/                          # 使用指南、架構、設計與開發紀錄
```

## 技術棧

| 類別 | 技術 | 版本 |
| --- | --- | --- |
| 語言／執行環境 | C# / .NET 10（`net10.0-windows10.0.22000.0`） | 10.0 |
| UI 框架 | WinUI 3（Windows App SDK，未封裝桌面模式） | 1.8.251106002 |
| MVVM | CommunityToolkit.Mvvm | 8.4.2 |
| 啟動與 DI | Microsoft.Extensions.Hosting | 10.0.5 |
| PDF 渲染 | Windows.Data.Pdf（`WinRtPdfRenderService`） | Windows 11 內建 |
| PDF 編輯 | PDFsharp（MIT） | 6.2.4 |
| 測試 | xUnit | 2.9.3 |

## 文件索引

- [使用指南](docs/USER_GUIDE.md)：安裝、介面總覽、各工具操作步驟、設定與疑難排解。
- [系統架構與技術文件](docs/ARCHITECTURE.md)：分層架構、DI、核心服務、執行緒模型、建置與測試。
- [系統設計文件](docs/DESIGN.md)：UI 與互動設計、資料模型、渲染管線、座標換算、演算法與設計取捨。
- [隱私權政策](docs/PRIVACY.md)：本機資料處理與不收集資訊的說明。
- [開發紀錄](docs/DEV_LOG.md)：各版本開發過程、遇到的問題與解法。
- [更新日誌](CHANGELOG.md) 與 [發行說明](RELEASE_NOTES.md)：版本異動與使用者導向說明。
- [貢獻指南](CONTRIBUTING.md) 與 [安全性政策](SECURITY.md)：開發規範與漏洞回報方式。

## 隱私權與安全性

- 本應用程式完全離線運作，不會連線至網際網路，也不包含遙測或廣告。
- 使用者設定僅儲存於 `%AppData%\Com.Mark.SimplePdfEditor\settings.json`。
- `.pdf` 檔案關聯僅寫入目前使用者的 `HKCU\Software\Classes` 與 `HKCU\Software\RegisteredApplications`，不修改系統層級金鑰，也不需要系統管理員權限。
- 詳細內容請見 [隱私權政策](docs/PRIVACY.md) 與 [安全性政策](SECURITY.md)。

## 已知限制

- 僅支援 Windows 11 x64，不支援 ARM64。
- Phase 1 標註採「疊加寫入」：儲存時會將標註與浮水印扁平化寫入頁面內容，重新開啟後無法再以標註物件編輯；原始 PDF 內嵌文字與字型串流不會被重排或修改。
- 手繪畫筆與浮水印不支援選取後再編輯。
- 馬賽克方格大小固定約 8 PDF pt，暫不提供強度調整；馬賽克影像取自原始 PDF 頁面渲染內容；空白頁不支援馬賽克。
- 文字字元寬度採估算值，實際字型顯示與換行可能與估算略有差異。
- 繁體中文字型仰賴系統字型（優先使用標楷體、微軟正黑體或 Noto Sans TC 等單一 `.ttf` 字型）。
- 尚未提供單一實例機制；重複啟動會開啟新視窗。
- 尚未提供 PDF 原生文字選取、搜尋與表單填寫功能。

## 授權

本專案採用 [MIT License](LICENSE) 授權，Copyright © 2026 Mark。
