using Com.Mark.SimplePdfEditor.Models;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class WindowStateHelper
{
    public const int MinWindowWidth = 960;
    public const int MinWindowHeight = 640;

    public static AppWindow GetAppWindow(Window window)
    {
        var hwnd = WindowNative.GetWindowHandle(window);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        return AppWindow.GetFromWindowId(windowId);
    }

    public static void ConfigureWindowIcon(AppWindow appWindow)
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            appWindow.SetIcon(iconPath);
        }
    }

    public static void RestoreWindowState(AppWindow appWindow, UserSettings settings)
    {
        var width = Math.Max(MinWindowWidth, settings.WindowWidth);
        var height = Math.Max(MinWindowHeight, settings.WindowHeight);

        if (settings.WindowX.HasValue && settings.WindowY.HasValue)
        {
            var requestedRect = new RectInt32(settings.WindowX.Value, settings.WindowY.Value, width, height);
            var displayArea = DisplayArea.GetFromRect(requestedRect, DisplayAreaFallback.Primary);
            var workArea = displayArea.WorkArea;

            var clampedWidth = Math.Min(width, workArea.Width);
            var clampedHeight = Math.Min(height, workArea.Height);
            var clampedX = Math.Clamp(requestedRect.X, workArea.X, workArea.X + Math.Max(0, workArea.Width - clampedWidth));
            var clampedY = Math.Clamp(requestedRect.Y, workArea.Y, workArea.Y + Math.Max(0, workArea.Height - clampedHeight));

            appWindow.MoveAndResize(new RectInt32(clampedX, clampedY, clampedWidth, clampedHeight));
        }
        else
        {
            var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
            var workArea = displayArea.WorkArea;
            var clampedWidth = Math.Min(width, workArea.Width);
            var clampedHeight = Math.Min(height, workArea.Height);
            var centeredX = workArea.X + (workArea.Width - clampedWidth) / 2;
            var centeredY = workArea.Y + (workArea.Height - clampedHeight) / 2;
            appWindow.MoveAndResize(new RectInt32(centeredX, centeredY, clampedWidth, clampedHeight));
        }

        if (settings.IsMaximized && appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
    }

    public static void CaptureWindowState(AppWindow appWindow, UserSettings settings)
    {
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            settings.IsMaximized = presenter.State == OverlappedPresenterState.Maximized;
            if (presenter.State == OverlappedPresenterState.Restored)
            {
                settings.WindowX = appWindow.Position.X;
                settings.WindowY = appWindow.Position.Y;
                settings.WindowWidth = Math.Max(MinWindowWidth, appWindow.Size.Width);
                settings.WindowHeight = Math.Max(MinWindowHeight, appWindow.Size.Height);
            }
        }
    }
}
