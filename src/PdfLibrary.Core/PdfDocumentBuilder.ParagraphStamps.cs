using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public void AddShapedParagraphStamp(int pageIndex, PdfShapedParagraph paragraph, decimal lineHeight,
        PdfTextStampOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var layer = options?.Layer ?? PdfStampLayer.Overlay;
        var x = options?.X ?? 0; var y = options?.Y ?? 0; var size = options?.FontSize ?? 12;
        var rotation = options?.Rotation ?? 0;
        var red = options?.Red ?? 0; var green = options?.Green ?? 0; var blue = options?.Blue ?? 0;
        if (layer is not PdfStampLayer.Overlay and not PdfStampLayer.Underlay) throw new ArgumentOutOfRangeException(nameof(options));
        ShapedScalar(x, nameof(options.X)); ShapedScalar(y, nameof(options.Y)); ShapedScalar(size, nameof(options.FontSize), true);
        ShapedScalar(lineHeight, nameof(lineHeight), true);
        if (rotation < -360 || rotation > 360 || decimal.Round(rotation, 6) != rotation) throw new ArgumentOutOfRangeException(nameof(options.Rotation));
        Channel(red); Channel(green); Channel(blue);
        rotation = (rotation % 360 + 360) % 360;
        var (cosine, sine) = rotation switch
        {
            0 => (1m, 0m), 90 => (0m, 1m), 180 => (-1m, 0m), 270 => (0m, -1m),
            _ => (decimal.Round((decimal)Math.Cos((double)rotation * Math.PI / 180), 6, MidpointRounding.ToEven),
                decimal.Round((decimal)Math.Sin((double)rotation * Math.PI / 180), 6, MidpointRounding.ToEven))
        };
        AppendParagraph(null, paragraph, 0, 0, size, lineHeight,
            new(pageIndex, layer, x, y, cosine, sine, red, green, blue), cancellationToken);
        static void Channel(decimal value)
        { if (value < 0 || value > 1 || decimal.Round(value, 6) != value) throw new ArgumentOutOfRangeException(nameof(options)); }
    }

    private IEnumerable<string> ParagraphStampFragments(TextStamp stamp, Action<long> charge, bool admission = false)
    {
        string Number(decimal value) { charge(64); return decimal.Round(value, 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture); }
        yield return "q\n/" + stamp.Transparency.ResourceKey + " gs\n" + Number(stamp.Red) + " " + Number(stamp.Green) + " " + Number(stamp.Blue) + " rg\n";
        yield return Number(stamp.Cosine) + " " + Number(stamp.Sine) + " " + Number(-stamp.Sine) + " " + Number(stamp.Cosine) + " " + Number(stamp.X) + " " + Number(stamp.Y) + " cm\n";
        foreach (var fragment in ParagraphCommandFragments(stamp.Paragraph!, charge, admission)) yield return fragment;
        yield return "Q\n";
    }
}
