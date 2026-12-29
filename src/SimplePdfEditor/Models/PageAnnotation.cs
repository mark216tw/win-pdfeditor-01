using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PageAnnotation
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public AnnotationKind Kind { get; init; }

    /// <summary>標準化左上角 X 座標（0.0 ~ 1.0）。</summary>
    public double NormalizedX { get; set; }

    /// <summary>標準化左上角 Y 座標（0.0 ~ 1.0）。</summary>
    public double NormalizedY { get; set; }

    /// <summary>標準化寬度（0.0 ~ 1.0）。</summary>
    public double NormalizedWidth { get; set; }

    /// <summary>標準化高度（0.0 ~ 1.0）。</summary>
    public double NormalizedHeight { get; set; }

    public string Text { get; set; } = string.Empty;

    public double FontSize { get; set; } = 14.0;

    /// <summary>是否使用粗體字型。</summary>
    public bool IsBold { get; set; }

    /// <summary>ARGB Hex 顏色碼（例如 #FFD32F2F）。</summary>
    public string ColorHex { get; set; } = "#FF1A1D24";

    /// <summary>筆畫線寬（Point）。</summary>
    public double StrokeThickness { get; set; } = 2.5;

    /// <summary>透明度（0.0 ~ 1.0）。</summary>
    public double Opacity { get; set; } = 1.0;

    /// <summary>旋轉角度（度，主要用於浮水印）。</summary>
    public double RotationDegrees { get; set; } = WatermarkLayoutHelper.DefaultRotationDegrees;

    /// <summary>內容（文字／圖片／線條）隨頁面旋轉的角度（0 / 90 / 180 / 270，順時針）。</summary>
    public int ContentRotation { get; set; }

    /// <summary>是否全頁平鋪重複（主要用於浮水印）。</summary>
    public bool IsTiled { get; set; }

    /// <summary>跨頁批次標註群組識別碼（例如套用至全部頁面的浮水印）。</summary>
    public Guid? GroupId { get; set; }

    /// <summary>馬賽克方格大小（Point，越大方格越粗）。</summary>
    public double MosaicBlockSize { get; set; } = MosaicHelper.DefaultBlockSizePoints;

    /// <summary>手繪畫筆路徑點（標準化座標 0.0 ~ 1.0）。</summary>
    public List<NormalizedPoint> StrokePoints { get; init; } = [];

    /// <summary>圖片／簽名原始檔案位元組（PNG / JPEG）。</summary>
    public byte[]? ImageBytes { get; set; }

    public PageAnnotation Clone(bool newIdentity = false)
    {
        return new PageAnnotation
        {
            Id = newIdentity ? Guid.NewGuid() : Id,
            Kind = Kind,
            NormalizedX = NormalizedX,
            NormalizedY = NormalizedY,
            NormalizedWidth = NormalizedWidth,
            NormalizedHeight = NormalizedHeight,
            Text = Text,
            FontSize = FontSize,
            IsBold = IsBold,
            ColorHex = ColorHex,
            StrokeThickness = StrokeThickness,
            Opacity = Opacity,
            RotationDegrees = RotationDegrees,
            ContentRotation = ContentRotation,
            IsTiled = IsTiled,
            GroupId = GroupId,
            MosaicBlockSize = MosaicBlockSize,
            StrokePoints = [.. StrokePoints],
            ImageBytes = ImageBytes
        };
    }
}
