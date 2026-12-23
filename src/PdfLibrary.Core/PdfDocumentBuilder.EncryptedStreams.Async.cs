using System.Security.Cryptography;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private async ValueTask<AsyncEncryptedStreamScope?> BeginEncryptedStreamAsync(long plaintextLength, BlankAsyncWriter writer)
    {
        if (saveEncryptionPlaintext || OptimizationPlaintextComparison || saveEncryption is not { } security) return null;
        if (saveEncryptionCounting) throw new InvalidOperationException("Async payload output cannot count encryption.");
        if (saveEncryptionStreamDepth != 0) throw new InvalidOperationException("Physical protected streams cannot nest.");
        security.MeasureValue(plaintextLength, true);
        // Scope/state plus the 1024-byte conversion array. Initialization and
        // unconditional array retirement are prepaid before any allocation.
        security.Work(2304); security.Reserve(AsyncEncryptedStreamScope.Storage);
        AsyncEncryptedStreamScope? scope = null;
        try
        {
            scope = new(this, security, writer, plaintextLength);
            await scope.StartAsync().ConfigureAwait(false);
            return scope;
        }
        catch (Exception error)
        {
            if (scope is not null) scope.Dispose(error);
            else
            {
                try { security.Release(AsyncEncryptedStreamScope.Storage); }
                catch { MarkAsyncStreamCleanup(error); }
            }
            throw;
        }
        finally { scope = null; writer = null!; }
    }

    private static void MarkAsyncStreamCleanup(Exception error)
    {
        try { error.Data["PdfLibrary.CleanupFailed"] = true; }
        catch (Exception) { }
    }

    // The enclosing guarded save owns the destination. This scope owns only
    // its cipher and conversion scratch and is consumed sequentially.
    private sealed class AsyncEncryptedStreamScope : IDisposable
    {
        internal const long Storage = 4096;
        private PdfDocumentBuilder builder;
        private PdfEncryptionContext security;
        private BlankAsyncWriter writer;
        private PdfEncryptionCipher? cipher;
        private byte[] scratch = [];
        private long remaining;
        private bool entered, complete, disposed;

        internal AsyncEncryptedStreamScope(PdfDocumentBuilder builder, PdfEncryptionContext security,
            BlankAsyncWriter writer, long plaintextLength)
        { this.builder = builder; this.security = security; this.writer = writer; remaining = plaintextLength; }

        internal async ValueTask StartAsync()
        {
            scratch = new byte[1024];
            cipher = PdfEncryptionCipher.Create(security, remaining, true);
            builder.saveEncryptionStreamDepth++; entered = true;
            await builder.WriteEncryptedCiphertextAsync(writer, cipher.InitializationVector).ConfigureAwait(false);
        }

        private void CheckActive()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            security.Check();
            if (complete) throw new InvalidOperationException("Protected stream is already complete.");
        }

        internal async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes)
        {
            try
            {
                CheckActive();
                if (bytes.Length > remaining) throw new InvalidOperationException("Invalid protected stream extent.");
                remaining -= bytes.Length;
                for (int at = 0; at < bytes.Length;)
                {
                    int count = Math.Min(1024, bytes.Length - at);
                    await builder.WriteEncryptedCiphertextAsync(writer, cipher!.Append(bytes.Span.Slice(at, count))).ConfigureAwait(false);
                    at += count;
                }
            }
            catch (Exception error) { Dispose(error); throw; }
            finally { bytes = default; }
        }

        internal async ValueTask TextAsync(ReadOnlyMemory<char> text)
        {
            try
            {
                CheckActive();
                if (text.Length > remaining) throw new InvalidOperationException("Invalid protected stream extent.");
                for (int at = 0; at < text.Length;)
                {
                    int count = Math.Min(1024, text.Length - at); security.Work(count);
                    for (int i = 0; i < count; i++)
                    {
                        char value = text.Span[at + i];
                        if (value > 127) throw new InvalidOperationException("Stream syntax was not admitted as ASCII.");
                        scratch[i] = (byte)value;
                    }
                    await WriteAsync(scratch.AsMemory(0, count)).ConfigureAwait(false);
                    at += count;
                }
            }
            catch (Exception error) { Dispose(error); throw; }
            finally { text = default; }
        }

        internal async ValueTask CompleteAsync()
        {
            try
            {
                CheckActive();
                if (remaining != 0) throw new InvalidOperationException("Protected stream is incomplete.");
                await builder.WriteEncryptedCiphertextAsync(writer, cipher!.Finish()).ConfigureAwait(false);
                complete = true;
            }
            catch (Exception error) { Dispose(error); throw; }
        }

        public void Dispose() => Dispose(null);

        internal void Dispose(Exception? primary)
        {
            if (disposed) return;
            disposed = true;
            Exception? cleanup = null;
            try { cipher?.Dispose(primary); }
            catch (Exception error)
            {
                if (primary is not null) MarkAsyncStreamCleanup(primary);
                else cleanup = error;
            }
            finally
            {
                cipher = null;
                CryptographicOperations.ZeroMemory(scratch); scratch = [];
                if (entered) { builder.saveEncryptionStreamDepth--; entered = false; }
                try { security.Release(Storage); }
                catch (Exception error)
                {
                    if (primary is not null || cleanup is not null) MarkAsyncStreamCleanup(primary ?? cleanup!);
                    else cleanup = error;
                }
                builder = null!; security = null!; writer = null!;
            }
            if (cleanup is not null) throw cleanup;
        }
    }
}
