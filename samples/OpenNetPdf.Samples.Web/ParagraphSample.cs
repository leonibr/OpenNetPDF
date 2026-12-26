using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web;

internal static class ParagraphSample
{
    internal const int OutputLimit = 1_048_576;
    internal static readonly string[] Presets = ["short", "wrap", "multipage", "hardline", "empty", "overwide"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;

    internal static async Task<object> Describe(string preset, PdfFontEmbeddingMode mode, CancellationToken token, bool quota = false)
    {
        using var builder = Builder();
        var font = await Font(builder, mode, token).ConfigureAwait(false);
        using var plan = PdfParagraphLayout.Plan(builder, Paragraphs(preset, font), Options(quota), token);
        var lines = new object[plan.Lines.Count];
        for (var i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var l = plan.Lines[i];
            lines[i] = new { l.ParagraphIndex, l.HardLineIndex, l.PageIndex, l.InputOffset, l.InputLength,
                l.Text, l.X, l.BaselineY, l.Advance, l.LineHeight, l.Style.FontSize };
        }
        var normalized = new string[plan.NormalizedParagraphs.Count];
        for (var i = 0; i < normalized.Length; i++) { token.ThrowIfCancellationRequested(); normalized[i] = plan.NormalizedParagraphs[i]; }
        token.ThrowIfCancellationRequested();
        return new { verification = "deferred", preset, embedding = mode.ToString(), plan.PageCount,
            normalizedParagraphs = normalized, lines, emittedText = "Each nonempty line is one DrawText call in this sequence; extraction does not restore discarded whitespace." };
    }

    internal static async Task<byte[]> Download(string preset, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        byte[] response;
        // The fixed slab and detached response may overlap: at most two 1 MiB output buffers.
        using (var output = new MemoryStream(new byte[OutputLimit], writable: true))
        {
            output.SetLength(0);
            using (var builder = Builder())
            {
                var font = await Font(builder, mode, token).ConfigureAwait(false);
                using var plan = PdfParagraphLayout.Plan(builder, Paragraphs(preset, font), Options(), token);
                PdfParagraphLayout.Emit(plan, token);
                await builder.SaveAsync(output, new PdfSaveOptions { MaxOutputBytes = OutputLimit, LeaveOpen = true }, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested(); response = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return response;
    }

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    { MaxPages = 16, MaxFonts = 1, MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 16384,
        MaxContentCommandsPerPage = 1024, MaxIndirectObjects = 256, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 100_000_000,
        MaxContentBytesPerStream = 1_048_576, MaxLifetimeContentBytes = 4_194_304 });

    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        using var stream = typeof(ParagraphSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed sample font is missing.");
        return await builder.EmbedTrueTypeFontAsync(stream, new PdfFontOptions
        { LeaveOpen = true, MaxInputBytes = 65536, MaxTables = 32, MaxGlyphs = 512,
            EmbeddingMode = mode, MaxSubsetBytes = 65536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096 }, token).ConfigureAwait(false);
    }
    private static PdfParagraphLayoutOptions Options(bool quota = false) => new()
    {
        PageSize = new(360, 240), MarginLeft = 24, MarginRight = 24, MarginTop = 24, MarginBottom = 24,
        MaxInputCodeUnits = 16384, MaxParagraphs = 32, MaxLines = quota ? 1 : 1024,
        MaxPages = 16, MaxLayoutAttempts = 2048, MaxWork = 2_000_000, MaxAccountedStorageBytes = 8_388_608
    };
    private static IReadOnlyList<PdfParagraph> Paragraphs(string preset, PdfFont font)
    {
        var style = new PdfParagraphStyle { Font = font, FontSize = 12, LineHeight = 18, SpaceBefore = 8, SpaceAfter = 6 };
        var text = preset switch
        {
            "short" => "A small paragraph with an explicit font.",
            "wrap" => "Whole words wrap greedily into a bounded content box.   Repeated spaces collapse and line edges are trimmed. The original input range can include spaces that are not painted.",
            "multipage" => "This paragraph continues across pages. Whole line boxes fit inside the margins, and exact bottom equality fits without an extra blank page. Paragraph spacing is applied once.",
            "hardline" => "  First   hard line.\r\n\r\nSecond hard line.\rFinal line.\n",
            "empty" => "",
            "overwide" => new string('W', 100),
            _ => throw new ArgumentException("Choose a fixed paragraph preset.", nameof(preset))
        };
        var result = new PdfParagraph[preset == "multipage" ? 12 : 1];
        for (var i = 0; i < result.Length; i++) result[i] = new(text, style);
        return result;
    }
}
