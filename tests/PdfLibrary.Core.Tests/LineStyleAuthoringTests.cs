using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class LineStyleAuthoringTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordsOwnedDashPatternAndScopedStrokeState(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(PdfPageSize.Letter);
        decimal[] pattern = [4, 2];
        page.SaveGraphicsState(token);
        page.SetLineWidth(2.5m, token);
        page.SetLineCap(PdfLineCap.Round, token);
        page.SetLineJoin(PdfLineJoin.Bevel, token);
        page.SetLineDash(pattern, 1, token);
        pattern[0] = 99;
        page.MoveTo(10, 20, token);
        page.LineTo(100, 20, token);
        page.Stroke(token);
        page.SetLineDash([], cancellationToken: token);
        page.RestoreGraphicsState(token);

        using var output = new MemoryStream();
        if (asynchronous) await builder.SaveAsync(output, cancellationToken: token);
        else builder.Save(output, cancellationToken: token);
        var pdf = Encoding.Latin1.GetString(output.ToArray());
        Assert.Contains("q\n2.5 w\n1 J\n2 j\n[4 2 ] 1 d\n10 20 m\n100 20 l\nS\n[] 0 d\nQ", pdf);
    }

    [Fact]
    public async Task InvalidStrokeSettingsDoNotAddCommands()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(PdfPageSize.Letter);
        using var before = new MemoryStream();
        await builder.SaveAsync(before, cancellationToken: token);

        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetLineWidth(-1, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetLineCap((PdfLineCap)7, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetLineJoin((PdfLineJoin)(-1), token));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetLineDash([1, -2], cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetLineDash([1], -1, token));
        Assert.Throws<ArgumentException>(() => page.SetLineDash([0, 0], cancellationToken: token));

        using var after = new MemoryStream();
        await builder.SaveAsync(after, cancellationToken: token);
        Assert.Equal(before.ToArray(), after.ToArray());
    }
}
