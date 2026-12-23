// Closed historical schema2 entrypoint; captured producer proofs remain independent.
internal static class FlateSummary
{
    internal static int Run(string destination) => CapturedSummary.Run(destination, ascii: false);
}
