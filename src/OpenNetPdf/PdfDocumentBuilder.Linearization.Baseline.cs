namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct LinearizationBaselineFacts(long IndirectObjects,
        long ExtraEncodedStreamBytes, int AnchorStreams, long HintPayloadBytes);
    private LinearizationBaselineFacts? saveLinearizationBaseline;

    private void CaptureLinearizationOptimizationBaseline(PdfLinearizationBudget budget, OptimizationPlan plan,
        SavedFont[] fonts, SavedImage[] images, PdfContentCompression compression,
        CancellationToken token, long started, TimeSpan deadline, ref long work, string operation)
    {
        long count = checked(3L + pageCount + (documentInfo is null ? 0 : 1) + savedOrdinaryContentPages
            + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount
            + PatternScopeObjectCount + transparencyObjectCount);
        int previousEncryptionObject = saveEncryptionObject;
        int baselineEncryptionObject = 0;
        if (saveEncryption is not null)
        {
            if (count >= int.MaxValue) throw budget.Unsupported("I54-offset-profile");
            baselineEncryptionObject = (int)count; count++;
        }
        if (count > Array.MaxLength) throw budget.Unsupported("I54-offset-profile");
        long storage = checked(1152L + 8L * count + ImportArrayStorage(CopiedEmitFrameCapacity, 64));
        budget.Reserve(storage, wipe: true);
        long[]? offsets = null; CopiedEmitFrame[]? frames = null;
        var previousCapture = saveLinearizationCapture;
        bool previousDryRun = saveLinearizationDryRun;
        PdfLinearizationSpool? spool = null; LinearizationCapture? capture = null; LinearizationLayout? layout = null;
        try
        {
            if (baselineEncryptionObject != 0) saveEncryptionObject = baselineEncryptionObject;
            budget.Work(count + CopiedEmitFrameCapacity + 64);
            offsets = new long[(int)count]; frames = new CopiedEmitFrame[CopiedEmitFrameCapacity];
            // These existing preflights prepare the exact expected resource
            // extents consumed by the shared producer, without output slots.
            saveLinearizationDryRun = true;
            PreflightTransparencyResources(fonts, images, checked(3 + pageCount + (documentInfo is null ? 0 : 1)
                + savedOrdinaryContentPages + usedFontObjectCount + usedImageObjectCount), frames, compression, plan.Work, operation);
            PreflightPatternPageScopeObjects(fonts, images, compression, frames, plan.Work, operation);
            PreflightCatalogOutputIntents(frames, plan.Work);
            PreflightNavigationObjects(frames, plan.Work, operation);
            PreflightAttachmentObjects(plan.Work, operation);
            PreflightPortfolioObject(plan.Work, operation);
            PreflightOptionalContentObjects(plan.Work, operation);

            spool = PdfLinearizationSpool.CreateCounting(budget);
            capture = new(this, budget, spool, offsets.Length, pageCount);
            BindLinearizationProtection(capture, counting: true, projectionOnly: true);
            saveLinearizationCapture = capture; saveLinearizationDryRun = false;
            long written = 0;
            EmitPreparedSaveDocument(spool, uint.MaxValue, compression, savedOrdinaryContentPages,
                fonts, images, offsets, frames, () => written, amount => written = checked(written + amount),
                CountText, CountRaw, CountRaw, plan.Work, token, started, deadline, ref work, operation);
            DescribeLinearizationObjects(capture);
            int beforeAnchors = capture.ObjectCount;
            var planned = PlanLinearizationLayout(capture, asynchronous: false);
            if (!planned.IsCompleted) throw new InvalidOperationException("Count-only linearization planning suspended.");
            layout = planned.GetAwaiter().GetResult();
            int anchors = capture.ObjectCount - beforeAnchors;
            long anchorBytes = saveEncryption is null ? 0 : checked(anchors * PdfEncryptionContext.CiphertextLength(0));
            saveLinearizationBaseline = new(checked(layout.Numbers.LongLength + 2),
                checked(layout.HintPayloadLength + anchorBytes), anchors, layout.HintPayloadLength);

            void CountText(ReadOnlySpan<char> text)
            {
                plan.Work(text.Length); spool.AdvanceCount(text.Length); written = checked(written + text.Length);
            }
            void CountRaw(ReadOnlySpan<byte> bytes)
            {
                plan.Work(bytes.Length); spool.AdvanceCount(bytes.Length); written = checked(written + bytes.Length);
            }
        }
        catch (PdfException error) when (operation == "SaveAsync" && error.Operation == "Save")
        {
            // Only private synchronous CPU producers are reused here. Their
            // product diagnostics retain their facts under the actual caller;
            // original cancellation, host and credential exceptions are untouched.
            var mapped = new PdfException(error.Code, operation, error.LimitName,
                error.FeatureId, error.SourceOffset, error.RecoveryFailureReason) { ShapingFailure = error.ShapingFailure };
            foreach (System.Collections.DictionaryEntry entry in error.Data) mapped.Data[entry.Key] = entry.Value;
            throw mapped;
        }
        finally
        {
            saveLinearizationCapture = previousCapture; saveLinearizationDryRun = previousDryRun;
            saveEncryptionObject = previousEncryptionObject;
            try { layout?.Dispose(); }
            finally
            {
                try { capture?.Dispose(); }
                finally
                {
                    try { spool?.Dispose(); }
                    finally
                    {
                        if (offsets is not null) Array.Clear(offsets);
                        if (frames is not null) Array.Clear(frames);
                        budget.Release(storage);
                    }
                }
            }
        }
    }
}
