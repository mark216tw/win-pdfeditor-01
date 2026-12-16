using Microsoft.UI.Input;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class NativeCursorHelper
{
    private static readonly object Sync = new();
    private static InputCursor? _panCursor;
    private static InputCursor? _iBeamCursor;

    public static InputCursor GetPanningCursor()
    {
        lock (Sync)
        {
            return _panCursor ??= InputSystemCursor.Create(InputSystemCursorShape.SizeAll);
        }
    }

    public static InputCursor GetIBeamCursor()
    {
        lock (Sync)
        {
            return _iBeamCursor ??= InputSystemCursor.Create(InputSystemCursorShape.IBeam);
        }
    }
}
