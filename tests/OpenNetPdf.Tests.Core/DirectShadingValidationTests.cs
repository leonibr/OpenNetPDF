using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class DirectShadingValidationTests
{
    [Fact]
    public async Task DeferringGeometryDoesNotChangeValidPdfBytes()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(await Render(false), await Render(true));

        async Task<byte[]> Render(bool defer)
        {
            using var builder = PdfDocumentBuilder.Create(new() { DeferDirectShadingGeometryValidation = defer });
            var page = builder.AddPage(new(612, 792));
            page.PaintShading(AddGradient(builder, token), token);
            page.MoveTo(0, 0, token);
            page.LineTo(100, 100, token);
            page.Stroke(token);
            using var output = new MemoryStream();
            await builder.SaveAsync(output, cancellationToken: token);
            return output.ToArray();
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task InvalidComposedGeometryIsRejectedBeforeOutput(bool asyncSave, bool masked)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new() { DeferDirectShadingGeometryValidation = true });
        var page = builder.AddPage(new(612, 792));
        PaintGradient(builder, page, masked, token);
        page.SaveGraphicsState(token);
        page.Transform(1_000, 0, 0, 1_000, 0, 0, token);
        page.MoveTo(2_000, 0, token);
        page.LineTo(0, 0, token);
        page.Stroke(token);
        page.RestoreGraphicsState(token);

        using var output = new MemoryStream();
        if (asyncSave)
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => builder.SaveAsync(output, cancellationToken: token));
        else
            Assert.Throws<ArgumentOutOfRangeException>(() => builder.Save(output, cancellationToken: token));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void DefaultChecksDrawingGeometryAtAppend()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new(612, 792));
        page.PaintShading(AddGradient(builder, token), token);
        page.Transform(1_000, 0, 0, 1_000, 0, 0, token);

        Assert.Throws<ArgumentOutOfRangeException>(() => page.MoveTo(2_000, 0, token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LargePathAfterShadingFitsBoundedWork(bool masked)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new()
        {
            DeferDirectShadingGeometryValidation = true,
            MaxLifetimeWork = 2_000_000
        });
        var page = builder.AddPage(new(612, 792));
        PaintGradient(builder, page, masked, token);
        page.MoveTo(0, 0, token);
        for (int index = 0; index < 3_000; index++)
            page.LineTo(index % 612, index % 792, token);
        page.Stroke(token);

        using var output = new MemoryStream();
        var saved = await builder.SaveAsync(output, cancellationToken: token);
        Assert.Equal(1, saved.PageCount);
        Assert.True(output.Length > 10_000);
    }

    [Fact]
    public void ShadingInvocationLimitStillAppliesDuringDrawing()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new()
        {
            DeferDirectShadingGeometryValidation = true,
            MaxPatternInvocations = 1
        });
        var page = builder.AddPage(new(612, 792));
        var gradient = AddGradient(builder, token);
        page.PaintShading(gradient, token);

        Assert.Throws<PdfException>(() => page.PaintShading(gradient, token));
    }

    private static void PaintGradient(PdfDocumentBuilder builder, PdfPageBuilder page, bool masked, CancellationToken token)
    {
        var gradient = AddGradient(builder, token);
        if (masked)
        {
            var maskSource = builder.BeginTransparencyGroup(new(), token);
            maskSource.PaintShading(gradient, token);
            var mask = builder.AddSoftMask(maskSource.Complete(token),
                new() { Kind = PdfSoftMaskKind.Luminosity }, token);
            var group = builder.BeginTransparencyGroup(new(), token);
            group.SetTransparency(new() { SoftMask = mask }, token);
            group.PaintShading(gradient, token);
            page.DrawTransparencyGroup(group.Complete(token), 1, 0, 0, 1, 0, 0, token);
        }
        else
        {
            page.PaintShading(gradient, token);
        }
    }

    private static PdfShading AddGradient(PdfDocumentBuilder builder, CancellationToken token) =>
        builder.AddAxialGradient(new(), new decimal[] { 0, 0, 100, 100 },
            new PdfGradientStop[] { new(0, new decimal[] { 0, 0, 0 }), new(1, new decimal[] { 1, 0.5m, 0 }) },
            cancellationToken: token);
}
