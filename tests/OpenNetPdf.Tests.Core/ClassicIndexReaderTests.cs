using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class ClassicIndexReaderTests
{
    [Theory]
    [InlineData("negative-startxref")]
    [InlineData("end-startxref")]
    public void OutOfRangeStartxrefRejectsWithoutUnsafeSourceAccess(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var source = new GuardedSource(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.False(source.UnsafeRequest);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, bytes.LongLength - 1);
    }

    private sealed class GuardedSource(byte[] bytes) : MemoryStream(bytes)
    {
        public bool UnsafeRequest { get; private set; }
        public override long Seek(long offset, SeekOrigin origin)
        {
            var target = checked(offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? Position : Length));
            if (target < 0 || target >= Length)
            {
                UnsafeRequest = true;
                throw new IOException("Unsafe source seek requested.");
            }
            return base.Seek(offset, origin);
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count > 0 && Position >= Length)
            {
                UnsafeRequest = true;
                throw new IOException("Unsafe source read requested.");
            }
            return base.Read(buffer, offset, count);
        }
    }

    [Theory]
    [InlineData("wrong-startxref")]
    [InlineData("inside-pages-offset")]
    [InlineData("pages-header-number")]
    [InlineData("pages-reference-generation")]
    [InlineData("pages-entry-free")]
    [InlineData("pages-reference-missing")]
    [InlineData("zero-generation")]
    public void InvalidClassicIndexIsMalformedAtOpen(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, source.Length - 1);
    }

    [Fact]
    public void SparseNonzeroGenerationsAndHighestFreeEntryOpenLiteralLetter()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sparse-generations.pdf"));
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        var box = Assert.IsType<UglyToad.PdfPig.Tokens.ArrayToken>(oracle.GetPage(1).Dictionary.Data["MediaBox"]);
        Assert.Equal(4, box.Data.Count);
        Assert.Equal(0d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[0]).Data);
        Assert.Equal(0d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[1]).Data);
        Assert.Equal(612d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[2]).Data);
        Assert.Equal(792d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[3]).Data);
    }
}
