using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 本程式寫入的標準 PDF 註解都帶有專屬標記。程式內顯示與再次儲存時需要移除這些註解，
/// 因為可編輯標註另外內嵌在文件中，否則同一個標註會重複出現。
/// </summary>
public static class AppAnnotationMarker
{
    /// <summary>PDFium 使用的鍵名（不含斜線）。</summary>
    public const string KeyName = "SPE_Annot";

    public const string Key = "/" + KeyName;

    /// <summary>移除頁面上由本程式寫入的註解，回傳移除數量。</summary>
    public static int Strip(PdfPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var annotations = page.Elements.GetArray("/Annots");
        if (annotations is null)
        {
            return 0;
        }

        var removed = 0;
        for (var i = annotations.Elements.Count - 1; i >= 0; i--)
        {
            if (annotations.Elements.GetDictionary(i)?.Elements.ContainsKey(Key) == true)
            {
                annotations.Elements.RemoveAt(i);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>保留註解外觀但移除標記，使其成為一般註解（合併文件時使用）。</summary>
    public static void Unmark(PdfPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var annotations = page.Elements.GetArray("/Annots");
        if (annotations is null)
        {
            return;
        }

        for (var i = 0; i < annotations.Elements.Count; i++)
        {
            annotations.Elements.GetDictionary(i)?.Elements.Remove(Key);
        }
    }

    /// <summary>取得不含本程式註解的記憶體副本；沒有可移除的註解或無法解析時回傳 null。</summary>
    public static byte[]? TryCreateStrippedCopy(string filePath, string? password)
    {
        try
        {
            using var document = string.IsNullOrEmpty(password)
                ? PdfReader.Open(filePath, PdfDocumentOpenMode.Modify)
                : PdfReader.Open(filePath, password, PdfDocumentOpenMode.Modify);
            var removed = 0;
            foreach (var page in document.Pages)
            {
                removed += Strip(page);
            }

            if (removed == 0)
            {
                return null;
            }

            using var stream = new MemoryStream();
            document.Save(stream, closeStream: false);
            return stream.ToArray();
        }
        catch (Exception)
        {
            // 降級渲染路徑：解析失敗時改用原始檔案顯示
            return null;
        }
    }
}
