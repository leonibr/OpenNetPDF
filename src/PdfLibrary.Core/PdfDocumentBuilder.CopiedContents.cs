namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Borrow the admitted root without rewriting its independently owned graph.
    // A Contents array object is a container, never a member of the emitted array.
    private CopiedPdfValue CopiedContentsRoot(CopiedPdfValue value, Action<long> charge)
    {
        for (var depth = 0; value is { Kind: CopiedPdfKind.Reference, Target: { Stream: null } target }; depth++)
        {
            charge(1);
            if (depth >= copiedObjectCount) throw new InvalidOperationException("An admitted Contents root contains a reference cycle.");
            value = target.Value;
        }
        return value;
    }
}
