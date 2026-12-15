using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class ThemeManager
{
    public sealed record ColorThemePalette(
        string Key,
        string DisplayName,
        Color LightSurface,
        Color LightSidebar,
        Color LightCanvas,
        Color LightAccent,
        Color DarkSurface,
        Color DarkSidebar,
        Color DarkCanvas,
        Color DarkAccent);

    public static IReadOnlyList<ColorThemePalette> Palettes { get; } =
    [
        new(
            "EyeCare",
            "黃色護眼",
            Color.FromArgb(255, 250, 246, 232),
            Color.FromArgb(255, 243, 237, 216),
            Color.FromArgb(255, 233, 226, 204),
            Color.FromArgb(255, 166, 114, 24),
            Color.FromArgb(255, 34, 31, 24),
            Color.FromArgb(255, 42, 38, 29),
            Color.FromArgb(255, 24, 22, 17),
            Color.FromArgb(255, 229, 176, 76)),
        new(
            "ClassicBlue",
            "經典藍",
            Color.FromArgb(255, 247, 249, 252),
            Color.FromArgb(255, 238, 243, 250),
            Color.FromArgb(255, 224, 232, 242),
            Color.FromArgb(255, 25, 103, 210),
            Color.FromArgb(255, 26, 31, 39),
            Color.FromArgb(255, 32, 38, 48),
            Color.FromArgb(255, 18, 22, 28),
            Color.FromArgb(255, 100, 168, 255)),
        new(
            "ForestGreen",
            "森林綠",
            Color.FromArgb(255, 244, 249, 245),
            Color.FromArgb(255, 233, 243, 236),
            Color.FromArgb(255, 218, 232, 222),
            Color.FromArgb(255, 34, 122, 72),
            Color.FromArgb(255, 24, 33, 28),
            Color.FromArgb(255, 30, 41, 35),
            Color.FromArgb(255, 17, 24, 20),
            Color.FromArgb(255, 92, 198, 134)),
        new(
            "TwilightPurple",
            "暮色紫",
            Color.FromArgb(255, 249, 247, 253),
            Color.FromArgb(255, 241, 236, 250),
            Color.FromArgb(255, 228, 221, 242),
            Color.FromArgb(255, 114, 68, 186),
            Color.FromArgb(255, 31, 26, 40),
            Color.FromArgb(255, 39, 33, 50),
            Color.FromArgb(255, 22, 18, 29),
            Color.FromArgb(255, 176, 136, 245)),
        new(
            "NeutralGray",
            "中性灰",
            Color.FromArgb(255, 247, 248, 250),
            Color.FromArgb(255, 240, 242, 245),
            Color.FromArgb(255, 227, 230, 236),
            Color.FromArgb(255, 86, 96, 110),
            Color.FromArgb(255, 30, 32, 37),
            Color.FromArgb(255, 37, 40, 47),
            Color.FromArgb(255, 22, 24, 29),
            Color.FromArgb(255, 156, 168, 184))
    ];

    public static void ApplyColorTheme(FrameworkElement root, string themeKey, string themeMode)
    {
        var palette = Palettes.FirstOrDefault(p => string.Equals(p.Key, themeKey, StringComparison.OrdinalIgnoreCase))
            ?? Palettes[1];

        var isDark = themeMode switch
        {
            "Dark" => true,
            "Light" => false,
            _ => root.ActualTheme == ElementTheme.Dark
        };

        var surface = isDark ? palette.DarkSurface : palette.LightSurface;
        var sidebar = isDark ? palette.DarkSidebar : palette.LightSidebar;
        var canvas = isDark ? palette.DarkCanvas : palette.LightCanvas;
        var accent = isDark ? palette.DarkAccent : palette.LightAccent;
        var accentSoft = Color.FromArgb(isDark ? (byte)40 : (byte)28, accent.R, accent.G, accent.B);

        root.Resources["AppSurfaceBrush"] = new SolidColorBrush(surface);
        root.Resources["AppSidebarBrush"] = new SolidColorBrush(sidebar);
        root.Resources["AppCanvasBackgroundBrush"] = new SolidColorBrush(canvas);
        root.Resources["AppAccentBrush"] = new SolidColorBrush(accent);
        root.Resources["AppAccentSoftBrush"] = new SolidColorBrush(accentSoft);

        // 切換 RequestedTheme 以觸發視覺樹重新套用更新後的 ThemeResource
        var targetTheme = themeMode switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        var tempTheme = targetTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        root.RequestedTheme = tempTheme;
        root.RequestedTheme = targetTheme;
    }
}
