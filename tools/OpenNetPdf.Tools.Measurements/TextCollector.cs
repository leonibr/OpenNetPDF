using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using System.Text.Json;
using OpenNetPdf;

internal static class TextCollector
{
    internal sealed record PreparedInput(byte[] Font, byte[]? Output, string? Text, JsonElement Recipe, object? Host = null);

    internal static bool IsProfile(string profile) => profile is "register-only" or "short-none" or "short-flate" or
        "latin95-none" or "latin95-flate" or "long4096-none" or "long4096-flate";

    internal static PreparedInput Load(string profile)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        var directory = Path.Combine(root.FullName, "tests", "fixtures", "I11");
        byte[] Read(string name, int length, string hash)
        {
            var path = Path.Combine(directory, name);
            for (FileSystemInfo? entry = new FileInfo(path); entry is not null;
                 entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent)
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            using var stream = File.OpenRead(path);
            if (stream.Length != length) throw new InvalidDataException();
            var bytes = new byte[length]; stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) != hash)
                throw new InvalidDataException();
            return bytes;
        }
        var font = Read("ABeeZee-Regular.ttf", 46016, "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9");
        var manifestPath = Path.Combine(directory, "text-measurement-profiles.json");
        var length = checked((int)new FileInfo(manifestPath).Length);
        if (length > 1048576) throw new InvalidDataException();
        using var manifest = JsonDocument.Parse(Read("text-measurement-profiles.json", length,
            "29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0"));
        var recipe = manifest.RootElement.GetProperty("profiles").EnumerateArray()
            .Single(row => row.GetProperty("profile").GetString() == profile).Clone();
        var text = profile == "register-only" ? null : profile.StartsWith("short-", StringComparison.Ordinal) ? "H A!" :
            profile.StartsWith("latin95-", StringComparison.Ordinal) ? new string(Enumerable.Range(32, 95).Select(value => (char)value).ToArray()) : new string('H', 4096);
        return new(font, text is null ? null : new byte[262144], text, recipe, MultipageExperiment.Host());
    }

    internal static object Collect(string profile, PreparedInput input, string phase, int index, CancellationToken token, bool heap = false)
    {
        token.ThrowIfCancellationRequested();
        input.Output?.AsSpan().Clear();
        // Caller buffers, wrappers and options are prepared before all workflow counters.
        using var source = new MemoryStream(input.Font, writable: false);
        using var destination = input.Output is null ? null : new MemoryStream(input.Output, writable: true);
        destination?.SetLength(0);
        var buildOptions = new PdfBuildOptions();
        var fontOptions = new PdfFontOptions { LeaveOpen = true };
        var saveOptions = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = 262144,
            ContentCompression = profile.EndsWith("-flate", StringComparison.Ordinal) ? PdfContentCompression.Flate : PdfContentCompression.None };
        using var process = Process.GetCurrentProcess();
        var timings = new List<object>(6);
        var samples = heap ? new List<object>(5) : null;
        var capturedUtc = DateTimeOffset.UtcNow;
        var gcBefore = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var cpuBefore = process.TotalProcessorTime.Ticks;
        var allocationBefore = GC.GetTotalAllocatedBytes(precise: true);
        var wholeStarted = Stopwatch.GetTimestamp();
        void Probe(string stage, bool applicable = true)
        {
            if (!heap) return;
            token.ThrowIfCancellationRequested();
            var started = Stopwatch.GetTimestamp();
            long? bytes = null;
            string? reason = applicable ? null : "RegistrationOnly";
            if (applicable)
                try { bytes = GC.GetTotalMemory(forceFullCollection: false); }
                catch (Exception) { reason = "ManagedEstimateUnavailable"; }
            samples!.Add(new { stage, status = !applicable ? "NotApplicable" : bytes.HasValue ? "measured" : "unavailable",
                bytes, reason, timestampTicks = started - wholeStarted, probeTicks = Stopwatch.GetTimestamp() - started,
                gcCounts = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) } });
        }
        PdfDocumentBuilder? builder = null;
        int? outputBytes = null;
        void Window(string name, Action action)
        {
            token.ThrowIfCancellationRequested();
            var start = Stopwatch.GetTimestamp();
            action();
            if (!heap) timings.Add(new { name, elapsedTicks = Stopwatch.GetTimestamp() - start });
        }
        try
        {
            Probe("before-create");
            Window("create", () => builder = PdfDocumentBuilder.Create(buildOptions));
            PdfFont? font = null;
            Window("register", () => font = builder!.EmbedTrueTypeFont(source, fontOptions, token));
            Probe("after-register");
            if (input.Text is not null)
            {
                PdfPageBuilder? page = null;
                Window("add-page", () => page = builder!.AddPage(new PdfPageSize(612, 792)));
                Window("draw-text", () => page!.DrawText(font!, input.Text, 40m, 700m, 8m, token));
                Probe("after-draw");
                Window("save", () => { builder!.Save(destination!, saveOptions, token); outputBytes = checked((int)destination!.Length); });
                Probe("after-save");
            }
            else { Probe("after-draw", false); Probe("after-save", false); }
            Window("cleanup", () => { builder!.Dispose(); builder = null; source.Dispose(); destination?.Dispose(); });
        }
        finally { builder?.Dispose(); }
        GC.KeepAlive(input.Font); GC.KeepAlive(input.Output); GC.KeepAlive(input.Recipe); GC.KeepAlive(input.Text);
        Probe("after-cleanup");
        GC.KeepAlive(input.Font); GC.KeepAlive(input.Output); GC.KeepAlive(input.Recipe); GC.KeepAlive(input.Text);
        var elapsedTicks = Stopwatch.GetTimestamp() - wholeStarted;
        var cpuTicks = process.TotalProcessorTime.Ticks - cpuBefore;
        var allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocationBefore;
        var gcCounts = new[] { GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2] };
        // Projection, output hashing and recipe validation are outside all counters.
        var outputSha256 = outputBytes is null ? null : Convert.ToHexString(SHA256.HashData(input.Output!.AsSpan(0, outputBytes.Value)));
        if (outputBytes is not null && (outputBytes != input.Recipe.GetProperty("expectedOutputBytes").GetInt32() ||
            outputSha256 != input.Recipe.GetProperty("expectedOutputSha256").GetString())) throw new InvalidDataException();
        return new
        {
            schemaVersion = 7, recordKind = heap ? "text-writer-heap" : "text-writer-timing", profile, phase, sampleIndex = index,
            processId = Environment.ProcessId, capturedUtc, runtimeVersion = Environment.Version.ToString(),
            host = input.Host,
            gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
            outcome = "success", fontBytes = input.Font.Length,
            fontSha256 = input.Recipe.GetProperty("fontSha256").GetString(), textCodeUnits = input.Text?.Length,
            fixtureManifestSha256 = "29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0",
            fixtureProofSha256 = "D74A7EB4E342D33964CBE06555A770DE686A18F568E0ECC57BB6ACC18613FA53",
            textUtf16BeSha256 = input.Recipe.GetProperty("textUtf16BeSha256"),
            cidBytes = input.Recipe.GetProperty("cidBytes"), cidSha256 = input.Recipe.GetProperty("cidSha256"),
            expectedExtractedTextSha256 = input.Recipe.GetProperty("expectedExtractedTextSha256"),
            compression = input.Recipe.GetProperty("compression"), pageBox = input.Recipe.GetProperty("pageBox"),
            x = input.Recipe.GetProperty("x"), y = input.Recipe.GetProperty("y"), fontSize = input.Recipe.GetProperty("fontSize"),
            fontFile2Bytes = input.Recipe.GetProperty("fontFile2Bytes"), cidMapBytes = input.Recipe.GetProperty("cidMapBytes"),
            toUnicodeBytes = input.Recipe.GetProperty("toUnicodeBytes"),
            declaredUsedFonts = input.Recipe.GetProperty("declaredUsedFonts"), declaredCommandCount = input.Recipe.GetProperty("declaredCommandCount"),
            buildOptions = input.Recipe.GetProperty("buildOptions"), fontOptions = input.Recipe.GetProperty("fontOptions"),
            saveOptions = input.Recipe.GetProperty("saveOptions"),
            outputBytes, outputSha256, operationTimings = heap ? null : timings,
            absentPhases = input.Text is null ? new { addPage = "RegistrationOnly", drawText = "RegistrationOnly", save = "RegistrationOnly" } : null,
            wholeWorkflow = heap ? null : (object)new { elapsedTicks, cpuTicks, cpuTickNanoseconds = 100, allocatedBytes, gcCounts },
            heapSamples = samples, heapReason = heap ? null : "TimingRun", timingReason = heap ? "HeapInstrumentedRun" : null,
            method = heap ? "GC.GetTotalMemory(false)" : null,
            heapQualification = heap ? "Process-wide managed estimate, not peak or library-only memory; caller buffers and fixed metadata are retained through the final probe. No forced collection." : null,
            actualAccountedStorageBytes = (long?)null,
            exactPrivateWork = (long?)null, privateCounterReason = "PrivateCounterUnavailable",
            callerRetention = new { fontCapacity = input.Font.Length, outputCapacity = input.Output?.Length,
                freshWrappersPerOperation = true, inputPositionBefore = 0, outputLengthBefore = input.Output is null ? (int?)null : 0,
                outputPositionBefore = input.Output is null ? (int?)null : 0, outputMayGrow = false,
                qualification = "Caller buffers, fixed recipe, options and fresh wrappers prepared before counters; output hash and projection after counters." },
            counterPlacement = "Instrumented writer-only workflow including elapsed-window delegates and records, token checks, and KeepAlive; no overhead subtraction. Caller preparation and reporting projection/hash validation are outside counters. Allocation is a process-wide cumulative managed allocation delta.",
            reportingTool = new { assemblyFile = MeasurementSummary.ReportingAssembly(), sourceIdentities = MeasurementSummary.ReportingSources(), sourceProof = "embedded-build-inputs" }
        };
    }
}
