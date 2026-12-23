namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<SourceAttachmentFile> ReadAttachmentFile(SourceAttachmentContext context, Reference reference)
    {
        context.Inventory.Track(reference, context.Origin);
        budget.Work(1, context.Origin);
        var identity = (reference.Object, reference.Generation);
        if (context.Files.TryGetValue(identity, out var cached)) return cached;
        context.Reserve(1024);
        var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
        if (header.Stream || header.Value is not Dictionary dictionary) throw AttachmentMalformed(context.Origin);
        var type = await AttachmentOptional(context, dictionary, "Type").ConfigureAwait(false);
        if (type is not null && (type is not Name typeName || !Matches(typeName.Bytes, "Filespec")))
            throw AttachmentMalformed(context.Origin);
        bool retiredWidgetedTextFieldFile = false;
        if (sanitizationWidgetedTextFieldAfFileReferences is { } fieldFiles)
        {
            foreach (var fieldFile in fieldFiles)
            {
                budget.Work(1, context.Origin);
                if (fieldFile == reference) { retiredWidgetedTextFieldFile = true; break; }
            }
        }
        if (retiredWidgetedTextFieldFile)
            await AttachmentReject(context, dictionary, "AF", "RF", "FS").ConfigureAwait(false);
        else
            await AttachmentReject(context, dictionary, "AF", "AFRelationship", "RF", "FS").ConfigureAwait(false);
        string? unicode = null;
        if (await AttachmentOptional(context, dictionary, "UF").ConfigureAwait(false) is { } uf)
        {
            RequireEdition(7, context.Origin);
            if (uf is not Text) throw AttachmentMalformed(context.Origin);
            unicode = AttachmentText(context, uf, true, malformedEncoding: true);
        }
        byte[]? originalF = null; string? filename = null;
        if (await AttachmentOptional(context, dictionary, "F").ConfigureAwait(false) is { } f)
        {
            if (f is not Text text) throw AttachmentMalformed(context.Origin);
            originalF = text.Bytes; context.Text(originalF.LongLength);
            if (unicode is null) filename = AttachmentText(context, text, true, byteString: true);
        }
        bool platformName = false;
        for (int i = 0; i < 3; i++)
        {
            string key = i == 0 ? "DOS" : i == 1 ? "Mac" : "Unix";
            if (await AttachmentOptional(context, dictionary, key).ConfigureAwait(false) is { } platform)
            {
                if (platform is not Text name) throw AttachmentMalformed(context.Origin);
                platformName = true; context.Text(name.Bytes.LongLength);
            }
        }
        if (filename is null && unicode is null)
        { if (platformName) throw AttachmentUnsupported(context.Origin); throw AttachmentMalformed(context.Origin); }
        string display = unicode ?? filename!;
        string? description = null;
        if (await AttachmentOptional(context, dictionary, "Desc").ConfigureAwait(false) is { } desc)
        {
            RequireEdition(6, context.Origin);
            if (desc is not Text) throw AttachmentMalformed(context.Origin);
            description = AttachmentText(context, desc, true);
        }
        if (await AttachmentOptional(context, dictionary, "V").ConfigureAwait(false) is { } volatileValue)
        {
            RequireEdition(2, context.Origin);
            if (volatileValue is not Boolean) throw AttachmentMalformed(context.Origin);
        }
        if (await AttachmentOptional(context, dictionary, "ID").ConfigureAwait(false) is { } id)
        {
            if (id is not Array { Items.Count: 2 } identifiers) throw AttachmentMalformed(context.Origin);
            foreach (var item in identifiers.Items)
            {
                if (await context.Resolve(item).ConfigureAwait(false) is not Text bytes) throw AttachmentMalformed(context.Origin);
                budget.Work(1, context.Origin); // Inert binary identifiers, not decoded filename text.
            }
        }
        if (await AttachmentOptional(context, dictionary, "EF").ConfigureAwait(false) is not { } embeddedValue)
            throw AttachmentUnsupported(context.Origin); // A valid external reference is never followed.
        if (type is null) throw AttachmentMalformed(context.Origin);
        RequireEdition(3, context.Origin);
        if (embeddedValue is not Dictionary embedded) throw AttachmentMalformed(context.Origin);
        SourceAttachmentPayload? payload = null; bool alternatives = false;
        foreach (var pair in embedded.Items)
        {
            budget.Work(1, context.Origin);
            bool ufKey = Matches(pair.Key, "UF");
            bool standard = ufKey || Matches(pair.Key, "F") || Matches(pair.Key, "DOS")
                || Matches(pair.Key, "Mac") || Matches(pair.Key, "Unix");
            if (!standard) throw AttachmentUnsupported(context.Origin);
            if (ufKey) RequireEdition(7, context.Origin);
            string key = ufKey ? "UF" : Matches(pair.Key, "F") ? "F" : Matches(pair.Key, "DOS") ? "DOS" : Matches(pair.Key, "Mac") ? "Mac" : "Unix";
            if (await AttachmentOptional(context, dictionary, key).ConfigureAwait(false) is not Text)
                throw AttachmentMalformed(context.Origin);
            if (pair.Value is not Reference stream) throw AttachmentMalformed(context.Origin);
            context.Inventory.Track(stream, context.Origin);
            var candidate = await ReadAttachmentPayload(context, stream).ConfigureAwait(false);
            if (payload is null) payload = candidate;
            else if (payload.Reference != candidate.Reference) alternatives = true;
        }
        if (payload is null) throw AttachmentMalformed(context.Origin);
        if (alternatives) throw AttachmentUnsupported(context.Origin);
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, context.Origin);
            if (Matches(pair.Key, "Type") || Matches(pair.Key, "F") || Matches(pair.Key, "UF") || Matches(pair.Key, "DOS")
                || Matches(pair.Key, "Mac") || Matches(pair.Key, "Unix") || Matches(pair.Key, "ID") || Matches(pair.Key, "V")
                || Matches(pair.Key, "EF") || Matches(pair.Key, "Desc") || Matches(pair.Key, "FS") || Matches(pair.Key, "RF")
                || Matches(pair.Key, "CI") || Matches(pair.Key, "AF") || Matches(pair.Key, "AFRelationship")) continue;
            await AttachmentPrivateScalar(context, pair.Key, pair.Value).ConfigureAwait(false);
        }
        string suggested = AttachmentMetadataData.SuggestFileName(display,
            steps => budget.Work(steps, context.Origin),
            bytes => { if (bytes >= 0) budget.Storage(bytes, context.Origin); else budget.ReleaseStorage(-bytes); },
            out long suggestionStorage, out long suggestionBytes);
        context.Inventory.AdoptSnapshot(suggestionStorage); context.Text(suggestionBytes);
        var result = new SourceAttachmentFile
        {
            Reference = reference, Dictionary = dictionary, Payload = payload,
            OriginalF = originalF, Display = display, Unicode = unicode, Description = description, Suggested = suggested
        };
        context.Files.Add(identity, result);
        return result;
    }

    private async ValueTask<SourceAttachmentPayload> ReadAttachmentPayload(SourceAttachmentContext context, Reference reference)
    {
        budget.Work(1, context.Origin);
        var identity = (reference.Object, reference.Generation);
        if (context.Payloads.TryGetValue(identity, out var cached)) return cached;
        context.Reserve(1024);
        MarkSecurityEmbeddedFile(reference); // Proven by the actual Filespec EF binding, not optional Type spelling.
        var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
        if (!header.Stream || header.Value is not Dictionary dictionary) throw AttachmentMalformed(context.Origin);
        if (header.Length > context.Limits.MaxAttachmentEncodedBytes) throw budget.Limit("MaxAttachmentEncodedBytes", header.Start);
        if (header.Length > context.Limits.MaxAttachmentAggregateEncodedBytes - context.EncodedBytes)
            throw budget.Limit("MaxAttachmentAggregateEncodedBytes", header.Start);
        context.EncodedBytes += header.Length;
        await AttachmentReject(context, dictionary, "AF", "AFRelationship", "F", "FFilter", "FDecodeParms").ConfigureAwait(false);
        var type = await AttachmentOptional(context, dictionary, "Type").ConfigureAwait(false);
        if (type is not null && (type is not Name name || !Matches(name.Bytes, "EmbeddedFile"))) throw AttachmentMalformed(context.Origin);
        string? media = null;
        if (await AttachmentOptional(context, dictionary, "Subtype").ConfigureAwait(false) is { } subtype)
        {
            if (subtype is not Name mime) throw AttachmentMalformed(context.Origin);
            foreach (byte character in mime.Bytes)
            { budget.Work(1, context.Origin); if (character > 127) throw AttachmentUnsupported(context.Origin); }
            media = AttachmentText(context, mime, true, byteString: true);
            if (!AttachmentMetadataData.ValidMediaType(media, steps => budget.Work(steps, context.Origin)))
                throw AttachmentUnsupported(context.Origin);
        }
        var result = new SourceAttachmentPayload
        { Reference = reference, Dictionary = dictionary, Origin = header.Start, EncodedBytes = header.Length, MediaType = media };
        if (await AttachmentOptional(context, dictionary, "Params").ConfigureAwait(false) is { } parameters)
        {
            if (parameters is not Dictionary metadata) throw AttachmentMalformed(context.Origin);
            await ReadAttachmentParameters(context, metadata, result).ConfigureAwait(false);
        }
        if (await AttachmentOptional(context, dictionary, "DL").ConfigureAwait(false) is { } decodedHint
            && decodedHint is not Number { Integer: >= 0 }) throw AttachmentMalformed(context.Origin);
        await ReadSourceAttachmentFilters(dictionary, header.Start, context.Asynchronous).ConfigureAwait(false);
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, context.Origin);
            if (Matches(pair.Key, "Type") || Matches(pair.Key, "Subtype") || Matches(pair.Key, "Params") || Matches(pair.Key, "Length")
                || Matches(pair.Key, "Filter") || Matches(pair.Key, "DecodeParms") || Matches(pair.Key, "DL")
                || Matches(pair.Key, "AF") || Matches(pair.Key, "AFRelationship") || Matches(pair.Key, "F")
                || Matches(pair.Key, "FFilter") || Matches(pair.Key, "FDecodeParms")) continue;
            await AttachmentPrivateScalar(context, pair.Key, pair.Value).ConfigureAwait(false);
        }
        context.Payloads.Add(identity, result);
        return result;
    }

    private async ValueTask ReadAttachmentParameters(SourceAttachmentContext context, Dictionary metadata, SourceAttachmentPayload result)
    {
        if (await AttachmentOptional(context, metadata, "Size").ConfigureAwait(false) is { } size)
        {
            if (size is not Number { Integer: >= 0 } count) throw AttachmentMalformed(context.Origin);
            result.Size = count.Integer;
        }
        result.CreationDate = await Date("CreationDate").ConfigureAwait(false);
        result.ModificationDate = await Date("ModDate").ConfigureAwait(false);
        if (await AttachmentOptional(context, metadata, "CheckSum").ConfigureAwait(false) is { } checksum)
        { if (checksum is not Text { Bytes.Length: 16 }) throw AttachmentMalformed(context.Origin); }
        if (await AttachmentOptional(context, metadata, "Mac").ConfigureAwait(false) is { } mac)
        {
            if (mac is not Dictionary dictionary) throw AttachmentMalformed(context.Origin);
            await AttachmentReject(context, dictionary, "ResFork", "AF", "AFRelationship").ConfigureAwait(false);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, context.Origin);
                if (Matches(pair.Key, "Subtype") || Matches(pair.Key, "Creator"))
                {
                    var value = await context.Resolve(pair.Value).ConfigureAwait(false);
                    if (value is not Null && value is not Number { Integer: >= int.MinValue and <= uint.MaxValue })
                        throw AttachmentMalformed(context.Origin);
                }
                else await AttachmentPrivateScalar(context, pair.Key, pair.Value).ConfigureAwait(false);
            }
        }
        foreach (var pair in metadata.Items)
        {
            budget.Work(1, context.Origin);
            if (Matches(pair.Key, "Size") || Matches(pair.Key, "CreationDate") || Matches(pair.Key, "ModDate")
                || Matches(pair.Key, "CheckSum") || Matches(pair.Key, "Mac")) continue;
            await AttachmentPrivateScalar(context, pair.Key, pair.Value).ConfigureAwait(false);
        }

        async ValueTask<string?> Date(string key)
        {
            if (await AttachmentOptional(context, metadata, key).ConfigureAwait(false) is not { } value) return null;
            if (value is not Text) throw AttachmentMalformed(context.Origin);
            string date = AttachmentText(context, value, true);
            if (!AttachmentMetadataData.ValidDate(date, steps => budget.Work(steps, context.Origin))) throw AttachmentMalformed(context.Origin);
            return date;
        }
    }

    private async ValueTask AttachmentPrivateScalar(SourceAttachmentContext context, byte[] key, Value raw)
    {
        context.Text(key.LongLength);
        var value = await context.Resolve(raw).ConfigureAwait(false);
        switch (value)
        {
            case Null or Boolean: return;
            case Number number:
                if (!double.IsFinite(number.Real)) throw AttachmentUnsupported(context.Origin);
                return;
            case Name name: context.Text(name.Bytes.LongLength); return;
            case Text text: context.Text(text.Bytes.LongLength); return;
            default: throw AttachmentUnsupported(context.Origin);
        }
    }
}
