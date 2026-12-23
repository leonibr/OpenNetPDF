namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfPageLabelRange[]> SourceNavigationLabels(SourceNavigationContext context, Dictionary catalog)
    {
        var ranges = new List<PdfPageLabelRange>();
        try
        {
            if (!TryGet(catalog, "PageLabels", out var raw) || await context.Resolve(raw).ConfigureAwait(false) is Null)
                return [];
            RequireEdition(3, context.Origin);
            var entries = await SourceNavigationTree(context, raw, false).ConfigureAwait(false);
            if (entries.Count == 0) throw NavigationMalformed(context.Origin);
            for (int i = 0; i < entries.Count; i++)
            {
                context.Node();
                long index = ((Number)entries[i].Key).Integer!.Value;
                if (index >= context.Pages.Count || (i == 0 && index != 0)) throw NavigationMalformed(context.Origin);
                if (await context.Resolve(entries[i].Entry).ConfigureAwait(false) is not Dictionary dictionary)
                    throw NavigationMalformed(context.Origin);
                PdfPageLabelStyle style = PdfPageLabelStyle.None;
                var styleValue = await SourceNavigationOptional(context, dictionary, "S").ConfigureAwait(false);
                if (styleValue is not null)
                {
                    if (styleValue is not Name name) throw NavigationMalformed(context.Origin);
                    if (Matches(name.Bytes, "D")) style = PdfPageLabelStyle.Decimal;
                    else if (Matches(name.Bytes, "R")) style = PdfPageLabelStyle.UpperRoman;
                    else if (Matches(name.Bytes, "r")) style = PdfPageLabelStyle.LowerRoman;
                    else if (Matches(name.Bytes, "A")) style = PdfPageLabelStyle.UpperLetters;
                    else if (Matches(name.Bytes, "a")) style = PdfPageLabelStyle.LowerLetters;
                    else throw NavigationMalformed(context.Origin);
                }
                string prefix = "";
                if (await SourceNavigationOptional(context, dictionary, "P").ConfigureAwait(false) is { } text)
                    prefix = SourceNavigationText(context, text);
                long start = 1;
                if (await SourceNavigationOptional(context, dictionary, "St").ConfigureAwait(false) is { } startValue)
                {
                    if (startValue is not Number number) throw NavigationMalformed(context.Origin);
                    if (number.Integer is not { } integer)
                    {
                        bool integerToken = number.SourceToken is { Length: > 0 };
                        if (number.SourceToken is { } token)
                            for (int p = 0; p < token.Length; p++)
                            {
                                budget.Work(1, context.Origin);
                                if (token[p] is not (>= '0' and <= '9') && !(p == 0 && token[p] is '+' or '-')) integerToken = false;
                            }
                        if (integerToken && number.SourceToken![0] != '-') throw NavigationUnsupported(context.Origin);
                        throw NavigationMalformed(context.Origin);
                    }
                    if (integer <= 0) throw NavigationMalformed(context.Origin);
                    start = integer;
                }
                if (style == PdfPageLabelStyle.None && start != 1) throw NavigationUnsupported(context.Origin);
                long end = i + 1 < entries.Count ? ((Number)entries[i + 1].Key).Integer!.Value : context.Pages.Count;
                if (style != PdfPageLabelStyle.None && start > long.MaxValue - (end - index - 1))
                    throw NavigationUnsupported(context.Origin);
                context.Reserve(128, true);
                context.Add(ranges, new((int)index, style, prefix, start), context.Limits.MaxNavigationNodes);
            }
            entries.Clear();
            return context.Snapshot(ranges);
        }
        finally { ranges.Clear(); }
    }

    private PdfPageLabel[] SourceNavigationDisplayLabels(SourceNavigationContext context, PdfPageLabelRange[] ranges)
    {
        context.Reserve(checked(128L + 16L * context.Pages.Count), true);
        var result = new PdfPageLabel[context.Pages.Count];
        int selected = 0;
        for (int page = 0; page < result.Length; page++)
        {
            context.Node();
            while (selected + 1 < ranges.Length && ranges[selected + 1].StartPageIndex <= page) selected++;
            var range = ranges.Length == 0 ? null : ranges[selected];
            long number = range is null ? page + 1L : range.Style == PdfPageLabelStyle.None
                ? 1 : checked(range.StartNumber + page - range.StartPageIndex);
            string text = NavigationValueData.FormatLabel(range?.Style ?? PdfPageLabelStyle.Decimal,
                range?.Prefix ?? "", number, context.Limits.MaxNavigationTextBytes - context.TextBytes,
                steps => budget.Work(steps, context.Origin),
                bytes => { if (bytes >= 0) budget.Storage(bytes, context.Origin); else budget.ReleaseStorage(-bytes); },
                limit => budget.Limit(limit, context.Origin), out long storage, out long utf8Bytes);
            context.Data.AdoptSnapshot(storage); context.TextBytes += utf8Bytes;
            context.Reserve(128, true); result[page] = new(page, text);
        }
        return result;
    }
}
