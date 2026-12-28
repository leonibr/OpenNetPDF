using System.IO.Compression;
using System.Runtime.InteropServices;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct PatternScopeEncoding(long Bytes, uint Trailer, long RawBytes);

    // The producer reads only owned memory and charges the same context. In particular,
    // its work must not be hidden in a second copy of the operation's work counter.
    private PatternScopeEncoding EncodePatternScopeStream(CompressionContext context,
        Func<Memory<byte>, int> read, Stream? destination,
        PdfContentCompression compression, long outputRemaining,Action<long>? signedStorage=null,long? rawCeiling=null,Action<long>? rawProduced=null)
    {
        context.Check();
        if (compression is not PdfContentCompression.None and not PdfContentCompression.Flate)
            throw new ArgumentOutOfRangeException(nameof(compression));
        if (compression == PdfContentCompression.Flate)
        {
            var version = Environment.Version;
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64 ||
                version.Major != 10 || version.Minor != 0 || version.Build != 12 || version.Revision != -1)
                throw new PdfException("UnsupportedFeature", context.Operation, featureId: "PDF-002");
        }
        // Codec allowance follows the existing content encoder. The additional
        // allowance covers the 1024-byte array, sinks, delegates and call state.
        var reservation = 4096L + (compression == PdfContentCompression.Flate ? 393216L : 0);
        if (reservation > options.MaxAccountedStorageBytes - liveStorage)
            throw ContentLimit("MaxAccountedStorageBytes", context.Operation);
        if(signedStorage is null)liveStorage += reservation;else signedStorage(reservation);
        byte[]? buffer = null;
        CompressionSink? sink = null;
        PatternScopeLimitSink? limited = null;
        ZLibStream? codec = null;
        Exception? primary = null;
        try
        {
            context.Charge(1024); // Prepay the owned plaintext buffer's retirement.
            buffer = new byte[1024];
            sink = new CompressionSink(context, destination, outputRemaining);
            limited = new PatternScopeLimitSink(sink, rawCeiling??options.MaxContentBytesPerStream,
                context.Check, context.Operation, outputRemaining);
            if (compression == PdfContentCompression.Flate)
                codec = new ZLibStream(limited, CompressionLevel.Fastest, leaveOpen: true);
            long rawBytes = 0;
            while (true)
            {
                context.Charge(1);
                var count = read(buffer.AsMemory());
                context.Check();
                if ((uint)count > (uint)buffer.Length)
                    throw new InvalidOperationException("Invalid owned-memory content fragment length.");
                if (count == 0) break;
                if (count > (rawCeiling??options.MaxContentBytesPerStream) - rawBytes)
                    throw ContentLimit("MaxContentBytesPerStream", context.Operation);
                if (rawProduced is null&&count > options.MaxLifetimeContentBytes - lifetimeContentBytes)
                    throw ContentLimit("MaxLifetimeContentBytes", context.Operation);
                context.Charge(count);
                rawBytes = checked(rawBytes + count);
                if(rawProduced is null)lifetimeContentBytes = checked(lifetimeContentBytes + count);else rawProduced(count);
                if (codec is null) limited.Write(buffer.AsSpan(0, count));
                else
                {
                    context.Charge(1);
                    codec.Write(buffer.AsSpan(0, count));
                }
                context.Check();
            }
            if (codec is not null)
            {
                context.Charge(1);
                var completing = codec; codec = null;
                completing.Dispose();
            }
            context.Check();
            return new PatternScopeEncoding(sink.Bytes, sink.Trailer, rawBytes);
        }
        catch (Exception error)
        {
            primary = error; limited?.Invalidate(); sink?.Invalidate(); throw;
        }
        finally
        {
            try
            {
                if (codec is not null)
                {
                    try { codec.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                limited?.Invalidate(); sink?.Invalidate();
                if (buffer is not null) Array.Clear(buffer);
                codec = null; limited = null; sink = null; buffer = null;
                read = null!; destination = null; context = null!;
                if(signedStorage is null)liveStorage -= reservation;else signedStorage(-reservation);
            }
        }
    }

    private async ValueTask<PatternScopeEncoding> WritePatternScopeStreamAsync(
        BlankAsyncWriter writer, Func<Memory<byte>, int> read,
        PdfContentCompression compression, long outputRemaining, AsyncEncryptedStreamScope? output = null)
    {
        writer.Check();
        if (compression is not PdfContentCompression.None and not PdfContentCompression.Flate)
            throw new ArgumentOutOfRangeException(nameof(compression));
        if (compression == PdfContentCompression.Flate)
        {
            CheckAsyncFlateHost(writer.Token, writer.Started, writer.Deadline);
            if (!LegacyPlatformZlibHost.IsSupported)
                throw new PdfException("UnsupportedFeature", "SaveAsync", featureId: "PDF-002");
        }
        // This includes the synchronous encoder's storage and additional bounded
        // async state. All charges remain live through awaited codec cleanup.
        var reservation = 8192L + (compression == PdfContentCompression.Flate ? 393216L : 0);
        if (reservation > options.MaxAccountedStorageBytes - liveStorage)
            throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
        liveStorage += reservation;
        byte[]? buffer = null;
        AsyncCompressionSink? sink = null;
        PatternScopeLimitSink? limited = null;
        ZLibStream? codec = null;
        Exception? primary = null;
        try
        {
            writer.ChargeGeometry(1024); // Cleanup cannot introduce cancellation or quota failures.
            buffer = new byte[1024];
            sink = new AsyncCompressionSink(writer, output);
            // AsyncCompressionSink also enforces the writer's actual cumulative
            // output limit. This wrapper preserves the caller's remaining allowance.
            limited = new PatternScopeLimitSink(sink, options.MaxContentBytesPerStream,
                writer.Check, "SaveAsync", outputRemaining);
            if (compression == PdfContentCompression.Flate)
                codec = new ZLibStream(limited, CompressionLevel.Fastest, leaveOpen: true);
            long rawBytes = 0;
            while (true)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var count = read(buffer.AsMemory());
                writer.Check();
                if ((uint)count > (uint)buffer.Length)
                    throw new InvalidOperationException("Invalid owned-memory content fragment length.");
                if (count == 0) break;
                if (count > options.MaxContentBytesPerStream - rawBytes)
                    throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
                if (count > options.MaxLifetimeContentBytes - lifetimeContentBytes)
                    throw ContentLimit("MaxLifetimeContentBytes", "SaveAsync");
                ChargeContentWork(count, ref writer.Work, "SaveAsync");
                rawBytes = checked(rawBytes + count);
                lifetimeContentBytes = checked(lifetimeContentBytes + count);
                if (codec is null)
                    await limited.WriteAsync(buffer.AsMemory(0, count), writer.Token).ConfigureAwait(false);
                else
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    await codec.WriteAsync(buffer.AsMemory(0, count), writer.Token).ConfigureAwait(false);
                }
                writer.Check();
            }
            if (codec is not null)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var completing = codec; codec = null;
                await completing.DisposeAsync().ConfigureAwait(false);
            }
            writer.Check();
            return new PatternScopeEncoding(sink.Bytes, sink.Trailer, rawBytes);
        }
        catch (Exception error)
        {
            primary = error; limited?.Invalidate(); sink?.Invalidate(); throw;
        }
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
                limited?.Invalidate(); sink?.Invalidate();
                if (buffer is not null) Array.Clear(buffer);
                codec = null; limited = null; sink = null; buffer = null;
                read = null!; writer = null!; liveStorage -= reservation;
            }
        }
    }

    // The existing sinks own trailer scanning, fragment work and actual output.
    // This small wrapper adds the encoded per-stream limit without another buffer.
    private sealed class PatternScopeLimitSink(Stream sink, long streamLimit,
        Action check, string operation, long outputLimit = long.MaxValue) : Stream
    {
        private Stream? inner = sink;
        private Action? checkpoint = check;
        private long bytes;
        private int active;

        internal void Invalidate() { inner = null; checkpoint = null; }

        private void CheckFragment(int count)
        {
            ObjectDisposedException.ThrowIf(inner is null, this);
            checkpoint!();
            if (count > outputLimit - bytes) throw ContentLimit("MaxOutputBytes", operation);
            if (count > streamLimit - bytes) throw ContentLimit("MaxContentBytesPerStream", operation);
        }

        public override void Write(byte[] buffer, int offset, int count)
            => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(inner is null, this);
            if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
                throw new InvalidOperationException("Overlapping content writes are not supported.");
            try
            {
                for (var at = 0; at < buffer.Length;)
                {
                    var count = Math.Min(1024, buffer.Length - at);
                    CheckFragment(count); inner!.Write(buffer.Slice(at, count));
                    bytes = checked(bytes + count); at += count;
                }
            }
            finally { Interlocked.Exchange(ref active, 0); }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count,
            CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(inner is null, this);
            if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
                throw new InvalidOperationException("Overlapping content writes are not supported.");
            return WriteChunksAsync(buffer, cancellationToken);
        }

        private async ValueTask WriteChunksAsync(ReadOnlyMemory<byte> buffer, CancellationToken token)
        {
            try
            {
                for (var at = 0; at < buffer.Length;)
                {
                    var count = Math.Min(1024, buffer.Length - at);
                    CheckFragment(count);
                    await inner!.WriteAsync(buffer.Slice(at, count), token).ConfigureAwait(false);
                    bytes = checked(bytes + count); at += count;
                }
            }
            finally { buffer = default; Interlocked.Exchange(ref active, 0); }
        }

        public override void Flush()
        { ObjectDisposedException.ThrowIf(inner is null, this); checkpoint!(); }
        public override Task FlushAsync(CancellationToken cancellationToken)
        { Flush(); return Task.CompletedTask; }
        public override bool CanWrite => inner is not null;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override long Length => bytes;
        public override long Position { get => bytes; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
