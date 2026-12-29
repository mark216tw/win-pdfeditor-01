namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>以整頁影像組成 PDF 時的單一頁面。</summary>
public sealed record ImagePdfPage(byte[] ImageBytes, double WidthPoints, double HeightPoints);
