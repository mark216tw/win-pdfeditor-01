using PdfSharp.Drawing;
using PdfSharp.Fonts;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class WindowsFontResolver : IFontResolver
{
    public const string DefaultFontFamily = "AppDefaultFont";
    public const string BoldFontFamily = "AppDefaultFontBold";

    private static readonly string[] CandidateFontFiles =
    [
        "msjh.ttf",
        "NotoSansTC-VF.ttf",
        "segoeui.ttf",
        "kaiu.ttf",
        "arial.ttf"
    ];

    private readonly object _fontLock = new();
    private byte[]? _cachedFontBytes;

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        if (isBold)
        {
            return new FontResolverInfo(BoldFontFamily, XStyleSimulations.BoldSimulation);
        }

        return new FontResolverInfo(DefaultFontFamily);
    }

    public byte[]? GetFont(string faceName)
    {
        if (_cachedFontBytes is not null)
        {
            return _cachedFontBytes;
        }

        lock (_fontLock)
        {
            if (_cachedFontBytes is not null)
            {
                return _cachedFontBytes;
            }

            var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            foreach (var fileName in CandidateFontFiles)
            {
                var fullPath = Path.Combine(fontsDir, fileName);
                if (File.Exists(fullPath))
                {
                    _cachedFontBytes = File.ReadAllBytes(fullPath);
                    return _cachedFontBytes;
                }
            }

            return null;
        }
    }
}
