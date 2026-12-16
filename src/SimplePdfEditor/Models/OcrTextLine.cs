using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public sealed record OcrTextLine(string Text, NormalizedRect NormalizedBounds);
