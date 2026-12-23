using PdfLibrary;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class BlankPageWriterTests
{
    [Fact]
    public void SavesOneBlankLetterPageToNonseekableOutput()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var destination = new NonseekableOutput();

        var report = builder.Save(destination, cancellationToken: TestContext.Current.CancellationToken);
        var bytes = destination.ToArray();
        Assert.True(bytes.AsSpan().StartsWith("%PDF-1.7\n"u8));
        Assert.Equal(bytes.LongLength, report.BytesWritten);
        Assert.Equal(1, report.PageCount);
        Assert.False(report.CleanupFailed);
        using var document = OracleDocument.Open(bytes);
        Assert.Equal(1.7, document.Version);
        Assert.False(document.IsEncrypted);
        Assert.Equal(1, document.NumberOfPages);
        var box = document.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0d, box.Left);
        Assert.Equal(0d, box.Bottom);
        Assert.Equal(612d, box.Right);
        Assert.Equal(792d, box.Top);
    }

    private sealed class NonseekableOutput : Stream
    {
        private readonly MemoryStream bytes = new();
        public byte[] ToArray() => bytes.ToArray();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new InvalidOperationException("Output must not seek.");
        public override long Position
        {
            get => throw new InvalidOperationException("Output must not seek.");
            set => throw new InvalidOperationException("Output must not seek.");
        }
        public override void Flush() => bytes.Flush();
        public override void Write(byte[] buffer, int offset, int count) => bytes.Write(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => bytes.Write(buffer);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new InvalidOperationException("Output must not seek.");
        public override void SetLength(long value) => throw new InvalidOperationException("Output must not seek.");
        protected override void Dispose(bool disposing)
        {
            if (disposing) bytes.Dispose();
            base.Dispose(disposing);
        }
    }
}
