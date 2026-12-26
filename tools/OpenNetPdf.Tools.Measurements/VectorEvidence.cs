using System.Text.Json;

internal static class VectorEvidence
{
    internal static readonly string[] Stages = ["before-builder", "after-save-a", "after-inspect-a", "after-save-b", "after-cleanup"];
    internal static readonly string[] Windows = ["generate-a", "save-a", "open-a", "inspect-a", "generate-b", "save-b"];

    internal static void Require(bool condition) { if (!condition) throw new InvalidDataException(); }
    internal static void ValidateRecords(string[] lines, string mode, int pid, string profile)
    {
        var heap = mode == "--vector-heap";
        var warm = mode == "--vector-warm";
        Require(mode is "--vector-single" or "--vector-warm" or "--vector-heap");
        Require(lines.Length == (warm ? 35 : 1));
        string? hash = null;
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Require(row.GetProperty("schemaVersion").GetInt32() == 1 && row.GetProperty("instrumented").GetBoolean());
            Require(row.GetProperty("recordKind").GetString() == (heap ? "vector-heap" : "vector-timing"));
            Require(row.GetProperty("processId").GetInt32() == pid && row.GetProperty("profile").GetString() == profile &&
                row.GetProperty("pageCount").GetInt32() == 1 && row.GetProperty("validatedPages").GetInt32() == 1 && row.GetProperty("sampleIndex").GetInt32() == index);
            Require(row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold"));
            foreach (var name in new[] { "mediaBox" })
            {
                var box = row.GetProperty(name);
                Require(box.GetProperty("left").GetDouble() == 0 && box.GetProperty("bottom").GetDouble() == 0 && box.GetProperty("right").GetDouble() == 100 && box.GetProperty("top").GetDouble() == 100);
            }
            Require(row.GetProperty("declaredCommandCount").GetInt32() == VectorCollector.Commands(profile) && row.GetProperty("declaredOperatorCount").GetInt32() == VectorCollector.Commands(profile) && row.GetProperty("fixtureContentBytes").GetInt32() == VectorCollector.ContentBytes(profile) && row.GetProperty("fixtureContentSha256").GetString() == VectorCollector.ContentHash(profile));
            var info = row.GetProperty("documentInfo");
            foreach (var (name, value) in new[] { ("title", "I04 multipage Ω 😀"), ("author", "Example author"), ("subject", "Fixed blank-page workflow"), ("keywords", "blank,multipage"), ("creator", "Measurement fixture"), ("producer", "Explicit sample value") }) Require(info.GetProperty(name).GetString() == value);
            Require(row.GetProperty("inputBytes").GetInt64() is > 0 and <= 262144 && row.GetProperty("inputBytes").GetInt64() == row.GetProperty("outputBytes").GetInt64());
            var digest = row.GetProperty("inputSha256").GetString();
            Require(digest is { Length: 64 } && digest.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F') && digest == row.GetProperty("outputSha256").GetString());
            hash ??= digest; Require(hash == digest);
            foreach (var name in new[] { "bufferCapacity", "maxInputBytes", "maxOutputBytes" }) Require(row.GetProperty(name).GetInt32() == 262144);
            Require(row.GetProperty("leaveOpen").GetBoolean() && row.GetProperty("scratchBytes").GetInt64() == 0 && row.GetProperty("stopwatchFrequency").GetInt64() > 0 && row.GetProperty("capturedUtc").GetDateTimeOffset().Offset == TimeSpan.Zero);
            var options = row.GetProperty("finiteOptions");
            foreach (var (name, value) in new[] { ("MaxPages", 10000L), ("MaxIndirectObjects", 250000L), ("MaxAccountedStorageBytes", 134217728L), ("MaxWorkPerOperation", 10000000L), ("MaxLifetimeWork", 100000000L), ("MaxDocumentInfoBytes", 65536L), ("MaxDirectNesting", 64L), ("MaxReferenceTraversalDepth", 128L), ("MaxTokenBytes", 1048576L), ("MaxCollectionEntries", 100000L), ("MaxContentCommandsPerPage", 100000L), ("MaxContentOperatorsPerPage", 100000L), ("MaxGraphicsStateDepth", 64L), ("MaxContentBytesPerStream", 67108864L), ("MaxLifetimeContentBytes", 536870912L) }) Require(options.GetProperty(name).GetInt64() == value);
            Require(options.GetProperty("deadlineSeconds").GetDouble() == 30);
            if (heap)
            {
                Require(row.GetProperty("method").GetString() == "GC.GetTotalMemory(false)");
                var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray(); Require(samples.Length == 5);
                for (var i = 0; i < samples.Length; i++)
                {
                    var s = samples[i]; Require(s.GetProperty("stage").GetString() == Stages[i] && s.GetProperty("probeTicks").GetInt64() >= 0 && s.GetProperty("timestampTicks").GetInt64() >= 0);
                    Require(s.GetProperty("status").GetString() == "measured" ? s.GetProperty("bytes").GetInt64() >= 0 && s.GetProperty("reason").ValueKind == JsonValueKind.Null : s.GetProperty("status").GetString() == "unavailable" && s.GetProperty("bytes").ValueKind == JsonValueKind.Null && !string.IsNullOrWhiteSpace(s.GetProperty("reason").GetString()));
                }
            }
            else
            {
                var windows = row.GetProperty("operationTimings").EnumerateArray().ToArray(); Require(windows.Length == 6);
                for (var i = 0; i < windows.Length; i++) Require(windows[i].GetProperty("name").GetString() == Windows[i] && windows[i].GetProperty("elapsedTicks").GetInt64() >= 0);
                var whole = row.GetProperty("wholeWorkflow");
                Require(whole.GetProperty("cpuTickNanoseconds").GetInt32() == 100);
                foreach (var name in new[] { "elapsedTicks", "cpuTicks", "allocatedBytes" }) Require(whole.GetProperty(name).GetInt64() >= 0);
                var gc = whole.GetProperty("gcCounts").EnumerateArray().ToArray(); Require(gc.Length == 3 && gc.All(g => g.GetInt32() >= 0));
            }
        }
    }
}
