using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class DocumentInfoCompatibilityTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void DecodesLegacyTextAndRejectsUndefinedBytes()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "non-utf16.pdf"));
        using var source = new MemoryStream(bytes);
        using (var document = PdfDocument.Open(source, cancellationToken: Token))
            Assert.Equal("AB", document.GetDocumentInfo(Token)?.Title);
        int offset = bytes.AsSpan().IndexOf("4142"u8);
        "80A0"u8.CopyTo(bytes.AsSpan(offset));
        source.Position = 0;
        using (var document = PdfDocument.Open(source, cancellationToken: Token))
            Assert.Equal("•€", document.GetDocumentInfo(Token)?.Title);
        "7FAD"u8.CopyTo(bytes.AsSpan(offset));
        source.Position = 0;
        Assert.Equal("PDF-006", Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: Token)).FeatureId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PdfSharpStyleInfoSurvivesSaveAndRevision(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        const string date = "D:20261227030857+00'00'";
        var expected = new PdfDocumentInfo { Creator = "PDFsharp (test)", Producer = "PDFsharp", CreationDate = date };
        builder.SetDocumentInfo(expected, Token);
        using var output = new MemoryStream();
        if (asynchronous) await builder.SaveAsync(output, cancellationToken: Token);
        else builder.Save(output, cancellationToken: Token);
        var bytes = output.ToArray();
        Assert.Contains("/CreationDate <" + Convert.ToHexString(Encoding.ASCII.GetBytes(date)) + ">", Encoding.ASCII.GetString(bytes));
        await Check(bytes, expected);

        // Keep all object offsets fixed while substituting literal strings like PDFsharp's.
        Replace("Creator", @"(PDFsharp \(test\))");
        Replace("Producer", "(PDFsharp)");
        Replace("CreationDate", "(" + date + ")");
        await Check(bytes, expected);
        var changed = expected with { ModificationDate = "D:202701" };
        using var input = new MemoryStream(bytes);
        using var revised = new MemoryStream();
        var changes = new PdfRevisionChanges { ReplaceDocumentInfo = true, DocumentInfo = changed };
        if (asynchronous) await PdfRevisionWriter.SaveAsync(input, revised, changes, cancellationToken: Token);
        else PdfRevisionWriter.Save(input, revised, changes, cancellationToken: Token);
        await Check(revised.ToArray(), changed);

        void Replace(string key, string text)
        {
            var start = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes("/" + key + " <")) + key.Length + 2;
            var length = bytes.AsSpan(start).IndexOf((byte)'>') + 1;
            Assert.True(length >= text.Length);
            Encoding.ASCII.GetBytes(text.PadRight(length)).CopyTo(bytes, start);
        }

        async Task Check(byte[] data, PdfDocumentInfo info)
        {
            using var source = new MemoryStream(data);
            await using var document = asynchronous ? await PdfDocument.OpenAsync(source, cancellationToken: Token)
                : PdfDocument.Open(source, cancellationToken: Token);
            Assert.Equal(2, document.PageCount);
            Assert.Equal(info, document.GetDocumentInfo(Token));
        }
    }

    [Fact]
    public void InvalidOrOverBudgetDateDoesNotReplacePriorInfo()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxDocumentInfoBytes = 12 });
        builder.AddPage(new(612, 792));
        var original = new PdfDocumentInfo { CreationDate = "D:2026" };
        builder.SetDocumentInfo(original, Token);
        Assert.Equal("info", Assert.Throws<ArgumentException>(() =>
            builder.SetDocumentInfo(original with { ModificationDate = "D:202613" }, Token)).ParamName);
        Assert.Equal("MaxDocumentInfoBytes", Assert.Throws<PdfException>(() =>
            builder.SetDocumentInfo(original with { ModificationDate = "D:202601" }, Token)).LimitName);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: Token);
        output.Position = 0;
        using var document = PdfDocument.Open(output, cancellationToken: Token);
        Assert.Equal(original, document.GetDocumentInfo(Token));
    }
}
