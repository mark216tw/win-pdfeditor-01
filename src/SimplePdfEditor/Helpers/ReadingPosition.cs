namespace Com.Mark.SimplePdfEditor.Helpers;

public readonly record struct ReadingPosition(
    int PageIndex,
    double NormalizedX,
    double NormalizedY);
