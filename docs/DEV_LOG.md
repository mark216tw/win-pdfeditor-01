# 開發紀錄

最新紀錄放最上面。每次開發工作都要更新，不要事後補寫。

---

## 2026-12-29 - v1.23.0（可靠性、記憶體與進度回報）

### 目標
補上正式版錯誤紀錄、堵住關閉時的資料遺失、加入當機復原、限制記憶體用量、長作業可取消。

### 變更
- `FileLoggerProvider`；`App.xaml.cs` 另記錄背景執行緒與未觀察的 Task 例外。
- 關閉流程防重入；`IBrowsingSessionService.SaveAsync` 改回傳成敗，失敗時詢問儲存。
- `RecoveryStore`、`MainViewModel.Recovery.cs`、`Views/MainWindow.Recovery.cs`。
- `ByteBudgetLruCache`；縮圖清單以 `ContainerContentChanging` 依具現化項目渲染與釋放。
- `MainViewModel.Operations.cs`、忙碌遮罩進度列與取消；儲存／匯出／合併服務加入 `IProgress`。
- 版本 `1.23.0`。
- 以非自包含（framework-dependent）發佈 x64 與 ARM64 版本，產出 `SimplePdfEditor-v1.23.0-win-x64.zip`、`SimplePdfEditor-v1.23.0-win-arm64.zip` 並上傳 GitHub Release。

### 問題與解法
- 實機重複啟動發現啟動檔案偶爾未開啟：`InitializeWindowAsync` 同步完成時早於 `QueueStartupFiles` → 讀取佇列前先等 `RootGrid.Loaded`。

### 驗證
- Debug x64 建置 0 警告 0 錯誤；`dotnet test` 179 項通過；`dotnet format --verify-no-changes` 通過。
- 實機（12 頁測試 PDF，UI Automation）：旋轉後寫出復原檔、強制結束、重啟詢問並復原、連按關閉不閃退、不儲存後復原檔移除；連續啟動 8 次皆開啟檔案；側欄捲到末頁與頁面瀏覽模式縮圖正常。
- 未實機操作：進度列與取消按鈕、有密碼檔案的復原、記憶體用量量測。
- 發佈產物檢查：x64／ARM64 皆無 `coreclr.dll`、`hostfxr.dll`（非自包含），含 `SimplePdfEditor.pri` 與 4 個 `.xbf`。

### 待辦／已知限制
- 列印仍先把所有頁面轉成影像放在記憶體。
- OCR 沿用原有進度對話框。
- ARM64 未實測。

## 2026-12-29 - v1.22.0（儲存正確性與介面改善）

### 目標
修正「存出的檔案與畫面認知不一致」的問題，並補上常用操作。

### 變更
- `PdfSharpEditService`：標準註解（Form XObject 外觀）、原地修改保留書籤／表單、保留密碼、影像 PDF、內建旋轉頁面尺寸。
- `AnnotationRotationHelper`、`PageAnnotation.ContentRotation`：標註隨頁面旋轉。
- `HistoryBackupStore`、`UndoRedoManager.Transform`：儲存後保留復原紀錄。
- 渲染服務移除本程式註解（`AppAnnotationMarker`）。
- 安全塗黑匯出、底線／刪除線、書籤側欄、符合寬度／整頁、頁碼輸入、工具列下拉選單、首頁最近檔案；`Ctrl+P` 改印全部。
- 版本 `1.22.0`。

### 問題與解法
- PDFsharp 不處理 `/Rotate`，寬高與繪圖座標需自行換算。
- 書籤節點以自訂字典對應時點擊無反應 → 節點內容直接放 `OutlineItem`。
- 測試中清除備份會互相刪除 → 只清除本次執行前建立的備份。

### 驗證
- Debug x64 建置 0 警告 0 錯誤；`dotnet test` 171 項通過；`dotnet format --verify-no-changes` 通過。
- 實機（測試 PDF）：書籤跳頁、符合寬度、整頁、旋轉標註、儲存後復原、螢光／底線／刪除線、頁碼輸入、下拉選單、首頁最近檔案。

### 待辦／已知限制
- 未實機操作：安全塗黑對話框與檔案選取、列印、有密碼檔案的介面流程、旋轉後文字框與圖片的拖曳縮放。
- 未以 Acrobat／Edge 等第三方閱讀器確認註解外觀（僅以 PDFium 驗證）。
- 僅有擁有者密碼（開啟免密碼）的 PDF，儲存後限制仍會移除。
- ARM64 未實測。

---

## 2026-12-29 - v1.21.1（修正頁面文字模糊）

### 目標
修正中央瀏覽區 PDF 頁面文字模糊。

### 變更
- `Helpers/RenderScaleHelper.cs`：點陣寬度改為 `顯示寬度 × RasterizationScale` 四捨五入，移除 64px 進位（原本會造成非整數比例的二次縮放）。
- `Services/PdfiumPdfRenderService.cs`、`PdfiumNative.cs`：移除 `FPDF_LCD_TEXT`（子像素渲染的圖片經縮放／旋轉會產生彩邊）。
- `Views/MainWindow.xaml.cs`：`XamlRoot.Changed` 時重新渲染可視頁面。
- 更新對應單元測試；版本 `1.21.1`。

### 待辦／已知限制
- 實機量測（125% 縮放、100% 檢視）：畫面像素與 PDFium 輸出完全一致，已無二次縮放。
- 小字仍偏淡模糊，來自 PDFium 灰階反鋸齒（細筆畫呈淺灰）；使用者選擇中度加深（gamma 1.4，`Helpers/ScreenToneHelper.cs`），僅套用於畫面頁面與縮圖；頁面中的圖片也會略深。
- 超過 3200px 寬（高倍縮放）仍會由畫面放大。
- 旋轉頁面顯示：原以 `RotateTransform` 旋轉已拉伸的圖片，90°／270° 會變形，縮圖則未套用旋轉。改為以 `Helpers/BitmapRotationHelper.cs` 直接旋轉像素（頁面與縮圖共用），旋轉後重新渲染縮圖。註解座標處理未變更，尚未實機確認。

## 2026-12-26 - v1.21.0（頁籤 Hover 顯示完整檔案路徑）

### 目標
滑鼠移到文件頁籤上時，顯示完整檔案路徑。

### 變更
- `Views/MainWindow.xaml.cs`：新增 `GetTabToolTip` 輔助方法（`FilePath` 為空白時回傳 `null`）；於 `SyncDocumentTabs()` 建立 `TabViewItem` 與 `UpdateTabHeader()` 更新頁籤標題時，同步呼叫 `ToolTipService.SetToolTip` 設定完整檔案路徑。`DocumentTabViewModel.FilePath` 已有 `[NotifyPropertyChangedFor(nameof(DisplayTitle))]`，另存新檔後會自動觸發 `UpdateTabHeader`。
- 更新 `CHANGELOG.md`、`RELEASE_NOTES.md`、`README.md`、`docs/USER_GUIDE.md`；版本由 `1.20.0` 更新為 `1.21.0`（`AssemblyVersion`／`FileVersion` 同步為 `1.21.0.0`）。

### 問題與解法
- 先前一次建置曾於 `csc` 階段遭取消（`MSB5021`），重跑後正常；`dotnet build`（x64 Debug）0 警告 0 錯誤，`dotnet test` 141 項全數通過，`dotnet format --verify-no-changes` 無差異。
- 以非自包含（framework-dependent）發佈 x64 與 ARM64 版本，產出 `SimplePdfEditor-v1.21.0-win-x64.zip`、`SimplePdfEditor-v1.21.0-win-arm64.zip` 並上傳 GitHub Release。

### 待辦
- 實機確認頁籤 Hover 與另存新檔後的 ToolTip 更新（含路徑過長時的顯示）。
- ARM64 版尚未於 ARM64 裝置實測。

---

## 2026-12-18 - v1.20.0（調整圖片匯出子選單順序、右鍵新增移除頁面註解）

### 目標
將「匯出目前頁面為圖片」子選單順序統一為 JPG 圖片、PNG 圖片，並在頁面右鍵選單加入可套用於右鍵目標頁面的「移除頁面註解」。

### 變更
- `Views/MainWindow.xaml`：檔案選單的圖片匯出子選單改為 JPG 圖片在前、PNG 圖片在後。
- `Views/MainWindow.PageContextMenu.cs`：頁面右鍵選單的圖片子選單同步改為 JPG → PNG；選單末尾新增「移除頁面註解」，無註解時停用，點擊時清除右鍵目標頁面註解。
- `Views/MainWindow.PageAndSettings.cs`：抽出 `ClearPageAnnotationsAsync`，讓工具列／編輯選單與右鍵選單共用同一清除與重繪流程，保留既有 Undo/Redo。
- `Strings/zh-Hant/Resources.resw`：新增 `PageContextMenuClearAnnotations`（「移除頁面註解」）。
- 更新 `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/DESIGN.md`；版本由 `1.19.0` 更新為 `1.20.0`（`AssemblyVersion`／`FileVersion` 同步為 `1.20.0.0`）。

### 問題與解法
- 右鍵選單的動作需作用於右鍵點擊頁面而非可能已變動的目前頁面 → 沿用 `TryActivateContextPage` 鎖定目標頁面，再執行共用的清除流程；頁面瀏覽縮圖選單因共用建構流程一併套用。
- 左側縮圖側邊欄為多選批次選單且無圖片匯出子選單 → 本次不變更其操作範圍。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64 --no-restore`：0 警告、0 錯誤。
- `dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64 --no-build`：141 項全部通過。
- `dotnet format SimplePdfEditor.sln --verify-no-changes --no-restore`：通過。

### 待辦
- 尚未以實際 WinUI 視窗手動驗證選單順序、無註解停用狀態與清除後 Undo/Redo；ARM64 未實測。

---

## 2026-12-18 - v1.19.0（整合頁面右鍵選單、新增匯出項目與百分比重設 100%）

### 目標
修正全選頁面文字後取消選取，再按右鍵只剩文字選取兩項的問題；移除頁面右鍵選單的縮放項目，加入匯出目前頁面圖片與匯出文字；將右下角縮放百分比點擊行為改為重設 100%。

### 變更
- `Views/MainWindow.PageContextMenu.cs`：合併文字選取選單與頁面選單，於瀏覽與選取文字模式皆顯示完整頁面操作；有文字選取時加入「複製選取文字 (Ctrl+C)」與「取消選取」；移除縮放項目，加入「匯出目前頁面為圖片」（PNG／JPG 子選單）與「匯出文字...」；頁面瀏覽縮圖選單同步加入兩個匯出項目。
- `ViewModels/MainViewModel.cs`、`Views/MainWindow.FileOperations.cs`：新增可指定頁面模型的 `ExportPageImageAsync`，頁面右鍵的圖片匯出固定使用右鍵目標頁面與頁碼檔名。
- `Views/MainWindow.TextExport.cs`：抽出可指定預設頁面的匯出流程；右鍵開啟匯出文字對話框時預設選取右鍵頁面，仍可選擇全部頁面或自訂頁碼。
- `Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.PageAndSettings.cs`、`Views/MainWindow.Rendering.cs`：縮放百分比按鈕改名為 `ZoomPercentButton`，點擊改呼叫 `ResetZoom_Click`；ToolTip 與自動化名稱統一為「重設縮放 (100%)」；移除符合寬度專用方法、`_pendingFitWidthPageIndex` 分支與 `Helpers/ZoomFitHelper.cs`。
- `Strings/zh-Hant/Resources.resw`：新增右鍵匯出圖片／文字字串與 `ToolbarZoomReset`；移除頁面右鍵縮放字串、`ZoomFitWidthLabel`、`TextSelectionMenuSelectAll`。
- `tests/SimplePdfEditor.Tests/PageBrowserZoomTests.cs`、`EditorEnhancementTests.cs`：新增指定頁面圖片匯出目標驗證測試，移除已無用途的 `ZoomFitHelper` 測試。
- 更新 `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/DESIGN.md`、`docs/ARCHITECTURE.md`；版本由 `1.18.0` 更新為 `1.19.0`（`AssemblyVersion`／`FileVersion` 同步為 `1.19.0.0`）。

### 問題與解法
- 全選本頁文字會切換至「選取文字」模式，而取消選取只清除選取狀態、不離開模式；原本頁面重疊層遇到選取文字模式就只建立文字選取選單，導致其他頁面操作消失 → 改為統一建構頁面選單，文字操作成為選單中的額外群組，取消選取後仍保留完整頁面操作。
- 右鍵匯出圖片與文字若依賴可變動的目前頁面，對話框開啟期間可能作用到錯誤頁面 → 圖片匯出先擷取目標頁面模型並於匯出前重新驗證文件與頁面；匯出文字對話框以右鍵頁面作為「目前頁面」選項的目標頁碼。
- 縮放百分比改為重設 100% 後，原符合寬度流程成為死碼 → 一併移除按鈕事件、待處理頁面索引分支與 `ZoomFitHelper`，避免殘留未使用邏輯。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64 --no-restore`：0 警告、0 錯誤。
- `dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64 --no-build`：141 項全部通過。
- `dotnet format SimplePdfEditor.sln --verify-no-changes --no-restore`：通過。

### 待辦
- 尚未以實際 WinUI 視窗手動驗證右鍵選單外觀、匯出檔案對話框流程與點擊百分比重設 100% 的實際畫面；ARM64 未實測。

---

## 2026-12-18 - v1.18.0（新增瀏覽頁面滑鼠右鍵選單）

### 目標
在瀏覽頁面時提供滑鼠右鍵選單：標準檢視的「瀏覽」模式可於頁面內容按右鍵操作該頁；頁面瀏覽模式可於頁面縮圖按右鍵操作該頁，同時保留既有標註選單與文字選取選單的優先順序。

### 變更
- `Views/MainWindow.PageContextMenu.cs`：新增頁面右鍵選單 partial class，集中處理頁面重疊層與頁面瀏覽縮圖的右鍵事件、選單建構、目標頁面鎖定與動作分派；原本位於 `MainWindow.TextSelection.cs` 的 `PageOverlayCanvas_RightTapped` 移至本檔。
- `Views/MainWindow.xaml`：頁面瀏覽模式頁面項目（`DataTemplate` 的 `Border`）加入 `RightTapped="PageBrowserItem_RightTapped"`。
- `ViewModels/MainViewModel.cs`：新增可接收指定頁面的 `ExportPageAsync`、`RenderPrintPagesAsync(IReadOnlyList<PdfPageModel>)` 與 `PrintAsync(IReadOnlyList<PdfPageModel>, bool)`，原本以目前選取頁面為準的方法改為呼叫共用實作。
- `Views/MainWindow.FileOperations.cs`、`Views/MainWindow.Search.cs`、`Views/MainWindow.PageAndSettings.cs`：抽出可指定頁面的匯出 PDF、列印、複製頁面文字與符合寬度方法，供右鍵選單與原有按鈕共用。
- `Strings/zh-Hant/Resources.resw`：新增頁面右鍵選單字串（開啟此頁、複製本頁文字、全選本頁文字、縮放、旋轉、匯出與列印）。
- `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`、`docs/DEV_LOG.md`：更新功能說明、操作流程、檔案結構與開發紀錄。
- `Directory.Build.props`：版本由 `1.17.0` 更新為 `1.18.0`（`AssemblyVersion`／`FileVersion` 同步為 `1.18.0.0`）。

### 問題與解法
- 頁面瀏覽模式的 `GridView` 層級 `RightTapped` 在實際右鍵縮圖時未取得事件，選單未出現 → 將事件改掛在頁面項目 `DataTemplate` 的 `Border`（沿用既有 `PageBrowserItem_DoubleTapped` 模式），於 `PageBrowserItem_RightTapped` 取得對應頁面後顯示選單。
- 右鍵非目前頁面時若直接設定 `SelectedPageIndex` 會觸發自動捲動，畫面跳到該頁頂端 → 新增目標頁面啟用方法，在設定目前頁面時抑制 `ScrollToPage`，只更新選取頁面與縮圖選取狀態。
- 匯出、列印與複製文字若依賴可變動的目前選取頁面，對話框開啟期間可能作用到錯誤頁面 → 先擷取右鍵目標頁面，再以指定頁面模型呼叫共用匯出／列印／複製方法，並在執行前重新驗證文件與頁面索引。
- 為避免頁面選單覆蓋既有操作，`PageOverlayCanvas_RightTapped` 先判斷標註元素是否已處理事件，再依序分流文字選取選單、頁面選單；非瀏覽／非選取文字模式維持原行為。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64` 成功（0 警告、0 錯誤）；`dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64` 全部 141 項通過。
- 以三頁測試 PDF 啟動 Debug 建置，透過 UI Automation 驗證：
  - 標準檢視瀏覽模式於第 1 頁按右鍵顯示完整頁面選單，頁碼維持 `1 / 3`；「放大」使縮放由 100% 變為 115%，「實際大小 (100%)」回到 100%，「縮小」五次後為 25%。
  - 縮小後於第 2 頁按右鍵，頁碼由 `1 / 3` 更新為 `2 / 3` 且顯示頁面選單，未跳回第 1 頁。
  - 切換「選取文字」模式後按右鍵僅顯示文字選取選單（複製選取文字／全選本頁文字）。
  - 頁面瀏覽模式於第 2 頁縮圖按右鍵顯示開啟此頁、複製文字、旋轉、匯出與列印選單（不含縮放）；執行「開啟此頁」後回到標準檢視且頁碼為 `2 / 3`。

### 待辦
- 右鍵選單的匯出 PDF 與列印流程僅驗證選單與目標頁面切換，實際檔案對話框與列印預覽未在自動化流程完整執行；ARM64 未實測。

---

## 2026-12-18 - v1.17.0（新增匯出 TXT／Markdown／HTML 文字檔）

### 目標
新增「檔案 → 匯出文字...」，可將目前文件的 PDF 文字層匯出為 TXT、Markdown 或 HTML；每次詢問格式與匯出範圍（全部頁面／目前頁面／自訂頁碼），保留原文與換行，掃描型 PDF 沒有文字層時只提示先執行 OCR、不產生空檔。

### 變更
- `Models/TextExportFormat.cs`、`Models/TextExportPage.cs`、`Models/PreparedTextExport.cs`：文字匯出格式、頁面文字與準備結果模型。
- `Helpers/PageRangeParser.cs`：自訂頁碼解析與驗證（逗號／頓號／分號、全形與半形連字號、排序去重）。
- `Helpers/DocumentTextFormatter.cs`：TXT／Markdown／HTML 格式化、Markdown 跳脫、HTML 跳脫與完整 HTML5 文件（內嵌深色模式 CSS、`white-space: pre-wrap`）。
- `Services/IDocumentTextExportService.cs`、`Services/DocumentTextExportService.cs`、`App.xaml.cs`：新增文字匯出服務與 DI 註冊；`PrepareAsync` 擷取選取頁面文字層、`WriteAsync` 依格式以 UTF-8（TXT 含 BOM、MD／HTML 無 BOM）寫入。
- `ViewModels/MainViewModel.cs`：新增 `ExportDocumentTextAsync`，先準備內容，確認有文字後才呼叫儲存對話框與寫入；處理忙碌狀態、成功／無文字／錯誤訊息。
- `Views/MainWindow.TextExport.cs`、`Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`：新增匯出文字選單項目、格式與範圍 `ContentDialog`、頁碼驗證與選單啟用狀態。
- `Services/IDialogService.cs`、`Services/WinUiDialogService.cs`：新增 `PickSaveTextExportFileAsync`，依格式使用 `.txt`／`.md`／`.html` 與對應檔案類型名稱。
- `Strings/zh-Hant/Resources.resw`：新增匯出文字選單、對話框、格式、範圍提示／錯誤、頁碼標題與狀態訊息。
- `tests/SimplePdfEditor.Tests/PageRangeParserTests.cs`、`DocumentTextFormatterTests.cs`、`DocumentTextExportServiceTests.cs`：新增頁碼解析、三種格式與服務流程單元測試。
- `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`、`docs/DEV_LOG.md`：更新功能說明、操作流程與架構文件。
- `Directory.Build.props`：版本由 `1.16.7` 更新為 `1.17.0`（`AssemblyVersion`／`FileVersion` 同步為 `1.17.0.0`）。

### 問題與解法
- 若先開啟儲存對話框才擷取文字，沒有文字層時可能留下空白檔或覆蓋既有檔案 → 先以 `PrepareAsync` 擷取並判斷 `HasText`，確認有內容後才呼叫儲存對話框。
- 匯出僅選取部分頁面時，頁碼標題若重新編號會與原文件不一致 → 以目前頁序索引 + 1 作為實際頁碼標題。
- Markdown 原文中的 `#`、`-`、`*`、`[...]` 等字元可能被誤判為格式 → 統一以反斜線跳脫，並以行尾兩個空白保留換行；HTML 則以 `WebUtility.HtmlEncode` 跳脫標題與內容，避免標籤注入。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64` 成功（0 警告、0 錯誤）；`dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64` 全部 141 項通過。
- 以三頁中文／英文測試 PDF 啟動 Debug 建置，透過 UI Automation 驗證「檔案 → 匯出文字...」對話框、格式下拉（純文字／Markdown／HTML）、自訂頁碼範圍、無效範圍留在對話框並顯示錯誤，以及實際匯出 TXT（UTF-8 含 BOM、實際頁碼分段、中文內容正確）。

### 待辦
- Markdown／HTML 的 UI 儲存流程與掃描 PDF 無文字層提示尚待實機確認；ARM64 未實測。

---

## 2026-12-18 - v1.16.7（修正偏好設定對話框未置中與右側文字截斷）

### 目標
修正偏好設定對話框偏移、未置中且右側文字被裁切的問題。

### 變更
- `Views/MainWindow.PageAndSettings.cs`：移除 `ContentDialog.MaxWidth = 720`，改為在對話框資源設定 `dialog.Resources["ContentDialogMaxWidth"] = 700d`。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本更新為 `1.16.7`。

### 問題與解法
- WinUI 3 `ContentDialog` 預設模板的 `BackgroundElement` 以 `{ThemeResource ContentDialogMaxWidth}`（預設 548）限制最大寬度，直接設定 `ContentDialog.MaxWidth` 不會改變模板寬度；內容 `MinWidth = 600` 因此超出對話框右側，造成右側文字被截斷且視覺上看起來未置中 → 改以 `dialog.Resources` 覆寫 `ContentDialogMaxWidth` 為 700 後解決。
- 以 UI Automation 實測偏好設定對話框：內容左右界約 x=574～1345，對齊視窗中心 x=960，左右對稱且無截斷。

### 待辦
- 尚待使用者在實際螢幕縮放比例下確認外觀。

---

## 2026-12-18 - v1.16.6（偏好設定排版緊湊化）

### 目標
減少偏好設定對話框的卡片留白與垂直高度，讓設定項目更緊湊、減少捲動；不改設定項目、文案與儲存行為。

### 變更
- `Views/MainWindow.PageAndSettings.cs`：偏好設定改為雙欄配置，PDF 檔案關聯卡片橫跨上方、三個操作按鈕同一列；其餘四張卡片分置左右兩欄。設定標籤與控制項改為左右同行排列，下拉選單統一寬度，開關移除內建標題與開關文字並補上 `AutomationProperties.Name`；卡片內距縮為 12、區塊間距縮為 8、卡片內間距縮為 4、區塊標題字級縮為 14。
- `docs/DESIGN.md`：更新偏好設定對話框版面描述。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本更新為 `1.16.6`。

### 問題與解法
- 原版面以單欄垂直堆疊五張卡片，控制項各自上下排列且卡片內距 16、間距 8～12，造成高度過長而需捲動 → 改以頂部全寬卡片加上下方兩欄配置，並將標籤與控制項並排、縮小間距；僅在偏好設定內覆寫卡片樣式，不動共用 `AppCardBorderStyle`。

### 待辦
- 尚待實機檢視 100%／125%／150% 縮放與淺色／深色主題下的實際版面。

---

## 2026-12-18 - v1.16.5（修正選取中文文字反白左側多出一小塊）

### 目標
修正選取中文文字時，藍色反白左緣會比文字起點多出一小塊、右緣卻正常的問題。

### 變更
- `Helpers/PdfCharBoxNormalizer.cs`：新增字元框正規化純邏輯，將原本的異常字框夾取與 CJK／全形字元水平字元格對齊邏輯抽出，支援 0°／90°／180°／270° 與可測試的 `useCellBounds` 參數。
- `Services/PdfiumTextService.cs`：`SanitizeCharBox` 改為呼叫 `PdfCharBoxNormalizer.Normalize`，CJK／全形字元以基線原點為左界，右界保留正常字元框並限制在 em 寬度內，避免右側被擴張或保留左側負溢位。
- `tests/SimplePdfEditor.Tests/PdfTextSelectionTests.cs`：新增 CJK 左側大幅／小幅溢位、窄右界不擴張、90° 旋轉、非 CJK 行為不變與選取反白左緣對齊原點等回歸測試。
- `docs/ARCHITECTURE.md`、`docs/USER_GUIDE.md`：補上 `PdfCharBoxNormalizer` 說明與版本更新。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本更新為 `1.16.5`。

### 問題與解法
- 原本 `SanitizeCharBox` 將異常字框夾在 `originX - 0.10em` 至 `originX + 1.10em`，且未處理未超過門檻的負向左溢位；當 PDFium 回傳左側過大、右側正常的 CJK 字框時，反白左緣仍會多出約 `0.10em` 而右緣正常 → 改以基線原點對齊 CJK 字元框左界並限制右界後解決。

### 待辦
- 尚待使用者於實際中文 PDF 上實機確認選取反白效果。

---

## 2026-12-17 - v1.16.4（偏好設定新增記憶瀏覽狀態）

### 目標
於偏好設定新增「記憶瀏覽狀態」選項（預設不啟用）。啟用後自動記憶所有頁籤、閱讀進度與標註內容，關閉程式時不詢問儲存，啟動時自動還原。

### 變更
- `Models/UserSettings.cs`：新增 `RememberBrowsingState`（預設 `false`）。
- `Models/BrowsingSessionState.cs`、`Models/BrowsingSessionTab.cs`、`Services/IBrowsingSessionService.cs`、`Services/BrowsingSessionService.cs`：新增瀏覽狀態模型與 JSON 儲存服務（`%AppData%/Com.Mark.SimplePdfEditor/browsing-session.json`），保存頁籤清單、作用中頁籤、檢視模式、頁碼瀏覽縮放、各頁籤閱讀頁碼／縮放／未儲存狀態／頁面內閱讀位置（頁碼與標準化 X、Y 比例）與完整頁面及標註資料。
- `Helpers/ReadingPosition.cs`、`Helpers/ViewportZoomAnchorCalculator.cs`：新增閱讀位置擷取與還原偏移計算，使用頁面內標準化座標，支援單頁內捲動、水平捲動與不同視窗尺寸。
- `ViewModels/DocumentTabViewModel.cs`、`ViewModels/MainViewModel.cs`：每個頁籤保存 `ScrollAnchorPageIndex`／`ScrollAnchorNormalizedX`／`ScrollAnchorNormalizedY`；新增 `RestoreBrowsingSessionAsync` 與 `SaveBrowsingSessionAsync`，依設定還原或保存工作階段；未啟用時清除舊狀態檔。`App.xaml.cs` 註冊服務。
- `Views/MainWindow.Rendering.cs`、`Views/MainWindow.xaml.cs`：`PageScrollViewer_ViewChanged` 即時擷取作用中頁籤的實際捲動位置；還原頁籤時等待版面配置與視窗尺寸就緒後套用標準化閱讀位置（並以 `SizeChanged` 重試），關閉程式儲存工作階段前再次擷取最新位置。
- `Views/MainWindow.PageAndSettings.cs`、`Strings/zh-Hant/Resources.resw`：偏好設定新增「瀏覽狀態」卡片與「記憶瀏覽狀態」開關及說明文字。
- `tests/SimplePdfEditor.Tests/BrowsingSessionTests.cs`：新增預設值、工作階段序列化往返（含閱讀位置）、儲存／還原未儲存頁籤與標註、單頁內與縮放水平閱讀位置還原、停用時清除狀態檔測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本更新為 `1.16.4`。

### 問題與解法
- 為保留插入／刪除頁面、旋轉與所有標註編輯，不重新讀取 PDF 後套用旁檔，而是直接序列化目前頁籤的頁面模型與標註，還原時直接建立分頁，並保留各頁籤的未儲存狀態。

### 待辦
- 尚未處理密碼保護 PDF 在啟動自動還原時的重新解鎖流程（若原始 PDF 需要密碼，渲染可能失敗）。
- 尚未實測實際關閉再啟動的完整流程。

---

## 2026-12-16 - v1.16.3（修正選取中文字出現大片藍色色塊）

### 目標
修正「選取英文字正常，但選取中文字仍出現一大片藍色色塊」的問題。

### 變更
- `Services/PdfiumNative.cs`、`Services/PdfiumTextService.cs`：新增 `FPDFText_GetFontSize`、`FPDFText_GetCharOrigin`、`FPDFText_GetCharAngle`、`FPDFText_GetMatrix` 互通，並在 `ExtractPageInternal` 加入 `SanitizeCharBox`，針對部分 CJK CIDFont 因 `FontBBox` 過大導致 `FPDFText_GetCharBox` 回傳異常超高／超寬邊界的情況，依實際字級（em × 矩陣縮放）與基線原點裁切至合理字身範圍（支援 0°／90°／180°／270°）。
- `Helpers/PdfTextSelectionHelper.cs`：
  - 修正視覺行聚類（`LineCluster`）對全高中文字與緊密行距的雪球合併問題：改以列平均上下界（`AverageTop`／`AverageBottom`）取代會不斷擴張的 `MinTop`／`MaxBottom`，收緊中心線距離門檻（`0.65` → `0.35`），重疊判斷同步要求中心線距離上限，並挑選中心線最接近的視覺行。
  - 限制每一視覺區段的 `CleanTop`／`CleanBottom` 在中位中心線 ± `0.85 * medianHeight` 範圍內，避免個別偏移字元撐高整行反白。
- `tests/SimplePdfEditor.Tests/PdfTextSelectionTests.cs`：新增真實 PDFium 多行中文選取與「緊密行距高外框中文段落不合併成大色塊」兩項回歸測試。
- `README.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`：補上 v1.16 直接選取文字功能、快捷鍵與元件說明。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.16.3`。

### 問題與解法
- 英文小寫字高約僅字級的 0.5 倍且多為標準字型，而中文全形字高可達 1.0–1.3 倍以上，且部分 CJK CIDFont（如 Noto Sans CJK、微軟正黑體、細明體或未內嵌 CID 字型）的 `FontBBox` 遠大於實際字級；這會使 `FPDFText_GetCharBox` 膨脹，並觸發 `LineCluster` 的 `centerDelta <= 0.65*h` 與 `MaxBottom` 聯集重疊判斷，將整段多行中文雪球式合併為同一列，拖曳幾個中文字就畫出覆蓋多行的大片藍塊 → 同時在 PDFium 擷取層依字級與原點正規化異常字元框，並在視覺行聚類層改用平均上下界與嚴格行中心門檻後徹底解決。

### 待辦
- 尚待使用者於原本出現中文藍塊的 PDF 上實機確認選取效果。

---

## 2026-12-16 - v1.16.2（修正多欄版面選取文字跨欄大範圍不連續藍塊）

### 目標
修正 v1.16.1 後仍出現的「選取文字時出現較大範圍且不連續藍色區塊」問題，特別是雙欄／多欄與表格版面 PDF。

### 變更
- `Models/PdfVisualTextLayout.cs`：`VisualLine` 新增 `MedianWidth`。
- `Helpers/PdfTextSelectionHelper.cs`：
  - 同一視覺列依水平大間距再切成多個 `LineSegment`，並以欄優先的遞迴 XY-cut（垂直切割優先、需具備左右並排重疊）排定視覺閱讀順序，讓跨欄選取不再包含其他欄位文字。
  - 強化異常字元框過濾：收緊空白與字元長寬上限、以全域中位數排除超大佔位框，並依列中位字寬限制單一字元寬度，避免單一異常字元撐出大片藍色區塊。
  - 反白矩形改以區段為單位合併，跨欄或跨區段不再合併成大型色塊。
- `tests/SimplePdfEditor.Tests/PdfTextSelectionTests.cs`：新增多欄選取僅留在原欄、異常超寬字元不擴張反白的回歸測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.16.2`。

### 問題與解法
- v1.16.1 只以水平中心線聚類列，雙欄／表格中同一水平列會把左右欄文字串成同一行，跨行選取時索引範圍會夾帶右欄文字而出現跨欄、不連續的藍色區塊 → 先依列內水平大間距切段，再以欄優先順序排序並限制異常字元寬度後解決。

### 待辦
- 尚待使用者於實際多欄／表格 PDF 上實機確認選取反白範圍。

---

## 2026-12-16 - v1.16.1（修正選取文字出現大範圍且不連續藍色色塊）

### 目標
修正直接選取文字時出現較大範圍且不連續的藍色色塊、導致難以辨識實際選取文字的問題。

### 變更
- `Services/PdfiumNative.cs`、`Services/PdfiumTextService.cs`：新增 `FPDF_PageToDevice` 互通並用於轉換字元邊界（同時略過控制字元邊界），確保字元座標與 `FPDF_RenderPageBitmap` 渲染結果（含 CropBox 偏移與 PDF 內建旋轉）完全對齊。
- `Models/PdfVisualTextLayout.cs`、`Helpers/PdfTextSelectionHelper.cs`：將選取模型改為視覺閱讀順序的「視覺行聚類」版面（先投影到視覺座標並依行聚類、行內由左至右排序），過濾異常超大空白／佔位框，並以每行中位數高度限制反白高度上限，避免個別異常字元或亂序 PDF 文字串流造成跨區跳動與超大色塊。
- `Views/MainWindow.TextSelection.cs`：改用快取的 `PdfVisualTextLayout` 進行即時命中與反白更新，並將選取反白透明度由 `92` 調整為更清透的 `64`（約 25% 不透明度），讓底層文字保持清晰易讀。
- `tests/SimplePdfEditor.Tests/PdfTextSelectionTests.cs`：新增亂序 PDF 文字串流、異常超大空白框與過高字元限制等回歸測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.16.1`。

### 問題與解法
- 原實作直接以 PDF 原始文字串流索引 `[anchor..focus]` 選取，且直接以 `left / width` 換算 `FPDFText_GetCharBox` 座標、未過濾異常超大字元框 → 在文字串流亂序、具 CropBox 偏移或含異常空白字元框的 PDF 上，拖曳會跨區選中無關段落並產生不連續的大片深藍方塊。改用 `FPDF_PageToDevice` 精準對齊渲染像素，並建立視覺行排序與行高正規化後徹底解決。

### 待辦
- 尚待使用者於原本出現色塊的 PDF 上實機確認選取反白與文字可讀性。

---

## 2026-12-16 - v1.16.0（新增直接選取文字與複製功能）

### 目標
新增專屬的「選取文字」工具模式，讓使用者可直接以滑鼠左鍵在 PDF 頁面上逐字拖曳選取或雙擊選字，保留反白選取範圍並透過 `Ctrl+C`、右鍵選單或「編輯」選單複製文字。

### 變更
- `Services/IPdfTextService.cs`、`Services/PdfiumTextService.cs`、`Services/PdfTextService.cs`：新增 `GetTextPageAsync`，回傳快取的頁面字元與邊界資訊（PDFium 優先，自動降級 PdfPig）。
- `Helpers/PdfTextSelectionHelper.cs`：新增文字選取純邏輯輔助工具，實作考量旋轉角度（0°／90°／180°／270°）的游標命中字元定位、雙擊英文／CJK 詞彙擴展、全頁範圍計算、跨行文字擷取與同行反白矩形合併。
- `Models/EditorToolMode.cs`、`ViewModels/MainViewModel.cs`、`Helpers/NativeCursorHelper.cs`：新增 `EditorToolMode.SelectText`、`IsSelectTextMode` 與 I-Beam 游標（`InputSystemCursorShape.IBeam`）。
- `Views/MainWindow.TextSelection.cs`、`Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.Annotations.cs`、`Views/MainWindow.Rendering.cs`、`Views/MainWindow.Search.cs`、`Strings/zh-Hant/Resources.resw`：新增工具列「選取文字」切換按鈕（快捷鍵 `S`）、「工具 → 選取文字」與「編輯 → 複製選取文字」選單項目、即時文字反白選取層、雙擊選字、`Ctrl+C` 複製、`Ctrl+A` 全選本頁文字、`Esc` 取消選取與頁面右鍵選單（複製／全選／取消選取）。
- `tests/SimplePdfEditor.Tests/PdfTextSelectionTests.cs`、`tests/SimplePdfEditor.Tests/PageBrowserZoomTests.cs`：補齊文字選取命中、旋轉頁座標、跨行擷取、雙擊選字與選取矩形合併等單元測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.16.0` 並同步異動紀錄。

### 問題與解法
- 選取文字模式下若頁面上方覆蓋有螢光筆等既有標註，標註元素的 `PointerPressed`／`DoubleTapped`／`RightTapped` 會攔截事件導致無法選取底層文字 → 於標註互動事件偵測 `_viewModel.IsSelectTextMode` 時直接略過且不設 `e.Handled`，讓指標事件穿透至 `OverlayCanvas`。

### 待辦
- 尚待使用者於 Windows 11 實機以實際 PDF（含中英文混排、多欄與旋轉頁）確認逐字拖曳選取、雙擊選字與複製體驗。

---

## 2026-12-16 - v1.15.1（頁面上按住左鍵拖曳平移改為系統內建搬移游標）

### 目標
將瀏覽模式在頁面上按住滑鼠左鍵拖曳平移時的滑鼠游標，由自訂握拳游標（`PanGrabbing.cur`）改為 Windows 系統內建的搬移游標（`InputSystemCursorShape.SizeAll`）。

### 變更
- `Helpers/NativeCursorHelper.cs`：移除 `PanGrabbing.cur` 載入、Win32 `LoadCursorFromFile`／`DestroyCursor` 與 `IInputCursorStaticsInterop.CreateFromHCursor` 互通程式碼，改為直接建立並快取 WinUI 3 系統內建搬移游標 `InputSystemCursor.Create(InputSystemCursorShape.SizeAll)`。
- `Assets/Cursors/PanGrabbing.cur`、`SimplePdfEditor.csproj`：移除不再使用的自訂游標檔與輸出複製項目。
- `Directory.Build.props`：版本遞增為 `1.15.1`（`FileVersion` 同步為 `1.15.1.0`）。
- `CHANGELOG.md`、`RELEASE_NOTES.md`、`README.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`：更新拖曳平移游標說明。

### 問題與解法
- 無；沿用 `CursorGrid.Cursor`（`UIElement.ProtectedCursor`）與 `EndPanning` 生命週期管理，直接使用 WinUI 3 原生 `InputSystemCursorShape.SizeAll` 更簡潔且無需自訂 `.cur` 與 COM 互通。

### 待辦
- 尚待使用者於 Windows 11 實機確認左鍵按住拖曳平移時系統搬移游標的顯示效果。

---

## 2026-12-16 - v1.15.0（更新專案文件並提交 GitHub Release）

### 目標
補齊 v1.15.0 OCR 功能相關的使用者與技術文件，驗證建置與測試後提交至 GitHub 並建立 GitHub Release。

### 變更
- `README.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`、`docs/PRIVACY.md`：更新版本至 v1.15.0，補充離線 OCR 功能、工具列與選單操作、快捷鍵 `X`、OCR 結果視窗與匯出、設定頁 OCR 語言、服務抽象與影像處理流程、隱私說明與已知限制。
- `CHANGELOG.md`、`RELEASE_NOTES.md`：新增 v1.15.0 離線 OCR 功能說明。
- 驗證：`dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64`（0 警告 0 錯誤）與 `dotnet test`（77 項通過）。

### 問題與解法
- 先前工作目錄僅有程式碼、資源與開發紀錄異動，`CHANGELOG.md`／`RELEASE_NOTES.md` 仍停在 1.14.2，README 與 docs 未反映 OCR 功能 → 逐一補齊版本與功能文件內容。

### 待辦
- 尚待使用者於 Windows 11 實機測試 OCR 並回報結果。

---

## 2026-12-16 - v1.15.0（新增 PDF 圖片離線 OCR 文字辨識功能）

### 目標
為「簡單PDF編輯器」新增離線 OCR 文字辨識功能，支援框選區域 OCR、整頁 OCR 與整份文件批次 OCR，並提供結果檢視／編輯、語言切換重新辨識、一鍵複製與匯出 `.txt`。

### 變更
- `Models/OcrLanguageOption.cs`、`Models/OcrTextLine.cs`、`Models/OcrRecognitionResult.cs`、`Models/OcrProgressInfo.cs`：新增 OCR 語言、行級結果與批次進度模型。
- `Models/EditorToolMode.cs`、`Models/UserSettings.cs`、`Helpers/InteractionStateMachine.cs`：新增 `EditorToolMode.Ocr`、`UserSettings.OcrLanguageTag` 與 `InteractionMode.RunningOcr`。
- `Helpers/OcrTextFormattingHelper.cs`、`Helpers/OcrImageHelper.cs`：實作 CJK 字元間多餘空白正規化、多頁文字彙整、依框選比例與 `MaxImageDimension` 計算最佳渲染寬度，以及區域裁切與旋轉轉正。
- `Services/IOcrEngine.cs`、`Services/WindowsOcrEngine.cs`、`Services/IPdfOcrService.cs`、`Services/PdfOcrService.cs`：建立可擴充的 OCR 引擎與服務抽象，第一階段以 Windows 11 內建 `Windows.Media.Ocr.OcrEngine` 實作零外部依賴離線辨識（原生支援 x64／ARM64）。
- `Services/IDialogService.cs`、`Services/WinUiDialogService.cs`：新增 `PickSaveTextFileAsync` 支援匯出 UTF-8 `.txt` 文字檔。
- `App.xaml.cs`、`ViewModels/MainViewModel.cs`、`Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.Annotations.cs`、`Views/MainWindow.PageAndSettings.cs`、`Views/MainWindow.Search.cs`、`Views/MainWindow.Ocr.cs`、`Strings/zh-Hant/Resources.resw`：新增工具列「區域 OCR」按鈕、單鍵快捷鍵 `X`、「工具」選單（區域／目前頁面／整份文件 OCR）、設定頁 OCR 語言選項、進度取消對話框與 OCR 結果視窗。
- `tests/SimplePdfEditor.Tests/PdfOcrTests.cs`：新增文字正規化、影像裁切旋轉、`PdfOcrService` 流程與 `InteractionStateMachine` 單元測試。
- `Directory.Build.props`：版本遞增為 `1.15.0`。

### 問題與解法
- Windows 內建 OCR 會在每個 CJK 字元之間自動插入空白（如 `"簡 單 編 輯 器"`）→ 於 `OcrTextFormattingHelper.NormalizeLineText` 移除 CJK／全形字元相鄰間的多餘空白，並保留英文單字與數字間空格。
- 直向 PDF 頁面若僅依寬度上限渲染可能使高度超過 `OcrEngine.MaxImageDimension` → 於 `OcrImageHelper.CalculateRenderWidth` 同時考量高寬比，確保寬高皆不超限。
- WinUI 3 `TextBox` 若在物件初始設定式中先指派 `Text` 再設 `AcceptsReturn = true`，會於第一個換行字元截斷文字導致初次開啟結果視窗僅顯示第一行 → 將 `AcceptsReturn = true` 與 `TextWrapping = TextWrapping.Wrap` 移至 `Text = initialText` 之前。

### 待辦
- 尚待使用者於 Windows 11 實機以實際掃描 PDF 測試中英文框選 OCR、旋轉頁 OCR 與整份文件匯出效果。

---

## 2026-12-16 - v1.14.2（修正瀏覽模式拖曳平移未顯示握拳游標）

### 目標
修正瀏覽模式按住左鍵拖曳平移頁面時，未能顯示自訂 grabbing 握拳游標（`Assets/Cursors/PanGrabbing.cur`）的問題。

### 變更
- `Helpers/NativeCursorHelper.cs`：移除原本的 Win32 `SetWindowSubclass`／`WM_SETCURSOR`／`SetCursor` 攔截實作，改以 `LoadCursorFromFile` 載入 `Assets/Cursors/PanGrabbing.cur` 後，透過 Windows App SDK 官方 COM 互通介面 `IInputCursorStaticsInterop.CreateFromHCursor`（經由 CsWinRT `ActivationFactory.Get`）轉換為 WinUI 3 原生 `InputCursor`（`InputCustomCursor`）並快取；若載入失敗則降級為 `InputSystemCursorShape.SizeAll`。
- `Views/CursorGrid.cs`、`Views/MainWindow.xaml`：新增公開 `UIElement.ProtectedCursor` 的 `CursorGrid`，將 `PageViewportHost` 改為 `CursorGrid`。
- `Views/MainWindow.Rendering.cs`、`Views/MainWindow.xaml.cs`：平移開始時設定 `PageViewportHost.Cursor = NativeCursorHelper.GetPanningCursor()`，於釋放左鍵、指標擷取遺失、視窗失焦、切換分頁或切換工具時統一透過 `EndPanning` 清除游標並退出平移狀態。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`、`docs/ARCHITECTURE.md`：版本遞增為 `1.14.2` 並同步說明。

### 問題與解法
- WinUI 3（Windows App SDK 1.8）的 `ContentIsland`／`InputPointerSource` 游標由 `UIElement.ProtectedCursor`（`InputCursor`）管線控制，直接以 Win32 `SetWindowSubclass` 攔截 `WM_SETCURSOR` 並呼叫 `SetCursor` 會被 WinUI 輸入管線覆蓋，導致拖曳時仍顯示預設箭頭 → 改用 `IInputCursorStaticsInterop.CreateFromHCursor` 將自訂 `.cur` 轉為 `InputCustomCursor`，並設定至 `PageViewportHost.ProtectedCursor`（搭配指標擷取），於執行期實測已確認成功建立 `Microsoft.UI.Input.InputCustomCursor`。

### 待辦
- 尚待使用者於 Windows 11 實機操作確認瀏覽模式左鍵按住拖曳平移的握拳游標顯示效果。

---

## 2026-12-16 - v1.14.1（更新專案文件並發布 GitHub Release）

### 目標
同步更新專案文件至 v1.14.1 的實際功能與架構，並將本版本提交至 GitHub 與建立 GitHub Release。

### 變更
- `README.md`：更新功能特色、密碼保護 PDF、原生列印、浮水印與馬賽克再編輯、可編輯標註內嵌保存、PDFium 渲染與降級說明、技術棧版本與已知限制。
- `docs/USER_GUIDE.md`：更新至 v1.14.1，補充密碼輸入、頁面瀏覽縮放、浮水印屬性與再編輯、馬賽克強度、標註複製貼上／方向鍵微調、`Shift` 框選複製、原生列印、提示訊息自動隱藏、內嵌標註保存與疑難排解。
- `docs/ARCHITECTURE.md`：更新至 v1.14.1 架構，補上 PDFium 渲染／文字服務與降級、`AnnotationStore` 內嵌標註、`IPageExportService`、`IPdfPasswordStore`、`IDialogService`、列印與新輔助元件，更新 DI 註冊、目錄結構、版本與測試清單。
- `docs/DESIGN.md`：更新至 v1.14.1 互動與設計，補上密碼流程、浮水印對話框與群組同步、馬賽克強度、複製貼上與框選複製、頁面瀏覽縮放、PDFium 渲染管線、內嵌標註與設計取捨。
- `docs/PRIVACY.md`：補充密碼僅暫存記憶體與內嵌標註／暫存檔說明。

### 問題與解法
- 既有 README 與 docs 仍停留在 v1.8.0～v1.10.1 的 `Windows.Data.Pdf`／PdfPig／固定 8 pt 馬賽克／外部 `print` 動詞等舊描述 → 逐檔核對目前實作（PDFium、原生列印、密碼、浮水印屬性、馬賽克強度、內嵌標註）後全面同步。

### 待辦
- 發佈 v1.14.1 的 x64 與 ARM64 非自包含 zip 並建立 GitHub Release。

---

## 2026-12-16 - v1.14.1（精簡選取浮水印工具列、提示訊息自動隱藏）

### 目標
1. 選取浮水印時，工具列僅顯示「編輯浮水印」按鈕，不顯示顏色、字體大小與粗體控制項。
2. 讓覆蓋式提示訊息條（`StatusInfoBar`）於顯示一段時間後自動隱藏，避免需手動關閉。

### 變更
- `Helpers/AnnotationStyleResolver.cs`：將 `AnnotationKind.Watermark` 的工具列樣式特性調整為 `AnnotationStyleFeatures.None`，使選取浮水印時工具列僅呈現「編輯浮水印」按鈕。
- `ViewModels/MainViewModel.cs`：新增 `InfoBarSequence` 屬性並於 `ShowInfo`／`ShowError` 遞增，確保重複觸發相同提示訊息時也能重設自動隱藏計時器。
- `Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.PageAndSettings.cs`：新增 `DispatcherQueueTimer` 自動隱藏計時器（一般提示 3.5 秒、錯誤提示 6 秒），支援滑鼠懸停於訊息條時暫停倒數、移開後恢復倒數，以及手動關閉或關閉視窗時停止計時。
- `tests/SimplePdfEditor.Tests/EditorEnhancementTests.cs`：更新 `AnnotationKind.Watermark` 工具列樣式解析單元測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.14.1`。

### 問題與解法
- 若連續觸發相同內容的提示訊息（例如重複儲存或複製），`ObservableProperty` 因值未變更不會再次通知 View 重設倒數 → 於 `MainViewModel` 加上 `InfoBarSequence` 單調計數器，每次呼叫 `ShowInfo`／`ShowError` 皆會重新啟動自動隱藏計時。

### 待辦
- 尚待於 Windows 11 實機目視確認浮水印工具列精簡效果與提示訊息自動隱藏／懸停暫停體驗。

---

## 2026-12-16 - v1.14.0（浮水印支援再編輯與進階屬性、馬賽克方格強度調整）

### 目標
1. 讓已加入的浮水印支援選取、移動／縮放、雙擊與右鍵再編輯，並支援同組跨頁浮水印同步更新與刪除。
2. 擴充浮水印屬性設定（字體大小、粗體、顏色、不透明度、旋轉角度、位置預設與全頁平鋪模式），並使畫布渲染與 PDF 匯出一致。
3. 提供馬賽克方格強度調整，支援新建與選取既有馬賽克時即時套用與保留強度。

### 變更
- `Models/PageAnnotation.cs`、`Models/WatermarkOptions.cs`、`Models/WatermarkPosition.cs`：擴充 `RotationDegrees`、`IsTiled`、`GroupId`、`MosaicBlockSize` 屬性（向下相容既有序列化資料），並新增浮水印設定模型與位置列舉。
- `Helpers/WatermarkLayoutHelper.cs`、`Helpers/MosaicHelper.cs`、`Helpers/AnnotationStyleFeatures.cs`、`Helpers/AnnotationStyleResolver.cs`：新增浮水印參數限制、位置預設與全頁平鋪格線計算工具；新增馬賽克方格強度預設值與範圍限制；於工具列樣式解析器加入 `Watermark` 與 `MosaicIntensity`。
- `Services/IPageMosaicService.cs`、`Services/PageMosaicService.cs`、`Services/PdfSharpEditService.cs`：`CreateMosaicPatchAsync` 支援傳入 `blockSizePoints` 決定方格像素大小；`PdfSharpEditService` 修正浮水印匯出以套用實際不透明度、旋轉角度、自訂邊界中心與全頁平鋪裁切繪製。
- `ViewModels/MainViewModel.cs`、`ViewModels/DocumentTabViewModel.cs`：新增 `SelectedMosaicBlockSize`，並實作 `AddWatermark(WatermarkOptions)`、`UpdateWatermark(...)`（含同組跨頁同步與單一 Undo 紀錄）、`CountWatermarksInGroup(...)` 與 `RemoveWatermarkGroup(...)`。
- `Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.Annotations.cs`、`Views/MainWindow.PageAndSettings.cs`、`Views/MainWindow.Search.cs`、`Views/MainWindow.FileOperations.cs`、`Strings/zh-Hant/Resources.resw`：
  - 將 `AnnotationKind.Watermark` 納入可編輯標註，畫布依實際角度／透明度／單一或平鋪模式繪製，支援單擊選取、拖曳移動縮放（單一模式）、雙擊／右鍵／工具列按鈕再編輯、屬性列即時修改顏色字級粗體與刪除同組浮水印。
  - 升級浮水印對話框提供文字、20 色調色盤、字體大小滑桿、粗體、不透明度滑桿、旋轉角度滑桿、全頁平鋪切換、位置預設與套用範圍。
  - 工具列新增「強度」下拉選單（極細 4 至 極粗 22），選取馬賽克工具或既有馬賽克時顯示，變更既有馬賽克強度或以方向鍵微調位置時即時以該強度重新產生馬賽克影像。
- `tests/SimplePdfEditor.Tests/WatermarkAndMosaicTests.cs`、`tests/SimplePdfEditor.Tests/EditorEnhancementTests.cs`：新增浮水印排版計算、單頁／同組再編輯與 Undo/Redo、PDF 匯出與內嵌標註往返、馬賽克強度限制與複製等單元測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.14.0`。

### 問題與解法
- 原實作中 `PdfSharpEditService` 與畫布渲染皆將浮水印角度與不透明度寫死（`-35°`、固定透明度）且忽略 `NormalizedX/Y`，導致無法拖曳定位或自訂屬性 → 抽出共用 `WatermarkLayoutHelper`，於畫布與 PDFsharp 匯出統一依邊界中心、角度、不透明度與平鋪格線繪製。
- 全頁平鋪浮水印若使用透明背景填滿整頁會攔截空白處點擊事件 → 改以 `Background = null` 的 `Canvas` 承載各個文字節點，點擊文字即可選取／再編輯，點擊空白處則不影響其他標註互動。

### 待辦
- 尚待於 Windows 11 實機目視確認浮水印對話框捲動高度、平鋪浮水印點擊手感，以及各強度馬賽克於高 DPI 螢幕下的遮蔽效果。

---

## 2026-12-16 - v1.13.2（調整底部狀態列「切換至頁面瀏覽」圖示）

### 目標
修正底部狀態列檢視模式切換按鈕（切換至頁面瀏覽／切換至標準檢視）圖示因使用實心填滿 `PathIcon` 而呈現「黑黑一片」的問題。

### 變更
- `Views/MainWindow.xaml`：將 `ViewModeToggleButton` 內的 `StandardViewModeIcon` 與 `PageBrowserViewModeIcon` 由實心多邊形 `PathIcon` 改為與全站一致的 Segoe Fluent Icons 空心線條 `FontIcon`（`&#xE8A5;` 文件線條圖示與 `&#xE80A;` 2×2 頁面格線圖示，`FontSize="14"`）。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.13.2`。

### 問題與解法
- `PathIcon` 會將封閉路徑以 `Foreground` 實心填滿，導致原單頁折角路徑（`M 3,1.5 L 10,1.5 L 13,4.5 L 13,14.5 L 3,14.5 Z`）在按鈕內直接渲染成整塊深色實心區塊 → 改用 Windows 11 原生 `SymbolThemeFontFamily` 空心線條字型圖示，與工具列其他圖示風格統一且辨識度清晰。

### 待辦
- 尚待於 Windows 11 實機目視確認淺色／深色模式下狀態列圖示對比度與置中效果。

---

## 2026-12-16 - v1.13.1（修正 Ctrl+滑鼠滾輪縮放時頁面偶發一片空白）

### 目標
修正使用 `Ctrl + 滑鼠滾輪` 縮放頁面時，偶發頁面變一片空白且須等到再次滾輪移動頁面才顯示資料的問題。

### 變更
- `Views/MainWindow.Rendering.cs`、`Views/MainWindow.xaml.cs`：
  - 追蹤待套用的縮放捲動目標偏移（`_pendingScrollTargetOffset`／`_isPendingScrollTargetQueued`），讓縮放後的 `RenderVisiblePagesAsync` 直接以目標視口優先實體化與渲染頁面，並在 `ChangeView` 後主動呼叫 `ScheduleVisiblePagesRender()` 避免未觸發 `ViewChanged` 而漏渲染；連續快速 `Ctrl + 滾輪` 亦以待套用偏移精準捕捉下一次縮放錨點。
  - `RenderVisiblePagesAsync` 結尾執行 `TrimMaterializedPages` 時改重讀當下最新 `PageScrollViewer.VerticalOffset` 並同時保留待套用目標視口範圍，避免舊座標將目前顯示頁面誤反實體化為空白。
  - `PageViewHost` 新增 `RenderGeneration` 世代號，`RenderPageHostAsync` 寫入影像與 `finally` 重設 `IsRendering` 狀態皆比對世代號與實體化狀態，防止快速縮放取消舊渲染時覆寫新渲染狀態或對已回收容器拋出例外。
- `Helpers/ViewportZoomAnchorCalculator.cs`：新增純計算方法 `ShouldKeepMaterialized`，同時保護目前視口與待套用目標視口範圍。
- `Helpers/BitmapHelper.cs`：`FromBgraPixels` 寫入像素緩衝區後呼叫 `WriteableBitmap.Invalidate()` 確保紋理立即更新。
- `tests/SimplePdfEditor.Tests/ArchitectureOptimizationTests.cs`：新增 `ShouldKeepMaterialized_ProtectsBothCurrentAndPendingZoomViewport` 單元測試。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.13.1`。

### 問題與解法
- `UpdatePageHostSizesForZoomAsync` 將 `PageScrollViewer.ChangeView` 排入 `DispatcherQueue.TryEnqueue`，卻立即以舊 `VerticalOffset` 執行 `RenderVisiblePagesAsync`，結束時又以 await 前的舊座標執行 `TrimMaterializedPages`，把已跳轉到新偏移的可視頁面直接 `DematerializeHost`（清空為空白），直到下次滾動觸發 `ViewChanged` 才重新顯示 → 改以目標視口偏移優先渲染、`TrimMaterializedPages` 採用最新視口與目標視口聯集保護、`ChangeView` 後主動排程補渲染，並以 per-host `RenderGeneration` 消除快速縮放的狀態競態。

### 待辦
- 尚待於 Windows 11 實機以多頁 PDF 驗證快速連續 `Ctrl + 滑鼠滾輪` 縮放穩定度。

---

## 2026-12-16 - v1.13.0（頁面瀏覽模式支援 Ctrl+滑鼠滾輪與放大縮小按鈕縮放）

### 目標
讓頁面瀏覽模式（`DocumentViewMode.PageBrowser`）可透過 `Ctrl + 滑鼠滾輪`、底部放大／縮小按鈕、檢視選單及快速鍵即時縮放縮圖頁面大小，不強制跳回標準檢視，並於放大時自動提升縮圖渲染解析度。

### 變更
- `Helpers/PageBrowserZoomHelper.cs`：新增頁面瀏覽縮放純計算工具（範圍 50%–250%、步進 15%、固定卡片邊框與頁碼空間並按比例縮放紙張區域、DPI 分桶縮圖目標寬度計算）。
- `ViewModels/MainViewModel.cs`、`ViewModels/PageThumbnailViewModel.cs`：新增獨立的 `PageBrowserZoomFactor`／`PageBrowserZoomPercentText`，`ZoomIn()`／`ZoomOut()`／`ResetZoom()` 於頁面瀏覽模式改調整頁面瀏覽倍率而不再切回標準檢視；縮圖項目新增 `RenderedThumbnailWidth` 以追蹤已渲染解析度。
- `Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.Rendering.cs`、`Views/MainWindow.PageAndSettings.cs`、`Strings/zh-Hant/Resources.resw`：將 `PageBrowserGridView` 項目範本改為自適應容器尺寸並停用內建 `ScrollViewer.ZoomMode`，掛載 `ItemsWrapGrid` 與 `PageBrowserPanel` 的 `PointerWheelChanged`（含時間戳防重入）攔截 `Ctrl + 滾輪`；底部狀態列顯示對應模式百分比並於頁面瀏覽模式點擊百分比重設為 100%；新增 120ms 防抖的高解析度縮圖補渲染流程並更新提示文案。
- `tests/SimplePdfEditor.Tests/PageBrowserZoomTests.cs`：新增 5 項單元測試驗證縮放尺寸計算、邊界限制、DPI 解析度分桶與 `MainViewModel` 雙模式獨立縮放行為。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.13.0`。

### 問題與解法
- `GridView` 內部 `ScrollViewer` 會消耗滾輪事件，單純在父層訂閱可能導致捲動或漏接 → 於內部 `ItemsWrapGrid` 優先處理 `Ctrl + 滾輪` 設 `e.Handled = true` 阻止捲動，並於 `PageBrowserPanel` 以 `handledEventsToo: true` 搭配 `PointerPoint.Timestamp` 去重承接空白區域滾輪事件。

### 待辦
- 尚待於 Windows 11 實機驗證大量頁數下快速 `Ctrl + 滾輪` 縮放的手感與縮圖補渲染流暢度。

---

## 2026-12-16 - v1.12.0（底層技術與架構全面升級：PDFium 引擎、零拷貝管線、按頁懶載入、結構共用 Undo 與內嵌標註）

### 目標
全面落實 7 項高 ROI 底層技術與架構優化：整合原生 PDFium（x64／ARM64）統一渲染與文字層（並支援無縫降級）、消除渲染管線雙重拷貝與捲動重入阻塞、`PdfTextService` 按頁懶載入與值型別瘦身、Undo/Redo 頁級 Structural Sharing、可編輯標註直接內嵌於 PDF 檔案、修正字型鎖與文字折行 $O(n^2)$ 瓶頸，以及抽離 `MainWindow` 互動狀態機、縮放錨點計算與對話框服務。

### 變更
- `Directory.Packages.props`、`src/SimplePdfEditor/SimplePdfEditor.csproj`：新增 `bblanchon.PDFium.Win32` (`161.0.8206`，Apache-2.0，內含 `win-x64` 與 `win-arm64` 原生 `pdfium.dll`），供原生 PDFium 渲染與文字擷取使用。
- `Services/PdfiumNative.cs`、`Services/PdfiumLibrary.cs`、`Services/PdfiumPdfRenderService.cs`、`Services/PdfiumTextService.cs`、`Models/RenderedPageBitmap.cs`、`Services/IPdfRenderService.cs`、`App.xaml.cs`：新增原生 PDFium 渲染與文字層服務，支援直接 BGRA 像素輸出至 `WriteableBitmap`（免 PNG 編解碼），並於缺少原生 DLL 或異常時自動無縫降級至 `WinRtPdfRenderService`／`PdfTextService`。
- `Helpers/BitmapHelper.cs`、`Views/MainWindow.Rendering.cs`、`Services/WinRtPdfRenderService.cs`、`ViewModels/MainViewModel.cs`：`BitmapHelper` 改以 `MemoryStream.AsRandomAccessStream()` 零拷貝包裝並新增 `FromBgraPixels`；`MainWindow.Rendering.cs` 加入 `DispatcherQueueTimer` 捲動事件合併（24ms）與 `SemaphoreSlim(3)` 受控並行渲染，修正 `DematerializeHost` 指標事件未退訂洩漏；`WinRtPdfRenderService` 加入文件快取 LRU 上限（8 份）與 `IDisposable`；關閉分頁時主動清理未被引用的檔案渲染／文字快取。
- `Models/PdfTextCharacter.cs`、`Models/PdfTextPage.cs`、`Helpers/PdfTextSearchHelper.cs`、`Services/PdfTextService.cs`：`PdfTextCharacter` 改為 `readonly record struct`（`char` + `float` 四座標），`PdfTextService` 改為按頁懶載入與 O(1) LRU（上限 256 頁）並抽出共用 `PdfTextSearchHelper`。
- `Models/DocumentSnapshot.cs`、`ViewModels/DocumentTabViewModel.cs`：Undo/Redo 改採頁級 Structural Sharing（Copy-on-Write），單頁編輯僅複製異動頁面，Undo/Redo 差異偵測直接以參考相等短路跳過未異動頁。
- `Services/AnnotationStore.cs`、`Services/PdfSharpEditService.cs`、`Services/WindowsFontResolver.cs`：可編輯模式存檔改以 GZip 壓縮 JSON 直接內嵌於 PDF Catalog（`/SimplePdfEditorAnnotations`），開啟時優先還原內嵌資料並向下相容舊版 `.annotations.json` 旁檔；`WrapTextLines` 改用二分搜尋將複雜度降至 $O(n \log k)$；`WindowsFontResolver` 加入執行緒安全鎖並優先載入無襯線中文字型（`msjh.ttf`／`NotoSansTC-VF.ttf`）。
- `Helpers/InteractionStateMachine.cs`、`Helpers/ViewportZoomAnchorCalculator.cs`、`Services/IDialogService.cs`、`Services/WinUiDialogService.cs`、`Views/MainWindow.xaml.cs`、`Views/MainWindow.FileOperations.cs`：抽離互動互斥狀態機、焦點頁與縮放錨點純計算類別、以及檔案／密碼對話框服務，降低 `MainWindow` 耦合度並提升可測試性；`App.xaml.cs` 補齊 `UnhandledException` 紀錄與關閉時資源釋放。
- `tests/SimplePdfEditor.Tests/ArchitectureOptimizationTests.cs`：新增 5 項單元測試涵蓋 PDFium 實機 BGRA 渲染與文字搜尋、PDF 單檔內嵌可編輯標註往返、頁級 Structural Sharing Undo/Redo、互動狀態機與縮放錨點計算。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.12.0`。

### 問題與解法
- `AnnotationStore` 初次使用 `PdfDocumentOpenMode.ReadOnly` 觸發 PDFsharp 6.2.4 `CS0618` 過時警告（專案啟用 `TreatWarningsAsErrors`）→ 改用 `PdfDocumentOpenMode.Import` 通過編譯。
- Windows 下 PDFium `FPDF_LoadDocument` 對 Unicode 中文路徑相容性不佳且會鎖定磁碟檔案 → 改用 `FPDF_LoadMemDocument` 搭配 pinned buffer 與 LRU 文件上限（4 份），完整支援任意 Unicode 路徑且不鎖檔。

### 待辦
- 尚待於 Windows 11 x64 與 ARM64 實機驗證 PDFium 直接 BGRA 渲染手感與超大頁數檔案長時間操作記憶體表現。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64`（0 警告、0 錯誤）
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=ARM64`（0 警告、0 錯誤）
- `dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64`（55 項全數通過）
- `dotnet format SimplePdfEditor.sln --verify-no-changes`（通過）

---

## 2026-12-16 - v1.11.0（全面效能、正確性、互動與架構優化）

### 目標
一次實作全專案 9 項高 ROI 優化：修正旋轉頁與多行文字 PDF 匯出保真度、改用原生 WinUI 3 列印並清理暫存檔、修正關閉視窗寫檔競態、優化 Undo 圖片記憶體與 DPI／縮圖快取、新增密碼保護 PDF 開啟支援、新增瀏覽模式文字框選複製與標註複製貼上／方向鍵微調、補充可編輯儲存分享提示，並拆分 `MainWindow.xaml.cs`。

### 變更
- `Services/PdfSharpEditService.cs`：`DrawAnnotations` 統一於視覺座標空間套用旋轉轉換，修正旋轉頁面所有標註偏移；文字標註改以 `WrapTextLines` 支援 `\n` 換行與自動折行。
- `Models/PageAnnotation.cs`：`Clone()` 共用不可變 `ImageBytes` 參考，消除 Undo/Redo 堆疊對大型圖片與馬賽克的重複深拷貝。
- `Helpers/WinUiPrintHelper.cs`、`Services/IPageExportService.cs`、`Services/PageExportService.cs`、`App.xaml.cs`、`ViewModels/MainViewModel.cs`：新增 WinUI 3 `PrintManager`／`PrintDocument` 原生列印與啟動時清理過期暫存目錄，避免設為預設 PDF 程式後列印失敗。
- `Helpers/RenderScaleHelper.cs`、`Services/WinRtPdfRenderService.cs`：依 `XamlRoot.RasterizationScale` 計算並以 64px 分桶量化渲染寬度；縮圖（<=300px）不寫入主畫布 LRU 快取；側邊欄收合且非頁面瀏覽時暫停縮圖渲染，並改由目前頁面向外優先渲染。
- `Services/IPdfPasswordStore.cs`、`Services/PdfPasswordStore.cs`、`Models/PdfPasswordRequiredException.cs`、`Services/PdfSharpEditService.cs`、`Services/WinRtPdfRenderService.cs`、`Services/PdfTextService.cs`、`ViewModels/MainViewModel.cs`：支援密碼保護 PDF（僅於記憶體暫存密碼，關閉分頁時清除，開啟時彈出密碼輸入對話框）。
- `Services/IPdfTextService.cs`、`Services/PdfTextService.cs`、`Views/MainWindow.xaml`、`Strings/zh-Hant/Resources.resw`：新增瀏覽模式 `Shift + 左鍵拖曳` 框選複製文字、`Ctrl+C`／`Ctrl+V` 標註複製貼上、方向鍵微調選取標註（`Shift` 4 倍步距），以及可編輯模式含標註儲存時的扁平化分享提示；修正 `AppWindow_Closing` 寫入設定前未設 `args.Cancel = true` 的競態。
- `Views/MainWindow.xaml.cs`：拆分為 6 個 `partial class` 檔案（`MainWindow.xaml.cs`、`MainWindow.Rendering.cs`、`MainWindow.Annotations.cs`、`MainWindow.Search.cs`、`MainWindow.FileOperations.cs`、`MainWindow.PageAndSettings.cs`）。
- `tests/SimplePdfEditor.Tests/OptimizationAndEnhancementTests.cs`：新增 6 項單元測試涵蓋圖片參考共用、DPI 分桶、縮圖排序、旋轉與多行文字匯出、密碼保護 PDF 解鎖、區域文字擷取。
- `Directory.Build.props`、`CHANGELOG.md`、`RELEASE_NOTES.md`：版本遞增為 `1.11.0`。

### 問題與解法
- `PdfSharpEditService` 原先只有馬賽克針對旋轉頁面轉換座標，其他標註在旋轉後匯出會跑位 → 改為在 `DrawAnnotations` 外層套用單一視覺空間轉換矩陣，所有標註類型一致在視覺座標繪製。
- 舊版系統 `print` 動詞在將本程式設為預設 PDF 檢視器時會失效且遺留暫存檔 → 改用 `PrintManagerInterop` + `PrintDocument` 原生列印，並於列印影像產生後即刻刪除暫存目錄且於啟動時掃描清理。

### 待辦
- 尚待 Windows 11 實機驗證原生列印預覽對話框、4K 200% DPI 清晰度與 `Shift + 拖曳` 框選文字操作手感。

### 驗證
- `dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64`（0 警告、0 錯誤）、`dotnet test`（50 項全數通過）、`dotnet format --verify-no-changes`（通過）。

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
