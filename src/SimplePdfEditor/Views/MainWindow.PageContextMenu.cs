using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    private void PageOverlayCanvas_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not Canvas { Tag: PageViewHost host } canvas)
        {
            return;
        }

        var doc = _viewModel.ActiveDocument;
        if (doc is null || host.PageIndex < 0 || host.PageIndex >= doc.Pages.Count)
        {
            return;
        }

        if ((!_viewModel.IsBrowseMode && !_viewModel.IsSelectTextMode) || IsPageContextMenuBlocked())
        {
            return;
        }

        e.Handled = true;
        TryActivateContextPage(doc, host.PageIndex);
        ShowPageContextMenu(doc, host.PageIndex, canvas, e.GetPosition(canvas), fromPageBrowser: false);
    }

    private void PageBrowserItem_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null
            || !_viewModel.IsPageBrowserMode
            || IsPageContextMenuBlocked()
            || sender is not FrameworkElement { DataContext: PageThumbnailViewModel pageVm })
        {
            return;
        }

        var pageIndex = doc.Pages.IndexOf(pageVm);
        if (pageIndex < 0)
        {
            return;
        }

        e.Handled = true;
        TryActivateContextPage(doc, pageIndex);
        _isUpdatingPageBrowserSelection = true;
        try
        {
            PageBrowserGridView.SelectedIndex = pageIndex;
        }
        finally
        {
            _isUpdatingPageBrowserSelection = false;
        }

        ShowPageContextMenu(doc, pageIndex, PageBrowserGridView, e.GetPosition(PageBrowserGridView), fromPageBrowser: true);
    }

    private bool IsPageContextMenuBlocked() =>
        _viewModel.IsBusy
        || _isMosaicGenerating
        || _interactionState.IsRunningOcr
        || _isDrawing
        || _isPanning
        || _isSelectingText
        || _isDraggingDirectTextSelection
        || _editDragMode != AnnotationEditDragMode.None;

    private bool TryActivateContextPage(DocumentTabViewModel doc, int pageIndex)
    {
        if (!ReferenceEquals(_viewModel.ActiveDocument, doc) || pageIndex < 0 || pageIndex >= doc.Pages.Count)
        {
            return false;
        }

        if (doc.SelectedPageIndex == pageIndex)
        {
            return true;
        }

        _isUpdatingSelectionFromScroll = true;
        try
        {
            doc.SelectedPageIndex = pageIndex;
        }
        finally
        {
            _isUpdatingSelectionFromScroll = false;
        }

        return true;
    }

    private void ShowPageContextMenu(
        DocumentTabViewModel doc,
        int pageIndex,
        FrameworkElement anchor,
        Point position,
        bool fromPageBrowser)
    {
        var flyout = new MenuFlyout();

        MenuFlyoutItem AddItem(string resourceKey, Symbol symbol, Action action, bool isEnabled = true)
        {
            var item = new MenuFlyoutItem
            {
                Text = _resourceService.GetString(resourceKey),
                Icon = new SymbolIcon(symbol),
                IsEnabled = isEnabled
            };
            item.Click += (_, _) => action();
            flyout.Items.Add(item);
            return item;
        }

        if (fromPageBrowser)
        {
            AddItem("PageContextMenuOpenPage", Symbol.OpenFile, () =>
            {
                if (TryActivateContextPage(doc, pageIndex))
                {
                    OpenPageFromBrowser(pageIndex);
                }
            });
            flyout.Items.Add(new MenuFlyoutSeparator());
        }
        else if (HasDirectTextSelection && _directTextSelectionPageIndex == pageIndex)
        {
            AddItem("TextSelectionMenuCopy", Symbol.Copy, () =>
            {
                if (HasDirectTextSelection && _directTextSelectionPageIndex == pageIndex)
                {
                    CopyDirectSelectedText();
                }
            });
            foreach (var (key, symbol, kind) in new[]
            {
                ("TextSelectionMenuHighlight", Symbol.Highlight, AnnotationKind.Highlight),
                ("TextSelectionMenuUnderline", Symbol.Underline, AnnotationKind.Underline),
                ("TextSelectionMenuStrikethrough", Symbol.Remove, AnnotationKind.Strikethrough)
            })
            {
                AddItem(key, symbol, () =>
                {
                    if (HasDirectTextSelection && _directTextSelectionPageIndex == pageIndex)
                    {
                        _ = ApplyTextMarkupAsync(kind);
                    }
                });
            }

            AddItem("TextSelectionMenuClear", Symbol.ClearSelection, () =>
            {
                if (HasDirectTextSelection && _directTextSelectionPageIndex == pageIndex)
                {
                    ClearDirectTextSelection();
                }
            });
            flyout.Items.Add(new MenuFlyoutSeparator());
        }

        AddItem("PageContextMenuCopyText", Symbol.Copy, () =>
        {
            if (TryActivateContextPage(doc, pageIndex))
            {
                _ = CopyPageTextAsync(doc.Pages[pageIndex].Model);
            }
        });

        if (!fromPageBrowser)
        {
            AddItem("PageContextMenuSelectAllText", Symbol.SelectAll, () =>
            {
                if (TryActivateContextPage(doc, pageIndex))
                {
                    _ = SelectAllTextFromPageContextMenuAsync(doc, pageIndex);
                }
            }, isEnabled: !doc.Pages[pageIndex].Model.IsBlankPage);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        AddItem("PageContextMenuRotateLeft", Symbol.Rotate, () =>
        {
            if (TryActivateContextPage(doc, pageIndex))
            {
                doc.RotatePages([pageIndex], -90);
                AfterThumbnailBatchChange();
            }
        });
        AddItem("PageContextMenuRotateRight", Symbol.Rotate, () =>
        {
            if (TryActivateContextPage(doc, pageIndex))
            {
                doc.RotatePages([pageIndex], 90);
                AfterThumbnailBatchChange();
            }
        });

        flyout.Items.Add(new MenuFlyoutSeparator());

        var exportImageItem = new MenuFlyoutSubItem
        {
            Text = _resourceService.GetString("PageContextMenuExportImage"),
            Icon = new SymbolIcon(Symbol.Pictures)
        };
        MenuFlyoutItem AddImageItem(string resourceKey, bool asJpeg)
        {
            var item = new MenuFlyoutItem
            {
                Text = _resourceService.GetString(resourceKey),
                Icon = new SymbolIcon(Symbol.Pictures)
            };
            item.Click += (_, _) =>
            {
                if (TryActivateContextPage(doc, pageIndex))
                {
                    _ = ExportPageImageAsync(doc, pageIndex, asJpeg);
                }
            };
            exportImageItem.Items.Add(item);
            return item;
        }

        AddImageItem("PageContextMenuExportJpg", asJpeg: true);
        AddImageItem("PageContextMenuExportPng", asJpeg: false);
        flyout.Items.Add(exportImageItem);

        AddItem("PageContextMenuExportText", Symbol.Document, () =>
        {
            if (TryActivateContextPage(doc, pageIndex))
            {
                _ = ExportTextForDocumentAsync(doc, pageIndex);
            }
        });

        AddItem("PageContextMenuExportPdf", Symbol.Save, () =>
        {
            if (TryActivateContextPage(doc, pageIndex))
            {
                _ = ExportPageAsPdfAsync(doc, pageIndex);
            }
        });

        AddItem("PageContextMenuPrint", Symbol.Print, () =>
        {
            if (TryActivateContextPage(doc, pageIndex))
            {
                _ = PrintPageNativeAsync(doc, pageIndex);
            }
        });

        flyout.Items.Add(new MenuFlyoutSeparator());

        AddItem("PageContextMenuClearAnnotations", Symbol.Delete, () =>
        {
            _ = ClearPageAnnotationsAsync(doc, pageIndex);
        }, isEnabled: doc.Pages[pageIndex].Model.Annotations.Count > 0);

        flyout.ShowAt(anchor, new FlyoutShowOptions
        {
            Position = position
        });
    }

    private async Task SelectAllTextFromPageContextMenuAsync(DocumentTabViewModel doc, int pageIndex)
    {
        if (!TryActivateContextPage(doc, pageIndex))
        {
            return;
        }

        SelectToolFromToolbar(EditorToolMode.SelectText);
        await SelectAllTextOnCurrentPageAsync();
    }
}
