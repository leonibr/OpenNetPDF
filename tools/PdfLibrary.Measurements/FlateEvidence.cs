using System.Text.Json;
using System.Text.Json.Nodes;

internal static class FlateEvidence
{
    internal static bool ReaderOnly(string workload) => workload is "tiff-dense" or "png-mixed-dense" or "incompressible-read" or "expansion-read" or "expansion-limit";

    internal static void ValidateRecords(string[] lines, string mode, int pid, string workload)
    {
        var heap = mode == "--flate-heap";
        var warm = mode == "--flate-warm";
        MultipageEvidence.Require(mode is "--flate-single" or "--flate-warm" or "--flate-heap");
        MultipageEvidence.Require(FlateCollector.IsWorkload(workload) && lines.Length == (warm ? 35 : 1));
        var reader = ReaderOnly(workload);
        var refused = workload == "expansion-limit";
        var kinds = reader ? (heap ? refused ? "flate-reader-refusal-heap" : "flate-reader-heap" : refused ? "flate-reader-refusal" : "flate-reader-timing") : heap ? "flate-heap" : "flate-timing";
        foreach (var (line, index) in lines.Select((value, index) => (value, index)))
        {
            using var json = JsonDocument.Parse(line);
            var row = json.RootElement;
            MultipageEvidence.Require(row.GetProperty("schemaVersion").GetInt32() == 2 && row.GetProperty("recordKind").GetString() == kinds &&
                row.GetProperty("processId").GetInt32() == pid && row.GetProperty("workload").GetString() == workload && row.GetProperty("sampleIndex").GetInt32() == index &&
                row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold"));
            if (!heap)
            {
                var whole = row.GetProperty("wholeWorkflow");
                var wholeTicks = whole.GetProperty("elapsedTicks").GetInt64(); RequireNonnegative(wholeTicks);
                long phaseTicks = 0;
                foreach (var window in row.GetProperty("operationTimings").EnumerateArray())
                {
                    var value = window.GetProperty("elapsedTicks").GetInt64();
                    MultipageEvidence.Require(value >= 0 && value <= wholeTicks - phaseTicks);
                    phaseTicks += value;
                }
                foreach (var name in new[] { "cpuTicks", "allocatedBytes" }) RequireNonnegative(whole.GetProperty(name).GetInt64());
                var gc = whole.GetProperty("gcCounts").EnumerateArray().ToArray();
                MultipageEvidence.Require(gc.Length == 3 && gc.All(value => value.GetInt32() >= 0));
            }
            if (!reader)
            {
                var legacy = JsonNode.Parse(line)!.AsObject();
                legacy["schemaVersion"] = 1; legacy["recordKind"] = heap ? "vector-heap" : "vector-timing";
                // The outer schema2 loop validates the actual warm index/phase first.
                legacy["sampleIndex"] = 0; legacy["phase"] = "cold";
                VectorEvidence.ValidateRecords([legacy.ToJsonString()], heap ? "--vector-heap" : "--vector-single", pid,
                    workload.EndsWith("dense", StringComparison.Ordinal) ? "dense" : "simple");
            }
            else
            {
                MultipageEvidence.Require(row.GetProperty("inputBytes").GetInt64() is > 0 and <= 262144 && row.GetProperty("leaveOpen").GetBoolean());
                if (refused)
                {
                    var failure = row.GetProperty("failure");
                    MultipageEvidence.Require(failure.GetProperty("code").GetString() == "ResourceLimitExceeded" && failure.GetProperty("featureId").GetString() == "PDF-080" &&
                        failure.GetProperty("operation").GetString() == "Open" && failure.GetProperty("limitName").GetString() == "MaxContentBytesPerStream" &&
                        row.GetProperty("pageCount").ValueKind == JsonValueKind.Null && row.GetProperty("absentPhases").GetProperty("inspect").GetString() == "OpenRefused");
                }
                else
                {
                    var box = row.GetProperty("mediaBox");
                    MultipageEvidence.Require(row.GetProperty("pageCount").GetInt32() == 1 && box.GetProperty("left").GetDouble() == 0 && box.GetProperty("bottom").GetDouble() == 0 &&
                        box.GetProperty("right").GetDouble() == 100 && box.GetProperty("top").GetDouble() == 100);
                }
                var windows = refused ? new[] { "input-wrap", "open", "cleanup" } : ["input-wrap", "open", "inspect", "cleanup"];
                if (!heap)
                {
                    var values = row.GetProperty("operationTimings").EnumerateArray().ToArray();
                    MultipageEvidence.Require(values.Length == windows.Length);
                    for (var i = 0; i < values.Length; i++) MultipageEvidence.Require(values[i].GetProperty("name").GetString() == windows[i] && values[i].GetProperty("elapsedTicks").GetInt64() >= 0);
                    var whole = row.GetProperty("wholeWorkflow");
                    MultipageEvidence.Require(whole.GetProperty("cpuTickNanoseconds").GetInt32() == 100);
                    foreach (var name in new[] { "elapsedTicks", "cpuTicks", "allocatedBytes" }) MultipageEvidence.Require(whole.GetProperty(name).GetInt64() >= 0);
                }
                else
                {
                    var values = row.GetProperty("heapSamples").EnumerateArray().ToArray();
                    var stages = new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" };
                    MultipageEvidence.Require(values.Length == 5 && row.GetProperty("method").GetString() == "GC.GetTotalMemory(false)");
                    for (var i = 0; i < values.Length; i++)
                    {
                        var value = values[i];
                        MultipageEvidence.Require(value.GetProperty("stage").GetString() == stages[i] && value.GetProperty("probeTicks").GetInt64() >= 0 && value.GetProperty("timestampTicks").GetInt64() >= 0);
                        if (refused && i is >= 1 and <= 3)
                            MultipageEvidence.Require(value.GetProperty("status").GetString() == "unavailable" && value.GetProperty("bytes").ValueKind == JsonValueKind.Null &&
                                value.GetProperty("reason").GetString() == (i == 3 ? "OwnerNotCreated" : "OpenRefused"));
                        else
                            MultipageEvidence.Require(value.GetProperty("status").GetString() == "measured" ? value.GetProperty("bytes").GetInt64() >= 0 && value.GetProperty("reason").ValueKind == JsonValueKind.Null :
                                value.GetProperty("status").GetString() == "unavailable" && value.GetProperty("bytes").ValueKind == JsonValueKind.Null && value.GetProperty("reason").GetString() == "ManagedEstimateUnavailable");
                    }
                }
            }
        }
    }
    private static void RequireNonnegative(long value) => MultipageEvidence.Require(value >= 0);
}
