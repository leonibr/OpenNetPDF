using System.Runtime.InteropServices;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class CompressionContext(PdfDocumentBuilder owner, long work, CancellationToken token, long started, TimeSpan deadline, string operation = "Save",Action<long>? borrowedCharge=null)
    {
        internal long Work = work;
        internal string Operation => operation;
        internal void Check() => CheckBoundary(token, started, deadline, operation);
        internal void Charge(long count) { Check();if(borrowedCharge is { } charge)charge(count);else owner.ChargeContentWork(count, ref Work, operation); }
    }

    private readonly record struct EncodedContent(long Bytes, uint Trailer);

    private EncodedContent EncodeContent(PageContent content, Stream? destination, long outputRemaining,
        ref long work, CancellationToken token, long started, TimeSpan deadline, string operation = "Save")
    {
        CheckBoundary(token, started, deadline, operation);
        const long reservation = 393_216;
        if (reservation > options.MaxAccountedStorageBytes - liveStorage) throw ContentLimit("MaxAccountedStorageBytes", operation);
        liveStorage += reservation;
        CompressionContext? context = null;
        var previousEncryptionContext = saveEncryptionCompressionContext;
        CompressionSink? sink = null;
        PortableZlibEncoderStream? codec = null;
        Exception? primary = null;
        bool clearScratch=saveEncryption is not null;
        bool retirementPaid=false;
        Span<char> text = stackalloc char[256];
        Span<byte> bytes = stackalloc byte[256];
        try
        {
            context = new CompressionContext(this, work, token, started, deadline, operation);
            if(clearScratch){context.Charge(768);retirementPaid=true;} // Prepaid byte/character scratch retirement.
            saveEncryptionCompressionContext = context;
            sink = new CompressionSink(context, destination, outputRemaining);
            codec = new PortableZlibEncoderStream(sink, leaveOpen: true, checkpoint: context.Check);
            long rawBytes = 0;
            void ConsumeText(ReadOnlySpan<char> fragment)
            {
                context.Check();
                if (fragment.Length > options.MaxContentBytesPerStream - rawBytes) throw ContentLimit("MaxContentBytesPerStream", operation);
                if (fragment.Length > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", operation);
                context.Charge(fragment.Length);
                if(clearScratch)context.Charge(256);
                Span<byte> encoded = stackalloc byte[256];
                try
                {
                    var count = Encoding.ASCII.GetBytes(fragment, encoded);
                    rawBytes += count; lifetimeContentBytes += count;
                    context.Charge(1);
                    codec.Write(encoded[..count]);
                    context.Check();
                }
                finally{if(clearScratch)System.Security.Cryptography.CryptographicOperations.ZeroMemory(encoded);}
            }
            for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                context.Charge(1);
                if (chunk.Commands[i].Operator is VectorOperator.Text or VectorOperator.Paragraph)
                {
                    EmitTextCommand(chunk.Commands[i], ConsumeText, ref context.Work, operation);
                    continue;
                }
                if (chunk.Commands[i].Operator == VectorOperator.Image)
                {
                    EmitImageCommand(chunk.Commands[i], ConsumeText, ref context.Work, operation);
                    continue;
                }
                var expected = CommandLength(chunk.Commands[i], ref context.Work, operation);
                context.Charge(expected);
                var count = FormatCommand(chunk.Commands[i], text);
                if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                if (count > options.MaxContentBytesPerStream - rawBytes) throw ContentLimit("MaxContentBytesPerStream", operation);
                if (count > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", operation);
                context.Charge(count); // ASCII conversion before input examination.
                Encoding.ASCII.GetBytes(text[..count], bytes);
                rawBytes += count; lifetimeContentBytes += count;
                context.Charge(1); // Opaque public codec call; bounded input span, not native instructions.
                codec.Write(bytes[..count]);
                context.Check();
            }
            context.Charge(1);
            var completing = codec; codec = null; // Finalization is attempted once, including when it throws.
            completing.Dispose();
            context.Check();
            return new EncodedContent(sink.Bytes, sink.Trailer);
        }
        catch (Exception error) { primary = error; codec?.Abort(); sink?.Invalidate(); throw; }
        finally
        {
            try
            {
                if (codec is not null)
                {
                    try { codec.Dispose(); }
                    catch (Exception) when (primary is not null)
                    {
                        try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
                    }
                }
            }
            finally
            {
                if(retirementPaid)
                {
                    System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                    System.Security.Cryptography.CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(text));
                }
                sink?.Invalidate();
                saveEncryptionCompressionContext = previousEncryptionContext;
                if (context is not null) work = context.Work;
                liveStorage -= reservation;
            }
        }
    }

    private sealed class CompressionSink(CompressionContext context, Stream? destination, long limit) : Stream
    {
        internal long Bytes { get; private set; }
        internal uint Trailer { get; private set; }
        private bool invalidated;
        internal void Invalidate() => invalidated = true;
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(invalidated, this);
            for (var offset = 0; offset < buffer.Length;)
            {
                var count = Math.Min(1024, buffer.Length - offset);
                context.Check();
                if (count > limit - Bytes) throw Limit("MaxOutputBytes", context.Operation);
                context.Charge(count); // Admit each trailer-byte inspection before its loop.
                var chunk = buffer.Slice(offset, count);
                for (var i = 0; i < count; i++) Trailer = (Trailer << 8) | chunk[i];
                if (destination is not null)
                {
                    context.Charge(count); // Admit the output copy before the caller boundary.
                    destination.Write(chunk);
                    context.Check();
                }
                Bytes += count; offset += count;
            }
        }
        public override bool CanWrite => !invalidated;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override long Length => Bytes;
        public override long Position { get => Bytes; set => throw new NotSupportedException(); }
        public override void Flush() => context.Check();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
