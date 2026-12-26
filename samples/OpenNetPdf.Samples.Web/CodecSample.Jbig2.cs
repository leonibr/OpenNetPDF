namespace OpenNetPdf.Samples.Web;

internal static partial class CodecSample
{
    private static string[] Jbig2Presets(string recipe) => recipe switch
    {
        "jbig2-arithmetic" => ["generic-0", "generic-1", "generic-2", "generic-3", "refinement-0", "refinement-1"],
        "jbig2-text" => ["arithmetic", "huffman", "retained-context"],
        "jbig2-halftone" => ["grid", "skip"],
        _ => []
    };

    private static async Task<PdfImage> RegisterJbig2Recipe(PdfDocumentBuilder builder,
        string recipe, string preset, bool asynchronous, CancellationToken token)
    {
        // Enumerate complete logical names before opening any resource. No caller
        // input is used as a file path, URI or request-time fixture generator.
        var names = (recipe, preset) switch
        {
            ("jbig2-arithmetic", "generic-0") => ("generic-template-0.bin", (string?)null),
            ("jbig2-arithmetic", "generic-1") => ("generic-template-1.bin", (string?)null),
            ("jbig2-arithmetic", "generic-2") => ("generic-template-2.bin", (string?)null),
            ("jbig2-arithmetic", "generic-3") => ("generic-template-3.bin", (string?)null),
            ("jbig2-arithmetic", "refinement-0") => ("refinement-template-0.bin", (string?)null),
            ("jbig2-arithmetic", "refinement-1") => ("refinement-template-1.bin", (string?)null),
            ("jbig2-text", "arithmetic") => ("text-arithmetic.bin", "text-arithmetic-globals.bin"),
            ("jbig2-text", "huffman") => ("text-huffman.bin", "text-huffman-globals.bin"),
            ("jbig2-text", "retained-context") => ("text-retained.bin", "text-retained-globals.bin"),
            ("jbig2-halftone", "grid") => ("halftone-grid.bin", (string?)null),
            ("jbig2-halftone", "skip") => ("halftone-skip.bin", (string?)null),
            _ => throw new ArgumentOutOfRangeException(nameof(preset))
        };
        using var input = Resource("sample-jbig2/" + names.Item1);
        using var globals = names.Item2 is { } globalName ? Resource("sample-jbig2/" + globalName) : null;
        var options = new PdfAdvancedImageOptions { LeaveOpen = true };
        return asynchronous
            ? await builder.AddJbig2Async(input, globals, options, token).ConfigureAwait(false)
            : builder.AddJbig2(input, globals, options, token);
    }
}
