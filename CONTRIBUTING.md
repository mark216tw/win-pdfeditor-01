# 貢獻指南（CONTRIBUTING）

感謝您對「簡單PDF編輯器（SimplePdfEditor）」有興趣！本文件說明開發環境、建置測試方式與貢獻流程。

## 開發環境

- Windows 11（Build 22000 以上），x64 或 ARM64（ARM64 可於 x64 主機交叉編譯）
- .NET 10 SDK
- Visual Studio 2022（選用，需支援 WinUI 3）或 VS Code
- Git

## 建置與測試

開發與測試一律使用 `Debug` 設定；除非明確需要，請不要自動建置或發佈 `Release`。

```powershell
# 還原與建置
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=x64

# 執行單元測試
dotnet test SimplePdfEditor.sln -c Debug -p:Platform=x64

# ARM64 建置驗證
dotnet build SimplePdfEditor.sln -c Debug -p:Platform=ARM64

# 程式碼格式檢查
dotnet format SimplePdfEditor.sln --verify-no-changes
```

本專案啟用 `Nullable` 與 `TreatWarningsAsErrors`，編譯警告會被視為錯誤，請勿關閉警告。

## 程式碼規範

- 使用 4 個空白縮排；型別／方法採 `PascalCase`、區域變數／參數採 `camelCase`、私有欄位採 `_camelCase`。
- 命名空間為 `Com.Mark.SimplePdfEditor.*`，一個檔案一個公開型別，檔名與型別同名。
- 非同步方法以 `Async` 結尾；函式庫層使用 `ConfigureAwait(false)`，UI 層不使用。
- 不在 UI 執行緒執行 I/O 或耗時運算；長工作使用 `Task.Run` 或非同步流程。
- MVVM 使用 `CommunityToolkit.Mvvm` 的 `ObservableObject` 與 `partial` 屬性式 `[ObservableProperty]`，不要手寫 `INotifyPropertyChanged`。
- 服務透過 `Microsoft.Extensions.DependencyInjection` 在 `App.xaml.cs` 註冊，View 不要直接 `new` 服務。
- 使用者可見字串放於 `src/SimplePdfEditor/Strings/zh-Hant/Resources.resw`，透過 `x:Uid` 或 `IResourceService` 取得；預設語言為繁體中文。
- 顏色與筆刷定義於 `Styles/Themes/DefaultColors.xaml`，不要在 XAML 寫死色碼；樣式集中於 `Styles/Controls.xaml`。
- 不要引入未在 `Directory.Packages.props` 宣告的套件；套件版本一律集中管理。
- 不要提交 `bin/`、`obj/`、`.vs/`、`*.user`、發佈輸出、憑證或任何密鑰。
- 不要留下 `TODO` 當成已完成功能，也不要保留測試假資料或除錯輸出。

更完整的專案規範請參考 [AGENTS.md](AGENTS.md)。

## 開發流程

1. 先開 Issue 討論需求或錯誤（小型修正可直接發 Pull Request）。
2. 從 `main` 建立功能分支，例如 `feature/gaussian-blur-strength` 或 `fix/rotation-overlay`。
3. 完成變更並新增／更新對應的 xUnit 測試。
4. 執行 `dotnet build`、`dotnet test` 與 `dotnet format --verify-no-changes`，確認全部通過。
5. 更新 `docs/DEV_LOG.md`（記錄目標、變更、問題與解法、待辦）以及必要文件（`README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`）。
6. 功能變更時依規範遞增 `Directory.Build.props` 的版本號。
7. 送出 Pull Request，描述變更內容、驗證方式與相關 Issue。

## Commit 訊息建議

建議採用簡潔的類型前綴，例如：

- `feat: 新增高斯模糊強度調整`
- `fix: 修正旋轉頁面標註位置偏移`
- `docs: 補齊使用指南與架構文件`
- `test: 新增模糊匯出測試`
- `refactor: 重整頁面渲染佇列`

## 文件貢獻

- 介面文字與文件使用繁體中文。
- 文件放於根目錄或 `docs/`，並於 `README.md` 的文件索引加入連結。
- 修改功能時請同步檢查 `docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md` 與 `docs/DESIGN.md` 是否需要更新。

## 授權

送出貢獻即表示您同意您的貢獻以 [MIT License](LICENSE) 授權釋出。
