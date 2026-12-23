namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Scope512 includes the two borrowed page dictionaries and restoration bookkeeping.
    private sealed class AsyncResourceScope
    {
        internal Dictionary? Current, Root;
        internal void Clear() { Current = Root = null; }
    }
    private async ValueTask<Value> ResolveAsyncResourceValue(Value value, bool allowStreamHeader = false)
    {
        budget.Storage(512);
        try
        {
            budget.Work(1);
            if (value is Reference reference) return await ResolveAsync(reference, 0, allowStreamHeader: allowStreamHeader).ConfigureAwait(false);
            return value;
        }
        finally { value = null!; budget.ReleaseStorage(512); }
    }
    private async ValueTask<Dictionary?> ReadAsyncTextResources(Value? value)
    {
        budget.Storage(512);
        Dictionary? dictionary = null, objects = null, fonts = null;
        try
        {
            if (value is null or Null) return null;
            dictionary = RequireDictionary(await ResolveAsyncResourceValue(value).ConfigureAwait(false));
            BindTransparencyResourceScope(dictionary, value);
            await ReadSourceDefaultColorSpacesAsync(dictionary, 0).ConfigureAwait(false);
            await ReadPatternResourcesAsync(dictionary, 0).ConfigureAwait(false);
            await ReadOptionalPropertyResourcesAsync(dictionary, 0).ConfigureAwait(false);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1);
                if (pair.Value is Null) continue;
                if (Matches(pair.Key, "Pattern") || Matches(pair.Key, "Shading") || Matches(pair.Key, "Properties")) continue;
                if (Matches(pair.Key, "XObject"))
                {
                    objects = RequireDictionary(await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false));
                    foreach (var item in objects.Items)
                    {
                        budget.Work(1);
                        if (item.Value is not Reference reference || !TryAsyncEntry(reference.Object, out var entry)
                            || !entry.InUse || entry.Generation != reference.Generation) throw budget.Malformed();
                        QueueTransparencyResource(reference, dictionary, false, entry.Offset);
                    }
                    objects = null;
                    continue;
                }
                if (Matches(pair.Key, "ColorSpace"))
                { await ReadTransparencyColorResourcesAsync(RequireDictionary(await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false)), dictionary, 0).ConfigureAwait(false); continue; }
                if (Matches(pair.Key, "ExtGState"))
                {
                    var states = RequireDictionary(await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false));
                    foreach (var state in states.Items)
                    { budget.Work(1); _ = await ReadTransparencyStateAsync(state.Value, SourceTransparency.Initial, TextMatrix.Identity, 0, TransparencyStateIdentity(state.Value, dictionary, state.Key, 0, pair.Value)).ConfigureAwait(false); }
                    continue;
                }
                if (Matches(pair.Key, "ProcSet"))
                {
                    if (await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false) is not Array names) throw budget.Malformed();
                    foreach (var item in names.Items) { budget.Work(1); if (item is not Name) throw budget.Malformed(); }
                    continue;
                }
                if (!Matches(pair.Key, "Font")) throw budget.Unsupported();
                fonts = RequireDictionary(await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false));
                foreach (var font in fonts.Items)
                {
                    budget.Work(1);
                    var definition = RequireDictionary(await ResolveAsyncResourceValue(font.Value).ConfigureAwait(false));
                    if (currentTransparencyResource is not null && importCopier is null)
                    {
                        var dispatcher = CreateAsyncReplayDispatcher(); Exception? primary = null;
                        try { _ = await ReadAsyncSimpleTextFont(definition, dispatcher).ConfigureAwait(false); }
                        catch (Exception error) { primary = error; throw; }
                        finally
                        {
                            try { await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
                            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                        }
                    }
                }
                fonts = null;
            }
            return dictionary.Items.Count == 0 ? null : dictionary;
        }
        finally { dictionary = objects = fonts = null; value = null; budget.ReleaseStorage(512); }
    }
}
