using System.Security.Cryptography;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class FixtureOracleTests
{
    [Fact]
    public void PinnedBlankLetterFixtureHasOnePageWithLiteralLetterBox()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "blank-letter.pdf"));
        Assert.Equal("7DAF58905C774F187DC00774D1BBA81282B2F1C48CA1AABBEE8AAB1E9B8D459E",
            Convert.ToHexString(SHA256.HashData(bytes)));

        using var document = PdfPigDocument.Open(bytes);
        Assert.Equal(1, document.NumberOfPages);
        var box = document.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0d, box.Left);
        Assert.Equal(0d, box.Bottom);
        Assert.Equal(612d, box.Right);
        Assert.Equal(792d, box.Top);
    }
}
