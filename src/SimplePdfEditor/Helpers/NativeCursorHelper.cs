using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using WinRT;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class NativeCursorHelper
{
    private static readonly Guid InputCursorStaticsInteropIid = new("ac6f5065-90c4-46ce-beb7-05e138e54117");
    private static readonly object Sync = new();
    private static IntPtr _panCursorHandle;
    private static InputCursor? _panCursor;
    private static bool _loadAttempted;

    public static bool HasCustomPanningCursor => _panCursorHandle != IntPtr.Zero;

    public static InputCursor GetPanningCursor()
    {
        lock (Sync)
        {
            if (!_loadAttempted)
            {
                _loadAttempted = true;
                var cursorPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Cursors", "PanGrabbing.cur");
                _panCursor = TryCreateFromCursorFile(cursorPath, out _panCursorHandle);
            }

            return _panCursor ??= InputSystemCursor.Create(InputSystemCursorShape.SizeAll);
        }
    }

    private static InputCursor? TryCreateFromCursorFile(string cursorPath, out IntPtr hCursor)
    {
        hCursor = IntPtr.Zero;
        if (!File.Exists(cursorPath))
        {
            return null;
        }

        hCursor = LoadCursorFromFile(cursorPath);
        if (hCursor == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var cursor = TryCreateFromHCursor(hCursor);
            if (cursor is not null)
            {
                return cursor;
            }
        }
        catch
        {
            // 若 WinRT 互通失敗則退回系統平移游標
        }

        DestroyCursor(hCursor);
        hCursor = IntPtr.Zero;
        return null;
    }

    private static InputCursor? TryCreateFromHCursor(IntPtr hCursor)
    {
        using var factory = ActivationFactory.Get("Microsoft.UI.Input.InputCursor", InputCursorStaticsInteropIid);
        if (factory.ThisPtr == IntPtr.Zero)
        {
            return null;
        }

        var vtable = Marshal.ReadIntPtr(factory.ThisPtr);
        var createFromHCursorPtr = Marshal.ReadIntPtr(vtable, 6 * IntPtr.Size);
        var createFromHCursor = Marshal.GetDelegateForFunctionPointer<CreateFromHCursorDelegate>(createFromHCursorPtr);
        var hr = createFromHCursor(factory.ThisPtr, hCursor, out var cursorAbi);
        if (hr < 0 || cursorAbi == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return MarshalInspectable<InputCursor>.FromAbi(cursorAbi);
        }
        finally
        {
            Marshal.Release(cursorAbi);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateFromHCursorDelegate(IntPtr thisPtr, IntPtr hCursor, out IntPtr result);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadCursorFromFile(string lpFileName);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyCursor(IntPtr hCursor);
}
