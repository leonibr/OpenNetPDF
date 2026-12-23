namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private PdfException UnsupportedAsyncText(long? offset = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-030", sourceOffset: offset);

    private async ValueTask<Dictionary> FindAsyncTextFont(Name name, Dictionary? resources,
        AsyncReplayDispatcher dispatcher, AsyncObjectTokens parent)
    {
        budget.Storage(512);
        Dictionary? fonts = null, selected = null;
        Exception? primary = null;
        try
        {
            if (FindResolvedAsyncTextFont(name, resources) is { } cached) return cached;
            await dispatcher.SuspendAsync(parent).ConfigureAwait(false);
            if (resources is null || !TryGet(resources, "Font", out var value)) throw budget.Malformed();
            fonts = RequireDictionary(await ResolveAsyncResourceValue(value).ConfigureAwait(false));
            budget.Work(1);
            if (!fonts.Items.TryGetValue(name.Bytes, out var font)) throw budget.Malformed();
            selected = RequireDictionary(await ResolveAsyncResourceValue(font).ConfigureAwait(false));
            RecordAssetFontSelection(selected, font);
            RecordRedactionFontSelection(selected, font, name.Bytes);
            await dispatcher.ResumeAsync().ConfigureAwait(false);
            return selected;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (primary is not null) await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
            finally { fonts = selected = null; parent = null!; resources = null; name = null!; dispatcher = null!; budget.ReleaseStorage(512); }
        }
    }

    private async ValueTask<TextFont> LoadAsyncSelectedTextFont(Dictionary selected, Dictionary? scope,
        AsyncReplayDispatcher dispatcher, AsyncObjectTokens parent,long origin)
    {
        budget.Storage(512); TextFont? font = null; Exception? primary = null;
        try
        {
            if (FindCompleteUnicodeTextFont(selected, scope) is { } cached) return cached;
            await dispatcher.SuspendAsync(parent).ConfigureAwait(false);
            font = await ReadRenderingSimpleTextFontCore(selected,origin,true).ConfigureAwait(false)
                ??await ReadAsyncSimpleTextFont(selected, dispatcher, scope).ConfigureAwait(false);
            await dispatcher.ResumeAsync().ConfigureAwait(false);
            CacheCompleteUnicodeTextFont(selected, scope, font);
            return font;
        }
        catch (Exception error)
        {
            primary = error;
            if (!CanReuseUnicodeFontMetadata(scope)) { font?.Map.Clear(); font?.CidWidths?.Clear(); }
            throw;
        }
        finally
        {
            try { if (primary is not null) await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
            finally { font = null; selected = null!; scope = null; dispatcher = null!; parent = null!; budget.ReleaseStorage(512); }
        }
    }

    // Private staged font consumer. The interpreter passes a completed semantic
    // continuation, resource scope and its live adapter; no Tf is replayed here.
    private async ValueTask<TextFont> LoadAsyncTextFont(Name name, Dictionary? resources,
        AsyncReplayDispatcher dispatcher, AsyncObjectTokens? parent = null)
    {
        budget.Storage(512);
        TextFont? result = null;
        Dictionary? fonts = null, font = null;
        Exception? primary = null;
        try
        {
            if (parent is null && dispatcher.HasActiveBody) throw budget.Malformed();
            if (parent is not null) await dispatcher.SuspendAsync(parent).ConfigureAwait(false);
            if (resources is null || !TryGet(resources, "Font", out var value)) throw budget.Malformed();
            fonts = RequireDictionary(await ResolveAsyncResourceValue(value).ConfigureAwait(false));
            budget.Work(1);
            if (!fonts.Items.TryGetValue(name.Bytes, out var selected)) throw budget.Malformed();
            font = RequireDictionary(await ResolveAsyncResourceValue(selected).ConfigureAwait(false));
            result = await ReadAsyncSimpleTextFont(font, dispatcher).ConfigureAwait(false);
            if (parent is not null) await dispatcher.ResumeAsync().ConfigureAwait(false);
            return result;
        }
        catch (Exception error)
        {
            primary = error;
            if (result is not null) { result.Map.Clear(); result.CidWidths?.Clear(); result = null; }
            throw;
        }
        finally
        {
            try { if (primary is not null) await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
            finally { result = null; fonts = font = null; name = null!; resources = null; parent = null; dispatcher = null!; budget.ReleaseStorage(512); }
        }
    }

    private async ValueTask<TextFont> ReadAsyncSimpleTextFont(Dictionary font, AsyncReplayDispatcher dispatcher,
        Dictionary? scope = null)
    {
        if (FindCompleteUnicodeTextFont(font, scope) is { } cached) return cached;
        budget.Storage(512);
        Array? widths = null; Dictionary? descriptor = null; SortedDictionary<int, byte[]>? map = null;
        try
        {
            if (!TryGet(font, "Subtype", out var subtype) || subtype is not Name name) throw budget.Malformed();
            if (Matches(name.Bytes, "Type0")) return await ReadAsyncIdentityTextFont(font, dispatcher, scope).ConfigureAwait(false);
            if (!Matches(name.Bytes, "TrueType") && !Matches(name.Bytes, "Type1")) throw UnsupportedAsyncText();
            if (!TryGet(font, "Widths", out var widthsValue) || !TryGet(font, "FontDescriptor", out var descriptorValue)
                || !TryGet(font, "ToUnicode", out var cmapValue) || !TryGet(font, "FirstChar", out _) || !TryGet(font, "LastChar", out _))
                throw UnsupportedAsyncText();
            var first = RequiredInteger(font, "FirstChar"); var last = RequiredInteger(font, "LastChar");
            if (first < 0 || last > 255 || last < first) throw budget.Malformed();
            widths = await ResolveAsyncResourceValue(widthsValue).ConfigureAwait(false) as Array ?? throw budget.Malformed();
            if (widths.Items.Count != last - first + 1) throw budget.Malformed();
            foreach (var width in widths.Items) { budget.Work(1); if (width is not Number) throw budget.Malformed(); }
            descriptor = RequireDictionary(await ResolveAsyncResourceValue(descriptorValue).ConfigureAwait(false));
            var ascent = await AsyncTextMetric(descriptor, "Ascent").ConfigureAwait(false);
            var descent = await AsyncTextMetric(descriptor, "Descent").ConfigureAwait(false);
            if (cmapValue is not Reference reference) throw budget.Malformed();
            map = await ReadAsyncUnicodeMap(reference, 1, dispatcher).ConfigureAwait(false);
            if (Matches(name.Bytes, "Type1")) await ValidateReadCffFontAsync(font, descriptor, widths, map).ConfigureAwait(false);
            budget.Storage(256); var result = new TextFont(1, (int)first, widths, 0, null, ascent, descent, map);
            CacheCompleteUnicodeTextFont(font, scope, result);
            map = null; return result;
        }
        catch { map?.Clear(); throw; }
        finally { widths = null; descriptor = null; map = null; font = null!; scope = null; dispatcher = null!; budget.ReleaseStorage(512); }
    }

    private async ValueTask<TextFont> ReadAsyncIdentityTextFont(Dictionary font, AsyncReplayDispatcher dispatcher,
        Dictionary? scope)
    {
        budget.Storage(512);
        Dictionary? descendant = null, descriptor = null;
        SortedDictionary<int, double>? widths = null; SortedDictionary<int, byte[]>? map = null;
        try
        {
            if (!TryGet(font, "Encoding", out var encoding)) throw UnsupportedAsyncText();
            if (await ResolveAsyncResourceValue(encoding).ConfigureAwait(false) is not Name encodingName) throw budget.Malformed();
            if (!Matches(encodingName.Bytes, "Identity-H")) throw UnsupportedAsyncText();
            if (!TryGet(font, "DescendantFonts", out var descendantsValue) || !TryGet(font, "ToUnicode", out var cmapValue)) throw UnsupportedAsyncText();
            if (await ResolveAsyncResourceValue(descendantsValue).ConfigureAwait(false) is not Array { Items.Count: 1 } descendants) throw budget.Malformed();
            descendant = RequireDictionary(await ResolveAsyncResourceValue(descendants.Items[0]).ConfigureAwait(false));
            if (!TryGet(descendant, "Subtype", out var subtype) || subtype is not Name subtypeName) throw budget.Malformed();
            if (!Matches(subtypeName.Bytes, "CIDFontType2")) throw UnsupportedAsyncText();
            if (!TryGet(descendant, "FontDescriptor", out var descriptorValue)) throw UnsupportedAsyncText();
            descriptor = RequireDictionary(await ResolveAsyncResourceValue(descriptorValue).ConfigureAwait(false));
            var ascent = await AsyncTextMetric(descriptor, "Ascent").ConfigureAwait(false);
            var descent = await AsyncTextMetric(descriptor, "Descent").ConfigureAwait(false);
            var defaultWidth = 1000d;
            if (TryGet(descendant, "DW", out var defaultValue))
                defaultWidth = await ResolveAsyncResourceValue(defaultValue).ConfigureAwait(false) is Number width ? width.Real : throw budget.Malformed();
            budget.Storage(256); widths = new SortedDictionary<int, double>(TextCodeComparer());
            if (TryGet(descendant, "W", out var widthValue))
            {
                if (await ResolveAsyncResourceValue(widthValue).ConfigureAwait(false) is not Array values) throw budget.Malformed();
                for (var i = 0; i < values.Items.Count;)
                {
                    budget.Work(1);
                    if (values.Items[i++] is not Number { Integer: >= 0 and <= 65535 } first || i == values.Items.Count) throw budget.Malformed();
                    var code = (int)first.Integer.Value;
                    var specification = await ResolveAsyncResourceValue(values.Items[i++]).ConfigureAwait(false);
                    if (specification is Array listed)
                    {
                        if (listed.Items.Count == 0 || listed.Items.Count > 65536 - code) throw budget.Malformed();
                        foreach (var item in listed.Items)
                        {
                            budget.Work(1);
                            if (await ResolveAsyncResourceValue(item).ConfigureAwait(false) is not Number number) throw budget.Malformed();
                            budget.Storage(128); widths[code++] = number.Real;
                        }
                    }
                    else
                    {
                        if (specification is not Number { Integer: >= 0 and <= 65535 } last || last.Integer < code || i == values.Items.Count)
                            throw budget.Malformed();
                        if (await ResolveAsyncResourceValue(values.Items[i++]).ConfigureAwait(false) is not Number number) throw budget.Malformed();
                        for (; code <= last.Integer; code++) { budget.Work(1); budget.Storage(128); widths[code] = number.Real; }
                    }
                }
            }
            if (cmapValue is not Reference reference) throw budget.Malformed();
            var entriesBefore = mappingEntries;
            var codeUnitsBefore = mappingCodeUnits;
            map = await ReadAsyncUnicodeMap(reference, 2, dispatcher, font, scope).ConfigureAwait(false);
            var unicode = await ReadReusableUnicodeCidFont(font, descendant, descriptor, widths, defaultWidth, map, true, scope, 2).ConfigureAwait(false);
            if (unicode is not null) CacheUnicodeTextMap(reference, 2, mappingEntries - entriesBefore,
                mappingCodeUnits - codeUnitsBefore, map, font, scope);
            budget.Storage(256); var result = new TextFont(2, 0, null, defaultWidth, widths, ascent, descent, map, unicode);
            widths = null; map = null; return result;
        }
        catch
        {
            widths?.Clear();
            if (!CanReuseUnicodeFontMetadata(scope)) map?.Clear();
            throw;
        }
        finally { descendant = descriptor = null; widths = null; map = null; font = null!; scope = null; dispatcher = null!; budget.ReleaseStorage(512); }
    }

    private async ValueTask<double> AsyncTextMetric(Dictionary dictionary, string key)
    {
        budget.Storage(512);
        try
        {
            budget.Work(1);
            if (!TryGet(dictionary, key, out var value)) throw UnsupportedAsyncText();
            if (await ResolveAsyncResourceValue(value).ConfigureAwait(false) is not Number number) throw budget.Malformed();
            return number.Real;
        }
        finally { dictionary = null!; budget.ReleaseStorage(512); }
    }
}
