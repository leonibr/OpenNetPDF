namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<SourceOutputIntentList> ReadSourceOutputIntentsCore(
        Dictionary catalog, long origin, bool asynchronous)
    {
        budget.Storage(4096, origin);
        SourceOutputIntentList? list = null;
        bool returned = false;
        try
        {
            list = new(this, origin);
            if (!TryGet(catalog, "OutputIntents", out var original))
            { returned = true; return list; }
            var resolved = await Resolve(original).ConfigureAwait(false);
            if (resolved is Null) { returned = true; return list; }
            if (resolved is not Array array) throw MalformedColor(origin);
            RequireEdition(4, origin);
            var limits = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits);
            if (array.Items.Count > limits.MaxOutputIntents) throw budget.Limit("MaxOutputIntents", origin);
            if (array.Items.Count > System.Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes", origin);
            list.Reserve(checked(64L + 8L * array.Items.Count), origin);
            list.Original = original; list.Items = new SourceOutputIntent[array.Items.Count];
            for (int i = 0; i < array.Items.Count; i++)
            {
                budget.Work(1, origin); list.Reserve(512, origin);
                var item = new SourceOutputIntent { Original = array.Items[i] }; list.Items[i] = item;
                var dictionary = asynchronous
                    ? await SourceColorDictionaryAsync(item.Original, origin, false).ConfigureAwait(false)
                    : SourceColorDictionary(item.Original, origin, false);
                item.Dictionary = dictionary;
                ColorKeys(dictionary, "Type|S|OutputCondition|OutputConditionIdentifier|RegistryName|Info|DestOutputProfile", origin);
                if (TryGet(dictionary, "Type", out var rawType))
                {
                    var type = await Resolve(rawType).ConfigureAwait(false);
                    if (type is not Null && (type is not Name name || !Matches(name.Bytes, "OutputIntent")))
                        throw MalformedColor(origin);
                }
                if (!TryGet(dictionary, "S", out var subtype)) throw MalformedColor(origin);
                item.Subtype = SourceOutputSubtype(await Resolve(subtype).ConfigureAwait(false), origin);
                item.Identifier = (await ReadSourceOutputText(dictionary, "OutputConditionIdentifier", list, origin, asynchronous, true).ConfigureAwait(false))!;
                item.Condition = await ReadSourceOutputText(dictionary, "OutputCondition", list, origin, asynchronous).ConfigureAwait(false);
                item.Registry = await ReadSourceOutputText(dictionary, "RegistryName", list, origin, asynchronous).ConfigureAwait(false);
                item.Info = await ReadSourceOutputText(dictionary, "Info", list, origin, asynchronous).ConfigureAwait(false);
                if (TryGet(dictionary, "DestOutputProfile", out var rawProfile) && rawProfile is not Null)
                {
                    // A stream is resolved through its header, never through the
                    // ordinary value resolver (which rejects stream objects).
                    if (rawProfile is not Reference reference) throw MalformedColor(origin);
                    var header = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                    if (!header.Stream && header.Value is Null) { }
                    else
                    {
                        if (!header.Stream || header.Value is not Dictionary profileDictionary) throw MalformedColor(origin);
                        item.ProfileReference = reference; item.ProfileDictionary = profileDictionary;
                        await ReadSourceOutputProfile(item, list, i, origin, asynchronous).ConfigureAwait(false);
                    }
                }
                CompleteSourceOutputIntent(item, origin);
            }
            returned = true; return list;
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-016" or "PDF-050") && (error.Code is "MalformedInput" or "UnsupportedFeature"))
        { throw ColorSourceException(error, origin); }
        finally
        {
            if (!returned) list?.Dispose();
            catalog = null!; list = null; budget.ReleaseStorage(4096);
        }

        ValueTask<Value> Resolve(Value value) => asynchronous ? PatternResolveAsync(value) : ValueTask.FromResult(PatternResolve(value));
    }

    private async ValueTask ReadSourceOutputProfile(SourceOutputIntent item, SourceOutputIntentList list,
        int index, long origin, bool asynchronous)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        ColorEnter(origin);
        try
        {
            var reference = item.ProfileReference!; var dictionary = item.ProfileDictionary!;
            if (sourceColorDepth >= ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
                throw budget.Limit("MaxColorSpaceDepth", origin);
            ColorKeys(dictionary, "N|Alternate|Range|Length|Filter|DecodeParms|Metadata|DL", origin);
            if (!TryGet(dictionary, "N", out var rawN)) throw MalformedColor(origin);
            var n = asynchronous ? await PatternResolveAsync(rawN).ConfigureAwait(false) : PatternResolve(rawN);
            if (n is not Number { Integer: 1 or 3 or 4 } number) throw MalformedColor(origin);
            int components = (int)number.Integer!.Value;
            var limits = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits);
            if (components > limits.MaxColorComponents) throw budget.Limit("MaxColorComponents", origin);
            using (var scratch = new PatternSourceScratch(this, origin))
            {
                var range = asynchronous
                    ? await ColorNumbersAsync(dictionary, "Range", 2 * components, scratch, origin).ConfigureAwait(false)
                    : ColorNumbers(dictionary, "Range", 2 * components, scratch, origin);
                ValidateIccRange(range, components, origin);
            }
            if (TryGet(dictionary, "Alternate", out var rawAlternate))
            {
                var alternate = asynchronous ? await PatternResolveAsync(rawAlternate).ConfigureAwait(false) : PatternResolve(rawAlternate);
                if (alternate is not Null)
                {
                    var color = asynchronous
                        ? await ReadSourceColorSpaceAsync(rawAlternate, origin, alternate: true).ConfigureAwait(false)
                        : ReadSourceColorSpace(rawAlternate, origin, alternate: true);
                    if (color.Kind > SourceColorSpaceKind.Lab) throw UnsupportedColor(origin);
                    if (color.Components != components) throw MalformedColor(origin);
                    item.ProfileAlternate = color;
                }
            }
            if (TryGet(dictionary, "Metadata", out var metadata))
            {
                if (asynchronous) await ReadSourceColorMetadataAsync(metadata, origin).ConfigureAwait(false);
                else ReadSourceColorMetadata(metadata, origin);
            }
            for (int i = 0; i < index; i++)
            {
                budget.Work(1, origin); var previous = list.Items[i];
                if (previous.ProfileReference != reference) continue;
                item.ProfileFacts = previous.ProfileFacts; item.ProfileBytes = previous.ProfileBytes;
                return;
            }
            var profile = SourceProfileNode(reference, origin);
            byte[]? bytes = null;
            try
            {
                long? remaining = profile.Complete ? null : limits.MaxColorDataBytes - sourceColorDataBytes;
                bytes = asynchronous
                    ? await ReadColorProfilePayloadAsync(reference, origin, remaining).ConfigureAwait(false)
                    : ReadColorProfilePayload(reference, origin, remaining);
                if (!profile.Complete)
                {
                    profile.Facts = ValidateSourceIcc(bytes, origin, requireSource: false);
                    profile.DecodedLength = bytes.LongLength; profile.Complete = true;
                }
                if (profile.Facts.Components != components || profile.DecodedLength != bytes.LongLength) throw MalformedColor(origin);
                if (!profile.Facts.Printer || !profile.Facts.DestinationCapability) throw UnsupportedColor(origin);
                if (profile.Facts.MajorVersion == 4) RequireEdition(7, origin);
                list.AdoptProfile(bytes); item.ProfileBytes = bytes; item.ProfileFacts = profile.Facts;
                bytes = null;
            }
            finally
            {
                long held = bytes is null ? 0 : ImageCodecArrayStorage(bytes.Length);
                RetireSecurityPayload(bytes); bytes = null; dictionary = null!; reference = null!; profile = null!;
                budget.ReleaseStorage(held);
            }
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }
}
