namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Callers reserve their existing writer scratch and pass the page object's
    // actual planned number. Semantic PageIndex is never an indirect object ID.
    private void EmitNavigationDestination(NavigationDestination value, int pageObject,
        TextFragment emit, Action<long> charge)
    {
        Span<char> buffer = stackalloc char[350];
        charge(buffer.Length);
        var header = FormatNavigationDestinationHeader(value.Value.Kind, pageObject, buffer, saveLinearizationCapture?.Spool.Position);
        emit(buffer[..header]);
        var count = NavigationCoordinateCount(value.Value.Kind);
        for (var i = 0; i < count; i++)
        {
            charge(5); emit(" ");
            if (NavigationCoordinate(value.Value, i) is { } number)
            {
                var length = NavigationNumberData.Format(number, buffer, charge);
                emit(buffer[..length]);
            }
            else emit("null");
        }
        charge(2); emit(" ]");
    }

    private async ValueTask WriteNavigationDestinationAsync(NavigationDestination value,
        int pageObject, BlankAsyncWriter writer)
    {
        try
        {
            writer.ChargeGeometry(350);
            var length = FormatNavigationDestinationHeader(value.Value.Kind, pageObject, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            var count = NavigationCoordinateCount(value.Value.Kind);
            for (var i = 0; i < count; i++)
            {
                writer.ChargeGeometry(5);
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                if (NavigationCoordinate(value.Value, i) is { } number)
                {
                    length = NavigationNumberData.Format(number, writer.Characters!, writer.ChargeGeometry);
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                }
                else await WriteAsyncLiteral(writer, "null").ConfigureAwait(false);
            }
            writer.ChargeGeometry(2);
            await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
        }
        finally { value = null!; writer = null!; }
    }

    private int FormatNavigationDestinationHeader(PdfDestinationKind kind, int pageObject, Span<char> buffer, long? origin)
    {
        if (pageObject <= 0) throw new InvalidOperationException("Navigation page object is not planned.");
        var length = Append(buffer, 0, "[ ");
        length = FormatColorPatternReference(buffer, length, pageObject, origin);
        length = Append(buffer, length, " 0 R ");
        return Append(buffer, length, kind switch
        {
            PdfDestinationKind.Xyz => "/XYZ", PdfDestinationKind.Fit => "/Fit",
            PdfDestinationKind.FitH => "/FitH", PdfDestinationKind.FitV => "/FitV",
            PdfDestinationKind.FitR => "/FitR", PdfDestinationKind.FitB => "/FitB",
            PdfDestinationKind.FitBH => "/FitBH", PdfDestinationKind.FitBV => "/FitBV",
            _ => throw new InvalidOperationException("Navigation destination kind was not admitted.")
        });
    }

    private static int NavigationCoordinateCount(PdfDestinationKind kind) => kind switch
    {
        PdfDestinationKind.Xyz => 3, PdfDestinationKind.FitR => 4,
        PdfDestinationKind.FitH or PdfDestinationKind.FitV or PdfDestinationKind.FitBH or PdfDestinationKind.FitBV => 1,
        PdfDestinationKind.Fit or PdfDestinationKind.FitB => 0,
        _ => throw new InvalidOperationException("Navigation destination kind was not admitted.")
    };

    private static double? NavigationCoordinate(PdfDestination value, int index) => value.Kind switch
    {
        PdfDestinationKind.Xyz => index == 0 ? value.Left : index == 1 ? value.Top : value.Zoom,
        PdfDestinationKind.FitH or PdfDestinationKind.FitBH => value.Top,
        PdfDestinationKind.FitV or PdfDestinationKind.FitBV => value.Left,
        PdfDestinationKind.FitR => index == 0 ? value.Left : index == 1 ? value.Bottom : index == 2 ? value.Right : value.Top,
        _ => throw new InvalidOperationException("Navigation destination has no coordinates.")
    };

    private void EmitNavigationText(string text, bool ascii, TextFragment emit, Action<long> charge)
    {
        if(TryEmitEncryptedText(text,ascii,emit,charge))return;
        Span<char> buffer = stackalloc char[256];
        charge(buffer.Length); emit(ascii ? "<" : "<FEFF");
        for (var at = 0; at < text.Length;)
        {
            var count = Math.Min(64, text.Length - at); charge(5L * count);
            var length = FormatNavigationTextChunk(text.AsSpan(at, count), ascii, buffer);
            emit(buffer[..length]); at += count;
        }
        charge(1); emit(">");
    }

    private async ValueTask WriteNavigationTextAsync(string text, bool ascii, BlankAsyncWriter writer)
    {
        try
        {
            if(await TryWriteEncryptedTextAsync(text,ascii,writer).ConfigureAwait(false))return;
            writer.ChargeGeometry(256);
            await WriteAsyncLiteral(writer, ascii ? "<" : "<FEFF").ConfigureAwait(false);
            for (var at = 0; at < text.Length;)
            {
                var count = Math.Min(64, text.Length - at); writer.ChargeGeometry(5L * count);
                var length = FormatNavigationTextChunk(text.AsSpan(at, count), ascii, writer.Characters!);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                at += count;
            }
            writer.ChargeGeometry(1);
            await WriteAsyncLiteral(writer, ">").ConfigureAwait(false);
        }
        finally { text = null!; writer = null!; }
    }

    private static int FormatNavigationTextChunk(ReadOnlySpan<char> text, bool ascii, Span<char> buffer)
    {
        const string hex = "0123456789ABCDEF";
        var length = 0;
        foreach (var value in text)
        {
            if (ascii)
            {
                if (value > 127) throw new InvalidOperationException("Navigation URI was not admitted as ASCII.");
            }
            else
            {
                buffer[length++] = hex[value >> 12];
                buffer[length++] = hex[value >> 8 & 15];
            }
            buffer[length++] = hex[value >> 4 & 15];
            buffer[length++] = hex[value & 15];
        }
        return length;
    }
}
