namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfNavigationTarget?> SourceNavigationReadTarget(SourceNavigationContext context,
        Dictionary dictionary, bool required)
    {
        var destination = await SourceNavigationOptional(context, dictionary, "Dest").ConfigureAwait(false);
        var action = await SourceNavigationOptional(context, dictionary, "A").ConfigureAwait(false);
        if (destination is not null && action is not null) throw NavigationMalformed(context.Origin);
        if (destination is not null) return await SourceNavigationTarget(context, destination).ConfigureAwait(false);
        if (action is null) return null;
        context.Node();
        if (action is not Dictionary data) throw NavigationMalformed(context.Origin);
        await SourceNavigationReject(context, data, "Next", "AA").ConfigureAwait(false);
        var type = await SourceNavigationOptional(context, data, "Type").ConfigureAwait(false);
        if (type is not null && (type is not Name typeName || !Matches(typeName.Bytes, "Action")))
            throw NavigationMalformed(context.Origin);
        if (await SourceNavigationOptional(context, data, "S").ConfigureAwait(false) is not Name kind)
            throw NavigationMalformed(context.Origin);
        bool goTo = Matches(kind.Bytes, "GoTo"), uri = Matches(kind.Bytes, "URI");
        if (!goTo && !uri) throw NavigationUnsupported(context.Origin);
        foreach (var pair in data.Items)
        {
            budget.Work(1, context.Origin);
            if (Matches(pair.Key, "Type") || Matches(pair.Key, "S") || Matches(pair.Key, "Next")
                || (goTo && Matches(pair.Key, "D")) || (uri && (Matches(pair.Key, "URI") || Matches(pair.Key, "IsMap")))) continue;
            if (await context.Resolve(pair.Value).ConfigureAwait(false) is not Null) throw NavigationUnsupported(context.Origin);
        }
        if (goTo)
        {
            if (!TryGet(data, "D", out var raw)) throw NavigationMalformed(context.Origin);
            return await SourceNavigationTarget(context, raw).ConfigureAwait(false);
        }
        RequireEdition(1, context.Origin);
        if (await SourceNavigationOptional(context, data, "IsMap").ConfigureAwait(false) is { } map)
        {
            if (map is not Boolean flag) throw NavigationMalformed(context.Origin);
            if (flag.IsTrue) throw NavigationUnsupported(context.Origin);
        }
        if (await SourceNavigationOptional(context, data, "URI").ConfigureAwait(false) is not Text text)
            throw NavigationMalformed(context.Origin);
        foreach (byte item in text.Bytes)
        { budget.Work(1, context.Origin); if (item > 127) throw NavigationUnsupported(context.Origin); }
        string value = SourceNavigationText(context, text);
        if (!NavigationValueData.ValidUri(value, steps => budget.Work(steps, context.Origin)))
            throw NavigationUnsupported(context.Origin);
        context.Reserve(128, true);
        return new PdfUriTarget(value);
    }
}
