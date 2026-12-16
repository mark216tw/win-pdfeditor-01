using System.Text;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    private void SelectOcrTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Ocr);

    private async Task RunRegionOcrAsync(
        DocumentTabViewModel doc,
        PageViewHost host,
        NormalizedRect visualRegion)
    {
        if (host.Model.IsBlankPage)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoOcrBlankPage"));
            return;
        }

        if (!_interactionState.TryEnter(InteractionMode.RunningOcr))
        {
            return;
        }

        var pageModel = host.Model;
        var initialLanguage = _viewModel.Settings.OcrLanguageTag;
        var previousStatus = _viewModel.StatusMessage;
        _viewModel.StatusMessage = _resourceService.GetString("StatusOcrRunning");

        try
        {
            var result = await _pdfOcrService.RecognizeRegionAsync(pageModel, visualRegion, initialLanguage);
            if (!ReferenceEquals(_viewModel.ActiveDocument, doc))
            {
                return;
            }

            _viewModel.StatusMessage = previousStatus;
            await ShowOcrResultDialogAsync(
                title: _resourceService.GetString("OcrResultRegionTitle"),
                initialText: result.Text,
                initialLanguageTag: initialLanguage,
                suggestedExportName: $"{Path.GetFileNameWithoutExtension(doc.FileName)}_p{host.PageIndex + 1}_ocr",
                rerunCallback: async (langTag, ct) =>
                {
                    var rerunResult = await _pdfOcrService.RecognizeRegionAsync(pageModel, visualRegion, langTag, ct);
                    return rerunResult.Text;
                });
        }
        catch (OperationCanceledException)
        {
            _viewModel.StatusMessage = previousStatus;
            _viewModel.ShowInfo(_resourceService.GetString("StatusOcrCancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "區域 OCR 辨識失敗。");
            _viewModel.StatusMessage = previousStatus;
            _viewModel.ShowError(_resourceService.Format("ErrorOcrFailed", ex.Message));
        }
        finally
        {
            _interactionState.Exit(InteractionMode.RunningOcr);
        }
    }

    private async void OcrCurrentPage_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        var selectedPage = doc?.SelectedPage;
        if (doc is null || selectedPage is null)
        {
            return;
        }

        if (selectedPage.Model.IsBlankPage)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoOcrBlankPage"));
            return;
        }

        if (!_interactionState.TryEnter(InteractionMode.RunningOcr))
        {
            return;
        }

        var pageModel = selectedPage.Model;
        var pageNumber = doc.CurrentPageNumber;
        var initialLanguage = _viewModel.Settings.OcrLanguageTag;
        var previousStatus = _viewModel.StatusMessage;
        _viewModel.StatusMessage = _resourceService.GetString("StatusOcrRunning");

        try
        {
            var result = await _pdfOcrService.RecognizePageAsync(pageModel, initialLanguage);
            if (!ReferenceEquals(_viewModel.ActiveDocument, doc))
            {
                return;
            }

            _viewModel.StatusMessage = previousStatus;
            await ShowOcrResultDialogAsync(
                title: _resourceService.Format("OcrResultPageTitle", pageNumber),
                initialText: result.Text,
                initialLanguageTag: initialLanguage,
                suggestedExportName: $"{Path.GetFileNameWithoutExtension(doc.FileName)}_p{pageNumber}_ocr",
                rerunCallback: async (langTag, ct) =>
                {
                    var rerunResult = await _pdfOcrService.RecognizePageAsync(pageModel, langTag, ct);
                    return rerunResult.Text;
                });
        }
        catch (OperationCanceledException)
        {
            _viewModel.StatusMessage = previousStatus;
            _viewModel.ShowInfo(_resourceService.GetString("StatusOcrCancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "整頁 OCR 辨識失敗。");
            _viewModel.StatusMessage = previousStatus;
            _viewModel.ShowError(_resourceService.Format("ErrorOcrFailed", ex.Message));
        }
        finally
        {
            _interactionState.Exit(InteractionMode.RunningOcr);
        }
    }

    private async void OcrFullDocument_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || doc.PageCount == 0)
        {
            return;
        }

        if (!_interactionState.TryEnter(InteractionMode.RunningOcr))
        {
            return;
        }

        var pages = doc.GetPageModels();
        var initialLanguage = _viewModel.Settings.OcrLanguageTag;
        var pageHeaderFormat = _resourceService.GetString("OcrPageHeaderFormat");

        try
        {
            var combinedText = await RunDocumentOcrWithProgressAsync(pages, initialLanguage, pageHeaderFormat);
            if (combinedText is null || !ReferenceEquals(_viewModel.ActiveDocument, doc))
            {
                return;
            }

            await ShowOcrResultDialogAsync(
                title: _resourceService.Format("OcrResultDocumentTitle", pages.Count),
                initialText: combinedText,
                initialLanguageTag: initialLanguage,
                suggestedExportName: $"{Path.GetFileNameWithoutExtension(doc.FileName)}_ocr",
                rerunCallback: async (langTag, ct) =>
                {
                    var results = await _pdfOcrService.RecognizeDocumentAsync(pages, langTag, cancellationToken: ct);
                    return CombineOcrDocumentResults(results, pageHeaderFormat);
                });
        }
        catch (OperationCanceledException)
        {
            _viewModel.ShowInfo(_resourceService.GetString("StatusOcrCancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "整份文件 OCR 辨識失敗。");
            _viewModel.ShowError(_resourceService.Format("ErrorOcrFailed", ex.Message));
        }
        finally
        {
            _interactionState.Exit(InteractionMode.RunningOcr);
        }
    }

    private async Task<string?> RunDocumentOcrWithProgressAsync(
        IReadOnlyList<PdfPageModel> pages,
        string? languageTag,
        string pageHeaderFormat)
    {
        var xamlRoot = RootGrid.XamlRoot;
        if (xamlRoot is null)
        {
            var directResults = await _pdfOcrService.RecognizeDocumentAsync(pages, languageTag);
            return CombineOcrDocumentResults(directResults, pageHeaderFormat);
        }

        using var cts = new CancellationTokenSource();
        var progressText = new TextBlock
        {
            Text = _resourceService.Format("OcrProgressFormat", 1, pages.Count),
            Style = (Style)Application.Current.Resources["AppBodyTextStyle"]
        };
        var progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = Math.Max(1, pages.Count),
            Value = 0,
            MinWidth = 360
        };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(progressText);
        panel.Children.Add(progressBar);

        var progressDialog = new ContentDialog
        {
            Title = _resourceService.GetString("OcrProgressTitle"),
            Content = panel,
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot
        };
        progressDialog.CloseButtonClick += (_, _) => cts.Cancel();

        var progress = new Progress<OcrProgressInfo>(info =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                progressText.Text = _resourceService.Format(
                    "OcrProgressFormat",
                    Math.Min(info.CurrentPageNumber, info.TotalPages),
                    info.TotalPages);
                progressBar.Value = info.CompletedPages;
            });
        });

        var showTask = progressDialog.ShowAsync().AsTask();
        IReadOnlyList<OcrRecognitionResult>? results = null;
        Exception? capturedException = null;
        var cancelled = false;

        try
        {
            results = await _pdfOcrService.RecognizeDocumentAsync(pages, languageTag, progress, cts.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            capturedException = ex;
        }
        finally
        {
            progressDialog.Hide();
            try
            {
                await showTask;
            }
            catch
            {
                // 對話框已程式關閉
            }
        }

        if (cancelled)
        {
            _viewModel.ShowInfo(_resourceService.GetString("StatusOcrCancelled"));
            return null;
        }

        if (capturedException is not null)
        {
            throw capturedException;
        }

        return results is null ? null : CombineOcrDocumentResults(results, pageHeaderFormat);
    }

    private static string CombineOcrDocumentResults(
        IReadOnlyList<OcrRecognitionResult> results,
        string pageHeaderFormat)
    {
        var pagePairs = results
            .Select((r, idx) => (PageNumber: (r.PageIndex >= 0 ? r.PageIndex : idx) + 1, r.Text))
            .ToList();
        return OcrTextFormattingHelper.CombineDocumentPages(pagePairs, pageHeaderFormat);
    }

    private List<OcrLanguageOption> BuildOcrLanguageOptions()
    {
        var options = new List<OcrLanguageOption>
        {
            new(string.Empty, _resourceService.GetString("OcrLanguageSystemDefault"))
        };
        options.AddRange(_pdfOcrService.GetAvailableLanguages());
        return options;
    }

    private async Task ShowOcrResultDialogAsync(
        string title,
        string initialText,
        string? initialLanguageTag,
        string suggestedExportName,
        Func<string?, CancellationToken, Task<string>> rerunCallback)
    {
        var xamlRoot = RootGrid.XamlRoot;
        if (xamlRoot is null)
        {
            return;
        }

        var languageOptions = BuildOcrLanguageOptions();
        var selectedIndex = Math.Max(
            0,
            languageOptions.FindIndex(opt =>
                string.Equals(opt.LanguageTag, initialLanguageTag ?? string.Empty, StringComparison.OrdinalIgnoreCase)));

        var languageCombo = new ComboBox
        {
            ItemsSource = languageOptions,
            SelectedIndex = selectedIndex,
            MinWidth = 220
        };

        var rerunProgress = new ProgressRing
        {
            Width = 18,
            Height = 18,
            IsActive = false,
            Visibility = Visibility.Collapsed
        };

        var rerunButton = new Button
        {
            Content = _resourceService.GetString("OcrRerunButton")
        };

        var resultTextBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = _resourceService.GetString("OcrEmptyPlaceholder"),
            MinWidth = 500,
            MinHeight = 240,
            MaxHeight = 420,
            Text = initialText
        };
        ScrollViewer.SetVerticalScrollBarVisibility(resultTextBox, ScrollBarVisibility.Auto);

        var statusHintText = new TextBlock
        {
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        using var rerunCts = new CancellationTokenSource();
        rerunButton.Click += async (_, _) =>
        {
            var chosenTag = languageCombo.SelectedItem is OcrLanguageOption opt ? opt.LanguageTag : string.Empty;
            rerunButton.IsEnabled = false;
            languageCombo.IsEnabled = false;
            rerunProgress.Visibility = Visibility.Visible;
            rerunProgress.IsActive = true;
            statusHintText.Visibility = Visibility.Collapsed;

            try
            {
                var updatedText = await rerunCallback(chosenTag, rerunCts.Token);
                resultTextBox.Text = updatedText;
                if (!string.Equals(_viewModel.Settings.OcrLanguageTag, chosenTag, StringComparison.OrdinalIgnoreCase))
                {
                    _viewModel.Settings.OcrLanguageTag = chosenTag;
                    _ = _viewModel.SaveSettingsAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // 對話框已關閉
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "重新執行 OCR 辨識失敗。");
                statusHintText.Text = _resourceService.Format("ErrorOcrFailed", ex.Message);
                statusHintText.Visibility = Visibility.Visible;
            }
            finally
            {
                rerunProgress.IsActive = false;
                rerunProgress.Visibility = Visibility.Collapsed;
                rerunButton.IsEnabled = true;
                languageCombo.IsEnabled = true;
            }
        };

        var headerBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerBar.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("OcrLanguageLabel"),
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["AppBodyTextStyle"]
        });
        headerBar.Children.Add(languageCombo);
        headerBar.Children.Add(rerunButton);
        headerBar.Children.Add(rerunProgress);

        var contentPanel = new StackPanel { Spacing = 10 };
        contentPanel.Children.Add(headerBar);
        contentPanel.Children.Add(resultTextBox);
        contentPanel.Children.Add(statusHintText);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = contentPanel,
            PrimaryButtonText = _resourceService.GetString("OcrCopyAllButton"),
            SecondaryButtonText = _resourceService.GetString("OcrExportTxtButton"),
            CloseButtonText = _resourceService.GetString("OcrCloseButton"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        var dialogResult = await dialog.ShowAsync();
        rerunCts.Cancel();

        var finalText = resultTextBox.Text ?? string.Empty;
        if (dialogResult == ContentDialogResult.Primary)
        {
            if (string.IsNullOrWhiteSpace(finalText))
            {
                _viewModel.ShowInfo(_resourceService.GetString("InfoOcrNoText"));
                return;
            }

            var dataPackage = new DataPackage();
            dataPackage.SetText(finalText);
            Clipboard.SetContent(dataPackage);
            _viewModel.ShowInfo(_resourceService.GetString("StatusOcrCopied"));
        }
        else if (dialogResult == ContentDialogResult.Secondary)
        {
            if (string.IsNullOrWhiteSpace(finalText))
            {
                _viewModel.ShowInfo(_resourceService.GetString("InfoOcrNoText"));
                return;
            }

            var outputPath = await _dialogService.PickSaveTextFileAsync(suggestedExportName);
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                return;
            }

            try
            {
                await File.WriteAllTextAsync(outputPath, finalText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                _viewModel.ShowInfo(_resourceService.GetString("StatusOcrExported"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "匯出 OCR 文字檔失敗：{OutputPath}", outputPath);
                _viewModel.ShowError(_resourceService.Format("ErrorOcrExportFailed", ex.Message));
            }
        }
    }
}
