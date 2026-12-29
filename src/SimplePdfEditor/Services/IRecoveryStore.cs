namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>當機復原檔的存取；格式與瀏覽狀態相同，但只在有未儲存文件時存在。</summary>
public interface IRecoveryStore : IBrowsingSessionService
{
    /// <summary>另存目前的復原檔，供未能還原的內容事後追查；回傳複本路徑。</summary>
    string? Preserve();
}
