namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Preparation/optimization sees exact encoded plaintext. Typed output
    // counting and emission project each physical stream separately.
    private long EncryptedStreamLength(long plaintextLength)
        => !saveEncryptionPlaintext && !OptimizationPlaintextComparison && saveEncryption is { } security
            ? security.MeasureValue(plaintextLength, true) : plaintextLength;

    private long EncryptionCensusStreamLength(long plaintextLength)
        => saveEncryption is { } security ? security.MeasureValue(plaintextLength, true) : plaintextLength;

    private EncryptedStreamScope? BeginEncryptedStream(long plaintextLength, ByteFragment output)
    {
        if (saveEncryptionPlaintext || OptimizationPlaintextComparison || saveEncryption is not { } security) return null;
        if (saveEncryptionStreamDepth != 0) throw new InvalidOperationException("Physical protected streams cannot nest.");
        security.Work(128); security.Reserve(4096);
        EncryptedStreamScope? scope = null;
        try
        {
            scope = new(this, security, plaintextLength, output, saveEncryptionCounting);
            scope.Start(); return scope;
        }
        catch (Exception error)
        { if (scope is not null) scope.Dispose(error); else security.Release(4096); throw; }
    }

    // Only instantiated for protected output. Clear saves retain their existing
    // direct callbacks and do not allocate a wrapper per stream.
    private sealed class EncryptedStreamScope(PdfDocumentBuilder builder, PdfEncryptionContext security, long plaintextLength,
        ByteFragment output, bool counting) : IDisposable
    {
        private PdfEncryptionCipher? cipher;
        private readonly long initialLength = plaintextLength;
        private long remaining = plaintextLength;
        private bool complete, disposed, entered;
        internal void Start()
        {
            security.MeasureValue(initialLength, true);
            if (!counting)
            {
                cipher = PdfEncryptionCipher.Create(security, initialLength, true);
                builder.saveEncryptionStreamDepth++; entered = true;
                output(cipher.InitializationVector.Span);
            }
            else { builder.saveEncryptionStreamDepth++; entered = true; }
        }
        internal void Write(ReadOnlySpan<byte> bytes)
        {
            security.Check(); ObjectDisposedException.ThrowIf(disposed, this);
            if (complete || bytes.Length > remaining) throw new InvalidOperationException("Invalid protected stream extent.");
            remaining -= bytes.Length;
            if (counting) { security.Work(bytes.Length); return; }
            while (!bytes.IsEmpty)
            {
                int count = Math.Min(1024, bytes.Length);
                var produced = cipher!.Append(bytes[..count]);
                if (!produced.IsEmpty) output(produced.Span);
                bytes = bytes[count..];
            }
        }
        internal void Text(ReadOnlySpan<char> text)
        {
            if (text.IsEmpty) return;
            security.Work(1024); // Prepay full stack-buffer retirement on failure.
            Span<byte> bytes = stackalloc byte[1024];
            try
            {
                while (!text.IsEmpty)
                {
                    int count = Math.Min(1024, text.Length); security.Work(count);
                    for (int i = 0; i < count; i++)
                    {
                        if (text[i] > 127) throw new InvalidOperationException("Stream syntax was not admitted as ASCII.");
                        bytes[i] = (byte)text[i];
                    }
                    Write(bytes[..count]); text = text[count..];
                }
            }
            finally { bytes.Clear(); }
        }
        internal void Complete()
        {
            security.Check(); ObjectDisposedException.ThrowIf(disposed, this);
            if (complete || remaining != 0) throw new InvalidOperationException("Protected stream is incomplete.");
            if (counting)
            {
                long length = security.MeasureValue(initialLength, true);
                security.Work(1024);
                Span<byte> synthetic = stackalloc byte[1024]; synthetic.Clear();
                while (length != 0)
                {
                    int count = (int)Math.Min(synthetic.Length, length); security.Work(count);
                    output(synthetic[..count]); length -= count;
                }
            }
            else output(cipher!.Finish().Span);
            complete = true;
        }
        public void Dispose() => Dispose(null);
        internal void Dispose(Exception? primary)
        {
            if (disposed) return;
            disposed = true;
            try { cipher?.Dispose(primary); }
            finally
            {
                cipher = null;
                if (entered) { builder.saveEncryptionStreamDepth--; entered = false; }
                security.Release(4096);
            }
        }
    }

    private async ValueTask WriteEncryptedCiphertextAsync(BlankAsyncWriter writer, ReadOnlyMemory<byte> bytes)
    {
        for (int at = 0; at < bytes.Length;)
        {
            int count = Math.Min(1024, bytes.Length - at);
            writer.Check();
            RequireCapacity(writer.OutputLimit - writer.BytesWritten, count, "MaxOutputBytes", "SaveAsync");
            writer.ChargeGeometry(count); AdmitAsyncRawLifetime(count);
            await writer.Destination!.WriteAsync(bytes.Slice(at, count), writer.Token).ConfigureAwait(false);
            writer.BytesWritten = checked(writer.BytesWritten + count); at += count;
            writer.Check();
        }
    }
}
