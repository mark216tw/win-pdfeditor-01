namespace Com.Mark.SimplePdfEditor.Services;

public interface IDialogService
{
    void Initialize(nint windowHandle, Func<Microsoft.UI.Xaml.XamlRoot?> xamlRootProvider);

    Task<string?> PickSinglePdfFileAsync();

    Task<IReadOnlyList<string>> PickMultiplePdfFilesAsync();

    Task<string?> PickSavePdfFileAsync(string suggestedFileName);

    Task<string?> PickSaveImageFileAsync(string suggestedFileName, bool asJpeg);

    Task<string?> PickSaveTextFileAsync(string suggestedFileName);

    Task<string?> PickSaveTextExportFileAsync(string suggestedFileName, Models.TextExportFormat format);

    Task<string?> PromptPdfPasswordAsync(string filePath, bool isIncorrectPassword);

    Task<bool> ConfirmActionAsync(string title, string message, string primaryButtonText, string closeButtonText);
}
