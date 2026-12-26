namespace OpenNetPdf.Samples.Web;

internal static partial class RasterPathsSample
{
    internal static readonly string[] Recipes = ["combined", "fill-rules", "stroke-styles", "clip", "curves",
        "transforms", "nonzero-origin", "rotation", "transparent", "embedded-text", "thin-flat-fill", "degenerate-strokes"];
    internal static readonly string[] Controls = ["width-cap", "pixels-cap", "output-cap", "pre-cancel"];
    private const int SourceLimit = 262144;
    internal sealed record Result(PdfRenderedPage Page, object Description) : IDisposable
    {
        public void Dispose() => Page.Dispose();
    }

    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = SourceLimit, MaxPages = 1, MaxIndirectObjects = 128,
        MaxContentOperatorsPerPage = 1024, MaxContentBytesPerStream = 65536,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
        MaxLifetimeWork = 150000000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions(string recipe, string? control = null) => new() {
        Dpi = 96, AdditionalRotation = recipe == "rotation" ? 90 : 0,
        Background = recipe == "transparent" ? new(0, 0, 0, 0) : new(255, 255, 255, 255),
        Limits = new() {
            MaxWidth = control == "width-cap" ? 16 : 512, MaxHeight = 512,
            MaxPixels = control == "pixels-cap" ? 16 : 262144,
            MaxOutputBytes = control == "output-cap" ? 16 : 1048576,
            MaxAccountedStorageBytes = 67108864, MaxDecodedBytes = 16777216, MaxWork = 100000000,
            MaxCommands = 4096, MaxPathSegments = 16384, MaxGlyphs = 128, MaxGlyphPoints = 32768,
            MaxResourceDepth = 16, MaxGroupDepth = 8, MaxResourceInvocations = 256,
            MaxFunctionEvaluations = 4096, MaxDiagnostics = 32, MaxFontProgramBytes = 65536,
            Deadline = TimeSpan.FromSeconds(30)
        }
    };

    internal static async Task<byte[]> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        if (recipe is not ("combined" or "embedded-text")) return Native(recipe);
        using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
        using (var builder = PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxPages = 1, MaxFonts = 1, MaxIndirectObjects = 128, MaxContentCommandsPerPage = 512,
            MaxContentBytesPerStream = 65536, MaxAccountedStorageBytes = 16777216,
            MaxWorkPerOperation = 20000000, MaxLifetimeWork = 100000000, Deadline = TimeSpan.FromSeconds(30)
        })) {
            var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            var page = builder.AddPage(new(240, 180));
            page.SetFillRgb(.1m, .2m, .35m, token);
            page.DrawText(font, "PDF", 20, 135, 28, token);
            if (recipe == "combined") {
                page.SetFillRgb(.15m, .45m, .75m, token);
                page.MoveTo(20, 20, token); page.LineTo(210, 20, token);
                page.CurveTo(180, 100, 90, 120, 20, 70, token); page.ClosePath(token);
                page.Fill(PdfFillRule.EvenOdd, token);
                page.SaveGraphicsState(token); page.Transform(1, .1m, 0, 1, 5, 0, token);
                page.MoveTo(20, 110, token); page.LineTo(200, 110, token); page.Stroke(token);
                page.RestoreGraphicsState(token);
            }
            var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = SourceLimit, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
            else builder.Save(output, options, token);
        }
        return output.ToArray();
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(await Source(recipe, asynchronous, token).ConfigureAwait(false), false);
        var options = OpenOptions();
        var source = asynchronous ? await PdfDocument.OpenAsync(input, options, token).ConfigureAwait(false)
            : PdfDocument.Open(input, options, token);
        PdfRenderedPage? rendered = null;
        try {
            try {
                var renderOptions = RenderOptions(recipe);
                rendered = asynchronous ? await PdfRasterizer.RenderAsync(source, 0, renderOptions, token).ConfigureAwait(false)
                    : PdfRasterizer.Render(source, 0, renderOptions, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            return new(rendered, new {
                status = "Implemented — verification deferred", recipe, asynchronous,
                rendered.Width, rendered.Height, rendered.Stride, rendered.Dpi, rendered.SourcePageIndex,
                rendered.EffectiveRegion, rendered.EffectiveRotation, format = rendered.Format.ToString(), rendered.Report,
                sourceClosed = true,
                qualification = "Fixed source and actual owned pixels; no comparisons or executed rendering claim. Source closes before result pixel access. Unhinted embedded TrueType glyphs and admitted Gray/RGB paths only; unsupported visible content must fail. No image codec or PNG encoder is implied by the raw RGBA endpoint."
            });
        }
        catch { rendered?.Dispose(); throw; }
    }
}
