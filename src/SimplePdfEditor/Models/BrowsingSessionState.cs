using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public sealed class BrowsingSessionState
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public int ActiveTabIndex { get; set; } = -1;

    public DocumentViewMode ViewMode { get; set; } = DocumentViewMode.Standard;

    public double PageBrowserZoomFactor { get; set; } = PageBrowserZoomHelper.DefaultZoom;

    public List<BrowsingSessionTab> Tabs { get; set; } = [];
}
