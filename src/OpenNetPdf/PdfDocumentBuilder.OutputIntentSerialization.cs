namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private struct OutputIntentCursor
    {
        internal int Stage;
        internal SaveStringValue String;
    }

    private void EmitCatalogOutputIntents(TextFragment emit, Action<long> charge, CopiedEmitFrame[]? frames)
    {
        if (outputIntents is null) return;
        emit(" /OutputIntents [");
        Span<char> buffer = stackalloc char[256];
        for (var item = outputIntents; item is not null; item = item.Next)
        {
            charge(1);
            if (item.Native is { } native) EmitCopiedValue(native, 0, emit, charge, frames!);
            else
            {
                var cursor = new OutputIntentCursor();
                for (var length = FormatOutputIntentFragment(item, ref cursor, buffer); length != 0;
                    length = FormatOutputIntentFragment(item, ref cursor, buffer))
                { EmitSaveFragment(length, buffer, TakeSaveString(ref cursor.String), emit, charge); }
            }
            emit(" ");
        }
        emit("]");
    }

    private async ValueTask WriteCatalogOutputIntentsAsync(BlankAsyncWriter writer, CopiedEmitFrame[]? frames)
    {
        OutputIntentDefinition? item = outputIntents;
        try
        {
            if (item is null) return;
            await WriteAsyncLiteral(writer, " /OutputIntents [").ConfigureAwait(false);
            for (; item is not null; item = item.Next)
            {
                writer.ChargeGeometry(1);
                if (item.Native is { } native)
                    await WriteCopiedValueAsync(writer, native, 0, frames!, writer.ChargeGeometry).ConfigureAwait(false);
                else
                {
                    var cursor = new OutputIntentCursor();
                    for (var length = FormatOutputIntentFragment(item, ref cursor, writer.Characters!); length != 0;
                        length = FormatOutputIntentFragment(item, ref cursor, writer.Characters!))
                    {
                        await WriteSaveFragmentAsync(length, TakeSaveString(ref cursor.String), writer).ConfigureAwait(false);
                    }
                }
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            }
            await WriteAsyncLiteral(writer, "]").ConfigureAwait(false);
        }
        finally { item = null; writer = null!; frames = null; }
    }

    private int FormatOutputIntentFragment(OutputIntentDefinition item,
        ref OutputIntentCursor cursor, Span<char> buffer)
    {
        while (true)
        {
            switch (cursor.Stage)
            {
                case 0:
                    cursor.Stage = 1;
                    var length = Append(buffer, 0, "<< /Type /OutputIntent /S ");
                    length = Append(buffer, length, item.Subtype == PdfOutputIntentSubtype.PdfX ? "/GTS_PDFX"
                        : item.Subtype == PdfOutputIntentSubtype.PdfA1 ? "/GTS_PDFA1" : "/ISO_PDFE1");
                    return Append(buffer, length, " /OutputConditionIdentifier ");
                case 1: return FormatOutputIntentText(item.Identifier, ref cursor, buffer);
                case 2:
                    cursor.Stage = item.Condition is null ? 4 : 3;
                    if (item.Condition is not null) return Append(buffer, 0, " /OutputCondition ");
                    break;
                case 3: return FormatOutputIntentText(item.Condition!, ref cursor, buffer);
                case 4:
                    cursor.Stage = item.Registry is null ? 6 : 5;
                    if (item.Registry is not null) return Append(buffer, 0, " /RegistryName ");
                    break;
                case 5: return FormatOutputIntentText(item.Registry!, ref cursor, buffer);
                case 6:
                    cursor.Stage = 7; return Append(buffer, 0, " /Info ");
                case 7: return FormatOutputIntentText(item.Info!, ref cursor, buffer);
                case 8:
                    cursor.Stage = 9; return Append(buffer, 0, " /DestOutputProfile ");
                case 9:
                    cursor.Stage = 10; return AppendLinearizationObjectReference(buffer, 0, item.Profile!.Object);
                case 10:
                    cursor.Stage = 11; return Append(buffer, 0, " >>");
                default: return 0;
            }
        }
    }

    private static int FormatOutputIntentText(string text, ref OutputIntentCursor cursor, Span<char> buffer)
    {
        cursor.String = new(Text: text);
        cursor.Stage++;
        return -1;
    }
}
