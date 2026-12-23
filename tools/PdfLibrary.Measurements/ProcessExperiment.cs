using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class ProcessExperiment
{
    private const int StreamLimit = 1024 * 1024;
    private const int ObserverLimit = 10000;

    internal interface IChildProcess : IDisposable
    {
        int Id { get; }
        Stream StandardOutput { get; }
        Stream StandardError { get; }
        bool HasExited { get; }
        int ExitCode { get; }
        long WorkingSet64 { get; }
        long PrivateMemorySize64 { get; }
        long PeakWorkingSet64 { get; }
        void Kill(bool entireProcessTree);
        bool WaitForExit(int milliseconds);
        Task WaitForExitAsync(CancellationToken cancellationToken);
        void Refresh();
    }

    internal interface IChildProcessFactory
    {
        IChildProcess Start(ProcessStartInfo startInfo);
    }

    private sealed class SystemChildProcessFactory : IChildProcessFactory
    {
        internal static readonly SystemChildProcessFactory Instance = new();
        public IChildProcess Start(ProcessStartInfo startInfo) => new SystemChildProcess(Process.Start(startInfo)!);
    }

    private sealed class SystemChildProcess(Process process) : IChildProcess
    {
        public int Id => process.Id;
        public Stream StandardOutput => process.StandardOutput.BaseStream;
        public Stream StandardError => process.StandardError.BaseStream;
        public bool HasExited => process.HasExited;
        public int ExitCode => process.ExitCode;
        public long WorkingSet64 => process.WorkingSet64;
        public long PrivateMemorySize64 => process.PrivateMemorySize64;
        public long PeakWorkingSet64 => process.PeakWorkingSet64;
        public void Kill(bool entireProcessTree) => process.Kill(entireProcessTree);
        public bool WaitForExit(int milliseconds) => process.WaitForExit(milliseconds);
        public Task WaitForExitAsync(CancellationToken cancellationToken) => process.WaitForExitAsync(cancellationToken);
        public void Refresh() => process.Refresh();
        public void Dispose() => process.Dispose();
    }

    public static async Task<int> Run(string destination)
    {
        string directory;
        try
        {
            directory = Path.GetFullPath(destination);
            if (string.IsNullOrWhiteSpace(destination) || File.Exists(directory) ||
                (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()))
                return 2;
            Directory.CreateDirectory(directory);
        }
        catch (Exception) { return 2; }
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        var children = new List<ChildStatus>();
        using var parentProcess = Process.GetCurrentProcess();
        var parentStarted = Stopwatch.GetTimestamp();
        var parentCpu = parentProcess.TotalProcessorTime.Ticks;
        var parentAllocated = GC.GetTotalAllocatedBytes(precise: true);
        var manifestPath = Path.Combine(directory, "manifest.json");
        using var manifestFile = new FileStream(manifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var environment = new
        {
            capturedUtc = DateTimeOffset.UtcNow, os = RuntimeInformation.OSDescription,
            architecture = RuntimeInformation.ProcessArchitecture.ToString(), processorCount = Environment.ProcessorCount,
            runtimeVersion = Environment.Version.ToString(), gcServer = GCSettings.IsServerGC,
            runtimeAvailableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            physicalRam = (long?)null, physicalRamReason = "RecordedInWorkerRunEnvironment",
            processId = Environment.ProcessId, sourceIdentities = SourceIdentities(),
            maxInputBytes = 4096, maxOutputBytes = 4096, leaveOpen = true, bufferCapacity = 4096,
            scratchBytes = 0, isolation = "not-configured", managedHeap = "unmeasured",
            observerIntervalMilliseconds = 10, watchdogSeconds = 120, concurrency = 1,
            cpuTickNanoseconds = 100, stopwatchFrequency = Stopwatch.Frequency,
            privateByteHighWater = "unavailable-through-selected-APIs"
        };
        var manifestStatus = "incomplete";
        async Task Persist()
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1, status = manifestStatus, environment,
                parentCost = new
                {
                    scope = "orchestration-capture-observer-validation-persistence",
                    elapsedTicks = Stopwatch.GetTimestamp() - parentStarted,
                    cpuTicks = parentProcess.TotalProcessorTime.Ticks - parentCpu,
                    allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - parentAllocated,
                    childInterference = "present-not-isolated"
                },
                completedChildren = children.Count(c => c.status == "complete"),
                operationRecords = children.Sum(c => c.operationRecords),
                warmObservations = children.Where(c => c.mode == "--warm-letter").Sum(c => Math.Max(0, c.operationRecords - 5)),
                children
            });
            manifestFile.Position = 0;
            manifestFile.SetLength(0);
            await manifestFile.WriteAsync(bytes);
            await manifestFile.FlushAsync();
        }
        try
        {
            await Persist();
            for (var index = 0; index < 10; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var status = await RunChild(directory, index, index < 5 ? "--single-letter" : "--warm-letter", cancellation.Token);
                children.Add(status);
                await Persist();
                if (status.status != "complete") return status.status == "cancelled" ? 130 : 1;
            }
            manifestStatus = "complete";
            await Persist();
            Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = 1, recordKind = "experiment", status = manifestStatus, completedChildren = 10, operationRecords = 180 }));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { await Persist(); return 130; }
        catch (Exception) { await Persist(); return 1; }
        finally { Console.CancelKeyPress -= cancel; }
    }

    internal sealed class ChildStatus
    {
        public int childIndex { get; init; }
        public string mode { get; init; } = "";
        public string status { get; set; } = "start-failed";
        public string? reason { get; set; }
        public string? primaryStatus { get; set; }
        public string? primaryReason { get; set; }
        public int? processId { get; set; }
        public int? exitCode { get; set; }
        public int operationRecords { get; set; }
        public long? startupTicks { get; set; }
        public long? firstRecordArrivalTicks { get; set; }
        public long launchCallTicks { get; set; }
        public long stopwatchFrequency { get; } = Stopwatch.Frequency;
        public bool cleanupComplete { get; set; }
        public int observerRecords { get; set; }
        public long? sampledWorkingSetMaxBytes { get; set; }
        public long? sampledPrivateBytesMaxBytes { get; set; }
        public long? osReportedPeakWorkingSetBytes { get; set; }
    }

    internal static async Task<ChildStatus> RunChild(string directory, int index, string mode, CancellationToken caller, int? requestedPages = null, string? vectorProfile = null, string? flateWorkload = null, string? asciiWorkload = null, string? xrefWorkload = null, string? objectWorkload = null, string? revisionWorkload = null, string? textProfile = null, string? extractionProfile = null, IChildProcessFactory? processFactory = null)
    {
        var prefix = Path.Combine(directory, $"child-{index:D2}");
        var result = new ChildStatus { childIndex = index, mode = mode };
        using var statusFile = new FileStream(prefix + ".status.json", FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await statusFile.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(result));
        await statusFile.FlushAsync();
        using var stdoutFile = new FileStream(prefix + ".stdout.jsonl", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        using var stderrFile = new FileStream(prefix + ".stderr.txt", FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        using var observerFile = new StreamWriter(new FileStream(prefix + ".observer.jsonl", FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(caller);
        watchdog.CancelAfter(TimeSpan.FromSeconds(120));
        using var observerStop = new CancellationTokenSource();
        IChildProcess? child = null;
        Task observer = Task.CompletedTask;
        Task<string>? stdoutCapture = null;
        Task<string>? stderrCapture = null;
        var started = Stopwatch.GetTimestamp();
        var captureExceeded = 0;
        long? readyArrival = null;
        long? firstArrival = null;
        string? readyLine = null;
        async Task<string> Capture(Stream pipe, FileStream file, bool readiness)
        {
            using var retained = new MemoryStream();
            var buffer = new byte[4096];
            var firstLine = false;
            while (true)
            {
                var count = await pipe.ReadAsync(buffer, watchdog.Token);
                if (count == 0) break;
                var accepted = Math.Min(count, StreamLimit - checked((int)retained.Length));
                if (accepted > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, accepted), CancellationToken.None);
                    retained.Write(buffer, 0, accepted);
                    if (!firstLine)
                    {
                        var newline = retained.GetBuffer().AsSpan(0, (int)retained.Length).IndexOf((byte)'\n');
                        if (newline >= 0)
                        {
                            firstLine = true;
                            var arrival = Stopwatch.GetTimestamp() - started;
                            if (readiness) { readyArrival = arrival; readyLine = Encoding.UTF8.GetString(retained.GetBuffer(), 0, newline); }
                            else firstArrival = arrival;
                        }
                    }
                }
                if (accepted < count) { Interlocked.Exchange(ref captureExceeded, 1); watchdog.Cancel(); break; }
            }
            return Encoding.UTF8.GetString(retained.GetBuffer(), 0, (int)retained.Length);
        }
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add(mode);
            if (vectorProfile is not null) start.ArgumentList.Add(vectorProfile);
            if (flateWorkload is not null) start.ArgumentList.Add(flateWorkload);
            if (asciiWorkload is not null) start.ArgumentList.Add(asciiWorkload);
            if (xrefWorkload is not null) start.ArgumentList.Add(xrefWorkload);
            if (objectWorkload is not null) start.ArgumentList.Add(objectWorkload);
            if (revisionWorkload is not null) start.ArgumentList.Add(revisionWorkload);
            if (textProfile is not null) start.ArgumentList.Add(textProfile);
            if (extractionProfile is not null) start.ArgumentList.Add(extractionProfile);
            if (requestedPages.HasValue) start.ArgumentList.Add(requestedPages.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.Environment["PDFLIBRARY_MEASUREMENT_READY"] = "1";
            start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            start.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
            started = Stopwatch.GetTimestamp();
            child = (processFactory ?? SystemChildProcessFactory.Instance).Start(start);
            result.launchCallTicks = Stopwatch.GetTimestamp() - started;
            result.processId = child.Id;
            var stdout = stdoutCapture = Capture(child.StandardOutput, stdoutFile, false);
            var stderr = stderrCapture = Capture(child.StandardError, stderrFile, true);
            observer = Observe(child, result, observerFile, started, observerStop.Token, () => { Interlocked.Exchange(ref captureExceeded, 1); watchdog.Cancel(); });
            await Task.WhenAll(child.WaitForExitAsync(watchdog.Token), stdout, stderr).WaitAsync(watchdog.Token);
            result.exitCode = child.ExitCode;
            result.firstRecordArrivalTicks = firstArrival;
            result.startupTicks = ValidReadiness(readyLine, child.Id) ? readyArrival : null;
            if (child.ExitCode != 0) { result.status = "failed-exit"; result.reason = "ChildExitNonzero"; }
            else
            {
                try
                {
                    if (!ValidReadiness(readyLine, child.Id)) throw new InvalidDataException();
                    var lines = (await stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    result.operationRecords = lines.Length;
                    if (extractionProfile is not null) ExtractionEvidence.ValidateRecords(lines, mode, child.Id, extractionProfile);
                    else if (textProfile is not null) TextEvidence.ValidateRecords(lines, mode, child.Id, textProfile);
                    else if (revisionWorkload is not null) RevisionEvidence.ValidateRecords(lines, mode, child.Id, revisionWorkload);
                    else if (objectWorkload is not null) ObjectEvidence.ValidateRecords(lines, mode, child.Id, objectWorkload);
                    else if (xrefWorkload is not null) XrefEvidence.ValidateRecords(lines, mode, child.Id, xrefWorkload);
                    else if (asciiWorkload is not null) AsciiEvidence.ValidateRecords(lines, mode, child.Id, asciiWorkload);
                    else if (flateWorkload is not null) FlateEvidence.ValidateRecords(lines, mode, child.Id, flateWorkload);
                    else if (vectorProfile is not null) VectorEvidence.ValidateRecords(lines, mode, child.Id, vectorProfile);
                    else if (requestedPages.HasValue) MultipageEvidence.ValidateRecords(lines, mode, child.Id, requestedPages.Value);
                    else ValidateRecords(lines, mode, child.Id);
                    result.status = "complete";
                }
                catch (Exception) { result.status = "invalid-records"; result.reason = result.startupTicks is null ? "InvalidReadiness" : "InvalidOperationContract"; }
            }
        }
        catch (OperationCanceledException)
        {
            result.status = captureExceeded != 0 ? "capture-limit" : caller.IsCancellationRequested ? "cancelled" : "watchdog-timeout";
            result.reason = captureExceeded != 0 ? "CaptureLimit" : caller.IsCancellationRequested ? "CallerCancelled" : "ChildWatchdog";
        }
        catch (Exception) { result.status = child is null ? "start-failed" : "invalid-records"; result.reason = "ChildBoundaryFailure"; }
        finally
        {
            var cleanupFailed = false;
            try
            {
                if (child is not null && !child.HasExited) { child.Kill(entireProcessTree: true); if (!child.WaitForExit(10000)) throw new IOException(); }
                if (child is not null) result.exitCode = child.ExitCode;
            }
            catch (Exception) { cleanupFailed = true; }
            watchdog.Cancel();
            foreach (var drain in new[] { stdoutCapture, stderrCapture })
            {
                if (drain is null) continue;
                try { await drain; }
                catch (OperationCanceledException) { }
                catch (Exception) { cleanupFailed = true; }
            }
            observerStop.Cancel();
            try { await observer; }
            catch (Exception) { cleanupFailed = true; }
            try { if (child is not null) result.cleanupComplete = child.HasExited; }
            catch (Exception) { cleanupFailed = true; }
            try { child?.Dispose(); }
            catch (Exception) { cleanupFailed = true; }
            if (cleanupFailed)
            {
                result.primaryStatus = result.status;
                result.primaryReason = result.reason;
                result.status = "cleanup-failed";
                result.reason = "OwnedChildCleanup";
            }
            await stdoutFile.FlushAsync(); await stderrFile.FlushAsync(); await observerFile.FlushAsync();
            if (captureExceeded != 0 && result.status == "complete") { result.status = "capture-limit"; result.reason = "CaptureLimit"; }
            result.firstRecordArrivalTicks = firstArrival;
            result.startupTicks = ValidReadiness(readyLine, result.processId) ? readyArrival : null;
            stdoutFile.Position = 0;
            using var retainedReader = new StreamReader(stdoutFile, Encoding.UTF8, leaveOpen: true);
            var capturedRows = await retainedReader.ReadToEndAsync();
            result.operationRecords = capturedRows.Count(c => c == '\n');
            statusFile.Position = 0;
            statusFile.SetLength(0);
            await statusFile.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(result));
            await statusFile.FlushAsync();
        }
        return result;
    }

    private static bool ValidReadiness(string? line, int? pid)
    {
        if (line is null || pid is null) return false;
        try
        {
            using var json = JsonDocument.Parse(line);
            var row = json.RootElement;
            return row.EnumerateObject().Count() == 3 && row.GetProperty("schemaVersion").GetInt32() == 1 &&
                row.GetProperty("recordKind").GetString() == "ready" && row.GetProperty("processId").GetInt32() == pid;
        }
        catch (Exception) { return false; }
    }

    internal static void ValidateRecords(string[] lines, string mode, int pid)
    {
        if (lines.Length != (mode == "--single-letter" ? 1 : 35)) throw new InvalidDataException();
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            var phase = mode == "--single-letter" ? "single" : index < 5 ? "warmup" : "warm";
            if (row.EnumerateObject().Count() != 28 || row.GetProperty("schemaVersion").GetInt32() != 1 || row.GetProperty("processId").GetInt32() != pid || row.GetProperty("sampleIndex").GetInt32() != index || row.GetProperty("recordKind").GetString() != mode[2..] || row.GetProperty("phase").GetString() != phase || row.GetProperty("pageCount").GetInt32() != 1 || row.GetProperty("pageIndex").GetInt32() != 0) throw new InvalidDataException();
            var box = row.GetProperty("mediaBox");
            if (box.GetProperty("left").GetDouble() != 0 || box.GetProperty("bottom").GetDouble() != 0 || box.GetProperty("right").GetDouble() != 612 || box.GetProperty("top").GetDouble() != 792 || row.GetProperty("maxInputBytes").GetInt64() != 4096 || row.GetProperty("maxOutputBytes").GetInt64() != 4096 || !row.GetProperty("leaveOpen").GetBoolean() || row.GetProperty("scratchBytes").GetInt64() != 0) throw new InvalidDataException();
            foreach (var name in new[] { "inputBytes", "outputBytes" }) if (row.GetProperty(name).GetInt64() is < 1 or > 4096) throw new InvalidDataException();
            foreach (var name in new[] { "inputSha256", "outputSha256" }) if (row.GetProperty(name).GetString() is not { Length: 64 } digest || digest.Any(c => c is not (>= '0' and <= '9' or >= 'A' and <= 'F'))) throw new InvalidDataException();
            foreach (var name in new[] { "elapsedTicks", "cpuTicks", "allocatedBytes" }) if (row.GetProperty(name).GetInt64() < 0) throw new InvalidDataException();
            if (row.GetProperty("capturedUtc").GetDateTimeOffset().Offset != TimeSpan.Zero ||
                string.IsNullOrWhiteSpace(row.GetProperty("runtimeVersion").GetString()) ||
                row.GetProperty("gcServer").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                row.GetProperty("stopwatchFrequency").GetInt64() <= 0 || row.GetProperty("isolation").GetString() != "not-configured") throw new InvalidDataException();
            var collections = row.GetProperty("gcCounts").EnumerateArray().ToArray();
            if (collections.Length != 3 || collections.Any(c => c.GetInt32() < 0)) throw new InvalidDataException();
            foreach (var name in new[] { "startupTicks", "observer", "managedHeap" }) if (row.GetProperty(name).ValueKind != JsonValueKind.Null) throw new InvalidDataException();
        }
    }

    private sealed record Counter(string status, long? bytes, string? reason);
    private static Counter ReadCounter(Func<long> read)
    {
        try { return new("measured", read(), null); }
        catch (Exception) { return new("unavailable", null, "CounterUnavailable"); }
    }
    private static async Task Observe(IChildProcess child, ChildStatus result, StreamWriter file, long started, CancellationToken stop, Action overrun)
    {
        long previous = 0;
        async Task Sample()
        {
            if (result.observerRecords >= ObserverLimit) { overrun(); return; }
            var timestamp = Stopwatch.GetTimestamp() - started;
            Counter working; Counter privateBytes; Counter peak;
            try { child.Refresh(); working = ReadCounter(() => child.WorkingSet64); privateBytes = ReadCounter(() => child.PrivateMemorySize64); peak = ReadCounter(() => child.PeakWorkingSet64); }
            catch (Exception) { working = privateBytes = peak = new("unavailable", null, "ProcessUnavailable"); }
            await file.WriteLineAsync(JsonSerializer.Serialize(new { timestampTicks = timestamp, intervalTicks = timestamp - previous, requestedIntervalMilliseconds = 10, workingSet = working, privateBytes, peakWorkingSet = peak }));
            previous = timestamp;
            result.observerRecords++;
            if (working.bytes is long ws) result.sampledWorkingSetMaxBytes = Math.Max(result.sampledWorkingSetMaxBytes ?? 0, ws);
            if (privateBytes.bytes is long pb) result.sampledPrivateBytesMaxBytes = Math.Max(result.sampledPrivateBytesMaxBytes ?? 0, pb);
            if (peak.bytes is long pk) result.osReportedPeakWorkingSetBytes = Math.Max(result.osReportedPeakWorkingSetBytes ?? 0, pk);
        }
        await Sample();
        try
        {
            while (!child.HasExited && !stop.IsCancellationRequested)
            {
                await Task.Delay(10, stop);
                await Sample();
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        await Sample();
    }

    private static object[] SourceIdentities()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException();
        var fixedFiles = new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/PdfLibrary.Core/packages.lock.json", "tests/PdfLibrary.Core.Tests/packages.lock.json", "tests/PdfLibrary.Web.Tests/packages.lock.json", "tests/fixtures/I00/blank-letter.pdf" };
        var paths = fixedFiles.Concat(Directory.EnumerateFiles(Path.Combine(root.FullName, "src/PdfLibrary.Core"), "*.cs", SearchOption.TopDirectoryOnly).Select(p => Path.GetRelativePath(root.FullName, p)))
            .Concat(Directory.EnumerateFiles(Path.Combine(root.FullName, "tools/PdfLibrary.Measurements"), "*.cs", SearchOption.TopDirectoryOnly).Select(p => Path.GetRelativePath(root.FullName, p)));
        return paths.Select(path => { var bytes = File.ReadAllBytes(Path.Combine(root.FullName, path)); return (object)new { path, sha256 = Convert.ToHexString(SHA256.HashData(bytes)), bytes = bytes.Length }; }).ToArray();
    }
}
