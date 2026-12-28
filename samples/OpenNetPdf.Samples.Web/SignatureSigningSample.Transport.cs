using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureSigningSample
{
    internal sealed class TeachingProvider : IDisposable
    {
        private readonly RSA key = RSA.Create(2048);
        private RSA? wrongKey;
        private readonly X509Certificate2 certificate;
        private readonly List<byte[]> responses = [];
        internal readonly byte[] Certificate;
        internal int Calls, AsyncCalls;
        internal bool Disposed;
        internal TeachingProvider()
        {
            X509Certificate2? created = null;
            try
            {
                var request = new CertificateRequest("CN=AM request-owned approval teaching identity", key,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                certificate = created = request.CreateSelfSigned(new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero));
                Certificate = certificate.Export(X509ContentType.Cert);
            }
            catch
            {
                try { created?.Dispose(); }
                finally { key.Dispose(); }
                throw;
            }
        }
        internal ReadOnlyMemory<byte> Sign(ReadOnlySpan<byte> hash, CancellationToken token, string? control)
        {
            Calls++; token.ThrowIfCancellationRequested();
            if (control == "provider-throw") throw new TeachingProviderFailure();
            byte[] response = control == "provider-size" ? new byte[1]
                : (control == "provider-key" ? wrongKey ??= RSA.Create(2048) : key)
                    .SignHash(hash, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            responses.Add(response); return response;
        }
        internal ValueTask<ReadOnlyMemory<byte>> SignAsync(ReadOnlyMemory<byte> hash, CancellationToken token, string? control)
        { AsyncCalls++; return ValueTask.FromResult(Sign(hash.Span, token, control)); }
        public void Dispose()
        {
            if (Disposed) return; Disposed = true;
            try { certificate.Dispose(); }
            finally
            {
                try { key.Dispose(); }
                finally { wrongKey?.Dispose(); foreach (var response in responses) Array.Clear(response); Array.Clear(Certificate); }
            }
        }
    }
    private sealed class TeachingProviderFailure : Exception { }
    internal sealed class TeachingDestinationFailure : IOException { }

    // The demo owns this bounded output backing until Wipe. Stream closure is
    // observed independently; detached bytes may then be inspected/downloaded.
    internal sealed class Destination(bool asynchronousOnly, bool seekable, string? control, int capacity = SourceLimit) : Stream
    {
        private readonly byte[] bytes = new byte[capacity is >= 1 and <= 262144 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity))];
        private int length = control == "destination-nonempty" ? 1 : 0;
        private int position;
        internal bool Closed, AsyncDisposed;
        internal int Writes, AsyncWrites, Flushes, AsyncFlushes;
        internal long BytesWritten;
        internal byte[] Snapshot() => bytes.AsSpan(0, length).ToArray();
        internal void Wipe() { Array.Clear(bytes); Closed = true; }
        private void Live() { if (Closed) throw new ObjectDisposedException(nameof(Destination)); }
        private void Sync() { if (asynchronousOnly) throw new NotSupportedException("This destination requires async writes and disposal."); }
        public override bool CanRead => false;
        public override bool CanWrite => !Closed && control != "destination-readonly";
        public override bool CanSeek => !Closed && seekable;
        public override long Length => seekable ? length : throw new NotSupportedException();
        public override long Position { get => seekable ? position : throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        private void Store(ReadOnlySpan<byte> value)
        {
            Live(); if (!CanWrite) throw new NotSupportedException();
            if (control == "destination-prefix")
            {
                int take = Math.Min(value.Length, Math.Max(0, 128 - position));
                value[..take].CopyTo(bytes.AsSpan(position)); position += take; length = Math.Max(length, position); BytesWritten += take;
                throw new TeachingDestinationFailure();
            }
            if (value.Length > bytes.Length - position) throw new IOException("The teaching output cap was exceeded.");
            value.CopyTo(bytes.AsSpan(position)); position += value.Length; length = Math.Max(length, position); BytesWritten += value.Length;
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer) { Sync(); Writes++; Store(buffer); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token) => WriteAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        { token.ThrowIfCancellationRequested(); AsyncWrites++; Store(buffer.Span); return ValueTask.CompletedTask; }
        public override void Flush() { Live(); Sync(); Flushes++; }
        public override Task FlushAsync(CancellationToken token) { Live(); token.ThrowIfCancellationRequested(); AsyncFlushes++; return Task.CompletedTask; }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !Closed) { Sync(); Closed = true; if (control == "destination-dispose") throw new TeachingDestinationFailure(); }
            base.Dispose(disposing);
        }
        public override ValueTask DisposeAsync()
        {
            if (Closed) return ValueTask.CompletedTask;
            Closed = true; AsyncDisposed = true; GC.SuppressFinalize(this);
            return control == "destination-dispose" ? ValueTask.FromException(new TeachingDestinationFailure()) : ValueTask.CompletedTask;
        }
        internal object Facts() => new { Closed, AsyncDisposed, Writes, AsyncWrites, Flushes, AsyncFlushes, BytesWritten };
    }
}
