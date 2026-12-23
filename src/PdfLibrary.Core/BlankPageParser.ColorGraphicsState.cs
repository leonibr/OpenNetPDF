namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool IsColorGraphicsStateKey(byte[] key)
        => Matches(key, "OP") || Matches(key, "op") || Matches(key, "OPM") || Matches(key, "RI");

    private PdfRenderingIntent ReadSourceRenderingIntent(Value value, long origin)
    {
        budget.Work(1, origin);
        if (value is not Name name) throw MalformedColor(origin);
        budget.Work(name.Bytes.Length, origin);
        if (Matches(name.Bytes, "AbsoluteColorimetric")) return PdfRenderingIntent.AbsoluteColorimetric;
        if (Matches(name.Bytes, "Perceptual")) return PdfRenderingIntent.Perceptual;
        if (Matches(name.Bytes, "Saturation")) return PdfRenderingIntent.Saturation;
        // Unknown well-formed names have this normative interpretation. The
        // original Name remains in the native source graph for copying.
        return PdfRenderingIntent.RelativeColorimetric;
    }

    private int ReadSourceOverprintMode(Value value, long origin)
    {
        budget.Work(1, origin); RequireEdition(3, origin);
        return value is Number { Integer: { } integer } && integer is 0 or 1
            ? (int)integer : throw MalformedColor(origin);
    }

    private SourceTransparency ReadSourceColorGraphicsState(Dictionary dictionary,
        SourceTransparency current, long origin)
    {
        bool? stroke = null, fill = null; int? mode = null; PdfRenderingIntent? intent = null;
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin); if (!IsColorGraphicsStateKey(pair.Key)) continue;
            var value = ResolveTextValue(pair.Value);
            if (value is Null) continue;
            if (Matches(pair.Key, "OP"))
            { RequireEdition(2, origin); stroke = TransparencyBoolean(value, origin); }
            else if (Matches(pair.Key, "op"))
            { RequireEdition(3, origin); fill = TransparencyBoolean(value, origin); }
            else if (Matches(pair.Key, "OPM")) mode = ReadSourceOverprintMode(value, origin);
            else { RequireEdition(3, origin); intent = ReadSourceRenderingIntent(value, origin); }
        }
        return ApplySourceColorGraphicsState(current, stroke, fill, mode, intent);
    }

    private async ValueTask<SourceTransparency> ReadSourceColorGraphicsStateAsync(Dictionary dictionary,
        SourceTransparency current, long origin)
    {
        budget.Check(origin); budget.Storage(512, origin);
        Value? value = null;
        try
        {
            bool? stroke = null, fill = null; int? mode = null; PdfRenderingIntent? intent = null;
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin); if (!IsColorGraphicsStateKey(pair.Key)) continue;
                value = await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false);
                if (value is Null) { value = null; continue; }
                if (Matches(pair.Key, "OP"))
                { RequireEdition(2, origin); stroke = TransparencyBoolean(value, origin); }
                else if (Matches(pair.Key, "op"))
                { RequireEdition(3, origin); fill = TransparencyBoolean(value, origin); }
                else if (Matches(pair.Key, "OPM")) mode = ReadSourceOverprintMode(value, origin);
                else { RequireEdition(3, origin); intent = ReadSourceRenderingIntent(value, origin); }
                value = null;
            }
            return ApplySourceColorGraphicsState(current, stroke, fill, mode, intent);
        }
        finally
        { value = null; dictionary = null!; current = default; budget.ReleaseStorage(512); }
    }

    private static SourceTransparency ApplySourceColorGraphicsState(SourceTransparency current,
        bool? stroke, bool? fill, int? mode, PdfRenderingIntent? intent)
        => current with
        {
            StrokeOverprint = stroke ?? current.StrokeOverprint,
            // An effective op entry wins independently of dictionary order;
            // otherwise OP applies to both painting categories (Table58).
            FillOverprint = fill ?? stroke ?? current.FillOverprint,
            OverprintMode = mode ?? current.OverprintMode,
            Intent = intent ?? current.Intent
        };
}
