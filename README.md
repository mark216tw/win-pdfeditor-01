# 簡單PDF編輯器（SimplePdfEditor）

![License](https://img.shields.io/badge/license-MIT-green.svg)
![.NET](https://img.shields.io/badge/.NET-10-512BD4.svg)
![WinUI 3](https://img.shields.io/badge/WinUI_3-Windows_App_SDK_1.8-0078D4.svg)
![Platform](https://img.shields.io/badge/platform-Windows_11_x64_%7C_ARM64-0078D4.svg)

專為 Windows 11 設計的輕量、快速 PDF 瀏覽與編輯桌面應用程式，採用 **.NET 10** 與 **WinUI 3（Windows App SDK）** 開發。所有檔案皆於本機離線處理，不上傳任何資料；頁面渲染與文字層擷取優先採用原生 **PDFium** 引擎（x64／ARM64），若無法載入則自動降級為 Windows 內建 `Windows.Data.Pdf` 與 PdfPig，PDF 編輯與寫入使用 **PDFsharp**。

## 功能特色

### 檔案與多頁籤瀏覽
- **多頁籤**：以 `TabView` 同時開啟多份 PDF，同一檔案不會重複開啟；滑鼠停留在分頁標題上會顯示完整檔案路徑（另存新檔後同步更新）。
- **多種開檔方式**：系統選單、工具列、空白頁按鈕、拖放（Drag & Drop）、命令列參數與 `.pdf` 檔案關聯。
- **密碼保護 PDF**：開啟受密碼保護的 PDF 時會彈出密碼輸入對話框，解鎖後可正常瀏覽、搜尋與編輯（密碼僅暫存於記憶體，關閉分頁即清除）。
- **最近開啟檔案**：「檔案 → 最近開啟的檔案」顯示最近開啟清單，可開啟、移除單筆或清除全部；歡迎頁不顯示清單。
- **單一實例**：重複啟動時會將檔案轉交給既有視窗並帶到前景。
- **連續多頁檢視**：垂直連續無外圍間距捲動，可視範圍優先渲染並預載上下緩衝頁；遠離可視範圍的頁面會回收完整視覺樹以節省記憶體（視覺虛擬化）。
- **標準／頁面瀏覽檢視模式**：右上角翻頁按鈕旁可切換兩種模式；「頁面瀏覽」以網格顯示全部頁面縮圖，雙擊縮圖即可回到標準檢視並開啟該頁，並支援 `Ctrl` + 滑鼠滾輪或狀態列按鈕縮放縮圖（50%～250%）。
- **縮圖側邊欄**：左側縮圖預覽、快速跳頁與收合；支援 `Ctrl`／`Shift` 多選、拖曳排序，右鍵可批次旋轉／複製／插入空白頁／匯出／刪除；上方頁碼控制項可點擊開啟跳頁清單並直接跳至指定頁面。
- **頁面右鍵選單**：標準檢視的「瀏覽」與「選取文字」模式在頁面內容按右鍵，可快速複製／全選本頁文字、旋轉頁面、匯出此頁為圖片（JPG／PNG）、匯出文字、匯出此頁為 PDF、列印此頁或移除頁面註解；取消文字選取後仍可看到完整頁面選單。頁面瀏覽模式亦可在頁面縮圖按右鍵開啟此頁或執行相同頁面操作。操作對象為右鍵點擊的頁面，標註右鍵選單維持優先顯示。
- **文字搜尋與複製**：`Ctrl+F` 開啟搜尋列，跨頁搜尋並以醒目提示標示相符位置，可前後跳轉；可複製目前頁面文字，或在瀏覽模式以 `Shift` + 左鍵拖曳框選區域複製文字；可匯出目前頁面為 PNG／JPG，並可透過 Windows 原生列印介面列印目前／全部頁面。
- **直接選取文字**：工具列「選取文字」模式（快捷鍵 `S`）可按住左鍵逐字跨行拖曳選取、雙擊選取單字／中文字詞、`Ctrl+A` 全選本頁文字、`Esc` 取消選取，並以 `Ctrl+C`、右鍵選單或「編輯 → 複製選取文字」複製（支援多欄、表格與旋轉頁面）。
- **離線 OCR 文字辨識**：針對掃描影像 PDF 提供區域框選（快捷鍵 `X`）、目前頁面與整份文件批次 OCR；使用 Windows 11 內建離線引擎（支援 x64／ARM64），可切換辨識語言重新辨識、編輯結果、複製全部或匯出 UTF-8 `.txt`，整份文件辨識顯示進度並可取消。
- **匯出文字檔**：「檔案 → 匯出文字...」可將目前文件的 PDF 文字層匯出為 TXT、Markdown（`.md`）或 HTML（`.html`），可選全部頁面、目前頁面或自訂頁碼範圍；保留原文與換行並依實際頁碼分段，Markdown 與 HTML 會處理跳脫字元。掃描型 PDF 沒有文字層時會提示先使用 OCR，不會產生空檔；標註、文字方塊與 OCR 結果不包含在匯出內容中。
- **縮放與平移**：`Ctrl` + 滑鼠滾輪以指標所在位置為中心縮放；點擊縮放百分比可重設為 100%；瀏覽模式按住左鍵拖曳平移頁面（顯示系統內建搬移游標）。

### 頁面管理
- 單頁向左／向右旋轉 90°。
- 頁面往前／往後移動調整順序，頁面瀏覽模式亦支援拖曳排序。
- 插入空白頁（A4）與刪除頁面（附二次確認，不可刪除最後一頁）。
- 合併多個 PDF 為新檔案。
- 匯出目前頁面為新 PDF。

### 非破壞性標註編輯
- **文字方塊**：支援繁體中文系統字型、自訂顏色／字級（8～72 pt）／粗體；新增時自動聚焦輸入框，縮放外框時字級貼合外框。
- **螢光筆與白色遮罩**：按住滑鼠左鍵拖曳選取範圍，放開即建立。
- **手繪畫筆、矩形外框、橢圓外框**：拖曳即時預覽，可自訂顏色與線寬（1.5、2.5、4、6、8、10 pt）。
- **馬賽克**：拖曳選取範圍，對原始頁面渲染內容套用方格馬賽克後覆蓋；可選取、移動、縮放、刪除與匯出，並可於工具列選擇方格強度（極細 4 / 細 6 / 標準 8 / 中粗 12 / 粗 16 / 極粗 22）。
- **插入圖片／電子簽名**：支援 PNG / JPG，點擊工具立即開啟原生檔案對話框，選檔後依比例置中插入目前頁面。
- **浮水印與頁碼**：可為單頁或全部頁面加入浮水印，自訂文字、顏色、字級（16–96 pt）、粗體、不透明度（10%–100%）、旋轉角度（-90°～90°）、位置（中央／四角與上下置中）或全頁平鋪重複；或自動於每頁底部加入「第 X / N 頁」。
- **再編輯**：文字、螢光筆、白色遮罩、矩形、橢圓、圖片、馬賽克與浮水印標註可在任何工具模式下點擊選取、拖曳移動、四角縮放，雙擊或右鍵編輯文字／更換圖片／編輯浮水印、刪除；浮水印同組跨頁可同步更新或批次刪除。
- **複製／貼上與微調**：選取標註後支援 `Ctrl+C`／`Ctrl+V` 複製貼上，方向鍵可微調位置（按住 `Shift` 加速）。
- **主工具列情境式屬性**：僅顯示與目前工具或選取標註相關的選項（顏色、字級／粗體、線寬、強度、編輯文字／更換圖片／編輯浮水印），直接整合於第一層工具列；顏色收合為單一圖示，點擊展開 4×5 共 20 色色盤。
- **當機復原**：未儲存的變更定期寫入復原檔，程式異常結束後下次啟動可復原。
- **進度與取消**：存檔、匯出、合併與列印準備顯示進度並可取消。
- **Undo / Redo**：所有頁面與標註操作均支援復原與重做（每份文件保留 50 步，儲存後仍可復原）。
- **文字標記與安全塗黑**：選取文字後可加螢光、底線、刪除線；「安全塗黑匯出」將整份文件轉為影像，移除遮罩下方內容。
- **書籤與檢視**：書籤側欄、符合寬度、整頁顯示、輸入頁碼跳頁。
- **可編輯標註保存**：儲存時預設保留可編輯標註（直接內嵌於 PDF 檔本體，並相容舊版 `.annotations.json` 旁檔），重新開啟後仍可選取、移動與修改標註；可在偏好設定改成扁平化儲存，或由「檔案 → 匯出扁平化 PDF」輸出單一 PDF。

### 桌面體驗
- **系統選單與工具列**：完整 `MenuBar`、主工具列（含依工具顯示的標註屬性）與 `...` 次要選單，以及常用快捷鍵。
- **顯示模式與主題**：支援跟隨系統／淺色／深色，以及黃色護眼、經典藍、森林綠、暮色紫、中性灰、玫瑰粉、海洋青、日落橘、典雅紅、可可棕十款主題色彩。
- **提示訊息**：操作成功或錯誤訊息顯示後自動隱藏（一般 3.5 秒、錯誤 6 秒），滑鼠移至訊息條時暫停倒數，亦可手動關閉。
- **OCR 設定**：偏好設定可選擇 OCR 辨識語言（或跟隨 Windows 系統語言），設定自動保存。
- **原生列印**：透過 WinUI 3 `PrintManager`／`PrintDocument` 開啟 Windows 系統列印預覽與設定對話框。
- **視窗狀態記憶**：關閉時保存視窗位置、大小與最大化狀態，啟動時檢查螢幕工作區邊界後還原。
- **記憶瀏覽狀態**：偏好設定可開啟（預設關閉）；啟用後自動記憶所有頁籤、閱讀進度（頁碼、頁面內捲動位置、縮放與檢視模式）與標註內容，關閉程式不再詢問儲存，下次啟動自動還原。
- **未儲存保護**：分頁與視窗關閉前提醒儲存；分頁標題以 `*` 標示未儲存變更。
- **檔案關聯**：於「說明 → 偏好設定」對話框註冊／解除 `.pdf` 檔案關聯（寫入 `HKCU`，免系統管理員權限），並可一鍵開啟 Windows 11 預設應用程式設定。

## 系統需求

| 項目 | 需求 |
| --- | --- |
| 作業系統 | Windows 11（Build 22000 以上） |
| 架構 | x64 或 ARM64 |
| 建置環境 | .NET 10 SDK |
| 執行階段（發佈 zip） | .NET 10 Runtime、Windows App Runtime 1.8 |

GitHub Release 提供 x64 與 ARM64 的非自包含（framework-dependent）zip 壓縮檔，解壓後直接執行 `SimplePdfEditor.exe`，不提供安裝程式；執行前需先安裝上述 .NET 10 Runtime 與 Windows App Runtime 1.8。

## 快速開始

```powershell
# 建置（Debug x64）
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64

# 執行單元測試
dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64

# 啟動應用程式（開發模式）
dotnet run --project src/SimplePdfEditor/SimplePdfEditor.csproj -c Debug -p:Platform=x64

# ARM64 建置（將 Platform 改為 ARM64）
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=ARM64
```

建置後執行檔位於 `src/SimplePdfEditor/bin/x64/Debug/net10.0-windows10.0.22000.0/SimplePdfEditor.exe`（ARM64 為 `bin/ARM64/...`）。詳細操作請見 [使用指南](docs/USER_GUIDE.md)。

### 發佈（僅限明確需要時）

```powershell
# x64 非自包含發佈
dotnet publish src/SimplePdfEditor/SimplePdfEditor.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained false -p:WindowsAppSDKSelfContained=false -p:WindowsPackageType=None

# ARM64 非自包含發佈
dotnet publish src/SimplePdfEditor/SimplePdfEditor.csproj -c Release -r win-arm64 -p:Platform=ARM64 --self-contained false -p:WindowsAppSDKSelfContained=false -p:WindowsPackageType=None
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
| `Ctrl` + 滑鼠滾輪 | 以指標為中心縮放（頁面瀏覽模式縮放縮圖） |
| `Ctrl+C` / `Ctrl+V` | 複製選取的文字或標註／貼上標註 |
| 方向鍵（`Shift` 加速） | 微調選取標註的位置 |
| `Shift` + 左鍵拖曳 | 瀏覽模式框選複製文字 |
| `Ctrl+F` | 搜尋文件文字（`Enter`／`Shift+Enter` 切換相符結果，`Esc` 關閉） |
| `Ctrl+P` | 列印全部頁面 |
| `Ctrl+1` / `Ctrl+2` / `Ctrl+G` | 符合寬度／整頁顯示／跳到指定頁 |
| `V` / `S` / `T` / `H` / `N` | 瀏覽／選取文字／文字／螢光筆／畫筆工具 |
| `I` / `W` / `R` / `O` / `M` | 插入圖片／白色遮罩／矩形／橢圓／馬賽克工具 |
| `X` | 區域 OCR 辨識工具 |
| `Delete` | 刪除選取的標註（或縮圖右鍵選單中的選取頁面） |
| `Esc` | 關閉搜尋列；取消選取標註 |

## 專案結構

```text
SimplePdfEditor.sln
Directory.Build.props          # 共用編譯設定與版本
Directory.Packages.props       # 集中式 NuGet 套件版本管理
src/SimplePdfEditor/
  Views/                       # MainWindow.xaml(.cs) 與各 partial class
  ViewModels/                  # MainViewModel、DocumentTabViewModel、PageThumbnailViewModel
  Models/                      # PdfPageModel、PageAnnotation、WatermarkOptions、UserSettings 等
  Services/                    # PDFium／WinRT 渲染、PDF 編輯、馬賽克、OCR、設定、檔案關聯、匯出、Undo/Redo
  Helpers/                     # 版面與浮水印計算、OCR 影像與文字正規化、主題、視窗狀態、縮放、原生列印與游標等
  Styles/                      # Controls.xaml 與 Themes/DefaultColors.xaml
  Strings/zh-Hant/             # Resources.resw（繁體中文介面字串）
  Assets/                      # AppIcon.ico / AppIcon.png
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
| PDF 渲染 | PDFium（`PdfiumPdfRenderService`），降級為 Windows.Data.Pdf（`WinRtPdfRenderService`） | bblanchon.PDFium.Win32 161.0.8206／Windows 11 內建 |
| PDF 編輯 | PDFsharp（MIT） | 6.2.4 |
| PDF 文字擷取／搜尋 | PDFium（`PdfiumTextService`），降級為 PdfPig（Apache-2.0） | 0.1.16 |
| OCR 文字辨識 | Windows 11 內建 `Windows.Media.Ocr`（離線） | 系統內建 |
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
- 使用者設定儲存於 `%AppData%\Com.Mark.SimplePdfEditor\settings.json`；啟用「記憶瀏覽狀態」時另於同資料夾儲存 `browsing-session.json`，停用後會自動清除。
- 有未儲存變更時同資料夾會有 `recovery.json`（正常關閉即刪除）；錯誤紀錄位於 `logs`，保留 7 天。
- 密碼保護 PDF 的密碼僅暫存於記憶體，不寫入磁碟。
- `.pdf` 檔案關聯僅寫入目前使用者的 `HKCU\Software\Classes` 與 `HKCU\Software\RegisteredApplications`，不修改系統層級金鑰，也不需要系統管理員權限。
- 詳細內容請見 [隱私權政策](docs/PRIVACY.md) 與 [安全性政策](SECURITY.md)。

## 已知限制

- 支援 Windows 11 x64／ARM64；ARM64 版本目前完成編譯與封裝驗證，尚未於 ARM64 裝置上實測。
- 預設儲存模式將標註寫成標準 PDF 註解並內嵌可編輯資料；遮罩與馬賽克只是覆蓋（扁平化亦同），要移除底下內容需用安全塗黑匯出。頁面有增刪或重排時表單欄位無法保留。
- 文字搜尋依賴 PDF 內嵌文字層；掃描影像 PDF 可先用 OCR 辨識文字，目前不支援表單填寫。
- OCR 辨識語言取決於 Windows 已安裝的 OCR 語言包，缺少所需語言時需於 Windows 設定安裝；OCR 結果僅供複製或匯出 `.txt`，不會回寫為 PDF 文字層。
- 列印透過 Windows 系統列印介面處理，實際可選印表機、份數與頁面範圍依系統列印對話框而定。
- 手繪畫筆不支援選取後再編輯；浮水印、文字、螢光筆、白色遮罩、矩形、橢圓、圖片與馬賽克則可選取再編輯。
- 馬賽克影像取自原始 PDF 頁面渲染內容；空白頁不支援馬賽克。
- 文字字元寬度採估算值，實際字型顯示與換行可能與估算略有差異。
- 繁體中文字型仰賴系統字型（優先使用標楷體、微軟正黑體或 Noto Sans TC 等單一 `.ttf` 字型）。

## 授權

本專案採用 [MIT License](LICENSE) 授權，Copyright © 2026 Mark。
