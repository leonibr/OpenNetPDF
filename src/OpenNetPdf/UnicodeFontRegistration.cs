namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal void EnsureShapedResultOwnerAlive() => ThrowIfDisposed();

    private FontMetrics ValidateUnicodeFontProgram(byte[] program, int length, PdfFontOptions limits,
        CancellationToken token, long started, ref long work, out long retainedMetrics,
        out UnicodeTrueTypeValidationResult? admitted, string operation)
    {
        admitted = null; retainedMetrics = 0;
        var operationWork = work;
        UnicodeTrueTypeValidationResult? candidate = null;
        var metricsStorage = 2 * ArrayStorage(95, 16) + 512;
        var reserved = false;
        try
        {
            if (length > 33_554_432) throw new PdfException("ResourceLimitExceeded", operation, "MaxFontProgramBytes", "PDF-080");
            candidate = UnicodeTrueTypeValidation.Validate(program, length, limits, operation,
                Charge, Reserve, ReleaseShapedStorage, Check);
            var facts = candidate.Facts;
            if (facts.CapHeight is not > 0 || facts.EstimatedStemV is not > 0)
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-013");
            Reserve(metricsStorage); reserved = true;
            var glyphs = new ushort[95]; var widths = new decimal[95];
            for (var i = 0; i < glyphs.Length; i++)
            {
                Charge(1); glyphs[i] = candidate.GlyphForScalar(i + 32, Charge, Check);
                widths[i] = candidate.AdvanceUnits(glyphs[i]) * 1000m / facts.UnitsPerEm;
            }
            var scale = 1000m / facts.UnitsPerEm;
            var metrics = new FontMetrics(facts.Name, glyphs, widths, facts.DescriptorFlags,
                facts.XMin * scale, facts.YMin * scale, facts.XMax * scale, facts.YMax * scale,
                facts.Ascent * scale, facts.Descent * scale, facts.CapHeight.Value * scale,
                facts.ItalicAngle, facts.EstimatedStemV.Value);
            Check(); admitted = candidate; candidate = null;
            retainedMetrics = metricsStorage; reserved = false;
            return metrics;
        }
        finally
        {
            work = operationWork;
            candidate?.Dispose();
            if (reserved) Release(metricsStorage);
        }
        void Check() => CheckBoundary(token, started, options.Deadline, operation);
        void Charge(long amount) => ChargeFontWork(amount, ref operationWork, token, started, operation);
        void Reserve(long amount)
        {
            Check();
            if (amount > options.MaxAccountedStorageBytes - liveStorage)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            liveStorage += amount;
        }
        void Release(long amount) { if (!disposed) liveStorage -= amount; }
    }
}
