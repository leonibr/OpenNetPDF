using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private const int GeometryFormatCapacity = 16_384;
    private int geometryPageCount;
    private int FormattingCapacity => geometryPageCount != 0 ? GeometryFormatCapacity : stampedPageCount == 0 && !HasTransparency ? 256 : 2048;

    private static int AppendPageGeometry(Span<char> buffer, int offset, Page page, Action<long> charge,
        PdfDocumentBuilder? producer = null, long? origin = null)
    {
        offset = Append(buffer, offset, "/MediaBox ");
        if (page.Geometry is not { } geometry)
        {
            offset = Append(buffer, offset, "[0 0 ");
            offset = AppendNumber(buffer, offset, page.Width);
            offset = Append(buffer, offset, " ");
            offset = AppendNumber(buffer, offset, page.Height);
            return AppendPageTransparencyGroup(buffer, Append(buffer, offset, "]"), page, producer, origin);
        }
        offset = AppendBox(buffer, offset, geometry.MediaBox, charge);
        offset = Append(buffer, offset, " /CropBox ");
        offset = AppendBox(buffer, offset, geometry.CropBox, charge);
        offset = Append(buffer, offset, " /Rotate ");
        offset = AppendNumber(buffer, offset, geometry.Rotation);
        if (geometry.ExplicitBleedBox is { } bleed)
        { offset = Append(buffer, offset, " /BleedBox "); offset = AppendBox(buffer, offset, bleed, charge); }
        if (geometry.ExplicitTrimBox is { } trim)
        { offset = Append(buffer, offset, " /TrimBox "); offset = AppendBox(buffer, offset, trim, charge); }
        if (geometry.ExplicitArtBox is { } art)
        { offset = Append(buffer, offset, " /ArtBox "); offset = AppendBox(buffer, offset, art, charge); }
        return AppendPageTransparencyGroup(buffer, offset, page, producer, origin);
    }

    private static int AppendBox(Span<char> buffer, int offset, PdfPageBox box, Action<long> charge)
    {
        offset = Append(buffer, offset, "[");
        offset = AppendCoordinate(buffer, offset, box.Left, charge); offset = Append(buffer, offset, " ");
        offset = AppendCoordinate(buffer, offset, box.Bottom, charge); offset = Append(buffer, offset, " ");
        offset = AppendCoordinate(buffer, offset, box.Right, charge); offset = Append(buffer, offset, " ");
        offset = AppendCoordinate(buffer, offset, box.Top, charge);
        return Append(buffer, offset, "]");
    }

    private static int AppendCoordinate(Span<char> buffer, int offset, double value, Action<long> charge)
    {
        charge(384); // Maximum finite double decimal expansion and bounded formatting work.
        // PDF numbers have no exponent syntax. Expand the bounded round-trip form
        // rather than rounding fractional/small coordinates to a fixed precision.
        if (value == 0) return Append(buffer, offset, "0");
        Span<char> text = stackalloc char[32];
        if (!value.TryFormat(text, out var length, "R", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Coordinate formatting capacity exceeded.");
        text = text[..length];
        var exponentAt = text.IndexOf('E');
        if (exponentAt < 0) return Append(buffer, offset, text);
        var exponent = int.Parse(text[(exponentAt + 1)..], CultureInfo.InvariantCulture);
        var mantissa = text[..exponentAt];
        if (mantissa[0] == '-') { offset = Append(buffer, offset, "-"); mantissa = mantissa[1..]; }
        var point = mantissa.IndexOf('.');
        if (point < 0) point = mantissa.Length;
        point += exponent;
        Span<char> digits = stackalloc char[24];
        var count = 0;
        foreach (var character in mantissa) if (character != '.') digits[count++] = character;
        if (point <= 0)
        {
            offset = Append(buffer, offset, "0.");
            for (var i = 0; i < -point; i++) offset = Append(buffer, offset, "0");
            return Append(buffer, offset, digits[..count]);
        }
        for (var i = 0; i < Math.Max(point, count); i++)
        {
            if (i == point) offset = Append(buffer, offset, ".");
            buffer[offset++] = i < count ? digits[i] : '0';
        }
        return offset;
    }
}
