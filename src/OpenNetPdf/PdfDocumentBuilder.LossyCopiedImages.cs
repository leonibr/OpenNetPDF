namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void StageLossyCopiedImages(OptimizationPlan plan, LossyImageSettings settings)
    {
        plan.Reserve(2048);
        var values = new LossyCopiedValues(this, plan);
        var masks = new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var identities = new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        try
        {
            for (var binding = authoredStructure?.FirstObject; binding is not null; binding = binding.Next)
            { plan.Edge(); if (binding.Target is CopiedPdfObject target) Add(identities, target); }
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                plan.Object(); if (!obj.SaveReachable) continue;
                var body = values.Resolve(OptimizationValue(StructureObjectOutput(obj)));
                if (body.Kind != CopiedPdfKind.Dictionary) continue;
                foreach (var entry in body.Entries)
                {
                    plan.Edge();
                    if (!CopiedKey(entry.Name, "Mask", plan.Work) && !CopiedKey(entry.Name, "SMask", plan.Work)) continue;
                    var value = entry.Value;
                    for (int depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
                    {
                        plan.Edge(); if (depth == plan.Limits.Depth) throw plan.Limit("MaxOptimizationDepth");
                        var target = value.Target ?? throw values.Malformed();
                        if (target.StreamKind == CopiedPdfStreamKind.Image) Add(masks, target);
                        value = OptimizationValue(target.FormOutputValue ?? target.Value);
                    }
                }
            }
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                plan.Edge();
                if (!obj.SaveReachable || obj.StreamKind != CopiedPdfStreamKind.Image || obj.ContentEditImage is not null
                    || masks.Contains(obj) || OptimizationStream(obj) is not { } original) continue;
                plan.Object();
                if ((long)plan.LossyEntries.Count + plan.Notices.Count >= plan.Limits.Diagnostics) throw plan.Limit("MaxOptimizationDiagnostics");
                plan.Reserve(384);
                var body = values.Resolve(OptimizationValue(StructureObjectOutput(obj)));
                long nativeWidth = values.Integer(body, "Width"), nativeHeight = values.Integer(body, "Height");
                if (nativeWidth <= 0 || nativeWidth > int.MaxValue || nativeHeight <= 0 || nativeHeight > int.MaxValue) throw values.Malformed();
                int width = (int)nativeWidth, height = (int)nativeHeight, outputWidth = width, outputHeight = height;
                long after = original.LongLength;
                var reason = PdfLossyImageOptimizationReason.WithinBounds;
                LossyCopiedCodec? codec = null; int channels = 0;
                if (identities.Contains(obj) || obj.AnnotationOptionalIdentity is not null || values.Present(body, "StructParent") || values.Present(body, "OC"))
                    reason = PdfLossyImageOptimizationReason.IdentityPreserved;
                else if (values.Present(body, "Mask") || values.Present(body, "SMask") || values.Present(body, "Matte")
                    || values.Field(body, "ImageMask") is { Kind: CopiedPdfKind.Boolean, Integer: 1 }
                    || values.Field(body, "SMaskInData") is { Kind: CopiedPdfKind.Number } smid && (smid.Integer is { } integer ? integer : smid.Real) != 0)
                    reason = PdfLossyImageOptimizationReason.MaskOrAlphaPreserved;
                else if ((codec = ReadLossyCopiedCodec(plan, values, body)) is null
                    || values.Integer(body, "BitsPerComponent") != 8)
                    reason = PdfLossyImageOptimizationReason.CodecOrPrecisionPreserved;
                else if ((channels = DeviceChannels(values.Field(body, "ColorSpace"))) == 0 || !DefaultDecode(body, channels))
                    reason = PdfLossyImageOptimizationReason.ColorOrDecodePreserved;
                else if (!Closed(body)) reason = PdfLossyImageOptimizationReason.UnsupportedDictionaryPreserved;
                else
                {
                    long numerator = 1, denominator = 1;
                    if (settings.Width < width) { numerator = settings.Width; denominator = width; }
                    if ((long)settings.Height * denominator < numerator * height) { numerator = settings.Height; denominator = height; }
                    int w = Math.Max(1, checked((int)((long)width * numerator / denominator)));
                    int h = Math.Max(1, checked((int)((long)height * numerator / denominator)));
                    if (w != width || h != height)
                    {
                        byte[]? encoded = null;
                        try
                        {
                            encoded = DownsampleLossyCopiedImage(plan, values, body, original, codec.Value, width, height, channels, w, h);
                            var candidate = values.Header(body, encoded.LongLength, values.Name("FlateDecode"), null, w, h);
                            if (CopiedLossyBodyBytes(plan, values, body, original.LongLength) > CopiedLossyBodyBytes(plan, values, candidate, encoded.LongLength))
                            {
                                plan.Reserve(640); plan.LossyCopiedImages.Add(obj);
                                plan.Values[obj.FormOutputValue ?? obj.Value] = candidate; plan.Values[body] = candidate;
                                plan.Streams.Add(obj, encoded); plan.FinalStreams[obj.SaveObject] = encoded.LongLength;
                                outputWidth = w; outputHeight = h; after = encoded.LongLength; encoded = null;
                                reason = PdfLossyImageOptimizationReason.Downsampled; plan.LossyChanged++;
                            }
                            else reason = PdfLossyImageOptimizationReason.NotSmaller;
                        }
                        finally { if (encoded is not null) { Array.Clear(encoded); plan.Release(checked(64L + encoded.Length)); } }
                    }
                }
                plan.LossyEntries.Add(new(plan.LossyEntries.Count, reason, width, height, outputWidth, outputHeight,
                    EncryptionCensusStreamLength(original.LongLength), EncryptionCensusStreamLength(after)));
                plan.Reserve(128); plan.CopiedLossyEntries.Add(obj, plan.LossyEntries.Count - 1);
            }
        }
        finally { masks.Clear(); identities.Clear(); }

        void Add(HashSet<CopiedPdfObject> set, CopiedPdfObject value)
        { plan.Edge(); if (set.Contains(value)) return; plan.Reserve(128); set.Add(value); }
        int DeviceChannels(CopiedPdfValue? color)
        {
            if (color?.Kind == CopiedPdfKind.Array && color.Items.Length == 1) color = values.Resolve(color.Items[0]);
            return values.Named(color, "DeviceGray") ? 1 : values.Named(color, "DeviceRGB") ? 3 : 0;
        }
        bool DefaultDecode(CopiedPdfValue body, int channels)
        {
            var decode = values.Field(body, "Decode"); if (decode is null || decode.Kind == CopiedPdfKind.Null) return true;
            if (decode.Kind != CopiedPdfKind.Array || decode.Items.Length != 2 * channels) return false;
            for (int i = 0; i < decode.Items.Length; i++)
            {
                plan.Edge(); var number = values.Resolve(decode.Items[i]);
                if (number.Kind != CopiedPdfKind.Number || (number.Integer is { } integer ? integer : number.Real) != i % 2) return false;
            }
            return true;
        }
        bool Closed(CopiedPdfValue body)
        {
            foreach (var entry in body.Entries)
            {
                plan.Edge(); var name = entry.Name.AsSpan();
                if (!name.SequenceEqual("Type"u8) && !name.SequenceEqual("Subtype"u8) && !name.SequenceEqual("Width"u8)
                    && !name.SequenceEqual("Height"u8) && !name.SequenceEqual("BitsPerComponent"u8) && !name.SequenceEqual("ColorSpace"u8)
                    && !name.SequenceEqual("Decode"u8) && !name.SequenceEqual("Interpolate"u8) && !name.SequenceEqual("Intent"u8)
                    && !name.SequenceEqual("Length"u8) && !name.SequenceEqual("Filter"u8) && !name.SequenceEqual("DecodeParms"u8)) return false;
            }
            return true;
        }
    }

    private void RefreshLossyCopiedEntryLengths(OptimizationPlan plan)
    {
        foreach (var pair in plan.CopiedLossyEntries)
        {
            plan.Work(1);
            if (!plan.FinalStreams.TryGetValue(pair.Key.SaveObject, out long length))
                throw new InvalidOperationException("A final copied image has no physical stream census entry.");
            var entry = plan.LossyEntries[pair.Value];
            long projected = EncryptionCensusStreamLength(length);
            if (projected == entry.OutputEncodedBytes) continue;
            plan.Reserve(128);
            plan.LossyEntries[pair.Value] = new(entry.ImageIndex, entry.Reason, entry.OriginalPixelWidth, entry.OriginalPixelHeight,
                entry.OutputPixelWidth, entry.OutputPixelHeight, entry.OriginalEncodedBytes, projected);
        }
    }

    private long CopiedLossyBodyBytes(OptimizationPlan plan, LossyCopiedValues values, CopiedPdfValue body, long length)
    {
        long storage = checked(2112L + System.Runtime.CompilerServices.Unsafe.SizeOf<CopiedEmitFrame>() * (long)CopiedEmitFrameCapacity);
        plan.Reserve(storage); plan.Work(2L * CopiedEmitFrameCapacity);
        CopiedEmitFrame[]? frames = null; bool plain = saveEncryptionPlaintext, counting = saveEncryptionCounting, capturing = plan.Capturing;
        try
        {
            frames = new CopiedEmitFrame[CopiedEmitFrameCapacity];
            saveEncryptionPlaintext = false; saveEncryptionCounting = true; plan.Capturing = false;
            long payload = EncryptionCensusStreamLength(length);
            body = values.Header(body, payload, null, null, lengthOnly: true);
            long bytes = checked(8L + payload + 10);
            EmitCopiedValue(body, 0, text => { plan.Work(text.Length); bytes = checked(bytes + text.Length); }, plan.Work, frames);
            return bytes;
        }
        finally
        {
            saveEncryptionPlaintext = plain; saveEncryptionCounting = counting; plan.Capturing = capturing;
            if (frames is not null) Array.Clear(frames); plan.Release(storage);
        }
    }
}
