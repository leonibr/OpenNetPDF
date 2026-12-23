using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private int portfolioObject;
    private long portfolioObjectBytes;
    private bool portfolioObjectPrepared;
    private PdfPortfolio? savedPortfolioSnapshot;
    private CopiedPdfValue? savedPortfolioNative;

    private struct PortfolioOutputCursor
    {
        internal int Stage, Index, Substage, TextOffset;
        internal PdfPortfolioItem? Item;
        internal SaveStringValue String;
    }

    private int NumberPortfolioInventory(int nextObject, Action<long> charge, string operation)
    {
        ReleasePortfolioPlan();
        if (portfolio is null) return nextObject;
        charge(1);
        savedPortfolioNative = portfolio.Native;
        if (savedPortfolioNative?.Kind == CopiedPdfKind.Reference)
        {
            portfolioObject = CopiedOutputNumber(savedPortfolioNative.Target!, 0);
            portfolioObjectPrepared = true; return nextObject;
        }
        long next = checked((long)nextObject + 1);
        RequireCapacity(options.MaxIndirectObjects, next - 1, "MaxIndirectObjects", operation);
        if (next > int.MaxValue) throw ContentLimit("MaxIndirectObjects", operation);
        savedPortfolioSnapshot = portfolio.Snapshot;
        portfolioObject = nextObject;
        return (int)next;
    }

    private void PreflightPortfolioObject(Action<long> charge, string operation)
    {
        if (portfolioObject == 0 || portfolioObjectPrepared) return;
        ReservePatternWriter(operation);
        bool previousDryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try
        {
            Span<char> buffer = stackalloc char[256];
            if (savedPortfolioNative is not null)
            {
                long count = Append(buffer, AppendLinearizationObjectNumber(buffer, 0, portfolioObject), " 0 obj\n");
                EmitNativeAttachmentValue(savedPortfolioNative, Count, charge);
                portfolioObjectBytes = checked(count + "\nendobj\n".Length); portfolioObjectPrepared = true; return;
                void Count(ReadOnlySpan<char> fragment) { charge(fragment.Length); count = checked(count + fragment.Length); }
            }
            var cursor = new PortfolioOutputCursor { TextOffset = -1 };
            long bytes = 0;
            for (int length = FormatPortfolioFragment(ref cursor, buffer); length != 0;
                length = FormatPortfolioFragment(ref cursor, buffer))
            { if (length < 0) bytes = checked(bytes + CountSaveString(TakeSaveString(ref cursor.String), charge));
              else { charge(length); bytes = checked(bytes + length); } }
            portfolioObjectBytes = bytes;
            portfolioObjectPrepared = true;
        }
        finally { saveLinearizationDryRun = previousDryRun; liveStorage -= PatternWriterScratch; }
    }

    private void EmitPortfolioObject(long[] offsets, Func<long> position, TextFragment emit, Action<long> charge)
    {
        if (portfolioObject == 0 || savedPortfolioNative?.Kind == CopiedPdfKind.Reference) return;
        if (!portfolioObjectPrepared) throw new InvalidOperationException("Portfolio save plan was not prepared.");
        ReservePatternWriter("Save");
        try
        {
            Span<char> buffer = stackalloc char[256];
            offsets[portfolioObject] = position();
            if (savedPortfolioNative is not null)
            {
                int header = Append(buffer, AppendLinearizationObjectNumber(buffer, 0, portfolioObject), " 0 obj\n"); charge(header); emit(buffer[..header]);
                EmitNativeAttachmentValue(savedPortfolioNative, emit, charge); emit("\nendobj\n");
                if (position() - offsets[portfolioObject] != portfolioObjectBytes) throw new InvalidOperationException("Portfolio object inventory mismatch.");
                return;
            }
            var cursor = new PortfolioOutputCursor { TextOffset = -1 };
            for (int length = FormatPortfolioFragment(ref cursor, buffer); length != 0;
                length = FormatPortfolioFragment(ref cursor, buffer))
            { EmitSaveFragment(length, buffer, TakeSaveString(ref cursor.String), emit, charge); }
            if (position() - offsets[portfolioObject] != portfolioObjectBytes)
                throw new InvalidOperationException("Portfolio object inventory mismatch.");
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private async ValueTask WritePortfolioObjectAsync(BlankAsyncWriter writer, long[] offsets)
    {
        bool reserved = false;
        var cursor = new PortfolioOutputCursor { TextOffset = -1 };
        try
        {
            if (portfolioObject == 0 || savedPortfolioNative?.Kind == CopiedPdfKind.Reference) return;
            if (!portfolioObjectPrepared) throw new InvalidOperationException("Portfolio save plan was not prepared.");
            ReservePatternWriter("SaveAsync"); reserved = true;
            offsets[portfolioObject] = writer.BytesWritten;
            if (savedPortfolioNative is not null)
            {
                int header = Append(writer.Characters!, AppendLinearizationObjectNumber(writer.Characters!, 0, portfolioObject), " 0 obj\n");
                writer.ChargeGeometry(header);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, header))).ConfigureAwait(false);
                await WriteNativeAttachmentValueAsync(savedPortfolioNative, writer).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, "\nendobj\n").ConfigureAwait(false);
                if (writer.BytesWritten - offsets[portfolioObject] != portfolioObjectBytes) throw new InvalidOperationException("Portfolio object inventory mismatch.");
                return;
            }
            for (int length = FormatPortfolioFragment(ref cursor, writer.Characters!); length != 0;
                length = FormatPortfolioFragment(ref cursor, writer.Characters!))
            {
                await WriteSaveFragmentAsync(length, TakeSaveString(ref cursor.String), writer).ConfigureAwait(false);
            }
            if (writer.BytesWritten - offsets[portfolioObject] != portfolioObjectBytes)
                throw new InvalidOperationException("Portfolio object inventory mismatch.");
        }
        finally
        {
            cursor = default; writer = null!; offsets = null!;
            if (reserved) liveStorage -= PatternWriterScratch;
        }
    }

    // Catalog callers already own their writer scratch.
    private void EmitPortfolioCatalog(TextFragment emit, Action<long> charge)
    {
        if (portfolioObject == 0) return;
        Span<char> buffer = stackalloc char[64];
        int length = AppendLinearizationObjectReference(buffer, Append(buffer, 0, " /Collection "), portfolioObject);
        charge(length); emit(buffer[..length]);
    }

    private async ValueTask WritePortfolioCatalogAsync(BlankAsyncWriter writer)
    {
        try
        {
            if (portfolioObject == 0) return;
            int length = AppendLinearizationObjectReference(writer.Characters!,
                Append(writer.Characters!, 0, " /Collection "), portfolioObject);
            writer.ChargeGeometry(length);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer,
                writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        finally { writer = null!; }
    }

    private int FormatPortfolioFragment(ref PortfolioOutputCursor cursor, Span<char> buffer)
    {
        var value = savedPortfolioSnapshot ?? throw new InvalidOperationException("Portfolio snapshot was not planned.");
        while (true)
        {
            switch (cursor.Stage)
            {
                case 0:
                    cursor.Stage = 1;
                    return Append(buffer, AppendLinearizationObjectNumber(buffer, 0, portfolioObject),
                        " 0 obj\n<< /Type /Collection /View ");
                case 1:
                    cursor.Stage = 2;
                    return Append(buffer, 0, value.View switch
                    {
                        PdfPortfolioView.Details => "/D", PdfPortfolioView.Tiles => "/T",
                        PdfPortfolioView.Hidden => "/H",
                        _ => throw new InvalidOperationException("Portfolio view was not admitted.")
                    });
                case 2:
                    cursor.Stage = value.InitialAttachmentName is null ? 4 : 3;
                    if (value.InitialAttachmentName is not null) return Append(buffer, 0, " /D ");
                    break;
                case 3: return FormatPortfolioText(value.InitialAttachmentName!, ref cursor, 4, buffer);
                case 4:
                    cursor.Stage = 5;
                    return Append(buffer, 0, " /Schema << /Type /CollectionSchema");
                case 5:
                    if (cursor.Index < value.Fields.Count)
                        return FormatPortfolioField(value.Fields[cursor.Index], ref cursor, buffer);
                    cursor.Index = 0; cursor.Stage = 6;
                    return Append(buffer, 0, " >> /Sort << /Type /CollectionSort /S [");
                case 6:
                    if (cursor.Index < value.Sort.Count)
                    {
                        if (cursor.Substage == 0) { cursor.Substage = 1; return Append(buffer, 0, " /"); }
                        int length = FormatPortfolioName(value.Sort[cursor.Index].FieldKey, ref cursor, buffer, out bool done);
                        if (done) { cursor.Index++; cursor.Substage = 0; }
                        return length;
                    }
                    cursor.Index = 0; cursor.Stage = 7;
                    return Append(buffer, 0, " ] /A [");
                case 7:
                    if (cursor.Index < value.Sort.Count)
                        return Append(buffer, 0, value.Sort[cursor.Index++].Ascending ? " true" : " false");
                    cursor.Stage = 8;
                    return Append(buffer, 0, " ] >> >>\nendobj\n");
                default: return 0;
            }
        }
    }

    private static int FormatPortfolioField(PdfPortfolioField field, ref PortfolioOutputCursor cursor, Span<char> buffer)
    {
        switch (cursor.Substage)
        {
            case 0: cursor.Substage = 1; return Append(buffer, 0, " /");
            case 1:
                int name = FormatPortfolioName(field.Key, ref cursor, buffer, out bool done);
                if (done) cursor.Substage = 2;
                return name;
            case 2:
                cursor.Substage = 3;
                int length = Append(buffer, 0, " << /Type /CollectionField /Subtype ");
                length = Append(buffer, length, field.Kind switch
                {
                    PdfPortfolioFieldKind.Text => "/S", PdfPortfolioFieldKind.Date => "/D",
                    PdfPortfolioFieldKind.Number => "/N", PdfPortfolioFieldKind.FileName => "/F",
                    PdfPortfolioFieldKind.Description => "/Desc", PdfPortfolioFieldKind.ModificationDate => "/ModDate",
                    PdfPortfolioFieldKind.CreationDate => "/CreationDate", PdfPortfolioFieldKind.Size => "/Size",
                    _ => throw new InvalidOperationException("Portfolio field kind was not admitted.")
                });
                return Append(buffer, length, " /N ");
            case 3:
                int text = FormatPortfolioTextCore(field.Title, ref cursor, buffer, out bool complete);
                if (complete) cursor.Substage = 4;
                return text;
            default:
                cursor.Substage = 0; cursor.Index++;
                int tail = AppendNumber(buffer, Append(buffer, 0, " /O "), field.Order);
                tail = Append(buffer, tail, field.Visible ? " /V true" : " /V false");
                tail = Append(buffer, tail, field.Editable ? " /E true" : " /E false");
                return Append(buffer, tail, " >>");
        }
    }

    // The caller passes its existing work callback. Identity lookup is charged
    // once, then the cursor borrows the admitted item for all later fragments.
    private int FormatPortfolioItemFragment(AttachmentDefinition attachment,
        ref PortfolioOutputCursor cursor, Span<char> buffer, Action<long> charge)
    {
        if (cursor.Stage == 0)
        {
            cursor.Item = PortfolioItemFor(attachment, charge);
            cursor.TextOffset = -1;
            cursor.Stage = cursor.Item is null ? 99 : 1;
            if (cursor.Item is not null) return Append(buffer, 0, " /CI << /Type /CollectionItem");
        }
        while (cursor.Stage != 99)
        {
            var item = cursor.Item!;
            if (cursor.Stage == 1)
            {
                if (cursor.Index == item.Values.Count)
                { cursor.Stage = 99; cursor.Item = null; return Append(buffer, 0, " >>"); }
                cursor.Stage = 2; return Append(buffer, 0, " /");
            }
            var value = item.Values[cursor.Index];
            switch (cursor.Stage)
            {
                case 2:
                    int name = FormatPortfolioName(value.FieldKey, ref cursor, buffer, out bool done);
                    if (done) cursor.Stage = 3;
                    return name;
                case 3:
                    if (value.Value is null || value.Prefix is not null)
                    { cursor.Stage = 4; return Append(buffer, 0, " << /Type /CollectionSubitem"); }
                    cursor.Stage = 5; return Append(buffer, 0, " ");
                case 4:
                    cursor.Stage = value.Value is null ? 6 : 5;
                    if (value.Value is not null) return Append(buffer, 0, " /D ");
                    break;
                case 5: return FormatPortfolioValue(value.Value!, ref cursor, buffer);
                case 6:
                    cursor.Stage = value.Prefix is null ? 8 : 7;
                    if (value.Prefix is not null) return Append(buffer, 0, " /P ");
                    break;
                case 7: return FormatPortfolioText(value.Prefix!, ref cursor, 8, buffer);
                case 8:
                    cursor.Index++; cursor.Stage = 1;
                    if (value.Value is null || value.Prefix is not null) return Append(buffer, 0, " >>");
                    break;
                default: throw new InvalidOperationException("Portfolio output cursor is invalid.");
            }
        }
        return 0;
    }

    private static int FormatPortfolioValue(PdfPortfolioValue value, ref PortfolioOutputCursor cursor, Span<char> buffer)
    {
        if (value is PdfPortfolioTextValue text) return FormatPortfolioText(text.Value, ref cursor, 6, buffer);
        if (value is PdfPortfolioDateValue date) return FormatPortfolioText(date.Value, ref cursor, 6, buffer);
        if (value is not PdfPortfolioNumberValue number)
            throw new InvalidOperationException("Portfolio value kind was not admitted.");
        // Decimal's scale is <=28; this emits every significant fractional digit
        // without exponent notation, culture dependence or geometry rounding.
        if (!number.Value.TryFormat(buffer, out int length, "0.############################", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Portfolio number exceeds formatter scratch.");
        cursor.Stage = 6;
        return length;
    }

    private static int FormatPortfolioText(string text, ref PortfolioOutputCursor cursor, int nextStage, Span<char> buffer)
    {
        int length = FormatPortfolioTextCore(text, ref cursor, buffer, out bool done);
        if (done) cursor.Stage = nextStage;
        return length;
    }

    private static int FormatPortfolioTextCore(string text, ref PortfolioOutputCursor cursor, Span<char> buffer, out bool done)
    {
        cursor.String = new(Text: text);
        cursor.TextOffset = -1; done = true;
        return -1;
    }

    private static int FormatPortfolioName(string name, ref PortfolioOutputCursor cursor, Span<char> buffer, out bool done)
    {
        if (cursor.TextOffset < 0) cursor.TextOffset = 0;
        int count = Math.Min(64, name.Length - cursor.TextOffset);
        for (int at = 0; at < count; at++)
        {
            char value = name[cursor.TextOffset + at];
            if (!(value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.' or '-'))
                throw new InvalidOperationException("Portfolio field key was not admitted.");
            buffer[at] = value;
        }
        cursor.TextOffset += count;
        done = cursor.TextOffset == name.Length;
        if (done) cursor.TextOffset = -1;
        return count;
    }

    private void ReleasePortfolioPlan()
    {
        savedPortfolioSnapshot = null;
        savedPortfolioNative = null;
        portfolioObject = 0; portfolioObjectBytes = 0; portfolioObjectPrepared = false;
    }
}
