namespace Com.Mark.SimplePdfEditor.Helpers;

public static class ColorPalette
{
    public static IReadOnlyList<PaletteColor> All { get; } =
    [
        new("ColorNameBlack", "#FF1A1D24"),
        new("ColorNameDarkGray", "#FF5C6470"),
        new("ColorNameGray", "#FF9AA3AF"),
        new("ColorNameWhite", "#FFFFFFFF"),
        new("ColorNameRed", "#FFD32F2F"),
        new("ColorNameOrangeRed", "#FFE65100"),
        new("ColorNameOrange", "#FFFB8C00"),
        new("ColorNameYellow", "#FFFBC02D"),
        new("ColorNameGreen", "#FF227A48"),
        new("ColorNameTeal", "#FF00897B"),
        new("ColorNameBlue", "#FF1967D2"),
        new("ColorNameIndigo", "#FF283593"),
        new("ColorNamePurple", "#FF6A3AB2"),
        new("ColorNamePink", "#FFD81B60"),
        new("ColorNameHighlighterYellow", "#FFFFF176"),
        new("ColorNameSkyBlue", "#FF64B5F6"),
        new("ColorNameBrown", "#FF795548"),
        new("ColorNameLime", "#FF7CB342"),
        new("ColorNameCyan", "#FF00ACC1"),
        new("ColorNameViolet", "#FF8E24AA")
    ];

    public static PaletteColor? Find(string? hex)
    {
        return All.FirstOrDefault(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase));
    }
}
