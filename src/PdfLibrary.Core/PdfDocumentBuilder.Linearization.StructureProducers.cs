namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void EmitStructureObjectStart(int number, TextFragment emit, Action<long> work, bool record)
    {
        if (record && !saveLinearizationDryRun && saveLinearizationCapture is { } capture)
            capture.Begin(number, capture.Spool.Position);
        EmitLinearizationObjectStart(number, null, () => saveLinearizationCapture?.Spool.Position ?? 0, emit, work);
    }

    private void EmitStructureReference(int number, TextFragment emit, Action<long> work, bool record)
        => EmitLinearizationReference(number, () => saveLinearizationCapture?.Spool.Position ?? 0, emit, work, record);

    private void EmitStructureReferenceField(string key, int number, TextFragment emit, Action<long> work, bool record)
    {
        work(1); if (number == 0) return;
        emit(key); EmitStructureReference(number, emit, work, record); emit(" 0 R");
    }

    private async ValueTask WriteStructureReferenceFieldAsync(string key, int number, BlankAsyncWriter writer)
    {
        writer.ChargeGeometry(1); if (number == 0) return;
        await WriteAsyncLiteral(writer, key).ConfigureAwait(false);
        await WriteLinearizationReferenceAsync(writer, number).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " 0 R").ConfigureAwait(false);
    }
}
