namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>儲存結果。</summary>
/// <param name="FormFieldsLost">因頁面重新組合，原文件的表單欄位無法保留。</param>
public sealed record PdfSaveResult(bool FormFieldsLost);
