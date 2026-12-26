using System.Diagnostics;
using System.Text.Json;

internal static class FlateExperiment
{
    internal static async Task<int> Run(string workload, string destination, bool ascii = false, bool xref = false, bool objects = false, bool revisions = false)
    {
        if ((ascii ? 1 : 0) + (xref ? 1 : 0) + (objects ? 1 : 0) + (revisions ? 1 : 0) > 1 || !(revisions ? RevisionCollector.IsWorkload(workload) : objects ? ObjectCollector.IsWorkload(workload) : xref ? XrefCollector.IsWorkload(workload) : ascii ? AsciiCollector.IsWorkload(workload) : FlateCollector.IsWorkload(workload))) return 2;
        var schemaVersion = revisions ? 6 : objects ? 5 : xref ? 4 : ascii ? 3 : 2;
        var family = revisions ? "revision" : objects ? "object" : xref ? "xref" : ascii ? "ascii" : "flate";
        string directory;
        try
        {
            directory = Path.GetFullPath(destination);
            if (string.IsNullOrWhiteSpace(destination) || File.Exists(directory) || Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()) return 2;
            Directory.CreateDirectory(directory); MultipageExperiment.RejectReparse(directory);
        }
        catch (Exception) { return 2; }
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        var children = new List<ProcessExperiment.ChildStatus>(15);
        var files = new List<MultipageExperiment.FileIdentity>();
        var status = "incomplete";
        using var parent = Process.GetCurrentProcess();
        var started = Stopwatch.GetTimestamp(); var cpu = parent.TotalProcessorTime.Ticks;
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        using var manifest = new FileStream(Path.Combine(directory, "manifest.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var before = MultipageExperiment.Host(); object? after = null;
        async Task Persist()
        {
            manifest.Position = 0; manifest.SetLength(0);
            await manifest.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion, recordKind = family + "-experiment", status, workload,
                completedChildren = children.Count(c => c.status == "complete"),
                timingRecords = children.Take(10).Sum(c => c.operationRecords), heapObservations = children.Skip(10).Sum(c => c.operationRecords * 5),
                warmObservations = children.Skip(5).Take(5).Sum(c => Math.Max(0, c.operationRecords - 5)), before, after, children, files,
                parentCost = new { elapsedTicks = Stopwatch.GetTimestamp() - started, cpuTicks = parent.TotalProcessorTime.Ticks - cpu,
                    allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocated, cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency,
                    scope = "evaluation-preflight-capture-validation-archive-observer-orchestration", childInterference = "present-not-isolated" }
            }));
            await manifest.FlushAsync();
        }
        try
        {
            MultipageExperiment.WriteNew(directory, "environment.json", JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion, workload, before,
                concurrency = 1, watchdogSeconds = 120, observerIntervalMilliseconds = 10, pipeLimitBytes = 1048576, observerLimit = 10000,
                cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency, isolation = "not-configured" }));
            files.Add(MultipageExperiment.Identity(directory, "environment.json"));
            await FlateSources.Archive(directory, files, cancellation.Token);
            if (revisions) RevisionPreflight.Write(workload, directory, files, cancellation.Token);
            else if (objects) ObjectPreflight.Write(workload, directory, files, cancellation.Token);
            else if (xref) XrefPreflight.Write(workload, directory, files, cancellation.Token);
            else if (ascii) AsciiPreflight.Write(workload, directory, files, cancellation.Token);
            else FlatePreflight.Write(workload, directory, files, cancellation.Token);
            var preflight = files.Single(f => f.path == "preflight.pdf");
            await Persist();
            for (var index = 0; index < 15; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var mode = revisions ? (index < 5 ? "--revision-single" : index < 10 ? "--revision-warm" : "--revision-heap") : objects ? (index < 5 ? "--object-single" : index < 10 ? "--object-warm" : "--object-heap") : xref ? (index < 5 ? "--xref-single" : index < 10 ? "--xref-warm" : "--xref-heap") : ascii ? (index < 5 ? "--ascii-single" : index < 10 ? "--ascii-warm" : "--ascii-heap") :
                    (index < 5 ? "--flate-single" : index < 10 ? "--flate-warm" : "--flate-heap");
                var child = await ProcessExperiment.RunChild(directory, index, mode, cancellation.Token,
                    flateWorkload: ascii || xref || objects || revisions ? null : workload, asciiWorkload: ascii ? workload : null, xrefWorkload: xref ? workload : null, objectWorkload: objects ? workload : null, revisionWorkload: revisions ? workload : null);
                children.Add(child);
                foreach (var suffix in new[] { ".stdout.jsonl", ".stderr.txt", ".status.json", ".observer.jsonl" }) files.Add(MultipageExperiment.Identity(directory, $"child-{index:D2}" + suffix));
                await Persist();
                if (child.status != "complete") return child.status == "cancelled" ? 130 : 1;
                using var first = JsonDocument.Parse(File.ReadLines(Path.Combine(directory, $"child-{index:D2}.stdout.jsonl")).First());
                MultipageEvidence.Require(first.RootElement.GetProperty("inputSha256").GetString() == preflight.sha256 && first.RootElement.GetProperty("inputBytes").GetInt64() == preflight.bytes);
            }
            MultipageEvidence.Require(children.Count == 15 && children.Select((child, index) => child.childIndex == index && child.processId > 0 && child.status == "complete" && child.cleanupComplete).All(valid => valid));
            after = MultipageExperiment.Host(); status = "complete"; await Persist();
            Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion, recordKind = family + "-experiment-status", status, workload, completedChildren = 15, timingRecords = 180, heapObservations = 25 }));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { after = MultipageExperiment.Host(); await Persist(); return 130; }
        catch (Exception) { after = MultipageExperiment.Host(); await Persist(); return 1; }
        finally { Console.CancelKeyPress -= cancel; }
    }
}
