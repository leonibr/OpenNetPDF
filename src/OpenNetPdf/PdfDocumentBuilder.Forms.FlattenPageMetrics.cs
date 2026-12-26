namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private FormFlattenInvocationCounts MeasureFormFlattenNativePage(FormAppearanceCandidate c, Page page,
        Func<CopiedPdfObject, CopiedPdfValue> value, CancellationToken token)
    {
        if (page.Copied is not { } copied) return default;
        using var borrowed = PatternOperation.Borrow(this, c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
        using var context = new ContentInventoryContext(this, borrowed, page, token);
        byte[] program = ReadContentInventoryProgram(context, copied.Contents);
        context.Storage(1024);
        var dictionary = new CopiedPdfValue(CopiedPdfKind.Dictionary,
            entries: [new("Resources"u8.ToArray(), copied.Resources)]);
        var source = new CopiedPdfObject(-1, CopiedPdfStreamKind.Form) { Value = dictionary, Stream = program };
        var metrics = MeasureFormFlattenExecution(c, page, source,
            obj => ReferenceEquals(obj, source) ? dictionary : value(obj), token);
        // The measuring view adds no invocation to the real page program.
        return new(metrics.Forms - 1L, metrics.Patterns, metrics.Transparency);
    }

    private FormFlattenInvocationCounts MeasureFormFlattenOrdinaryPage(FormAppearanceCandidate c, Page page)
    {
        var baseline = FormFlattenPageInvocations(page, c.Work);
        long patterns = baseline.Patterns, transparency = baseline.Transparency;
        TraverseAuthoredPatterns(null, null, c.Work, c.Operation.Name, (current, patternCalls, transparencyCalls) => {
            c.Work(); if (ReferenceEquals(current, page)) { patterns = Math.Max(patterns, patternCalls); transparency = Math.Max(transparency, transparencyCalls); }
        });
        AdmitAuthoredTransparencyTraversal(c.Work, c.Operation.Name, (current, calls) => {
            c.Work(); if (ReferenceEquals(current, page)) transparency = Math.Max(transparency, calls);
        });
        return new(baseline.Forms, patterns, transparency);
    }
}
