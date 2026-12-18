namespace Com.Mark.SimplePdfEditor.Helpers;

public static class PdfCharBoxNormalizer
{
    public const double CjkCellMinCodePoint = 0x2E80;

    public static bool IsCjkOrFullWidth(char value) =>
        value >= CjkCellMinCodePoint && !char.IsControl(value);

    public static (double Left, double Right, double Bottom, double Top) Normalize(
        double left,
        double right,
        double bottom,
        double top,
        double originX,
        double originY,
        double emWidth,
        double emHeight,
        double angleRadians,
        bool useCellBounds)
    {
        var boxLeft = Math.Min(left, right);
        var boxRight = Math.Max(left, right);
        var boxBottom = Math.Min(bottom, top);
        var boxTop = Math.Max(bottom, top);

        var rad = angleRadians >= 0.0 ? angleRadians : 0.0;
        var absSin = Math.Abs(Math.Sin(rad));
        var absCos = Math.Abs(Math.Cos(rad));

        if (absSin < 0.1)
        {
            var upright = Math.Cos(rad) >= 0.0;
            if (boxTop - boxBottom > emHeight * 1.45)
            {
                var limitBottom = upright ? originY - (emHeight * 0.25) : originY - (emHeight * 0.95);
                var limitTop = upright ? originY + (emHeight * 0.95) : originY + (emHeight * 0.25);
                var clampedBottom = Math.Max(boxBottom, limitBottom);
                var clampedTop = Math.Min(boxTop, limitTop);
                if (clampedTop - clampedBottom >= emHeight * 0.25)
                {
                    boxBottom = clampedBottom;
                    boxTop = clampedTop;
                }
                else
                {
                    boxBottom = upright ? originY - (emHeight * 0.20) : originY - (emHeight * 0.85);
                    boxTop = upright ? originY + (emHeight * 0.85) : originY + (emHeight * 0.20);
                }
            }

            if (useCellBounds)
            {
                if (upright)
                {
                    boxLeft = originX;
                    var maxRight = originX + emWidth;
                    if (boxRight < originX || boxRight > maxRight)
                    {
                        boxRight = maxRight;
                    }
                }
                else
                {
                    boxRight = originX;
                    var minLeft = originX - emWidth;
                    if (boxLeft > originX || boxLeft < minLeft)
                    {
                        boxLeft = minLeft;
                    }
                }
            }
            else if (boxRight - boxLeft > emWidth * 1.55)
            {
                var limitLeft = upright ? originX - (emWidth * 0.10) : originX - (emWidth * 1.10);
                var limitRight = upright ? originX + (emWidth * 1.10) : originX + (emWidth * 0.10);
                var clampedLeft = Math.Max(boxLeft, limitLeft);
                var clampedRight = Math.Min(boxRight, limitRight);
                if (clampedRight - clampedLeft >= emWidth * 0.15)
                {
                    boxLeft = clampedLeft;
                    boxRight = clampedRight;
                }
                else
                {
                    boxLeft = upright ? originX : originX - emWidth;
                    boxRight = upright ? originX + emWidth : originX;
                }
            }
        }
        else if (absCos < 0.1)
        {
            var rotatedUp = Math.Sin(rad) >= 0.0;
            if (boxRight - boxLeft > emHeight * 1.45)
            {
                var limitLeft = rotatedUp ? originX - (emHeight * 0.95) : originX - (emHeight * 0.25);
                var limitRight = rotatedUp ? originX + (emHeight * 0.25) : originX + (emHeight * 0.95);
                var clampedLeft = Math.Max(boxLeft, limitLeft);
                var clampedRight = Math.Min(boxRight, limitRight);
                if (clampedRight - clampedLeft >= emHeight * 0.25)
                {
                    boxLeft = clampedLeft;
                    boxRight = clampedRight;
                }
                else
                {
                    boxLeft = rotatedUp ? originX - (emHeight * 0.85) : originX - (emHeight * 0.20);
                    boxRight = rotatedUp ? originX + (emHeight * 0.20) : originX + (emHeight * 0.85);
                }
            }

            if (useCellBounds)
            {
                if (rotatedUp)
                {
                    boxBottom = originY;
                    var maxTop = originY + emWidth;
                    if (boxTop < originY || boxTop > maxTop)
                    {
                        boxTop = maxTop;
                    }
                }
                else
                {
                    boxTop = originY;
                    var minBottom = originY - emWidth;
                    if (boxBottom > originY || boxBottom < minBottom)
                    {
                        boxBottom = minBottom;
                    }
                }
            }
            else if (boxTop - boxBottom > emWidth * 1.55)
            {
                var limitBottom = rotatedUp ? originY - (emWidth * 0.10) : originY - (emWidth * 1.10);
                var limitTop = rotatedUp ? originY + (emWidth * 1.10) : originY + (emWidth * 0.10);
                var clampedBottom = Math.Max(boxBottom, limitBottom);
                var clampedTop = Math.Min(boxTop, limitTop);
                if (clampedTop - clampedBottom >= emWidth * 0.15)
                {
                    boxBottom = clampedBottom;
                    boxTop = clampedTop;
                }
                else
                {
                    boxBottom = rotatedUp ? originY : originY - emWidth;
                    boxTop = rotatedUp ? originY + emWidth : originY;
                }
            }
        }

        return (boxLeft, boxRight, boxBottom, boxTop);
    }
}
