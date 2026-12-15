namespace Com.Mark.SimplePdfEditor.Models;

public sealed class UserSettings
{
    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    public int WindowWidth { get; set; } = 1280;

    public int WindowHeight { get; set; } = 820;

    public bool IsMaximized { get; set; }

    public string ThemeMode { get; set; } = "System";

    /// <summary>主題色彩（EyeCare / ClassicBlue / ForestGreen / TwilightPurple / NeutralGray / RosePink / OceanTeal / SunsetOrange / CrimsonRed / CocoaBrown）。</summary>
    public string ColorTheme { get; set; } = "ClassicBlue";

    public bool IsSidebarOpen { get; set; } = true;

    /// <summary>儲存時保留可編輯標註旁檔（.annotations.json），否則將標註扁平化寫入 PDF。</summary>
    public bool PreserveEditableAnnotations { get; set; } = true;

    public List<string> RecentFiles { get; set; } = [];
}
