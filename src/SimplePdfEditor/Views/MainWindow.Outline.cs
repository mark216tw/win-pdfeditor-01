using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    private string? _outlineSourcePath;
    private int _outlineVersion;

    private bool IsOutlineTabSelected => SidebarSelector.SelectedItem == OutlineSelectorItem;

    private void SidebarSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        ThumbnailListView.Visibility = ToVisibility(!IsOutlineTabSelected);
        OutlinePanel.Visibility = ToVisibility(IsOutlineTabSelected);
        _ = RefreshOutlineAsync();
    }

    private async Task RefreshOutlineAsync()
    {
        if (!IsOutlineTabSelected)
        {
            return;
        }

        var sourcePath = _viewModel.ActiveDocument?.GetPageModels().FirstOrDefault(p => !p.IsBlankPage)?.SourceFilePath;
        if (string.Equals(sourcePath, _outlineSourcePath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _outlineSourcePath = sourcePath;
        var version = ++_outlineVersion;
        OutlineTreeView.RootNodes.Clear();
        OutlineEmptyText.Visibility = Visibility.Collapsed;

        IReadOnlyList<OutlineItem> items = [];
        if (sourcePath is not null)
        {
            var password = _passwordStore.GetPassword(sourcePath);
            try
            {
                items = await Task.Run(() => PdfOutlineReader.Read(sourcePath, password));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "讀取書籤失敗：{FilePath}", sourcePath);
            }
        }

        if (version != _outlineVersion)
        {
            return;
        }

        foreach (var item in items)
        {
            OutlineTreeView.RootNodes.Add(CreateOutlineNode(item));
        }

        OutlineEmptyText.Visibility = ToVisibility(items.Count == 0);
    }

    private TreeViewNode CreateOutlineNode(OutlineItem item)
    {
        // OutlineItem.ToString() 為書籤標題
        var node = new TreeViewNode { Content = item, IsExpanded = false };
        foreach (var child in item.Children)
        {
            node.Children.Add(CreateOutlineNode(child));
        }

        return node;
    }

    private void OutlineTreeView_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        var doc = _viewModel.ActiveDocument;
        var item = args.InvokedItem is TreeViewNode node ? node.Content as OutlineItem : args.InvokedItem as OutlineItem;
        if (doc is null || item is null)
        {
            return;
        }

        // 頁面可能已重新排序，依來源頁碼找出目前位置
        var pages = doc.GetPageModels();
        for (var i = 0; i < pages.Count; i++)
        {
            if (pages[i].SourcePageIndex == item.PageIndex
                && string.Equals(pages[i].SourceFilePath, _outlineSourcePath, StringComparison.OrdinalIgnoreCase))
            {
                NavigateToPage(i);
                return;
            }
        }
    }
}
