using System.Runtime.InteropServices;

namespace Com.Mark.SimplePdfEditor.Services;

internal static class PdfiumNative
{
    internal const string LibraryName = "pdfium";

    internal const int FPDFBitmap_BGRA = 4;
    internal const int FPDF_ANNOT = 0x01;

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDF_InitLibrary();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDF_DestroyLibrary();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint FPDF_LoadMemDocument(
        nint dataBuf,
        int size,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDF_CloseDocument(nint document);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int FPDF_GetPageCount(nint document);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint FPDF_LoadPage(nint document, int pageIndex);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDF_ClosePage(nint page);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern float FPDF_GetPageWidthF(nint page);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern float FPDF_GetPageHeightF(nint page);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint FPDFBitmap_CreateEx(
        int width,
        int height,
        int format,
        nint firstScan,
        int stride);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDFBitmap_FillRect(
        nint bitmap,
        int left,
        int top,
        int width,
        int height,
        uint color);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDFBitmap_Destroy(nint bitmap);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDF_RenderPageBitmap(
        nint bitmap,
        nint page,
        int startX,
        int startY,
        int sizeX,
        int sizeY,
        int rotate,
        int flags);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint FPDFText_LoadPage(nint page);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDFText_ClosePage(nint textPage);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int FPDFText_CountChars(nint textPage);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint FPDFText_GetUnicode(nint textPage, int index);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FPDF_PageToDevice(
        nint page,
        int startX,
        int startY,
        int sizeX,
        int sizeY,
        int rotate,
        double pageX,
        double pageY,
        out int deviceX,
        out int deviceY);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int FPDFPage_GetAnnotCount(nint page);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint FPDFPage_GetAnnot(nint page, int index);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void FPDFPage_CloseAnnot(nint annot);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FPDFPage_RemoveAnnot(nint page, int index);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FPDFAnnot_HasKey(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key);

    [StructLayout(LayoutKind.Sequential)]
    internal struct FS_MATRIX
    {
        public float A;
        public float B;
        public float C;
        public float D;
        public float E;
        public float F;
    }

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FPDFText_GetCharBox(
        nint textPage,
        int index,
        out double left,
        out double right,
        out double bottom,
        out double top);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern double FPDFText_GetFontSize(nint textPage, int index);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FPDFText_GetCharOrigin(
        nint textPage,
        int index,
        out double x,
        out double y);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern float FPDFText_GetCharAngle(nint textPage, int index);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FPDFText_GetMatrix(
        nint textPage,
        int index,
        out FS_MATRIX matrix);
}
