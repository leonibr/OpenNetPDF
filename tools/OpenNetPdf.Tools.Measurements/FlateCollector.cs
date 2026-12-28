using System.Text.Json;
using System.Text.Json.Nodes;
using OpenNetPdf;

// New schema projection over the accepted public roundtrip and timing placement.
// Record projection/source reporting happens outside the measured workflow.
internal static class FlateCollector
{
    internal static bool IsWorkload(string workload) => workload is "none-simple" or "flate-simple" or "none-dense" or "flate-dense" or
        "tiff-dense" or "png-mixed-dense" or "incompressible-read" or "expansion-read" or "expansion-limit";
    internal static object Collect(string workload, string phase, int index, CancellationToken token, bool heap = false)
    {
        if (workload is not ("none-simple" or "flate-simple" or "none-dense" or "flate-dense")) throw new ArgumentOutOfRangeException(nameof(workload));
        var profile = workload.EndsWith("dense", StringComparison.Ordinal) ? "dense" : "simple";
        var contentBytes = VectorCollector.ContentBytes(profile);
        var compression = workload.StartsWith("flate-", StringComparison.Ordinal) ? PdfContentCompression.Flate : PdfContentCompression.None;
        var encodedBytes = contentBytes;
        Action<MemoryStream, string>? validate = compression == PdfContentCompression.Flate
            ? (pdf, recipe) => encodedBytes = FlatePayload.EncodedLength(pdf, recipe) : null;
        var result = VectorCollector.CollectTiming(profile, phase, index, token, heap, compression: compression, validate: validate);
        var record = JsonSerializer.SerializeToNode(result)!.AsObject();
        record["schemaVersion"] = 2;
        record["recordKind"] = heap ? "flate-heap" : "flate-timing";
        record["workload"] = workload;
        record["compression"] = compression.ToString();
        record["contentAccounting"] = JsonSerializer.SerializeToNode(new { C = encodedBytes, U = contentBytes, P = (int?)null, R = (int?)null,
            writerAcceptedContentBytesPerPdf = compression == PdfContentCompression.Flate ? contentBytes * 2 : contentBytes,
            scope = "C observed from framed member; U and writer admission from declared fixed recipe/contract. Independent decoded preflight required before capture; private work counters unavailable." });
        record["reportingTool"] = JsonSerializer.SerializeToNode(new { assemblyFile = MeasurementSummary.ReportingAssembly(),
            sourceIdentities = MeasurementSummary.ReportingSources(), sourceProof = "embedded-build-inputs" });
        record["projectionPlacement"] = "Schema/source projection after whole-workflow counters; not included in operation windows or whole counters.";
        return record;
    }
}
