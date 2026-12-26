namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // The guarded save routes security/cipher work through the current codec's
    // counter until that codec publishes its accumulated work back to Save.
    private CompressionContext? saveEncryptionCompressionContext;

    // A synchronous codec destination; the caller owns and completes the cipher scope.
    private sealed class EncryptedStreamAdapter(EncryptedStreamScope output) : Stream
    {
        private EncryptedStreamScope? target = output;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => target is not null;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { ObjectDisposedException.ThrowIf(target is null, this); }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(target is null, this);
            target.Write(buffer);
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { target = null; base.Dispose(disposing); }
    }
}
