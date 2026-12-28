namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfImportPlaintext? generatedPlaintext;
    private PatternOperation? currentPatternOperation;
    private void ClearRetainedImportPlaintext()
    {
        generatedPlaintext?.Clear(); generatedPlaintext=null;
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        { batch.Plaintext?.Clear(); batch.Plaintext = null; }
        for (var batch = attachmentImports; batch is not null; batch = batch.Next)
        { batch.Plaintext?.Clear(); batch.Plaintext = null; }
    }
}
