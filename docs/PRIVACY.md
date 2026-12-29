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
| 使用者設定 | `%AppData%\Com.Mark.SimplePdfEditor\settings.json` | 視窗位置／大小／最大化狀態、顯示模式、主題色彩、側邊欄狀態、OCR 辨識語言、記憶瀏覽狀態、最近開啟檔案清單 |
| 瀏覽狀態 | `%AppData%\Com.Mark.SimplePdfEditor\browsing-session.json` | 僅於啟用「記憶瀏覽狀態」時寫入，保存頁籤清單、閱讀位置、縮放、檢視模式與標註內容；停用後自動清除 |
| 暫存檔 | 儲存目標所在資料夾的 `.<檔名>.<GUID>.tmp`（或合併時的 `.merge.<GUID>.tmp`）、系統暫存目錄中的匯出／列印暫存檔 | 儲存、合併、匯出圖片或列印時先寫入暫存檔，完成或失敗後會嘗試刪除；啟動時清理過期暫存目錄 |
| 當機復原檔 | `%AppData%\Com.Mark.SimplePdfEditor\recovery.json`（未能復原時另有 `recovery.unrestored.json`） | 有未儲存變更時寫入，含標註內容與來源檔案路徑、大小、時間；全部儲存或正常關閉後刪除 |
| 錯誤紀錄 | `%AppData%\Com.Mark.SimplePdfEditor\logs` | 記錄警告與錯誤，可能包含檔案路徑；不含密碼，保留 7 天，不會上傳 |
| 復原用備份 | `%TEMP%\SimplePdfEditorHistory` | 覆寫仍需供復原使用的 PDF 前建立一份原檔複本（含遮罩下方的原始內容）；關閉分頁或程式時刪除，異常結束時留待下次啟動清除。啟用「記憶瀏覽狀態」時，被瀏覽狀態引用的備份會保留 |
| 可編輯標註 | 儲存後的 PDF 檔內的 `/SimplePdfEditorAnnotations` 中繼資料（舊版相容旁檔 `.annotations.json`） | 僅於啟用「保留可編輯標註」時寫入，用於重新開啟後還原標註；不包含密碼 |
| `.pdf` 檔案關聯 | `HKCU\Software\Classes\...`、`HKCU\Software\RegisteredApplications`、`HKCU\Software\Com.Mark.SimplePdfEditor\Capabilities` | 僅於您主動在設定對話框註冊檔案關聯時寫入，可隨時解除 |

您可以直接刪除 `settings.json` 以重設所有偏好設定。

## 網路與第三方服務

- 本應用程式沒有內嵌瀏覽器、雲端服務或自動更新機制。
- 開啟「Windows 預設應用程式設定」按鈕時，會透過作業系統開啟 `ms-settings:defaultapps` 設定頁面；此為本機系統設定，不涉及本應用程式傳送資料。

## 檔案處理

- 所有 PDF 渲染、編輯、合併、匯出、馬賽克與 OCR 文字辨識皆在您的本機電腦完成；OCR 使用 Windows 11 內建離線引擎，影像不會上傳至任何伺服器。
- 除非您執行儲存、另存新檔、合併或匯出，否則不會寫入您的 PDF 檔案。
- 受密碼保護 PDF 的密碼僅暫存於程式記憶體中，關閉分頁即清除，不會寫入磁碟、設定檔或日誌。

## 聯絡方式

若對本政策有疑問，請透過 GitHub 儲存庫的 Issues 或 Security Advisories 與維護者聯繫（請勿在公開 Issue 張貼敏感檔案內容）。
