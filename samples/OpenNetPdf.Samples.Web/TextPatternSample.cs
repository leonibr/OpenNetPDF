namespace OpenNetPdf.Samples.Web;

internal static class TextPatternSample
{
    internal sealed record Recipe(string Id, string Source, string Pattern);
    internal static readonly Recipe[] Recipes = [
        new("longest", "pattern-source", "a|aa"), new("nullable", "pattern-source", "a*"),
        new("absolute", "pattern-source", "^aa|中文$"), new("scalars", "pattern-source", @"\x{1F600}|مرحبا|中文"),
        new("classes", "pattern-source", @"[A-Z]+|\d+"), new("combining", "pattern-source", "A"),
        new("actual-text", "actual-text", "."), new("forms", "forms", "NESTED") ];
    internal static readonly string[] Controls = ["lookaround", "backreference", "lazy", "property", "malformed", "work-cap", "state-cap", "depth-cap", "match-cap", "pattern-cap"];

    private static PdfTextPatternOptions Options(string? control = null) => new()
    {
        MaxPatternCodeUnits = control == "pattern-cap" ? 1 : 512, MaxPatternDepth = control == "depth-cap" ? 1 : 16,
        MaxAutomatonStates = control == "state-cap" ? 1 : 2048,
        MaxTextCodeUnits = 8192, MaxGlyphs = 4096, MaxMatches = control == "match-cap" ? 1 : 512,
        MaxWork = control == "work-cap" ? 1 : 5_000_000,
        MaxAccountedStorageBytes = 8_388_608, Deadline = TimeSpan.FromSeconds(20)
    };

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        var selected = Recipes.Single(item => item.Id == recipe);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await TextLayoutProvenanceSample.Extract(selected.Source, asynchronous, token).ConfigureAwait(false);
        var result = source.Text.FindPattern(selected.Pattern, Options(), token);
        token.ThrowIfCancellationRequested();
        return new { status = "Implemented — verification deferred",
            recipe, asynchronous, result,
            note = "Source closes before pure matching. Offsets are original UTF16 units, scanner consumes Unicode scalars. Leftmost-longest nonoverlap and zero-length progress are selected semantics, not a measured compatibility claim. Quads retain extraction coordinates; partial-fragment flags do not expand matches." };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        string pattern = control switch
        {
            "lookaround" => "(?=a)", "backreference" => @"(a)\1", "lazy" => "a*?", "property" => @"\p{L}",
            "malformed" => "[a-]", "work-cap" => "(a|aa)*b", "state-cap" or "pattern-cap" => "ab",
            "match-cap" => "a", _ => "((a))"
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await TextLayoutProvenanceSample.Extract("pattern-source", asynchronous, token).ConfigureAwait(false);
        var limit = control switch { "work-cap" => "MaxWork", "state-cap" => "MaxAutomatonStates", "depth-cap" => "MaxPatternDepth",
            "match-cap" => "MaxMatches", "pattern-cap" => "MaxPatternCodeUnits", _ => null };
        bool refused = false; object? diagnostic = null;
        try { _ = source.Text.FindPattern(pattern, Options(control), token); }
        catch (ArgumentException error) when (control == "malformed" && error.GetType() == typeof(ArgumentException) && error.ParamName == "pattern")
        { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
        catch (PdfException error) when (error.Operation == "FindPattern" &&
            ((limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit) ||
             (limit is null && control != "malformed" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-031" && error.LimitName is null)))
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The selected pattern refusal unexpectedly succeeded.");
        return new { control, pattern, asynchronous, refused, diagnostic,
            note = "Unexecuted consumer. Source setup is outside the narrow catch; unexpected success, unrelated errors and cancellation propagate." };
    }
}
