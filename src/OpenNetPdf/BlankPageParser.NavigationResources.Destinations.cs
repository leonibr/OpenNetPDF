namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private readonly record struct SourceNavigationDestination(PdfDestination? Destination, string? Name);

    private async ValueTask SourceNavigationNames(SourceNavigationContext context, Dictionary catalog)
    {
        var all = new List<SourceNavigationName>();
        try
        {
            if (await SourceNavigationOptional(context, catalog, "Dests").ConfigureAwait(false) is { } legacy)
            {
                RequireEdition(1, context.Origin);
                if (legacy is not Dictionary dictionary) throw NavigationMalformed(context.Origin);
                foreach (var pair in dictionary.Items)
                {
                    context.Node(); context.Reserve(64);
                    Add(new Name(pair.Key), pair.Value);
                }
            }
            if (await SourceNavigationOptional(context, catalog, "Names").ConfigureAwait(false) is { } namesValue)
            {
                if (namesValue is not Dictionary names) throw NavigationMalformed(context.Origin);
                foreach (var pair in names.Items)
                {
                    budget.Work(1, context.Origin);
                    if (sanitizationActionsSelected && Matches(pair.Key, "JavaScript"))
                    {
                        CaptureSanitizationJavaScriptNameTreeOwner(pair.Value, context.Origin);
                        continue;
                    }
                    if (!Matches(pair.Key, "Dests") && !Matches(pair.Key, "EmbeddedFiles") && await context.Resolve(pair.Value).ConfigureAwait(false) is not Null)
                        throw NavigationUnsupported(context.Origin);
                }
                if (TryGet(names, "Dests", out var tree) && await context.Resolve(tree).ConfigureAwait(false) is not Null)
                {
                    RequireEdition(2, context.Origin);
                    var entries = await SourceNavigationTree(context, tree, true).ConfigureAwait(false);
                    foreach (var entry in entries) Add(entry.Key, entry.Entry);
                    entries.Clear();
                }
            }

            // Resolve alias chains with explicit frames. An alias must eventually
            // name a real local page; no recursion and no unresolved named value.
            var pending = new List<SourceNavigationName>();
            foreach (var start in all)
            {
                if (start.State == 2) continue;
                var current = start;
                PdfDestination destination;
                while (true)
                {
                    context.Depth(pending.Count + 1);
                    if (current.State == 1) throw NavigationMalformed(context.Origin);
                    if (current.State == 2) { destination = current.Destination!; break; }
                    current.State = 1; context.Add(pending, current, context.Limits.MaxNavigationNodes);
                    var parsed = await SourceNavigationReadDestination(context, current.Raw).ConfigureAwait(false);
                    if (parsed.Destination is { } direct) { destination = direct; break; }
                    if (!context.NameIndex.TryGetValue(parsed.Name!, out var next)) throw NavigationMalformed(context.Origin);
                    current = next;
                }
                for (int i = pending.Count - 1; i >= 0; i--)
                { budget.Work(1, context.Origin); pending[i].Destination = destination; pending[i].State = 2; }
                pending.Clear();
            }
            foreach (var item in all)
            {
                budget.Work(1, context.Origin);
                var canonical = context.NameIndex[item.Name];
                if (ReferenceEquals(canonical, item)) context.Add(context.Names, item, context.Limits.MaxNavigationNodes);
                else if (canonical.Destination != item.Destination) throw NavigationUnsupported(context.Origin);
            }
            pending.Clear();
        }
        finally { all.Clear(); }

        void Add(Value key, Value raw)
        {
            context.Node();
            var name = SourceNavigationText(context, key, true);
            byte[] bytes = key is Text text ? text.Bytes : ((Name)key).Bytes;
            // Equal decoded names can come from different valid encodings.
            // Exact duplicate byte keys remain malformed, independent of value.
            if (context.NameIndex.TryGetValue(name, out var existing))
            {
                foreach (var prior in all)
                {
                    budget.Work(1, context.Origin);
                    if (SourceNavigationCompareBytes(context, bytes, prior.Bytes) == 0)
                        throw NavigationMalformed(context.Origin);
                }
            }
            context.Reserve(256);
            var item = new SourceNavigationName(name, bytes, raw);
            context.Add(all, item, context.Limits.MaxNavigationNodes);
            if (existing is null) { context.Reserve(256); context.NameIndex.Add(name, item); }
        }
    }

    private async ValueTask<SourceNavigationDestination> SourceNavigationReadDestination(SourceNavigationContext context, Value raw)
    {
        var visited = new HashSet<Dictionary>(ReferenceEqualityComparer.Instance);
        try
        {
            Value value = raw;
            for (int depth = 1; ; depth++)
            {
                context.Depth(depth); context.Node();
                value = await context.Resolve(value).ConfigureAwait(false);
                if (value is Name or Text)
                {
                    if (value is Text) RequireEdition(2, context.Origin); else RequireEdition(1, context.Origin);
                    return new(null, SourceNavigationText(context, value, true));
                }
                if (value is Dictionary dictionary)
                {
                    context.Reserve(128);
                    if (!visited.Add(dictionary) || !TryGet(dictionary, "D", out value!) || value is Null)
                        throw NavigationMalformed(context.Origin);
                    continue;
                }
                if (value is not Array array || array.Items.Count < 2 || array.Items[0] is not Reference page
                    || !context.PageIndex.TryGetValue((page.Object, page.Generation), out int pageIndex)
                    || await context.Resolve(array.Items[1]).ConfigureAwait(false) is not Name kind)
                    throw NavigationMalformed(context.Origin);
                PdfDestinationKind fit;
                if (Matches(kind.Bytes, "XYZ")) fit = PdfDestinationKind.Xyz;
                else if (Matches(kind.Bytes, "Fit")) fit = PdfDestinationKind.Fit;
                else if (Matches(kind.Bytes, "FitH")) fit = PdfDestinationKind.FitH;
                else if (Matches(kind.Bytes, "FitV")) fit = PdfDestinationKind.FitV;
                else if (Matches(kind.Bytes, "FitR")) fit = PdfDestinationKind.FitR;
                else if (Matches(kind.Bytes, "FitB")) fit = PdfDestinationKind.FitB;
                else if (Matches(kind.Bytes, "FitBH")) fit = PdfDestinationKind.FitBH;
                else if (Matches(kind.Bytes, "FitBV")) fit = PdfDestinationKind.FitBV;
                else throw NavigationMalformed(context.Origin);
                if (fit is PdfDestinationKind.FitB or PdfDestinationKind.FitBH or PdfDestinationKind.FitBV)
                    RequireEdition(1, context.Origin);
                int expected = fit switch { PdfDestinationKind.Xyz => 5, PdfDestinationKind.FitR => 6,
                    PdfDestinationKind.Fit or PdfDestinationKind.FitB => 2, _ => 3 };
                if (array.Items.Count != expected) throw NavigationMalformed(context.Origin);
                double? left = null, bottom = null, right = null, top = null, zoom = null;
                if (fit == PdfDestinationKind.Xyz)
                { left = await Coordinate(2).ConfigureAwait(false); top = await Coordinate(3).ConfigureAwait(false); zoom = await Coordinate(4).ConfigureAwait(false); }
                else if (fit is PdfDestinationKind.FitH or PdfDestinationKind.FitBH) top = await Coordinate(2).ConfigureAwait(false);
                else if (fit is PdfDestinationKind.FitV or PdfDestinationKind.FitBV) left = await Coordinate(2).ConfigureAwait(false);
                else if (fit == PdfDestinationKind.FitR)
                {
                    left = await Coordinate(2).ConfigureAwait(false); bottom = await Coordinate(3).ConfigureAwait(false);
                    right = await Coordinate(4).ConfigureAwait(false); top = await Coordinate(5).ConfigureAwait(false);
                }
                context.Reserve(256, true);
                var result = new PdfDestination(pageIndex, fit, left, bottom, right, top, zoom);
                if (!NavigationValueData.ValidDestination(result, context.Pages.Count, steps => budget.Work(steps, context.Origin)))
                    throw NavigationMalformed(context.Origin);
                return new(result, null);

                async ValueTask<double?> Coordinate(int at)
                {
                    var coordinate = await context.Resolve(array.Items[at]).ConfigureAwait(false);
                    return coordinate is Null ? null : coordinate is Number number && double.IsFinite(number.Real)
                        ? number.Real : throw NavigationMalformed(context.Origin);
                }
            }
        }
        finally { visited.Clear(); raw = null!; }
    }

    private async ValueTask<PdfNavigationTarget> SourceNavigationTarget(SourceNavigationContext context, Value raw)
    {
        var parsed = await SourceNavigationReadDestination(context, raw).ConfigureAwait(false);
        context.Reserve(128, true);
        if (parsed.Destination is { } destination) return new PdfPageDestinationTarget(destination);
        if (!context.NameIndex.TryGetValue(parsed.Name!, out var named) || named.Destination is null)
            throw NavigationMalformed(context.Origin);
        return new PdfNamedDestinationTarget(parsed.Name!);
    }
}
