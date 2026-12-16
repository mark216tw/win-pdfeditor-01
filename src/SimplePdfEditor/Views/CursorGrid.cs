using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace Com.Mark.SimplePdfEditor.Views;

/// <summary>
/// 公開 <see cref="UIElement.ProtectedCursor"/> 的 <see cref="Grid"/>，供平移拖曳等互動透過 WinUI 3 原生游標管線即時切換游標。
/// </summary>
public sealed class CursorGrid : Grid
{
    public InputCursor? Cursor
    {
        get => ProtectedCursor;
        set => ProtectedCursor = value;
    }
}
