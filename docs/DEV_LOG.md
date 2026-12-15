# 開發紀錄

最新紀錄放最上面。每次開發工作都要更新，不要事後補寫。

---

## 2026-12-16 - v1.10.1（ARM64 與非自包含發佈）

### 目標
新增 ARM64 建置支援，並將 GitHub Release 附件改為 x64／ARM64 非自包含（framework-dependent）zip，不提供安裝檔。

### 變更
- `Directory.Build.props`、`SimplePdfEditor.sln`：新增 ARM64 組態與 `win-arm64` Runtime Identifier，`PlatformTarget` 依平台切換。
- `SimplePdfEditor.csproj`：關閉 `WindowsAppSDKSelfContained`；新增 `IncludeWinUIResourcesInPublish` 目標，於非自包含發佈時補齊 `SimplePdfEditor.pri` 與 `**\*.xbf`。
- `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`CONTRIBUTING.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`AGENTS.md`：更新架構、執行階段需求與非自包含發佈說明。
- GitHub Release `v1.10.1` 附件改為 `SimplePdfEditor-v1.10.1-win-x64.zip` 與 `SimplePdfEditor-v1.10.1-win-arm64.zip`，移除原自包含 zip。

### 問題與解法
- 非自包含發佈時 `dotnet publish` 未複製 `SimplePdfEditor.pri` 與 `.xbf`，啟動時在 `Microsoft.UI.Xaml.dll` 發生 `0xc000027b` → 以 `IncludeWinUIResourcesInPublish` 在發佈流程補齊資源檔，x64 可正常啟動。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64`、`-p:Platform=ARM64`、`dotnet test`（44 通過）、`dotnet format --verify-no-changes`。
- x64／ARM64 非自包含發佈輸出已檢查無 `coreclr.dll`、`hostfxr.dll` 等 runtime，ARM64 執行檔與原生 DLL 為 ARM64 架構，x64 zip 可啟動。
- ARM64 版尚未於 ARM64 裝置實測。

### 限制
- zip 不含 .NET 與 Windows App SDK Runtime，使用者需自行安裝 .NET 10 Runtime 與 Windows App Runtime 1.8。

---

## 2026-12-16 - v1.10.1

### 目標
修正再次點擊已選取的工具按鈕時，勾選狀態被取消的問題。

### 變更
- `Views/MainWindow.xaml.cs`：工具列工具按鈕點擊改走 `SelectToolFromToolbar`，選取後強制同步各工具 ToggleButton 的 `IsChecked` 狀態。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本更新為 `1.10.1` 並同步文件。

### 問題與解法
- `AppBarToggleButton` 再次點擊會自動取消勾選，但 `SelectedToolMode` 值未變而不觸發 PropertyChanged → 點擊處理後直接呼叫 `UpdateToolToggleState()` 還原勾選狀態。

### 驗證
- `dotnet build`、`dotnet test`、`dotnet format --verify-no-changes`。

---

## 2026-12-16 - v1.10.0

### 目標
修正標註 Undo／Redo 造成整頁閃爍；讓頁面瀏覽模式可拖曳排序頁面；移除右下角說明文字並將右上角翻頁、縮放與檢視模式控制項移到右下角狀態列，且不增加狀態列高度。

### 變更
- `Models/DocumentHistoryChange.cs`、`ViewModels/DocumentTabViewModel.cs`：Undo／Redo 新增 `UndoWithChange()`／`RedoWithChange()`，回傳頁面結構、標註圖層與底圖變更頁面；頁面結構相同時原地還原模型、保留頁面 VM 與底圖快取，僅結構變更才重建頁面集合。
- `Views/MainWindow.xaml.cs`：Undo／Redo 依變更類型增量更新，只重繪受影響頁面的標註圖層；旋轉變更才更新該頁尺寸與底圖，不再清除整頁容器重繪。縮圖只重畫需要更新者。
- `Views/MainWindow.xaml(.cs)`：抽出共用頁面拖曳排序流程，頁面瀏覽模式 `GridView` 啟用拖曳排序並沿用 Undo 與選取保留邏輯；頁面瀏覽提示文字補充拖曳排序說明。
- `Views/MainWindow.xaml(.cs)`、`Strings/zh-Hant/Resources.resw`：移除 `ToolHintText` 與其更新邏輯；工具列右側控制項移至狀態列右側並改為 24px 精簡高度、狀態列上下內距改為 2px 以維持原高度；頁面檢視模式圖示移到上一頁左側。
- `tests/SimplePdfEditor.Tests/FeatureEnhancementTests.cs`：新增標註 Undo／Redo 原地還原、旋轉 Undo 底圖變更、排序 Undo 結構變更測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`：版本更新為 `1.10.0` 並同步文件。

### 問題與解法
- 整頁閃爍根因是每次 Undo／Redo 都清空並重建頁面 VM、`PagesStackPanel` 子項與 PDF 底圖 → 改為原地套用快照，只重繪標註圖層。
- 原地更新時若不清除快取會沿用舊圖片 → 只清除受影響頁面的標註圖片快取與旋轉縮圖，其餘頁面快取保留。

### 待辦
- 尚待實機確認頁面瀏覽模式拖曳手勢與狀態列實際高度。

### 驗證
- `dotnet build`、`dotnet test`、`dotnet format --verify-no-changes`。

---

## 2026-12-16 - v1.9.0

### 目標
新增「標準」與「頁面瀏覽」兩種檢視模式，並將標註屬性工具併入主工具列第一層，移除獨立第二行樣式列。

### 變更
- `Models/DocumentViewMode.cs`、`ViewModels/MainViewModel.cs`：新增檢視模式狀態與 `SelectTool`；頁面瀏覽模式進入時重設為瀏覽工具，選取工具或縮放時自動切回標準模式。
- `Views/MainWindow.xaml(.cs)`：右上角翻頁按鈕旁新增檢視模式切換按鈕；工作區新增全頁縮圖 `GridView`，支援單擊選取、雙擊回到標準模式並定位該頁，上一頁／下一頁與頁碼跳轉會同步選取並捲動縮圖；頁面瀏覽時隱藏標準畫布與側邊欄，離開後恢復。
- `Views/MainWindow.xaml(.cs)`：移除 `AnnotationStyleBar` 與其專用列，顏色、字級／粗體、線寬、編輯文字／更換圖片改以 `AppBarElementContainer` 整合至 `CommandBar` 第一層，沿用既有控制項與事件。
- `Strings/zh-Hant/Resources.resw`：新增檢視模式切換提示、頁面瀏覽標題與操作說明字串。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`README.md`、`docs/USER_GUIDE.md`：版本提升至 `1.9.0` 並更新文件。

### 問題與解法
- 移除標註樣式列後需避免提示訊息條佔用版面 → 同步精簡 `RootGrid` 列定義，`InfoBar` 與工作區同列覆蓋顯示。
- 雙擊縮圖需在畫布恢復可見後才能正確定位 → 先設定目前頁面再切換模式，透過 `DispatcherQueue` 於版面更新後呼叫 `ScrollToPage` 並重新渲染可視頁面。
- 頁面瀏覽模式的縮圖選取與目前頁面可能互相觸發 → 新增 `_isUpdatingPageBrowserSelection` 與既有捲動更新旗標，避免遞迴選取變更。

### 驗證
- `dotnet build`、`dotnet test --no-build`（41 項通過）、`dotnet format --verify-no-changes`。
- 以兩頁樣本 PDF 啟動 Debug 建置，透過 UI Automation 驗證檢視模式切換、頁面瀏覽翻頁同步、雙擊縮圖回到標準模式並定位第 2 頁，以及矩形／文字工具屬性與主工具列同列顯示。

### 待辦
- 尚未在 Windows 11 實機以觸控與不同縮放比例完整驗證頁面瀏覽手勢與窄視窗溢位視覺效果。

---

## 2026-12-15 - v1.8.1

### 目標
調整選單與歡迎頁配置、未開檔前的工具停用狀態、修正橢圓圖示裁切，並擴充主題色彩。

### 變更
- `Views/MainWindow.xaml(.cs)`：移除歡迎頁最近開啟清單，最近檔案統一由「檔案 → 最近開啟的檔案」操作；移除檢視選單的顯示模式項目與事件。
- `Views/MainWindow.xaml(.cs)`：工具選單與工具列工具按鈕在未開啟 PDF 前停用，開啟文件後依狀態啟用；橢圓外框圖示改用 `GeometryGroup` 與 `EllipseGeometry` 重繪。
- `Views/MainWindow.xaml`、`Strings/zh-Hant/Resources.resw`：說明選單「設定與檔案關聯」更名為「偏好設定」，工具列與對話框標題同步更名；移除工具選單的重複設定選項與相關未使用字串。
- `Helpers/ThemeManager.cs`、`Models/UserSettings.cs`：新增玫瑰粉、海洋青、日落橘、典雅紅、可可棕五款主題色彩，共十款。
- `Directory.Build.props`、`README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`：版本提升至 `1.8.1` 並更新文件。

### 問題與解法
- 橢圓外框以橢圓弧 `Path` 繪製時右側邊界遭裁切 → 改用 `EllipseGeometry` 組成的 `GeometryGroup`，以對稱邊界避免裁切。
- 未開檔前部分工具選單與工具列切換按鈕仍可點擊 → 於 XAML 預設停用，並在 `UpdateUiState` 依文件狀態同步啟用。

### 待辦
- 尚未實測 Windows 11 實機上的主題色彩對比與視覺效果。

---

## 2026-12-15 - v1.8.0

### 目標
一次補齊高效益的介面與功能缺口：最近開啟檔案、單一實例、工具快捷鍵與覆蓋式提示、文件文字搜尋與複製、縮圖多選／拖曳頁面管理、可編輯標註旁檔保存與扁平化匯出、列印與頁面圖片匯出，以及大型文件頁面視覺虛擬化。

### 變更
- `Directory.Packages.props`、`SimplePdfEditor.csproj`：新增 `PdfPig 0.1.16` 套件。
- `Services/PdfTextService.cs`、`Services/IPdfTextService.cs`、`Models/PdfTextPage.cs`、`Models/PdfTextCharacter.cs`、`Models/PdfTextDocument.cs`、`Models/PdfSearchMatch.cs`：以 PdfPig 擷取每頁文字與字元邊界，提供跨頁搜尋、合併醒目矩形與頁面文字取得；快取依檔案長度與修改時間失效。
- `Services/AnnotationStore.cs`、`Services/IAnnotationStore.cs`：儲存／套用 `.annotations.json` 旁檔（含註解、圖片與手繪路徑），以 PDF 長度檢查過期旁檔，原子寫入。
- `Services/IPdfEditService.cs`、`Services/PdfSharpEditService.cs`：`SaveDocumentAsync` 新增 `flattenAnnotations` 參數，可輸出不含標註的 PDF 供旁檔模式使用。
- `Services/PageExportService.cs`、`Services/IPageExportService.cs`：以暫存扁平化 PDF 渲染頁面並匯出 PNG／JPG，及透過系統 `print` 動詞列印目前／全部頁面。
- `Services/SingleInstanceCoordinator.cs`、`App.xaml.cs`：以具名 Mutex 判斷單一實例，具名 Pipe 將第二次啟動的 PDF 路徑轉交主視窗並帶到前景。
- `Models/UserSettings.cs`、`ViewModels/MainViewModel.cs`：新增 `PreserveEditableAnnotations`（預設 true）、最近檔案集合與移除／清除、開啟時套用旁檔、儲存模式切換、扁平化匯出、選取頁面匯出、圖片匯出與列印 API。
- `Models/PageAnnotation.cs`、`Models/PdfPageModel.cs`、`ViewModels/DocumentTabViewModel.cs`：Clone 支援產生新識別碼；新增批次旋轉／刪除／複製頁面、指定位置插入空白頁、縮圖拖曳排序提交與依模型 Id 尋找頁面。
- `Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`：
  - 歡迎頁最近開啟清單與「檔案 → 最近開啟的檔案」子選單；移除／清除紀錄。
  - 新增搜尋列（`Ctrl+F`、Enter／Shift+Enter、Esc）、搜尋醒目提示、複製目前頁面文字。
  - 縮圖 `ListView` 改為 `Extended` 多選、`CanReorderItems` 拖曳排序，加入右鍵批次操作選單。
  - 新增列印、匯出目前頁面 PNG／JPG、匯出扁平化 PDF 選單與處理常式；設定對話框新增可編輯標註保存開關與說明。
  - 工具單鍵快捷鍵與選單／ToolTip 快捷鍵提示；`InfoBar` 改為覆蓋在工作區上方。
  - 頁面視覺虛擬化：`RebuildPageHostsAsync` 只建立輕量占位 `Border`，`MaterializeHost`／`DematerializeHost`／`TrimMaterializedPages` 依可視範圍建立或回收 `Image`、`Canvas` 與解碼圖片快取。
- `Strings/zh-Hant/Resources.resw`：新增最近檔案、搜尋、列印、匯出圖片、儲存模式、縮圖選單與錯誤訊息字串，工具選單文字加入快捷鍵提示。
- `tests/SimplePdfEditor.Tests/FeatureEnhancementTests.cs`：新增旁檔往返／過期檢查、文字搜尋與頁面文字擷取、扁平化開關、批次頁面操作與拖曳排序 Undo 測試。
- `Directory.Build.props`、`README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`：版本提升至 `1.8.0` 並更新文件。

### 問題與解法
- PdfPig 0.1.16 的 `Letter.GlyphRectangle` 已標記過時且觸發 `TreatWarningsAsErrors` → 改用 `Letter.BoundingBox`。
- 可編輯標註若存成扁平化 PDF，重開後無法還原為可編輯物件 → 改以「不含標註的 PDF＋旁檔 JSON」保存，開啟時再套用旁檔；旁檔以 PDF 長度檢查是否過期，扁平化匯出時刪除對應旁檔。
- 大型文件原本對每一頁預先建立 `Border`／`Grid`／`Image`／`Canvas` 完整視覺樹 → 改為占位 `Border`＋可視頁鄰近範圍才 materialize，並在頁面遠離時清除子樹與圖片快取；選取中、拖曳中或渲染中的頁面不會被回收。
- 搜尋醒目提示需與標註、選取框共存 → 在重建重疊層時先繪製搜尋矩形（`IsHitTestVisible=false`），再繪製標註與選取控制點；相符結果變更時只重繪受影響且已 materialize 的頁面。
- 多選縮圖時若同步 `SelectedIndex` 會清掉多選 → 新增 `_isUpdatingSelectionFromThumbnail` 標記，避免縮圖來源的選取更新被文件頁碼變更反向覆寫。
- 列印採暫存扁平化 PDF 交給系統 `print` 動詞，若 Windows 沒有可處理的預設 PDF 檢視器會退回顯示錯誤訊息。

### 待辦／已知限制
- 列印依賴系統預設 PDF 檢視器的 `print` 動詞，無法在程式內選擇印表機、份數或頁面範圍。
- 文字搜尋依賴 PDF 內嵌文字層，掃描影像 PDF 需先 OCR；未提供拖曳選取任意文字範圍複製，僅提供整頁文字複製。
- 可編輯標註旁檔需與 PDF 一起保留；若只複製 PDF 到其他位置，標註已包含在 PDF 中，但無法再以標註物件編輯。
- 縮圖視覺未同步顯示頁面旋轉角度（既有限制）；列印、圖片匯出、單一實例、搜尋 UI 與虛擬化仍需於 Windows 11 桌面環境手動驗證。

---

## 2026-12-15 - v1.7.0

### 目標
修正拖曳平移游標與跳頁操作，新增點擊縮放百分比符合寬度、將高斯模糊改為馬賽克、擴充色盤與線寬、重繪矩形／橢圓／馬賽克圖示，並把刪除標註按鈕移到主工具列。

### 變更
- `Helpers/NativeCursorHelper.cs`、`Views/MainWindow.xaml.cs`：以 `SetWindowSubclass` 攔截主視窗與所有子視窗的 `WM_SETCURSOR`／`WM_MOUSEMOVE`，平移期間在 WinUI 處理後強制顯示 `PanGrabbing.cur`，避免游標被重設；視窗啟用與開始平移時確保掛載。
- `Helpers/ZoomFitHelper.cs`、`Views/MainWindow.xaml(.cs)`、`ViewModels/MainViewModel.cs`：縮放百分比改為按鈕，點擊依目前頁面寬度與視窗寬度計算符合寬度的縮放比例，限制於設定的縮放範圍並捲動至目前頁面。
- `Views/MainWindow.xaml(.cs)`：跳頁清單改用字串項目來源與穩定的索引查詢，新增 `NavigateToPage` 單一導覽流程，避免重複 `ScrollToPage`。
- `Models/EditorToolMode.cs`、`Models/AnnotationKind.cs`、`ViewModels/MainViewModel.cs`、`Services/IPageMosaicService.cs`、`Services/PageMosaicService.cs`、`Helpers/MosaicHelper.cs`、`Helpers/MosaicRegionHelper.cs`、`Services/PdfSharpEditService.cs`、`App.xaml.cs`：高斯模糊全面更名並改為 8 PDF pt 方塊平均色的馬賽克演算法，保留旋轉、Undo/Redo、PDF 匯出流程。
- `Helpers/ColorPalette.cs`、`Strings/zh-Hant/Resources.resw`：色盤由 16 色增加到 20 色（新增棕、萊姆綠、青、紫羅蘭），色盤改為 4 欄 × 5 列。
- `Views/MainWindow.xaml(.cs)`：新增 8、10 線寬選項；重繪矩形外框、橢圓外框與馬賽克圖示；刪除標註按鈕移到主工具列並只顯示圖示，依是否有選取標註啟用；樣式列只保留編輯文字／更換圖片動作。
- `tests/SimplePdfEditor.Tests/EditorEnhancementTests.cs`：更新 20 色、馬賽克與座標測試，新增符合寬度縮放計算測試。
- `Directory.Build.props`、`README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/DESIGN.md`、`docs/ARCHITECTURE.md`、`docs/PRIVACY.md`：版本提升至 `1.7.0` 並更新功能說明。

### 問題與解法
- WinUI 3 指標事件中直接呼叫 `SetCursor` 會被 XAML 的游標管理覆蓋，且實際接收滑鼠訊息的是 XAML 內容子視窗而非主視窗 → 以 `EnumChildWindows` 子類別化主視窗與所有子視窗，攔截 `WM_SETCURSOR` 並在 `WM_MOUSEMOVE` 處理完成後再次套用握拳游標。
- 跳頁清單直接將 `ListViewItem` 加入 `Items` 會使 `ClickedItem` 型別與預期不符，且設定頁碼後又額外呼叫一次 `ScrollToPage` → 改用資料項目來源、以儲存清單取得索引，並統一由 `NavigateToPage` 設定頁碼與捲動。
- 高斯模糊改為馬賽克需同時處理裁切、方格平均、頁面旋轉與 PDF 匯出 → 沿用原本的渲染裁切與旋轉管線，僅替換核心為方塊平均演算法並同步更名所有型別與資源鍵。
- 建置時既有 `SimplePdfEditor.exe` 正在執行造成檔案鎖定 → 先以暫存 artifacts 路徑完成編譯與測試，最終驗證前需關閉執行中的應用程式。

### 待辦／已知限制
- 馬賽克方格大小固定約 8 PDF pt，暫不提供強度調整。
- 需於 Windows 11 桌面環境手動驗證握拳游標、符合寬度、跳頁、20 色色盤、8／10 線寬、工具列刪除按鈕、圖示與馬賽克效果。

---

## 2026-12-15 - v1.6.0（專案文件與 MIT 開源授權）

### 目標
補齊繁體中文專案文件（專案說明、使用指南、系統架構與技術文件、系統設計文件、隱私權政策、貢獻指南、安全性政策），加入 MIT License，並將專案提交至 GitHub 公開檔案庫 `mark216tw/win-pdfeditor-01`。

### 變更
- `LICENSE`：新增 MIT License（Copyright © 2026 Mark），供 GitHub 辨識授權。
- `README.md`：改寫為完整專案說明，包含功能特色、系統需求、建置／測試／發佈指令、快捷鍵、專案結構、技術棧、文件索引、隱私權與安全性摘要、已知限制與授權。
- `CONTRIBUTING.md`、`SECURITY.md`：新增貢獻流程、程式碼規範與安全性漏洞回報政策。
- `docs/USER_GUIDE.md`：新增使用指南（安裝啟動、介面總覽、檔案操作、瀏覽縮放、頁面管理、各標註工具、樣式列規則、再編輯、外觀與檔案關聯設定、視窗狀態、快捷鍵、疑難排解、已知限制）。
- `docs/ARCHITECTURE.md`：新增系統架構與技術文件（技術棧、分層架構、DI、核心服務、狀態管理、執行緒模型、建置設定、測試架構、效能與擴充點）。
- `docs/DESIGN.md`：新增系統設計文件（設計原則、使用流程、UI 與互動狀態機、資料模型、座標換算、渲染管線、文字貼合與模糊演算法、Undo/Redo、存檔設計、主題與錯誤處理、測試設計、設計取捨）。
- `docs/PRIVACY.md`：新增隱私權政策（本機資料儲存位置與不收集資料說明）。
- `docs/DEV_LOG.md`：新增本次文件與開源授權紀錄。

### 問題與解法
- 既有專案資料夾尚未初始化 Git 且無遠端儲存庫 → 以 `git init` 初始化、設定本機提交身分 `mark216tw <mark216tw@gmail.com>`，並使用已登入的 `gh` CLI 建立公開儲存庫 `win-pdfeditor-01` 後推送。
- GitHub 授權辨識依賴根目錄 `LICENSE` 檔 → 加入標準 MIT License 全文並於 `README.md` 標示，推送後以 GitHub API 確認 `license.spdx_id = MIT`。
- 文件需與實際程式行為一致（例如可再編輯標註種類不含畫筆與浮水印、高斯模糊固定 6 pt、儲存後標註扁平化、視窗最小尺寸 960×640）→ 逐一核對 `MainWindow.xaml.cs`、`DocumentTabViewModel.cs`、`PdfSharpEditService.cs`、`PageBlurService.cs`、`AnnotationStyleResolver.cs` 等原始碼後撰寫。

### 待辦／已知限制
- 本次僅新增／更新文件與授權，未變更應用程式程式碼，版本維持 `1.6.0`。
- README 尚未加入實際操作截圖（需於 Windows 11 桌面環境擷取）。

---

## 2026-12-15 - v1.6.0

### 目標
將螢光筆、白色遮罩改為拖曳選取範圍；樣式列只顯示與目前工具／標註相關的選項；顏色收合為單一圖示與 16 色選單並修正 hover 變白；矯正矩形／橢圓圖示置中；新增高斯模糊工具與拖曳平移握拳游標。

### 變更
- `Helpers/AnnotationStyleFeatures.cs`、`Helpers/AnnotationStyleResolver.cs`：新增樣式特徵旗標與依工具／標註種類解析顯示項目的規則。
- `Helpers/ColorPalette.cs`、`Helpers/PaletteColor.cs`、`Strings/zh-Hant/Resources.resw`：新增 16 色色盤、顏色名稱與高斯模糊／模糊錯誤等字串資源。
- `Styles/Controls.xaml`、`Styles/Themes/DefaultColors.xaml`：移除色塊 hover 覆寫背景為白色的設定，改以外框提示；移除 `AppColorSwatchHoverBrush`。
- `Views/MainWindow.xaml`：樣式列重構為顏色、字級、線寬與標註動作群組；顏色改為單一圖示按鈕加 4×4 Flyout 色盤；新增高斯模糊工具列／選單項目；重畫矩形／橢圓 16×16 圖示幾何。
- `Views/MainWindow.xaml.cs`：顏色按鈕與色盤建置／選取狀態更新；樣式群組依規則顯示並處理分隔線；螢光筆、白色遮罩與高斯模糊共用拖曳繪製；模糊標註建立、選取、移動／縮放後重新產生與快取失效；平移時切換握拳游標。
- `Models/EditorToolMode.cs`、`Models/AnnotationKind.cs`、`ViewModels/MainViewModel.cs`：新增 `GaussianBlur` 工具模式、標註種類與狀態。
- `Helpers/GaussianBlurHelper.cs`、`Helpers/BlurRegionHelper.cs`、`Helpers/NormalizedRect.cs`、`Services/IPageBlurService.cs`、`Services/PageBlurService.cs`：新增可分離式高斯模糊、頁面旋轉座標換算與模糊影像區塊產生服務（WinRT 解碼／PNG 編碼）。
- `Services/PdfSharpEditService.cs`、`App.xaml.cs`：模糊標註寫入 PDF（含旋轉補償）並註冊 `IPageBlurService`。
- `Helpers/NativeCursorHelper.cs`、`Assets/Cursors/PanGrabbing.cur`、`SimplePdfEditor.csproj`：新增自訂握拳游標與原生游標切換，游標檔隨輸出複製。
- `tests/SimplePdfEditor.Tests/EditorEnhancementTests.cs`：新增 16 色色盤、樣式規則矩陣、旋轉座標換算、高斯模糊核心、Undo/Redo 與模糊 PDF 匯出測試。
- `Directory.Build.props`、`README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本提升至 `1.6.0` 並更新文件。

### 問題與解法
- 色塊 hover 變白源自 `ColorSwatchButtonStyle` 的 `PointerOver` 直接覆寫 `SwatchBorder.Background` 為白色筆刷 → 改為只調整外框粗細與顏色。
- 高斯模糊直接修改 PDF 內容串流不可行 → 以 `IPdfRenderService` 渲染原頁、裁切選取區域、套用可分離高斯核心後編碼 PNG 覆蓋，預覽與匯出共用同一份影像；區塊外圍多取 3σ 再裁回避免邊緣接縫。
- 移動或縮放模糊區塊時快取影像會過期或位置錯誤 → 拖曳結束依最終範圍重新產生影像，清除 `BitmapImage` 快取，並與位置更新合併成單次 Undo。
- 旋轉頁面的模糊區塊方向與位置需一致 → 新增視覺座標與來源座標換算、影像順時針旋轉，以及 PDF 匯出時反向旋轉補償。
- WinRT 非同步操作不支援 `ConfigureAwait` → 以 `AsTask` 轉成 `Task` 後再 `ConfigureAwait(false)`；`Buffer` 與 `Windows.Storage.Streams.Buffer` 名稱衝突 → 明確使用 `System.Buffer.BlockCopy`。
- PowerShell `Set-Content -Encoding UTF8` 在 Windows PowerShell 5.1 重新編碼造成中文原始碼亂碼 → 以編輯工具重寫受影響檔案，後續避免用 PowerShell 讀寫含中文的 UTF-8 原始碼。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 高斯模糊為固定中等強度（6 PDF pt），暫不提供強度調整。
- 高斯模糊影像取自原始 PDF 頁面內容；同一工作階段中先畫在模糊範圍下的其他標註會被覆蓋而非被模糊，之後在該範圍新增的標註則繪製於模糊層之上。
- 本次僅完成 Debug 建置、單元測試與游標檔載入驗證，UI 視覺、滑鼠互動與旋轉頁面模糊位置仍需於 Windows 11 桌面環境實測確認。

---

## 2026-12-15 - v1.5.0

### 目標
修正縮放控制點未跟隨外框與完成拖曳後圖片閃爍問題，讓文字字級緊貼外框縮放，改善字級下拉選單並新增粗體與更大字級選項，加入點擊頁碼跳頁選單，並讓 `Ctrl` + 滾輪以滑鼠指標為中心縮放。

### 變更
- `Helpers/AnnotationLayoutHelper.cs`：新增依外框寬高與文字換行計算貼合字級與所需高度的方法，保留原字級比例縮放方法。
- `Models/PageAnnotation.cs`、`ViewModels/MainViewModel.cs`：新增 `IsBold` 屬性與 `SelectedIsBold` 狀態，並納入複製與 Undo/Redo。
- `Services/WindowsFontResolver.cs`、`Services/PdfSharpEditService.cs`：以 `XStyleSimulations.BoldSimulation` 支援粗體 PDF 匯出，文字與浮水印皆套用粗體設定。
- `Views/MainWindow.xaml`、`Strings/zh-Hant/Resources.resw`：字級下拉選單加寬並加入粗體切換按鈕；頁碼控制項改為可點擊按鈕與跳頁清單 Flyout。
- `Views/MainWindow.xaml.cs`：記錄選取控制點並在縮放時同步更新虛線與控制點位置；快取解碼後圖片並在完成拖曳移動／縮放且已有選取框時避免重建重疊層；文字縮放改以貼合外框方式重新計算字級；字級上限擴充至 72 並新增 48／64；新增粗體切換與跳頁清單事件；`Ctrl` + 滾輪縮放改擷取游標所在頁面與正規化位置，完成尺寸更新後調整捲動位移維持指標錨點。
- `tests/SimplePdfEditor.Tests/AnnotationLayoutHelperTests.cs`、`tests/SimplePdfEditor.Tests/DocumentWorkflowTests.cs`：新增字級貼合、換行高度與粗體匯出／復原測試。
- `Directory.Build.props`、`README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本提升至 `1.5.0` 並更新文件。

### 問題與解法
- 圖片標註在每次重繪時重新解碼造成拖曳完成後閃爍，且完成拖曳會重建整個重疊層 → 以標註 Id 快取 `BitmapImage`，已完成拖曳且已有選取框時僅更新模型與選取框，不重建重疊層。
- 文字字級原本固定依初始比例縮放且含內距，無法貼合外框 → 移除文字方塊內距並改以字元寬度估算換行後求最大可容納字級，`LineHeight` 與估算行高一致。
- WinUI 3 的 `FontWeights` 位於 `Microsoft.UI.Text` 命名空間 → 改用 `Microsoft.UI.Text.FontWeights`。
- 以比例換算捲動位置無法保持游標錨點 → 縮放前擷取游標所在頁面與正規化座標，於更新頁面尺寸後反推目標水平／垂直位移並在版面更新後套用。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 手繪筆與浮水印仍不支援選取再編輯。
- 文字字元寬度為估算值，實際字型顯示與換行可能與估算略有差異。
- 本次僅完成編譯與單元測試，UI 視覺與互動仍需於 Windows 11 桌面環境實測確認。

---

## 2026-12-15 - v1.4.0

### 目標
縮小工具列與分頁列高度及工具圖示間距，改善標註再編輯、文字方塊縮放、顏色色塊回饋與圖片插入流程，並將執行檔更名為 `SimplePdfEditor.exe`。

### 變更
- `Directory.Build.props`、`SimplePdfEditor.csproj`、`WindowsFileAssociationService.cs`：版本遞增至 `1.4.0`；`AssemblyName` 改為 `SimplePdfEditor`，後備執行檔名稱同步更新。
- `Styles/Controls.xaml`、`Styles/Themes/DefaultColors.xaml`、`Views/MainWindow.xaml`：新增主工具列緊湊按鈕與顏色色塊自訂樣式、白色 Hover 筆刷；縮小工具列高度／按鈕寬度／間距、右側控制按鈕，以及 `TabView` 分頁列高度與關閉／新增按鈕尺寸。
- `Helpers/AnnotationLayoutHelper.cs`、`Helpers/BitmapHelper.cs`：新增文字字級等比縮放、圖片置中與長寬比換算輔助方法，以及圖片像素尺寸讀取。
- `Views/MainWindow.xaml.cs`：移除標註點擊再編輯的瀏覽模式限制；文字對話框開啟後自動聚焦輸入框；文字縮放即時更新字級並寫入同一次 Undo；圖片工具改為點擊立即選檔、選檔後置中插入並選取；移除 `EditorToolMode.Image` 工具模式。
- `ViewModels/MainViewModel.cs`、`Models/EditorToolMode.cs`、`Strings/zh-Hant/Resources.resw`：移除圖片工具模式狀態、更新操作提示與新增圖片讀取失敗訊息。
- `tests/SimplePdfEditor.Tests/AnnotationLayoutHelperTests.cs`：新增字級縮放邊界與圖片長寬比置中測試。
- `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`AGENTS.md`：更新功能說明、發行文件與組件名稱備註。

### 問題與解法
- WinUI 3 預設 `AppBarButton` 寬度為 68 DIP，即使標籤收合仍佔用大量橫向空間 → 以 `DefaultAppBarButtonStyle`／`DefaultAppBarToggleButtonStyle` 為基礎建立 36×32 緊湊樣式，並覆寫 `CommandBar` 的按鈕高度與圖示邊距資源。
- 圖片工具原本需先點擊頁面才開啟選檔對話框 → 改為命令式按鈕，點擊即呼叫原生檔案對話框，選檔後以頁面尺寸與圖片像素比例計算置中範圍。
- 文字縮放後字級可能非預設選項 → 屬性列字級清單動態加入目前實際字級並選取，確保顯示與實際值一致。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 手繪筆與浮水印仍不支援選取再編輯。
- 既有 `.pdf` 檔案關聯所指執行檔路徑因更名而失效，需重新註冊。
- 本次僅完成編譯與單元測試，UI 視覺與互動仍需於 Windows 11 桌面環境實測確認。

---

## 2026-12-15 - v1.3.0

### 目標
修正剛載入 PDF 時畫面短暫空白的問題，重整工具列兩層分群與全數圖示（解決重複、缺字與文不對題，瀏覽工具改為滑鼠箭頭），並於瀏覽模式支援按住滑鼠左鍵拖曳平移畫面。

### 變更
- `Directory.Build.props`：版本遞增至 `1.3.0`（`AssemblyVersion` / `FileVersion` 同步為 `1.3.0.0`）。
- `src/SimplePdfEditor/Views/MainWindow.xaml`、`Strings/zh-Hant/Resources.resw`：
  - 工具列分層重整：第一層（`PrimaryCommands`）依「檔案／歷史復原／瀏覽與常用標註／形狀與遮罩／頁面旋轉」分為 5 群；第二層（`SecondaryCommands`，`OverflowButtonVisibility="Visible"`）依「頁面管理／文件處理與批次工具／檢視與系統設定」分為 3 群。
  - 全數工具圖示重整：以已驗證之 Windows 11 `Segoe Fluent Icons`（`FontIcon`）搭配 16×16 向量 `PathIcon` 取代舊版 `Symbol`，確保零重複、零缺字且語意精準；「瀏覽／選取再編輯」改為滑鼠箭頭圖示，左右旋轉改為對稱逆時針／順時針箭頭，矩形／橢圓改為空心外框，白色遮罩改為橡皮擦圖示。
  - `PageViewportHost` 設為 `VerticalAlignment="Stretch"` 並掛載指標事件支援瀏覽拖曳平移。
- `src/SimplePdfEditor/Views/MainWindow.xaml.cs`：
  - 修正載入 PDF 時畫面空白：改為僅在重建頁面或縮放時取消舊渲染，不再於 `SizeChanged` / `ViewChanged` 誤取消進行中的可視頁渲染，並以 `RenderingRasterWidth` / `RenderingRotation` 與 `IsOverlayRendered` 避免競態略過；同時優先渲染可視範圍內頁面，待首頁顯示完成後再啟動背景縮圖渲染。
  - 實作瀏覽模式按住滑鼠左鍵拖曳平移（`PageViewportHost_PointerPressed` / `Moved` / `Released` / `CaptureLost`），且不影響既有標註的點擊選取、拖曳移動與四角縮放。
  - 同步第二層工具列按鈕之啟用狀態（`UpdateUiState`）。
- `CHANGELOG.md`、`RELEASE_NOTES.md`：更新至 `v1.3.0`。

### 問題與解法
- 載入 PDF 時 `WorkspaceGrid` 切換顯示會連續觸發 `SizeChanged`、`ViewChanged` 與 `TryEnqueue`，導致 `RenderVisiblePagesAsync` 反覆取消前一次的 `CancellationTokenSource`，且未結束的 `host.IsRendering == true` 使後續渲染直接略過第 1 頁，再加上縮圖渲染同時競爭 WinRT `PdfDocument` → 改為以文件層級生命週期管理 `_pageRenderCts`、區分可視主頁與緩衝頁優先順序、精確比對 `RenderingRasterWidth`/`RenderingRotation`，並於可視頁渲染完成後再非同步載入縮圖。
- 舊版 `Symbol` 圖示在 Windows 11 出現重複（左右旋轉共用 `Rotate`）、文不對題（遮罩用 `Stop`、矩形用 `Crop`、橢圓用 `Target`、合併用 `Library`）與部分缺字風險 → 逐一驗證 `SegoeIcons.ttf` 字形並對方向／形狀／游標類圖示改採 16×16 `PathIcon`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-15 - v1.2.0

### 目標
優化瀏覽與編輯操作體驗：工具列靠左僅顯示圖示（工具名稱改至 ToolTip）、支援 Ctrl+滑鼠滾輪縮放、改為連續跨頁無外圍間距瀏覽、支援文字／遮罩／矩形／橢圓／圖片標註再編輯、加速圖片檔案選取對話框開啟速度，並將應用程式圖示改為紅色「P」。

### 變更
- `Directory.Build.props`：版本遞增至 `1.2.0`（`AssemblyVersion` / `FileVersion` 同步為 `1.2.0.0`）。
- `src/SimplePdfEditor/Assets/AppIcon.png`、`AppIcon.ico`：重新繪製紅色「P」多解析度圖示（16～256px）。
- `src/SimplePdfEditor/Helpers/NativeFileDialogHelper.cs`：新增原生 Win32 `GetOpenFileNameW`（`comdlg32.dll`）圖片選取工具並記憶上次目錄，避開未封裝 WinUI 3 呼叫 WinRT `FileOpenPicker` 的啟動與圖片庫列舉延遲。
- `src/SimplePdfEditor/ViewModels/DocumentTabViewModel.cs`：新增依頁碼索引之 `AddAnnotationToPage`、`RemoveAnnotationFromPage`、`UpdateAnnotationOnPage` 方法（含 Undo/Redo 紀錄）。
- `src/SimplePdfEditor/Views/MainWindow.xaml`、`MainWindow.xaml.cs`、`Strings/zh-Hant/Resources.resw`：
  - `CommandBar` 設為 `HorizontalAlignment="Left"` 與 `DefaultLabelPosition="Collapsed"`，所有按鈕名稱與快捷鍵改顯示於 `ToolTipService.ToolTip`。
  - `PageScrollViewer` 改為 `Padding="0"` 無外圍間距，並改為垂直堆疊之連續多頁捲動檢視（視窗可見範圍延遲渲染 + 捲動自動同步目前頁碼）。
  - 新增 `PageViewportHost_PointerWheelChanged` 支援 `Ctrl + 滑鼠滾輪` 縮放畫面並阻擋同時捲動。
  - 實作文字、遮罩、矩形、橢圓、圖片標註之選取、四角拖曳縮放、拖曳移動、雙擊編輯文字／更換圖片、右鍵選單、屬性列即時修改與 `Delete` / `Esc` 快捷鍵。
- `tests/SimplePdfEditor.Tests/DocumentWorkflowTests.cs`：新增跨頁標註再編輯與 Undo/Redo 單元測試。
- `CHANGELOG.md`、`RELEASE_NOTES.md`：更新至 `v1.2.0`。

### 問題與解法
- 未封裝 WinUI 3 呼叫 `Windows.Storage.Pickers.FileOpenPicker` 並指定 `PicturesLibrary` 會觸發 WinRT PickerHost 代理啟動與媒體庫列舉延遲 → 改用原生 Win32 `GetOpenFileNameW` 實作即時開啟。
- `MainWindow.xaml.cs` 同時引用 `System.Reflection` 與 `Microsoft.UI.Xaml.Input` 導致 `Pointer` 型別名稱衝突 → 明確限定為 `Microsoft.UI.Xaml.Input.Pointer`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 標註存檔後會寫入 PDF 內容層；再編輯功能適用於當次尚未存檔或剛加入的標註物件。

---

## 2026-12-15 - v1.1.0

### 目標
擴充 Phase 2 標註編輯功能（手繪畫筆、形狀、圖片／電子簽名、浮水印、頁碼、浮動屬性列、五款主題），並實作 Windows 11 `.pdf` 檔案關聯設定與命令列開檔支援。

### 變更
- `Directory.Build.props`：版本遞增至 `1.1.0`（`AssemblyVersion` / `FileVersion` 同步為 `1.1.0.0`）。
- `Models/`：擴充 `EditorToolMode`、`AnnotationKind`、`PageAnnotation`（新增 `ColorHex`、`StrokeThickness`、`Opacity`、`StrokePoints`、`ImageBytes`）、新增 `NormalizedPoint`、`UserSettings.ColorTheme`。
- `Services/IFileAssociationService.cs`、`Services/WindowsFileAssociationService.cs`：實作免管理員權限的 `HKCU` `.pdf` ProgID / OpenWithProgids / Capabilities 檔案關聯註冊、解除、狀態查詢與 `SHChangeNotify` 刷新，並支援開啟 `ms-settings:defaultapps`。
- `App.xaml.cs`：註冊 `IFileAssociationService` 並解析命令列 `.pdf` 檔案參數於啟動時自動開啟。
- `Services/PdfSharpEditService.cs`：擴充 `DrawAnnotations` 支援 `Ink`、`Rectangle`、`Ellipse`、`Image`（`XImage.FromStream`）、`Watermark`（斜角半透明文字）與自訂顏色／線寬。
- `Helpers/ColorHexHelper.cs`、`Helpers/ThemeManager.cs`：新增色碼解析與五款主題色彩（黃色護眼、經典藍、森林綠、暮色紫、中性灰）獨立切換。
- `ViewModels/`、`Views/MainWindow.xaml(.cs)`、`Strings/zh-Hant/Resources.resw`：新增工具列按鈕、浮動標註屬性列、拖曳繪製互動、浮水印／頁碼與「設定與檔案關聯」對話框。
- `tests/SimplePdfEditor.Tests/DocumentWorkflowTests.cs`：新增 Phase 2 標註寫入／復原與色碼解析測試。
- `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`：更新至 `v1.1.0`。

### 問題與解法
- Windows 11 受保護的 `UserChoice` 機制禁止程式直接竄改預設開啟程式雜湊 → 透過標準 `HKCU\Software\Classes` 註冊 ProgID + `RegisteredApplications\Capabilities` 讓應用程式出現在右鍵開啟與系統預設清單，並提供一鍵開啟 `ms-settings:defaultapps` 引導使用者完成預設切換。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 後續可評估導入單一實例（Mutex / Named Pipe）使雙擊第二份 PDF 時於現有視窗開新分頁，以及 PDFium 原生文字搜尋選取。

---

## 2026-12-15 - v1.0.0

### 目標
建立「簡單PDF編輯器」（`Com.Mark.SimplePdfEditor`）WinUI 3 + .NET 10 Phase 1 可編譯執行版本，提供系統選單、工具列、多頁籤瀏覽、縮圖側邊欄、頁面管理（旋轉／排序／插頁／刪除／合併／匯出單頁）、標註（文字／螢光筆／遮罩）、Undo/Redo 與視窗狀態記憶。

### 變更
- `AGENTS.md`：補齊「專案專屬補充」（命名空間 `Com.Mark.SimplePdfEditor`、WinUI 3、PDF 服務抽象與已知限制）。
- `Directory.Build.props`、`Directory.Packages.props`、`SimplePdfEditor.sln`：建立共用編譯設定與中央套件版本管理。
- `src/SimplePdfEditor/Assets/`：產生多解析度 `AppIcon.ico` 與 `AppIcon.png`。
- `src/SimplePdfEditor/Styles/`、`Strings/zh-Hant/Resources.resw`：建立淺色／深色主題資源字典、共用樣式與繁體中文語系資源。
- `src/SimplePdfEditor/Models/`、`Services/`：實作 `WinRtPdfRenderService`（LRU 快取）、`PdfSharpEditService`（含 `WindowsFontResolver` 繁中字型解析與原子存檔）、`UndoRedoManager`、`SettingsService`、`ResourceService`。
- `src/SimplePdfEditor/Helpers/`、`ViewModels/`、`Views/`：實作 `WindowStateHelper`（含 `DisplayArea` 多螢幕檢查）、`MainViewModel`、`DocumentTabViewModel`、`MainWindow` 與完整系統選單／工具列／畫布互動。
- `tests/SimplePdfEditor.Tests/`：新增工作流程、PDF 編輯合併匯出與設定檔讀寫單元測試。
- `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`：補齊專案文件。

### 問題與解法
- `PDFsharp` 6.2.4 傳遞依賴之 `System.Security.Cryptography.Pkcs` 8.0.1 觸發 NuGet 安全警告（`NU1902`/`NU1903`），而 `PDFsharp` 6.5.0 改採授權檢查（`PdfSharpLicenseException`）→ 維持純 MIT 授權之 `PDFsharp 6.2.4`，並於 `Directory.Packages.props` 啟用 `CentralPackageTransitivePinningEnabled` 將 `System.Security.Cryptography.Pkcs` 固定至 `10.0.16`。
- `tests/SimplePdfEditor.Tests` 啟用 `UseWinUI` 時造成 `testhost` 找不到 `Microsoft.TestPlatform.CoreUtilities` → 於測試專案移除 `UseWinUI` 並設 `WindowsAppSDKSelfContained=false`。
- `PDFsharp 6.2.4` 讀取 `.ttc`（TrueType Collection，如 `msjh.ttc`）時於 `OpenTypeFontFace` 拋出 `NullReferenceException` → `WindowsFontResolver` 改為優先解析單一 `.ttf` 繁中字型（`kaiu.ttf`、`msjh.ttf`、`NotoSansTC-VF.ttf`、`segoeui.ttf`、`arial.ttf`）。
- `NETSDK1135: SupportedOSPlatformVersion 10.0.22000.0 不得高於 TargetPlatformVersion 10.0.19041.0` → 將 `Directory.Build.props` 的 `TargetFramework` 調整為 `net10.0-windows10.0.22000.0` 以對齊 Windows 11 最低版本。
- `CommunityToolkit.Mvvm` 8.4 於 WinUI 3 觸發 `MVVMTK0045`（欄位式 `[ObservableProperty]` 不相容 WinRT AOT）→ 全面改用 C# `partial` 屬性宣告 `[ObservableProperty]`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 後續 Phase 2 可擴充自由手繪畫筆、電子簽名、浮水印／頁碼批次加入與 PDFium 原生文字選取搜尋。

---

## 2026-11-23 - v1.0.0

### 目標
調整共用開發規範：UI 改為 WinUI 3／WPF 二選一、App 圖示與視窗狀態列為必做、平台提高為 Windows 11 以上。

### 變更
- `AGENTS.md`：技術基線 UI 改為 WinUI 3（建議）／WPF 二選一，平台改 Windows 11（build 22000）以上。
- `AGENTS.md`：專案結構、程式碼規範、共用界面補上 WPF 對照（.resx、DynamicResource、NavigationView 替代、WindowChrome 等）。
- `AGENTS.md`：第 5 章拆為「必要／選用」，App 圖示與視窗狀態改為必做並補兩框架作法。
- `AGENTS.md`：`TargetPlatformMinVersion` 改 `10.0.22000.0`，TFM 維持 `net10.0-windows10.0.19041.0`；發佈指令分 WinUI 3／WPF。
- `AGENTS.md`：專案專屬補充新增 UI 框架與最低平台欄位。

### 問題與解法
- 無。

### 待辦／已知限制
- 尚未建立實際專案驗證兩框架範本。
