namespace Com.Mark.SimplePdfEditor.Models;

public sealed class UserSettings
{
    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    public int WindowWidth { get; set; } = 1280;

    public int WindowHeight { get; set; } = 820;

    public bool IsMaximized { get; set; }

    public string ThemeMode { get; set; } = "System";

    /// <summary>主題色彩（Default / EyeCare / ClassicBlue / ForestGreen / TwilightPurple / NeutralGray）。</summary>
    public string ColorTheme { get; set; } = "ClassicBlue";

    public bool IsSidebarOpen { get; set; } = true;

    public List<string> RecentFiles { get; set; } = [];
}
