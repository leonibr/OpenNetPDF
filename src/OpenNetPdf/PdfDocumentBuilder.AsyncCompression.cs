using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static void CheckAsyncFlateHost(CancellationToken token, long started, TimeSpan deadline)
    {
        CheckBoundary(token, started, deadline, "SaveAsync");
    }

    private async ValueTask<EncodedContent> EncodeAsyncVectorContent(BlankAsyncWriter writer, PageContent content)
    {
        const long reservation = 397312;
        writer.Check();
        if (reservation > options.MaxAccountedStorageBytes - liveStorage)
            throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
        liveStorage += reservation;
        AsyncCompressionSink? sink = null;
        PortableZlibEncoderStream? codec = null;
        CommandChunk? chunk = null;
        Exception? primary = null;
        try
        {
            sink = new AsyncCompressionSink(writer);
            codec = new PortableZlibEncoderStream(sink, leaveOpen: true, checkpoint: writer.Check);
            long rawBytes = 0;
            for (chunk = content.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var expected = CommandLength(chunk.Commands[i], ref writer.Work, "SaveAsync");
                ChargeContentWork(expected, ref writer.Work, "SaveAsync");
                var count = FormatCommand(chunk.Commands[i], writer.Characters!);
                if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                if (count > options.MaxContentBytesPerStream - rawBytes) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
                if (count > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "SaveAsync");
                writer.Check(); ChargeContentWork(count, ref writer.Work, "SaveAsync");
                var encoded = Encoding.ASCII.GetBytes(writer.Characters.AsSpan(0, count), writer.Bytes!);
                if (encoded != count) throw new InvalidOperationException("Invalid writer fragment.");
                rawBytes = checked(rawBytes + count); lifetimeContentBytes = checked(lifetimeContentBytes + count);
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                await codec.WriteAsync(writer.Bytes!.AsMemory(0, count), writer.Token).ConfigureAwait(false);
                writer.Check();
            }
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var completing = codec; codec = null;
            await completing.DisposeAsync().ConfigureAwait(false);
            writer.Check();
            return new EncodedContent(sink.Bytes, sink.Trailer);
        }
        catch (Exception failure) { primary = failure; codec?.Abort(); sink?.Invalidate(); throw; }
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
                sink?.Invalidate(); sink = null; codec = null; chunk = null; content = null!; writer = null!;
                liveStorage -= reservation;
            }
        }
    }

    private sealed class AsyncCompressionSink(BlankAsyncWriter owner, AsyncEncryptedStreamScope? output = null) : Stream
    {
        private BlankAsyncWriter? writer = owner;
        private AsyncEncryptedStreamScope? encrypted = output;
        private bool invalidated;
        private int active;
        internal long Bytes { get; private set; }
        internal uint Trailer { get; private set; }
        internal void Invalidate() { invalidated = true; writer = null; encrypted = null; }
        public override void Write(byte[] buffer, int offset, int count) => RefuseSyncWrite();
        public override void Write(ReadOnlySpan<byte> buffer) => RefuseSyncWrite();
        private void RefuseSyncWrite()
        {
            ObjectDisposedException.ThrowIf(invalidated, this);
            throw new PdfException("UnsupportedFeature", "SaveAsync", featureId: "PDF-002");
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(invalidated, this);
            if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
                throw new InvalidOperationException("Overlapping compressed output writes are not supported.");
            try { return WriteChunksAsync(buffer, writer!); }
            catch { Interlocked.Exchange(ref active, 0); throw; }
        }
        private async ValueTask WriteChunksAsync(ReadOnlyMemory<byte> buffer, BlankAsyncWriter context)
        {
            try
            {
                context.Check();
                for (var offset = 0; offset < buffer.Length;)
                {
                    ObjectDisposedException.ThrowIf(invalidated, this);
                    var count = Math.Min(1024, buffer.Length - offset);
                    context.Check();
                    if (encrypted is null) RequireCapacity(context.OutputLimit - context.BytesWritten, count, "MaxOutputBytes", "SaveAsync");
                    context.Owner.ChargeContentWork(count, ref context.Work, "SaveAsync");
                    Trailer = ScanTrailer(Trailer, buffer.Span.Slice(offset, count));
                    context.Check(); context.Owner.ChargeContentWork(count, ref context.Work, "SaveAsync");
                    if (encrypted is null)
                    {
                        await context.Destination!.WriteAsync(buffer.Slice(offset, count), context.Token).ConfigureAwait(false);
                        context.BytesWritten = checked(context.BytesWritten + count);
                    }
                    else await encrypted.WriteAsync(buffer.Slice(offset, count)).ConfigureAwait(false);
                    Bytes = checked(Bytes + count);
                    offset += count; context.Check();
                }
            }
            finally { buffer = default; context = null!; Interlocked.Exchange(ref active, 0); }
        }
        private static uint ScanTrailer(uint trailer, ReadOnlySpan<byte> bytes)
        {
            for (var i = 0; i < bytes.Length; i++) trailer = (trailer << 8) | bytes[i];
            return trailer;
        }
        public override void Flush()
        {
            ObjectDisposedException.ThrowIf(invalidated, this); writer!.Check();
        }
        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(invalidated, this); writer!.Check(); return Task.CompletedTask;
        }
        public override bool CanWrite => !invalidated;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override long Length => Bytes;
        public override long Position { get => Bytes; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private async ValueTask WriteAsyncFlateVectorDocument(BlankAsyncWriter writer, PageContent content,
        long[] offsets, int width, int height, EncodedContent counted)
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
            var length = FormatAsyncVectorPage(writer.Characters!, pages[0], writer.ChargeGeometry);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            offsets[4] = writer.BytesWritten;
            length = Append(writer.Characters!, 0, "4 0 obj\n<< /Length ");
            length = AppendNumber(writer.Characters!, length, counted.Bytes);
            length = Append(writer.Characters!, length, " /Filter /FlateDecode >>\nstream\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            var emitted = await EncodeAsyncVectorContent(writer, content).ConfigureAwait(false);
            if (emitted.Bytes != counted.Bytes || emitted.Trailer != counted.Trailer)
                throw new PdfException("MalformedInput", "SaveAsync", featureId: "PDF-002");
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            var xrefOffset = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "xref\n0 5\n").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "0000000000 65535 f \n", 1).ConfigureAwait(false);
            for (var i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                length = FormatAsyncOffset(writer.Characters!, offsets[i]);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            length = FormatAsyncMultiTrailer(writer.Characters!, 5, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
        }
        finally { content = null!; offsets = null!; writer = null!; }
    }
}
