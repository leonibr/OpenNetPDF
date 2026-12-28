using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed class PortableZlibEncoderStream : Stream
{
    private Stream? destination;
    private PortableZlibDeflater? encoder;
    private byte[]? output;
    private Action? checkpoint;
    private readonly bool leaveOpen;
    private bool disposed;
    private bool faulted;
    private Exception? failure;

    internal PortableZlibEncoderStream(Stream destination, bool leaveOpen, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (!destination.CanWrite) throw new ArgumentException("The destination must be writable.", nameof(destination));
        this.destination = destination;
        this.leaveOpen = leaveOpen;
        this.checkpoint = checkpoint;
        encoder = new PortableZlibDeflater(checkpoint);
        output = new byte[1024];
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => !disposed && !faulted;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        EnsureWritable();
        try
        {
            do
            {
                var status = encoder!.Process(buffer, output, false, out var consumed, out var written);
                buffer = buffer[consumed..];
                if (written != 0) WriteOutput(written);
                if (status == PortableZlibStatus.NeedInput) return;
            } while (true);
        }
        catch (Exception error) { faulted = true; failure = error; throw; }
    }

    public override void WriteByte(byte value)
    {
        Span<byte> single = stackalloc byte[1];
        single[0] = value;
        try { Write(single); }
        finally { CryptographicOperations.ZeroMemory(single); }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        EnsureWritable();
        try
        {
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                var status = encoder!.Process(buffer.Span, output, false, out var consumed, out var written);
                buffer = buffer[consumed..];
                if (written != 0) await WriteOutputAsync(written, cancellationToken).ConfigureAwait(false);
                if (status == PortableZlibStatus.NeedInput) return;
            } while (true);
        }
        catch (Exception error) { faulted = true; failure = error; throw; }
        finally { buffer = default; }
    }

    public override void Flush()
    {
        EnsureWritable();
        try
        {
            Drain(false);
            checkpoint!();
            destination!.Flush();
            checkpoint!();
        }
        catch (Exception error) { faulted = true; failure = error; throw; }
    }

    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        EnsureWritable();
        try
        {
            await DrainAsync(false, cancellationToken).ConfigureAwait(false);
            checkpoint!();
            await destination!.FlushAsync(cancellationToken).ConfigureAwait(false);
            checkpoint!();
        }
        catch (Exception error) { faulted = true; failure = error; throw; }
    }

    private void Drain(bool finish)
    {
        while (true)
        {
            var status = encoder!.Process(ReadOnlySpan<byte>.Empty, output, finish, out _, out var written);
            if (written != 0) WriteOutput(written);
            if (status != PortableZlibStatus.NeedOutput) return;
        }
    }

    private async ValueTask DrainAsync(bool finish, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var status = encoder!.Process(ReadOnlySpan<byte>.Empty, output, finish, out _, out var written);
            if (written != 0) await WriteOutputAsync(written, token).ConfigureAwait(false);
            if (status != PortableZlibStatus.NeedOutput) return;
        }
    }

    private void WriteOutput(int count)
    {
        checkpoint!();
        destination!.Write(output.AsSpan(0, count));
        checkpoint!();
    }

    private async ValueTask WriteOutputAsync(int count, CancellationToken token)
    {
        Memory<byte> pending = output.AsMemory(0, count);
        try
        {
            checkpoint!();
            await destination!.WriteAsync(pending, token).ConfigureAwait(false);
            checkpoint!();
        }
        finally { pending = default; }
    }

    private void EnsureWritable()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (faulted) throw new InvalidOperationException("The zlib encoder has faulted.");
    }

    // Outer operations use this before cleanup when their own primary failure
    // means that even attempting member completion would perform unwanted I/O.
    internal void Abort()
    {
        if (disposed) return;
        disposed = true;
        faulted = true;
        Retire();
    }

    private void Retire()
    {
        encoder?.Dispose();
        encoder = null;
        if (output is { } oldOutput) CryptographicOperations.ZeroMemory(oldOutput);
        output = null;
        destination = null;
        checkpoint = null;
        failure = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing || disposed) return;
        disposed = true;
        Exception? primary = null;
        Exception? cleanupPrimary = failure;
        Stream? sink = destination;
        try
        {
            if (!faulted) Drain(true);
        }
        catch (Exception error) { faulted = true; primary = cleanupPrimary = error; }
        finally
        {
            Retire();
            try
            {
                if (!leaveOpen) sink?.Dispose();
            }
            catch (Exception) when (cleanupPrimary is not null)
            {
                try { cleanupPrimary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
            }
            finally { sink = null; cleanupPrimary = null; base.Dispose(disposing); }
        }
        if (primary is not null) ExceptionDispatchInfo.Capture(primary).Throw();
    }

    public override async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        Exception? primary = null;
        Exception? cleanupPrimary = failure;
        Stream? sink = destination;
        try
        {
            if (!faulted) await DrainAsync(true, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error) { faulted = true; primary = cleanupPrimary = error; }
        finally
        {
            Retire();
            try
            {
                if (!leaveOpen && sink is not null) await sink.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception) when (cleanupPrimary is not null)
            {
                try { cleanupPrimary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
            }
            finally { sink = null; cleanupPrimary = null; GC.SuppressFinalize(this); }
        }
        if (primary is not null) ExceptionDispatchInfo.Capture(primary).Throw();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
