# 隱私權政策（PRIVACY）

「簡單PDF編輯器（SimplePdfEditor）」以本機優先與隱私為核心設計。

## 我們不收集什麼

- 不收集、上傳或分享任何個人資料。
- 不收集、上傳或分析您開啟、編輯或儲存的 PDF 與圖片內容。
- 不包含遙測、當機回報上傳、廣告、分析工具或帳號系統。
- 應用程式不會主動建立網際網路連線。

## 儲存於您電腦上的資料

| 資料 | 位置 | 用途 |
| --- | --- | --- |
| 使用者設定 | `%AppData%\Com.Mark.SimplePdfEditor\settings.json` | 視窗位置／大小／最大化狀態、顯示模式、主題色彩、側邊欄狀態、最近開啟檔案清單 |
| 暫存檔 | 儲存目標所在資料夾的 `.<檔名>.<GUID>.tmp`（或合併時的 `.merge.<GUID>.tmp`） | 儲存或合併 PDF 時先寫入暫存檔，成功後再原子替換目標檔；失敗時會嘗試刪除 |
| `.pdf` 檔案關聯 | `HKCU\Software\Classes\...`、`HKCU\Software\RegisteredApplications`、`HKCU\Software\Com.Mark.SimplePdfEditor\Capabilities` | 僅於您主動在設定對話框註冊檔案關聯時寫入，可隨時解除 |

您可以直接刪除 `settings.json` 以重設所有偏好設定。

## 網路與第三方服務

- 本應用程式沒有內嵌瀏覽器、雲端服務或自動更新機制。
- 開啟「Windows 預設應用程式設定」按鈕時，會透過作業系統開啟 `ms-settings:defaultapps` 設定頁面；此為本機系統設定，不涉及本應用程式傳送資料。

## 檔案處理

- 所有 PDF 渲染、編輯、合併、匯出與高斯模糊皆在您的本機電腦完成。
- 除非您執行儲存、另存新檔、合併或匯出，否則不會寫入您的 PDF 檔案。

## 聯絡方式

若對本政策有疑問，請透過 GitHub 儲存庫的 Issues 或 Security Advisories 與維護者聯繫（請勿在公開 Issue 張貼敏感檔案內容）。
