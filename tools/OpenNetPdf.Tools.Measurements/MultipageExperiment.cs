using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

internal static class MultipageExperiment
{
    internal sealed record FileIdentity(string path, long bytes, string sha256);

    internal static async Task<int> Run(int pages, string destination)
    {
        string directory;
        try
        {
            directory = Path.GetFullPath(destination);
            if (string.IsNullOrWhiteSpace(destination) || File.Exists(directory) || Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()) return 2;
            Directory.CreateDirectory(directory);
            RejectReparse(directory);
        }
        catch (Exception) { return 2; }
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        var children = new List<ProcessExperiment.ChildStatus>(15);
        var files = new List<FileIdentity>();
        var status = "incomplete";
        using var parent = Process.GetCurrentProcess();
        var started = Stopwatch.GetTimestamp();
        var cpu = parent.TotalProcessorTime.Ticks;
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        using var manifest = new FileStream(Path.Combine(directory, "manifest.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var before = Host();
        object? after = null;
        async Task Persist()
        {
            manifest.Position = 0; manifest.SetLength(0);
            await manifest.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1, recordKind = "multipage-experiment", status, requestedPages = pages,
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
            var environment = new { schemaVersion = 1, requestedPages = pages, before, bufferCapacity = 262144, maxInputBytes = 262144, maxOutputBytes = 262144, leaveOpen = true, scratchBytes = 0, concurrency = 1, watchdogSeconds = 120, observerIntervalMilliseconds = 10, pipeLimitBytes = 1048576, observerLimit = 10000, cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency, isolation = "not-configured" };
            WriteNew(directory, "environment.json", JsonSerializer.SerializeToUtf8Bytes(environment));
            files.Add(Identity(directory, "environment.json"));
            ArchiveSources(directory, files);
            using (var preflight = new MemoryStream(262144))
            using (var builder = OpenNetPdf.PdfDocumentBuilder.Create())
            {
                builder.SetDocumentInfo(MultipageCollector.FixedInfo(), cancellation.Token);
                for (var page = 0; page < pages; page++) { cancellation.Token.ThrowIfCancellationRequested(); builder.AddPage(new OpenNetPdf.PdfPageSize(612, 792)); }
                builder.Save(preflight, new OpenNetPdf.PdfSaveOptions { MaxOutputBytes = 262144 }, cancellation.Token);
                MultipageEvidence.Require(preflight.Length <= 150L * pages + 5200 && preflight.GetBuffer().Length == 262144);
                using var fixture = new FileStream(Path.Combine(directory, "preflight.pdf"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                fixture.Write(preflight.GetBuffer().AsSpan(0, checked((int)preflight.Length)));
            }
            var preflightIdentity = Identity(directory, "preflight.pdf"); files.Add(preflightIdentity);
            await Persist();
            string? groupHash = null;
            for (var index = 0; index < 15; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var mode = index < 5 ? "--multipage-single" : index < 10 ? "--multipage-warm" : "--multipage-heap";
                var child = await ProcessExperiment.RunChild(directory, index, mode, cancellation.Token, pages);
                children.Add(child);
                foreach (var suffix in new[] { ".stdout.jsonl", ".stderr.txt", ".status.json", ".observer.jsonl" }) files.Add(Identity(directory, $"child-{index:D2}" + suffix));
                await Persist();
                if (child.status != "complete") return child.status == "cancelled" ? 130 : 1;
                using var first = JsonDocument.Parse(File.ReadLines(Path.Combine(directory, $"child-{index:D2}.stdout.jsonl")).First());
                groupHash ??= first.RootElement.GetProperty("inputSha256").GetString();
                MultipageEvidence.Require(groupHash == first.RootElement.GetProperty("inputSha256").GetString() && groupHash == preflightIdentity.sha256 && first.RootElement.GetProperty("inputBytes").GetInt64() == preflightIdentity.bytes);
            }
            MultipageEvidence.Require(children.Count == 15 && children.Select((child, index) => child.childIndex == index && child.processId > 0 && child.status == "complete" && child.cleanupComplete).All(valid => valid));
            after = Host(); status = "complete"; await Persist();
            Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = 1, recordKind = "multipage-experiment-status", status, requestedPages = pages, completedChildren = 15, timingRecords = 180, heapObservations = 25 }));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { after = Host(); await Persist(); return 130; }
        catch (Exception) { after = Host(); await Persist(); return 1; }
        finally { Console.CancelKeyPress -= cancel; }
    }

    internal static object Host() => new { capturedUtc = DateTimeOffset.UtcNow, os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), processorCount = Environment.ProcessorCount, runtimeVersion = Environment.Version.ToString(), gcServer = GCSettings.IsServerGC, runtimeAvailableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, physicalRamBytes = (long?)null, physicalRamReason = "UnavailableThroughSelectedManagedApi", cpuLoadPercent = (double?)null, cpuLoadReason = "UnavailableThroughSelectedManagedApi", sdkVersion = "10.0.401", sdkVersionProvenance = "PinnedGlobalJsonBuildEnvironment" };
    internal static void RejectReparse(string path)
    {
        for (var node = new DirectoryInfo(path); node is not null; node = node.Parent)
            if ((node.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
    }
    internal static void WriteNew(string directory, string path, byte[] bytes)
    {
        var target = Path.Combine(directory, path); Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        RejectReparse(Path.GetDirectoryName(target)!);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.Read); output.Write(bytes);
    }
    internal static FileIdentity Identity(string directory, string path)
    {
        using var file = File.OpenRead(Path.Combine(directory, path));
        return new(path.Replace('\\', '/'), file.Length, Convert.ToHexString(SHA256.HashData(file)));
    }
    internal static void ArchiveSources(string directory, List<FileIdentity> files)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidDataException();
        var paths = new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/OpenNetPdf/OpenNetPdf.csproj", "src/OpenNetPdf/packages.lock.json", "tools/OpenNetPdf.Tools.Measurements/OpenNetPdf.Tools.Measurements.csproj", "tests/OpenNetPdf.Tests.Core/OpenNetPdf.Tests.Core.csproj", "tests/OpenNetPdf.Tests.Core/packages.lock.json", "tests/OpenNetPdf.Tests.Web/packages.lock.json" }
            .Concat(Directory.EnumerateFiles(Path.Combine(root.FullName, "src/OpenNetPdf"), "*.cs").Select(p => Path.GetRelativePath(root.FullName, p)))
            .Concat(Directory.EnumerateFiles(Path.Combine(root.FullName, "tools/OpenNetPdf.Tools.Measurements"), "*.cs").Select(p => Path.GetRelativePath(root.FullName, p)));
        foreach (var path in paths)
        {
            var source = Path.Combine(root.FullName, path); RejectReparse(Path.GetDirectoryName(source)!);
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0 || new FileInfo(source).Length > 4194304) throw new InvalidDataException();
            var bytes = File.ReadAllBytes(source);
            if (path.Replace('\\', '/').StartsWith("tools/OpenNetPdf.Tools.Measurements/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal))
            {
                using var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("measurement-source/" + Path.GetFileName(path)) ?? throw new InvalidDataException();
                MultipageEvidence.Require(Convert.ToHexString(SHA256.HashData(bytes)) == Convert.ToHexString(SHA256.HashData(embedded)));
            }
            var archive = "sources/" + path.Replace('\\', '/'); WriteNew(directory, archive, bytes); files.Add(Identity(directory, archive));
        }
        foreach (var (source, archive) in new[] { (Assembly.GetExecutingAssembly().Location, "binaries/PdfLibrary.Measurements.dll"), (typeof(OpenNetPdf.PdfDocument).Assembly.Location, "binaries/PdfLibrary.Core.dll") })
        { WriteNew(directory, archive, File.ReadAllBytes(source)); files.Add(Identity(directory, archive)); }
    }
}
