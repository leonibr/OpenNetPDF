namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    internal async ValueTask<PdfDecodedImageInfo> DecodeAssetSamples(PdfAssetBinding binding,
        Stream destination, long maximumOutput, bool asynchronous)
    {
        budget.Storage(8192);
        byte[]? payload = null, globals = null, row = null;
        IImageRowDecoder? decoder = null; ImageCodecBudget? context = null;
        long rowStorage = 0; Exception? primary = null;
        try
        {
            budget.Storage(32); var reference = new Reference(binding.Number, binding.Generation);
            var source = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            if (!source.Stream || source.Start != binding.Start || source.Length != binding.Length || source.Value is not Dictionary dictionary)
                throw AssetMalformed();
            await AdmitAssetSampleProperties(dictionary, asynchronous).ConfigureAwait(false);
            budget.CheckImageResource(reference.Object, reference.Generation, source.Start);
            context = SourceImageCodecBudget(source.Start);
            var spec = asynchronous
                ? await ReadSourceImageCodecHeaderAsync(dictionary, reference, source.Start).ConfigureAwait(false)
                : ReadSourceImageCodecHeader(dictionary, reference, source.Start);
            if (spec is not null)
            {
                AdmitSourceImageCodecHeader(spec, source.Start);
                payload = asynchronous ? await ReadImageCodecPayloadAsync(reference, source.Start).ConfigureAwait(false)
                    : ReadImageCodecPayload(reference, source.Start);
                if (spec.Globals is { } identity)
                    globals = asynchronous ? await ReadImageCodecGlobalsAsync(identity, source.Start,
                        ImageCodecEncodedLimit - spec.EncodedLength, ImageCodecEncodedLimit - payload.Length).ConfigureAwait(false)
                        : ReadImageCodecGlobals(identity, source.Start,
                            ImageCodecEncodedLimit - spec.EncodedLength, ImageCodecEncodedLimit - payload.Length);
                decoder = OpenSourceImageCodec(spec, payload, globals, context);
                ValidateSourceImageCodecFacts(spec, decoder, source.Start);
            }
            else
            {
                var filters = await GeneralSampledFilter(dictionary, source.Start, asynchronous).ConfigureAwait(false);
                var sampled = await ReadGeneralSampledHeader(dictionary, reference, source.Start, asynchronous, filters.RunLength).ConfigureAwait(false);
                var facts = sampled.Samples;
                budget.AdmitPixels(checked(facts.Width * facts.Height), source.Start);
                // Existing transport acquisition charges growth/overlap, limits and actual source reads.
                payload = asynchronous ? await ReadImageCodecPayloadAsync(reference, source.Start, terminal: false,
                    maximumBytes: facts.Decoded, useImageLimit: false, limitName: "MaxImageDecodedBytes", decodedByte: Produced).ConfigureAwait(false)
                    : ReadImageCodecPayload(reference, source.Start, terminal: false,
                        maximumBytes: facts.Decoded, useImageLimit: false, limitName: "MaxImageDecodedBytes", decodedByte: Produced);
                if (payload.LongLength != facts.Decoded) throw AssetMalformed();
                decoder = new AssetSampleRows(payload, facts, context);

                void Produced(long offset)
                {
                    if (offset >= facts.Decoded) throw AssetMalformed();
                    var samples = checked(facts.Width * facts.Components);
                    var packedRow = (samples * facts.Precision + 7) / 8;
                    var within = offset % packedRow;
                    var before = Math.Min(samples, within * 8 / facts.Precision);
                    var after = Math.Min(samples, (within + 1) * 8 / facts.Precision);
                    var produced = (after - before) * (facts.Precision > 8 ? 2 : 1);
                    if (produced != 0) context.Produced(produced);
                }
            }
            if (decoder.Components is not (1 or 3) || decoder.Precision is < 1 or > 16) throw context.Unsupported();
            var rowBytes = SourceImageCodecRowBytes(decoder, source.Start);
            if (decoder.Width > budget.Limits.MaxImageDimension || decoder.Height > budget.Limits.MaxImageDimension)
                throw budget.Limit("MaxImageDimension", source.Start);
            if ((long)decoder.Width * decoder.Height > budget.Limits.MaxImagePixels) throw budget.Limit("MaxImagePixels", source.Start);
            if (rowBytes > budget.Limits.MaxImageDecodedBytes / decoder.Height) throw budget.Limit("MaxImageDecodedBytes", source.Start);
            var info = new PdfDecodedImageInfo(decoder.Width, decoder.Height,
                decoder.Components == 1 ? PdfDecodedImageColor.Gray : PdfDecodedImageColor.Rgb,
                decoder.Precision, decoder.Precision <= 8 ? 8 : 16, decoder.HasAlpha, rowBytes, checked((long)rowBytes * decoder.Height));
            context.Reserve(ImageCodecArrayStorage(rowBytes)); rowStorage = ImageCodecArrayStorage(rowBytes);
            context.Work(rowBytes); row = new byte[rowBytes];
            long written = 0;
            for (var y = 0; y < decoder.Height; y++)
            {
                context.Check(); if (!decoder.ReadRow(row)) throw context.Malformed();
                for (var at = 0; at < row.Length; at += 1024)
                {
                    var count = Math.Min(1024, row.Length - at); context.Work(count);
                    if (count > maximumOutput - written) throw budget.Limit("MaxOutputBytes", source.Start);
                    try
                    {
                        if (asynchronous) await destination.WriteAsync(row.AsMemory(at, count), budget.Token).ConfigureAwait(false);
                        else destination.Write(row.AsSpan(at, count));
                    }
                    catch (Exception error) { AssetDestinationFailure = error; throw; }
                    written += count; context.Check();
                }
            }
            decoder.Complete();
            if (spec?.Globals is { } globalIdentity) budget.AdmitImageMask(globalIdentity.Object, globalIdentity.Generation, source.Start);
            budget.AdmitImage(reference.Object, reference.Generation, source.Start);
            if (written != info.ByteLength) throw new InvalidOperationException("Decoded image byte count mismatch.");
            try
            {
                if (asynchronous) await destination.FlushAsync(budget.Token).ConfigureAwait(false);
                else destination.Flush();
            }
            catch (Exception error) { AssetDestinationFailure = error; throw; }
            budget.Check(); return info;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { decoder?.Dispose(); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                decoder = null; RetireSecurityPayload(row); row = null;
                if (rowStorage != 0) context!.Release(rowStorage);
                if (payload is not null) { var held = ImageCodecArrayStorage(payload.Length); RetireSecurityPayload(payload); payload = null; budget.ReleaseStorage(held); }
                if (globals is not null) { var held = ImageCodecArrayStorage(globals.Length); RetireSecurityPayload(globals); globals = null; budget.ReleaseStorage(held); }
                context?.Dispose(); context = null; destination = null!; budget.ReleaseStorage(8192);
            }
        }
    }

    private async ValueTask AdmitAssetSampleProperties(Dictionary dictionary, bool asynchronous)
    {
        var components = 0;
        if (TryGet(dictionary, "ColorSpace", out var rawColor))
        {
            var color = await Resolve(rawColor).ConfigureAwait(false);
            if (color is not Null)
            {
                if (color is not Name name) throw Unsupported();
                components = Matches(name.Bytes, "DeviceGray") ? 1 : Matches(name.Bytes, "DeviceRGB") ? 3 : throw Unsupported();
            }
        }
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (Matches(pair.Key, "SMask") || Matches(pair.Key, "Mask"))
            {
                // Stream references cannot be passed to the nonstream value resolver.
                if (pair.Value is Reference reference)
                {
                    var target = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                    if (target.Stream || target.Value is not Null) throw Unsupported();
                }
                else if (await Resolve(pair.Value).ConfigureAwait(false) is not Null) throw Unsupported();
            }
            else if (Matches(pair.Key, "ImageMask") || Matches(pair.Key, "Interpolate"))
            {
                var value = await Resolve(pair.Value).ConfigureAwait(false);
                if (value is Boolean { IsTrue: true }) throw Unsupported();
                if (value is not Null and not Boolean) throw AssetMalformed();
            }
            else if (Matches(pair.Key, "Intent"))
            {
                var value = await Resolve(pair.Value).ConfigureAwait(false);
                if (value is not Null && (value is not Name name || !Matches(name.Bytes, "RelativeColorimetric"))) throw Unsupported();
            }
            else if (Matches(pair.Key, "Decode"))
            {
                var value = await Resolve(pair.Value).ConfigureAwait(false);
                if (value is Null) continue;
                if (value is not Array array || array.Items.Count is not (2 or 6)
                    || components != 0 && array.Items.Count != 2 * components) throw AssetMalformed();
                for (var i = 0; i < array.Items.Count; i++)
                {
                    budget.Work(1);
                    if (await Resolve(array.Items[i]).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real)) throw AssetMalformed();
                    if (number.Real != i % 2) throw Unsupported();
                }
            }
        }
        ValueTask<Value> Resolve(Value value) => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
        PdfException Unsupported() => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-032");
    }

    // Same native unsigned unpacking as I33 sampled rows; source transport remains
    // independent from the builder's owned-image handle and external alpha planes.
    private sealed class AssetSampleRows(ReadOnlyMemory<byte> payload, PngImageHeader facts, ImageCodecBudget budget) : IImageRowDecoder
    {
        private ReadOnlyMemory<byte>? payload = payload;
        private int nextRow;
        public int Width => checked((int)facts.Width);
        public int Height => checked((int)facts.Height);
        public int Components => facts.Components;
        public int Precision => facts.Precision;
        public bool HasAlpha => false;
        public bool ReadRow(Span<byte> destination)
        {
            var bytes = payload ?? throw new ObjectDisposedException(nameof(AssetSampleRows));
            if (nextRow == Height) return false;
            var packed = checked(((long)Width * Components * Precision + 7) / 8);
            var count = checked(Width * Components); var at = 0;
            for (var sample = 0; sample < count; sample++)
            {
                budget.Work(4 + Precision);
                var bit = packed * nextRow * 8 + (long)sample * Precision; var value = 0;
                for (var b = 0; b < Precision; b++)
                    value = value << 1 | (bytes.Span[(int)((bit + b) >> 3)] >> (7 - (int)((bit + b) & 7)) & 1);
                if (Precision > 8) destination[at++] = (byte)(value >> 8);
                destination[at++] = (byte)value;
            }
            // Acquisition already debited canonical production, including failed prefixes.
            nextRow++; budget.Check(); return true;
        }
        public void Complete() { budget.Check(); if (nextRow != Height) throw budget.Malformed(); }
        public void Dispose() { payload = null; }
    }
}
