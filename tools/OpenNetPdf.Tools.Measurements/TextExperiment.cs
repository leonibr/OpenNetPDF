using System.Diagnostics;
using System.Text.Json;

internal static class TextExperiment
{
    internal static async Task<int> Run(string profile, string destination)
    {
        if (!TextCollector.IsProfile(profile)) return 2;
        string directory;
        try
        {
            directory = Path.GetFullPath(destination);
            if (string.IsNullOrWhiteSpace(destination) || File.Exists(directory) || Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()) return 2;
            Directory.CreateDirectory(directory); MultipageExperiment.RejectReparse(directory);
        }
        catch (Exception) { return 2; }
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, args) => { args.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        var children = new List<ProcessExperiment.ChildStatus>(15);
        var files = new List<MultipageExperiment.FileIdentity>();
        var status = "incomplete";
        using var parent = Process.GetCurrentProcess();
        var started = Stopwatch.GetTimestamp(); var cpu = parent.TotalProcessorTime.Ticks;
        var allocation = GC.GetTotalAllocatedBytes(precise: true);
        var before = MultipageExperiment.Host(); object? after = null;
        using var manifest = new FileStream(Path.Combine(directory, "manifest.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        async Task Persist()
        {
            manifest.Position = 0; manifest.SetLength(0);
            await manifest.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 7, recordKind = "text-experiment", status, profile,
                completedChildren = children.Count(child => child.status == "complete"),
                timingRecords = children.Take(10).Sum(child => child.operationRecords),
                warmObservations = children.Skip(5).Take(5).Sum(child => Math.Max(0, child.operationRecords - 5)),
                heapWorkflows = children.Skip(10).Sum(child => child.operationRecords),
                heapObservations = children.Skip(10).Sum(child => child.operationRecords * (profile == "register-only" ? 3 : 5)),
                before, after, children, files,
                parentCost = new { elapsedTicks = Stopwatch.GetTimestamp() - started, cpuTicks = parent.TotalProcessorTime.Ticks - cpu,
                    allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocation, cpuTickNanoseconds = 100,
                    stopwatchFrequency = Stopwatch.Frequency, scope = "evaluation-preflight-capture-validation-archive-observer-orchestration", childInterference = "present-not-isolated" }
            }));
            await manifest.FlushAsync();
        }
        try
        {
            MultipageExperiment.WriteNew(directory, "environment.json", JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 7, profile, before, concurrency = 1, watchdogSeconds = 120,
                observerIntervalMilliseconds = 10, pipeLimitBytes = 1048576, observerLimit = 10000,
                cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency, isolation = "not-configured"
            }));
            files.Add(MultipageExperiment.Identity(directory, "environment.json"));
            await FlateSources.Archive(directory, files, cancellation.Token);
            TextPreflight.Write(profile, directory, files, cancellation.Token);
            await Persist();
            for (var index = 0; index < 15; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var mode = index < 5 ? "--text-single" : index < 10 ? "--text-warm" : "--text-heap";
                var child = await ProcessExperiment.RunChild(directory, index, mode, cancellation.Token, textProfile: profile);
                children.Add(child);
                foreach (var suffix in new[] { ".stdout.jsonl", ".stderr.txt", ".status.json", ".observer.jsonl" })
                    files.Add(MultipageExperiment.Identity(directory, $"child-{index:D2}" + suffix));
                await Persist();
                if (child.status != "complete") return child.status == "cancelled" ? 130 : 1;
            }
            MultipageEvidence.Require(children.Count == 15 && children.Select((child, index) => child.childIndex == index && child.processId > 0 && child.status == "complete" && child.cleanupComplete).All(valid => valid));
            after = MultipageExperiment.Host(); status = "complete"; await Persist();
            Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = 7, recordKind = "text-experiment-status", status, profile,
                completedChildren = children.Count, timingRecords = children.Take(10).Sum(child => child.operationRecords),
                heapObservations = children.Skip(10).Sum(child => child.operationRecords * (profile == "register-only" ? 3 : 5)) }));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { after = MultipageExperiment.Host(); await Persist(); return 130; }
        catch (Exception) { after = MultipageExperiment.Host(); await Persist(); return 1; }
        finally { Console.CancelKeyPress -= cancel; }
    }
}
