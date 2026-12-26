namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<FontCodeMap<byte[]>> ReadAsyncUnicodeMap(Reference reference, int codeBytes,
        AsyncReplayDispatcher dispatcher, Dictionary? font = null, Dictionary? scope = null)
    {
        if (FindUnicodeTextMap(reference, codeBytes, font, scope) is { } cached) return cached;
        budget.Storage(512);
        FontCodeMap<byte[]>? map = null;
        FontCodeMap<int>? spaces = null;
        AsyncObjectTokens? tokens = null;
        AsyncReplayDispatcher.AsyncReplayBody? body = null;
        var adapterReserved = false;
        Exception? primary = null;
        try
        {
            if (codeBytes is not (1 or 2)) throw budget.Malformed();
            budget.Storage(512);
            map = CreateCompactFontCodeMap<byte[]>();
            spaces = CreateCompactFontCodeMap<int>();
            body = dispatcher.Open(reference);
            var origin = await body.PrepareSingleAsync().ConfigureAwait(false);
            budget.Storage(4096, origin); adapterReserved = true;
            tokens = new AsyncObjectTokens(budget, body, origin);
            var begun = false;
            var ended = false;
            await ExpectAsync("/CIDInit", tokens).ConfigureAwait(false); await ExpectAsync("/ProcSet", tokens).ConfigureAwait(false);
            await ExpectAsync("findresource", tokens).ConfigureAwait(false); await ExpectAsync("begin", tokens).ConfigureAwait(false);
            if ((await ReadValueAsync(0, tokens).ConfigureAwait(false)) is not Number { Integer: > 0 }) throw budget.Malformed();
            await ExpectAsync("dict", tokens).ConfigureAwait(false); await ExpectAsync("begin", tokens).ConfigureAwait(false); await ExpectAsync("begincmap", tokens).ConfigureAwait(false);
            begun = true;
            var systemInfo = false; var mapName = false; var mapType = false; var writingMode = false;
            var blocksStarted = false;
            while (true)
            {
                var token = (await tokens.NextAsync().ConfigureAwait(false));
                if (token.Text.Length == 0) break;
                budget.Work(1, token.Offset);
                if (token.Text == "begincmap") { if (begun) throw budget.Malformed(token.Offset); begun = true; continue; }
                if (token.Text == "endcmap")
                {
                    if (!systemInfo || !mapName || !mapType || spaces.Count == 0) throw budget.Malformed(token.Offset);
                    ended = true;
                    await ExpectAsync("CMapName", tokens).ConfigureAwait(false); await ExpectAsync("currentdict", tokens).ConfigureAwait(false); await ExpectAsync("/CMap", tokens).ConfigureAwait(false);
                    await ExpectAsync("defineresource", tokens).ConfigureAwait(false); await ExpectAsync("pop", tokens).ConfigureAwait(false); await ExpectAsync("end", tokens).ConfigureAwait(false); await ExpectAsync("end", tokens).ConfigureAwait(false);
                    if ((await tokens.NextAsync().ConfigureAwait(false)).Text.Length != 0) throw budget.Malformed(token.Offset);
                    break;
                }
                if (token.Text == "usecmap") throw UnsupportedAsyncText(token.Offset);
                if (token.Text.StartsWith('/') || token.Text is "<<" or "(" or "<")
                {
                    tokens.Push(token); var value = (await ReadValueAsync(0, tokens).ConfigureAwait(false));
                    if (value is not Name key || blocksStarted) throw budget.Malformed(token.Offset);
                    var declaration = (await ReadValueAsync(0, tokens).ConfigureAwait(false));
                    if (Matches(key.Bytes, "CIDSystemInfo"))
                    {
                        if (systemInfo || declaration is not Dictionary info
                            || !TryGet(info, "Registry", out var registry) || registry is not Text
                            || !TryGet(info, "Ordering", out var ordering) || ordering is not Text
                            || !TryGet(info, "Supplement", out var supplement) || supplement is not Number { Integer: not null }) throw budget.Malformed(token.Offset);
                        systemInfo = true;
                    }
                    else if (Matches(key.Bytes, "CMapName"))
                    {
                        if (mapName || declaration is not Name) throw budget.Malformed(token.Offset);
                        mapName = true;
                    }
                    else if (Matches(key.Bytes, "CMapType"))
                    {
                        if (mapType || declaration is not Number { Integer: { } type }) throw budget.Malformed(token.Offset);
                        if (type != 2) throw UnsupportedAsyncText(token.Offset);
                        mapType = true;
                    }
                    else if (Matches(key.Bytes, "WMode"))
                    {
                        if (writingMode || declaration is not Number { Integer: { } mode }) throw budget.Malformed(token.Offset);
                        if (mode != 0) throw UnsupportedAsyncText(token.Offset);
                        writingMode = true;
                    }
                    else throw UnsupportedAsyncText(token.Offset);
                    await ExpectAsync("def", tokens).ConfigureAwait(false);
                    continue;
                }
                if (token.Text[0] is >= '0' and <= '9')
                {
                    var count = ReadNumber(token, tokens.Origin);
                    var block = (await tokens.PeekAsync().ConfigureAwait(false));
                    if (block.Text is not ("begincodespacerange" or "beginbfchar" or "beginbfrange")) throw UnsupportedAsyncText(token.Offset);
                    if (!begun || ended || count.Integer is not (>= 1 and <= 100)) throw budget.Malformed(token.Offset);
                    if (!systemInfo || !mapName || !mapType || (block.Text != "begincodespacerange" && spaces.Count == 0)) throw budget.Malformed(token.Offset);
                    blocksStarted = true;
                    await tokens.NextAsync().ConfigureAwait(false);
                    for (var i = 0; i < count.Integer; i++)
                    {
                        budget.Work(1, token.Offset);
                        var source = (await ReadAsyncCode(token.Offset).ConfigureAwait(false));
                        if (block.Text == "begincodespacerange")
                        {
                            var high = (await ReadAsyncCode(token.Offset).ConfigureAwait(false));
                            budget.Work(codeBytes, token.Offset);
                            for (var shift = 0; shift < codeBytes * 8; shift += 8)
                                if (((source >> shift) & 255) > ((high >> shift) & 255)) throw budget.Malformed(token.Offset);
                            foreach (var prior in spaces)
                            {
                                budget.Work(codeBytes, token.Offset);
                                var overlap = true;
                                for (var shift = 0; shift < codeBytes * 8; shift += 8)
                                    overlap &= Math.Max((source >> shift) & 255, (prior.Key >> shift) & 255) <= Math.Min((high >> shift) & 255, (prior.Value >> shift) & 255);
                                if (overlap) throw budget.Malformed(token.Offset);
                            }
                            if (spaces.Count >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", token.Offset);
                            budget.Storage(128, token.Offset); spaces.Add(source, high);
                        }
                        else
                        {
                            var high = block.Text == "beginbfrange" ? (await ReadAsyncCode(token.Offset).ConfigureAwait(false)) : source;
                            if (high < source) throw budget.Malformed(token.Offset);
                            Value? destination;
                            byte[]? decoded;
                            if (CanReadCMapScalars(tokens))
                            {
                                (destination, decoded, _, _) = await ReadCMapOperandAsync(tokens, codeOnly: false).ConfigureAwait(false);
                            }
                            else
                            {
                                destination = await ReadValueAsync(0, tokens).ConfigureAwait(false);
                                decoded = null;
                            }
                            if (destination is Array array && (block.Text != "beginbfrange" || array.Items.Count != high - source + 1)) throw budget.Malformed(token.Offset);
                            if (decoded is null && destination is not Text and not Array) throw budget.Malformed(token.Offset);
                            if (block.Text == "beginbfrange" && (decoded ?? (destination as Text)?.Bytes) is { } scalar
                                && (scalar.Length == 0 || high - source > 255 - scalar[^1])) throw budget.Malformed(token.Offset);
                            for (var code = source; code <= high; code++)
                            {
                                budget.Work(1, token.Offset);
                                var bytes = decoded ?? (destination is Array listed
                                    ? listed.Items[code - source] is Text text ? text.Bytes : throw budget.Malformed(token.Offset)
                                    : ((Text)destination!).Bytes);
                                if (block.Text == "beginbfrange" && destination is not Array)
                                {
                                    budget.Storage(32L + bytes.Length, token.Offset);
                                    var next = new byte[bytes.Length];
                                    for (var at = 0; at < bytes.Length; at++) { budget.Work(1, token.Offset); next[at] = bytes[at]; }
                                    next[^1] += (byte)(code - source); bytes = next;
                                }
                                AddTextMapping(map!, spaces!, codeBytes, code, bytes, token.Offset);
                            }
                        }
                    }
                    await ExpectAsync(block.Text switch { "beginbfchar" => "endbfchar", "beginbfrange" => "endbfrange", _ => "endcodespacerange" }, tokens).ConfigureAwait(false);
                    continue;
                }
                if (token.Text is "end" or "CMapName" or "currentdict") throw budget.Malformed(token.Offset);
                throw UnsupportedAsyncText(token.Offset);
            }
            if (!begun || !ended || spaces.Count == 0) throw budget.Malformed();

            // End framing's EOF token has already forced the selected body to
            // finish all codec extent checks and strict source framing.
            tokens.Clear(); tokens = null; body = null;
            if (adapterReserved) { adapterReserved = false; budget.ReleaseStorage(4096); }
            await dispatcher.CompleteActiveAsync().ConfigureAwait(false);
            spaces.Clear(); spaces = null;
            var result = map;
            map = null; return result;
        }
        catch (Exception error) { primary = error; map?.Clear(); spaces?.Clear(); throw; }
        finally
        {
            tokens?.Clear(); tokens = null; body = null; map = null; spaces = null;
            if (adapterReserved) budget.ReleaseStorage(4096);
            try { if (primary is not null) await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
            finally { dispatcher = null!; reference = null!; font = scope = null; budget.ReleaseStorage(512); }
        }

        async ValueTask<int> ReadAsyncCode(long offset)
        {
            budget.Storage(512, offset);
            Text? value = null;
            try
            {
                if (tokens is { } codeTokens && CanReadCMapScalars(codeTokens))
                {
                    var (_, _, length, code) = await ReadCMapOperandAsync(codeTokens, codeOnly: true).ConfigureAwait(false);
                    if (length != codeBytes) throw budget.Malformed(offset);
                    budget.Work(codeBytes, offset);
                    return code;
                }
                value = await ReadValueAsync(0, tokens).ConfigureAwait(false) as Text ?? throw budget.Malformed(offset);
                if (value.Bytes.Length != codeBytes) throw budget.Malformed(offset);
                budget.Work(codeBytes, offset);
                return codeBytes == 1 ? value.Bytes[0] : (value.Bytes[0] << 8) | value.Bytes[1];
            }
            finally { value = null; budget.ReleaseStorage(512); }
        }
    }

    private bool CanReadCMapScalars(AsyncObjectTokens tokens)
        => !tokens.HasContentProvenance && budget.Security is null
            && budget.SecurityDictionaryStart is null && signatureContentsOwners is null;

    private async ValueTask<(Value? Other, byte[]? Bytes, int Length, int Code)> ReadCMapOperandAsync(
        AsyncObjectTokens tokens, bool codeOnly)
    {
        budget.Storage(512);
        securityObjectPending = false;
        try
        {
            budget.Storage(512);
            try
            {
                var token = await tokens.NextAsync().ConfigureAwait(false);
                if (token.Text is not ("<" or "("))
                {
                    // Preserve the general parser for destination arrays and
                    // for diagnostics and limits on any invalid nested syntax.
                    var other = await ReadValueAsyncCore(0, tokens, token).ConfigureAwait(false);
                    return (other, null, -1, 0);
                }

                budget.Storage(64, token.Offset);
                var (bytes, length, code) = await tokens.ReadTextCoreAsync(token.Text == "<", codeOnly).ConfigureAwait(false);
                return (null, bytes, length, code);
            }
            finally { budget.ReleaseStorage(512); }
        }
        finally { budget.ReleaseStorage(512); }
    }
}
