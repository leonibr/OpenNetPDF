namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record LossyImageReplacement(int Width, int Height, byte[] Bytes);

    private LossyImageReplacement? LossyReplacement(PdfImage image)
        => optimizationPlan is { } plan && plan.LossyImages.TryGetValue(image, out var value) ? value : null;

    private void StageLossyImages(OptimizationPlan plan, SavedImage[] images, LossyImageSettings settings)
    {
        plan.Reserve(2048);
        var held = new Dictionary<PdfImage, PdfLossyImageOptimizationReason>(ReferenceEqualityComparer.Instance);
        var seen = new HashSet<PdfImage>(ReferenceEqualityComparer.Instance);
        try
        {
            // Reverse dependency facts come from the retained typed graph, not
            // visible-use guesses. A proxy may also be an ordinary image use.
            for (var binding = authoredStructure?.FirstObject; binding is not null; binding = binding.Next)
            {
                plan.Edge();
                if (binding.Target is PdfImage image) Hold(image, PdfLossyImageOptimizationReason.IdentityPreserved);
                else if (binding.Target is CopiedPdfObject { ContentEditImage: { } proxy }) Hold(proxy, PdfLossyImageOptimizationReason.IdentityPreserved);
            }
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                plan.Object(); if (!obj.SaveReachable) continue;
                var dictionary = Resolve(OptimizationValue(obj.FormOutputValue ?? obj.Value));
                if (dictionary.Kind != CopiedPdfKind.Dictionary) continue;
                foreach (var entry in dictionary.Entries)
                {
                    plan.Edge();
                    bool mask = CopiedKey(entry.Name, "Mask", plan.Work) || CopiedKey(entry.Name, "SMask", plan.Work);
                    if (mask)
                    {
                        var value = entry.Value;
                        for (int depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
                        {
                            plan.Edge(); if (depth == plan.Limits.Depth) throw plan.Limit("MaxOptimizationDepth");
                            var target = value.Target ?? throw new InvalidOperationException("A retained mask reference has no target.");
                            if (target.ContentEditImage is { } dependency) Hold(dependency, PdfLossyImageOptimizationReason.MaskOrAlphaPreserved);
                            value = OptimizationValue(target.FormOutputValue ?? target.Value);
                        }
                        if (obj.ContentEditImage is { } parent) Hold(parent, PdfLossyImageOptimizationReason.MaskOrAlphaPreserved);
                    }
                    if (obj.ContentEditImage is { } own && (CopiedKey(entry.Name, "StructParent", plan.Work) || CopiedKey(entry.Name, "OC", plan.Work)))
                        Hold(own, PdfLossyImageOptimizationReason.IdentityPreserved);
                }
            }
            foreach (var saved in images)
            {
                plan.Edge(); var image = saved.Use.Image;
                if (seen.Contains(image)) continue;
                plan.Reserve(128); seen.Add(image); plan.Object();
                if ((long)plan.LossyEntries.Count + plan.Notices.Count >= plan.Limits.Diagnostics) throw plan.Limit("MaxOptimizationDiagnostics");
                plan.Reserve(384); // Entry, list capacity growth and immutable report view.
                long before = image.IsPng ? saved.ColorLength : image.Length;
                var reason = PdfLossyImageOptimizationReason.WithinBounds;
                int width = image.PixelWidth, height = image.PixelHeight;
                long after = before;
                if (image.OptionalContentIdentity is not null) reason = PdfLossyImageOptimizationReason.IdentityPreserved;
                else if (held.TryGetValue(image, out var hold)) reason = hold;
                else if (image.HasAlpha || image.HasGlobals) reason = PdfLossyImageOptimizationReason.MaskOrAlphaPreserved;
                else if (image.Kind is not (PdfImageKind.Sampled or PdfImageKind.Jpeg) || image.Precision != 8 || image.Components is not (1 or 3))
                    reason = PdfLossyImageOptimizationReason.CodecOrPrecisionPreserved;
                else if (image.ColorSpaceIdentity is ColorSpaceDefinition color && color.Kind is not (ColorSpaceKind.Gray or ColorSpaceKind.Rgb)
                    || !DefaultDecode(image)) reason = PdfLossyImageOptimizationReason.ColorOrDecodePreserved;
                else
                {
                    // Select a limiting rational, then floor both axes exactly.
                    long numerator = 1, denominator = 1;
                    if (settings.Width < width) { numerator = settings.Width; denominator = width; }
                    if ((long)settings.Height * denominator < numerator * height)
                    { numerator = settings.Height; denominator = height; }
                    int w = Math.Max(1, checked((int)((long)width * numerator / denominator)));
                    int h = Math.Max(1, checked((int)((long)height * numerator / denominator)));
                    if (w != width || h != height)
                    {
                        byte[]? encoded = null;
                        try
                        {
                            encoded = DownsampleLossyImage(plan, image, w, h);
                            plan.Reserve(128);
                            var candidate = new LossyImageReplacement(w, h, encoded);
                            if (LossyBodyBytes(plan, saved, null, before) > LossyBodyBytes(plan, saved, candidate, encoded.LongLength))
                            {
                                plan.Reserve(256); plan.LossyImages.Add(image, candidate);
                                plan.FinalStreams[saved.Object] = encoded.LongLength;
                                width = w; height = h; after = encoded.LongLength; encoded = null;
                                reason = PdfLossyImageOptimizationReason.Downsampled; plan.LossyChanged++;
                            }
                            else reason = PdfLossyImageOptimizationReason.NotSmaller;
                        }
                        finally { if (encoded is not null) { Array.Clear(encoded); plan.Release(checked(64L + encoded.Length)); } }
                    }
                }
                plan.LossyEntries.Add(new(plan.LossyEntries.Count, reason, image.PixelWidth, image.PixelHeight, width, height,
                    EncryptionCensusStreamLength(before), EncryptionCensusStreamLength(after)));
            }
        }
        finally { held.Clear(); seen.Clear(); }

        void Hold(PdfImage image, PdfLossyImageOptimizationReason reason)
        {
            plan.Edge();
            if (reason == PdfLossyImageOptimizationReason.IdentityPreserved && !plan.IdentityImages.Contains(image))
            { plan.Reserve(128); plan.IdentityImages.Add(image); }
            if (held.TryGetValue(image, out var previous))
            { if (previous != PdfLossyImageOptimizationReason.IdentityPreserved) held[image] = reason; return; }
            plan.Reserve(192); held.Add(image, reason);
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                plan.Edge(); if (depth++ == plan.Limits.Depth) throw plan.Limit("MaxOptimizationDepth");
                var target = value.Target ?? throw new InvalidOperationException("A retained image reference has no target.");
                value = OptimizationValue(target.FormOutputValue ?? target.Value);
            }
            return value;
        }
        bool DefaultDecode(PdfImage image)
        {
            if (image.Decode.Length == 0) return true;
            if (image.Decode.Length != 2 * image.Components) return false;
            for (int i = 0; i < image.Decode.Length; i++) { plan.Work(1); if (image.Decode[i] != (i % 2)) return false; }
            return true;
        }
    }

    private long LossyBodyBytes(OptimizationPlan plan, SavedImage saved, LossyImageReplacement? replacement, long bytes)
    {
        plan.Reserve(2048);
        bool plaintext = saveEncryptionPlaintext, capturing = plan.Capturing, counting = saveEncryptionCounting;
        try
        {
            saveEncryptionPlaintext = false; plan.Capturing = false; saveEncryptionCounting = true;
            plan.Work(2048); Span<char> header = stackalloc char[1024];
            int length = replacement is not null ? FormatLossyImageObject(saved, replacement, header)
                : saved.Use.Image.IsPng ? FormatPngObject(saved, false, header) : FormatImageObject(saved, header);
            return checked(length + EncryptionCensusStreamLength(bytes) + "\nendstream\nendobj\n".Length);
        }
        finally { saveEncryptionPlaintext = plaintext; plan.Capturing = capturing; saveEncryptionCounting = counting; plan.Release(2048); }
    }
}
