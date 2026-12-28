using System.Diagnostics;
using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Measures serialized glyph advances without registering text or subset glyph use.</summary>
    public PdfTextMeasurement MeasureText(PdfFont font, string text, decimal fontSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(font); ArgumentNullException.ThrowIfNull(text);
        if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("Font belongs to a different builder.", nameof(font));
        if (fontSize <= 0 || fontSize > 1_000_000m || decimal.Round(fontSize, 6) != fontSize)
            throw new ArgumentOutOfRangeException(nameof(fontSize));
        EnterOperation(access: AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(cancellationToken, started, options.Deadline, "MeasureText");
            ChargeContentWork(1, ref work, "MeasureText");
            if (text.Length > options.MaxTextCodeUnitsPerRun) throw ContentLimit("MaxTextCodeUnitsPerRun", "MeasureText");
            var metrics = font.Metrics ?? throw new PdfException("UnsupportedFeature", "MeasureText", featureId: "PDF-012");
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 256, "MaxAccountedStorageBytes", "MeasureText");
            decimal advance = 0;
            for (var i = 0; i < text.Length; i++)
            {
                CheckBoundary(cancellationToken, started, options.Deadline, "MeasureText");
                ChargeContentWork(33, ref work, "MeasureText");
                var code = text[i];
                if (code is < ' ' or > '~' || metrics.Glyphs[code - 32] == 0)
                    throw new PdfException("UnsupportedFeature", "MeasureText", featureId: "PDF-012");
                advance = checked(advance + SerializedMetric(metrics.Widths[code - 32]) * fontSize / 1000m);
            }
            ChargeContentWork(96, ref work, "MeasureText");
            var ascent = SerializedMetric(metrics.Ascent) * fontSize / 1000m;
            var descent = SerializedMetric(metrics.Descent) * fontSize / 1000m;
            return new(advance, decimal.Ceiling(ascent * 1_000_000m) / 1_000_000m,
                decimal.Floor(descent * 1_000_000m) / 1_000_000m);
        }
        finally { ExitOperation(); }
    }

    /// <summary>Measures individual Unicode glyph advances in 1000-em units using an admitted OpenType TrueType font.</summary>
    /// <remarks>A missing glyph has a null advance. The result excludes shaping, kerning, and ligatures.</remarks>
    public decimal?[] MeasureUnicodeGlyphs(PdfFont font, ReadOnlySpan<int> scalars, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(font);
        const string operation = "MeasureUnicodeGlyphs";
        EnterOperation(access: AuthorizationAccess.Facts);
        var started = Stopwatch.GetTimestamp();
        long work = 0;
        try
        {
            ThrowIfDisposed();
            Check();
            if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("Font belongs to a different builder.", nameof(font));
            if (font.Unicode is not { } unicode) throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-012");
            if (scalars.Length > options.MaxTextCodeUnitsPerRun) throw ContentLimit("MaxTextCodeUnitsPerRun", operation);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, ArrayStorage(scalars.Length, 24), "MaxAccountedStorageBytes", operation);
            Charge(scalars.Length);
            var advances = new decimal?[scalars.Length];
            for (int index = 0; index < scalars.Length; index++)
            {
                var scalar = scalars[index];
                if (!System.Text.Rune.IsValid(scalar)) throw new ArgumentOutOfRangeException(nameof(scalars));
                var glyph = unicode.GlyphForScalar(scalar, Charge, Check);
                if (glyph != 0) advances[index] = unicode.AdvanceUnits(glyph) * 1000m / unicode.Facts.UnitsPerEm;
            }
            Check();
            return advances;
        }
        finally { ExitOperation(); }

        void Check() => CheckBoundary(cancellationToken, started, options.Deadline, operation);
        void Charge(long amount) => ChargeContentWork(amount, ref work, operation);
    }

    private static decimal SerializedMetric(decimal value)
    {
        Span<char> buffer = stackalloc char[32];
        var count = Scalar(value, buffer);
        return decimal.Parse(buffer[..count], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture);
    }
}
