namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private void ReadSourceLinkAppearances(Dictionary link, long origin)
        => ReadSourceLinkAppearances(link, null, origin);

    private void ReadSourceLinkAppearances(Dictionary link, Dictionary? inheritedResources, long origin)
    {
        var pending = ReadSourceLinkAppearancesCore(link, inheritedResources, origin, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous appearance admission suspended.");
        pending.GetAwaiter().GetResult();
    }

    private ValueTask ReadSourceLinkAppearancesAsync(Dictionary link, long origin)
        => ReadSourceLinkAppearancesAsync(link, null, origin);

    private ValueTask ReadSourceLinkAppearancesAsync(Dictionary link, Dictionary? inheritedResources, long origin)
        => ReadSourceLinkAppearancesCore(link, inheritedResources, origin, true);

    // AP entries have one optional state-dictionary layer. Actual content and
    // nested resource admission belongs to the existing bounded Form graph, not
    // another recursive appearance walker. Native AP/AS values remain untouched.
    private async ValueTask ReadSourceLinkAppearancesCore(Dictionary link,
        Dictionary? inheritedResources, long origin, bool asynchronous, bool annotation = false,Reference? sourceOwner=null)
    {
        budget.Check(origin); budget.Storage(2048, origin);
        Dictionary? appearances = null;
        Value? appearanceState = null;
        var previousNode = currentTransparencyResource;
        var previousStructureOwner=structureAppearanceAdmissionOwner;
        structureAppearanceAdmissionOwner=sourceOwner;
        try
        {
            if (!TryGet(link, "AP", out var raw)) return;
            appearances = await AppearanceDictionary(raw).ConfigureAwait(false);
            if (appearances is null) return;
            RequireEdition(2, origin);
            if (TryGet(link, "AS", out var rawState))
            {
                appearanceState = await Resolve(rawState).ConfigureAwait(false);
                if (appearanceState is Null) appearanceState = null;
                else if (appearanceState is not Name) throw NavigationMalformed(origin);
            }
            // These are independent roots. Do not attach an AP to whichever
            // resource happened to be current when the page parser returned.
            currentTransparencyResource = null;
            bool normal = false, hasStateDictionary = false;
            foreach (var pair in appearances.Items)
            {
                budget.Work(1, origin);
                bool isNormal = Matches(pair.Key, "N");
                if (!isNormal && !Matches(pair.Key, "R") && !Matches(pair.Key, "D"))
                {
                    if (await Resolve(pair.Value).ConfigureAwait(false) is not Null) throw NavigationUnsupported(origin);
                    continue;
                }
                var kind=isNormal?PdfStructureAppearanceKind.Normal:Matches(pair.Key,"R")?PdfStructureAppearanceKind.Rollover:PdfStructureAppearanceKind.Down;
                bool present = await AppearanceEntry(pair.Value,kind).ConfigureAwait(false);
                if (isNormal) normal = present;
            }
            if (!annotation && (!normal || hasStateDictionary && appearanceState is null)) throw NavigationMalformed(origin);
            // AS is allowed not to match any state (ISO 12.5.5); keep the
            // original name and admit every stream, including inactive states.
            if (asynchronous) await ValidateQueuedTransparencyResourcesAsync().ConfigureAwait(false);
            else ValidateQueuedTransparencyResources();
            budget.Check(origin);

            async ValueTask<bool> AppearanceEntry(Value entry,PdfStructureAppearanceKind kind)
            {
                budget.Work(1, origin);
                Dictionary? states = null;
                try
                {
                    if (entry is Null) return false;
                    if (entry is Reference reference)
                    {
                        var header = asynchronous
                            ? await ReadImportObjectAsync(reference).ConfigureAwait(false)
                            : ReadImportObject(reference);
                        if (header.Stream)
                        {
                            if (header.Value is not Dictionary form) throw NavigationMalformed(origin);
                            await AdmitForm(reference, form,kind,null).ConfigureAwait(false);
                            return true;
                        }
                        if (header.Value is Null) return false;
                        states = header.Value as Dictionary;
                    }
                    else states = entry as Dictionary;
                    if (states is null) throw NavigationMalformed(origin);
                    hasStateDictionary = true;
                    foreach (var state in states.Items)
                    {
                        budget.Work(1, origin);
                        // State names are raw PDF names and stay native. There
                        // is no Unicode identity projection or AS-name rewrite.
                        if (state.Value is not Reference target) throw NavigationMalformed(origin);
                        var header = asynchronous
                            ? await ReadImportObjectAsync(target).ConfigureAwait(false)
                            : ReadImportObject(target);
                        if (!header.Stream || header.Value is not Dictionary form) throw NavigationMalformed(origin);
                        await AdmitForm(target, form,kind,state.Key).ConfigureAwait(false);
                    }
                    return true;
                }
                finally { states = null; entry = null!; }
            }
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-022" or "PDF-055" or "PDF-050")
            && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated = new PdfException(error.Code, budget.OperationName,
                featureId: "PDF-022", sourceOffset: error.SourceOffset ?? origin);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            throw translated;
        }
        finally
        {
            appearances = null; appearanceState = null; link = null!; inheritedResources = null;
            currentTransparencyResource = previousNode; previousNode = null;
            structureAppearanceAdmissionOwner=previousStructureOwner;
            budget.ReleaseStorage(2048);
        }

        ValueTask<Value> Resolve(Value value) => asynchronous
            ? PatternResolveAsync(value) : ValueTask.FromResult(PatternResolve(value));

        async ValueTask<Dictionary?> AppearanceDictionary(Value value)
        {
            if (value is Reference reference)
            {
                var header = asynchronous
                    ? await ReadImportObjectAsync(reference).ConfigureAwait(false)
                    : ReadImportObject(reference);
                if (header.Stream) throw NavigationMalformed(origin);
                value = header.Value;
            }
            if (value is Null) return null;
            return value as Dictionary ?? throw NavigationMalformed(origin);
        }

        async ValueTask AdmitForm(Reference reference, Dictionary form,PdfStructureAppearanceKind kind,byte[]? state)
        {
            AdmitSourceStructureAppearanceSlot(reference,sourceOwner,kind,state);
            budget.Work(1, origin);
            if (await ResolveType("Subtype").ConfigureAwait(false) is not Name subtype || !Matches(subtype.Bytes, "Form"))
                throw NavigationMalformed(origin);
            var type = await ResolveType("Type").ConfigureAwait(false);
            if (type is not null && (type is not Name name || !Matches(name.Bytes, "XObject")))
                throw NavigationMalformed(origin);
            // A tiling pattern is a different stream kind even if a hostile
            // dictionary also supplies /Subtype /Form.
            if (await ResolveType("PatternType").ConfigureAwait(false) is not null) throw NavigationMalformed(origin);
            Dictionary? inherited = inheritedResources;
            if (TryGet(form, "Resources", out var rawResources))
            {
                // An explicit resource dictionary is its own lexical scope.
                // Use one shared graph identity across pages for such a Form;
                // only resource-dependent Forms need the owning page scope.
                if (await Resolve(rawResources).ConfigureAwait(false) is not Dictionary)
                    throw NavigationMalformed(origin);
                inherited = null;
            }
            QueueTransparencyResource(reference, inherited, false, origin);

            async ValueTask<Value?> ResolveType(string key)
            {
                if (!TryGet(form, key, out var raw)) return null;
                var value = await Resolve(raw).ConfigureAwait(false);
                return value is Null ? null : value;
            }
        }
    }
}
