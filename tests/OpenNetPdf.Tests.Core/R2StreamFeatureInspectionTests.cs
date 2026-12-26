using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2StreamFeatureInspectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeadersKeepOrderedCapabilitiesAndExactNamesWithoutDecodingPayload(bool asynchronous)
    {
        byte[] bytes = Fixture("/Filter [/RunLengthDecode /LZWDecode /DCTDecode /AM#FFCodec] /DecodeParms [null << >> null 7]");
        using var source = new MemoryStream(bytes, true);
        var report = await Inspect(source, asynchronous);
        Assert.True(report.FilterInventoryComplete); Assert.True(report.ExtensionInspectionComplete);
        Assert.Equal(0, report.UninspectedObjectCount); Assert.Empty(report.Extensions);
        var stream = Assert.Single(report.Streams);
        Assert.Equal(4, stream.ObjectNumber); Assert.Equal(0, stream.Generation);
        Assert.Equal(Encoding.ASCII.GetString(bytes).IndexOf("4 0 obj", StringComparison.Ordinal), stream.SourceOffset);
        Assert.Equal(new[] { "RunLengthDecode", "LZWDecode", "DCTDecode" },
            stream.FilterStages.Take(3).Select(s => Encoding.ASCII.GetString(s.NameBytes.ToArray())));
        Assert.Equal(new byte[] { 65, 77, 255, 67, 111, 100, 101, 99 }, stream.FilterStages[3].NameBytes);
        Assert.Equal(new[] { false, true, false, true }, stream.FilterStages.Select(s => s.ParameterPresent));
        Assert.Equal(new[] { PdfStreamFilterCapability.GeneralDecoder, PdfStreamFilterCapability.GeneralDecoder,
            PdfStreamFilterCapability.StructuredImageOnly, PdfStreamFilterCapability.Undecoded },
            stream.FilterStages.Select(s => s.Capability));
        RejectMutation(report.Streams, stream);
        RejectMutation(stream.FilterStages, stream.FilterStages[0]);
        RejectMutation(stream.FilterStages[3].NameBytes, (byte)0);
        Array.Fill(bytes, (byte)0); source.Dispose();
        Assert.Equal(4, stream.FilterStages.Count);
        Assert.Equal((byte)255, stream.FilterStages[3].NameBytes[2]);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("/Filter null /DecodeParms null", true)]
    [InlineData("/Filter /LZWDecode", false)]
    [InlineData("/Filter /LZWDecode /DecodeParms null", true)]
    [InlineData("/Filter /LZWDecode /DecodeParms 123", false)]
    public async Task ParameterPresenceIsSeparateFromParameterValidation(string header, bool asynchronous)
    {
        using var source = new MemoryStream(Fixture(header), false);
        var stream = Assert.Single((await Inspect(source, asynchronous)).Streams);
        if (!header.Contains("LZWDecode", StringComparison.Ordinal)) Assert.Empty(stream.FilterStages);
        else Assert.Equal(header.Contains("123", StringComparison.Ordinal), Assert.Single(stream.FilterStages).ParameterPresent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VendorDeclarationsRemainDetachedInertFacts(bool asynchronous)
    {
        using var source = new MemoryStream(Fixture("", "/Extensions << /AM#FF << /BaseVersion /1.7 /ExtensionLevel 23 >> >>"), false);
        var report = await Inspect(source, asynchronous);
        var extension = Assert.Single(report.Extensions);
        Assert.Equal(new byte[] { 65, 77, 255 }, extension.PrefixBytes);
        Assert.Equal(1, extension.BaseVersionMajor); Assert.Equal(7, extension.BaseVersionMinor);
        Assert.Equal(23, extension.ExtensionLevel); Assert.False(extension.SemanticsSupported);
        Assert.NotNull(extension.SourceOffset); Assert.True(report.ExtensionInspectionComplete);
        RejectMutation(report.Extensions, extension); RejectMutation(extension.PrefixBytes, (byte)0);
        source.Dispose(); Assert.Equal(23, extension.ExtensionLevel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LatestIndexedGenerationWinsAndFreedOldStreamsStayAbsent(bool asynchronous)
    {
        byte[] original = Fixture("/Filter /RunLengthDecode", secondStream: true);
        string originalText = Encoding.ASCII.GetString(original);
        int marker = originalText.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        long previous = long.Parse(originalText.AsSpan(marker, originalText.IndexOf('\n', marker) - marker), CultureInfo.InvariantCulture);
        using var source = new MemoryStream(); source.Write(original);
        long page = source.Position;
        Text(source, "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 1 R >>\nendobj\n");
        long stream = source.Position;
        Text(source, "4 1 obj\n<< /Length 1 /Filter /LZWDecode >>\nstream\nX\nendstream\nendobj\n");
        long xref = source.Position;
        Text(source, "xref\n3 3\n" + page.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n"
            + stream.ToString("D10", CultureInfo.InvariantCulture) + " 00001 n \n0000000000 00001 f \n"
            + $"trailer\n<< /Size 6 /Root 1 0 R /Prev {previous} >>\nstartxref\n{xref}\n%%EOF\n");
        source.Position = 0;
        var effective = Assert.Single((await Inspect(source, asynchronous)).Streams);
        Assert.Equal(4, effective.ObjectNumber); Assert.Equal(1, effective.Generation);
        Assert.Equal(stream, effective.SourceOffset);
        Assert.Equal(Encoding.ASCII.GetBytes("LZWDecode"), Assert.Single(effective.FilterStages).NameBytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownCompressedCatalogDoesNotPretendExtensionsAreAbsent(bool asynchronous)
    {
        using var source = new MemoryStream(Incomplete(), false);
        var report = await Inspect(source, asynchronous);
        Assert.True(report.FilterInventoryComplete); Assert.False(report.ExtensionInspectionComplete);
        Assert.Equal(1, report.UninspectedObjectCount); Assert.Empty(report.Extensions);
        var container = Assert.Single(report.Streams, s => s.ObjectNumber == 7);
        Assert.Equal(PdfStreamFilterCapability.Undecoded, Assert.Single(container.FilterStages).Capability);
        source.Position = 0;
        var error = await Assert.ThrowsAsync<PdfException>(() => Inspect(source, asynchronous,
            new() { RequireComplete = true }));
        Diagnostic(error, asynchronous, "UnsupportedFeature", "PDF-006", null);
    }

    [Theory]
    [InlineData("streams", false)]
    [InlineData("streams", true)]
    [InlineData("extensions", false)]
    [InlineData("extensions", true)]
    [InlineData("result", false)]
    [InlineData("result", true)]
    public async Task DetachedResultAndRecordLimitsRefuseBeforePublishingPartialSuccess(string limit, bool asynchronous)
    {
        using var source = new MemoryStream(Fixture("", "/Extensions << /AM << /BaseVersion /1.7 /ExtensionLevel 0 >> /BM << /BaseVersion /1.7 /ExtensionLevel 1 >> >>", secondStream: true), false);
        var options = new PdfStreamFeatureInspectionOptions
        { MaxStreams = limit == "streams" ? 1 : 8, MaxExtensions = limit == "extensions" ? 1 : 8, MaxResultBytes = limit == "result" ? 1 : 32768 };
        var error = await Assert.ThrowsAsync<PdfException>(() => Inspect(source, asynchronous, options));
        Diagnostic(error, asynchronous, "ResourceLimitExceeded", "PDF-080",
            limit == "streams" ? "MaxStreams" : limit == "extensions" ? "MaxExtensions" : "MaxResultBytes");
        Assert.True(source.CanRead);
        source.Position = 0;
        var complete = await Inspect(source, asynchronous);
        Assert.Equal(2, complete.Streams.Count); Assert.Equal(2, complete.Extensions.Count);
    }

    [Theory]
    [InlineData("/Filter 42", false)]
    [InlineData("/Filter [/LZWDecode 42]", true)]
    [InlineData("/Filter [/LZWDecode] /DecodeParms []", false)]
    [InlineData("/Filter /LZWDecode /DecodeParms [null]", true)]
    [InlineData("/DecodeParms << >>", false)]
    public async Task StructurallyMalformedDeclarationsNeverBecomeAnIncompleteReport(string header, bool asynchronous)
    {
        using var source = new MemoryStream(Fixture(header), false);
        var error = await Assert.ThrowsAsync<PdfException>(() => Inspect(source, asynchronous));
        Diagnostic(error, asynchronous, "MalformedInput", "PDF-002", null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceOwnershipAndPreCancellationAreExplicit(bool asynchronous)
    {
        using var source = new MemoryStream(Fixture(""), false);
        var options = new PdfOpenOptions { LeaveOpen = false };
        var result = asynchronous ? await PdfDocument.InspectStreamFeaturesAsync(source, options: options, cancellationToken: Token)
            : PdfDocument.InspectStreamFeatures(source, options: options, cancellationToken: Token);
        Assert.False(source.CanRead); Assert.Single(result.Streams);
        using var untouched = new MemoryStream(Fixture(""), false);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => {
            if (asynchronous) await PdfDocument.InspectStreamFeaturesAsync(untouched,
                options: new() { LeaveOpen = true }, cancellationToken: cancellation.Token);
            else PdfDocument.InspectStreamFeatures(untouched,
                options: new() { LeaveOpen = true }, cancellationToken: cancellation.Token);
        });
        Assert.True(untouched.CanRead); Assert.Equal(0, untouched.Position);
    }

    [Fact]
    public async Task AsyncInspectionNeverFallsBackToSynchronousSourceBytes()
    {
        await using var source = new AsyncInput(Fixture("/Filter /AMUnknown"));
        var result = await PdfDocument.InspectStreamFeaturesAsync(source,
            options: new() { LeaveOpen = true }, cancellationToken: Token);
        Assert.True(source.Reads > 0);
        Assert.Equal(PdfStreamFilterCapability.Undecoded, Assert.Single(Assert.Single(result.Streams).FilterStages).Capability);
    }

    private static Task<PdfStreamFeatureInspection> Inspect(Stream source, bool asynchronous,
        PdfStreamFeatureInspectionOptions? options = null)
        => asynchronous ? PdfDocument.InspectStreamFeaturesAsync(source, options, new() { LeaveOpen = true }, Token)
            : Task.FromResult(PdfDocument.InspectStreamFeatures(source, options, new() { LeaveOpen = true }, Token));

    private static void Diagnostic(PdfException error, bool asynchronous, string code, string feature, string? limit)
    {
        Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId); Assert.Equal(limit, error.LimitName);
        Assert.Equal(asynchronous ? "InspectStreamFeaturesAsync" : "InspectStreamFeatures", error.Operation);
    }

    private static void RejectMutation<T>(IReadOnlyList<T> values, T replacement)
    {
        if (values is IList<T> list) Assert.Throws<NotSupportedException>(() => list[0] = replacement);
    }

    private static byte[] Fixture(string header, string catalog = "", bool secondStream = false)
    {
        var objects = new List<string> {
            "<< /Type /Catalog /Pages 2 0 R " + catalog + " >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",
            "<< /Length 3 " + header + " >>\nstream\nXYZ\nendstream" };
        if (secondStream) objects.Add("<< /Length 0 >>\nstream\n\nendstream");
        using var output = new MemoryStream(); Text(output, "%PDF-1.7\n");
        var offsets = new long[objects.Count + 1];
        for (int i = 1; i < offsets.Length; i++)
        { offsets[i] = output.Position; Text(output, $"{i} 0 obj\n{objects[i - 1]}\nendobj\n"); }
        long xref = output.Position; Text(output, $"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) Text(output, offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Text(output, $"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static byte[] Incomplete()
    {
        // An xref-stream entry points Root at compressed object 6 in unknown-codec
        // object stream 7. Its ordinary stream header remains inspectable.
        using var output = new MemoryStream(); Text(output, "%PDF-1.7\n");
        long container = output.Position;
        const string catalog = "6 0 << /Type /Catalog /Pages 2 0 R >>";
        Text(output, $"7 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {Encoding.ASCII.GetByteCount(catalog)} /Filter /AMUnknown >>\nstream\n{catalog}\nendstream\nendobj\n");
        long xref = output.Position;
        var entries = new byte[36]; // /Index [0 1 6 3], four nine-byte rows.
        BinaryPrimitives.WriteUInt32BigEndian(entries.AsSpan(5, 4), 65535);
        entries[9] = 2; BinaryPrimitives.WriteUInt32BigEndian(entries.AsSpan(10, 4), 7);
        entries[18] = 1; BinaryPrimitives.WriteUInt32BigEndian(entries.AsSpan(19, 4), checked((uint)container));
        entries[27] = 1; BinaryPrimitives.WriteUInt32BigEndian(entries.AsSpan(28, 4), checked((uint)xref));
        Text(output, "8 0 obj\n<< /Type /XRef /Size 9 /Root 6 0 R /Index [0 1 6 3] /W [1 4 4] /Length 36 >>\nstream\n");
        output.Write(entries); Text(output, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static void Text(Stream output, string value) => output.Write(Encoding.ASCII.GetBytes(value));

    private sealed class AsyncInput : MemoryStream
    {
        private readonly byte[] data;

        internal AsyncInput(byte[] data) : base(data, writable: false) => this.data = data;

        internal int Reads;
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Sync read is forbidden.");
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Sync read is forbidden.");
        public override int ReadByte() => throw new InvalidOperationException("Sync read is forbidden.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Reads++; cancellationToken.ThrowIfCancellationRequested();
            int count = checked((int)Math.Min(Math.Min(buffer.Length, 7), Length - Position));
            data.AsSpan(checked((int)Position), count).CopyTo(buffer.Span); Position += count;
            return ValueTask.FromResult(count);
        }
    }
}
