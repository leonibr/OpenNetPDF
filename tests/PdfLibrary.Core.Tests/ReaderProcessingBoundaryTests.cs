using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class ReaderProcessingBoundaryTests
{
    public static TheoryData<string, long> RealRoundingCases => new()
    {
        { "1.00000000000000011102230246251565404236316680908203125" + new string('0', 1100), 0x3FF0000000000000L },
        { "1.00000000000000011102230246251565404236316680908203125" + new string('0', 1100) + "1", 0x3FF0000000000001L },
        { "0.125" + new string('0', 1100) + "1", 0x3FC0000000000000L },
        { "-0." + new string('0', 1100), long.MinValue },
        { "-0." + new string('0', 1100) + "1", long.MinValue },
        { new string('0', 1100) + "1.25", 0x3FF4000000000000L }
    };

    [Theory]
    [MemberData(nameof(RealRoundingCases))]
    public void LongRealNumbersPreserveLiteralBinary64Bits(string number, long expectedBits)
    {
        using var source = NumericFixture(number);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var box = document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox;
        Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(box.Left));
    }

    [Theory]
    [InlineData("1.0e0")]
    [InlineData("overflow")]
    public void InvalidRealNumbersRemainMalformed(string number)
    {
        if (number == "overflow") number = new string('9', 400) + ".0";
        using var source = NumericFixture(number);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    private static MemoryStream NumericFixture(string number)
    {
        var original = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf"));
        // Only object 3 grows: objects 9/58/115 remain literal, xref203 moves by n-1.
        var xref = 202 + number.Length;
        var fixture = original.Replace("/MediaBox [0 0 612 792]", $"/MediaBox [{number} 0 612 792]", StringComparison.Ordinal)
            .Replace("startxref\n203\n", $"startxref\n{xref.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n", StringComparison.Ordinal);
        var bytes = Encoding.ASCII.GetBytes(fixture);
        Assert.Equal("xref", Encoding.ASCII.GetString(bytes, xref, 4));
        return new MemoryStream(bytes);
    }

    [Fact]
    public void LongLeadingZeroIntegerRetainsLetterGeometry()
    {
        // Adding 2048 zeros in object 3 moves only xref and following syntax.
        var original = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf"));
        var fixture = original.Replace("612", new string('0', 2048) + "612", StringComparison.Ordinal)
            .Replace("startxref\n203\n", "startxref\n2251\n", StringComparison.Ordinal);
        var bytes = Encoding.ASCII.GetBytes(fixture);
        Assert.Equal(2395, bytes.Length);
        Assert.Equal("xref", Encoding.ASCII.GetString(bytes, 2251, 4));
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void CancellationAtLongNameBoundaryPreservesCallerToken()
    {
        // Self-authored literal layout: objects 9,16408,16465; xref 16553.
        var fixture = "%PDF-1.7\n1 0 obj\n<< /Type /" + new string('a', 16354) +
            "#GG /Pages 2 0 R >>\nendobj\n" +
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>\nendobj\n" +
            "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000016408 00000 n \n0000016465 00000 n \n" +
            "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n16553\n%%EOF\n";
        var bytes = Encoding.ASCII.GetBytes(fixture);
        Assert.Equal(16698, bytes.Length);
        Assert.Equal((byte)' ', bytes[16384]);
        Assert.Equal("133EE897527D928E53192F898EF05EEE328EE45651B6B2F967A615CAC4F2D60D",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var source = new BoundarySource(bytes, cancellation);
        var error = Record.Exception(() => PdfDocument.Open(source, cancellationToken: cancellation.Token));
        TestContext.Current.TestOutputHelper!.WriteLine(string.Join("; ", source.Trace));
        Assert.True(source.Cancelled, string.Join("; ", source.Trace));
        Assert.IsType<OperationCanceledException>(error);
        Assert.Equal(cancellation.Token, ((OperationCanceledException)error!).CancellationToken);
    }

    private sealed class BoundarySource(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        private long lastSeek = -1;
        private bool tailVisited;
        private bool returnedToBody;
        public bool Cancelled { get; private set; }
        public List<string> Trace { get; } = [];
        public override long Seek(long offset, SeekOrigin origin)
        {
            var position = base.Seek(offset, origin);
            if (position == 16384) tailVisited = true;
            if (position == 0 && tailVisited) returnedToBody = true;
            lastSeek = position;
            Trace.Add($"Seek {position}");
            return position;
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var start = Position;
            var read = base.Read(buffer, offset, count);
            Trace.Add($"Read {start}+{read}");
            return read;
        }
        public override long Length
        {
            get
            {
                var length = base.Length;
                // The independently located delimiter starts this final source block.
                // Cancellation occurs in a stable property query, not inside Read.
                if (!Cancelled && returnedToBody && lastSeek == 16384 && Position == length)
                {
                    Cancelled = true;
                    Trace.Add($"Length/cancel {Position}");
                    cancellation.Cancel();
                }
                return length;
            }
        }
    }
}
