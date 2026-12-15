using System.Runtime.InteropServices;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class NativeCursorHelper
{
    private const int ArrowCursorId = 32512;
    private const int SizeAllCursorId = 32644;
    private const uint WmSetCursor = 0x0020;
    private const uint WmMouseMove = 0x0200;
    private const int HtClient = 1;
    private static readonly object Sync = new();
    private static readonly SubclassProc WindowSubclassProc = OnWindowSubclassProc;
    private static readonly EnumWindowsProc EnumChildProc = OnEnumChildWindow;
    private static readonly IntPtr SubclassId = (IntPtr)1;
    private static readonly HashSet<IntPtr> SubclassedWindows = [];
    private static IntPtr _panCursor;
    private static IntPtr _arrowCursor;
    private static IntPtr _rootHwnd;
    private static bool _loadAttempted;
    private static bool _isPanning;

    public static void Attach(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (_rootHwnd != hwnd)
        {
            Detach();
            _rootHwnd = hwnd;
        }

        SubclassWindow(hwnd);
        EnumChildWindows(hwnd, EnumChildProc, IntPtr.Zero);
    }

    public static void Detach()
    {
        if (_rootHwnd == IntPtr.Zero)
        {
            return;
        }

        foreach (var hwnd in SubclassedWindows)
        {
            RemoveWindowSubclass(hwnd, WindowSubclassProc, SubclassId);
        }

        SubclassedWindows.Clear();
        _rootHwnd = IntPtr.Zero;
        _isPanning = false;
    }

    public static void SetPanningCursor(bool panning)
    {
        if (!panning)
        {
            Reset();
            return;
        }

        _isPanning = true;
        if (_rootHwnd != IntPtr.Zero)
        {
            SubclassWindow(_rootHwnd);
            EnumChildWindows(_rootHwnd, EnumChildProc, IntPtr.Zero);
        }

        ApplyPanCursor();
    }

    public static void Reset()
    {
        _isPanning = false;
        var arrow = GetArrowCursor();
        if (arrow != IntPtr.Zero)
        {
            SetCursor(arrow);
        }
    }

    private static bool OnEnumChildWindow(IntPtr hwnd, IntPtr lParam)
    {
        SubclassWindow(hwnd);
        return true;
    }

    private static void SubclassWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !SubclassedWindows.Add(hwnd))
        {
            return;
        }

        if (!SetWindowSubclass(hwnd, WindowSubclassProc, SubclassId, IntPtr.Zero))
        {
            SubclassedWindows.Remove(hwnd);
        }
    }

    private static IntPtr OnWindowSubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        IntPtr uIdSubclass,
        IntPtr dwRefData)
    {
        if (_isPanning && uMsg == WmSetCursor && (lParam.ToInt64() & 0xFFFF) == HtClient)
        {
            ApplyPanCursor();
            return (IntPtr)1;
        }

        var result = DefSubclassProc(hWnd, uMsg, wParam, lParam);
        if (_isPanning && uMsg == WmMouseMove)
        {
            ApplyPanCursor();
        }

        return result;
    }

    private static void ApplyPanCursor()
    {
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

    private static IntPtr GetArrowCursor()
    {
        lock (Sync)
        {
            if (_arrowCursor == IntPtr.Zero)
            {
                _arrowCursor = LoadCursor(IntPtr.Zero, (IntPtr)ArrowCursorId);
            }

            return _arrowCursor;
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

    private delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        IntPtr uIdSubclass,
        IntPtr dwRefData);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        IntPtr uIdSubclass,
        IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        IntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadCursorFromFile(string lpFileName);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadCursor(IntPtr hInstance, IntPtr lpCursorName);

    [DllImport("user32.dll")]
    private static extern IntPtr SetCursor(IntPtr hCursor);
}
