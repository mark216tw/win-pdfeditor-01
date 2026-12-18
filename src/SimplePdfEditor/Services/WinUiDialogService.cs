using Com.Mark.SimplePdfEditor.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class WinUiDialogService : IDialogService
{
    private readonly IResourceService _resourceService;
    private nint _windowHandle;
    private Func<XamlRoot?>? _xamlRootProvider;

    public WinUiDialogService(IResourceService resourceService)
    {
        _resourceService = resourceService;
    }

    public void Initialize(nint windowHandle, Func<XamlRoot?> xamlRootProvider)
    {
        _windowHandle = windowHandle;
        _xamlRootProvider = xamlRootProvider;
    }

    public async Task<string?> PickSinglePdfFileAsync()
    {
        var picker = CreatePdfOpenPicker();
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    public async Task<IReadOnlyList<string>> PickMultiplePdfFilesAsync()
    {
        var picker = CreatePdfOpenPicker();
        var files = await picker.PickMultipleFilesAsync();
        if (files is null || files.Count == 0)
        {
            return [];
        }

        return files.Select(f => f.Path).ToList();
    }

    public async Task<string?> PickSavePdfFileAsync(string suggestedFileName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedFileName)
        };
        picker.FileTypeChoices.Add(_resourceService.GetString("FileTypePdf"), [".pdf"]);
        InitializeWithWindow.Initialize(picker, _windowHandle);
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public async Task<string?> PickSaveImageFileAsync(string suggestedFileName, bool asJpeg)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = suggestedFileName
        };
        var extension = asJpeg ? ".jpg" : ".png";
        picker.FileTypeChoices.Add(
            _resourceService.GetString(asJpeg ? "FileTypeJpegImage" : "FileTypePngImage"),
            [extension]);
        InitializeWithWindow.Initialize(picker, _windowHandle);
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public async Task<string?> PickSaveTextFileAsync(string suggestedFileName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedFileName)
        };
        picker.FileTypeChoices.Add(_resourceService.GetString("FileTypeText"), [".txt"]);
        InitializeWithWindow.Initialize(picker, _windowHandle);
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public async Task<string?> PickSaveTextExportFileAsync(string suggestedFileName, TextExportFormat format)
    {
        var (extension, fileTypeKey) = format switch
        {
            TextExportFormat.Markdown => (".md", "FileTypeMarkdown"),
            TextExportFormat.Html => (".html", "FileTypeHtml"),
            _ => (".txt", "FileTypeText")
        };

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedFileName)
        };
        picker.FileTypeChoices.Add(_resourceService.GetString(fileTypeKey), [extension]);
        InitializeWithWindow.Initialize(picker, _windowHandle);
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public async Task<string?> PromptPdfPasswordAsync(string filePath, bool isIncorrectPassword)
    {
        var xamlRoot = _xamlRootProvider?.Invoke();
        if (xamlRoot is null)
        {
            return null;
        }

        var fileName = Path.GetFileName(filePath);
        var promptText = _resourceService.Format(
            isIncorrectPassword ? "DialogPasswordIncorrectPrompt" : "DialogPasswordPrompt",
            fileName);
        var passwordBox = new PasswordBox
        {
            PlaceholderText = _resourceService.GetString("DialogPasswordPlaceholder")
        };

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = promptText,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(passwordBox);

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogPasswordTitle"),
            Content = panel,
            PrimaryButtonText = _resourceService.GetString("DialogPasswordUnlockButton"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };

        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? passwordBox.Password : null;
    }

    public async Task<bool> ConfirmActionAsync(
        string title,
        string message,
        string primaryButtonText,
        string closeButtonText)
    {
        var xamlRoot = _xamlRootProvider?.Invoke();
        if (xamlRoot is null)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            PrimaryButtonText = primaryButtonText,
            CloseButtonText = closeButtonText,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private FileOpenPicker CreatePdfOpenPicker()
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.List,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".pdf");
        InitializeWithWindow.Initialize(picker, _windowHandle);
        return picker;
    }
}
