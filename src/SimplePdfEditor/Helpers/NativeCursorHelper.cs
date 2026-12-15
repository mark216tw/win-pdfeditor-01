using System.Runtime.InteropServices;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class NativeCursorHelper
{
    private const int ArrowCursorId = 32512;
    private const int SizeAllCursorId = 32644;
    private static readonly object Sync = new();
    private static IntPtr _panCursor;
    private static bool _loadAttempted;

    public static void SetPanningCursor(bool panning)
    {
        if (!panning)
        {
            Reset();
            return;
        }

        var cursor = GetPanCursor();
        if (cursor == IntPtr.Zero)
        {
            cursor = LoadCursor(IntPtr.Zero, (IntPtr)SizeAllCursorId);
        }

        if (cursor != IntPtr.Zero)
        {
            SetCursor(cursor);
        }
    }

    public static void Reset()
    {
        var arrow = LoadCursor(IntPtr.Zero, (IntPtr)ArrowCursorId);
        if (arrow != IntPtr.Zero)
        {
            SetCursor(arrow);
        }
    }

    private static IntPtr GetPanCursor()
    {
        lock (Sync)
        {
            if (_loadAttempted)
            {
                return _panCursor;
            }

            _loadAttempted = true;
            var cursorPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Cursors", "PanGrabbing.cur");
            if (File.Exists(cursorPath))
            {
                _panCursor = LoadCursorFromFile(cursorPath);
            }

            return _panCursor;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadCursorFromFile(string lpFileName);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadCursor(IntPtr hInstance, IntPtr lpCursorName);

    [DllImport("user32.dll")]
    private static extern IntPtr SetCursor(IntPtr hCursor);
}
