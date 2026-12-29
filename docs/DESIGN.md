# 系統設計文件（DESIGN）

本文件說明「簡單PDF編輯器（SimplePdfEditor）」的產品設計、互動流程、資料模型、關鍵演算法與設計取捨。版本對應：v1.18.0。

## 1. 設計目標與原則

1. **直覺、熟悉**：採用 Windows 11 Fluent 風格、系統選單（`MenuBar`）、工具列（`CommandBar`）、多頁籤（`TabView`）與縮圖側邊欄，降低學習成本。
2. **離線與隱私優先**：所有 PDF 與圖片皆在本機處理，不連線、不上傳、無遙測。
3. **非破壞性編輯**：開啟與瀏覽時不修改原始 PDF；所有頁面與標註操作先保留於記憶體模型並支援 Undo/Redo，儲存時才寫入新 PDF。
4. **原生渲染優先並保留降級**：優先使用原生 PDFium（x64／ARM64）渲染與擷取文字層，取得像素與座標精準度；無法載入原生 DLL 時自動降級為 Windows 內建 `Windows.Data.Pdf` 與 PdfPig。PDF 編輯採 MIT 授權的 PDFsharp。
5. **一致的標註操作**：文字、螢光筆、白色遮罩、矩形、橢圓、圖片、馬賽克與浮水印皆可一致地選取、移動、縮放與再編輯；樣式列只顯示當下相關選項。
6. **可維護與可替換**：核心能力以介面抽象，圖形化元件與平台 API 隔離於 `Helpers/` 與 `Services/`，便於測試與未來替換。

## 2. 主要使用流程

### 2.1 開啟 → 編輯 → 儲存

```mermaid
flowchart LR
    A[啟動] --> B{有檔案?}
    B -- 開啟/拖放/命令列 --> P{需要密碼?}
    P -- 是 --> PW[密碼輸入對話框<br/>IPdfPasswordStore 暫存]
    P -- 否 --> C[IPdfEditService.LoadPagesAsync]
    PW --> C
    C --> D[建立 DocumentTabViewModel]
    D --> E[渲染可視頁面]
    E --> F[背景渲染縮圖]
    F --> G[瀏覽/縮放/頁面管理/標註]
    G --> H{儲存?}
    H -- 儲存/另存新檔 --> I[IPdfEditService.SaveDocumentAsync]
    I --> J[暫存檔 + 原子替換]
    J --> K[清除快取、重新載入、清除歷史與 Dirty]
    H -- 關閉/結束 --> L{未儲存?}
    L -- 是 --> M[儲存/捨棄/取消]
    L -- 否 --> N[保存視窗設定並結束]
```

### 2.2 合併與匯出

- **合併**：選取至少兩個 PDF → 選擇輸出檔 → `MergeFilesAsync` 依序匯入所有頁面 → 清除輸出檔渲染快取 → 自動開啟合併結果。
- **匯出單頁**：以目前頁面的 `PdfPageModel` 呼叫 `ExportSinglePageAsync`，保留該頁旋轉與標註，輸出新 PDF。
- **匯出文字**：檔案 → 匯出文字... → 對話框選擇格式（TXT／Markdown／HTML）與範圍（全部頁面／目前頁面／自訂頁碼）→ 先以 `IDocumentTextExportService.PrepareAsync` 擷取所選頁面的 PDF 文字層並產生內容；若完全沒有文字，直接提示先使用 OCR 且不開啟儲存對話框；有內容才呼叫儲存對話框並寫入檔案。

### 2.3 檔案關聯

1. 使用者於設定對話框按下「註冊 .pdf 檔案關聯」。
2. 服務寫入 `HKCU` 的 ProgID、`DefaultIcon`、`shell\open\command`、`.pdf\OpenWithProgids`、`Applications`、`Capabilities` 與 `RegisteredApplications`，並呼叫 `SHChangeNotify`。
3. 使用者按下「開啟 Windows 預設應用程式設定」前往 `ms-settings:defaultapps` 完成預設程式選擇（Windows 11 保護 `UserChoice`，程式不直接修改）。

## 3. 介面設計

### 3.1 主視窗版面

```text
┌──────────────────────────────────────────────────────────────────────┐
│ MenuBar：檔案 編輯 檢視 頁面 工具 說明                                  │
├──────────────────────────────────────────────────────────────────────┤
│ 主工具列（第一層核心工具＋依工具顯示的標註屬性） ...（第二層溢位） │
├──────────────────────────────────────────────────────────────────────┤
│ TabView（多文件分頁、關閉鈕、＋新增）                                  │
├───────────────┬──────────────────────────────────────────────────────┤
│ 標準：縮圖側欄 │ ScrollViewer + 垂直連續多頁 StackPanel                │
│ （216 DIP，可  │   每個頁面：Border > Grid(PageImage + OverlayCanvas)   │
│  收合）        │                                                      │
│ 頁面瀏覽：全寬 │ GridView 頁面縮圖網格（單擊選取、雙擊回標準並跳頁）    │
├───────────────┴──────────────────────────────────────────────────────┤
│ 狀態列：狀態訊息／操作提示                                             │
└──────────────────────────────────────────────────────────────────────┘
```

- 檢視模式切換圖示位於右上角翻頁控制旁：標準模式顯示單頁圖示，頁面瀏覽模式顯示網格圖示。
- InfoBar 覆蓋於工作區上方，不佔用獨立版面列。
- 標註屬性直接整合於主工具列第一層（`AppBarElementContainer`），不再使用獨立第二行樣式列。

- 無文件時顯示置中的歡迎空狀態卡片；載入中顯示半透明遮罩與 `ProgressRing`。
- 視窗最小尺寸 960×640，預設 1280×820。
- 卡片圓角 8 DIP、間距採 4 的倍數；工具列按鈕為 36×32 DIP 緊湊樣式。
- 共用文字樣式定義於 `Styles/Controls.xaml`：Title 22 / Subtitle 16 / Body 14 / Caption 12。
- 顏色與筆刷集中於 `Styles/Themes/DefaultColors.xaml` 的 Light／Dark `ThemeDictionaries`，XAML 以 `ThemeResource` 引用。

### 3.2 選單與工具配置

| 位置 | 群組 | 項目 |
| --- | --- | --- |
| 第一層工具列 | 檔案 | 開啟、儲存 |
| 第一層工具列 | 歷史 | 復原、重做 |
| 第一層工具列 | 瀏覽與標註 | 瀏覽、文字、螢光筆、畫筆、圖片、矩形、橢圓、馬賽克、白色遮罩、區域 OCR |
| 工具選單 | OCR | 區域 OCR 辨識（`X`）、辨識目前頁面文字、辨識整份文件文字 |
| 第一層工具列 | 標註屬性 | 顏色、字級／粗體、線寬、馬賽克強度、編輯文字／更換圖片／編輯浮水印 |
| 第一層工具列 | 頁面旋轉 | 向左旋轉、向右旋轉 |
| 第二層 `...` | 頁面管理 | 插入空白頁、刪除頁面、頁面上移、頁面下移 |
| 第二層 `...` | 文件處理 | 合併、匯出目前頁面、浮水印、頁碼、清除本頁註解 |
| 第二層 `...` | 檢視與系統 | 切換側邊欄、設定 |

工具按鈕僅顯示圖示（`DefaultLabelPosition="Collapsed"`），名稱與快捷鍵放於 `ToolTipService.ToolTip`，並設定 `AutomationProperties.Name`。工具圖示以 `Segoe Fluent Icons` 與 16×16 向量 `PathIcon` 繪製，矩形／橢圓幾何經對稱置中調整。

### 3.3 空狀態、載入、錯誤與破壞性操作

| 狀態 | 設計 |
| --- | --- |
| 空狀態 | 顯示應用程式圖示、標題、說明與「開啟 PDF 檔案」主要按鈕。 |
| 載入中 | `IsBusy` 為 true 時顯示 `LoadingOverlay`（`ProgressRing` + 文字）。 |
| 成功訊息 | `InfoBar` 以 `Success` 顯示，約 3.5 秒後自動隱藏，滑鼠懸停暫停計時，可手動關閉。 |
| 錯誤訊息 | `InfoBar` 以 `Error` 顯示，包含具體原因，約 6 秒後自動隱藏，滑鼠懸停暫停計時，可手動關閉。 |
| 刪除頁面 | `ContentDialog` 二次確認，預設按鈕為取消。 |
| 未儲存變更 | `ContentDialog` 提供儲存（主要）／捨棄（次要）／取消（關閉）。 |

### 3.4 顯示模式與主題

- **顯示模式**：`System`（跟隨系統）、`Light`、`Dark`。
- **主題色彩**：`EyeCare`（黃色護眼）、`ClassicBlue`（經典藍，預設）、`ForestGreen`（森林綠）、`TwilightPurple`（暮色紫）、`NeutralGray`（中性灰）、`RosePink`（玫瑰粉）、`OceanTeal`（海洋青）、`SunsetOrange`（日落橘）、`CrimsonRed`（典雅紅）、`CocoaBrown`（可可棕），共十款。
- 每款主題各自定義 Light 與 Dark 的 Surface／Sidebar／Canvas／Accent 四色；`ThemeManager.ApplyColorTheme` 依顯示模式選色，寫入根元素動態資源（`AppSurfaceBrush`、`AppSidebarBrush`、`AppCanvasBackgroundBrush`、`AppAccentBrush`、`AppAccentSoftBrush`），並透過暫時切換 `RequestedTheme` 觸發 `ThemeResource` 重新套用。
- 兩項設定彼此獨立並存入 `UserSettings.ThemeMode` 與 `UserSettings.ColorTheme`。

## 4. 工具與標註模型設計

### 4.1 工具模式（`EditorToolMode`）

`Browse`、`Text`、`Highlight`、`Whiteout`、`Ink`、`Rectangle`、`Ellipse`、`Mosaic`、`Ocr`。

- 圖片採命令式操作，不佔用工具模式；點擊後直接開啟選檔對話框，插入完成後切回 `Browse`。
- `MainViewModel.SelectedToolMode` 變更時，若不是 `Browse` 會清除目前標註選取；離開工具或視窗失焦時重設拖曳游標。

### 4.2 標註種類（`AnnotationKind`）

`Text`、`Highlight`、`Whiteout`、`Ink`、`Rectangle`、`Ellipse`、`Mosaic`、`Image`、`Watermark`。

### 4.3 主工具列屬性顯示規則

由 `AnnotationStyleResolver.Resolve(mode, selectedKind)` 決定：若目前有選取標註，以標註種類為準；否則依工具模式。特徵旗標為 `Color`、`Font`、`Bold`、`Stroke`、`MosaicIntensity`：

| 工具模式 | 選取標註種類 | Color | Font/Bold | Stroke | 其他 |
| --- | --- | --- | --- | --- | --- |
| Text | Text | ✔ | ✔ | — | 編輯文字 |
| Highlight | Highlight | ✔ | — | — | — |
| Ink | Ink | ✔ | — | ✔ | — |
| Rectangle / Ellipse | Rectangle / Ellipse | ✔ | — | ✔ | — |
| Whiteout | Whiteout | — | — | — | — |
| Mosaic | Mosaic | — | — | — | 強度選單 |
| Browse | Watermark | — | — | — | 編輯浮水印 |
| Browse | Image | — | — | — | 更換圖片 |
| Browse | 無選取 | — | — | — | — |

- 有任何可調樣式或動作時，於主工具列顯示對應屬性容器，否則隱藏；窄視窗時隨 `CommandBar` 溢位收納。
- 每個可見群組前顯示對應分隔線，群組隱藏時分隔線同步隱藏。
- 屬性動作群組：文字顯示「編輯文字」、圖片顯示「更換圖片」、浮水印顯示「編輯浮水印」；主工具列的刪除標註圖示按鈕在有選取標註時啟用，不顯示文字。
- 頁面瀏覽模式不顯示標註屬性與刪除標註按鈕。

### 4.4 樣式選項

- **顏色**：`ColorPalette.All` 定義 20 色（4×5 色盤），每色有資源鍵與 `#AARRGGBB` 色碼；滑鼠 hover 僅變更外框粗細與顏色，不改色塊背景。選取標註時，屬性列會載入該標註顏色；非色盤中的既有色碼仍可顯示但目前色盤無對應勾選。
- **字級**：10、12、14、18、24、32、48、64、72 pt；若選取的文字標註經縮放後為非標準字級，下拉清單會動態加入並排序，確保顯示值與實際值一致。
- **線寬**：1.5、2.5、4.0、6.0、8.0、10.0 pt；載入既有標註時會選取最接近的選項。
- **粗體**：`BoldToggleButton` 切換，預覽與 PDF 匯出（`BoldSimulation`）皆支援。
- **馬賽克強度**：極細 4、細 6、標準 8（預設）、中粗 12、粗 16、極粗 22 pt；選取既有馬賽克時切換強度會立即重新產生馬賽克影像並記錄 Undo。

## 5. 互動設計與狀態機

### 5.1 瀏覽模式

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Panning: 左鍵按下（頁面空白/背景）
    Panning --> Idle: 左鍵放開 / 失去捕獲 / 失焦 / 工具切換
    Idle --> AnnotationSelected: 左鍵點擊標註
    AnnotationSelected --> Dragging: 左鍵按住拖曳（移動）
    AnnotationSelected --> Resizing: 拖曳四角控制點
    Dragging --> AnnotationSelected: 放開（記錄單次 Undo）
    Resizing --> AnnotationSelected: 放開（文字重算字級 / 馬賽克重產生）
    AnnotationSelected --> Idle: Esc / 點擊空白
```

- 平移：`PageViewportHost` 接收 `PointerPressed/Moved/Released/CaptureLost`，按下時以系統內建搬移游標（`NativeCursorHelper`／`InputSystemCursorShape.SizeAll`）取代箭頭，位移套用至 `ScrollViewer.ChangeView`。
- 平移與標註拖曳不衝突：標註元素的 `PointerPressed` 會設定 `e.Handled = true`；`PageViewportHost` 僅在未被標註處理時啟動平移。
- 瀏覽模式 `Shift` + 左鍵拖曳：框選頁面區域（半透明選取框），放開後以 `IPdfTextService.GetTextInRegionAsync` 擷取範圍文字並複製到剪貼簿。
- 選取文字模式（`S`）：游標顯示 I-Beam，以 `IPdfTextService.GetTextPageAsync` 取得字元版面，經 `PdfTextSelectionHelper` 建構視覺行／多欄區段後提供拖曳逐字選取、雙擊選字、`Ctrl+A` 全選、`Esc` 取消及 `Ctrl+C`／右鍵複製；反白保留於頁面上。
- 右鍵選單優先順序：標註元素自身的 `RightTapped` 在「瀏覽」模式先處理並設定 `Handled`；頁面重疊層的 `RightTapped` 在「瀏覽」或「選取文字」模式顯示統一頁面選單，選取文字模式下於有選取時額外加入「複製選取文字」與「取消選取」，取消選取後仍保留完整頁面操作。頁面選單以被點擊的頁面索引為操作對象，更新目前頁面時抑制自動捲動，並在動作執行前重新驗證文件與頁面索引。選單包含文字操作、旋轉、匯出圖片（JPG／PNG）、匯出文字、匯出單頁 PDF、列印本頁與移除頁面註解（無註解時停用），不含縮放項目。
- 頁面瀏覽模式：頁面縮圖項目（`PageBrowserItem_RightTapped`）按右鍵時先選取該頁，再顯示包含「開啟此頁」、複製文字、旋轉、匯出圖片、匯出文字、匯出 PDF、列印與移除頁面註解的選單。
- 選取標註時：`Ctrl+C`／`Ctrl+V` 複製貼上標註（貼上位於目前頁面並自動選取），方向鍵微調位置（`Shift` 加速）。

### 5.2 拖曳繪製（Ink／Rectangle／Ellipse／Highlight／Whiteout／Mosaic）

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Drawing: 在頁面左鍵按下（非 Browse/Text 工具）
    Drawing --> Preview: PointerMoved 更新預覽
    Preview --> Drawing: 持續移動
    Drawing --> Commit: 左鍵放開
    Preview --> Commit: 左鍵放開
    Commit --> Idle: 建立模型 + Undo 紀錄 + 重繪重疊層
    Commit --> MosaicGenerating: 馬賽克
    MosaicGenerating --> Idle: 產生 PNG 並加入/錯誤訊息
```

- 預覽：畫筆為 `Polyline` 即時加入點；矩形／橢圓為外框；螢光筆為半透明矩形；白色遮罩為白色矩形；馬賽克為虛線半透明矩形。
- 完成條件：畫筆至少 2 點；形狀寬與高皆至少 8 DIP（否則丟棄）。
- 新增標註時以正規化座標存入模型並記錄 Undo；顏色／線寬取自 `MainViewModel` 的目前選項（白色遮罩固定白色，螢光筆線寬固定 1.5）。

### 5.3 文字工具

1. 點擊頁面 → 計算點擊位置正規化座標（X/Y 上限夾限 0.96）。
2. 開啟文字輸入 `ContentDialog`，對話框開啟後以 `DispatcherQueue` 聚焦輸入框並將游標移至結尾。
3. 確定且非空白 → 以預設寬度 28%、依字級與內容計算高度，建立 `Text` 標註。
4. 輸入框為單行（`AcceptsReturn=false`），內容前後空白會被修剪。

### 5.4 選取、移動、縮放與再編輯

- 可編輯種類：`Text`、`Highlight`、`Whiteout`、`Rectangle`、`Ellipse`、`Mosaic`、`Image`、`Watermark`；`Ink` 不可選取再編輯。平鋪浮水印為整頁範圍，不支援四角縮放。
- 移動門檻 3 DIP，避免點擊誤判為拖曳；移動範圍夾限於頁面內。
- 四角控制點（9×9 DIP，`ResizeHandleSize`）對應 `ResizeTopLeft/TopRight/BottomLeft/BottomRight`；最小尺寸 18×16 DIP；拖曳時同步更新虛線外框與四個控制點。
- 拖曳期間即時更新元素位置／尺寸；文字同步以 `CalculateFontSizeToFitBounds` 重算顯示字級並更新 `LineHeight`；浮水印依實際邊界重新配置文字與旋轉。
- 放開後：
  - 文字：將新範圍與新字級寫入模型（單次 Undo）。
  - 馬賽克：以最終範圍與 `MosaicBlockSize` 重新呼叫 `IPageMosaicService.CreateMosaicPatchAsync`，清除該標註快取影像，將位置／尺寸與新 `ImageBytes` 合併為單次 Undo 更新。
  - 浮水印：同組跨頁浮水印同步更新位置（單次 Undo）。
  - 其他標註：寫入新範圍（單次 Undo）。
- 若拖曳完成且已有選取框（`_editDragHadAdorner`），且非馬賽克標註，不重建整個重疊層以避免閃爍；僅更新模型與選取框。
- 右鍵選單：文字 → 編輯文字／刪除；圖片 → 更換圖片／刪除；浮水印 → 編輯浮水印...／刪除全部頁面的同組浮水印／刪除；其他可編輯標註 → 刪除。
- 鍵盤：`Delete` 刪除選取標註；`Esc` 取消選取；`Ctrl+C`／`Ctrl+V` 複製貼上；方向鍵微調位置（`Shift` 加速）。
- 雙擊：文字開啟編輯文字；圖片開啟更換圖片；浮水印開啟編輯浮水印對話框。

### 5.5 圖片插入流程

1. 點擊工具列圖片按鈕或「工具 → 插入圖片／電子簽名...」。
2. 以 `NativeFileDialogHelper.PickImageFile` 開啟原生 Win32 檔案對話框（記憶上次資料夾）。
3. 取消選檔：維持原工具模式，不變更文件。
4. 選檔後讀取位元組，以 `BitmapHelper.GetPixelSizeAsync` 取得像素尺寸；失敗顯示 `ErrorInvalidImage`。
5. 以 `AnnotationLayoutHelper.CalculateCenteredImageBounds` 計算等比例置中範圍（預設寬度 30%、最大高度 55%）。
6. 建立 `Image` 標註加入目前頁面、切換工具為 `Browse`、自動選取並重繪重疊層。

### 5.6 馬賽克流程

1. 拖曳選取範圍放開後建立暫存 `Mosaic` 標註。
2. 空白頁：不建立標註，顯示資訊訊息 `InfoMosaicBlankPage`，重繪重疊層。
3. 非空白頁：期間 `_isMosaicGenerating = true` 阻止其他畫布指標操作 → 以目前 `SelectedMosaicBlockSize`（預設 8 pt）呼叫 `CreateMosaicPatchAsync`。
4. 成功且文件／頁面仍為同一個：寫入 `ImageBytes` 與 `MosaicBlockSize` 並加入頁面標註；失敗顯示 `ErrorMosaicFailed` 或 `ErrorMosaicInvalidRegion`。
5. 重新繪製該頁重疊層；之後可如其他標註般選取、移動、縮放與刪除；選取時工具列顯示強度選單，變更強度會保留位置並重新產生該標註馬賽克影像（單次 Undo）。

### 5.7 縮放錨點（`Ctrl` + 滾輪）

1. `PointerWheelChanged` 且 `Ctrl` 按下時，阻止進一步捲動。
2. `TryCaptureZoomAnchor` 依指標所在的頁面與座標算出正規化位置，記錄指標在視窗中的位置。
3. 呼叫 `MainViewModel.ZoomIn/ZoomOut`（步進 0.15，範圍 0.25～4.0）；頁面瀏覽模式縮放縮圖則使用 `PageBrowserZoomHelper`（步進 0.15，範圍 0.50～2.50，獨立於標準檢視倍率）。
4. `DocumentTabViewModel.ZoomFactor` 變更 → `UpdatePageHostSizesForZoomAsync` 更新所有頁面顯示尺寸、重設渲染狀態；待處理的捲動目標與縮放錨點由 `ViewportZoomAnchorCalculator` 換算，並在 `ChangeView` 後直接排程渲染，避免快速縮放時的競態空白。
5. 依目標頁面的新顯示尺寸與正規化位置反推目標水平／垂直捲動偏移，於版面更新後 `ChangeView`（無動畫），使游標所指內容維持在原本的視窗位置。

### 5.7a OCR 流程

- **區域 OCR**：選擇 `Ocr` 工具（工具列按鈕或 `X`）後，在頁面拖曳顯示半透明虛線預覽框；放開時以 `InteractionStateMachine.TryEnter(RunningOcr)` 進入忙碌狀態，取消預覽並呼叫 `IPdfOcrService.RecognizeRegionAsync`。完成後開啟結果視窗；空白頁顯示 `InfoOcrBlankPage`，取消或失敗顯示對應訊息。
- **目前頁面／整份文件 OCR**：由「工具」選單觸發，分別呼叫 `RecognizePageAsync` 或 `RecognizeDocumentAsync`。整份文件辨識顯示含 `ProgressBar` 與「正在辨識第 X / N 頁...」文字的 `ContentDialog`，取消按鈕觸發 `CancellationTokenSource.Cancel()`，結束後隱藏對話框並彙整結果（無文字頁仍保留頁標）。
- **結果視窗**：`ContentDialog` 包含語言 `ComboBox`（系統預設 + 已安裝 OCR 語言）、重新辨識按鈕（可切換語言重跑並保存選擇）、可編輯多行 `TextBox`、進度 `ProgressRing` 與錯誤提示文字；主要按鈕複製全部、次要按鈕匯出 UTF-8 `.txt`、關閉按鈕結束。關閉時取消進行中的重新辨識。
- **影像處理**：渲染寬度依 `OcrEngine.MaxImageDimension` 限制；框選依頁面旋轉角度換算來源座標並在裁切後轉正；文字經 `OcrTextFormattingHelper` 正規化 CJK 相鄰空白。

### 5.8 對話框一覽

| 對話框 | 觸發 | 內容 |
| --- | --- | --- |
| 新增／編輯文字 | 文字工具點擊頁面／雙擊或選單編輯 | 單行 `TextBox` + 確定／取消 |
| 新增／編輯浮水印 | 工具 → 新增浮水印／雙擊或選取浮水印後編輯 | 文字輸入、20 色調色盤、字級（16–96 pt）、粗體、不透明度（10%–100%）、旋轉角度（-90°～90°）、位置預設、全頁平鋪重複、套用至全部頁面／同步更新同組頁面 |
| 密碼輸入 | 開啟受密碼保護 PDF | `PasswordBox` + 解鎖開啟／取消；密碼錯誤時重新提示 |
| 刪除頁面確認 | 頁面 → 刪除頁面 | 確認訊息 + 刪除／取消 |
| 未儲存變更 | 關閉分頁或視窗 | 儲存／捨棄／取消 |
| 偏好設定 | 說明 → 偏好設定 | 雙欄緊湊版面（可捲動）：上方全寬檔案關聯狀態與按鈕；左欄顯示模式下拉、主題色彩下拉、標註保存開關；右欄 OCR 辨識語言下拉、記憶瀏覽狀態開關 |
| OCR 進度 | 工具 → 辨識整份文件文字（OCR） | 進度文字與 `ProgressBar`、取消按鈕 |
| OCR 結果 | 區域／頁面／整份文件 OCR 完成 | 語言下拉、重新辨識、可編輯結果文字、複製全部／匯出 .txt／關閉 |
| 關於 | 說明 → 關於 | 版本與檔案版本（由組件屬性讀取） |

## 6. 資料模型設計

### 6.1 `PdfPageModel`

| 屬性 | 型別 | 說明 |
| --- | --- | --- |
| `Id` | `Guid` | 頁面唯一識別碼。 |
| `SourceFilePath` | `string?` | 來源 PDF 路徑；空白頁為 `null`。 |
| `SourcePageIndex` | `int` | 來源 PDF 的 0-based 頁碼；空白頁為 -1。 |
| `IsBlankPage` | `bool` | `SourceFilePath` 為空或 `SourcePageIndex < 0`。 |
| `RotationDegrees` | `int` | 額外旋轉角度（0／90／180／270）。 |
| `BaseWidthPoints` / `BaseHeightPoints` | `double` | 原始頁面尺寸（PDF Point，預設 A4 595×842）。 |
| `EffectiveWidthPoints` / `EffectiveHeightPoints` | `double` | 套用旋轉後的視覺寬高（90／270 度時寬高交換）。 |
| `Annotations` | `List<PageAnnotation>` | 此頁標註集合。 |
| `Clone()` | 方法 | 深層複製頁面與所有標註。 |

### 6.2 `PageAnnotation`

| 屬性 | 型別 | 預設 | 說明 |
| --- | --- | --- | --- |
| `Id` | `Guid` | 新 GUID | 標註唯一識別碼（選取與影像快取鍵）。 |
| `Kind` | `AnnotationKind` | — | 標註種類。 |
| `NormalizedX` / `NormalizedY` | `double` | 0 | 左上角正規化座標（0～1，相對於目前視覺頁面）。 |
| `NormalizedWidth` / `NormalizedHeight` | `double` | 0 | 正規化寬高（0～1）。 |
| `Text` | `string` | `""` | 文字內容（Text／Watermark）。 |
| `FontSize` | `double` | 14 | 字級（pt）。 |
| `IsBold` | `bool` | false | 是否粗體。 |
| `ColorHex` | `string` | `#FF1A1D24` | ARGB Hex 顏色。 |
| `StrokeThickness` | `double` | 2.5 | 線寬（pt）。 |
| `Opacity` | `double` | 1.0 | 不透明度（0～1）。 |
| `RotationDegrees` | `double` | 0 | 浮水印旋轉角度（-90°～90°）。 |
| `IsTiled` | `bool` | false | 浮水印是否全頁平鋪重複。 |
| `GroupId` | `Guid?` | null | 同組跨頁浮水印識別碼。 |
| `MosaicBlockSize` | `double` | 8.0 | 馬賽克方格強度（PDF pt，夾限 3～28）。 |
| `StrokePoints` | `List<NormalizedPoint>` | 空集合 | 畫筆路徑點（正規化座標）。 |
| `ImageBytes` | `byte[]?` | null | 圖片／簽名或馬賽克 PNG 位元組。 |
| `Clone()` | 方法 | — | 深層複製（`StrokePoints` 與 `ImageBytes` 皆複製陣列）。 |

### 6.3 `DocumentSnapshot`

- 建構時複製頁面清單與目前選取頁索引，用於 Undo/Redo。
- 不保存 `FilePath`、`ZoomFactor` 或 `IsDirty`；`Undo()`／`Redo()` 只還原頁面與選取頁，並將 `IsDirty` 設為 true。

### 6.4 `UserSettings`

| 欄位 | 預設 | 說明 |
| --- | --- | --- |
| `WindowX` / `WindowY` | `null` | 視窗左上角（螢幕像素）。 |
| `WindowWidth` / `WindowHeight` | 1280 / 820 | 視窗尺寸（不低於 960×640）。 |
| `IsMaximized` | false | 是否最大化。 |
| `ThemeMode` | `System` | `System` / `Light` / `Dark`。 |
| `ColorTheme` | `ClassicBlue` | 主題色彩鍵。 |
| `IsSidebarOpen` | true | 側邊欄是否展開。 |
| `OcrLanguageTag` | 空字串 | OCR 辨識語言標籤（例如 `zh-Hant`、`en-US`）；空字串代表跟隨 Windows 系統語言。 |
| `RecentFiles` | 空清單 | 最近開啟檔案路徑，上限由 `AppOptions.MaxRecentFiles` 控制。 |

### 6.5 `AppOptions`

`AppName`、`MaxRecentFiles`（10）、`DefaultZoom`（1.0）、`MinZoom`（0.25）、`MaxZoom`（4.0）、`ZoomStep`（0.15）、`RenderCacheCapacity`（24，最小 8）。

## 7. 座標系統與頁面旋轉

- **視覺頁面座標**：標註的 `NormalizedX/Y/Width/Height` 皆相對於目前套用旋轉後的視覺頁面（0～1）。UI 顯示與命中測試直接乘上 `DisplayWidth/DisplayHeight`。
- **原始頁面座標**：PDF 匯出時，PDFsharp 頁面本身已套用 `Rotate`，但馬賽克影像需依原始頁面座標定位，因此 `MosaicRegionHelper` 提供換算：

| 旋轉（順時針） | 視覺 → 原始來源 (`ToSourceRect`) | 原始 → 視覺 (`ToVisualRect`) |
| --- | --- | --- |
| 0° | `(x, y, w, h)` | `(x, y, w, h)` |
| 90° | `(y, 1 - x - w, h, w)` | `(1 - y - h, x, h, w)` |
| 180° | `(1 - x - w, 1 - y - h, w, h)` | `(1 - x - w, 1 - y - h, w, h)` |
| 270° | `(1 - y - h, x, h, w)` | `(y, 1 - x - w, h, w)` |

- 換算結果會夾限於 `[0,1]` 且寬高不超出剩餘範圍。
- 其他標註（文字、形狀、畫筆、圖片、浮水印）在 PDF 匯出時直接以視覺座標乘上 PDFsharp 頁面的寬高比例繪製；僅馬賽克影像因需對應原始頁面渲染內容，額外進行視覺↔來源座標換算與旋轉補償。
- 馬賽克 PNG 在產生時已依頁面旋轉角度順時針旋轉為視覺方向；匯出時再依旋轉角度反向旋轉補償定位。

## 8. 渲染管線設計

### 8.1 連續多頁容器

- 每頁建立一個 `PageViewHost`：
  - `Container`：`Border`（紙張背景 `AppPagePaperBrush`、無邊框與內距）。
  - `SurfaceGrid`：固定顯示寬高，包含 `PageImage` 與 `OverlayCanvas`。
  - `OverlayCanvas`：透明背景，接收指標事件，存放標註視覺與選取框。
- 顯示尺寸：`max(120, EffectiveWidthPoints × 1.25 × ZoomFactor)` 與對應高度；頁面間距 `PageSpacing = 4` DIP；垂直置中排列於 `PagesStackPanel`。
- 空白頁不載入影像（`PageImage.Source = null`），仍顯示紙張背景與重疊層。

### 8.2 可視頁延遲渲染

1. `RenderVisiblePagesAsync` 依 `PageScrollViewer.VerticalOffset` 與 `ViewportHeight` 計算每頁在堆疊中的垂直範圍。
2. 分為 `primaryHosts`（與視窗相交）與 `bufferHosts`（上下各擴張一個視窗高度）。
3. 先依序 `await` 渲染 primary（讓畫面立即出現），再渲染 buffer。
4. 若版面尚未量測（primary 為空），以目前選取頁與前後相鄰頁作為優先順序。
5. `RenderPageHostAsync`：
   - 目標點陣寬度依螢幕實際 DPI 與顯示尺寸由 `RenderScaleHelper` 計算，並以 64 px 分桶提高快取命中率；夾限於合理像素範圍。
   - 需要重新渲染的條件：`PageImage.Source` 為 null、`RenderedRasterWidth` 不符、或 `RenderedRotation` 與頁面旋轉不符。
   - 優先使用 PDFium 直接回傳 BGRA 像素並以 `WriteableBitmap` 呈現（寫入後呼叫 `Invalidate()`），PDFium 不可用時降級為 PNG 位元組與 `BitmapImage`。
   - 若同一目標正在渲染中（`IsRendering` 且 `RenderingRasterWidth/Rotation` 相同），不重複進入；捲動與尺寸變更事件以約 24 ms 防抖合併，並限制最多 3 頁受控並行渲染。
   - 渲染完成後旋轉以 `RotateTransform`（中心原點 0.5, 0.5）套用，避免重新渲染即可顯示 90/180/270 旋轉；頁面影像完成後，如重疊層尚未繪製或要求強制更新，呼叫 `RenderAnnotationOverlayAsync`。
6. 取消策略：以文件層級 `_pageRenderCts` 管理；重建頁面與縮放時取消，`ViewChanged`／`SizeChanged` 不取消進行中的可視頁渲染，避免初次載入空白。`IsOverlayRendered` 與渲染狀態欄位避免競態與重複工作；快速連續縮放以 `_pendingScrollTargetOffset` 記錄目標偏移，並在 `ChangeView` 後直接排程渲染。

### 8.3 縮圖渲染

- 文件可視頁渲染完成後，於背景啟動 `RenderAllThumbnailsAsync`：逐頁呼叫 `RenderPageAsync`（目標寬度 220 px），設定 `PageThumbnailViewModel.ThumbnailImage`。
- 空白頁與已有 `ThumbnailImage` 的頁面會略過；切換文件或重建時取消先前工作並以新的 `_thumbnailRenderCts` 管理。

### 8.4 標註重疊層

`RenderAnnotationOverlayAsync(host)` 會清空並重建該頁 `OverlayCanvas`（除非拖曳完成且已有選取框的效能最佳化路徑）：

| 標註種類 | 預覽元素 |
| --- | --- |
| `Highlight` | `Border`，填色為標註色 × 0.42 alpha，圓角 2。 |
| `Whiteout` | `Border`，白色填色 + 細邊框。 |
| `Rectangle` | `Rectangle`，透明填色 + 色框，線寬依縮放調整（最小 1）。 |
| `Ellipse` | `Ellipse`，透明填色 + 色框。 |
| `Mosaic` | `Image`，顯示快取或解碼後的 `ImageBytes`。 |
| `Ink` | `Polyline`，圓端點與圓接合。 |
| `Image` | `Border` + `Image`（`Stretch=Uniform`）。 |
| `Watermark` | 依 `ColorHex`、`Opacity`、`RotationDegrees`、`IsBold`、位置或平鋪配置繪製 `TextBlock`（單一位置或整頁平鋪群組）。 |
| `Text` | `Border`（淡強調背景 + 色框）+ `TextBlock`（自動換行、固定行高、垂直置中）。 |

- 標註元素若為可編輯種類，會掛載 `PointerPressed`（選取 + 開始移動）、`DoubleTapped`（文字／圖片／浮水印編輯）、`RightTapped`（右鍵選單）；頁面重疊層與頁面瀏覽縮圖項目的 `RightTapped` 則統一由 `MainWindow.PageContextMenu.cs` 建構頁面右鍵選單並鎖定目標頁面。
- 選取的標註會額外繪製虛線外框（`_editSelectionFrame`）與四個角落控制點。
- 縮圖側邊欄與頁面瀏覽模式渲染策略：頁面瀏覽縮圖縮放（50%～250%）由 `PageBrowserZoomHelper` 計算尺寸與渲染寬度分桶，放大時自動補渲染清晰縮圖，且不影響標準檢視倍率。

## 9. 關鍵演算法

### 9.1 文字字級貼合外框

`AnnotationLayoutHelper`：

- 常數：`MinFontSize = 8`、`MaxFontSize = 72`、`TextLineHeightFactor = 1.2`、`TextContentInset = 2`。
- 字元寬度估算（em）：ASCII 空白 0.35（Tab 2.0）、大寫 0.65、數字 0.58、標點／符號 0.50、其他 0.56；CJK（U+2E80～U+A4CF、韓文、相容表意文字、全形符號等）1.0；其餘 0.65。粗體再乘 1.05。
- `CalculateFontSizeToFitBounds(text, boxWidth, boxHeight, min, max, isBold)`：
  - 可用寬高扣除 `TextContentInset`。
  - 高度上限：`availableHeight / 1.2`；若文字空白直接回傳高度上限夾限值。
  - 以二分搜尋（36 次迭代）找最大字級，使所有行寬不超過可用寬度且總行高不超過可用高度。
  - 若最小字級仍放不下，回傳最小字級。
- `CalculateRequiredHeight(text, boxWidth, fontSize, isBold)`：計算換行行數後回傳 `行數 × 字級 × 1.2 + 2`，用於新增文字與修改字級／粗體時調整外框高度。
- `ScaleFontSizeForBounds`：保留依寬高比例縮放的舊方法，取寬高比例較小者夾限。

### 9.2 圖片等比例置中

`CalculateCenteredImageBounds(imagePixelWidth, imagePixelHeight, pageWidthPoints, pageHeightPoints, widthFraction=0.30, maxHeightFraction=0.55)`：

1. 目標寬度比例夾限 0.05～0.80，最大高度比例夾限 0.05～0.90。
2. 依圖片長寬比與頁面比例換算高度；若超過最大高度，改以最大高度反推寬度。
3. 以 `(1 - width) / 2`、`(1 - height) / 2` 置中。
4. 圖片尺寸或頁面尺寸無效時退回置中預設尺寸（寬 0.26、高 0.16）。

### 9.3 馬賽克

`MosaicHelper.PixelateBgra(pixels, width, height, blockSize)`：

- 輸入為 BGRA 4 通道位元組陣列；若 `blockSize <= 1` 直接複製。
- 將影像切為 `blockSize × blockSize` 方格（邊緣不完整方格保留實際範圍），計算每格 B／G／R／A 平均色後填滿整格。
- `RotateClockwiseBgra(pixels, width, height, degrees)`：支援 90（維度交換）、180、270 度順時針旋轉，回傳新尺寸。

`PageMosaicService.CreateMosaicPatchAsync` 參數與設計：

- 渲染寬度：`clamp(1000 / max(0.02, 選取區域長邊比例), 600, 3600)`。
- `blockPixels = clamp(round(blockSizePoints * (pixelWidth / BaseWidthPoints)), 2, 256)`；`blockSizePoints` 預設 8.0 PDF pt，可由工具列強度選單選擇 4／6／8／12／16／22 pt（夾限 3～28 pt）。
- 解碼使用 WinRT `BitmapDecoder`（Bgra8、Premultiplied），編碼使用 `BitmapEncoder.PngEncoderId`（96 DPI）。
- 旋轉頁面：先依原始頁面座標裁切，馬賽克後依頁面旋轉角度順時針旋轉輸出 PNG，預覽與匯出共用同一份影像。

### 9.4 色碼解析

`ColorHexHelper.ParseArgb` 支援 `#AARRGGBB`、`#RRGGBB`（自動補 alpha 255），無效輸入退回預設深色 `(255, 26, 29, 36)`。`ToUiColor` 可再乘上不透明度並轉為 `Windows.UI.Color`。

### 9.5 Undo / Redo

- 每個修改操作在變更前呼叫 `RecordHistory()`，將目前文件狀態快照推入 undo 堆疊，並清空 redo 堆疊。
- 快照採頁級 Copy-on-Write：僅複製異動頁面的頁面模型與標註，其餘頁面共用不可變參考；`Undo()`／`Redo()` 直接跳過未異動頁面，僅更新受影響頁面與標註圖層。
- 最大深度 50；超過時丟棄最舊快照。
- 拖曳移動／縮放僅在放開且實際移動（超過門檻）時記錄一次；馬賽克移動／縮放將新位置、尺寸與重新產生的影像合併成單次 `UpdateAnnotationOnPage`；浮水印群組同步更新合併為單次 Undo。
- `MarkSaved` 於存檔成功重新載入後清空歷史與 `IsDirty`。

## 10. 匯出與存檔設計

### 10.1 頁面重建

- 依 `IReadOnlyList<PdfPageModel>` 順序建立新 `PdfDocument`。
- 同一來源檔案只開啟一次（`Dictionary<string, PdfDocument>`），以 `PdfDocumentOpenMode.Import` 匯入頁面。
- 空白頁新增 A4 頁面；旋轉以 `targetPage.Rotate` 累加；扁平化標註以 `XGraphicsPdfPageOptions.Append` 附加於頁面內容之上。
- 可編輯儲存模式：將標註序列化後 gzip 壓縮並內嵌於 PDF Catalog 的 `/SimplePdfEditorAnnotations`；重開時優先讀取內嵌資料，舊版 `.annotations.json` 旁檔作為相容後備。
- 若來源文件在儲存期間被其他程式修改，儲存以開啟當下內容為準；密碼保護文件透過 `IPdfPasswordStore` 取得密碼。

### 10.2 原子寫入

- 標註寫入：可編輯模式下每個標註另寫成帶 `/AP` 外觀的 `Stamp` 註解（標記 `/SPE_Annot`）；本程式渲染與再次儲存時移除帶標記的註解，以內嵌資料為準。合併文件時移除標記，使其成為一般註解。
- 頁面與來源一一對應時以 Modify 模式原地儲存（保留書籤、表單）；否則逐頁匯入並重建書籤與文件資訊。
- 覆寫復原紀錄引用中的檔案前先備份（`HistoryBackupStore`），紀錄改指向備份。
- 已知限制：若其他工具移除了內嵌資料但保留本程式註解，本程式畫面不會顯示這些註解。
- 暫存檔名：`.{輸出檔名}.{GUID:N}.tmp`（合併為 `.merge.{GUID:N}.tmp`）。
- 成功 `Save` 後關閉輸出文件與來源文件，再 `File.Move(tempPath, outputPath, overwrite: true)`。
- 任何例外：記錄錯誤、嘗試刪除暫存檔（忽略清理失敗）並重新拋出；最後區塊保證釋放所有來源文件。

### 10.3 文字匯出

- **範圍**：全部頁面、目前頁面或自訂頁碼（`PageRangeParser` 支援逗號／頓號／分號與 `a-b` 區間）；索引會排序、去重並轉為 0-based，重複頁面只輸出一次。
- **頁面處理**：依目前文件頁序逐頁呼叫 `IPdfTextService.GetPageTextAsync`，空白頁與無文字頁面略過；頁碼標題使用實際文件頁碼（例如只匯出第 5 頁時標題為「第 5 頁」）。
- **格式**：TXT 以文件標題與 `===== 第 N 頁 =====` 分隔，UTF-8 含 BOM；Markdown 以 `#`／`##` 標題、跳脫特殊字元並以行尾兩個空白保留換行，UTF-8 無 BOM；HTML 為完整 HTML5（`lang="zh-Hant"`、UTF-8、內嵌深色模式 CSS、`white-space: pre-wrap`），標題與內容皆經 HTML 跳脫，UTF-8 無 BOM。
- **無文字層**：若所選頁面都沒有文字（例如掃描影像 PDF），`PrepareAsync` 回傳 `HasText = false`，流程不呼叫儲存對話框、不寫入空檔，僅顯示提示訊息。

### 10.4 儲存後狀態

`MainViewModel.SaveDocumentAsync`：

1. 呼叫 `IPdfEditService.SaveDocumentAsync`。
2. `IPdfRenderService.InvalidateFile(outputPath)` 清除渲染快取。
3. 重新 `LoadPagesAsync(outputPath)` 取得新的頁面模型。
4. `document.MarkSaved(outputPath, reloadedPages)`：更新 `FilePath`、重建頁面、清空 Undo/Redo、`IsDirty = false`。
5. 更新最近檔案清單、顯示 `StatusSaved` 訊息；UI 清除選取並重建頁面容器。

## 11. 視窗狀態與設定保存設計

- **還原**：若 `WindowX/Y` 有值，先以目標矩形取得 `DisplayArea`（找不到時退回主要螢幕），將寬高夾限於工作區大小，再將 X/Y 夾限於工作區內可顯示範圍；若無位置則於主要螢幕工作區置中。`IsMaximized` 為 true 時在還原尺寸後呼叫 `Maximize()`。
- **擷取**：關閉時若視窗為 `Restored` 狀態才記錄位置與尺寸（避免最大化時記錄最大化尺寸）；`IsMaximized` 一律記錄目前簡報器狀態。
- **儲存時機**：設定對話框關閉後、視窗關閉完成所有未儲存確認後；`AppWindow_Closing` 在有未儲存文件時先 `args.Cancel = true`，逐一確認後再關閉並儲存設定。
- **最小尺寸**：`MinWindowWidth = 960`、`MinWindowHeight = 640`（還原與擷取時皆套用）。

## 12. 錯誤處理與日誌設計

- 服務與 UI 事件處理以 `try/catch` 捕捉例外並透過 `ILogger<T>` 記錄；日誌僅在 `DEBUG` 加入 `Debug` 提供者，正式版不輸出主控台。
- 使用者可見錯誤透過 `MainViewModel.ShowError` 顯示於 `InfoBar`（`Severity = Error`），成功訊息以 `InfoBarSeverity.Success` 顯示。
- 可預期的無效操作（例如無法刪除最後一頁、無效圖片、空白頁馬賽克）以友善訊息提示，不拋出未處理例外。
- 資源字串讀取失敗退回 key 本身，設定檔讀寫失敗退回預設值或記錄錯誤，避免應用程式因非致命錯誤中止。

## 13. 測試設計

| 面向 | 測試重點 |
| --- | --- |
| 版面計算 | 字級縮放比例與 8／72 邊界、長文字換行後字級縮小、粗體高度、圖片等比例置中與無效尺寸退回。 |
| 文件工作流程 | 旋轉累加與正規化、插入空白頁、刪除頁面、頁面排序、Undo/Redo、標註新增／更新／刪除後歷史狀態。 |
| PDF 輸出 | 儲存、合併、匯出單頁可重新開啟且頁數正確；Phase 2 標註（畫筆、矩形、橢圓、圖片、浮水印、頁碼）寫入有效 PDF；馬賽克標註寫入有效 PDF。 |
| 設定 | 儲存與載入保留視窗狀態、主題、側邊欄與 OCR 語言設定。 |
| 主題／樣式 | 20 色唯一且格式有效、各工具與標註種類的樣式列旗標矩陣、選取標註覆寫目前工具模式、頁面瀏覽縮放比例限制。 |
| 馬賽克與座標 | 0／90／180／270 度視覺↔來源座標往返、90 度軸交換、均勻影像不變、方格平均色與邊界方格、像素旋轉維度與內容、馬賽克標註深層複製保留位元組。 |
| 色碼 | 8 碼 ARGB、6 碼 RGB、無效輸入退回預設。 |

執行方式與測試專案設定見 [ARCHITECTURE.md](ARCHITECTURE.md)。

## 14. 設計取捨與已知限制

| 主題 | 決策與取捨 |
| --- | --- |
| 渲染引擎 | 採原生 PDFium（x64／ARM64）為主，直接取得 BGRA 像素與原生文字層，提升 DPI 縮放、搜尋與框選精準度；PDFium 不可用時自動降級為 `Windows.Data.Pdf` 與 PdfPig，維持無原生 DLL 環境可用性。 |
| 標註儲存 | 預設採非破壞性記憶體模型 + 可編輯標註內嵌於 PDF 中繼資料（gzip JSON），重開後可還原成可編輯標註；相容舊版 `.annotations.json` 旁檔（以 PDF 長度檢查過期）。可切換為扁平化寫入頁面內容（或匯出扁平化 PDF）。 |
| 頁面視覺虛擬化 | 每頁僅保留輕量占位 `Border`，接近可視範圍才建立 `Image`／`Canvas` 並渲染，遠離時回收視覺樹與解碼圖片快取；選取中、拖曳中或渲染中的頁面保留不回收。 |
| 馬賽克 | 直接修改 PDF 內容串流不可行，改以渲染頁面 → 裁切 → 馬賽克 → PNG 覆蓋。代價是馬賽克區塊為點陣影像，且取自原始 PDF 頁面內容；同工作階段中先畫在馬賽克範圍下的其他標註會被覆蓋，之後在該範圍新增的標註則顯示於馬賽克層之上。方格強度可選 4／6／8／12／16／22 PDF pt（預設 8），並隨標註保存。 |
| 文字排版 | 使用估算字元寬度與二分搜尋求貼合字級，不依賴實際字型度量；效能佳且可測試，但實際字型寬度可能略有差異。 |
| 座標模型 | 全部標註使用正規化座標，與縮放及頁面點尺寸解耦；旋轉頁面的馬賽克影像需額外座標換算與反向旋轉補償。 |
| 主題套用 | 使用根元素動態資源 + 切換 `RequestedTheme` 觸發 `ThemeResource` 更新；避免為每款主題建立大量資源字典，但每次切換會重設視覺樹主題。 |
| 檔案關聯 | 不改受保護的 `UserChoice`，改以 HKCU 註冊與引導系統設定；使用者需在 Windows 設定中手動確認預設程式。 |
| 縮圖 | 先渲染可視頁再非同步渲染縮圖，避免開啟時畫面空白；縮圖在背景完成前可能短暫空白。 |
| 歷史紀錄 | 以頁級 Copy-on-Write 文件快照實作 Undo/Redo，共用未異動頁面參考以降低記憶體用量，歷史深度限制為 50。 |
| 單一實例 | 以 Named Mutex／Named Pipe 實作，第二次啟動會將檔案轉交既有視窗並帶到前景。 |
| 列印 | 採 WinUI 3 `PrintManager`／`PrintDocument` 顯示系統列印預覽，支援頁面範圍、份數與印表機選擇，不依賴外部 PDF 檢視器。 |
| 密碼保護 PDF | 密碼僅暫存於記憶體，關閉分頁即清除；不寫入設定檔或日誌。 |
| OCR 文字辨識 | 以 `IOcrEngine` 抽象採 Windows 11 內建離線 OCR，零外部依賴且支援 x64／ARM64；代價是辨識語言受限於 Windows 已安裝語言包。OCR 結果為純文字輸出（複製／`.txt`），不回寫或重排 PDF 原始內容，維持非破壞性編輯原則。 |

## 15. 未來擴充方向

- 表單填寫、頁面裁切／縮放。
- 畫筆標註的選取再編輯與筆畫編輯。
- 更豐富的文字選取（拖曳連續選取）與無障礙（Automation／鍵盤巡覽）強化。
- 更多語系資源與自訂主題色彩。
- 更多浮水印樣式（圖片浮水印、自訂字型）。
- OCR 結果回寫為可搜尋文字層、更多 OCR 引擎選項與語言自動偵測。

## 16. 相關文件

- [使用指南](USER_GUIDE.md)
- [系統架構與技術文件](ARCHITECTURE.md)
- [開發紀錄](DEV_LOG.md)
- [隱私權政策](PRIVACY.md)
