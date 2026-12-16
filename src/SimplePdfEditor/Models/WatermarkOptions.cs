using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public sealed record WatermarkOptions
{
    public required string Text { get; init; }

    public string ColorHex { get; init; } = "#FF5C6470";

    public double FontSize { get; init; } = WatermarkLayoutHelper.DefaultFontSize;

    public bool IsBold { get; init; }

    public double Opacity { get; init; } = WatermarkLayoutHelper.DefaultOpacity;

    public double RotationDegrees { get; init; } = WatermarkLayoutHelper.DefaultRotationDegrees;

    public bool IsTiled { get; init; }

    public WatermarkPosition Position { get; init; } = WatermarkPosition.Center;

    public bool ApplyToAllPages { get; init; } = true;
}
