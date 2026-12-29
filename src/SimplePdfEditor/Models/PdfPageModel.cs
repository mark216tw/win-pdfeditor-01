namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfPageModel
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>來源 PDF 檔案路徑；空白頁為 null。</summary>
    public string? SourceFilePath { get; init; }

    /// <summary>來源 PDF 的 0-based 頁碼；空白頁為 -1。</summary>
    public int SourcePageIndex { get; init; } = -1;

    public bool IsBlankPage => string.IsNullOrEmpty(SourceFilePath) || SourcePageIndex < 0;

    /// <summary>額外旋轉角度（0 / 90 / 180 / 270）。</summary>
    public int RotationDegrees { get; set; }

    /// <summary>原始頁面寬度（PDF Point，預設 A4 595）。</summary>
    public double BaseWidthPoints { get; init; } = 595.0;

    /// <summary>原始頁面高度（PDF Point，預設 A4 842）。</summary>
    public double BaseHeightPoints { get; init; } = 842.0;

    public List<PageAnnotation> Annotations { get; init; } = [];

    public double EffectiveWidthPoints => RotationDegrees % 180 == 0 ? BaseWidthPoints : BaseHeightPoints;

    public double EffectiveHeightPoints => RotationDegrees % 180 == 0 ? BaseHeightPoints : BaseWidthPoints;

    /// <summary>複製頁面模型並改用另一個來源檔案（頁碼不變）。</summary>
    public PdfPageModel WithSource(string sourceFilePath) =>
        new()
        {
            Id = Id,
            SourceFilePath = sourceFilePath,
            SourcePageIndex = SourcePageIndex,
            RotationDegrees = RotationDegrees,
            BaseWidthPoints = BaseWidthPoints,
            BaseHeightPoints = BaseHeightPoints,
            Annotations = Annotations.Select(a => a.Clone()).ToList()
        };

    public PdfPageModel Clone(bool newIdentity = false)
    {
        return new PdfPageModel
        {
            Id = newIdentity ? Guid.NewGuid() : Id,
            SourceFilePath = SourceFilePath,
            SourcePageIndex = SourcePageIndex,
            RotationDegrees = RotationDegrees,
            BaseWidthPoints = BaseWidthPoints,
            BaseHeightPoints = BaseHeightPoints,
            Annotations = Annotations.Select(a => a.Clone(newIdentity)).ToList()
        };
    }
}
