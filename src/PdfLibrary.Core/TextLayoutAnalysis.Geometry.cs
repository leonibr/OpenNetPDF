namespace PdfLibrary;

internal static partial class TextLayoutAnalysis
{
    private readonly struct Coordinates
    {
        private readonly bool display;
        private readonly int rotation;
        private readonly double left, bottom, width, height;

        internal Coordinates(Settings settings, LayoutBudget budget)
            : this(settings.CoordinateSpace, settings.PageInfo, settings.ParameterName, budget.WorkCallback) { }

        internal Coordinates(PdfTextLayout layout, Action<long> work)
            : this(layout.CoordinateSpace, layout.PageInfo, "source", work) { }

        private Coordinates(PdfTextLayoutCoordinateSpace coordinateSpace, PdfPageInfo? page,
            string parameterName, Action<long> work)
        {
            display = coordinateSpace == PdfTextLayoutCoordinateSpace.DisplaySpace;
            rotation = 0; left = bottom = width = height = 0;
            if (page is null) return;
            work(64);
            var media = page.MediaBox; var crop = page.CropBox;
            if (media is null || crop is null || !ValidBox(media) || !ValidBox(crop)
                || page.Rotation is not (0 or 90 or 180 or 270))
                throw new ArgumentException("PageInfo needs finite positive-area boxes and a right-angle rotation.", parameterName);
            left = Math.Max(media.Left, crop.Left); bottom = Math.Max(media.Bottom, crop.Bottom);
            width = Math.Min(media.Right, crop.Right) - left;
            height = Math.Min(media.Top, crop.Top) - bottom;
            if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
                throw new ArgumentException("PageInfo requires a finite positive-area effective crop intersection.", parameterName);
            rotation = page.Rotation;
        }

        private static bool ValidBox(PdfPageBox box)
            => double.IsFinite(box.Left) && double.IsFinite(box.Bottom)
                && double.IsFinite(box.Right) && double.IsFinite(box.Top)
                && box.Right > box.Left && box.Top > box.Bottom
                && double.IsFinite(box.Right - box.Left) && double.IsFinite(box.Top - box.Bottom);

        internal PdfTextPoint Point(PdfTextPoint value, LayoutBudget budget)
            => Point(value, budget.WorkCallback);

        internal PdfTextPoint Point(PdfTextPoint value, Action<long> work)
        {
            work(8);
            if (!display) return value;
            var x = Derived(value.X - left); var y = Derived(value.Y - bottom);
            return rotation switch
            {
                0 => new(x, Derived(height - y)),
                90 => new(y, x),
                180 => new(Derived(width - x), y),
                270 => new(Derived(height - y), Derived(width - x)),
                _ => throw InvalidSource()
            };
        }

        internal PdfTextPoint Vector(PdfTextPoint value, LayoutBudget budget)
            => Vector(value, budget.WorkCallback);

        internal PdfTextPoint Vector(PdfTextPoint value, Action<long> work)
        {
            work(4);
            if (!display) return value;
            return rotation switch
            {
                0 => new(value.X, -value.Y),
                90 => new(value.Y, value.X),
                180 => new(-value.X, value.Y),
                270 => new(-value.Y, -value.X),
                _ => throw InvalidSource()
            };
        }

        internal PdfTextQuad Quad(PdfTextQuad value, LayoutBudget budget)
            => new(Point(value.BottomLeft, budget), Point(value.BottomRight, budget),
                Point(value.TopRight, budget), Point(value.TopLeft, budget));
    }

    private static double Derived(double value)
        => double.IsFinite(value) ? value : throw Unsupported();

    private static bool Finite(PdfTextPoint point)
        => double.IsFinite(point.X) && double.IsFinite(point.Y);

    private static void ValidateGeometry(PdfTextGlyph glyph, LayoutBudget budget)
    {
        budget.Work(16);
        if (!Finite(glyph.Baseline) || !Finite(glyph.Advance)
            || !Finite(glyph.MetricQuad.BottomLeft) || !Finite(glyph.MetricQuad.BottomRight)
            || !Finite(glyph.MetricQuad.TopRight) || !Finite(glyph.MetricQuad.TopLeft))
            throw InvalidSource();
    }

    private struct Extents
    {
        internal bool HasGeometry, Degenerate;
        private double left, bottom, right, top;

        internal void Add(PdfTextQuad quad, LayoutBudget budget)
        {
            budget.Work(72);
            AddPoint(quad.BottomLeft); AddPoint(quad.BottomRight);
            AddPoint(quad.TopRight); AddPoint(quad.TopLeft);
            // Metric quads retain their actual vertex identities. Test metric
            // area rather than declaring an oblique zero-height line a box.
            var ax = Derived(quad.BottomRight.X - quad.BottomLeft.X);
            var ay = Derived(quad.BottomRight.Y - quad.BottomLeft.Y);
            var bx = Derived(quad.TopLeft.X - quad.BottomLeft.X);
            var by = Derived(quad.TopLeft.Y - quad.BottomLeft.Y);
            var aScale = Math.Max(Math.Abs(ax), Math.Abs(ay));
            var bScale = Math.Max(Math.Abs(bx), Math.Abs(by));
            if (aScale == 0 || bScale == 0) Degenerate = true;
            else
            {
                // Scaling each edge avoids overflowing an unnecessary area
                // product when all actual coordinates/extents are representable.
                var cross = Product(Ratio(ax, aScale), Ratio(by, bScale))
                    - Product(Ratio(ay, aScale), Ratio(bx, bScale));
                if (cross == 0) Degenerate = true;
            }
            _ = Derived(right - left); _ = Derived(top - bottom);
        }

        private void AddPoint(PdfTextPoint point)
        {
            if (!HasGeometry)
            {
                left = right = point.X; bottom = top = point.Y; HasGeometry = true;
            }
            else
            {
                left = Math.Min(left, point.X); right = Math.Max(right, point.X);
                bottom = Math.Min(bottom, point.Y); top = Math.Max(top, point.Y);
            }
        }

        private static double Ratio(double value, double scale)
        {
            var result = value / scale;
            if (value != 0 && result == 0) throw Unsupported();
            return Derived(result);
        }

        private static double Product(double first, double second)
        {
            var result = first * second;
            if (first != 0 && second != 0 && result == 0) throw Unsupported();
            return Derived(result);
        }

        internal PdfPageBox? Box(LayoutBudget budget)
        {
            if (!HasGeometry) return null;
            budget.Storage(56); budget.Work(4);
            return new(left, bottom, right, top);
        }
    }
}
