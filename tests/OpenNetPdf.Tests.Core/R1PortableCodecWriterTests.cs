using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R1PortableCodecWriterTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(257)]
    [InlineData(258)]
    [InlineData(259)]
    [InlineData(65540)]
    public void IndependentDecoderReadsIdenticalMembersForEveryCallerPartition(int length)
    {
        var raw = Enumerable.Range(0, length).Select(index => (byte)(index % 113 < 100 ? 'a' + index % 5 : index % 251)).ToArray();
        var reference = Encode(raw, 4096, 1024);
        Assert.Equal(raw, R1PortableCodecFixtures.BclDecode(reference));
        foreach (var partition in new[] { 1, 7, 257, 258, 259, 1024 })
        {
            var partitioned = Encode(raw, partition, partition == 1 ? 1 : 17);
            Assert.Equal(reference, partitioned);
            Assert.Equal(raw, R1PortableCodecFixtures.BclDecode(partitioned));
        }
        if (length == 65540) Assert.True(reference.Length < raw.Length / 4, "Repetitive input must use genuine LZ77 matches.");
    }

    [Fact]
    public void ZeroLengthDestinationCannotCompleteOrLosePendingEncodedBytes()
    {
        using var engine = new PortableZlibDeflater(() => { });
        var status = engine.Process([], [], true, out var consumed, out var written);
        Assert.Equal(0, consumed);
        Assert.Equal(0, written);
        Assert.NotEqual(PortableZlibStatus.Finished, status);
        using var target = new MemoryStream();
        var output = new byte[1];
        for (var call = 0; call < 64; call++)
        {
            status = engine.Process([], output, true, out consumed, out written);
            Assert.Equal(0, consumed);
            target.Write(output.AsSpan(0, written));
            if (status != PortableZlibStatus.Finished) continue;
            Assert.Empty(R1PortableCodecFixtures.BclDecode(target.ToArray()));
            return;
        }
        throw new InvalidDataException("Empty member did not finish within its finite framing bound.");
    }

    [Fact]
    public void DeflaterCheckpointFailureKeepsTheExactCallerException()
    {
        var primary = new IOException("controlled CPU checkpoint");
        using var engine = new PortableZlibDeflater(() => throw primary);
        var actual = Assert.Throws<IOException>(() => engine.Process(new byte[4096], new byte[1024], true, out _, out _));
        Assert.Same(primary, actual);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HealthyEncoderFinalizesExactlyOnceAndRespectsDestinationOwnership(bool leaveOpen)
    {
        using var sink = new ObservedSink();
        var codec = new PortableZlibEncoderStream(sink, leaveOpen, () => { });
        codec.Write(Encoding.ASCII.GetBytes(new string('a', 2000)));
        codec.Flush();
        codec.Dispose();
        var complete = sink.ToArray();
        var callbacks = sink.WriteCalls;
        codec.Dispose();
        Assert.Equal(callbacks, sink.WriteCalls);
        Assert.Equal(leaveOpen ? 0 : 1, sink.DisposeCalls);
        Assert.Equal(Encoding.ASCII.GetBytes(new string('a', 2000)), R1PortableCodecFixtures.BclDecode(complete));
        Assert.True(sink.MaximumWrite <= 1024);
    }

    [Fact]
    public void AbortDiscardsPendingMemberWithoutFinalizationOrRepeatedIo()
    {
        using var sink = new ObservedSink();
        var codec = new PortableZlibEncoderStream(sink, true, () => { });
        codec.Write(Encoding.ASCII.GetBytes("unfinished content"));
        var callbacks = sink.WriteCalls;
        var prefix = sink.ToArray();
        codec.Abort(); codec.Abort(); codec.Dispose(); codec.Dispose();
        Assert.Equal(callbacks, sink.WriteCalls);
        Assert.Equal(prefix, sink.ToArray());
        Assert.Equal(0, sink.DisposeCalls);
    }

    [Fact]
    public void FailedFinalWriteIsNeverRetriedByDisposal()
    {
        var primary = new IOException("controlled sink failure");
        using var sink = new ObservedSink { Failure = primary };
        var codec = new PortableZlibEncoderStream(sink, true, () => { });
        // Implementations may emit the header during Write or defer it until close.
        var actual = Assert.Throws<IOException>(() => { codec.Write(new byte[2000]); codec.Dispose(); });
        Assert.Same(primary, actual);
        var callbacks = sink.WriteCalls;
        codec.Dispose(); codec.Dispose();
        Assert.Equal(callbacks, sink.WriteCalls);
    }

    [Theory]
    [InlineData(PdfContentCompression.None)]
    [InlineData(PdfContentCompression.Flate)]
    public async Task PublicVectorSaveUsesAwaitedSinkIoAndIndependentContentOracle(PdfContentCompression compression)
    {
        var token = TestContext.Current.CancellationToken;
        await using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var expected = new StringBuilder();
        for (var index = 0; index < 300; index++)
        {
            page.MoveTo(10, 20, token); page.EndPath(token);
            expected.Append("10 20 m\nn\n");
        }
        await using var sink = new AsyncOnlyStream([], writable: true);
        var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = compression };
        await builder.SaveAsync(sink, options, token);
        using var synchronous = new MemoryStream();
        builder.Save(synchronous, options, token);
        Assert.Equal(synchronous.ToArray(), sink.Snapshot());
        var member = R1PortableCodecFixtures.FirstStream(sink.Snapshot());
        var raw = compression == PdfContentCompression.Flate ? R1PortableCodecFixtures.BclDecode(member) : member;
        Assert.Equal(expected.ToString(), Encoding.ASCII.GetString(raw));
        Assert.True(sink.AsyncWrites > 0);
        Assert.True(sink.MaximumWrite <= 1024);
        await using var input = new AsyncOnlyStream(sink.Snapshot(), writable: false);
        await using var reader = await PdfDocument.OpenAsync(input, new PdfOpenOptions { LeaveOpen = true }, token);
        Assert.Equal("", (await reader.GetPageTextAsync(0, cancellationToken: token)).Text);
        Assert.True(input.AsyncReads > 0);
    }

    [Fact]
    public async Task PngRegistrationAndCompressedImageSaveUseActualAsyncByteBoundaries()
    {
        var token = TestContext.Current.CancellationToken;
        await using var builder = PdfDocumentBuilder.Create();
        await using var png = new AsyncOnlyStream(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "R1Png", "rgba.png")), writable: false);
        var image = await builder.AddPngAsync(png, new PdfPngOptions { LeaveOpen = true }, token);
        builder.AddPage(new PdfPageSize(100, 100)).DrawImage(image, 0, 0, 40, 20, token);
        await using var pixels = new AsyncOnlyStream([], writable: true);
        await builder.DecodeImageAsync(image, pixels, cancellationToken: token);
        Assert.Equal(new byte[] { 255, 0, 0, 0, 0, 255, 0, 64, 0, 0, 255, 128, 255, 255, 255, 255,
            17, 33, 65, 255, 240, 120, 60, 128, 10, 20, 30, 64, 0, 0, 0, 0 }, pixels.Snapshot());
        await using var sink = new AsyncOnlyStream([], writable: true);
        await builder.SaveAsync(sink, new PdfSaveOptions { LeaveOpen = true,
            ContentCompression = PdfContentCompression.Flate, ImageCompression = PdfContentCompression.Flate }, token);
        Assert.True(png.AsyncReads > 0);
        Assert.True(pixels.AsyncWrites > 0);
        Assert.True(sink.AsyncWrites > 0);
        Assert.True(sink.MaximumWrite <= 1024);
        await using var input = new AsyncOnlyStream(sink.Snapshot(), writable: false);
        await using var reader = await PdfDocument.OpenAsync(input, new PdfOpenOptions { LeaveOpen = true }, token);
        Assert.Equal("", (await reader.GetPageTextAsync(0, cancellationToken: token)).Text);
    }

    private static byte[] Encode(byte[] raw, int inputPartition, int outputPartition)
    {
        using var engine = new PortableZlibDeflater(() => { });
        using var encoded = new MemoryStream();
        var output = new byte[outputPartition];
        var offset = 0;
        var bound = checked((raw.Length + 1024) * 32);
        for (var call = 0; call < bound; call++)
        {
            var offered = Math.Min(inputPartition, raw.Length - offset);
            var status = engine.Process(raw.AsSpan(offset, offered), output, offset + offered == raw.Length,
                out var consumed, out var written);
            Assert.InRange(consumed, 0, offered);
            Assert.InRange(written, 0, output.Length);
            offset += consumed;
            encoded.Write(output.AsSpan(0, written));
            if (status != PortableZlibStatus.Finished) continue;
            Assert.Equal(raw.Length, offset);
            return encoded.ToArray();
        }
        throw new InvalidDataException("Incremental deflate did not finish within its finite progress bound.");
    }

    private sealed class ObservedSink : MemoryStream
    {
        internal IOException? Failure;
        internal int WriteCalls, DisposeCalls, MaximumWrite;
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            WriteCalls++; MaximumWrite = Math.Max(MaximumWrite, buffer.Length);
            if (Failure is not null) throw Failure;
            var copy = buffer.ToArray();
            base.Write(copy, 0, copy.Length);
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        protected override void Dispose(bool disposing) { if (disposing) DisposeCalls++; base.Dispose(disposing); }
    }

    private sealed class AsyncOnlyStream(byte[] source, bool writable) : Stream
    {
        private readonly MemoryStream bytes = writable ? new MemoryStream() : new MemoryStream(source, writable: false);
        internal int AsyncReads, AsyncWrites, MaximumWrite;
        internal byte[] Snapshot() => bytes.ToArray();
        public override bool CanRead => !writable;
        public override bool CanWrite => writable;
        public override bool CanSeek => !writable;
        public override long Length => bytes.Length;
        public override long Position { get => bytes.Position; set => bytes.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => bytes.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous read.");
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Synchronous read.");
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous write.");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new InvalidOperationException("Synchronous write.");
        public override void Flush() => throw new InvalidOperationException("Synchronous flush.");
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncReads++;
            return bytes.Read(buffer.Span);
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncWrites++;
            MaximumWrite = Math.Max(MaximumWrite, buffer.Length);
            if (bytes.Length + buffer.Length > 1_048_576) throw new IOException("Test sink bound exceeded.");
            bytes.Write(buffer.Span);
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async Task FlushAsync(CancellationToken cancellationToken)
        { await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); }
        protected override void Dispose(bool disposing) { if (disposing) bytes.Dispose(); base.Dispose(disposing); }
        public override async ValueTask DisposeAsync()
        { await bytes.DisposeAsync(); GC.SuppressFinalize(this); }
    }
}
