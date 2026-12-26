namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    internal static readonly string[] LineBreakPresets = ["line-break-mixed", "line-break-japanese", "line-break-crlf"];

    private static Recipe SelectLineBreak(string preset)
    {
        if (preset == "line-break-mixed")
        {
            var mixed = Mixed("mixed-bidi");
            // A caller selects a space after a complete Latin word, not an Arabic
            // joining boundary or an internal ligature. Mandatory CRLF remains intact.
            return mixed with { Ends = [mixed.Text.IndexOf(' ') + 1, .. mixed.Ends] };
        }
        if (preset == "line-break-japanese")
        {
            const string text = "日本語 こんにちは\r\nカタカナ";
            return new(text, [new(0, text.Length, "japanese", PdfParagraphTextProfile.Japanese)],
                PdfParagraphBaseDirection.LeftToRight, [4, text.IndexOf('\n') + 1, text.Length]);
        }
        if (preset == "line-break-crlf")
        {
            const string text = "office 123\r\nNext 456\r\n";
            return new(text, [new(0, text.Length, "latin", PdfParagraphTextProfile.Latin)],
                PdfParagraphBaseDirection.LeftToRight, [7, text.IndexOf('\n') + 1, text.Length]);
        }
        throw new ArgumentOutOfRangeException(nameof(preset));
    }

    internal static string LineBreakPreview(string preset) => Display(SelectLineBreak(preset).Text);

    internal static async Task<Result> RunLineBreaks(string preset, bool asynchronous, CancellationToken token)
    {
        var recipe = SelectLineBreak(preset);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        request.CancelAfter(TimeSpan.FromSeconds(180)); token = request.Token;
        using var builder = Builder(false);
        // Detached immutable opportunities are candidates, not a wrapping algorithm
        // and not authority to cut a grapheme, joining context or shaped cluster.
        var opportunities = builder.GetParagraphLineBreaks(recipe.Text, token)
            .Select(item => new { item.Utf16Offset, item.Mandatory }).ToArray();
        var fonts = new Dictionary<string, PdfFont>(StringComparer.Ordinal);
        foreach (var segment in recipe.Spans)
            if (!fonts.ContainsKey(segment.Font))
                fonts.Add(segment.Font, await Register(builder, segment.Font, asynchronous, token).ConfigureAwait(false));
        var spans = recipe.Spans.Select(s => new PdfParagraphFontSpan
        { Utf16Start = s.Start, Utf16Length = s.Length, Font = fonts[s.Font], Profile = s.Profile }).ToArray();
        object snapshot;
        using (var paragraph = builder.ShapeParagraph(recipe.Text, spans,
            RemainingParagraphOptions(recipe.Ends), token))
        {
            snapshot = ParagraphSnapshot(builder, paragraph, fonts, 18, 34, token);
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawShapedParagraph(paragraph, 40, 700, 18, 34, token);
            page.DrawShapedParagraph(paragraph, 40, 450, 18, 34, token);
        }
        var journey = await CopyParagraphJourney(builder, recipe.Text, false, asynchronous, token).ConfigureAwait(false);
        return new(journey.Pdf, new { status = Status, preset, asynchronous,
            unicodeVersion = "17.0.0", lineBreakRules = "UAX14 revision55 default rules", embedding = "Explicit Subset",
            logicalTextEscaped = Display(recipe.Text), opportunities, chosenExplicitLineEnds = recipe.Ends,
            explicitLines = recipe.Ends.Select((end, index) => new { utf16Start = index == 0 ? 0 : recipe.Ends[index - 1],
                utf16End = end, textEscaped = Display(recipe.Text[(index == 0 ? 0 : recipe.Ends[index - 1])..end]) }).ToArray(),
            trailingSeparatorProducesEmptyFinalLine = recipe.Text.EndsWith("\r\n", StringComparison.Ordinal),
            snapshot, journey.OriginalRead, journey.Recovered, journey.FirstSaveBytes, journey.RepeatedSaveBytes,
            outputBytes = journey.Pdf.Length, pageCount = 2, limits = Limits(),
            limitation = "Explicit fixed endpoints only. CRLF is indivisible; mandatory separators and exact original logical text survive. No automatic wrapping, dictionary/locale tailoring, trimming or inserted hyphen; shaping separately validates cluster/context boundaries. Conformance/render/performance checks remain deferred." }, false);
    }
}
