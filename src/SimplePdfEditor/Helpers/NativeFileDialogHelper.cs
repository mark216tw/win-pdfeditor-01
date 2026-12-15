using System.Runtime.InteropServices;

namespace Com.Mark.SimplePdfEditor.Helpers;

/// <summary>
/// 使用原生 Win32 檔案對話框（comdlg32）以避開未封裝 WinUI 3 呼叫 WinRT FileOpenPicker 的啟動延遲。
/// </summary>
public static class NativeFileDialogHelper
{
    private const int MaxFilePathBuffer = 4096;

    private const int OfnPathMustExist = 0x00000800;
    private const int OfnFileMustExist = 0x00001000;
    private const int OfnNoChangeDir = 0x00000008;
    private const int OfnExplorer = 0x00080000;

    private static string? _lastImageDirectory;

    public static string? PickImageFile(IntPtr ownerHwnd, string title)
    {
        var filter = "圖片檔案 (*.png;*.jpg;*.jpeg)\0*.png;*.jpg;*.jpeg\0PNG 圖片 (*.png)\0*.png\0JPEG 圖片 (*.jpg;*.jpeg)\0*.jpg;*.jpeg\0所有檔案 (*.*)\0*.*\0\0";
        var initialDir = !string.IsNullOrWhiteSpace(_lastImageDirectory) && Directory.Exists(_lastImageDirectory)
            ? _lastImageDirectory
            : null;

        var selectedPath = ShowOpenFileDialog(ownerHwnd, title, filter, initialDir);
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            _lastImageDirectory = Path.GetDirectoryName(selectedPath);
        }

        return selectedPath;
    }

    private static string? ShowOpenFileDialog(IntPtr ownerHwnd, string title, string filter, string? initialDirectory)
    {
        var fileBuffer = new string('\0', MaxFilePathBuffer);
        var fileBufferPtr = Marshal.StringToHGlobalUni(fileBuffer);

        try
        {
            var ofn = new OpenFileName
            {
                lStructSize = Marshal.SizeOf<OpenFileName>(),
                hwndOwner = ownerHwnd,
                lpstrFilter = filter,
                nFilterIndex = 1,
                lpstrFile = fileBufferPtr,
                nMaxFile = MaxFilePathBuffer,
                lpstrInitialDir = initialDirectory,
                lpstrTitle = title,
                Flags = OfnExplorer | OfnFileMustExist | OfnPathMustExist | OfnNoChangeDir
            };

            if (!GetOpenFileNameW(ref ofn))
            {
                return null;
            }

            var path = Marshal.PtrToStringUni(fileBufferPtr);
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        finally
        {
            Marshal.FreeHGlobal(fileBufferPtr);
        }
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileNameW(ref OpenFileName lpofn);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string? lpstrFilter;
        public IntPtr lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public IntPtr lpstrFileTitle;
        public int nMaxFileTitle;
        public string? lpstrInitialDir;
        public string? lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string? lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpstrTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }
}
