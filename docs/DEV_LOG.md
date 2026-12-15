# 開發紀錄

最新紀錄放最上面。每次開發工作都要更新，不要事後補寫。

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
