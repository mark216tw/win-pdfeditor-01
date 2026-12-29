namespace Com.Mark.SimplePdfEditor.Models;

public sealed class AppOptions
{
    public const string SectionName = "AppOptions";

    public string AppName { get; set; } = "簡單PDF編輯器";

    public int MaxRecentFiles { get; set; } = 10;

    public double DefaultZoom { get; set; } = 1.0;

    public double MinZoom { get; set; } = 0.25;

    public double MaxZoom { get; set; } = 4.0;

    public double ZoomStep { get; set; } = 0.15;

    public int RenderCacheCapacity { get; set; } = 24;

    public int RenderCacheMaxMegabytes { get; set; } = 256;
}
