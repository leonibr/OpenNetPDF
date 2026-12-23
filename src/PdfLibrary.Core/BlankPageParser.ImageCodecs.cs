namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private ImageCodecBudget SourceImageCodecBudget(long origin)
        => new(ImageCodecLimits.From(budget.Limits, budget.ImportImageLimits), amount => budget.Work(amount, origin),
            () => budget.Check(origin), amount =>
            { if (amount >= 0) budget.Storage(amount, origin); else budget.ReleaseStorage(-amount); },
            amount => DebitImageCodecSamples(amount, origin), budget.OperationName, origin);

    private void DebitImageCodecSamples(long amount, long origin)
    {
        renderingBudget?.Decoded(amount);
        Exception? primary = null;
        try { importCopier?.DecodedImageBytes(amount); }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { budget.ImageDecoded(amount, origin); }
            catch when (primary is not null) { }
        }
    }
    private long ImageCodecEncodedLimit => Math.Min(budget.Limits.MaxImageEncodedBytes, budget.ImportImageLimits?.MaxImageEncodedBytes ?? long.MaxValue);
    private void AdmitSourceImageCodecHeader(SourceImageCodecHeader spec, long origin)
    {
        if (budget.ImportImageLimits is not { } limits) return;
        budget.Work(8, origin);
        if (spec.EncodedLength > limits.MaxImageEncodedBytes) throw budget.Limit("MaxImageEncodedBytes", origin);
        if (spec.Width > limits.MaxImageDimension || spec.Height > limits.MaxImageDimension) throw budget.Limit("MaxImageDimension", origin);
        if ((long)spec.Width * spec.Height > limits.MaxImagePixels) throw budget.Limit("MaxImagePixels", origin);
        if (spec.Precision != 0 && spec.Components != 0)
        {
            var row = checked((long)spec.Width * spec.Components * (spec.Precision <= 8 ? 1 : 2));
            if (row > limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes", origin);
            if (row > limits.MaxImageDecodedBytes / spec.Height) throw budget.Limit("MaxImageDecodedBytes", origin);
        }
    }
    private bool LegacyJpegDictionary(Dictionary dictionary)
    {
        foreach (var pair in dictionary.Items)
        {
            if (Matches(pair.Key, "Decode") || Matches(pair.Key, "Interpolate") || Matches(pair.Key, "SMask") || Matches(pair.Key, "Intent")) return false;
            if (Matches(pair.Key, "ColorSpace") && pair.Value is not Name) return false;
        }
        return true;
    }
    private bool IsProgressiveSourceJpeg(Reference reference, long origin)
    {
        var value = ReadImportObject(reference);
        if (!value.Stream) throw budget.Malformed(origin);
        var securityWindow = OpenSecurityStream(value.Start, value.Length,SecurityStreamDecrypts((Dictionary)value.Value));
        try
        {
            var length = securityWindow?.Length ?? value.Length;
            if (length > ImageCodecEncodedLimit || length > int.MaxValue) throw budget.Limit("MaxImageEncodedBytes", origin);
            return JpegProgressiveProbe.Read((int)length, at => lexer.At(value.Start + at),
                budget.Limits.MaxImageMarkers, amount => budget.Work(amount, origin), budget.OperationName);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-014" || error.FeatureId == "PDF-080" && error.LimitName == "MaxImageMarkers")
        { throw new PdfException(error.Code, budget.OperationName, error.LimitName, error.FeatureId, securityWindow is null ? value.Start + (error.SourceOffset ?? 0) : value.Start); }
        finally { CloseSecurityStream(securityWindow, false); }
    }
    private async ValueTask<bool> IsProgressiveSourceJpegAsync(Reference reference, long origin)
    {
        budget.Storage(512, origin);
        PdfSecurityStreamWindow? securityWindow = null;
        try
        {
            var value = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (!value.Stream) throw budget.Malformed(origin);
            securityWindow = await OpenSecurityStreamAsync(value.Start, value.Length,SecurityStreamDecrypts((Dictionary)value.Value)).ConfigureAwait(false);
            var length = securityWindow?.Length ?? value.Length;
            if (length > ImageCodecEncodedLimit || length > int.MaxValue) throw budget.Limit("MaxImageEncodedBytes", origin);
            try
            {
                return await JpegProgressiveProbe.ReadAsync((int)length, at => asyncLexer!.AtAsync(value.Start + at),
                    budget.Limits.MaxImageMarkers, amount => budget.Work(amount, origin), budget.OperationName).ConfigureAwait(false);
            }
            catch (PdfException error) when (error.FeatureId == "PDF-014" || error.FeatureId == "PDF-080" && error.LimitName == "MaxImageMarkers")
            { throw new PdfException(error.Code, budget.OperationName, error.LimitName, error.FeatureId, securityWindow is null ? value.Start + (error.SourceOffset ?? 0) : value.Start); }
        }
        finally { CloseSecurityStream(securityWindow, true); reference = null!; budget.ReleaseStorage(512); }
    }

    private bool TryReadImageCodec(Dictionary dictionary, Reference reference, long origin)
    {
        budget.Storage(2048, origin);
        byte[]? payload = null, globals = null; IImageRowDecoder? decoder = null; byte[]? row = null;
        ImageCodecBudget? context = null; long rowStorage = 0; Exception? primary = null;
        try
        {
            var spec = ReadSourceImageCodecHeader(dictionary, reference, origin);
            if (spec is null) return false;
            AdmitSourceImageCodecHeader(spec, origin);
            var progressive = spec.Kind == PdfImageKind.Jpeg && !spec.HasUpstreamFilters && IsProgressiveSourceJpeg(reference, origin);
            if (spec.Kind == PdfImageKind.Jpeg && !spec.HasUpstreamFilters && !progressive && LegacyJpegDictionary(dictionary)) return false;
            budget.CheckImageResource(reference.Object, reference.Generation, origin);
            payload = ReadImageCodecPayload(reference, origin);
            if (spec.Globals is { } globalReference) globals = ReadImageCodecGlobals(globalReference, origin,
                ImageCodecEncodedLimit - spec.EncodedLength, ImageCodecEncodedLimit - payload.Length);
            context = SourceImageCodecBudget(origin);
            if (spec.Kind == PdfImageKind.Jpeg && !JpegProgressiveProbe.Read(payload.Length, at => payload[at],
                budget.Limits.MaxImageMarkers, amount => budget.Work(amount, origin), budget.OperationName))
            {
                var header = JpegStructure.Read(payload, new PdfJpegOptions {
                    MaxDimension = budget.Limits.MaxImageDimension, MaxPixels = budget.Limits.MaxImagePixels,
                    MaxMarkers = budget.Limits.MaxImageMarkers }, amount => budget.Work(amount, origin), budget.OperationName);
                if (header.Width != spec.Width || header.Height != spec.Height || header.Components != spec.Components) throw budget.Malformed(origin);
            }
            else
            {
                decoder = OpenSourceImageCodec(spec, payload, globals, context);
                ValidateSourceImageCodecFacts(spec, decoder, origin);
                if (!spec.HasColorSpace) AdmitSourceColorDefaults(AdmitSourceDeviceColor(decoder.Components, origin), textResources, origin);
                var rowBytes = SourceImageCodecRowBytes(decoder, origin);
                var needed = ImageCodecArrayStorage(rowBytes); context.Reserve(needed); rowStorage = needed;
                context.Work(budget.Security is null ? rowBytes : 2L * rowBytes); row = new byte[rowBytes];
                for (var y = 0; y < decoder.Height; y++) { context.Check(); if (!decoder.ReadRow(row)) throw context.Malformed(); }
                decoder.Complete(); decoder.Dispose(); decoder = null;
            }
            if (spec.Mask is { } mask) ReadImageCodecMask(mask, spec, reference, origin);
            if (spec.Globals is { } globalIdentity) budget.AdmitImageMask(globalIdentity.Object, globalIdentity.Generation, origin);
            budget.AdmitImage(reference.Object, reference.Generation, origin); return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { decoder?.Dispose(); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                ClearOwnedPlaintext(row); decoder = null; row = null;
                if (rowStorage != 0) context!.Release(rowStorage);
                if (payload is not null) { var length = payload.Length; ClearOwnedPlaintext(payload); payload = null; budget.ReleaseStorage(ImageCodecArrayStorage(length)); }
                if (globals is not null) { var length = globals.Length; ClearOwnedPlaintext(globals); globals = null; budget.ReleaseStorage(ImageCodecArrayStorage(length)); }
                context = null; budget.ReleaseStorage(2048);
            }
        }
    }

    private async ValueTask<bool> TryReadImageCodecAsync(AsyncRawVectorLease header, Reference reference)
    {
        var origin = header.HeaderOrigin; budget.Storage(2560, origin);
        byte[]? payload = null, globals = null; IImageRowDecoder? decoder = null; byte[]? row = null;
        ImageCodecBudget? context = null; long rowStorage = 0; Exception? primary = null;
        try
        {
            var dictionary = header.ReplayHeader ?? throw budget.Malformed(origin);
            var spec = await ReadSourceImageCodecHeaderAsync(dictionary, reference, origin).ConfigureAwait(false);
            if (spec is null) return false;
            AdmitSourceImageCodecHeader(spec, origin);
            var progressive = spec.Kind == PdfImageKind.Jpeg && !spec.HasUpstreamFilters && await IsProgressiveSourceJpegAsync(reference, origin).ConfigureAwait(false);
            if (spec.Kind == PdfImageKind.Jpeg && !spec.HasUpstreamFilters && !progressive && LegacyJpegDictionary(dictionary)) return false;
            budget.CheckImageResource(reference.Object, reference.Generation, origin);
            payload = await ReadImageCodecPayloadAsync(reference, origin).ConfigureAwait(false);
            if (spec.Globals is { } globalReference) globals = await ReadImageCodecGlobalsAsync(globalReference, origin,
                ImageCodecEncodedLimit - spec.EncodedLength, ImageCodecEncodedLimit - payload.Length).ConfigureAwait(false);
            context = SourceImageCodecBudget(origin);
            if (spec.Kind == PdfImageKind.Jpeg && !JpegProgressiveProbe.Read(payload.Length, at => payload[at],
                budget.Limits.MaxImageMarkers, amount => budget.Work(amount, origin), budget.OperationName))
            {
                var facts = JpegStructure.Read(payload, new PdfJpegOptions {
                    MaxDimension = budget.Limits.MaxImageDimension, MaxPixels = budget.Limits.MaxImagePixels,
                    MaxMarkers = budget.Limits.MaxImageMarkers }, amount => budget.Work(amount, origin), budget.OperationName);
                if (facts.Width != spec.Width || facts.Height != spec.Height || facts.Components != spec.Components) throw budget.Malformed(origin);
            }
            else
            {
                decoder = OpenSourceImageCodec(spec, payload, globals, context);
                ValidateSourceImageCodecFacts(spec, decoder, origin);
                if (!spec.HasColorSpace) await AdmitSourceColorDefaultsAsync(AdmitSourceDeviceColor(decoder.Components, origin), sourceImageColorResources ?? textResources, origin).ConfigureAwait(false);
                var rowBytes = SourceImageCodecRowBytes(decoder, origin);
                var needed = ImageCodecArrayStorage(rowBytes); context.Reserve(needed); rowStorage = needed;
                context.Work(budget.Security is null ? rowBytes : 2L * rowBytes); row = new byte[rowBytes];
                for (var y = 0; y < decoder.Height; y++) { context.Check(); if (!decoder.ReadRow(row)) throw context.Malformed(); }
                decoder.Complete(); decoder.Dispose(); decoder = null;
            }
            if (spec.Mask is { } mask)
            {
                var child = await ReadAsyncXObjectHeader(mask).ConfigureAwait(false);
                await ReadAsyncPngImage(child, mask, ImageCodecMaskParent(spec, reference)).ConfigureAwait(false);
            }
            await header.CloseAsync(true).ConfigureAwait(false);
            if (spec.Globals is { } globalIdentity) budget.AdmitImageMask(globalIdentity.Object, globalIdentity.Generation, origin);
            budget.AdmitImage(reference.Object, reference.Generation, origin); return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { decoder?.Dispose(); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                ClearOwnedPlaintext(row); decoder = null; row = null;
                if (rowStorage != 0) context!.Release(rowStorage);
                if (payload is not null) { var length = payload.Length; ClearOwnedPlaintext(payload); payload = null; budget.ReleaseStorage(ImageCodecArrayStorage(length)); }
                if (globals is not null) { var length = globals.Length; ClearOwnedPlaintext(globals); globals = null; budget.ReleaseStorage(ImageCodecArrayStorage(length)); }
                context = null; header = null!; reference = null!; budget.ReleaseStorage(2560);
            }
        }
    }
    private IImageRowDecoder OpenSourceImageCodec(SourceImageCodecHeader spec, byte[] payload, byte[]? globals, ImageCodecBudget context)
        => spec.Kind switch
        {
            PdfImageKind.Jpeg => JpegDecoder.Open(payload, context, spec.ColorTransform),
            PdfImageKind.Ccitt => CcittDecoder.Open(payload, spec.Fax!, context),
            PdfImageKind.Jbig2 => Jbig2Decoder.Open(payload, globals is null ? ReadOnlyMemory<byte>.Empty : globals, context),
            PdfImageKind.Jpeg2000 => Jpeg2000Decoder.Open(payload, context),
            _ => throw context.Unsupported()
        };
    private int SourceImageCodecRowBytes(IImageRowDecoder decoder, long origin)
    {
        var bytes = checked((long)decoder.Width * (decoder.Components + (decoder.HasAlpha ? 1 : 0)) * (decoder.Precision <= 8 ? 1 : 2));
        if (bytes > budget.Limits.MaxImageRowBytes || bytes > System.Array.MaxLength) throw budget.Limit("MaxImageRowBytes", origin);
        return (int)bytes;
    }
    private void ValidateSourceImageCodecFacts(SourceImageCodecHeader spec, IImageRowDecoder decoder, long origin)
    {
        if (decoder.Width != spec.Width || decoder.Height != spec.Height
            || spec.Components != 0 && decoder.Components != spec.Components
            || spec.Precision != 0 && decoder.Precision != spec.Precision
            || spec.DecodeComponents != 0 && spec.DecodeComponents != decoder.Components
            || spec.SMaskInData == 1 && !decoder.HasAlpha)
            throw budget.Malformed(origin);
        if (spec.Kind == PdfImageKind.Jpeg2000)
        { spec.Components = decoder.Components; spec.Precision = decoder.Precision; }
        budget.AdmitPixels((long)decoder.Width * decoder.Height, origin);
    }
    private static PngImageHeader ImageCodecMaskParent(SourceImageCodecHeader spec, Reference reference)
        => new(spec.Width, spec.Height, spec.Components, checked((long)spec.Width * spec.Height * spec.Components * (spec.Precision <= 8 ? 1 : 2)), spec.Mask, reference, spec.Precision);
    private void ReadImageCodecMask(Reference mask, SourceImageCodecHeader spec, Reference reference, long origin)
    {
        ContentLease? child = null; Exception? primary = null;
        try { child = new ContentLease(this, mask, form: true); child.ContinueImage(ImageCodecMaskParent(spec, reference)); child.Close(null, seal: true); }
        catch (Exception error) { primary = error; throw; }
        finally { child?.Close(primary, seal: false); }
    }
}
