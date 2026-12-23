using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    internal static void ValidateReaderCffProgram(byte[] bytes, ReaderBudget budget, Action<FontMetrics> consume)
    {
        const long temporary = 12288;
        budget.Storage(temporary);
        FontValidation? validation = null;
        using var owner = new PdfDocumentBuilder(new PdfBuildOptions { MaxAccountedStorageBytes = budget.Limits.MaxAccountedStorageBytes,
            MaxWorkPerOperation = budget.Limits.MaxWorkPerOperation, MaxLifetimeWork = budget.Limits.MaxLifetimeWork,
            Deadline = budget.Limits.Deadline });
        try
        {
            if (bytes.Length < 4 || bytes[0] != 0x4f || bytes[1] != 0x54 || bytes[2] != 0x54 || bytes[3] != 0x4f)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-013");
            validation = new(owner, bytes, bytes.Length, new PdfFontOptions(), budget.Token,
                Stopwatch.GetTimestamp(), 0, budget.OperationName, () => budget.Check()) {
                OpenType = true, ExternalWork = amount => budget.Work(amount),
                ExternalStorage = amount => { if (amount >= 0) budget.Storage(amount); else budget.ReleaseStorage(-amount); }
            };
            validation.Directory();
            if (!validation.IsCff) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-013");
            consume(validation.Metrics());
        }
        finally
        {
            if (validation is not null) { budget.ReleaseStorage(validation.Storage); owner.liveStorage -= validation.Storage; }
            validation = null; budget.ReleaseStorage(temporary);
        }
    }
}

internal sealed partial class BlankPageParser
{
    private sealed class ValidatedReadCffFont(Dictionary font, Dictionary descriptor, Array widths, ValidatedReadCffFont? next)
    {
        internal Dictionary? Font = font, Descriptor = descriptor;
        internal Array? Widths = widths;
        internal ValidatedReadCffFont? Next = next;
    }
    private ValidatedReadCffFont? validatedReadCffFonts;

    private bool CanReuseReadCffAdmission()
        => renderingBudget is null && assetPage < 0 && redactionOperation is null && budget.Security is null
            && !budget.SanitizationSource && !budget.SanitizationActions && !budget.SanitizationMetadata
            && !sanitizationMetadataSelected && !sanitizationAttachmentsSelected
            && !sanitizationActionsSelected && !sanitizationHiddenContentSelected;

    private void ClearValidatedReadCffFonts()
    {
        while (validatedReadCffFonts is { } entry)
        {
            validatedReadCffFonts = entry.Next;
            entry.Next = null; entry.Font = entry.Descriptor = null; entry.Widths = null;
        }
    }

    private void ValidateReadCffFont(Dictionary font, Dictionary descriptor, Array widths, SortedDictionary<int, byte[]> map)
    {
        var pending = ValidateReadCffFontCore(font, descriptor, widths, map, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous font read suspended.");
        pending.GetAwaiter().GetResult();
    }

    private ValueTask ValidateReadCffFontAsync(Dictionary font, Dictionary descriptor, Array widths, SortedDictionary<int, byte[]> map)
        => ValidateReadCffFontCore(font, descriptor, widths, map, true);

    private async ValueTask ValidateReadCffFontCore(Dictionary font, Dictionary descriptor, Array widths,
        SortedDictionary<int, byte[]> map, bool asynchronous)
    {
        RequireEdition(6);
        const long temporary = 8192;
        budget.Storage(temporary); long retained = 0;
        ImportCopier? decoder = null; byte[]? program = null;
        try
        {
            if (RequiredInteger(font, "FirstChar") != 32 || RequiredInteger(font, "LastChar") != 126 || widths.Items.Count != 95 || map.Count != 95) throw CffReadUnsupported();
            for (var code = 32; code <= 126; code++)
            {
                budget.Work(1);
                if (!map.TryGetValue(code, out var text) || text.Length != 2 || text[0] != 0 || text[1] != code) throw CffReadUnsupported();
            }
            // Maps and their per-use admission are never borrowed here. Only a
            // completed program/descriptor admission of these exact immutable
            // parser objects can avoid redundant decoding and validation.
            bool reusable = CanReuseReadCffAdmission();
            if (reusable)
            {
                budget.Check();
                for (var entry = validatedReadCffFonts; entry is not null; entry = entry.Next)
                {
                    budget.Work(1);
                    if (ReferenceEquals(entry.Font, font) && ReferenceEquals(entry.Descriptor, descriptor)
                        && ReferenceEquals(entry.Widths, widths)) return;
                }
            }
            if (await Required(font, "Type").ConfigureAwait(false) is not Name fontType || !Matches(fontType.Bytes, "Font") ||
                await Required(descriptor, "Type").ConfigureAwait(false) is not Name descriptorType || !Matches(descriptorType.Bytes, "FontDescriptor")) throw budget.Malformed();
            var baseName = await Required(font, "BaseFont").ConfigureAwait(false) as Name ?? throw budget.Malformed();
            var descriptorName = await Required(descriptor, "FontName").ConfigureAwait(false) as Name ?? throw budget.Malformed();
            if (!baseName.Bytes.AsSpan().SequenceEqual(descriptorName.Bytes)) throw budget.Malformed();
            if (TryGet(descriptor, "FontFile", out _) || TryGet(descriptor, "FontFile2", out _)) throw CffReadUnsupported();
            if (!TryGet(descriptor, "FontFile3", out var fileValue) || fileValue is not Reference reference) throw CffReadUnsupported();
            var stream = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            if (!stream.Stream) throw budget.Malformed();
            var file = RequireDictionary(stream.Value);
            Allowed(file, "Length", "Length1", "Subtype", "Filter", "DecodeParms");
            if (await Required(file, "Subtype").ConfigureAwait(false) is not Name fileSubtype || !Matches(fileSubtype.Bytes, "OpenType")) throw CffReadUnsupported();
            var encoding = RequireDictionary(await Required(font, "Encoding").ConfigureAwait(false));
            Allowed(encoding, "Type", "BaseEncoding", "Differences");
            if (TryGet(encoding, "Type", out var encodingType) &&
                (await ResolveValue(encodingType).ConfigureAwait(false) is not Name typeName || !Matches(typeName.Bytes, "Encoding"))) throw budget.Malformed();
            if (await Required(encoding, "BaseEncoding").ConfigureAwait(false) is not Name basis || !Matches(basis.Bytes, "WinAnsiEncoding")) throw CffReadUnsupported();
            var differences = await Required(encoding, "Differences").ConfigureAwait(false) as Array ?? throw budget.Malformed();
            var glyphNames = new byte[95][]; var codeAt = -1;
            foreach (var item in differences.Items)
            {
                budget.Work(1); var value = await ResolveValue(item).ConfigureAwait(false);
                if (value is Number { Integer: { } number })
                { if (number is < 32 or > 126) throw CffReadUnsupported(); codeAt = (int)number; continue; }
                if (value is not Name glyph || codeAt is < 32 or > 126 || glyphNames[codeAt - 32] is not null) throw CffReadUnsupported();
                glyphNames[codeAt++ - 32] = glyph.Bytes;
            }
            var fields = new[] { "Flags", "ItalicAngle", "Ascent", "Descent", "CapHeight", "StemV" };
            var numbers = new double[6];
            for (var i = 0; i < fields.Length; i++) numbers[i] = await Required(descriptor, fields[i]).ConfigureAwait(false) is Number number ? number.Real : throw budget.Malformed();
            var box = await Required(descriptor, "FontBBox").ConfigureAwait(false) as Array ?? throw budget.Malformed();
            if (box.Items.Count != 4) throw budget.Malformed();
            var boxNumbers = new double[4];
            for (var i = 0; i < 4; i++) boxNumbers[i] = await ResolveValue(box.Items[i]).ConfigureAwait(false) is Number number ? number.Real : throw budget.Malformed();
            decoder = new ImportCopier(this, new PdfImportOptions(),
                Retain, Release, _ => { }, _ => { }, _ => budget.Check(), amount => budget.Work(amount),
                (_, _, _) => { }, _ => { }, () => { }, retainStampAnnotations: false);
            DebitLiveTextDecoders();
            try { program = asynchronous ? await decoder.DecodedAsync(reference).ConfigureAwait(false) : decoder.Decoded(reference); }
            finally { RefreshLiveTextAllowances(); }
            if (TryGet(file, "Length1", out var declared) && declared is not Null &&
                (await ResolveValue(declared).ConfigureAwait(false) is not Number { Integer: { } declaredLength } || declaredLength != program.Length)) throw budget.Malformed();
            PdfDocumentBuilder.ValidateReaderCffProgram(program, budget, metrics =>
            {
                if (baseName.Bytes.Length != metrics.Name.Length) throw CffReadUnsupported();
                for (var i = 0; i < baseName.Bytes.Length; i++) { budget.Work(1); if (baseName.Bytes[i] != metrics.Name[i]) throw CffReadUnsupported(); }
                for (var i = 0; i < 95; i++)
                {
                    budget.Work(1);
                    if (glyphNames[i] is null || !SameBytes(glyphNames[i], metrics.CffNames![i]) ||
                        widths.Items[i] is not Number width || width.Real != (double)metrics.Widths[i]) throw CffReadUnsupported();
                }
                if (numbers[0] != metrics.Flags || numbers[1] != (double)metrics.ItalicAngle || numbers[2] != (double)metrics.Ascent ||
                    numbers[3] != (double)metrics.Descent || numbers[4] != (double)metrics.CapHeight || numbers[5] != (double)metrics.StemV ||
                    boxNumbers[0] != (double)metrics.XMin || boxNumbers[1] != (double)metrics.YMin || boxNumbers[2] != (double)metrics.XMax || boxNumbers[3] != (double)metrics.YMax) throw CffReadUnsupported();
            });
            if (reusable)
            {
                budget.Check(); budget.Storage(96);
                validatedReadCffFonts = new(font, descriptor, widths, validatedReadCffFonts);
            }
        }
        finally { decoder?.Clear(); decoder = null; program = null; budget.ReleaseStorage(retained + temporary); }

        bool SameBytes(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (var at = 0; at < first.Length; at += 1024)
            {
                var n = Math.Min(1024, first.Length - at); budget.Work(n);
                if (!first.AsSpan(at, n).SequenceEqual(second.AsSpan(at, n))) return false;
            }
            return true;
        }
        void Retain(long amount) { budget.Storage(amount); retained += amount; }
        void Release(long amount) { budget.ReleaseStorage(amount); retained -= amount; }
        ValueTask<Value> ResolveValue(Value value) => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
        ValueTask<Value> Required(Dictionary dictionary, string key)
            => TryGet(dictionary, key, out var value) ? ResolveValue(value) : throw CffReadUnsupported();
    }

    private PdfException CffReadUnsupported() => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-013");
}
