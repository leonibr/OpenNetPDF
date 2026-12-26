using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class CapturedSummary
{
    private static void Require(bool condition) => MultipageEvidence.Require(condition);
    internal static int Run(string destination, bool ascii, bool xref = false, bool objects = false, bool revisions = false, bool texts = false, bool extractions = false)
    {
        Require((ascii ? 1 : 0) + (xref ? 1 : 0) + (objects ? 1 : 0) + (revisions ? 1 : 0) + (texts ? 1 : 0) + (extractions ? 1 : 0) <= 1);
        var schema = extractions ? 8 : texts ? 7 : revisions ? 6 : objects ? 5 : xref ? 4 : ascii ? 3 : 2;
        var family = extractions ? "extraction" : texts ? "text" : revisions ? "revision" : objects ? "object" : xref ? "xref" : ascii ? "ascii" : "flate";
        var directory = Path.GetFullPath(destination);
        MultipageExperiment.RejectReparse(directory);
        Require(!File.Exists(Path.Combine(directory, "summary.json")));
        var manifestBytes = Read(directory, "manifest.json", null, 4194304);
        using var document = JsonDocument.Parse(manifestBytes);
        var manifest = document.RootElement;
        Require(manifest.GetProperty("schemaVersion").GetInt32() == schema && manifest.GetProperty("recordKind").GetString() == family + "-experiment" && manifest.GetProperty("status").GetString() == "complete");
        var workload = manifest.GetProperty(texts || extractions ? "profile" : "workload").GetString()!;
        Require(extractions ? ExtractionCollector.IsProfile(workload) : texts ? TextCollector.IsProfile(workload) : revisions ? RevisionCollector.IsWorkload(workload) : objects ? ObjectCollector.IsWorkload(workload) : xref ? XrefCollector.IsWorkload(workload) : ascii ? AsciiCollector.IsWorkload(workload) : FlateCollector.IsWorkload(workload));
        var reader = extractions || revisions || objects || xref || ascii || FlateEvidence.ReaderOnly(workload); var refused = !extractions && !revisions && !objects && !xref && (ascii ? workload == "intermediate-limit" : workload == "expansion-limit");
        Require(manifest.GetProperty("completedChildren").GetInt32() == 15 && manifest.GetProperty("timingRecords").GetInt32() == 180 && manifest.GetProperty("heapObservations").GetInt32() == (extractions ? 35 : texts && workload == "register-only" ? 15 : 25) && manifest.GetProperty("warmObservations").GetInt32() == 150);
        var identities = manifest.GetProperty("files").EnumerateArray().ToArray();
        Require(identities.Length is > 60 and <= 512);
        var retained = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long remaining = 67108864;
        foreach (var identity in identities)
        {
            var path = identity.GetProperty("path").GetString()!;
            var length = identity.GetProperty("bytes").GetInt64(); Require(length >= 0 && length <= remaining);
            var bytes = Read(directory, path, length, Math.Min(4194304, remaining));
            Require(Hash(bytes) == identity.GetProperty("sha256").GetString() && retained.TryAdd(path, bytes));
            remaining -= length;
        }
        byte[] Input(string name) => retained.TryGetValue(name, out var bytes) ? bytes : throw new InvalidDataException();
        JsonElement Json(string name) { using var json = JsonDocument.Parse(Input(name)); return json.RootElement.Clone(); }
        var inventory = Json("compile-inputs.json"); Require(inventory.GetProperty("schemaVersion").GetInt32() == 2);
        var projects = inventory.GetProperty("projects").EnumerateArray().ToArray(); Require(projects.Length == 2);
        var sourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var toolInputs = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var projectNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            var name = project.GetProperty("project").GetString()!;
            Require(projectNames.Add(name) && name is "src/OpenNetPdf/OpenNetPdf.csproj" or "tools/OpenNetPdf.Tools.Measurements/OpenNetPdf.Tools.Measurements.csproj");
            Require(project.GetProperty("evaluation").GetString()!.Contains("Configuration=Release", StringComparison.Ordinal));
            var inputs = project.GetProperty("inputs").EnumerateArray().ToArray(); Require(inputs.Length is > 0 and <= 512);
            foreach (var item in inputs)
            {
                var path = item.GetProperty("path").GetString()!; var archive = item.GetProperty("archive").GetString()!;
                Require(sourcePaths.Add(path) && path.EndsWith(".cs", StringComparison.Ordinal) && archive == "sources/" + path);
                var prefix = name.StartsWith("tools/", StringComparison.Ordinal) ? "tools/OpenNetPdf.Tools.Measurements/" : "src/OpenNetPdf/";
                Require(path.StartsWith(prefix, StringComparison.Ordinal));
                var bytes = Input(archive); Require(bytes.LongLength == item.GetProperty("bytes").GetInt64() && Hash(bytes) == item.GetProperty("sha256").GetString());
                if (prefix.StartsWith("tools/", StringComparison.Ordinal)) Require(toolInputs.TryAdd(path, item));
            }
        }
        var generated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in inventory.GetProperty("sdkGenerated").EnumerateArray())
        {
            var path = item.GetProperty("path").GetString()!;
            Require(generated.Add(path) && item.GetProperty("archive").GetString() == "sources/" + path);
            var bytes = Input("sources/" + path);
            Require(bytes.LongLength == item.GetProperty("bytes").GetInt64() && Hash(bytes) == item.GetProperty("sha256").GetString());
        }
        var expectedGenerated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var projectPath in new[] { "src/OpenNetPdf", "tools/OpenNetPdf.Tools.Measurements" })
            foreach (var name in new[] { Path.GetFileName(projectPath) + ".AssemblyInfo.cs", Path.GetFileName(projectPath) + ".GlobalUsings.g.cs", ".NETCoreApp,Version=v10.0.AssemblyAttributes.cs" })
                expectedGenerated.Add(projectPath + "/obj/Release/net10.0/" + name);
        Require(generated.SetEquals(expectedGenerated));
        foreach (var path in retained.Keys.Where(p => p.EndsWith(".cs", StringComparison.Ordinal) &&
            (p.StartsWith("sources/src/OpenNetPdf/", StringComparison.Ordinal) || p.StartsWith("sources/tools/OpenNetPdf.Tools.Measurements/", StringComparison.Ordinal))))
            Require(sourcePaths.Contains(path[8..]) || generated.Contains(path[8..]));
        foreach (var name in new[] { "BlankPageParser.cs", "FlateContentCursor.cs", "PdfDocument.cs", "PdfDocumentBuilder.cs", "PdfDocumentInfo.cs", "PdfException.cs", "PdfLexer.cs", "PdfOpenOptions.cs", "PdfOptions.cs", "PdfPageInfo.cs", "PdfPageValues.cs", "ReaderBudget.cs", "VectorCompression.cs", "VectorContent.cs", "VectorContentParser.cs" }) Require(sourcePaths.Contains("src/OpenNetPdf/" + name));
        foreach (var name in new[] { "Program.cs", "FlateCollector.cs", "FlateReaderCollector.cs", "FlateEvidence.cs", "FlateSources.cs", "FlatePayload.cs", "FlatePreflight.cs", "FlateExperiment.cs", "VectorCollector.cs", "ProcessExperiment.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
        foreach (var path in new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/OpenNetPdf/OpenNetPdf.csproj", "src/OpenNetPdf/packages.lock.json", "tools/OpenNetPdf.Tools.Measurements/OpenNetPdf.Tools.Measurements.csproj", "tests/OpenNetPdf.Tests.Core/OpenNetPdf.Tests.Core.csproj", "tests/OpenNetPdf.Tests.Core/packages.lock.json", "tests/OpenNetPdf.Tests.Web/packages.lock.json", "docs/implementation/evidence/I06-00-runtime-provenance.json", "docs/implementation/evidence/I06-codec-source-supplement.json", "docs/architecture/decisions/I06-codec-workspace.md", "docs/architecture/decisions/I06-runtime-codec-findings.md" }) Input("sources/" + path);
        foreach (var name in new[] { "ZLibStream.cs", "DeflateStream.cs", "Inflater.cs", "SharedArrayPool.cs", "pal_zlib.c", "zlib_allocator_win.c", "inflate.c", "inflate.h", "inftrees.h" }) Input("sources/docs/implementation/evidence/I06-00-runtime-sources/" + name);
        Input("runtime/System.IO.Compression.dll"); Input("runtime/System.IO.Compression.Native.dll"); Input("binaries/PdfLibrary.Core.dll");
        var toolBinaryHash = Hash(Input("binaries/PdfLibrary.Measurements.dll"));
        RevisionCollector.PreparedInput? revisionInput = null;
        TextCollector.PreparedInput? textInput = null;
        ExtractionCollector.PreparedInput? extractionInput = null;
        if (extractions)
        {
            foreach (var name in new[] { "ExtractionCollector.cs", "ExtractionResultDigest.cs", "ExtractionEvidence.cs", "ExtractionPreflight.cs", "ExtractionProofPartition.cs", "ExtractionExperiment.cs", "ExtractionSummary.cs", "CapturedSummary.cs", "ProcessExperiment.cs", "FlateSources.cs", "MeasurementSummary.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
            extractionInput = ExtractionSummary.ValidateFixtureProvenance(workload, Input, sourcePaths, retained.Keys);
            Require(manifest.GetProperty("heapWorkflows").GetInt32() == 5);
        }
        else if (texts)
        {
            foreach (var name in new[] { "TextCollector.cs", "TextEvidence.cs", "TextPreflight.cs", "TextExperiment.cs", "TextSummary.cs", "CapturedSummary.cs", "MeasurementSummary.cs", "ProcessExperiment.cs", "FlateSources.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
            textInput = TextSummary.ValidateFixtureProvenance(workload, Input, sourcePaths);
            Require(manifest.GetProperty("heapWorkflows").GetInt32() == 5);
        }
        else if (revisions)
        {
            foreach (var name in new[] { "RevisionCollector.cs", "RevisionEvidence.cs", "RevisionPreflight.cs", "RevisionSummary.cs", "CapturedSummary.cs", "AsciiSummary.cs", "AsciiPreflight.cs", "FlateExperiment.cs", "ProcessExperiment.cs", "FlateReaderCollector.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
            foreach (var name in new[] { "RevisionParser.cs", "BlankPageParser.cs", "XrefStreamParser.cs", "ObjectStreamParser.cs", "ObjectStreamCollections.cs", "PdfTextReader.cs", "PdfLexer.cs", "ReaderBudget.cs" }) Require(sourcePaths.Contains("src/OpenNetPdf/" + name));
            revisionInput = RevisionSummary.ValidateFixtureProvenance(workload, Input);
            AsciiSummary.ValidateHarnessProvenance(Input, runtimeVersion: inventory.GetProperty("runtime").GetProperty("frameworkVersion").GetString()!);
        }
        else if (objects)
        {
            foreach (var name in new[] { "ObjectCollector.cs", "ObjectEvidence.cs", "ObjectPreflight.cs", "ObjectSummary.cs", "CapturedSummary.cs", "AsciiSummary.cs", "AsciiPreflight.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
            foreach (var name in new[] { "ObjectStreamParser.cs", "ObjectStreamCollections.cs", "PdfTextReader.cs", "XrefStreamParser.cs", "FilterChainContentCursor.cs", "AsciiHexContentCursor.cs", "Ascii85ContentCursor.cs", "DecodedVectorTokenCursor.cs" }) Require(sourcePaths.Contains("src/OpenNetPdf/" + name));
            ObjectSummary.ValidateFixtureProvenance(workload, Input);
            AsciiSummary.ValidateHarnessProvenance(Input, runtimeVersion: inventory.GetProperty("runtime").GetProperty("frameworkVersion").GetString()!);
        }
        else if (xref)
        {
            foreach (var name in new[] { "XrefCollector.cs", "XrefEvidence.cs", "XrefPreflight.cs", "XrefSummary.cs", "CapturedSummary.cs", "AsciiSummary.cs", "AsciiPreflight.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
            foreach (var name in new[] { "XrefStreamParser.cs", "FilterChainContentCursor.cs", "AsciiHexContentCursor.cs", "Ascii85ContentCursor.cs", "DecodedVectorTokenCursor.cs" }) Require(sourcePaths.Contains("src/OpenNetPdf/" + name));
            XrefSummary.ValidateFixtureProvenance(workload, Input);
            AsciiSummary.ValidateHarnessProvenance(Input, runtimeVersion: inventory.GetProperty("runtime").GetProperty("frameworkVersion").GetString()!);
        }
        else if (ascii)
        {
            foreach (var name in new[] { "AsciiCollector.cs", "AsciiEvidence.cs", "AsciiPreflight.cs" }) Require(toolInputs.ContainsKey("tools/OpenNetPdf.Tools.Measurements/" + name));
            foreach (var name in new[] { "FilterChainContentCursor.cs", "AsciiHexContentCursor.cs", "Ascii85ContentCursor.cs", "DecodedVectorTokenCursor.cs" })
                Require(sourcePaths.Contains("src/OpenNetPdf/" + name));
            foreach (var name in new[] { "author-ascii-measurement-fixtures.py", $"measurement-{workload}.pdf", $"measurement-{workload}-provenance.json", "measurement-chain-members-provenance.json" }) Input("sources/tests/fixtures/I07/" + name);
            AsciiSummary.ValidateHarnessProvenance(Input, runtimeVersion: inventory.GetProperty("runtime").GetProperty("frameworkVersion").GetString()!);
        }
        else
            foreach (var name in new[] { "author-flate-measurement-fixtures.py", "measurement-tiff-dense.pdf", "measurement-tiff-dense-provenance.json", "measurement-png-mixed-dense.pdf", "measurement-png-mixed-dense-provenance.json", "measurement-incompressible-read.pdf", "measurement-incompressible-read-provenance.json", "measurement-expansion-read.pdf", "measurement-expansion-read-provenance.json" }) Input("sources/tests/fixtures/I06/" + name);
        var environment = Json("environment.json");
        Require(environment.GetProperty("schemaVersion").GetInt32() == schema && environment.GetProperty(texts || extractions ? "profile" : "workload").GetString() == workload && environment.GetProperty("cpuTickNanoseconds").GetInt32() == 100 && environment.GetProperty("stopwatchFrequency").GetInt64() > 0);
        foreach (var (name, value) in new[] { ("concurrency", 1), ("watchdogSeconds", 120), ("observerIntervalMilliseconds", 10), ("pipeLimitBytes", 1048576), ("observerLimit", 10000) }) Require(environment.GetProperty(name).GetInt32() == value);
        Require(JsonElement.DeepEquals(manifest.GetProperty("before"), environment.GetProperty("before")) && manifest.GetProperty("after").ValueKind == JsonValueKind.Object);
        if (texts || extractions)
            foreach (var field in new[] { "os", "architecture", "runtimeVersion", "gcServer" })
                Require(JsonElement.DeepEquals(manifest.GetProperty("after").GetProperty(field), manifest.GetProperty("before").GetProperty(field)));
        var runtime = inventory.GetProperty("runtime");
        var runtimeReceipt = Json("sources/docs/implementation/evidence/I06-00-runtime-provenance.json");
        Require(runtime.GetProperty("frameworkVersion").GetString() == environment.GetProperty("before").GetProperty("runtimeVersion").GetString() &&
            runtimeReceipt.GetProperty("observedRuntime").GetString() == runtime.GetProperty("frameworkVersion").GetString());
        foreach (var (property, name) in new[] { ("compressionManagedArchive", "System.IO.Compression.dll"), ("compressionNativeArchive", "System.IO.Compression.Native.dll") })
        {
            Require(runtime.GetProperty(property).GetString() == "runtime/" + name);
            var selected = runtimeReceipt.GetProperty("installedBinaryFiles").EnumerateArray().Where(item => Path.GetFileName(item.GetProperty("path").GetString()) == name).ToArray();
            Require(selected.Length == 1);
            var bytes = Input("runtime/" + name);
            Require(selected[0].GetProperty("bytes").GetInt64() == bytes.LongLength && selected[0].GetProperty("sha256").GetString() == Hash(bytes));
        }
        var runtimeSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in runtimeReceipt.GetProperty("sourceFiles").EnumerateArray())
        {
            var path = source.GetProperty("path").GetString()!;
            Require(runtimeSources.Add(path));
            var bytes = Input("sources/" + path);
            Require(source.GetProperty("bytes").GetInt64() == bytes.LongLength && source.GetProperty("sha256").GetString() == Hash(bytes));
        }
        Require(runtimeSources.SetEquals(new[] { "ZLibStream.cs", "DeflateStream.cs", "Inflater.cs", "SharedArrayPool.cs", "pal_zlib.c", "zlib_allocator_win.c", "inflate.c", "inflate.h", "inftrees.h" }.Select(name => "docs/implementation/evidence/I06-00-runtime-sources/" + name)));
        var preflight = Input(texts ? "sources/tests/fixtures/I11/ABeeZee-Regular.ttf" : "preflight.pdf"); var inputHash = Hash(preflight);
        var validation = Json("preflight-validation.json"); Require(validation.GetProperty("schemaVersion").GetInt32() == schema && validation.GetProperty(texts || extractions ? "profile" : "workload").GetString() == workload);
        if (extractions) ExtractionSummary.ValidatePreflight(extractionInput!, workload, preflight, validation);
        else if (texts) TextSummary.ValidatePreflight(workload, textInput!, validation);
        else if (revisions) RevisionSummary.ValidatePreflight(revisionInput!, preflight, validation);
        else if (objects) ObjectSummary.ValidatePreflight(workload, preflight, validation);
        else if (xref) XrefSummary.ValidatePreflight(workload, preflight, validation);
        else if (ascii) AsciiSummary.ValidatePreflight(workload, preflight, validation);
        else ValidatePreflight(workload, preflight, validation);
        var children = manifest.GetProperty("children").EnumerateArray().ToArray(); Require(children.Length == 15);
        var operations = new List<JsonElement>(180); var heaps = new List<JsonElement>(5); var statuses = new List<JsonElement>(15); var observers = new List<object>(15);
        
        for (var childIndex = 0; childIndex < 15; childIndex++)
        {
            var prefix = $"child-{childIndex:D2}"; var status = Json(prefix + ".status.json");
            Require(JsonElement.DeepEquals(status, children[childIndex]));
            var mode = "--" + (extractions ? "extract" : family) + (childIndex < 5 ? "-single" : childIndex < 10 ? "-warm" : "-heap");
            var pid = status.GetProperty("processId").GetInt32();
            Require(pid > 0 && status.GetProperty("childIndex").GetInt32() == childIndex && status.GetProperty("mode").GetString() == mode && status.GetProperty("status").GetString() == "complete" && status.GetProperty("cleanupComplete").GetBoolean() && status.GetProperty("exitCode").GetInt32() == 0);
            foreach (var name in new[] { "startupTicks", "firstRecordArrivalTicks", "launchCallTicks" }) Require(status.GetProperty(name).GetInt64() >= 0);
            Require(status.GetProperty("stopwatchFrequency").GetInt64() == environment.GetProperty("stopwatchFrequency").GetInt64());
            var stderr = Encoding.UTF8.GetString(Input(prefix + ".stderr.txt")).Split('\n', StringSplitOptions.RemoveEmptyEntries); Require(stderr.Length == 1);
            using (var ready = JsonDocument.Parse(stderr[0])) Require(ready.RootElement.EnumerateObject().Count() == 3 && ready.RootElement.GetProperty("schemaVersion").GetInt32() == 1 && ready.RootElement.GetProperty("recordKind").GetString() == "ready" && ready.RootElement.GetProperty("processId").GetInt32() == pid);
            var lines = Encoding.UTF8.GetString(Input(prefix + ".stdout.jsonl")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (extractions) ExtractionEvidence.ValidateRecords(lines, mode, pid, workload, extractionInput);
            else if (texts) TextEvidence.ValidateRecords(lines, mode, pid, workload, textInput);
            else if (revisions) RevisionEvidence.ValidateRecords(lines, mode, pid, workload, revisionInput);
            else if (objects) ObjectEvidence.ValidateRecords(lines, mode, pid, workload);
            else if (xref) XrefEvidence.ValidateRecords(lines, mode, pid, workload);
            else if (ascii) AsciiEvidence.ValidateRecords(lines, mode, pid, workload);
            else FlateEvidence.ValidateRecords(lines, mode, pid, workload);
            Require(status.GetProperty("operationRecords").GetInt32() == lines.Length);
            foreach (var line in lines)
            {
                using var json = JsonDocument.Parse(line); var row = json.RootElement.Clone();
                Require(row.GetProperty(texts ? "fontSha256" : "inputSha256").GetString() == inputHash && row.GetProperty(texts ? "fontBytes" : "inputBytes").GetInt64() == preflight.Length);
                Require(row.GetProperty("runtimeVersion").GetString() == environment.GetProperty("before").GetProperty("runtimeVersion").GetString() && row.GetProperty("gcServer").GetBoolean() == environment.GetProperty("before").GetProperty("gcServer").GetBoolean() && row.GetProperty("stopwatchFrequency").GetInt64() == environment.GetProperty("stopwatchFrequency").GetInt64());
                if (texts || extractions)
                    foreach (var field in new[] { "os", "architecture", "runtimeVersion", "gcServer" })
                        Require(JsonElement.DeepEquals(row.GetProperty("host").GetProperty(field), environment.GetProperty("before").GetProperty(field)));
                var reporter = row.GetProperty("reportingTool"); Require(reporter.GetProperty("sourceProof").GetString() == "embedded-build-inputs");
                var assembly = reporter.GetProperty("assemblyFile"); Require(assembly.GetProperty("status").GetString() == "measured" && assembly.GetProperty("sha256").GetString() == toolBinaryHash && assembly.GetProperty("bytes").GetInt64() == Input("binaries/PdfLibrary.Measurements.dll").LongLength);
                var supplied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var source in reporter.GetProperty("sourceIdentities").EnumerateArray())
                {
                    var path = source.GetProperty("path").GetString()!; Require(supplied.Add(path) && toolInputs.TryGetValue(path, out _));
                    var archived = Input("sources/" + path); Require(source.GetProperty("bytes").GetInt64() == archived.LongLength && source.GetProperty("sha256").GetString() == Hash(archived));
                }
                Require(supplied.SetEquals(toolInputs.Keys));
                if (texts || extractions) { /* Dedicated record validator already checked complete declared recipe and private-null accounting. */ }
                else if (revisions) RevisionSummary.ValidateAccounting(workload, row);
                else if (objects) ObjectSummary.ValidateAccounting(workload, row);
                else if (xref) XrefSummary.ValidateAccounting(workload, row);
                else if (ascii) AsciiSummary.ValidateAccounting(workload, row);
                else ValidateAccounting(workload, row, preflight);
                if (childIndex < 10) operations.Add(row); else heaps.Add(row);
            }
            var samples = Encoding.UTF8.GetString(Input(prefix + ".observer.jsonl")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => { using var json = JsonDocument.Parse(line); return json.RootElement.Clone(); }).ToArray();
            Require(samples.Length is > 0 and <= 10000 && status.GetProperty("observerRecords").GetInt32() == samples.Length);
            long previous = 0; var maxima = new Dictionary<string, long?> { ["workingSet"] = null, ["privateBytes"] = null, ["peakWorkingSet"] = null };
            foreach (var sample in samples)
            {
                var timestamp = sample.GetProperty("timestampTicks").GetInt64(); Require(timestamp >= previous && sample.GetProperty("intervalTicks").GetInt64() == timestamp - previous && sample.GetProperty("requestedIntervalMilliseconds").GetInt32() == 10); previous = timestamp;
                foreach (var name in maxima.Keys.ToArray())
                {
                    var counter = sample.GetProperty(name);
                    if (counter.GetProperty("status").GetString() == "measured") { var value = counter.GetProperty("bytes").GetInt64(); Require(value >= 0 && counter.GetProperty("reason").ValueKind == JsonValueKind.Null); maxima[name] = Math.Max(maxima[name] ?? 0, value); }
                    else Require(counter.GetProperty("status").GetString() == "unavailable" && counter.GetProperty("bytes").ValueKind == JsonValueKind.Null && !string.IsNullOrWhiteSpace(counter.GetProperty("reason").GetString()));
                }
            }
            foreach (var (key, name) in new[] { ("workingSet", "sampledWorkingSetMaxBytes"), ("privateBytes", "sampledPrivateBytesMaxBytes"), ("peakWorkingSet", "osReportedPeakWorkingSetBytes") }) Require(status.GetProperty(name).ValueKind == JsonValueKind.Null ? maxima[key] is null : maxima[key] == status.GetProperty(name).GetInt64());
            observers.Add(new { processId = pid, samplesAndUnavailableReasons = samples }); statuses.Add(status);
        }
        var cold = operations.Where(r => r.GetProperty("phase").GetString() == "cold").ToArray(); var warm = operations.Where(r => r.GetProperty("phase").GetString() == "warm").ToArray(); var warmup = operations.Where(r => r.GetProperty("phase").GetString() == "warmup").ToArray();
        Require(cold.Length == 5 && warm.Length == 150 && warmup.Length == 25 && heaps.Count == 5);
        var windows = extractions ? new[] { "open", "extract-a", "extract-b", "search", "consume-results", "cleanup" } : texts ? workload == "register-only" ? new[] { "create", "register", "cleanup" } : new[] { "create", "register", "add-page", "draw-text", "save", "cleanup" } : reader ? refused ? new[] { "input-wrap", "open", "cleanup" } : ["input-wrap", "open", "inspect", "cleanup"] : VectorEvidence.Windows;
        var stages = extractions ? new[] { "before-open", "after-open", "after-extract-a", "after-extract-b", "after-search", "after-owner-dispose", "after-results-release" } : texts ? new[] { "before-create", "after-register", "after-draw", "after-save", "after-cleanup" } : reader ? new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" } : VectorEvidence.Stages;
        var summary = new
        {
            schemaVersion = schema, recordKind = family + "-summary", workload, outcome = refused ? "expected-refusal" : "success",
            manifestSha256 = Hash(manifestBytes), inputFiles = identities, compileInventory = inventory,
            provenanceKind = manifest.TryGetProperty("provenanceKind", out var provenance) ? provenance.GetString() : "retained-operator-capture",
            measuredSource = new { archives = identities.Where(i => i.GetProperty("path").GetString()!.StartsWith("sources/", StringComparison.Ordinal)).ToArray(),
                binaries = identities.Where(i => i.GetProperty("path").GetString()!.StartsWith("binaries/", StringComparison.Ordinal) || i.GetProperty("path").GetString()!.StartsWith("runtime/", StringComparison.Ordinal)).ToArray(),
                sourceBytes = "available", authenticity = "Retained operator-declared byte identities; not authenticated compilation or native binary lineage." },
            reportingTool = new { assemblyFile = MeasurementSummary.ReportingAssembly(), sourceIdentities = MeasurementSummary.ReportingSources(), sourceProof = "embedded-build-inputs" },
            environment, before = manifest.GetProperty("before"), after = manifest.GetProperty("after"), fixture = new { inputSha256 = inputHash, inputBytes = preflight.Length, validation },
            contentAccounting = texts || extractions ? (object)new { actualAccountedStorageBytes = (long?)null, exactPrivateWork = (long?)null, reason = "PrivateCounterUnavailable" } : operations[0].GetProperty("contentAccounting"),
            groups = new { cold = Counters(cold, windows), warm = Counters(warm, windows), warmup = Counters(warmup, windows), warmupExcludedFromSteadyState = true,
                warmProcesses = warm.Chunk(30).Select((rows, instance) => new { childIndex = instance + 5, processId = rows[0].GetProperty("processId").GetInt32(), counters = Counters(rows, windows) }).ToArray() },
            parent = new { startupTicks = Stats(statuses.Select(s => s.GetProperty("startupTicks").GetInt64()).ToArray()), firstRecordArrivalTicks = Stats(statuses.Select(s => s.GetProperty("firstRecordArrivalTicks").GetInt64()).ToArray()), launchCallTicks = Stats(statuses.Select(s => s.GetProperty("launchCallTicks").GetInt64()).ToArray()), capturedCost = manifest.GetProperty("parentCost") }, observers,
            heap = new { status = "separately-instrumented", method = "GC.GetTotalMemory(false)", stages = stages.Select((stage, i) => { var samples = heaps.Select(h => h.GetProperty("heapSamples")[i]).ToArray(); return new { stage, estimates = Stats(samples.Where(s => s.GetProperty("status").GetString() == "measured").Select(s => s.GetProperty("bytes").GetInt64()).ToArray()), unavailable = samples.Count(s => s.GetProperty("status").GetString() != "measured"), samples }; }).ToArray() },
            methods = new { median = "Middle sorted value or arithmetic mean of middle pair", p95 = "Nearest rank ceil(0.95*n), one-based", elapsedUnit = "Stopwatch ticks", cpuUnit = "100ns ticks", allocationUnit = "bytes" },
            limitations = new[] { "No pooling across source groups/workloads/refusal and success; all warmups/outliers retained.", "CPU zero deltas reflect counter granularity; per-phase CPU/allocations unmeasured.", "Instrumentation, caller retention, runtime/global pools/native/GC costs remain present; no true-peak/process-cap/G02 target claim.", "Source declarations and operator capture are not cryptographic build attestation; historical identities validated against their retained set, never today's source names.", "Trusted evidence path guards are not a hostile concurrent filesystem race guarantee." }
        };
        var summaryBytes = JsonSerializer.SerializeToUtf8Bytes(summary);
        if (extractions || texts || revisions || objects || xref)
        {
            var projected = System.Text.Json.Nodes.JsonNode.Parse(summaryBytes)!.AsObject();
            projected[extractions ? "extractionProfile" : texts ? "textProfile" : revisions ? "revisionProfile" : objects ? "objectProfile" : "indexProfile"] = System.Text.Json.Nodes.JsonNode.Parse(validation.GetRawText());
            if (texts || extractions)
                foreach (var stage in projected["heap"]!["stages"]!.AsArray())
                {
                    var samples = stage!["samples"]!.AsArray();
                    var notApplicable = samples.Count(sample => sample!["status"]!.GetValue<string>() == "NotApplicable");
                    stage["unavailable"] = samples.Count(sample => sample!["status"]!.GetValue<string>() == "unavailable");
                    stage["notApplicable"] = notApplicable;
                    stage["notApplicableReason"] = notApplicable == 0 ? null : "RegistrationOnly";
                }
            summaryBytes = JsonSerializer.SerializeToUtf8Bytes(projected);
        }
        MultipageExperiment.WriteNew(directory, "summary.json", summaryBytes);
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = schema, recordKind = family + "-summary-status", status = "complete", workload, timingRecords = 180, heapObservations = extractions ? 35 : texts && workload == "register-only" ? 15 : 25 }));
        return 0;
    }

    private static void ValidateAccounting(string workload, JsonElement row, byte[] preflight)
    {
        var reader = FlateEvidence.ReaderOnly(workload); var accounting = row.GetProperty("contentAccounting");
        var compressed = reader || workload.StartsWith("flate-", StringComparison.Ordinal);
        var content = workload.EndsWith("dense", StringComparison.Ordinal) ? 59997 : reader ? 60038 : 36;
        Require(accounting.GetProperty("C").GetInt32() == (compressed ? FlatePayload.Member(preflight).Length : content));
        if (!reader)
        {
            Require(accounting.GetProperty("U").GetInt32() == content && accounting.GetProperty("P").ValueKind == JsonValueKind.Null && accounting.GetProperty("R").ValueKind == JsonValueKind.Null && accounting.GetProperty("writerAcceptedContentBytesPerPdf").GetInt32() == (compressed ? 2 * content : content));
            Require(row.GetProperty("compression").GetString() == (compressed ? "Flate" : "None"));
        }
        else
        {
            var predicted = workload is "tiff-dense" or "png-mixed-dense";
            Require(accounting.GetProperty("actualAcceptedBytes").ValueKind == JsonValueKind.Null && accounting.GetProperty("exactPrivateWork").ValueKind == JsonValueKind.Null);
            if (predicted) Require(accounting.GetProperty("U").ValueKind == JsonValueKind.Null && accounting.GetProperty("P").GetInt32() == (workload == "tiff-dense" ? 59997 : 79996) && accounting.GetProperty("R").GetInt32() == 59997 && accounting.GetProperty("rows").GetInt32() == 19999);
            else Require(accounting.GetProperty("U").GetInt32() == 60038 && accounting.GetProperty("P").ValueKind == JsonValueKind.Null && accounting.GetProperty("R").ValueKind == JsonValueKind.Null && accounting.GetProperty("rows").ValueKind == JsonValueKind.Null);
            var options = row.GetProperty("finiteOptions");
            foreach (var (name, value) in new[] { ("MaxAccountedStorageBytes", 134217728L), ("MaxWorkPerOperation", 10000000L), ("MaxLifetimeWork", 100000000L), ("MaxLifetimeContentBytes", 536870912L), ("MaxPredictorRowBytes", 1048576L), ("MaxPages", 10000L), ("MaxIndirectObjects", 250000L), ("MaxDirectNesting", 64L), ("MaxReferenceTraversalDepth", 128L), ("MaxTokenBytes", 1048576L), ("MaxCollectionEntries", 100000L), ("MaxDocumentInfoBytes", 65536L), ("MaxContentOperatorsPerPage", 100000L), ("MaxGraphicsStateDepth", 64L) }) Require(options.GetProperty(name).GetInt64() == value);
            Require(options.GetProperty("MaxContentBytesPerStream").GetInt64() == (workload == "expansion-limit" ? 32 : 67108864) && options.GetProperty("deadlineSeconds").GetDouble() == 30 && row.GetProperty("maxInputBytes").GetInt32() == 262144);
        }
    }

    private static void ValidatePreflight(string workload, byte[] pdf, JsonElement validation)
    {
        var reader = FlateEvidence.ReaderOnly(workload);
        var profile = workload.EndsWith("dense", StringComparison.Ordinal) ? "dense" : "simple";
        if (!reader && workload.StartsWith("none-", StringComparison.Ordinal))
        {
            VectorCollector.ValidatePayload(pdf, profile);
            Require(validation.GetProperty("expectedBytes").GetInt32() == VectorCollector.ContentBytes(profile) && validation.GetProperty("expectedHash").GetString() == VectorCollector.ContentHash(profile)); return;
        }
        var (length, hash) = workload switch
        {
            "tiff-dense" => (59997, "37008DC0DA975057AE3D076CCECFEAB3326B202CC2D4BFF156C1624B5E910E10"),
            "png-mixed-dense" => (79996, "1EBE7BF5B378C53941FBFD425AD48493423ECD5E10B92DFF66002931C56E47D9"),
            "incompressible-read" => (60038, "AA3C84831E3970EA4504B486BF17B2A708916B4C7740BFE1D5090AD376C50B49"),
            "expansion-read" or "expansion-limit" => (60038, "25F2DC55770D3A7D293819AD715FB17AC3FF93E71C1120E541E0281B73B7A90F"),
            _ => (VectorCollector.ContentBytes(profile), VectorCollector.ContentHash(profile))
        };
        if (reader) Require(Hash(pdf) == (workload == "tiff-dense" ? "231EEBA502B7C21D61AC97104C9ED1B76837AA850DBEC2010210C96742F25084" : workload == "png-mixed-dense" ? "72545AD632CC88DDE10797CAAE9CE713DA1A05B79AEBA22003560AD71AD23178" : workload == "incompressible-read" ? "BD3484F8FA454B37AB241D9E55C1AA4DD87D55CD02AC847A761D77BEA5F22AF4" : "0386D857EFEDB898DA21A687CAD156EB082FB5E8E6F668F7F5942C18E0BD7FAE"));
        var member = FlatePayload.Member(pdf).ToArray();
        using var source = new MemoryStream(member, writable: false);
        using var codec = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        var decoded = new byte[length]; codec.ReadExactly(decoded);
        Span<byte> quarantine = stackalloc byte[1]; Require(codec.Read(quarantine) == 0 && source.Position == source.Length);
        Require(Hash(decoded) == hash && validation.GetProperty("expectedBytes").GetInt32() == length && validation.GetProperty("expectedHash").GetString() == hash && validation.GetProperty("decodedHash").GetString() == hash && validation.GetProperty("memberBytes").GetInt32() == member.Length);
    }

    private static object Counters(JsonElement[] rows, string[] windows) => new
    {
        wholeWorkflow = new { elapsedTicks = Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetInt64()).ToArray()), cpuTicks = Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("cpuTicks").GetInt64()).ToArray()), unresolvedZeroCpuDeltas = rows.Count(r => r.GetProperty("wholeWorkflow").GetProperty("cpuTicks").GetInt64() == 0), allocatedBytes = Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("allocatedBytes").GetInt64()).ToArray()), gcCounts = Enumerable.Range(0, 3).Select(i => Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("gcCounts")[i].GetInt64()).ToArray())).ToArray() },
        operationTimings = windows.Select((name, i) => new { name, elapsedTicks = Stats(rows.Select(r => r.GetProperty("operationTimings")[i].GetProperty("elapsedTicks").GetInt64()).ToArray()) }).ToArray()
    };
    private static object Stats(long[] values)
    {
        if (values.Length == 0) return new { status = "unavailable", n = 0 };
        Array.Sort(values); var n = values.Length;
        return new { status = "measured", n, min = values[0], max = values[^1], median = n % 2 == 1 ? (decimal)values[n / 2] : ((decimal)values[n / 2 - 1] + values[n / 2]) / 2, p95 = values[(95 * n + 99) / 100 - 1] };
    }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static byte[] Read(string directory, string relative, long? expected, long maximum)
    {
        Require(!string.IsNullOrWhiteSpace(relative) && !Path.IsPathRooted(relative) && !relative.Contains('\\') && !relative.Contains(':') && relative.Split('/').All(p => p is not ("" or "." or "..")));
        var path = Path.GetFullPath(Path.Combine(directory, relative)); Require(path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!); Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(input.Length >= 0 && input.Length <= maximum && (!expected.HasValue || input.Length == expected.Value));
        var bytes = new byte[checked((int)input.Length)]; input.ReadExactly(bytes); Require(input.ReadByte() == -1); return bytes;
    }
}
