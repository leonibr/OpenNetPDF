namespace OpenNetPdf;

// Only the immediate raster sink knows the device grid. Recorded images,
// masks and document exports must retain complete source planes.
internal interface IPdfRasterViewport
{
    (int Width, int Height, PdfRenderMatrix Transform) Viewport { get; }
}

internal sealed record PdfRenderSampleGrid(int[] Columns, int[] Rows, int Width, int Height);

internal sealed partial class BlankPageParser
{
    private PdfRenderSampleGrid? SelectJpegSamples(RenderingImageData data)
    {
        if (renderingSink is not IPdfRasterViewport raster || !renderingImagePending) return null;
        var (width, height, transform) = raster.Viewport;
        var m = renderingImageMatrix.Then(transform);
        double determinant = m.A * m.D - m.B * m.C;
        if (m.B != 0 || m.C != 0 || !double.IsFinite(determinant) || determinant == 0 ||
            !double.IsFinite(m.E) || !double.IsFinite(m.F) ||
            !double.IsFinite(m.D / determinant) || !double.IsFinite(m.A / determinant)) return null;
        int footprint = data.Interpolate ? 2 : 1;
        if ((long)width * footprint >= data.Width && (long)height * footprint >= data.Height) return null;

        // Use precisely the same inverse, half-pixel centers and clamping as
        // RasterizeImage. Include both neighbours even at integer bilinear taps.
        data.Reserve(256 + 4L * (data.Width + data.Height));
        int[] columns = Axis(data.Width, width, m.E, m.D / determinant, false, out int usedWidth);
        int[] rows = Axis(data.Height, height, m.F, m.A / determinant, true, out int usedHeight);
        return new(columns, rows, usedWidth, usedHeight);

        int[] Axis(int count, int pixels, double origin, double scale, bool vertical, out int used)
        {
            budget.Work(count);
            var map = new int[count];
            for (int i = 0; i < pixels; i++)
            {
                budget.Work(16);
                double unit = Math.Clamp(scale * (i + .5 - origin), 0, 1);
                double position = (vertical ? 1 - unit : unit) * count - .5;
                int first = (int)Math.Floor(data.Interpolate ? position : position + .5);
                map[Math.Clamp(first, 0, count - 1)] = 1;
                if (data.Interpolate) map[Math.Clamp(first + 1, 0, count - 1)] = 1;
            }
            used = 0;
            for (int i = 0; i < count; i++)
            {
                if ((i & 255) == 0) budget.Work(2 * Math.Min(256, count - i));
                if (map[i] != 0) map[i] = ++used;
            }
            return map;
        }
    }
}
