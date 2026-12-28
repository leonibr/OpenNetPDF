namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Reader-owned, already admitted metadata. No validation
    // engine survives admission. The surrounding parser owns its retained charge,
    // just as it owns TextFont.Map and CidWidths until its storage checkpoint ends.
    private sealed record UnicodeCidFont(byte[] CidToGid, int GlyphCount, bool LegacyProfile,
        bool LegacySubset = false, ulong AllowedLow = 0, ulong AllowedHigh = 0);
    private readonly record struct UnicodeReadDescriptor(long Flags, double Left, double Bottom,
        double Right, double Top, double Ascent, double Descent, double CapHeight, double StemV, double Angle);

    private UnicodeCidFont? ReadUnicodeCidFont(Dictionary font, Dictionary descendant,
        Dictionary descriptor, FontCodeMap<double> widths, double defaultWidth,
        FontCodeMap<byte[]> unicode, Dictionary? scope = null)
    {
        var pending = ReadReusableUnicodeCidFont(font, descendant, descriptor, widths, defaultWidth, unicode, false, scope, 2);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous Unicode font read suspended.");
        return pending.GetAwaiter().GetResult();
    }

    // Content interpreters call this for EVERY shown code, including those whose
    // logical text is supplied by outer ActualText. ToUnicode is deliberately not
    // consulted: substitutions and mirrored glyphs need not equal cmap(logical).
    // Null metadata is only the old simple/implicit-Identity admission. A driver
    // must refuse painting that path inside ActualText rather than bypass glyph
    // validation; ordinary text retains its existing legacy consumer.
    private int ValidateShownUnicodeCode(TextFont font, int code, long? offset = null)
    {
        budget.Work(1, offset);
        if (font.Unicode is not { } admitted) return code;
        if (code < 0 || code >= admitted.CidToGid.Length / 2) throw budget.Malformed(offset);
        if (admitted.LegacySubset && !PdfDocumentBuilder.LegacyReaderCodeAllowed(code, admitted.AllowedLow, admitted.AllowedHigh))
            throw UnicodeReadUnsupported(offset);
        var at = 2 * code;
        var glyph = (admitted.CidToGid[at] << 8) | admitted.CidToGid[at + 1];
        if (glyph >= admitted.GlyphCount) throw budget.Malformed(offset);
        // Missing-glyph painting is not an admitted authored-equivalent result.
        if (glyph == 0) throw UnicodeReadUnsupported(offset);
        return glyph;
    }

    private async ValueTask<UnicodeCidFont?> ReadUnicodeCidFontCore(Dictionary font, Dictionary descendant,
        Dictionary descriptor, FontCodeMap<double> widths, double defaultWidth,
        FontCodeMap<byte[]> unicode, bool asynchronous)
    {
        if (!TryGet(descendant, "CIDToGIDMap", out var mapping)) return null;
        if (mapping is not Reference mapReference)
        {
            if (await ResolveValue(mapping).ConfigureAwait(false) is not Name identity) throw budget.Malformed();
            if (!Matches(identity.Bytes, "Identity")) throw UnicodeReadUnsupported();
            return null;
        }

        const long temporary = 8192;
        budget.Check(); budget.Storage(temporary);
        long mapStorage = 0, programStorage = 0;
        byte[]? map = null, program = null;
        UnicodeTrueTypeValidationResult? validation = null;
        Exception? primary = null;
        try
        {
            var mapObject = asynchronous ? await ReadImportObjectAsync(mapReference).ConfigureAwait(false) : ReadImportObject(mapReference);
            if (!mapObject.Stream)
            {
                if (mapObject.Value is Name identity && Matches(identity.Bytes, "Identity")) return null;
                throw budget.Malformed();
            }
            UnicodeReadKeys(RequireDictionary(mapObject.Value), "Length", "Filter", "DecodeParms");
            UnicodeReadKeys(font, "Type", "Subtype", "BaseFont", "Encoding", "DescendantFonts", "ToUnicode", "Name");
            UnicodeReadKeys(descendant, "Type", "Subtype", "BaseFont", "CIDSystemInfo", "FontDescriptor", "DW", "W", "CIDToGIDMap");
            UnicodeReadKeys(descriptor, "Type", "FontName", "Flags", "FontBBox", "ItalicAngle", "Ascent", "Descent", "CapHeight", "StemV", "FontFile2");
            await RequireName(font, "Type", "Font").ConfigureAwait(false);
            await RequireName(descendant, "Type", "Font").ConfigureAwait(false);
            await RequireName(descriptor, "Type", "FontDescriptor").ConfigureAwait(false);
            var baseName = await Required(font, "BaseFont").ConfigureAwait(false) as Name ?? throw budget.Malformed();
            var descendantName = await Required(descendant, "BaseFont").ConfigureAwait(false) as Name ?? throw budget.Malformed();
            var descriptorName = await Required(descriptor, "FontName").ConfigureAwait(false) as Name ?? throw budget.Malformed();
            if (!SameName(baseName.Bytes, descendantName.Bytes) || !SameName(baseName.Bytes, descriptorName.Bytes)) throw budget.Malformed();
            var system = RequireDictionary(await Required(descendant, "CIDSystemInfo").ConfigureAwait(false));
            UnicodeReadKeys(system, "Registry", "Ordering", "Supplement");
            var registry = await Required(system, "Registry").ConfigureAwait(false) as Text ?? throw budget.Malformed();
            var ordering = await Required(system, "Ordering").ConfigureAwait(false) as Text ?? throw budget.Malformed();
            if (!Matches(registry.Bytes, "Adobe") || !Matches(ordering.Bytes, "Identity")) throw UnicodeReadUnsupported();
            if (await Required(system, "Supplement").ConfigureAwait(false) is not Number { Integer: { } supplement }) throw budget.Malformed();
            if (supplement < 0) throw budget.Malformed();
            if (supplement != 0) throw UnicodeReadUnsupported();
            if (!TryGet(descriptor, "FontFile2", out var fontFileValue) || fontFileValue is not Reference programReference)
                throw budget.Malformed();
            var programObject = asynchronous ? await ReadImportObjectAsync(programReference).ConfigureAwait(false) : ReadImportObject(programReference);
            if (!programObject.Stream) throw budget.Malformed();
            var programHeader = RequireDictionary(programObject.Value);
            UnicodeReadKeys(programHeader, "Length", "Length1", "Filter", "DecodeParms");

            DebitLiveTextDecoders();
            try
            {
                map = await ReadUnicodeFontBytes(mapReference, 131072, "MaxFontCharacterCodes", asynchronous,
                    amount => mapStorage = amount).ConfigureAwait(false);
                if (map.Length < 2 || (map.Length & 1) != 0 || map[0] != 0 || map[1] != 0) throw budget.Malformed();
                program = await ReadUnicodeFontBytes(programReference, 33_554_432, "MaxFontProgramBytes", asynchronous,
                    amount => programStorage = amount).ConfigureAwait(false);
            }
            finally { RefreshLiveTextAllowances(); }
            if (TryGet(programHeader, "Length1", out var lengthValue))
            {
                var declared = await ResolveValue(lengthValue).ConfigureAwait(false);
                if (declared is not Null && (declared is not Number { Integer: { } length } || length != program.Length)) throw budget.Malformed();
            }
            var parsed = await Descriptor(descriptor).ConfigureAwait(false);
            var glyphCount = 0;
            var legacySubset = false; ulong allowedLow = 0, allowedHigh = 0;
            var legacyProfile = IsLegacyUnicodeReadMap(map, widths, defaultWidth, unicode);
            if (legacyProfile)
            {
                // This is a semantic profile discriminator, never an admission
                // shortcut. Failure in the legacy validator does not try Unicode.
                PdfDocumentBuilder.ValidateReaderLegacyProgram(program, budget, baseName.Bytes, map, admission =>
                {
                    PdfDocumentBuilder.CompareLegacyReaderDescriptor(admission, parsed.Flags,
                        parsed.Left, parsed.Bottom, parsed.Right, parsed.Top, parsed.Ascent, parsed.Descent,
                        parsed.CapHeight, parsed.StemV, parsed.Angle, amount => budget.Work(amount), budget.OperationName);
                    for (var code = 32; code <= 126; code++)
                    {
                        budget.Work(4);
                        var index = code - 32;
                        if (admission.AllowedCodes[index])
                        { if (index < 64) allowedLow |= 1UL << index; else allowedHigh |= 1UL << (index - 64); }
                    }
                    glyphCount = admission.GlyphCount; legacySubset = admission.Subset;
                });
            }
            else
            {
                validation = UnicodeTrueTypeValidation.Validate(program, program.Length,
                    new PdfFontOptions { MaxInputBytes = 33_554_432, MaxSubsetBytes = 33_554_432 },
                    budget.OperationName, amount => budget.Work(amount), amount => budget.Storage(amount),
                    amount => budget.ReleaseStorage(amount), () => budget.CheckBuffered());
                var facts = validation.Facts;
                PdfDocumentBuilder.ValidateUnicodeReaderIdentity(baseName.Bytes, facts,
                    amount => budget.Work(amount), budget.OperationName);
                if (!facts.CapHeight.HasValue || !facts.EstimatedStemV.HasValue) throw UnicodeReadUnsupported();
                var units = facts.UnitsPerEm;
                CompareUnicodeReadDescriptor(parsed, facts.DescriptorFlags,
                    1000m * facts.XMin / units, 1000m * facts.YMin / units,
                    1000m * facts.XMax / units, 1000m * facts.YMax / units,
                    1000m * facts.Ascent / units, 1000m * facts.Descent / units,
                    1000m * facts.CapHeight.Value / units, facts.EstimatedStemV.Value, facts.ItalicAngle);
                for (var code = 0; code < map.Length / 2; code++)
                {
                    budget.Work(4);
                    var glyph = (map[2 * code] << 8) | map[2 * code + 1];
                    if (glyph >= facts.GlyphCount) throw budget.Malformed();
                    var declaredWidth = widths.TryGetValue(code, out var explicitWidth) ? explicitWidth : defaultWidth;
                    if (!double.IsFinite(declaredWidth)) throw budget.Malformed();
                }
                glyphCount = facts.GlyphCount;
            }
            foreach (var pair in widths)
            { budget.Work(1); if (!double.IsFinite(pair.Value)) throw budget.Malformed(); if (pair.Key >= map.Length / 2) throw UnicodeReadUnsupported(); }
            if (!double.IsFinite(defaultWidth)) throw budget.Malformed();
            foreach (var pair in unicode)
            { budget.Work(1); if (pair.Key >= map.Length / 2) throw budget.Malformed(); }
            // The map transfers without a copy. During rendering, hand the admitted
            // program to the next matching resource without a second stream read.
            budget.Check(); budget.Storage(128);
            var result = new UnicodeCidFont(map, glyphCount, legacyProfile, legacySubset, allowedLow, allowedHigh);
            if (budget.Security is not null) budget.OwnSecurityPlaintext(map);
            if (RenderingObserving && budget.Security is null && FindRenderingFont(font) is null)
            {
                ClearPendingFont();
                pendingFontReference = programReference;
                pendingFontStorage = programStorage;
                pendingFontBytes = program;
                program = null;
                programStorage = 0;
            }
            map = null; mapStorage = 0;
            return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { validation?.Dispose(); }
            catch when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                if (renderingBudget is not null || budget.Security is not null)
                {
                    if (map is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(map);
                    if (program is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(program);
                }
                validation = null; map = program = null;
                budget.ReleaseStorage(mapStorage + programStorage + temporary);
            }
        }

        ValueTask<Value> ResolveValue(Value value)
            => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
        ValueTask<Value> Required(Dictionary dictionary, string key)
            => TryGet(dictionary, key, out var value) ? ResolveValue(value) : throw UnicodeReadUnsupported();
        async ValueTask RequireName(Dictionary dictionary, string key, string expected)
        {
            if (await Required(dictionary, key).ConfigureAwait(false) is not Name value) throw budget.Malformed();
            if (!Matches(value.Bytes, expected)) throw UnicodeReadUnsupported();
        }
        bool SameName(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (var i = 0; i < first.Length; i++) { budget.Work(1); if (first[i] != second[i]) return false; }
            return true;
        }
        async ValueTask<UnicodeReadDescriptor> Descriptor(Dictionary dictionary)
        {
            var flagsValue = await Required(dictionary, "Flags").ConfigureAwait(false);
            if (flagsValue is not Number { Integer: { } flags } || flags < 0 || (flags & ~0x7006fL) != 0 ||
                ((flags & 4) != 0) == ((flags & 32) != 0)) throw budget.Malformed();
            var box = await Required(dictionary, "FontBBox").ConfigureAwait(false) as Array ?? throw budget.Malformed();
            if (box.Items.Count != 4) throw budget.Malformed();
            var left = await Numeric(box.Items[0]).ConfigureAwait(false);
            var bottom = await Numeric(box.Items[1]).ConfigureAwait(false);
            var right = await Numeric(box.Items[2]).ConfigureAwait(false);
            var top = await Numeric(box.Items[3]).ConfigureAwait(false);
            if (left > right || bottom > top) throw budget.Malformed();
            var ascent = await Metric("Ascent").ConfigureAwait(false);
            var descent = await Metric("Descent").ConfigureAwait(false);
            var cap = await Metric("CapHeight").ConfigureAwait(false);
            var stem = await Metric("StemV").ConfigureAwait(false);
            var angle = await Metric("ItalicAngle").ConfigureAwait(false);
            if (ascent < descent || cap < 0 || stem < 0) throw budget.Malformed();
            return new(flags, left, bottom, right, top, ascent, descent, cap, stem, angle);

            async ValueTask<double> Metric(string key) => await Numeric(await Required(dictionary, key).ConfigureAwait(false)).ConfigureAwait(false);
        }
        async ValueTask<double> Numeric(Value value)
        {
            budget.Work(1);
            if (await ResolveValue(value).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real)) throw budget.Malformed();
            return number.Real;
        }
    }

    private bool IsLegacyUnicodeReadMap(byte[] map, FontCodeMap<double> widths,
        double defaultWidth, FontCodeMap<byte[]> unicode)
    {
        budget.Work(1);
        if (map.Length != 254 || defaultWidth != 1000 || widths.Count != 95 || unicode.Count != 95) return false;
        for (var i = 0; i < 64; i++) { budget.Work(1); if (map[i] != 0) return false; }
        for (var code = 32; code <= 126; code++)
        {
            budget.Work(1);
            if (!widths.ContainsKey(code) || !unicode.TryGetValue(code, out var text) ||
                text.Length != 2 || text[0] != 0 || text[1] != code) return false;
        }
        return true;
    }

    private double UnicodeReadRounded(decimal value)
    { budget.Work(1); return (double)decimal.Round(value, 6, MidpointRounding.ToEven); }

    private void CompareUnicodeReadDescriptor(UnicodeReadDescriptor parsed, int flags,
        decimal left, decimal bottom, decimal right, decimal top, decimal ascent,
        decimal descent, decimal cap, decimal stem, decimal angle)
    {
        budget.Work(1);
        if (parsed.Flags != flags || parsed.Left != UnicodeReadRounded(left) || parsed.Bottom != UnicodeReadRounded(bottom) ||
            parsed.Right != UnicodeReadRounded(right) || parsed.Top != UnicodeReadRounded(top) ||
            parsed.Ascent != UnicodeReadRounded(ascent) || parsed.Descent != UnicodeReadRounded(descent) ||
            parsed.CapHeight != UnicodeReadRounded(cap) || parsed.StemV != UnicodeReadRounded(stem) ||
            parsed.Angle != UnicodeReadRounded(angle)) throw UnicodeReadUnsupported();
    }

    private void UnicodeReadKeys(Dictionary dictionary, params string[] keys)
    {
        foreach (var pair in dictionary.Items)
        {
            var known = false;
            foreach (var key in keys) { budget.Work(1); if (Matches(pair.Key, key)) { known = true; break; } }
            if (!known) throw UnicodeReadUnsupported();
        }
    }

    private PdfException UnicodeReadUnsupported(long? offset = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-013", sourceOffset: offset);
}
