namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private List<PdfSignatureIntegrityCandidate>? signatureIntegrityCandidates;
    private void RetainSignatureCandidate(int index, PdfSignatureInfo info, byte[] contents)
    {
        budget.Storage(128); budget.Work(1);
        (signatureIntegrityCandidates ??= new()).Add(new(index, info, contents));
    }
    internal PdfSignatureIntegrityContext CreateSignatureIntegrityContext(PdfSignatureInventory inventory, bool asynchronous)
    {
        int count = signatureIntegrityCandidates?.Count ?? 0;
        budget.Storage(checked(128L + 8L * count)); budget.Work(count);
        return new(budget, asynchronous, inventory, signatureIntegrityCandidates?.ToArray() ?? [], AcquireEmbeddedEvidence);
    }
}
