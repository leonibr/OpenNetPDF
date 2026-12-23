using System.Diagnostics;
using System.Reflection;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

internal static class FlateSources
{
    internal static string Repository()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent ?? throw new DirectoryNotFoundException();
        return root.FullName;
    }

    internal static async Task Archive(string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var root = Repository();
        var projects = new List<object>(2);
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var project in new[] { "src/PdfLibrary.Core/PdfLibrary.Core.csproj", "tools/PdfLibrary.Measurements/PdfLibrary.Measurements.csproj" })
        {
            var evaluation = await Evaluate(root, project, token);
            using var json = JsonDocument.Parse(evaluation);
            MultipageEvidence.Require(json.RootElement.GetProperty("Properties").GetProperty("TargetFramework").GetString() == "net10.0");
            var inputs = new List<object>();
            foreach (var item in json.RootElement.GetProperty("Items").GetProperty("Compile").EnumerateArray().OrderBy(item => item.GetProperty("FullPath").GetString(), StringComparer.Ordinal))
            {
                var source = Path.GetFullPath(item.GetProperty("FullPath").GetString()!);
                MultipageEvidence.Require(source.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
                var relative = Path.GetRelativePath(root, source).Replace('\\', '/');
                MultipageEvidence.Require(all.Add(relative) && all.Count <= 512);
                MultipageExperiment.RejectReparse(Path.GetDirectoryName(source)!);
                var length = new FileInfo(source).Length;
                MultipageEvidence.Require((File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0 && length is > 0 and <= 4194304 && total <= 67108864 - length);
                total += length;
                var bytes = File.ReadAllBytes(source);
                MultipageEvidence.Require(bytes.Length == length);
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                if (project.StartsWith("tools/", StringComparison.Ordinal))
                {
                    using var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("measurement-source/" + Path.GetFileName(source)) ?? throw new InvalidDataException();
                    MultipageEvidence.Require(hash == Convert.ToHexString(SHA256.HashData(embedded)));
                }
                var archive = "sources/" + relative;
                MultipageExperiment.WriteNew(directory, archive, bytes);
                files.Add(MultipageExperiment.Identity(directory, archive));
                inputs.Add(new { path = relative, bytes = length, sha256 = hash, archive });
            }
            MultipageEvidence.Require(inputs.Count > 0);
            projects.Add(new { project, evaluation = "dotnet msbuild -property:Configuration=Release -getItem:Compile -getProperty:TargetFramework,MSBuildVersion; evaluation only, no build target", msbuildVersion = json.RootElement.GetProperty("Properties").GetProperty("MSBuildVersion").GetString(), inputs });
        }
        foreach (var path in new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/PdfLibrary.Core/PdfLibrary.Core.csproj", "src/PdfLibrary.Core/packages.lock.json", "tools/PdfLibrary.Measurements/PdfLibrary.Measurements.csproj", "tests/PdfLibrary.Core.Tests/PdfLibrary.Core.Tests.csproj", "tests/PdfLibrary.Core.Tests/packages.lock.json", "tests/PdfLibrary.Web.Tests/packages.lock.json" })
            Copy(root, path, directory, files);
        foreach (var (source, archive) in new[] { (Assembly.GetExecutingAssembly().Location, "binaries/PdfLibrary.Measurements.dll"), (typeof(PdfLibrary.PdfDocument).Assembly.Location, "binaries/PdfLibrary.Core.dll") })
        { MultipageExperiment.WriteNew(directory, archive, File.ReadAllBytes(source)); files.Add(MultipageExperiment.Identity(directory, archive)); }
        foreach (var source in new[] { typeof(ZLibStream).Assembly.Location, Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "System.IO.Compression.Native.dll") })
        {
            MultipageEvidence.Require(new FileInfo(source).Length <= 4194304);
            var archive = "runtime/" + Path.GetFileName(source);
            MultipageExperiment.WriteNew(directory, archive, File.ReadAllBytes(source)); files.Add(MultipageExperiment.Identity(directory, archive));
        }
        foreach (var path in new[] { "docs/implementation/evidence/I06-00-runtime-provenance.json", "docs/implementation/evidence/I06-codec-source-supplement.json",
            "docs/architecture/decisions/I06-codec-workspace.md", "docs/architecture/decisions/I06-runtime-codec-findings.md" }) Copy(root, path, directory, files);
        foreach (var source in Directory.EnumerateFiles(Path.Combine(root, "docs/implementation/evidence/I06-00-runtime-sources")))
            Copy(root, Path.GetRelativePath(root, source).Replace('\\', '/'), directory, files);
        // SDK-generated metadata is distinct from project-owned evaluated source.
        var sdkGenerated = new List<object>();
        foreach (var projectDirectory in new[] { "src/PdfLibrary.Core", "tools/PdfLibrary.Measurements" })
        {
            var name = Path.GetFileName(projectDirectory);
            foreach (var file in new[] { name + ".AssemblyInfo.cs", name + ".GlobalUsings.g.cs", ".NETCoreApp,Version=v10.0.AssemblyAttributes.cs" })
            {
                var path = projectDirectory + "/obj/Release/net10.0/" + file;
                Copy(root, path, directory, files);
                var identity = files[^1];
                sdkGenerated.Add(new { path, identity.bytes, identity.sha256, archive = identity.path });
            }
        }
        MultipageExperiment.WriteNew(directory, "compile-inputs.json", JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 2, projects, sdkGenerated,
            runtime = new { frameworkVersion = Environment.Version.ToString(), compressionManagedArchive = "runtime/System.IO.Compression.dll", compressionNativeArchive = "runtime/System.IO.Compression.Native.dll",
                lineage = "Actual running managed assembly and selected runtime-directory native binary byte identities. Archived pinned source provenance is separate; exact native binary-to-source build lineage is not authenticated." },
            scope = "Evaluated project-owned Compile inputs and separately identified existing standard SDK-generated metadata. Current source and executing binary bindings are provenance, not authenticated compilation attestation." }));
        files.Add(MultipageExperiment.Identity(directory, "compile-inputs.json"));
    }

    private static void Copy(string root, string path, string directory, List<MultipageExperiment.FileIdentity> files)
    {
        var source = Path.Combine(root, path);
        MultipageExperiment.RejectReparse(Path.GetDirectoryName(source)!);
        MultipageEvidence.Require((File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0 && new FileInfo(source).Length <= 4194304);
        var bytes = File.ReadAllBytes(source);
        MultipageExperiment.WriteNew(directory, "sources/" + path, bytes);
        files.Add(MultipageExperiment.Identity(directory, "sources/" + path));
    }

    private static async Task<byte[]> Evaluate(string root, string project, CancellationToken caller)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var value in new[] { "msbuild", project, "-property:Configuration=Release", "-getItem:Compile", "-getProperty:TargetFramework,MSBuildVersion", "-nologo" }) start.ArgumentList.Add(value);
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(caller);
        stop.CancelAfter(TimeSpan.FromSeconds(30));
        var child = Process.Start(start)!;
        async Task<byte[]> Capture(Stream stream, int limit)
        {
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            try
            {
                while (true)
                {
                    var count = await stream.ReadAsync(buffer, stop.Token);
                    if (count == 0) break;
                    if (output.Length > limit - count) { stop.Cancel(); throw new InvalidDataException(); }
                    output.Write(buffer, 0, count);
                }
                return output.ToArray();
            }
            catch { stop.Cancel(); throw; }
        }
        var stdout = Capture(child.StandardOutput.BaseStream, 4194304);
        var stderr = Capture(child.StandardError.BaseStream, 65536);
        Exception? primary = null;
        try
        {
            await Task.WhenAll(child.WaitForExitAsync(stop.Token), stdout, stderr).WaitAsync(stop.Token);
            MultipageEvidence.Require(child.ExitCode == 0 && (await stderr).Length == 0);
            return await stdout;
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            Exception? cleanup = null;
            try { if (!child.HasExited) child.Kill(entireProcessTree: true); }
            catch (Exception failure) { cleanup ??= failure; }
            try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (Exception failure) { cleanup ??= failure; }
            if (cleanup is not null) stop.Cancel();
            // Neither termination failure nor the first drain's fault skips the other join.
            foreach (var task in new[] { stdout, stderr })
                try { await task.WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception failure) { cleanup ??= failure; }
            var terminal = false;
            try { terminal = child.HasExited; } catch (Exception failure) { cleanup ??= failure; }
            // A failed join must not close pipes underneath a still-running reader.
            if (terminal && stdout.IsCompleted && stderr.IsCompleted) child.Dispose();
            else cleanup ??= new InvalidDataException("Evaluation cleanup incomplete.");
            if (cleanup is not null && primary is null) throw new InvalidDataException("Evaluation cleanup failed.");
        }
    }
}
