using System.Globalization;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AsyncTextCodecInput(BlankAsyncWriter writer, PortableZlibEncoderStream codec)
    {
        internal BlankAsyncWriter? Writer = writer;
        internal PortableZlibEncoderStream? Codec = codec;
        internal long RawBytes;
        internal void Clear() { Writer = null; Codec = null; }
    }

    private async ValueTask ConsumeAsyncTextCodec(AsyncTextCodecInput input, int length)
    {
        BlankAsyncWriter? writer = input.Writer!;
        try
        {
            writer.Check();
            if (length < 0 || length > 256) throw new InvalidOperationException("Codec input formatting capacity exceeded.");
            if (length > options.MaxContentBytesPerStream - input.RawBytes) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
            if (length > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "SaveAsync");
            ChargeContentWork(length, ref writer.Work, "SaveAsync");
            var count = Encoding.ASCII.GetBytes(writer.Characters.AsSpan(0, length), writer.Bytes!);
            if (count != length) throw new InvalidOperationException("Invalid codec input fragment.");
            input.RawBytes = checked(input.RawBytes + count); lifetimeContentBytes = checked(lifetimeContentBytes + count);
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            await input.Codec!.WriteAsync(writer.Bytes!.AsMemory(0, count), writer.Token).ConfigureAwait(false);
            writer.Check();
        }
        finally { writer = null; input = null!; }
    }

    private async ValueTask FeedAsyncTextCodecCommand(AsyncTextCodecInput input, VectorCommand command)
    {
        if (command.Text?.EditShow is not null)
        { await WriteEditedTextCommand(input.Writer!, command, input).ConfigureAwait(false); return; }
        if (command.Paragraph is { } paragraph)
        {
            var paragraphWriter = input.Writer!;
            void Charge(long amount) { paragraphWriter.Check(); ChargeContentWork(amount, ref paragraphWriter.Work, "SaveAsync"); }
            foreach (var fragment in ParagraphCommandFragments(paragraph, Charge))
            for (var at = 0; at < fragment.Length; at += 256)
            {
                var count = Math.Min(256, fragment.Length - at); Charge(count); fragment.AsSpan(at, count).CopyTo(paragraphWriter.Characters);
                await ConsumeAsyncTextCodec(input, count).ConfigureAwait(false);
            }
            return;
        }
        if (command.Text?.Shaped is not null)
        {
            var shapedWriter = input.Writer!;
            void Charge(long amount) { shapedWriter.Check(); ChargeContentWork(amount, ref shapedWriter.Work, "SaveAsync"); }
            foreach (var fragment in ShapedCommandFragments(command, Charge))
            for (var at = 0; at < fragment.Length; at += 256)
            {
                var count = Math.Min(256, fragment.Length - at); Charge(count);
                fragment.AsSpan(at, count).CopyTo(shapedWriter.Characters);
                await ConsumeAsyncTextCodec(input, count).ConfigureAwait(false);
            }
            return;
        }
        BlankAsyncWriter? writer = input.Writer!;
        TextRun? run = command.Text!;
        try
        {
            writer.Check(); ChargeContentWork(192, ref writer.Work, "SaveAsync");
            var length = Append(writer.Characters!, 0, "q\nBT\n/");
            if (run.ResourceKey is { } resourceKey) length = Append(writer.Characters!, length, resourceKey);
            else { length = Append(writer.Characters!, length, "F"); length = AppendNumber(writer.Characters!, length, run.Use.Id); }
            length = Append(writer.Characters!, length, " "); length += Scalar(run.Size, writer.Characters.AsSpan(length));
            length = Append(writer.Characters!, length, " Tf\n1 0 0 1 "); length += Scalar(command.X, writer.Characters.AsSpan(length));
            length = Append(writer.Characters!, length, " "); length += Scalar(command.Y, writer.Characters.AsSpan(length));
            length = Append(writer.Characters!, length, " Tm\n<");
            await ConsumeAsyncTextCodec(input, length).ConfigureAwait(false);
            length = 0;
            for (var i = 0; i < run.Codes.Length; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (length == 256)
                {
                    await ConsumeAsyncTextCodec(input, length).ConfigureAwait(false); length = 0;
                }
                if (!run.Codes[i].TryFormat(writer.Characters.AsSpan(length), out var count, run.Use.Font.Metrics!.IsCff ? "X2" : "X4", CultureInfo.InvariantCulture))
                    throw new InvalidOperationException("Text formatting capacity exceeded.");
                length += count;
            }
            if (length != 0) await ConsumeAsyncTextCodec(input, length).ConfigureAwait(false);
            length = Append(writer.Characters!, 0, "> Tj\nET\nQ\n");
            await ConsumeAsyncTextCodec(input, length).ConfigureAwait(false);
        }
        finally { run = null; command = default; writer = null; input = null!; }
    }

    private async ValueTask<EncodedContent> EncodeAsyncTextContent(BlankAsyncWriter writer, PageContent content, bool allowImages = false, AsyncEncryptedStreamScope? output = null)
    {
        const long reservation = 399360;
        writer.Check();
        if (reservation > options.MaxAccountedStorageBytes - liveStorage)
            throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
        liveStorage += reservation;
        AsyncCompressionSink? sink = null;
        PortableZlibEncoderStream? codec = null;
        AsyncTextCodecInput? input = null;
        CommandChunk? chunk = null;
        Exception? primary = null;
        try
        {
            sink = new AsyncCompressionSink(writer, output);
            codec = new PortableZlibEncoderStream(sink, leaveOpen: true, checkpoint: writer.Check);
            input = new AsyncTextCodecInput(writer, codec);
            for (chunk = content.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var command = chunk.Commands[i];
                if (command.Operator is VectorOperator.Text or VectorOperator.Paragraph)
                {
                    await FeedAsyncTextCodecCommand(input, command).ConfigureAwait(false);
                    continue;
                }
                if (allowImages && command.Operator == VectorOperator.Image)
                {
                    writer.Check(); ChargeContentWork(256, ref writer.Work, "SaveAsync");
                    var imageLength = FormatImageCommand(command, writer.Characters!);
                    await ConsumeAsyncTextCodec(input, imageLength).ConfigureAwait(false);
                    continue;
                }
                var expected = CommandLength(command, ref writer.Work, "SaveAsync");
                ChargeContentWork(expected, ref writer.Work, "SaveAsync");
                var count = FormatCommand(command, writer.Characters!);
                if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                await ConsumeAsyncTextCodec(input, count).ConfigureAwait(false);
            }
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            input.Codec = null;
            var completing = codec; codec = null;
            await completing.DisposeAsync().ConfigureAwait(false);
            writer.Check();
            return new EncodedContent(sink.Bytes, sink.Trailer);
        }
        catch (Exception failure) { primary = failure; codec?.Abort(); sink?.Invalidate(); input?.Clear(); throw; }
        finally
        {
            try
            {
                if (codec is not null)
                {
                    try { await codec.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                sink?.Invalidate(); input?.Clear(); sink = null; input = null; codec = null; chunk = null;
                content = null!; writer = null!; liveStorage -= reservation;
            }
        }
    }

    private async ValueTask WriteAsyncFlateTextDocument(BlankAsyncWriter writer, PageContent content, SavedFont saved,
        long[] offsets, byte[] rawBuffer, int width, int height, EncodedContent counted, long fontLength)
    {
        try
        {
            await WriteAsyncLiteral(writer, "%PDF-1.7\n").ConfigureAwait(false);
            offsets[1] = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1).ConfigureAwait(false);
            offsets[2] = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "3 0 R").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "] /Count 1 >>\nendobj\n").ConfigureAwait(false);
            offsets[3] = writer.BytesWritten;
            var length = Append(writer.Characters!, 0, "3 0 obj\n<< /Type /Page /Parent 2 0 R ");
            length = AppendPageGeometry(writer.Characters!, length, pages[0], writer.ChargeGeometry);
            length = Append(writer.Characters!, length, " /Resources <<");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Font <<").ConfigureAwait(false);
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            await WriteAsyncLiteral(writer, " /F1 5 0 R").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >> /Contents 4 0 R >>\nendobj\n", 1).ConfigureAwait(false);
            offsets[4] = writer.BytesWritten;
            length = Append(writer.Characters!, 0, "4 0 obj\n<< /Length ");
            length = AppendNumber(writer.Characters!, length, counted.Bytes);
            length = Append(writer.Characters!, length, " /Filter /FlateDecode >>\nstream\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            var emitted = await EncodeAsyncTextContent(writer, content).ConfigureAwait(false);
            if (emitted.Bytes != counted.Bytes || emitted.Trailer != counted.Trailer)
                throw new PdfException("MalformedInput", "SaveAsync", featureId: "PDF-002");
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var fontStart = writer.BytesWritten;
            await WriteAsyncFontObjects(writer, saved, offsets, rawBuffer).ConfigureAwait(false);
            if (writer.BytesWritten - fontStart != fontLength) throw new InvalidOperationException("Font formatting length mismatch.");
            var xrefOffset = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "xref\n0 11\n").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "0000000000 65535 f \n", 1).ConfigureAwait(false);
            for (var i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                length = FormatAsyncOffset(writer.Characters!, offsets[i]);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            length = FormatAsyncMultiTrailer(writer.Characters!, 11, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
        }
        finally { content = null!; saved = default; rawBuffer = null!; offsets = null!; writer = null!; }
    }
}
