using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Printing;
using Windows.Graphics.Printing;

namespace Com.Mark.SimplePdfEditor.Helpers;

public sealed class WinUiPrintHelper : IDisposable
{
    private readonly IntPtr _windowHandle;
    private readonly PrintManager _printManager;
    private PrintDocument? _printDocument;
    private IPrintDocumentSource? _printDocumentSource;
    private List<UIElement> _printPages = [];
    private string _jobTitle = "SimplePdfEditor";
    private bool _disposed;

    public WinUiPrintHelper(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
        _printManager = PrintManagerInterop.GetForWindow(windowHandle);
        _printManager.PrintTaskRequested += PrintManager_PrintTaskRequested;
    }

    public async Task PrintImagesAsync(string jobTitle, IReadOnlyList<byte[]> pagePngBytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pagePngBytes);
        if (pagePngBytes.Count == 0)
        {
            throw new InvalidOperationException("沒有可列印的頁面。");
        }

        _jobTitle = string.IsNullOrWhiteSpace(jobTitle) ? "SimplePdfEditor" : jobTitle;

        var elements = new List<UIElement>(pagePngBytes.Count);
        foreach (var bytes in pagePngBytes)
        {
            var bitmap = await BitmapHelper.FromBytesAsync(bytes);
            if (bitmap is null)
            {
                continue;
            }

            elements.Add(new Grid
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.White),
                Children =
                {
                    new Image
                    {
                        Source = bitmap,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            });
        }

        if (elements.Count == 0)
        {
            throw new InvalidOperationException("無法解碼列印頁面影像。");
        }

        _printPages = elements;
        EnsurePrintDocument();
        await PrintManagerInterop.ShowPrintUIForWindowAsync(_windowHandle);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _printManager.PrintTaskRequested -= PrintManager_PrintTaskRequested;
        DetachPrintDocument();
        _printPages.Clear();
    }

    private void EnsurePrintDocument()
    {
        DetachPrintDocument();
        _printDocument = new PrintDocument();
        _printDocumentSource = _printDocument.DocumentSource;
        _printDocument.Paginate += PrintDocument_Paginate;
        _printDocument.GetPreviewPage += PrintDocument_GetPreviewPage;
        _printDocument.AddPages += PrintDocument_AddPages;
    }

    private void DetachPrintDocument()
    {
        if (_printDocument is null)
        {
            return;
        }

        _printDocument.Paginate -= PrintDocument_Paginate;
        _printDocument.GetPreviewPage -= PrintDocument_GetPreviewPage;
        _printDocument.AddPages -= PrintDocument_AddPages;
        _printDocument = null;
        _printDocumentSource = null;
    }

    private void PrintManager_PrintTaskRequested(PrintManager sender, PrintTaskRequestedEventArgs args)
    {
        var source = _printDocumentSource;
        if (source is null)
        {
            return;
        }

        args.Request.CreatePrintTask(_jobTitle, sourceRequested =>
        {
            sourceRequested.SetSource(source);
        });
    }

    private void PrintDocument_Paginate(object sender, PaginateEventArgs e)
    {
        _printDocument?.SetPreviewPageCount(_printPages.Count, PreviewPageCountType.Final);
    }

    private void PrintDocument_GetPreviewPage(object sender, GetPreviewPageEventArgs e)
    {
        var index = e.PageNumber - 1;
        if (index >= 0 && index < _printPages.Count)
        {
            _printDocument?.SetPreviewPage(e.PageNumber, _printPages[index]);
        }
    }

    private void PrintDocument_AddPages(object sender, AddPagesEventArgs e)
    {
        if (_printDocument is null)
        {
            return;
        }

        foreach (var page in _printPages)
        {
            _printDocument.AddPage(page);
        }

        _printDocument.AddPagesComplete();
    }
}
