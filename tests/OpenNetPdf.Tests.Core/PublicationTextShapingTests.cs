using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class PublicationTextShapingTests
{
    [Fact]
    public void LatinShapingAcceptsPublicationPunctuationAndUnkernedAdvancesAgree()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new() { MaxWorkPerOperation = 30_000_000 });
        using var program = OpenTestFont();
        var font = builder.EmbedOpenTypeFont(program, cancellationToken: token);
        const string text = "“Café” — €";
        var widths = builder.MeasureUnicodeGlyphs(font, text.Select(glyph => (int)glyph).ToArray(), token);
        Assert.All(widths, width => Assert.True(width.HasValue && width > 0));
        Assert.Null(Assert.Single(builder.MeasureUnicodeGlyphs(font, [0x10FFFF], token)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.MeasureUnicodeGlyphs(font, [0xD800], token));

        using var shaped = builder.ShapeText(font, text, new()
        {
            Script = PdfShapingScript.Latin, Direction = PdfShapingDirection.LeftToRight,
            Kerning = false, StandardLigatures = false
        }, token);
        Assert.Equal(text, shaped.LogicalText);
        Assert.Equal(text.Length, shaped.Glyphs.Count);
        Assert.InRange(Math.Abs(builder.MeasureShapedText(shaped, 1000, token).Advance - widths.Sum()!.Value), 0, .00001m);
    }

    [Fact]
    public void LatinParagraphShapesTheSamePublicationCharacters()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new() { MaxWorkPerOperation = 30_000_000 });
        using var program = OpenTestFont();
        var font = builder.EmbedOpenTypeFont(program, cancellationToken: token);
        const string text = "“Café” — €";
        using var paragraph = builder.ShapeParagraph(text,
            [new() { Font = font, Utf16Start = 0, Utf16Length = text.Length, Profile = PdfParagraphTextProfile.Latin }],
            cancellationToken: token);

        Assert.Equal(text, paragraph.LogicalText);
        Assert.Equal(text.Length, paragraph.Glyphs.Count);
        Assert.Single(paragraph.Lines);
    }

    private static FileStream OpenTestFont()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("The repository fixture root is missing.");
        return File.OpenRead(Path.Combine(root.FullName, "samples", "OpenNetPdf.Samples.Web", "Fixtures", "I28", "AMSerif-Regular.ttf"));
    }
}
