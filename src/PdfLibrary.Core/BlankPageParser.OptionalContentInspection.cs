namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool retainOptionalContentInventory;
    internal void SelectOptionalContentInventory() => retainOptionalContentInventory = true;
    internal void ClearOptionalContentInventory()
    { retainOptionalContentInventory = false; ResetSourceOptionalContent(); ClearSourceMarkerState(textProgram); }

    internal PdfOptionalContent FinishOptionalContentInventory()
    {
        SnapshotSourceOptionalContent(sourceOptionalContent?.Origin ?? throw new InvalidOperationException("Optional content catalog has not been read."));
        var result = DetachSourceOptionalContentSnapshot();
        ResetSourceOptionalContent(); retainOptionalContentInventory = false;
        return result;
    }
}
