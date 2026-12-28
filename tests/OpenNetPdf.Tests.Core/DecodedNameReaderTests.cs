using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class DecodedNameReaderTests
{
    [Fact]
    public void DuplicateEscapedTypeAliasIsMalformedAtOpen()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "duplicate-type-alias.pdf"));
        Assert.Equal(363, bytes.Length);
        Assert.Equal("EC7E2423B5004835443AC87E6A2F12B6297CCD5CB4708C36CC851409161A1A4D",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        // Contract guarantees a safe known offset, not a specific lexer cursor.
        Assert.NotNull(error.SourceOffset);
        Assert.InRange(error.SourceOffset.Value, 0, bytes.LongLength - 1);
    }

    [Fact]
    public void EscapedTypeKeyOpensWithLiteralLetterGeometry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "escaped-type.pdf"));
        Assert.Equal(348, bytes.Length);
        Assert.Equal("9C56F4953E36829F3F19DC3BEB49DFABD85D3BDDDC74638F3BC1BC4267814286",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        var box = oracle.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0d, box.Left);
        Assert.Equal(0d, box.Bottom);
        Assert.Equal(612d, box.Right);
        Assert.Equal(792d, box.Top);
    }
}
