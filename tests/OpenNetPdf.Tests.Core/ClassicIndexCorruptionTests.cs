using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class ClassicIndexCorruptionTests
{
    [Theory]
    [InlineData("overlapping-subsections")]
    [InlineData("subsection-range-overflow")]
    [InlineData("invalid-entry-separator")]
    [InlineData("incomplete-subsection")]
    [InlineData("size-thirty-one")]
    [InlineData("size-thirty-three")]
    [InlineData("missing-root")]
    [InlineData("incomplete-pages-body")]
    [InlineData("truncated-trailer")]
    [InlineData("missing-eof")]
    public void CorruptedClassicStructureIsMalformedAtOpen(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, source.Length - 1);
    }
}
