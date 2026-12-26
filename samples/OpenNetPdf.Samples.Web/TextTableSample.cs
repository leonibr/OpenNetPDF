using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class TextTableSample
{
    internal static readonly string[] Recipes = ["table-grid", "table-missing", "table-prose", "table-reversed-source", "geometry-0", "unlocated", "language"];
    internal sealed record Result(object Description, string? Csv);

    private static PdfTableAnalysisOptions Options(bool lowWork = false) => new()
    {
        MaxTables = 16, MaxRows = 128, MaxColumns = 16, MaxCells = 1024, MaxIssues = 1024,
        MaxWork = lowWork ? 1 : 5_000_000, MaxAccountedStorageBytes = 8_388_608,
        Deadline = TimeSpan.FromSeconds(20)
    };

    internal static async Task<Result> Run(string recipe, bool asynchronous, bool display, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await TextLayoutProvenanceSample.Extract(recipe, asynchronous, token).ConfigureAwait(false);
        var layout = source.Text.AnalyzeLayout(TextLayoutProvenanceSample.Options(display, source.Page,
            stage: PdfTextLayoutStage.Lines), token);
        var analysis = layout.AnalyzeTables(Options(), token);
        var csv = analysis.Tables.Count == 0 ? null : Csv(analysis.Tables[0], token);
        token.ThrowIfCancellationRequested();
        return new(new { status = "Implemented — verification deferred",
            recipe, asynchronous, analysis,
            note = "Source owners close before Lines/table analysis. Candidates and empty cells are heuristic alignment evidence; source-adjacent prose can be a false positive. CSV contains the first candidate's exact cells in geometric row/column order, not recovered spreadsheet semantics." }, csv);
    }

    private static string Csv(PdfTableCandidate table, CancellationToken token)
    {
        const int maxCharacters = 131_072;
        var output = new StringBuilder();
        void Add(char character)
        {
            token.ThrowIfCancellationRequested();
            if (output.Length == maxCharacters) throw new InvalidOperationException("The fixed CSV response exceeded its character bound.");
            output.Append(character);
        }
        for (int row = 0; row < table.RowCount; row++)
        {
            for (int column = 0; column < table.ColumnCount; column++)
            {
                if (column != 0) Add(',');
                Add('"');
                foreach (char character in table.Cells[checked(row * table.ColumnCount + column)].Text)
                { if (character == '"') Add('"'); Add(character); }
                Add('"');
            }
            Add('\r'); Add('\n');
        }
        return output.ToString();
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (control is not ("work-cap" or "lower-stage")) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await TextLayoutProvenanceSample.Extract("table-grid", asynchronous, token).ConfigureAwait(false);
        var stage = control == "lower-stage" ? PdfTextLayoutStage.Fragments : PdfTextLayoutStage.Lines;
        var layout = source.Text.AnalyzeLayout(TextLayoutProvenanceSample.Options(false, source.Page, stage: stage), token);
        bool refused = false; object? diagnostic = null;
        try { _ = layout.AnalyzeTables(Options(control == "work-cap"), token); }
        catch (PdfException error) when (error.Operation == "AnalyzeTables" &&
            ((control == "work-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxWork") ||
             (control == "lower-stage" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-031" && error.LimitName is null)))
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The table refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused, diagnostic, note = "Unexecuted consumer; setup outside catch. Unrelated errors/cancellation propagate." };
    }
}
