namespace OpenNetPdf;

// The private page-content wrapper is axis aligned and independent of display
// rotation. Keep four coefficients instead of retaining successive wrappers.
internal readonly struct PageScale
{
    internal readonly double X, Y, TranslateX, TranslateY;
    private PageScale(double x, double y, double translateX, double translateY)
    { X = x; Y = y; TranslateX = translateX; TranslateY = translateY; }

    internal static PageScale Identity => new(1, 1, 0, 0);
    internal bool IsIdentity => X == 1 && Y == 1 && TranslateX == 0 && TranslateY == 0;

    // The guarded caller admits work and snapshots the old box before calling.
    // New media geometry uses the requested dimensions directly; this matrix
    // describes the corresponding content transform about the old origin.
    internal static PageScale Create(PdfPageBox mediaBox, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(mediaBox);
        if (!double.IsFinite(width) || width <= 0 || width > 14400)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (!double.IsFinite(height) || height <= 0 || height > 14400)
            throw new ArgumentOutOfRangeException(nameof(height));
        var oldWidth = mediaBox.Right - mediaBox.Left;
        var oldHeight = mediaBox.Top - mediaBox.Bottom;
        if (!ValidBox(mediaBox.Left, mediaBox.Bottom, mediaBox.Right, mediaBox.Top)
            || !double.IsFinite(oldWidth) || oldWidth <= 0 || !double.IsFinite(oldHeight) || oldHeight <= 0)
            throw RepresentationFailure();
        var x = width / oldWidth;
        var y = height / oldHeight;
        return Admit(x, y, mediaBox.Left * (1 - x), mediaBox.Bottom * (1 - y));
    }

    // Apply next AFTER this transform, preserving the original content space.
    internal PageScale Then(PageScale next)
    {
        _ = Admit(X, Y, TranslateX, TranslateY);
        _ = Admit(next.X, next.Y, next.TranslateX, next.TranslateY);
        return Admit(next.X * X, next.Y * Y,
            next.X * TranslateX + next.TranslateX,
            next.Y * TranslateY + next.TranslateY);
    }

    // Caller reserves one owned box before allocation and all old/new overlap.
    // Optional absent boxes stay absent; the caller invokes this only for an
    // explicit box, so default relationships are never materialized by accident.
    internal PdfPageBox Map(PdfPageBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        _ = Admit(X, Y, TranslateX, TranslateY);
        if (!ValidBox(box.Left, box.Bottom, box.Right, box.Top)) throw RepresentationFailure();
        var left = X * box.Left + TranslateX;
        var bottom = Y * box.Bottom + TranslateY;
        var right = X * box.Right + TranslateX;
        var top = Y * box.Top + TranslateY;
        if (!ValidBox(left, bottom, right, top)) throw RepresentationFailure();
        return new PdfPageBox(left, bottom, right, top);
    }

    private static PageScale Admit(double x, double y, double translateX, double translateY)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || x <= 0 || y <= 0
            || !double.IsFinite(translateX) || !double.IsFinite(translateY))
            throw RepresentationFailure();
        return new(x, y, translateX, translateY);
    }

    internal static bool ValidBox(PdfPageBox box)
        => ValidBox(box.Left, box.Bottom, box.Right, box.Top);

    private static bool ValidBox(double left, double bottom, double right, double top)
        => double.IsFinite(left) && double.IsFinite(bottom) && double.IsFinite(right) && double.IsFinite(top)
            && left >= -14400 && bottom >= -14400 && right <= 14400 && top <= 14400
            && right > left && top > bottom;

    private static PdfException RepresentationFailure()
        => new("UnsupportedFeature", "ResizePage", featureId: "PDF-020");
}
