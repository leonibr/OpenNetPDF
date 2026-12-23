using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

internal static class VectorExperiment
{
    internal static async Task<int> Run(string profile, string destination)
    {
        string directory;
        try
        {
            directory = Path.GetFullPath(destination);
            if (string.IsNullOrWhiteSpace(destination) || File.Exists(directory) || Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()) return 2;
            Directory.CreateDirectory(directory);
            MultipageExperiment.RejectReparse(directory);
        }
        catch (Exception) { return 2; }
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        var children = new List<ProcessExperiment.ChildStatus>(15);
        var files = new List<MultipageExperiment.FileIdentity>();
        var status = "incomplete";
        if (profile is not ("simple" or "dense")) return 2;
        using var parent = Process.GetCurrentProcess();
        var started = Stopwatch.GetTimestamp();
        var cpu = parent.TotalProcessorTime.Ticks;
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        using var manifest = new FileStream(Path.Combine(directory, "manifest.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var before = MultipageExperiment.Host();
        object? after = null;
        async Task Persist()
        {
            manifest.Position = 0; manifest.SetLength(0);
            await manifest.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1, recordKind = "vector-experiment", status, profile,
                declaredCommandCount = VectorCollector.Commands(profile), fixtureContentBytes = VectorCollector.ContentBytes(profile), fixtureContentSha256 = VectorCollector.ContentHash(profile),
                completedChildren = children.Count(c => c.status == "complete"),
                timingRecords = children.Take(10).Sum(c => c.operationRecords), heapObservations = children.Skip(10).Sum(c => c.operationRecords * 5),
                warmObservations = children.Skip(5).Take(5).Sum(c => Math.Max(0, c.operationRecords - 5)),
                before, after, children, files,
                parentCost = new { elapsedTicks = Stopwatch.GetTimestamp() - started, cpuTicks = parent.TotalProcessorTime.Ticks - cpu, allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocated, cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency, scope = "capture-validation-archive-observer-orchestration", childInterference = "present-not-isolated" }
            }));
            await manifest.FlushAsync();
        }
        try
        {
            var environment = new { schemaVersion = 1, profile, before, bufferCapacity = 262144, maxInputBytes = 262144, maxOutputBytes = 262144, leaveOpen = true, scratchBytes = 0, concurrency = 1, watchdogSeconds = 120, observerIntervalMilliseconds = 10, pipeLimitBytes = 1048576, observerLimit = 10000, cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency, isolation = "not-configured" };
            MultipageExperiment.WriteNew(directory, "environment.json", JsonSerializer.SerializeToUtf8Bytes(environment));
            files.Add(MultipageExperiment.Identity(directory, "environment.json"));
            MultipageExperiment.ArchiveSources(directory, files);
            ArchiveFixtures(directory, files);
            using (var preflight = new MemoryStream(262144))
            using (var builder = PdfLibrary.PdfDocumentBuilder.Create())
            {
                builder.SetDocumentInfo(MultipageCollector.FixedInfo(), cancellation.Token);
                VectorCollector.Draw(builder.AddPage(new PdfLibrary.PdfPageSize(100, 100)), profile, cancellation.Token);
                builder.Save(preflight, new PdfLibrary.PdfSaveOptions { MaxOutputBytes = 262144 }, cancellation.Token);
                VectorCollector.ValidatePayload(preflight, profile);
                MultipageEvidence.Require(preflight.Length <= 262144 && preflight.GetBuffer().Length == 262144);
                using var fixture = new FileStream(Path.Combine(directory, "preflight.pdf"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                fixture.Write(preflight.GetBuffer().AsSpan(0, checked((int)preflight.Length)));
            }
            var preflightIdentity = MultipageExperiment.Identity(directory, "preflight.pdf"); files.Add(preflightIdentity);
            await Persist();
            string? groupHash = null;
            for (var index = 0; index < 15; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var mode = index < 5 ? "--vector-single" : index < 10 ? "--vector-warm" : "--vector-heap";
                var child = await ProcessExperiment.RunChild(directory, index, mode, cancellation.Token, vectorProfile: profile);
                children.Add(child);
                foreach (var suffix in new[] { ".stdout.jsonl", ".stderr.txt", ".status.json", ".observer.jsonl" }) files.Add(MultipageExperiment.Identity(directory, $"child-{index:D2}" + suffix));
                await Persist();
                if (child.status != "complete") return child.status == "cancelled" ? 130 : 1;
                using var first = JsonDocument.Parse(File.ReadLines(Path.Combine(directory, $"child-{index:D2}.stdout.jsonl")).First());
                groupHash ??= first.RootElement.GetProperty("inputSha256").GetString();
                MultipageEvidence.Require(groupHash == first.RootElement.GetProperty("inputSha256").GetString() && groupHash == preflightIdentity.sha256 && first.RootElement.GetProperty("inputBytes").GetInt64() == preflightIdentity.bytes);
            }
            MultipageEvidence.Require(children.Count == 15 && children.Select((child, index) => child.childIndex == index && child.processId > 0 && child.status == "complete" && child.cleanupComplete).All(valid => valid));
            after = MultipageExperiment.Host(); status = "complete"; await Persist();
            Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = 1, recordKind = "vector-experiment-status", status, profile, completedChildren = 15, timingRecords = 180, heapObservations = 25 }));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { after = MultipageExperiment.Host(); await Persist(); return 130; }
        catch (Exception) { after = MultipageExperiment.Host(); await Persist(); return 1; }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static void ArchiveFixtures(string directory, List<MultipageExperiment.FileIdentity> files)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidDataException();
        foreach (var source in Directory.EnumerateFiles(Path.Combine(root.FullName, "tests/fixtures/I05")))
        {
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(source)!);
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0 || new FileInfo(source).Length > 1048576) throw new InvalidDataException();
            var path = "sources/" + Path.GetRelativePath(root.FullName, source).Replace('\\', '/');
            MultipageExperiment.WriteNew(directory, path, File.ReadAllBytes(source));
            files.Add(MultipageExperiment.Identity(directory, path));
        }
    }
}
