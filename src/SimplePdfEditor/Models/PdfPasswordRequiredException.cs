namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfPasswordRequiredException : InvalidOperationException
{
    public PdfPasswordRequiredException(string filePath, bool isIncorrectPassword, Exception? innerException = null)
        : base(
            isIncorrectPassword ? "PDF 密碼錯誤。" : "此 PDF 文件受密碼保護，請輸入密碼。",
            innerException)
    {
        FilePath = filePath;
        IsIncorrectPassword = isIncorrectPassword;
    }

    public string FilePath { get; }

    public bool IsIncorrectPassword { get; }
}
