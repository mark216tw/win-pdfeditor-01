# 系統架構與技術文件（ARCHITECTURE）

本文件說明「簡單PDF編輯器（SimplePdfEditor）」的技術架構、分層職責、核心服務、資料流、執行緒模型、建置設定與測試策略。版本對應：v1.18.0。

## 1. 系統定位與設計原則

- **平台**：Windows 11（Build 22000 以上）、x64 與 ARM64，WinUI 3 未封裝桌面模式。
- **離線優先**：所有 PDF 解析、渲染、編輯與匯出皆於本機完成，無網路功能與遙測。
- **服務抽象**：渲染（`IPdfRenderService`）、編輯（`IPdfEditService`）、馬賽克（`IPageMosaicService`）、文字擷取搜尋（`IPdfTextService`）、離線 OCR（`IOcrEngine`／`IPdfOcrService`）、可編輯標註（`IAnnotationStore`）、頁面匯出／列印（`IPageExportService`）、文件文字匯出（`IDocumentTextExportService`）、密碼暫存（`IPdfPasswordStore`）、對話框（`IDialogService`）、設定（`ISettingsService`）、檔案關聯（`IFileAssociationService`）與資源（`IResourceService`）皆以介面隔離，便於測試與未來替換實作。
- **原生渲染優先、內建降級**：優先使用原生 PDFium（`PdfiumPdfRenderService`／`PdfiumTextService`，套件 `bblanchon.PDFium.Win32`）取得 BGRA 像素與原生文字層；若無法載入原生 DLL 或開檔失敗，自動降級為 Windows 11 內建 `Windows.Data.Pdf`（`WinRtPdfRenderService`）與 PdfPig（`PdfTextService`）。PDF 結構操作與寫入使用 MIT 授權的 PDFsharp 6.2.4。
- **非破壞性編輯模型**：開啟文件時僅建立頁面模型與標註模型；儲存時可選擇保留可編輯標註（標註以 gzip JSON 內嵌於 PDF Catalog，並相容舊版 `.annotations.json` 旁檔）或扁平化將標註繪製寫入 PDF 頁面內容。
- **集中式套件管理**：套件版本統一宣告於 `Directory.Packages.props`，共用編譯設定集中於 `Directory.Build.props`。

## 2. 技術棧與套件

| 類別 | 技術／套件 | 版本 | 用途 |
| --- | --- | --- | --- |
| 語言／執行環境 | C# / .NET | 10.0 | `net10.0-windows10.0.22000.0`，Nullable、ImplicitUsings、TreatWarningsAsErrors |
| UI 框架 | WinUI 3（Microsoft.WindowsAppSDK） | 1.8.251106002 | XAML 介面、視窗、控制項 |
| Windows SDK 工具 | Microsoft.Windows.SDK.BuildTools | 10.0.26100.4654 | WinUI 建置工具 |
| MVVM | CommunityToolkit.Mvvm | 8.4.2 | `ObservableObject`、`partial` 屬性式 `[ObservableProperty]` |
| 啟動／DI／設定 | Microsoft.Extensions.Hosting | 10.0.5 | 泛型主機、DI、Configuration、Logging |
| PDF 渲染（主要） | PDFium（`bblanchon.PDFium.Win32`） | 161.0.8206 | 頁面 BGRA 渲染與 PNG 編碼，x64／ARM64 |
| PDF 渲染（降級） | Windows.Data.Pdf（WinRT） | 系統內建 | PDFium 不可用時降級頁面點陣渲染 |
| PDF 結構編輯 | PDFsharp | 6.2.4 | 頁面匯入、合併、旋轉、標註繪製、存檔 |
| PDF 文字擷取（主要／降級） | PDFium（`PdfiumTextService`）／PdfPig | 161.0.8206／0.1.16 | 文件搜尋、字元邊界與頁面文字複製 |
| OCR 文字辨識 | Windows 11 內建 `Windows.Media.Ocr` | 系統內建 | 離線區域／頁面／整份文件文字辨識（x64／ARM64） |
| 原生列印 | WinUI 3 `PrintManager`／`PrintDocument` | Windows App SDK | 系統列印預覽與設定對話框 |
| 單一實例 | Named Mutex／Named Pipe | Windows 內建 | 第二次啟動路徑轉交與前景喚醒 |
| 密碼學傳遞依賴 | System.Security.Cryptography.Pkcs | 10.0.16 | 集中釘選版本，避免已知安全警告 |
| 測試 | xUnit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk / coverlet.collector | 2.9.3 / 3.1.5 / 17.14.2 / 6.0.4 | 單元測試與覆蓋率收集 |

## 3. 系統脈絡

```mermaid
flowchart LR
    User[使用者] --> UI[WinUI 3 MainWindow]
    UI --> VM[MainViewModel / DocumentTabViewModel]
    VM --> Render[IPdfRenderService<br/>PdfiumPdfRenderService]
    VM --> Text[IPdfTextService<br/>PdfiumTextService]
    VM --> Edit[IPdfEditService<br/>PdfSharpEditService]
    UI --> Blur[IPageMosaicService<br/>PageMosaicService]
    UI --> Ocr[IPdfOcrService<br/>PdfOcrService]
    Ocr --> OcrEngine[IOcrEngine<br/>WindowsOcrEngine]
    Ocr --> Render
    VM --> Store[IAnnotationStore<br/>AnnotationStore]
    VM --> Settings[ISettingsService<br/>SettingsService]
    VM --> Assoc[IFileAssociationService<br/>WindowsFileAssociationService]
    VM --> Res[IResourceService<br/>ResourceService]
    VM --> Pwd[IPdfPasswordStore<br/>PdfPasswordStore]
    Render --> PDFium[PDFium 161.0.8206]
    Render -. 降級 .-> WinPdf[Windows.Data.Pdf]
    Text --> PDFium
    Text -. 降級 .-> PdfPig[PdfPig 0.1.16]
    Edit --> PDFsharp[PDFsharp 6.2.4]
    Blur --> Render
    Blur --> WinImg[Windows.Graphics.Imaging]
    Settings --> Json[%AppData% settings.json]
    Assoc --> Reg[HKCU Registry]
```

## 4. 分層架構

```mermaid
flowchart TB
    subgraph Presentation[表現層 Views / Styles / Strings / Assets]
        MW[MainWindow.xaml + MainWindow.xaml.cs]
        TH[ThemeManager / Controls.xaml / DefaultColors.xaml]
        RS[Resources.resw zh-Hant]
    end

    subgraph AppLayer[應用層 ViewModels / Models]
        MVM[MainViewModel]
        DTV[DocumentTabViewModel]
        PTV[PageThumbnailViewModel]
        Models[PdfPageModel / PageAnnotation / UserSettings / AppOptions ...]
    end

    subgraph Domain[服務層 Services]
        R[IPdfRenderService]
        E[IPdfEditService]
        B[IPageMosaicService]
        S[ISettingsService]
        A[IFileAssociationService]
        L[IResourceService]
        U[UndoRedoManager]
        F[WindowsFontResolver]
    end

    subgraph Infra[基礎設施 / 平台]
        Helpers[Helpers]
        WinRT[WinRT / Win32 P/Invoke]
        DI[Microsoft.Extensions.Hosting DI]
        FS[File System / Registry]
    end

    MW --> MVM
    MW --> DTV
    MW --> Helpers
    MVM --> DTV
    MVM --> R
    MVM --> E
    MVM --> S
    MVM --> A
    MVM --> L
    MW --> B
    DTV --> U
    E --> F
    B --> R
    S --> FS
    A --> FS
    R --> WinRT
    MW --> WinRT
    Helpers --> WinRT
    DI --> MVM
    DI --> MW
```

| 層級 | 位置 | 職責 |
| --- | --- | --- |
| 表現層 | `Views/`、`Styles/`、`Strings/`、`Assets/` | XAML 版面、控制項事件、頁面容器與重疊層視覺、主題資源、語系字串、圖示與游標。 |
| 應用層 | `ViewModels/`、`Models/` | 應用狀態（分頁、工具、樣式選項、提示訊息）、文件分頁狀態（頁面集合、Undo/Redo、未儲存標記）、可序列化模型。 |
| 服務層 | `Services/` | PDF 渲染與編輯、馬賽克、設定存取、檔案關聯、資源查詢、字型解析、復原堆疊。 |
| 輔助層 | `Helpers/` | 標註版面計算、樣式規則、色盤與色碼、主題、視窗狀態、馬賽克演算法、座標換算、原生對話框與游標。 |
| 啟動層 | `App.xaml(.cs)`、`appsettings.json` | 建立 Host、設定 DI、讀取設定、處理命令列參數與開啟主視窗。 |

### 4.1 專案目錄與主要檔案

```text
src/SimplePdfEditor/
  App.xaml(.cs)                   # DI Host、組態、命令列 .pdf 參數
  SimplePdfEditor.csproj          # WinUI 3 未封裝專案設定
  app.manifest                    # PerMonitorV2 DPI 感知
  appsettings.json                # AppOptions 預設值
  Models/
    AnnotationKind.cs             # Text/Highlight/Whiteout/Ink/Rectangle/Ellipse/Mosaic/Image/Watermark
    EditorToolMode.cs             # Browse/Text/Highlight/Whiteout/Ink/Rectangle/Ellipse/Mosaic/Ocr
    OcrLanguageOption.cs / OcrTextLine.cs / OcrRecognitionResult.cs / OcrProgressInfo.cs # OCR 語言、行級結果、批次進度
    PageAnnotation.cs             # 標註模型（正規化座標、樣式、浮水印與馬賽克屬性）
    PdfPageModel.cs               # 頁面模型（來源、旋轉、尺寸、標註）
    DocumentSnapshot.cs           # Undo/Redo 快照（不可變頁級共用）
    PdfTextCharacter.cs / PdfTextPage.cs / RenderedPageBitmap.cs
    PdfPasswordRequiredException.cs / WatermarkOptions.cs / WatermarkPosition.cs
    UserSettings.cs               # 使用者設定
    AppOptions.cs                 # 應用程式選項
    NormalizedPoint.cs            # 正規化點
  ViewModels/
    MainViewModel.cs              # 文件集合、工具模式、樣式選項、InfoBar 狀態、密碼流程
    DocumentTabViewModel.cs       # 單一文件分頁與 Undo/Redo、浮水印群組
    PageThumbnailViewModel.cs     # 縮圖項目
  Views/
    MainWindow.xaml               # 選單、工具列、TabView、側邊欄、畫布、頁面瀏覽、狀態列
    MainWindow.xaml.cs            # 視窗初始化、頁面容器、虛擬化渲染、對話框
    MainWindow.Rendering.cs       # 渲染管線、縮放錨點、頁面導覽
    MainWindow.Annotations.cs     # 標註互動、選取、複製貼上、浮水印與馬賽克
    MainWindow.Search.cs          # 搜尋、框選複製、快捷鍵、馬賽克強度
    MainWindow.FileOperations.cs  # 開檔、儲存、列印、密碼提示、檔案關聯
    MainWindow.PageAndSettings.cs # 頁面管理、設定（含 OCR 語言）、浮水印對話框、主題
    MainWindow.Ocr.cs             # 區域／頁面／整份文件 OCR、進度對話框與結果視窗
    MainWindow.TextExport.cs      # 匯出文字對話框（格式、範圍、頁碼驗證）與選單處理
    MainWindow.PageContextMenu.cs # 統一頁面右鍵選單、文字操作與目標頁面鎖定
  Services/
    IPdfRenderService.cs / PdfiumPdfRenderService.cs / PdfiumLibrary.cs / PdfiumNative.cs / WinRtPdfRenderService.cs
    IPdfTextService.cs / PdfiumTextService.cs / PdfTextService.cs
    IPdfEditService.cs / PdfSharpEditService.cs
    IPageMosaicService.cs / PageMosaicService.cs
    IOcrEngine.cs / WindowsOcrEngine.cs / IPdfOcrService.cs / PdfOcrService.cs
    IAnnotationStore.cs / AnnotationStore.cs
    IPageExportService.cs / PageExportService.cs
    IDocumentTextExportService.cs / DocumentTextExportService.cs
    IPdfPasswordStore.cs / PdfPasswordStore.cs
    IDialogService.cs / WinUiDialogService.cs
    ISettingsService.cs / SettingsService.cs
    IFileAssociationService.cs / WindowsFileAssociationService.cs
    IResourceService.cs / ResourceService.cs
    UndoRedoManager.cs
    WindowsFontResolver.cs
  Helpers/
    AnnotationLayoutHelper.cs     # 字級貼合、圖片置中、文字換行估算
    AnnotationStyleFeatures.cs / AnnotationStyleResolver.cs
    WatermarkLayoutHelper.cs      # 浮水印字級／透明度／旋轉夾限與平鋪配置
    ColorPalette.cs / PaletteColor.cs / ColorHexHelper.cs
    MosaicRegionHelper.cs / MosaicHelper.cs
    RenderScaleHelper.cs / PageBrowserZoomHelper.cs / ViewportZoomAnchorCalculator.cs
    PdfTextSearchHelper.cs / InteractionStateMachine.cs / WinUiPrintHelper.cs
    DocumentTextFormatter.cs / PageRangeParser.cs
    OcrImageHelper.cs / OcrTextFormattingHelper.cs
    BitmapHelper.cs
    ThemeManager.cs
    WindowStateHelper.cs
    NativeFileDialogHelper.cs
    NativeCursorHelper.cs
    NormalizedRect.cs
  Styles/
    Controls.xaml                 # 共用字型尺度、按鈕與色塊樣式
    Themes/DefaultColors.xaml     # 淺色／深色 ThemeDictionaries
  Strings/zh-Hant/Resources.resw  # 繁體中文介面字串
  Assets/
    AppIcon.ico / AppIcon.png     # 紅色 P 應用程式圖示
tests/SimplePdfEditor.Tests/
  AnnotationLayoutHelperTests.cs
  DocumentTextExportServiceTests.cs
  DocumentTextFormatterTests.cs
  DocumentWorkflowTests.cs
  EditorEnhancementTests.cs
  PageRangeParserTests.cs
  PdfOcrTests.cs
  PdfTextSelectionTests.cs
```

## 5. 啟動流程與相依性注入

### 5.1 啟動順序

```mermaid
sequenceDiagram
    participant OS as Windows
    participant App as App.xaml.cs
    participant Host as IHost / DI
    participant MW as MainWindow
    participant VM as MainViewModel
    participant Svc as Services

    OS->>App: OnLaunched(args)
    App->>Host: 建構 Host（appsettings.json + DI）
    App->>MW: GetRequiredService<MainWindow>()
    App->>App: 掃描命令列參數中的 .pdf
    App->>MW: QueueStartupFiles(files)
    App->>MW: Activate()
    MW->>MW: InitializeComponent / AppWindow 圖示與 Closing 事件
    MW->>VM: InitializeAsync()
    VM->>Svc: ISettingsService.LoadAsync()
    MW->>MW: RestoreWindowState / ApplyAppearance / ApplySidebarVisibility
    MW->>VM: OpenDocumentAsync(queued files)
    VM->>Svc: IPdfEditService.LoadPagesAsync()
    MW->>MW: RebuildPageHostsAsync → 渲染可視頁 → 背景縮圖
```

`App.xaml.cs` 使用 `Host.CreateDefaultBuilder()`：

- `ConfigureAppConfiguration`：以 `AppContext.BaseDirectory` 為基準載入 `appsettings.json`（可選、不熱重載）。
- `ConfigureLogging`：清除預設提供者；僅在 `DEBUG` 建置加入 `AddDebug()`。
- `ConfigureServices`：綁定 `AppOptions` 並註冊所有服務與視窗。
- `OnLaunched`：解析命令列參數中副檔名為 `.pdf` 且存在的檔案，透過 `MainWindow.QueueStartupFiles` 排入啟動後開啟。

### 5.2 服務註冊

| 介面／型別 | 實作 | 生命週期 |
| --- | --- | --- |
| `IResourceService` | `ResourceService` | Singleton |
| `ISettingsService` | `SettingsService` | Singleton |
| `IFileAssociationService` | `WindowsFileAssociationService` | Singleton |
| `IPdfPasswordStore` | `PdfPasswordStore` | Singleton（密碼僅存記憶體） |
| `PdfiumLibrary` | `PdfiumLibrary` | Singleton |
| `WinRtPdfRenderService` | `WinRtPdfRenderService` | Singleton（降級用） |
| `IPdfRenderService` | `PdfiumPdfRenderService` | Singleton |
| `IPageMosaicService` | `PageMosaicService` | Singleton |
| `IOcrEngine` | `WindowsOcrEngine` | Singleton |
| `IPdfOcrService` | `PdfOcrService` | Singleton |
| `IPdfEditService` | `PdfSharpEditService` | Singleton |
| `PdfTextService` | `PdfTextService` | Singleton（PdfPig 降級用） |
| `IPdfTextService` | `PdfiumTextService` | Singleton |
| `IAnnotationStore` | `AnnotationStore` | Singleton |
| `IBrowsingSessionService` | `BrowsingSessionService` | Singleton |
| `IPageExportService` | `PageExportService` | Singleton |
| `IDocumentTextExportService` | `DocumentTextExportService` | Singleton |
| `IDialogService` | `WinUiDialogService` | Transient |
| `MainViewModel` | `MainViewModel` | Singleton |
| `MainWindow` | `MainWindow` | Transient |

> `PdfiumLibrary` 以全域鎖序列化 PDFium 呼叫並以 LRU 快取最多 4 份已載入文件；`PdfiumPdfRenderService`、`PageMosaicService` 與 `PdfSharpEditService` 為執行緒安全或無狀態設計，以 Singleton 共用快取。

### 5.3 組態（`appsettings.json`）

```json
{
  "AppOptions": {
    "AppName": "簡單PDF編輯器",
    "MaxRecentFiles": 10,
    "DefaultZoom": 1.0,
    "MinZoom": 0.25,
    "MaxZoom": 4.0,
    "ZoomStep": 0.15,
    "RenderCacheCapacity": 24
  }
}
```

`AppOptions` 透過 `IOptions<AppOptions>` 注入 `MainViewModel` 與渲染服務。`RenderCacheCapacity` 會以最小值 8 夾限。

### 6.0 `IPdfRenderService` / `PdfiumPdfRenderService` 與 `PdfiumLibrary`

```csharp
public interface IPdfRenderService
{
    Task<byte[]?> RenderPageAsync(string filePath, int pageIndex, uint targetWidthPixels, CancellationToken cancellationToken = default);
    Task<RenderedPageBitmap?> RenderPageBitmapAsync(string filePath, int pageIndex, uint targetWidthPixels, CancellationToken cancellationToken = default);
    void InvalidateFile(string filePath);
}
```

- `PdfiumLibrary`：以 P/Invoke 繫結原生 PDFium，處理 DLL 搜尋路徑、全域初始化鎖、`FPDF_LoadMemDocument` 密碼載入與文件 LRU 快取（最多 4 份，依檔案長度與最後寫入時間失效）。
- `PdfiumPdfRenderService`：直接輸出 BGRA 像素（`RenderedPageBitmap`）供 `WriteableBitmap` 使用，也提供 PNG 位元組；避免不必要編碼與記憶體拷貝。若 PDFium 不可用或渲染失敗，記錄警告後降級呼叫 `WinRtPdfRenderService`。
- `WinRtPdfRenderService`：以 `Windows.Data.Pdf.PdfDocument` 非同步載入文件並渲染頁面至 `InMemoryRandomAccessStream`，回傳 PNG；維持既有 LRU 影像快取與 `SemaphoreSlim` 載入序列化，作為無原生 DLL 環境的後備。
- `PdfiumTextService`：透過 PDFium 擷取頁面文字、字元邊界與區域文字，精準對齊渲染座標；若 PDFium 不可用或開檔失敗，自動降級至 `PdfTextService`（PdfPig，按頁延遲擷取與 O(1) LRU 快取，最多 256 頁）。
- 密碼保護文件由 `IPdfPasswordStore` 提供密碼予 PDFium、PDFsharp 與 PdfPig 載入端；密碼僅存在記憶體字典中，關閉分頁時移除。

## 6. 核心服務

### 6.1 `WinRtPdfRenderService`（Windows 內建降級）

- 以 `Windows.Data.Pdf.PdfDocument` 非同步載入文件並渲染頁面至 `InMemoryRandomAccessStream`，回傳影像位元組（PNG）。
- 目標寬度夾限於 80～3600 像素；高度依頁面長寬比計算。
- **兩層快取**：
  - `_documentCache`：`ConcurrentDictionary<string, PdfDocument>` 依檔案路徑快取已載入文件。
  - `_imageCache` + `_lruOrder`：依 `檔案路徑|頁碼|寬度` 快取渲染影像位元組，採 LRU 淘汰，容量由 `AppOptions.RenderCacheCapacity` 決定。
- 文件載入以 `SemaphoreSlim(1,1)` 序列化，避免重複載入同一檔案。
- `InvalidateFile` 在存檔、合併後移除該檔案的文件與影像快取。
- WinRT 非同步方法透過 `.AsTask(cancellationToken)` 轉為 `Task` 後使用 `ConfigureAwait(false)`。
- 例外會記錄日誌並回傳 `null`（除取消例外會重新拋出）。

### 6.2 `IPdfEditService` / `PdfSharpEditService`

```csharp
public interface IPdfEditService
{
    Task<IReadOnlyList<PdfPageModel>> LoadPagesAsync(string filePath, CancellationToken cancellationToken = default);
    Task SaveDocumentAsync(IReadOnlyList<PdfPageModel> pages, string outputPath, CancellationToken cancellationToken = default);
    Task MergeFilesAsync(IReadOnlyList<string> inputFilePaths, string outputPath, CancellationToken cancellationToken = default);
    Task ExportSinglePageAsync(PdfPageModel pageModel, string outputPath, CancellationToken cancellationToken = default);
}
```

實作重點：

- **載入**：`PdfReader.Open(filePath, PdfDocumentOpenMode.Import)` 建立 `PdfPageModel`，記錄來源檔路徑、0-based 頁碼與頁面點尺寸（預設 A4 595×842 pt）。
- **儲存**：在 `Task.Run` 中重建新的 `PdfDocument`，逐頁處理：
  - 空白頁：新增 A4 頁面。
  - 來源頁：以來源快取（同一來源文件只開啟一次）匯入頁面。
  - 旋轉：`targetPage.Rotate = (targetPage.Rotate + pageModel.RotationDegrees) % 360`。
  - 標註：`DrawAnnotations` 以 `XGraphics.FromPdfPage(..., XGraphicsPdfPageOptions.Append)` 繪製。
- **原子存檔**：先輸出至同資料夾的 `.<檔名>.<GUID>.tmp`，成功後 `File.Move(tempPath, outputPath, overwrite: true)`；失敗會刪除暫存檔並重新拋出。
- **標準註解**：`AppAnnotationMarker` 負責移除／取消本程式註解標記；`PdfiumPdfRenderService` 渲染前自記憶體頁面移除，WinRT 降級路徑改載入移除後的記憶體副本。
- **影像 PDF**：`SaveImagePagesAsync` 供安全塗黑匯出使用；書籤由 `PdfOutlineReader`（PdfPig）讀取。
- **合併**：依序匯入多個輸入 PDF 的所有頁面，同樣使用暫存檔原子替換（`.merge.<GUID>.tmp`）。
- **匯出單頁**：直接呼叫 `SaveDocumentAsync([pageModel], outputPath)`，保留該頁旋轉與標註。
- **字型解析**：`WindowsFontResolver`（實作 PDFsharp `IFontResolver`）依序尋找系統字型目錄的 `kaiu.ttf`、`msjh.ttf`、`NotoSansTC-VF.ttf`、`segoeui.ttf`、`arial.ttf`；粗體使用 `XStyleSimulations.BoldSimulation`。初始化以鎖保護並設定 `GlobalFontSettings.FontResolver`。
- **座標與樣式**：標註位置與尺寸為頁面寬高的正規化比例（0～1），寫入時乘上頁面點尺寸；文字最小 8 pt、最大 72 pt；線寬夾限 0.5～24 pt；顏色以 `ColorHexHelper` 解析為 ARGB，文字、畫筆、矩形、橢圓等再乘上 `Opacity`（Whiteout 固定白色、Highlight 固定 alpha 110）；浮水印依 `Opacity`、`RotationDegrees`、`IsTiled` 與 `WatermarkLayoutHelper` 計算位置與平鋪中心。
- **馬賽克匯出**：使用 `MosaicRegionHelper.ToSourceRect` 將視覺座標轉回原始頁面座標，旋轉頁面時以 `XGraphics` 的平移／反向旋轉補償繪製馬賽克 PNG。
- **可編輯標註內嵌**：啟用可編輯儲存時，`AnnotationStore.SerializeEmbeddedPayload` 將所有頁面標註序列化為 JSON 後以 gzip 壓縮寫入 PDF Catalog 的 `/SimplePdfEditorAnnotations` 串流；PDFsharp 仍負責頁面複製與旋轉等結構操作。

各標註種類的 PDF 寫入方式：

| 標註種類 | PDF 寫入方式 |
| --- | --- |
| `Whiteout` | 白色實心矩形覆蓋。 |
| `Highlight` | 以顏色 ARGB 組成 alpha 110 的半透明實心矩形。 |
| `Text` | 以 `WindowsFontResolver.DefaultFontFamily` 繪製文字於 `(x, y + fontSize)`，支援粗體與 8～72 pt。 |
| `Rectangle` / `Ellipse` | 以 `XPen` 繪製外框（無填色）。 |
| `Mosaic` | 將預先產生的 PNG 馬賽克區塊繪製於對應矩形；頁面旋轉時反向旋轉補償。 |
| `Ink` | 以圓端點／圓接合的 `XPen` 連接正規化筆畫點。 |
| `Image` | 從 `ImageBytes` 建立 `XImage.FromStream` 並繪製於矩形（等比例由 UI 預先計算）。 |
| `Watermark` | 依 `WatermarkLayoutHelper` 計算文字中心、旋轉角度、不透明度與平鋪位置，逐組（或逐格）繪製文字，支援粗體、顏色、位置預設與全頁平鋪。 |

### 6.3 `IPageMosaicService` / `PageMosaicService`

```csharp
public interface IPageMosaicService
{
    Task<byte[]?> CreateMosaicPatchAsync(PdfPageModel page, double normalizedX, double normalizedY,
        double normalizedWidth, double normalizedHeight, double blockSizePoints,
        CancellationToken cancellationToken = default);
}
```

流程：

1. 空白頁回傳 `null`；以 `MosaicRegionHelper.ToSourceRect` 將目前檢視座標換算為原始頁面座標（處理 90／180／270 度旋轉）。
2. 依選取區域比例計算頁面渲染寬度（期望馬賽克區塊長邊約 1000 px，渲染寬度夾限 600～3600 px）。
3. 呼叫 `IPdfRenderService.RenderPageAsync` 取得原始頁面 PNG。
4. 以 WinRT `BitmapDecoder` 解碼為 BGRA8、Premultiplied 像素。
5. 裁切目標區域，依 `pixelWidth / BaseWidthPoints` 換算方格像素大小：`blockSizePoints` 由呼叫端傳入（預設 8.0 PDF pt，工具列選項 4／6／8／12／16／22 pt，夾限 3～28 pt），像素大小夾限 2～256 px。
6. `Task.Run` 執行 `MosaicHelper.PixelateBgra`：將區域切成方格並以每格平均 BGRA 顏色填滿。
7. 依頁面旋轉角度順時針旋轉像素（`RotateClockwiseBgra`），使影像方向與視覺頁面一致。
8. 以 WinRT `BitmapEncoder` 編碼為 PNG 回傳；UI 端存入 `PageAnnotation.ImageBytes` 並可於預覽與 PDF 匯出重複使用。
9. 失敗時記錄日誌；UI 層顯示 `ErrorMosaicFailed` 或 `ErrorMosaicInvalidRegion`。

### 6.3a `IOcrEngine` / `WindowsOcrEngine` 與 `IPdfOcrService` / `PdfOcrService`

- `IOcrEngine`：抽象 OCR 引擎（`MaxImageDimension`、`GetAvailableLanguages`、`RecognizeBgraAsync`），便於未來替換其他離線或原生 OCR 引擎。
- `WindowsOcrEngine`：使用 Windows 11 內建 `Windows.Media.Ocr.OcrEngine`，列舉系統已安裝辨識語言；未指定語言或無對應引擎時使用系統預設引擎，將 BGRA 像素建立 `SoftwareBitmap` 後呼叫 `RecognizeAsync`，結果正規化為 `OcrRecognitionResult`（行級 `OcrTextLine` 與文字）。
- `PdfOcrService`：`RecognizeRegionAsync` 以 `MosaicRegionHelper.ToSourceRect` 將視覺框選轉為原始頁面座標，並以 `OcrImageHelper.CalculateRenderWidth` 依 `OcrEngine.MaxImageDimension` 限制渲染寬度；透過 `IPdfRenderService.RenderPageBgraAsync`（失敗時降級 `RenderPageAsync` + `BitmapDecoder`）取得頁面影像，於 `Task.Run` 以 `OcrImageHelper.CropAndOrientBgra` 裁切並依頁面旋轉角度轉正，再交由引擎辨識。`RecognizePageAsync` 為整頁區域（0,0,1,1）；`RecognizeDocumentAsync` 逐頁辨識並回報 `IProgress<OcrProgressInfo>`、支援 `CancellationToken`。
- `OcrTextFormattingHelper`：`NormalizeLineText` 移除 Windows OCR 在 CJK／全形字元相鄰間插入的多餘空白並保留英文與數字間距；`CombineDocumentPages` 以頁碼標頭合併整份文件結果。
- `MainWindow.Ocr.cs`：處理區域拖曳框選（`InteractionMode.RunningOcr`）、目前頁面與整份文件 OCR 流程、進度取消 `ContentDialog` 及結果視窗（語言下拉、重新辨識、複製全部、匯出 UTF-8 `.txt`）；設定頁 OCR 語言保存於 `UserSettings.OcrLanguageTag`。

### 6.4 `ISettingsService` / `SettingsService`

- 設定檔路徑：`%AppData%\Com.Mark.SimplePdfEditor\settings.json`（`Environment.SpecialFolder.ApplicationData`）。
- 使用 `System.Text.Json`、`WriteIndented = true` 序列化。
- 檔案不存在或讀取／解析失敗時記錄警告並回傳 `new UserSettings()`；寫入失敗記錄錯誤但不使應用程式崩潰。
- 建構子提供可指定檔案路徑的多載，供單元測試隔離使用。

### 6.5 `IFileAssociationService` / `WindowsFileAssociationService`

| 成員 | 行為 |
| --- | --- |
| `IsPdfAssociated()` | 檢查 `HKCU\Software\Classes\<ProgId>\shell\open\command` 是否存在且包含目前執行檔路徑，同時 `.pdf\OpenWithProgids` 含 `ProgId`。 |
| `RegisterPdfAssociation()` | 寫入 ProgID（`Com.Mark.SimplePdfEditor.Document`）、`DefaultIcon`、`shell\open\command`（`"exe" "%1"`）、`.pdf\OpenWithProgids`、`Applications\<exe>\shell\open\command`、`Software\Com.Mark.SimplePdfEditor\Capabilities`（`ApplicationName`、`ApplicationDescription`、`FileAssociations\.pdf`）與 `RegisteredApplications` 登錄，最後呼叫 `SHChangeNotify` 通知 Shell。 |
| `UnregisterPdfAssociation()` | 刪除上述機碼與值並通知 Shell。 |
| `OpenWindowsDefaultAppsSettings()` | 以 `UseShellExecute = true` 啟動 `ms-settings:defaultapps`。 |

設計限制：Windows 11 的 `UserChoice` 受雜湊保護，程式不直接修改預設開啟程式；改以標準 `RegisteredApplications`／`Capabilities` 讓應用程式出現在系統預設清單，並引導使用者到系統設定完成切換。所有寫入皆在 `HKCU`，不需系統管理員權限。

### 6.6 `IResourceService` / `ResourceService`

- 包裝 WinUI `Microsoft.Windows.ApplicationModel.Resources.ResourceLoader`。
- `GetString(key)`：找不到或例外時退回傳回 key 本身（便於除錯與避免崩潰）。
- `Format(key, args)`：以目前文化特性格式化字串。
- 建構子若無法建立 `ResourceLoader` 會記錄警告並允許後續退回 key。

### 6.7 `UndoRedoManager`

- 以 `Stack<DocumentSnapshot>` 儲存 undo／redo 狀態，預設歷史深度 50。
- `Record(beforeState)`：推入 undo 堆疊並清空 redo 堆疊；超過上限時保留最新 N 筆。
- `Undo(currentState)`／`Redo(currentState)`：交換目前狀態與堆疊頂端快照。
- `DocumentSnapshot` 採頁級 Copy-on-Write：僅複製異動頁面與標註，其餘頁面共用不可變參考；`Undo`／`Redo` 僅更新受影響頁面，不重建整份文件，降低記憶體與閃爍。

### 6.8 `DocumentTabViewModel`

- 封裝單一分頁：`FilePath`、`IsDirty`、`SelectedPageIndex`、`ZoomFactor`、`Pages`（`ObservableCollection<PageThumbnailViewModel>`）。
- 提供頁面操作：`RotateCurrentPage`、`InsertBlankPageAfterCurrent`、`DeleteCurrentPage`、`MoveCurrentPage`；每個操作先呼叫 `RecordHistory()` 再修改模型與標記未儲存。
- 提供標註操作：`AddAnnotationToPage`、`RemoveAnnotationFromPage`、`UpdateAnnotationOnPage`、`ClearCurrentPageAnnotations`、`AddWatermark(WatermarkOptions)`、`UpdateWatermark(...)`（支援同組跨頁同步更新與單一 Undo）、`RemoveWatermarkGroup(...)`、`AddPageNumbers`。
- `Undo()`／`Redo()` 以快照還原頁面狀態；`MarkSaved` 重新載入頁面並清空歷史與 `IsDirty`。
- 所有修改完成後通知 `CanUndo`、`CanRedo`、頁數與導覽狀態相關屬性。

### 6.10 `IAnnotationStore` / `AnnotationStore`

- 儲存格式：`SidecarDocument`（版本、PDF 長度、每頁標註清單），JSON 枚舉以字串序列化。
- 內嵌標註：`PdfSharpEditService` 儲存時呼叫 `AnnotationStore.SerializeEmbeddedPayload`，以 gzip 壓縮 JSON 寫入 PDF Catalog 的 `/SimplePdfEditorAnnotations` 二進位串流；`ApplyToPagesAsync` 讀取時先嘗試內嵌資料，找不到才退回 `<檔名>.annotations.json` 旁檔。
- 舊版旁檔相容：版本、頁數需相符，且 `PdfLength` 大於 0 時需與目前 PDF 長度一致，否則視為過期忽略；`SaveAsync` 仍可寫出舊格式旁檔。
- `IPdfPasswordStore` 提供密碼供 PDFsharp 開啟加密文件。

### 6.11 `IPageExportService` / `PageExportService`

- `ExportPageImageAsync`：以扁平化暫存 PDF 渲染指定頁面為 PNG（預設 1800 px）或轉為 JPG 後輸出；`MainViewModel` 提供可指定 `PdfPageModel` 的匯出入口，供檔案選單與頁面右鍵選單共用。
- `RenderPrintPagesAsync`：以扁平化暫存 PDF 渲染指定頁面（預設寬度 1600 px）回傳 PNG 清單供 `WinUiPrintHelper` 使用。
- `CreatePrintPdfAsync`／`PrintAsync`：保留作為扁平化暫存 PDF 與外部列印後備路徑。
- `CleanupStaleTempDirectories`：啟動時清理過期的暫存輸出目錄。

### 6.12 `IPdfPasswordStore` / `PdfPasswordStore` 與 `IDialogService` / `WinUiDialogService`

- `PdfPasswordStore`：以 `ConcurrentDictionary`（忽略大小寫）暫存已解鎖檔案密碼；關閉分頁時清除，不寫入磁碟或設定檔。
- `WinUiDialogService` 提供 `PromptPdfPasswordAsync` 密碼輸入對話框（使用 `PasswordBox`，區分首次輸入與密碼錯誤提示）與 `PickSaveTextExportFileAsync`（依 `TextExportFormat` 提供 `.txt`／`.md`／`.html` 儲存對話框）等 UI 抽象，避免 ViewModel 直接建立控制項。

### 6.13 其他服務

- `PdfiumNative`：PDFium 函式 P/Invoke 宣告與結構定義；`PdfiumLibrary` 負責原生函式庫解析、初始化與文件快取。
- `WindowsFontResolver`：執行緒安全鎖保護，依序解析系統字型（無襯線中文字型優先），支援粗體模擬。
- `WinUiPrintHelper`：以 `PrintManagerInterop` 取得視窗 `PrintManager`，將頁面影像包成 `UIElement` 交由 `PrintDocument` 列印，並開啟 `ShowPrintUIForWindowAsync`。

### 6.14 `IDocumentTextExportService` / `DocumentTextExportService`

- `PrepareAsync`：接受目前文件頁面清單、選取的 0-based 頁面索引、文件標題與 `TextExportFormat`，依頁序排序並去除重複索引；逐頁呼叫 `IPdfTextService.GetPageTextAsync` 擷取 PDF 文字層，略過空白頁與無文字頁面，再以 `DocumentTextFormatter` 產生內容。回傳 `PreparedTextExport`（格式、內容、選取頁數、實際匯出頁數與 `HasText`）。
- `WriteAsync`：僅接受 `HasText` 的內容；TXT 以 UTF-8 含 BOM 寫入，Markdown／HTML 以 UTF-8 無 BOM 寫入，並透過 `File.WriteAllTextAsync` 非同步輸出。沒有文字時不寫檔，由 `MainViewModel` 顯示提示。
- `DocumentTextFormatter`：純格式化工具。TXT 加上文件標題與 `===== 第 N 頁 =====` 分隔；Markdown 以 `#`／`##` 產生標題、跳脫 Markdown 特殊字元並以兩個空白保留硬換行；HTML 產生完整 HTML5 文件（`lang="zh-Hant"`、UTF-8、內嵌可適應深色模式的 CSS、`white-space: pre-wrap`）並以 `WebUtility.HtmlEncode` 跳脫標題與內容，不引用外部資源。
- `PageRangeParser`：解析自訂頁碼（支援半形／全形逗號、頓號、分號與連字號區間），驗證頁碼介於 `1..pageCount`、區間不可顛倒，回傳排序且去重的頁碼清單。
- UI 流程：`MainWindow.TextExport.cs` 顯示格式／範圍對話框並驗證；由頁面右鍵選單開啟時以右鍵頁面作為預設「目前頁面」，仍可改選全部或自訂頁碼。`MainViewModel.ExportDocumentTextAsync` 先準備內容，確認有文字後才呼叫儲存對話框與寫入，避免沒有文字時建立空檔。

### 6.15 可靠性元件

- `FileLoggerProvider`：正式版的檔案紀錄（每日一檔、保留 7 天）。
- `IRecoveryStore` / `RecoveryStore` 與 `MainViewModel.Recovery.cs`：有未儲存文件時寫入 `recovery.json`；以 `SourceFileStamp` 確認來源未變動才套用。
- `MainViewModel.Operations.cs`：可取消作業的忙碌狀態與 `IProgress<OperationProgress>` 回報。
- `ByteBudgetLruCache<T>`：PDFium 點陣快取，同時限制張數與總位元組（`RenderCacheMaxMegabytes`）。

### 6.9 輔助元件（`Helpers/`）

| 類別 | 職責 |
| --- | --- |
| `AnnotationLayoutHelper` | 文字字級縮放與貼合外框計算、文字換行寬度估算、所需高度計算、圖片等比例置中範圍計算。 |
| `AnnotationStyleFeatures` / `AnnotationStyleResolver` | 依目前工具模式或選取標註種類，解析樣式列應顯示的選項（Color／Font／Bold／Stroke）。 |
| `ColorPalette` / `PaletteColor` | 20 色色盤定義（資源鍵與 ARGB Hex）。 |
| `ColorHexHelper` | 解析 `#AARRGGBB`／`#RRGGBB` 色碼為 ARGB 並轉為 WinUI `Color`，無效時使用預設值。 |
| `MosaicRegionHelper` | 視覺座標與原始頁面座標在 0／90／180／270 度旋轉下的換算與夾限。 |
| `MosaicHelper` | 方塊平均色馬賽克（BGRA）與像素順時針旋轉。 |
| `BitmapHelper` | 位元組轉 `BitmapImage`、讀取圖片像素尺寸、BGRA 轉 `WriteableBitmap`。 |
| `ThemeManager` | 十款主題色彩調色盤，獨立套用顯示模式與顏色主題至視覺根元素動態資源。 |
| `WindowStateHelper` | 取得 `AppWindow`、設定圖示、依 `DisplayArea.WorkArea` 還原與保存視窗狀態。 |
| `NativeFileDialogHelper` | 以 Win32 `comdlg32.dll` 的 `GetOpenFileNameW` 實作圖片選取對話框並記憶上次資料夾。 |
| `NativeCursorHelper` | 建立並快取 WinUI 3 系統內建搬移游標（`InputSystemCursor.Create(InputSystemCursorShape.SizeAll)`），於平移期間套用至 `CursorGrid`（`ProtectedCursor`）。 |
| `WatermarkLayoutHelper` | 浮水印字級（16–96 pt）、不透明度、旋轉角度夾限，位置預設邊界與全頁平鋪中心計算。 |
| `RenderScaleHelper` / `PageBrowserZoomHelper` | 螢幕 DPI 縮放與頁面瀏覽縮圖縮放（50%～250%）、縮圖渲染寬度分桶計算。 |
| `ViewportZoomAnchorCalculator` | `Ctrl` + 滾輪縮放的指標錨點與目標捲動位移換算。 |
| `PdfTextSearchHelper` | 跨頁搜尋結果比對、前後跳轉與文字命中範圍計算。 |
| `PdfTextSelectionHelper` | 直接選取文字：旋轉座標命中、視覺行聚類與多欄分段排序、異常字元框過濾、雙擊選字擴展、文字擷取與反白矩形合併。 |
| `PdfCharBoxNormalizer` | PDFium 字元框正規化：依基線原點與 em 字身修正異常 CJK／全形字元框，支援 0°／90°／180°／270°，避免反白左側溢位或右側擴張。 |
| `InteractionStateMachine` | 頁面互動狀態（平移、拖曳、框選等）轉換管理。 |
| `WinUiPrintHelper` | 以 WinUI 3 `PrintManager`／`PrintDocument` 開啟系統列印介面並輸出頁面影像。 |
| `OcrImageHelper` | 依 OCR 引擎上限計算渲染寬度、裁切並依頁面旋轉角度轉正 BGRA 影像。 |
| `OcrTextFormattingHelper` | 正規化 CJK／全形相鄰多餘空白，合併整份文件 OCR 結果並加上頁碼標頭。 |
| `DocumentTextFormatter` | 將文件標題與各頁文字格式化為 TXT／Markdown／HTML，處理換行、頁碼標題與 Markdown／HTML 跳脫。 |
| `PageRangeParser` | 解析與驗證自訂頁碼範圍（單頁、區間、混合清單），回傳排序去重後的頁碼。 |

## 7. 狀態管理與資料流

```mermaid
flowchart LR
    UI[MainWindow.xaml.cs] -- 命令呼叫 --> VM[MainViewModel / DocumentTabViewModel]
    VM -- PropertyChanged --> UI
    UI -- 建立/更新 --> Hosts[PageViewHost 清單<br/>PageImage + OverlayCanvas]
    Hosts -- 可見範圍 --> Render[RenderVisiblePagesAsync]
    Render -- RenderPageAsync --> Img[PageImage]
    Hosts -- 標註模型 --> Overlay[RenderAnnotationOverlayAsync]
    Overlay -- Canvas 元素 --> Canvas[OverlayCanvas]
    Canvas -- 指標事件 --> UI
    UI -- 修改模型 --> VM
    VM -- 快照 --> Undo[UndoRedoManager]
```

- `MainViewModel` 持有 `Documents` 集合與 `ActiveDocument`；`ActiveDocument` 變更時，`MainWindow` 重新訂閱屬性變更事件並重建頁面容器。
- `DocumentTabViewModel.Pages` 為 `PageThumbnailViewModel` 集合，每個項目持有 `PdfPageModel`；縮圖影像由 `ThumbnailImage` 綁定。
- **畫布結構**：每個頁面為一個 `PageViewHost`，包含 `Border` 容器、`Grid`（`PageImage` + `OverlayCanvas`）。頁面重疊層（標註、選取框、控制點）由 `RenderAnnotationOverlayAsync` 依模型重建於 `OverlayCanvas`。
- **虛擬化**：`_pageHosts` 為所有頁面的輕量容器；只有目前可視頁與上下一個視窗高度的緩衝頁會被渲染，`ViewChanged` 與尺寸變更時重新計算。
- **圖片快取**：`_annotationImageCache`（`Dictionary<Guid, BitmapImage>`）依標註 Id 快取已解碼圖片與馬賽克影像，避免拖曳重繪時重複解碼造成閃爍。
- **檢視模式**：`MainViewModel.ViewMode`（`DocumentViewMode.Standard`／`PageBrowser`）控制 `PageScrollViewer`、`PageBrowserPanel` 與側邊欄顯示；頁面瀏覽的 `GridView` 與左側縮圖共用 `DocumentTabViewModel.Pages`，雙擊縮圖設定目前頁面後切回標準模式。
- **UI 啟用狀態**：`UpdateUiState()` 依目前文件、檢視模式與頁面狀態同步選單、工具列、分頁、縮圖與狀態列控制項；`UpdateToolToggleState()` 同步工具切換按鈕、主工具列標註屬性容器可見性與提示文字。

## 8. 執行緒模型與非同步設計

- **UI 執行緒**：所有 XAML 控制項建立、變更與對話框顯示皆在 UI 執行緒；`IProgress` 未使用，狀態更新透過 `PropertyChanged` 與 `DispatcherQueue.TryEnqueue`。
- **背景工作**：
  - `PdfSharpEditService` 的載入、儲存、合併、匯出與 `PdfSharpEditService.DrawAnnotations` 以 `Task.Run` 執行，回呼介面皆為 `async` 並傳遞 `CancellationToken`。
  - `PageMosaicService` 的馬賽克方格運算以 `Task.Run` 執行；WinRT 解碼／編碼使用 `.AsTask(cancellationToken)`。
  - `PdfOcrService` 的影像裁切與轉正以 `Task.Run` 執行；OCR 辨識與整份文件批次迴圈支援 `CancellationToken`，WinRT 呼叫以 `.AsTask(cancellationToken)` 取消。
  - 函式庫層非同步呼叫使用 `ConfigureAwait(false)`；UI 層事件處理不使用。
- **取消機制**：
  - `MainWindow` 以文件層級 `_pageRenderCts` 與 `_thumbnailRenderCts` 管理渲染取消；僅在重建頁面／縮放時取消舊渲染，避免 `ViewChanged`／`SizeChanged` 誤取消可視頁渲染。
  - 頁面渲染狀態（`RenderingRasterWidth`、`RenderingRotation`、`IsRendering`）避免同一目標重複進入渲染。
- **並行快取**：`WinRtPdfRenderService` 影像快取由 `_cacheLock` 保護，文件快取使用 `ConcurrentDictionary` 與載入訊號量。

## 9. 建置、版本與封裝設定

### 9.1 `Directory.Build.props`

- `TargetFramework`：`net10.0-windows10.0.22000.0`
- `TargetPlatformMinVersion`：`10.0.22000.0`
- `Nullable`：`enable`、`ImplicitUsings`：`enable`、`TreatWarningsAsErrors`：`true`
- `Platforms` / `PlatformTarget` / `RuntimeIdentifiers`：`x64;ARM64` / 依平台為 `x64` 或 `arm64` / `win-x64;win-arm64`
- `Version`：`1.15.0`、`AssemblyVersion`：`1.15.0.0`、`FileVersion`：`1.15.0.0`
- `Company`：`Mark`、`Product`：`簡單PDF編輯器`、`Copyright`：`Copyright © 2026 Mark`

### 9.2 應用程式專案設定（`SimplePdfEditor.csproj`）

- `OutputType`：`WinExe`、`AssemblyName`：`SimplePdfEditor`、`RootNamespace`：`Com.Mark.SimplePdfEditor`
- `UseWinUI`：`true`、`EnableMsixTooling`：`false`、`WindowsPackageType`：`None`、`WindowsAppSDKSelfContained`：`false`
- `DefaultLanguage`：`zh-Hant`、`ApplicationIcon`：`Assets\AppIcon.ico`、`ApplicationManifest`：`app.manifest`
- 輸出複製項目：`Assets\AppIcon.ico`、`Assets\AppIcon.png`、`appsettings.json`。
- `IncludeWinUIResourcesInPublish`：非自包含發佈時補齊 `SimplePdfEditor.pri` 與 `**\*.xbf`，避免遺漏 WinUI 資源而啟動失敗。

### 9.3 常用指令

```powershell
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=ARM64
dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64
dotnet format SimplePdfEditor.sln --verify-no-changes

# 僅在明確需要時發佈（非自包含 zip，需自備 .NET 10 Runtime 與 Windows App Runtime 1.8）
dotnet publish src/SimplePdfEditor/SimplePdfEditor.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained false -p:WindowsAppSDKSelfContained=false -p:WindowsPackageType=None
dotnet publish src/SimplePdfEditor/SimplePdfEditor.csproj -c Release -r win-arm64 -p:Platform=ARM64 --self-contained false -p:WindowsAppSDKSelfContained=false -p:WindowsPackageType=None
```

## 10. 測試架構

測試專案 `tests/SimplePdfEditor.Tests` 使用 xUnit，透過 `ProjectReference` 參照主專案。因測試 host 與 WinUI 相容性考量，測試專案不啟用 `UseWinUI`，並設定 `WindowsAppSDKSelfContained=false`。

| 測試檔 | 涵蓋範圍 |
| --- | --- |
| `AnnotationLayoutHelperTests.cs` | 字級等比縮放與邊界夾限、圖片等比例置中、字級貼合外框（含長文字換行）、粗體高度估算、無效圖片尺寸退回置中預設。 |
| `DocumentWorkflowTests.cs` | 頁面旋轉／插入／刪除／移動與 Undo/Redo、PDF 儲存／合併／匯出輸出有效性、設定檔存取、各標註與浮水印／頁碼寫入、色碼解析、標註再編輯與歷史紀錄。 |
| `EditorEnhancementTests.cs` | 20 色色盤唯一性與有效性、樣式規則矩陣（工具模式與選取標註）、旋轉座標往返換算、馬賽克核心（均勻影像、方格平均色、旋轉）、馬賽克標註複製與 Undo/Redo 保留影像位元組、含馬賽克標註的 PDF 匯出。 |
| `OptimizationAndEnhancementTests.cs` | Copy-on-Write 快照共用、內嵌標註序列化往返、密碼暫存、文字搜尋與頁碼範圍等最佳化行為。 |
| `WatermarkAndMosaicTests.cs` | 浮水印版面／平鋪／屬性夾限、浮水印再編輯與群組同步／刪除、Undo/Redo、PDF 匯出、馬賽克方格強度設定與重算。 |
| `PageBrowserZoomTests.cs` | 頁面瀏覽縮放夾限、重設為 100%、縮圖尺寸與渲染寬度分桶、指定頁面圖片匯出目標驗證。 |
| `ArchitectureOptimizationTests.cs` | 互動狀態機、渲染縮放與結構重構後的核心邏輯測試。 |
| `PdfOcrTests.cs` | OCR 文字正規化、影像裁切與旋轉、`PdfOcrService` 區域／整頁流程、`InteractionStateMachine` OCR 狀態轉換。 |
| `PageRangeParserTests.cs` | 自訂頁碼範圍解析：單頁、區間、混合清單、全形分隔符、重複排序，以及空白、顛倒區間、超界與非數字等無效輸入。 |
| `DocumentTextFormatterTests.cs` | TXT／Markdown／HTML 格式化：標題與實際頁碼、換行保留、空白頁略過、Markdown 跳脫與硬換行、HTML 跳脫與完整文件結構。 |
| `DocumentTextExportServiceTests.cs` | 選取頁面排序與實際頁碼、空白頁與無文字處理、預設標題、UTF-8 BOM 規則與無內容不寫檔。 |

執行：`dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64`。

## 11. 效能與可靠性設計

- **延遲渲染與 LRU 快取**：只渲染可視頁與緩衝頁；渲染影像依檔案／頁碼／寬度快取，淘汰最久未使用項目。
- **首次顯示最佳化**：開啟文件時優先渲染可視頁，再於背景渲染側邊欄縮圖，避免縮圖與主頁競爭相同 `PdfDocument`。
- **縮放錨點**：`Ctrl` + 滾輪縮放前擷取游標所在頁面與正規化座標，完成版面更新後換算目標捲動位移，維持游標所指內容不偏移。
- **原子存檔**：所有 PDF 寫入皆先寫暫存檔再替換，並在失敗時清理暫存檔。
- **取消與生命週期**：渲染使用 `CancellationTokenSource`；切換分頁／重建頁面會取消舊工作；避免在 UI 執行緒執行 PDF 解析與馬賽克運算。
- **影像快取與減少重繪**：以標註 Id 快取 `BitmapImage`；拖曳完成且選取框已存在時僅更新模型與選取框，不重建整個重疊層。
- **錯誤處理**：服務層記錄日誌並依情況回傳 `null`／預設值或重新拋出；UI 層以 `InfoBar` 或 `ContentDialog` 呈現錯誤訊息，不吞例外。

## 12. 安全性與隱私

- 無網路功能、無遙測、無自動更新。
- 使用者設定僅寫入 `%AppData%\Com.Mark.SimplePdfEditor\settings.json`。
- 受密碼保護 PDF 的密碼僅暫存於記憶體（`PdfPasswordStore`），關閉分頁即清除，不寫入磁碟或日誌。
- 檔案關聯僅寫入 `HKCU`；不修改 `UserChoice` 保護雜湊。
- 日誌僅於 `DEBUG` 輸出至 `Debug`，不記錄檔案內容或敏感資料。
- 詳細說明見 [SECURITY.md](../SECURITY.md) 與 [PRIVACY.md](PRIVACY.md)。

## 13. 擴充點與未來方向

- **替換渲染引擎**：實作 `IPdfRenderService` 並於 `App.xaml.cs` 更換註冊即可，無須修改 ViewModel 或 UI（目前 PDFium 為主、WinRT 為降級）。
- **替換編輯引擎**：實作 `IPdfEditService` 可改用其他 PDF 函式庫或保留原始文字結構的編輯方式。
- **新增標註種類**：擴充 `AnnotationKind`、`EditorToolMode`、`AnnotationStyleResolver`、`MainWindow.Annotations` 重疊層繪製與 `PdfSharpEditService.DrawAnnotations`。
- **更多浮水印樣式**：擴充 `WatermarkOptions` 與 `WatermarkLayoutHelper`（例如字型家族、外框或圖片浮水印）。
- **更多語言與無障礙**：擴充 `Strings/` 資源與 `AutomationProperties`。
- **擴充 OCR 引擎**：實作 `IOcrEngine` 並更換 DI 註冊即可改用其他離線或原生 OCR 引擎（目前以 Windows 11 內建 OCR 實作）。
- **表單填寫與原生文字選取**：目前以框選區域複製文字為主，可再擴充任意範圍文字選取與表單互動。

## 14. 相關文件

- [使用指南](USER_GUIDE.md)
- [系統設計文件](DESIGN.md)
- [開發紀錄](DEV_LOG.md)
- [隱私權政策](PRIVACY.md)
- [貢獻指南](../CONTRIBUTING.md)
- [安全性政策](../SECURITY.md)
