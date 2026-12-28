namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Only the page's root may be an array. Its members remain individual
    // stream references and are consumed by one continuous lexical program.
    private Value ReadContentsRoot(Value value)
    {
        budget.Work(1);
        if (value is Array) return value;
        if (value is not Reference) throw budget.Malformed();
        var resolved = ResolveTextValue(value, allowStreamHeader: true);
        return resolved is Array ? resolved : resolved is Dictionary ? value : throw budget.Malformed();
    }

    private async ValueTask<Value> ReadContentsRootAsync(Value value)
    {
        budget.Storage(512);
        try
        {
            budget.Work(1);
            if (value is Array) return value;
            if (value is not Reference) throw budget.Malformed();
            var resolved = await ResolveAsyncResourceValue(value, allowStreamHeader: true).ConfigureAwait(false);
            return resolved is Array ? resolved : resolved is Dictionary ? value : throw budget.Malformed();
        }
        finally { value = null!; budget.ReleaseStorage(512); }
    }
}
