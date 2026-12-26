namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static int FormatEditedTextStart(VectorCommand command, Span<char> buffer)
    {
        var run = command.Text!;
        var length = Append(buffer, 0, "q\nBT\n/");
        if (run.ResourceKey is { } key) length = Append(buffer, length, key);
        else { length = Append(buffer, length, "F"); length = AppendNumber(buffer, length, run.Use.Id); }
        length = Append(buffer, length, " "); length += Scalar(run.Size, buffer[length..]);
        length = Append(buffer, length, " Tf\n1 0 0 1 "); length += Scalar(command.X, buffer[length..]);
        length = Append(buffer, length, " "); length += Scalar(command.Y, buffer[length..]);
        return Append(buffer, length, " Tm\n");
    }

    private void EmitEditedTextCommand(VectorCommand command, TextFragment emit, ref long work, string operation)
    {
        Span<char> buffer = stackalloc char[256];
        ChargeContentWork(192, ref work, operation);
        var count = FormatEditedTextStart(command, buffer);
        emit(buffer[..count]);
        var show = command.Text!.EditShow!;
        for (var at = 0; at < show.Length; at += 256)
        {
            count = Math.Min(256, show.Length - at);
            ChargeContentWork(count, ref work, operation);
            emit(show.AsSpan(at, count));
        }
        emit("ET\nQ\n");
    }

    private async ValueTask WriteEditedTextCommand(BlankAsyncWriter writer, VectorCommand command,
        AsyncTextCodecInput? codec = null)
    {
        try
        {
            writer.Check(); ChargeContentWork(192, ref writer.Work, "SaveAsync");
            var count = FormatEditedTextStart(command, writer.Characters!);
            if (codec is null)
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
            else await ConsumeAsyncTextCodec(codec, count).ConfigureAwait(false);
            var show = command.Text!.EditShow!;
            for (var at = 0; at < show.Length; at += 256)
            {
                writer.Check(); count = Math.Min(256, show.Length - at);
                ChargeContentWork(count, ref writer.Work, "SaveAsync");
                show.AsSpan(at, count).CopyTo(writer.Characters);
                if (codec is null)
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
                else await ConsumeAsyncTextCodec(codec, count).ConfigureAwait(false);
            }
            count = Append(writer.Characters!, 0, "ET\nQ\n");
            if (codec is null)
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
            else await ConsumeAsyncTextCodec(codec, count).ConfigureAwait(false);
        }
        finally { command = default; codec = null; writer = null!; }
    }

    private static string EditedTextStart(VectorCommand command, Action<long> charge)
    {
        charge(1024);
        Span<char> buffer = stackalloc char[256];
        return new string(buffer[..FormatEditedTextStart(command, buffer)]);
    }
}
