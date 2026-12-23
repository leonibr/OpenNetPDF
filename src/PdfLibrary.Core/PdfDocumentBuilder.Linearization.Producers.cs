namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private PdfLinearizationSettings? saveLinearization;
    private LinearizationCapture? saveLinearizationCapture;
    private bool saveLinearizationDryRun;

    private int AppendLinearizationObjectReference(Span<char> buffer, int length, int number, bool record = true)
    {
        length = FormatColorPatternReference(buffer, length, number, record ? saveLinearizationCapture?.Spool.Position : null);
        return Append(buffer, length, " 0 R");
    }

    private int AppendLinearizationObjectNumber(Span<char> buffer, int length, int number)
        => FormatColorPatternObject(buffer, length, number, saveLinearizationCapture?.Spool.Position);

    // Only the actual producer calls these typed boundaries. A count-only call
    // uses the same fixed width but does not record slots in the live spool.
    private void EmitLinearizationObjectStart(int number, long[]? offsets, Func<long> position,
        TextFragment emit, Action<long> charge)
    {
        if (offsets is not null)
        {
            long at = position(); offsets[number] = at;
            if (!saveLinearizationDryRun) saveLinearizationCapture?.Begin(number, at);
        }
        Span<char> digits = stackalloc char[32]; charge(32);
        int length = AppendNumber(digits, 0, number, saveLinearization is null ? null : "D10");
        emit(digits[..length]); emit(" 0 obj\n");
    }
    private void EmitLinearizationReference(int number, Func<long> position, TextFragment emit,
        Action<long> charge, bool record = true)
    {
        number = optimizationPlan?.Canonical(number) ?? number;
        if (record && !saveLinearizationDryRun) saveLinearizationCapture?.Number(number, position());
        Span<char> digits = stackalloc char[32]; charge(32);
        int length = AppendNumber(digits, 0, number, saveLinearization is null ? null : "D10");
        emit(digits[..length]);
    }
    private async ValueTask WriteLinearizationObjectStartAsync(BlankAsyncWriter writer, long[] offsets, int number)
    {
        offsets[number] = writer.BytesWritten;
        if (!saveLinearizationDryRun) saveLinearizationCapture?.Begin(number, writer.BytesWritten);
        int length = AppendNumber(writer.Characters!, 0, number, saveLinearization is null ? null : "D10");
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " 0 obj\n").ConfigureAwait(false);
    }
    private async ValueTask WriteLinearizationReferenceAsync(BlankAsyncWriter writer, int number)
    {
        number = optimizationPlan?.Canonical(number) ?? number;
        if (!saveLinearizationDryRun) saveLinearizationCapture?.Number(number, writer.BytesWritten);
        int length = AppendNumber(writer.Characters!, 0, number, saveLinearization is null ? null : "D10");
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
    }
    private void EmitLinearizationCursorReference(int number, TextFragment emit, Action<long> charge)
        => EmitLinearizationReference(number, () => saveLinearizationCapture?.Spool.Position ?? 0,
            emit, charge);

    private void EmitLinearizationResource(string prefix, int identity, string? key, int target,
        TextFragment emit, Action<long> charge)
    {
        Span<char> name = stackalloc char[96]; charge(96);
        int length = Append(name, 0, " /");
        if (key is not null) length = Append(name, length, key);
        else { length = Append(name, length, prefix); length = AppendNumber(name, length, identity); }
        name[length++] = ' '; emit(name[..length]);
        EmitLinearizationCursorReference(target, emit, charge); emit(" 0 R");
    }
    private async ValueTask WriteLinearizationResourceAsync(BlankAsyncWriter writer,
        string prefix, int identity, string? key, int target)
    {
        int length = Append(writer.Characters!, 0, " /");
        if (key is not null) length = Append(writer.Characters!, length, key);
        else { length = Append(writer.Characters!, length, prefix); length = AppendNumber(writer.Characters!, length, identity); }
        writer.Characters![length++] = ' ';
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        await WriteLinearizationReferenceAsync(writer, target).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " 0 R").ConfigureAwait(false);
    }
}
