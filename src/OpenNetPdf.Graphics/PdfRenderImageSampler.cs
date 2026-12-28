namespace OpenNetPdf;

// Borrowed native planes and converter stay inside the guarded caller operation.
// This value owns no pixel canvas, source descriptor or program resource.
internal readonly struct PdfRenderImageSampler(IPdfRenderBudget budget,PdfRenderColorConverter colorConverter,PdfRenderSource source)
{
    private double Finite(double value)=>double.IsFinite(value)?value:throw budget.Unsupported("NonFiniteRenderGeometry",source);
    internal void Validate(PdfRenderImagePlane image)
    {
        ValidateImagePlane(image,false);
        if (image.Mask is { } mask)
        {
            ValidateImagePlane(mask, true);
            if (mask.Mask is not null || image.IsStencil || !image.ColorKey.IsEmpty)
                throw budget.Unsupported("I47-image-mask-profile", source);
            if (!mask.Matte.IsEmpty)
            {
                var matteSpace=image.ColorSpace?.Kind==PdfRenderColorSpaceKind.Indexed?image.ColorSpace.Base:image.ColorSpace;
                if (mask.IsStencil || mask.Width != image.Width || mask.Height != image.Height || matteSpace is null||mask.Matte.Length != matteSpace.Components)
                    throw budget.Unsupported("I47-image-matte-profile", source);
                for(int i=0;i<mask.Matte.Length;i++)
                {
                    budget.Work(3);double component=mask.Matte.Span[i];
                    if(!double.IsFinite(component)||component<matteSpace.Domains.Span[2*i]||component>matteSpace.Domains.Span[2*i+1])
                        throw budget.Unsupported("I47-image-matte-profile",mask.Source);
                }
            }
        }
    }

    internal void ValidateImagePlane(PdfRenderImagePlane plane, bool mask)
    {
        budget.Check(); budget.Work(24);
        int bytes = plane.Precision <= 8 ? 1 : 2;
        if (plane.Width <= 0 || plane.Height <= 0 || plane.Components is <1 or >16
            || plane.Precision is < 1 or > 16 || plane.IsStencil && (plane.Precision != 1 || plane.Components != 1)
            || mask && plane.Components != 1 || plane.RowBytes != (long)plane.Width * plane.Components * bytes
            || (plane.Grid is { } grid ? (long)grid.Width * grid.Height * plane.Components : (long)plane.RowBytes * plane.Height) != plane.Samples.Length || plane.Decode.Length != 2 * plane.Components)
            throw budget.Unsupported("I47-image-sample-profile", plane.Source);
        foreach (double value in plane.Decode.Span)
        { budget.Work(1); if (!double.IsFinite(value)) throw budget.Unsupported("I47-image-decode-profile", plane.Source); }
        if (plane.IsStencil && !((plane.Decode.Span[0] == 0 && plane.Decode.Span[1] == 1)
            || (plane.Decode.Span[0] == 1 && plane.Decode.Span[1] == 0)))
            throw budget.Unsupported("I47-image-decode-profile", plane.Source);
        if (!plane.ColorKey.IsEmpty)
        {
            if (mask || plane.IsStencil || plane.ColorKey.Length != 2 * plane.Components)
                throw budget.Unsupported("I47-image-color-key-profile", plane.Source);
            int maximum = (1 << plane.Precision) - 1;
            for (int i = 0; i < plane.Components; i++)
            {
                budget.Work(3); int low = plane.ColorKey.Span[2 * i], high = plane.ColorKey.Span[2 * i + 1];
                if (low < 0 || high < low || high > maximum) throw budget.Unsupported("I47-image-color-key-profile", plane.Source);
            }
        }
    }

    [System.Runtime.CompilerServices.InlineArray(16)]
    internal struct ImageChannels { private double first; }
    internal struct ImageSample
    {
        internal ImageChannels Values;
        internal double Opacity;
        internal double First=>Values[0];
    }

    internal ImageSample SamplePlane(PdfRenderImagePlane plane, double u, double v, PdfRenderImagePlane? matteMask = null)
    {
        budget.Work(16);
        // Extend edge texels for a footprint pixel whose center lies outside the
        // unit square. Coverage, not sample clamping, owns the image's extent.
        double x = Math.Clamp(u, 0, 1) * plane.Width - .5;
        double y = (1 - Math.Clamp(v, 0, 1)) * plane.Height - .5;
        if (!plane.Interpolate)
        {
            int column = (int)Math.Clamp(Math.Floor(x + .5), 0, plane.Width - 1);
            int row = (int)Math.Clamp(Math.Floor(y + .5), 0, plane.Height - 1);
            return ImageTexel(plane, column, row, matteMask);
        }
        int lowX = (int)Math.Floor(x), lowY = (int)Math.Floor(y);
        double horizontal = x - lowX, vertical = y - lowY;
        int x0 = Math.Clamp(lowX, 0, plane.Width - 1), x1 = Math.Clamp(lowX + 1, 0, plane.Width - 1);
        int y0 = Math.Clamp(lowY, 0, plane.Height - 1), y1 = Math.Clamp(lowY + 1, 0, plane.Height - 1);
        var a = ImageTexel(plane, x0, y0, matteMask); var b = ImageTexel(plane, x1, y0, matteMask);
        var c = ImageTexel(plane, x0, y1, matteMask); var d = ImageTexel(plane, x1, y1, matteMask);
        double wa = (1 - horizontal) * (1 - vertical), wb = horizontal * (1 - vertical);
        double wc = (1 - horizontal) * vertical, wd = horizontal * vertical;
        budget.Work(32);
        wa *= a.Opacity; wb *= b.Opacity; wc *= c.Opacity; wd *= d.Opacity;
        double opacity = Math.Clamp(wa + wb + wc + wd, 0, 1);
        if (opacity == 0) return default;
        var result=new ImageSample{Opacity=opacity};
        int components=plane.ColorSpace?.Kind==PdfRenderColorSpaceKind.Indexed?plane.ColorSpace.Base!.Components:plane.Components;
        for(int i=0;i<components;i++)result.Values[i]=ImageBlend(a.Values[i],b.Values[i],c.Values[i],d.Values[i],wa,wb,wc,wd,opacity);
        return result;
    }

    private double ImageBlend(double a, double b, double c, double d, double wa, double wb, double wc, double wd, double opacity)
    {
        budget.Work(16);
        return Finite((wa * a + wb * b + wc * c + wd * d) / opacity);
    }

    internal ImageSample ImageTexel(PdfRenderImagePlane plane, int x, int y, PdfRenderImagePlane? matteMask = null)
    {
        int bytes = plane.Precision <= 8 ? 1 : 2, maximum = (1 << plane.Precision) - 1;
        int at;
        if (plane.Grid is { } grid)
        {
            budget.Work(4);
            int column = grid.Columns[x] - 1, row = grid.Rows[y] - 1;
            if (column < 0 || row < 0) throw new InvalidOperationException("Missing JPEG sample.");
            at = (row * grid.Width + column) * plane.Components;
        }
        else at = y * plane.RowBytes + x * plane.Components * bytes;
        budget.Work(4); bool transparent = !plane.ColorKey.IsEmpty;
        Span<int> raw = stackalloc int[16];
        for (int channel = 0; channel < plane.Components; channel++)
        {
            budget.Work(bytes + 4); int value = plane.Samples.Span[at++];
            if (bytes == 2) value = (value << 8) | plane.Samples.Span[at++];
            if (value > maximum) throw budget.Unsupported("I47-image-sample-profile", plane.Source);
            raw[channel] = value;
            if (!plane.ColorKey.IsEmpty)
                transparent &= value >= plane.ColorKey.Span[2 * channel] && value <= plane.ColorKey.Span[2 * channel + 1];
        }
        // All native components are compared before any Decode/color work.
        if (transparent) return default;
        double nativeAlpha = matteMask is null ? 1 : ImageTexel(matteMask, x, y).First;
        var result=new ImageSample{Opacity=1};
        for (int channel = 0; channel < plane.Components; channel++)
        {
            budget.Work(8); double factor = raw[channel] / (double)maximum;
            double decoded = Finite(plane.Decode.Span[2 * channel] * (1 - factor) + plane.Decode.Span[2 * channel + 1] * factor);
            if (matteMask is not null&&plane.ColorSpace?.Kind!=PdfRenderColorSpaceKind.Indexed)
            {
                // Native grids coincide here. Mask interpolation affects only
                // final alpha, never which native alpha reverses prematting.
                budget.Work(8); double matte = matteMask.Matte.Span[channel];
                decoded = RecoverImageMatte(decoded, matte, nativeAlpha,plane.ColorSpace!.Domains.Span[2*channel],plane.ColorSpace.Domains.Span[2*channel+1]);
            }
            double low=plane.ColorSpace is null?0:plane.ColorSpace.Domains.Span[2*channel],high=plane.ColorSpace is null?1:plane.ColorSpace.Domains.Span[2*channel+1];
            decoded = Math.Clamp(decoded,low,high);
            result.Values[channel]=decoded;
        }
        if(plane.ColorSpace is {Kind:PdfRenderColorSpaceKind.Indexed} indexed)
        {
            Span<double> expanded=stackalloc double[16];
            colorConverter!.ExpandIndexed(indexed,result.Values[0],expanded,plane.Source);
            for(int i=0;i<indexed.Base!.Components;i++)
            {
                budget.Work(1);double component=expanded[i];
                if(matteMask is not null)component=RecoverImageMatte(component,matteMask.Matte.Span[i],nativeAlpha,indexed.Base.Domains.Span[2*i],indexed.Base.Domains.Span[2*i+1]);
                result.Values[i]=component;
            }
        }
        return result;
    }
    private double RecoverImageMatte(double decoded, double matte, double alpha,double low,double high)
    {
        budget.Work(8);
        if (alpha == 0 || decoded == matte) return matte;
        // Clamp the restored component without overflowing a quotient that is
        // already provably outside0..1. No epsilon or alpha replacement is used.
        if (decoded < matte)
        {
            double difference = matte - decoded;
            if (difference >= Finite(matte-low) * alpha) return low;
            return Math.Clamp(Finite(matte - difference / alpha),low,high);
        }
        else
        {
            double difference = decoded - matte;
            if (difference >= Finite(high-matte) * alpha) return high;
            return Math.Clamp(Finite(matte + difference / alpha),low,high);
        }
    }

}
