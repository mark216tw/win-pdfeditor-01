using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    private sealed record TextExportFormatOption(TextExportFormat Format, string Label);

    private sealed record TextExportSelection(TextExportFormat Format, IReadOnlyList<int> PageIndices);

    private async void ExportText_Click(object sender, RoutedEventArgs e)
    {
        var document = _viewModel.ActiveDocument;
        if (document is null)
        {
            return;
        }

        await ExportTextForDocumentAsync(document);
    }

    private async Task ExportTextForDocumentAsync(DocumentTabViewModel document, int? defaultPageIndex = null)
    {
        if (!ReferenceEquals(_viewModel.ActiveDocument, document))
        {
            return;
        }

        var selection = await ShowTextExportDialogAsync(document, defaultPageIndex);
        if (selection is null
            || !ReferenceEquals(_viewModel.ActiveDocument, document)
            || selection.PageIndices.Any(index => index < 0 || index >= document.PageCount))
        {
            return;
        }

        var baseName = Path.GetFileNameWithoutExtension(document.FileName);
        await _viewModel.ExportDocumentTextAsync(
            selection.Format,
            selection.PageIndices,
            format => _dialogService.PickSaveTextExportFileAsync(baseName, format));
    }

    private async Task<TextExportSelection?> ShowTextExportDialogAsync(
        DocumentTabViewModel document,
        int? defaultPageIndex = null)
    {
        var xamlRoot = RootGrid.XamlRoot;
        if (xamlRoot is null)
        {
            return null;
        }

        var bodyStyle = (Style)Application.Current.Resources["AppBodyTextStyle"];
        var captionStyle = (Style)Application.Current.Resources["AppCaptionTextStyle"];

        var formatOptions = new List<TextExportFormatOption>
        {
            new(TextExportFormat.Txt, _resourceService.GetString("TextExportFormatTxt")),
            new(TextExportFormat.Markdown, _resourceService.GetString("TextExportFormatMarkdown")),
            new(TextExportFormat.Html, _resourceService.GetString("TextExportFormatHtml"))
        };
        var formatCombo = new ComboBox
        {
            ItemsSource = formatOptions,
            DisplayMemberPath = nameof(TextExportFormatOption.Label),
            SelectedIndex = 0,
            MinWidth = 240,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var targetPageIndex = defaultPageIndex ?? document.SelectedPageIndex;
        var hasCurrentPage = targetPageIndex >= 0 && targetPageIndex < document.PageCount;
        var selectedPageNumber = hasCurrentPage ? targetPageIndex + 1 : 0;
        var currentRangeLabel = hasCurrentPage
            ? _resourceService.Format("TextExportRangeCurrentFormat", selectedPageNumber)
            : _resourceService.GetString("TextExportRangeCurrent");
        var defaultToCurrentPage = defaultPageIndex.HasValue && hasCurrentPage;

        const string rangeGroupName = "TextExportRange";
        var allRangeRadio = new RadioButton
        {
            Content = _resourceService.Format("TextExportRangeAllFormat", document.PageCount),
            GroupName = rangeGroupName,
            IsChecked = !defaultToCurrentPage
        };
        var currentRangeRadio = new RadioButton
        {
            Content = currentRangeLabel,
            GroupName = rangeGroupName,
            IsEnabled = hasCurrentPage,
            IsChecked = defaultToCurrentPage
        };
        var customRangeRadio = new RadioButton
        {
            Content = _resourceService.GetString("TextExportRangeCustom"),
            GroupName = rangeGroupName
        };

        var rangePanel = new StackPanel { Spacing = 2 };
        rangePanel.Children.Add(allRangeRadio);
        rangePanel.Children.Add(currentRangeRadio);
        rangePanel.Children.Add(customRangeRadio);

        var rangeBox = new TextBox
        {
            PlaceholderText = _resourceService.GetString("TextExportRangePlaceholder"),
            MinWidth = 300,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var rangeHintText = new TextBlock
        {
            Text = _resourceService.GetString("TextExportRangeHint"),
            Style = captionStyle,
            TextWrapping = TextWrapping.Wrap
        };
        var rangeErrorText = new TextBlock
        {
            Style = captionStyle,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["AppAccentBrush"],
            Visibility = Visibility.Collapsed
        };
        var customRangePanel = new StackPanel { Spacing = 4, Visibility = Visibility.Collapsed };
        customRangePanel.Children.Add(rangeBox);
        customRangePanel.Children.Add(rangeHintText);
        customRangePanel.Children.Add(rangeErrorText);

        void UpdateRangePanel()
        {
            customRangePanel.Visibility = customRangeRadio.IsChecked == true
                ? Visibility.Visible
                : Visibility.Collapsed;
            rangeErrorText.Visibility = Visibility.Collapsed;
        }

        allRangeRadio.Checked += (_, _) => UpdateRangePanel();
        currentRangeRadio.Checked += (_, _) => UpdateRangePanel();
        customRangeRadio.Checked += (_, _) => UpdateRangePanel();
        rangeBox.TextChanged += (_, _) => rangeErrorText.Visibility = Visibility.Collapsed;

        var contentPanel = new StackPanel { Spacing = 8, MinWidth = 380 };
        contentPanel.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("TextExportFormatLabel"),
            Style = bodyStyle
        });
        contentPanel.Children.Add(formatCombo);
        contentPanel.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("TextExportRangeLabel"),
            Style = bodyStyle,
            Margin = new Thickness(0, 8, 0, 0)
        });
        contentPanel.Children.Add(rangePanel);
        contentPanel.Children.Add(customRangePanel);

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("TextExportDialogTitle"),
            Content = contentPanel,
            PrimaryButtonText = _resourceService.GetString("TextExportDialogPrimary"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        IReadOnlyList<int> selectedIndices = [];
        dialog.PrimaryButtonClick += (_, args) =>
        {
            rangeErrorText.Visibility = Visibility.Collapsed;
            if (allRangeRadio.IsChecked == true)
            {
                selectedIndices = Enumerable.Range(0, document.PageCount).ToArray();
                return;
            }

            if (currentRangeRadio.IsChecked == true)
            {
                if (targetPageIndex < 0 || targetPageIndex >= document.PageCount)
                {
                    rangeErrorText.Text = _resourceService.GetString("TextExportRangeNoCurrentPage");
                    rangeErrorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }

                selectedIndices = [targetPageIndex];
                return;
            }

            if (customRangeRadio.IsChecked == true)
            {
                if (!PageRangeParser.TryParse(rangeBox.Text, document.PageCount, out var pageNumbers))
                {
                    rangeErrorText.Text = _resourceService.Format("TextExportRangeInvalidFormat", document.PageCount);
                    rangeErrorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }

                selectedIndices = pageNumbers.Select(pageNumber => pageNumber - 1).ToArray();
                return;
            }

            args.Cancel = true;
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary
            || formatCombo.SelectedItem is not TextExportFormatOption formatOption
            || selectedIndices.Count == 0)
        {
            return null;
        }

        return new TextExportSelection(formatOption.Format, selectedIndices);
    }
}
