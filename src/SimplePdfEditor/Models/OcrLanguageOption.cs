namespace Com.Mark.SimplePdfEditor.Models;

public sealed record OcrLanguageOption(string LanguageTag, string DisplayName)
{
    public override string ToString() => DisplayName;
}
