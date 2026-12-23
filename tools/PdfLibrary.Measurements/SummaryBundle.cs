using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Admission/integrity for the trusted local evidence boundary, separate from statistics.
internal sealed class SummaryBundle
{
    private readonly string root;
    private readonly Dictionary<string, JsonElement> declarations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> contents = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> mapped = new(StringComparer.OrdinalIgnoreCase);
    internal JsonElement Input { get; }
    internal string InputHash { get; }
    internal string Provenance => Input.GetProperty("provenanceKind").GetString()!;
    internal SummaryBundle(string directory)
    {
        root = Path.GetFullPath(directory);
        CheckNotLink(root);
        var sidecar = ReadFile("summary-input.json", 1048576);
        InputHash = Hash(sidecar); Input = Parse(sidecar);
        Require(Input.GetProperty("schemaVersion").GetInt32() == 1 && Text(Input, "recordKind") == "summary-input");
        Require(Provenance is "synthetic" or "reviewed-capture");
        var files = Input.GetProperty("files").EnumerateArray().ToArray();
        Require(files.Length is > 0 and <= 256);
        long total = sidecar.Length;
        foreach (var file in files)
        {
            var name = Text(file, "path"); Resolve(name);
            Require(name != "summary-input.json" && name != "summary.json" && declarations.TryAdd(name, file));
            var size = file.GetProperty("bytes").GetInt64();
            Require(size is >= 0 and <= 4194304); total = checked(total + size); Require(total <= 67108864);
            Require(IsHash(Text(file, "sha256")));
            Require(Text(file, "role") is "latency-manifest" or "latency-stdout" or "latency-stderr" or "latency-status" or "latency-observer" or "heap-collection" or "heap-stdout" or "heap-stderr" or "heap-process" or "environment" or "source-snapshot" or "review-receipt" or "archived-source");
            Require(file.GetProperty("originalPath").ValueKind is JsonValueKind.Null or JsonValueKind.String);
        }
        foreach (var (name, file) in declarations)
        {
            var bytes = ReadFile(name, 4194304, file.GetProperty("bytes").GetInt64());
            Require(bytes.LongLength == file.GetProperty("bytes").GetInt64() && SameHash(Hash(bytes), Text(file, "sha256")));
            contents.Add(name, bytes);
        }
    }
    internal JsonElement Json(string name, string role) => Parse(Bytes(name, role));
    internal byte[] Bytes(string name, string role)
    {
        Require(declarations.TryGetValue(name, out var entry) && Text(entry, "role") == role);
        mapped.Add(name); return contents[name];
    }
    internal string[] Lines(string name, string role) => Encoding.UTF8.GetString(Bytes(name, role)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(s => s.TrimEnd('\r')).ToArray();
    internal object[] FileIdentities => declarations.Values.Select(f => (object)new { path = Text(f, "path"), originalPath = f.GetProperty("originalPath").ValueKind == JsonValueKind.Null ? null : Text(f, "originalPath"), role = Text(f, "role"), sha256 = Text(f, "sha256"), bytes = f.GetProperty("bytes").GetInt64() }).ToArray();
    internal void RequireAllMapped() => Require(mapped.Count == declarations.Count);

    internal object ValidateSources(JsonElement group, JsonElement? captureSources, bool heap)
    {
        var snapshotPath = Text(group, "sourceSnapshotPath");
        var snapshot = Json(snapshotPath, "source-snapshot");
        var entries = snapshot.GetProperty("files").EnumerateArray().ToDictionary(e => Label(Text(e, "path")), StringComparer.OrdinalIgnoreCase);
        var sources = group.GetProperty("sourceFiles").EnumerateArray().ToArray();
        Require(sources.Length > 0);
        var sourceMap = sources.ToDictionary(s => Label(Text(s, "originalPath")), StringComparer.OrdinalIgnoreCase);
        if (captureSources is JsonElement declared)
        {
            var declaredMap = declared.EnumerateArray().ToDictionary(s => Label(Text(s, "path")), StringComparer.OrdinalIgnoreCase);
            Require(sourceMap.Count == declaredMap.Count);
            foreach (var (name, value) in declaredMap) Require(sourceMap.TryGetValue(name, out var source) && IdentityEquals(value, source));
        }
        // Capture coverage: configuration/locks/literal fixture plus every archived Core/tool
        // declaration. Review receipts, not today's mutable tree, establish historical membership.
        foreach (var name in new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/PdfLibrary.Core/packages.lock.json", "tests/PdfLibrary.Core.Tests/packages.lock.json", "tests/PdfLibrary.Web.Tests/packages.lock.json", "tests/fixtures/I00/blank-letter.pdf" }) Require(sourceMap.ContainsKey(name));
        foreach (var (name, entry) in entries)
            if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && (name.StartsWith("src/PdfLibrary.Core/", StringComparison.OrdinalIgnoreCase) || name.StartsWith("tools/PdfLibrary.Measurements/", StringComparison.OrdinalIgnoreCase))) Require(sourceMap.ContainsKey(name));
        Require(sourceMap.ContainsKey("tools/PdfLibrary.Measurements/Program.cs") && sourceMap.ContainsKey("src/PdfLibrary.Core/PdfDocument.cs"));
        var proof = Text(group, "sourceByteProof"); Require(proof is "archived" or "receipt-backed-unavailable");
        foreach (var (name, source) in sourceMap)
        {
            Require(entries.TryGetValue(name, out var entry) && IdentityEquals(entry, source));
            var archive = source.GetProperty("archivedPath");
            if (archive.ValueKind == JsonValueKind.Null) Require(proof == "receipt-backed-unavailable" && Provenance == "reviewed-capture");
            else
            {
                var bytes = Bytes(archive.GetString()!, "archived-source");
                Require(bytes.LongLength == source.GetProperty("bytes").GetInt64() && SameHash(Hash(bytes), Text(source, "sha256")));
            }
        }
        object? receiptIdentity = null;
        var receipt = group.GetProperty("reviewReceiptPath");
        if (Provenance == "synthetic") Require(proof == "archived" && receipt.ValueKind == JsonValueKind.Null);
        else
        {
            Require(receipt.ValueKind == JsonValueKind.String);
            var receiptPath = receipt.GetString()!; Bytes(receiptPath, "review-receipt");
            var expectedReceipt = heap ? "I03-03d-collection-review.md" : "I03-03c-review.md";
            var expectedSnapshot = heap ? "I03-03d-collection-source-identity.json" : "I03-03c-source-identity.json";
            Require(Path.GetFileName(receiptPath) == expectedReceipt && Path.GetFileName(snapshotPath) == expectedSnapshot);
            receiptIdentity = declarations[receiptPath];
            foreach (var (name, file) in declarations)
            {
                var role = Text(file, "role");
                var environmentPath = group.GetProperty("environmentPath");
                var groupEnvironment = role == "environment" && environmentPath.ValueKind == JsonValueKind.String &&
                    string.Equals(name, environmentPath.GetString(), StringComparison.OrdinalIgnoreCase);
                if (!groupEnvironment && !(heap ? role.StartsWith("heap-", StringComparison.Ordinal) : role.StartsWith("latency-", StringComparison.Ordinal))) continue;
                var original = file.GetProperty("originalPath"); Require(original.ValueKind == JsonValueKind.String);
                Require(entries.TryGetValue(Label(original.GetString()!), out var old) && IdentityEquals(old, file));
            }
        }
        return new { sourceByteProof = proof, sourceFiles = sources, sourceSnapshot = declarations[snapshotPath], reviewReceipt = receiptIdentity,
            provenance = Provenance == "synthetic" ? "self-authored synthetic counters; archived current source bytes" : "trusted operator accepted repository-review context; hashes do not authenticate receipt approval" };
    }

    internal void WriteSummary(object summary)
    {
        var path = Resolve("summary.json");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, summary, new JsonSerializerOptions { WriteIndented = true });
    }
    private byte[] ReadFile(string name, int maximum, long? expectedLength = null)
    {
        using var file = new FileStream(Resolve(name), FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(file.Length <= maximum && (expectedLength is null || file.Length == expectedLength));
        var bytes = new byte[checked((int)file.Length)]; file.ReadExactly(bytes);
        Require(file.ReadByte() == -1); return bytes;
    }
    private string Resolve(string name)
    {
        Require(!string.IsNullOrWhiteSpace(name) && !Path.IsPathRooted(name) && !name.Contains('\\') && !name.Contains(':'));
        var segments = name.Split('/'); Require(segments.All(s => s.Length > 0 && s is not "." and not ".."));
        var path = root;
        foreach (var segment in segments) { path = Path.Combine(path, segment); if (File.Exists(path) || Directory.Exists(path)) CheckNotLink(path); }
        Require(Path.GetFullPath(path).StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        return path;
    }
    private static void CheckNotLink(string path) => Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0);
    internal static JsonElement Parse(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        CheckKeys(document.RootElement); return document.RootElement.Clone();
    }
    private static void CheckKeys(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject()) { Require(names.Add(property.Name)); CheckKeys(property.Value); }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) CheckKeys(item);
    }
    internal static string Text(JsonElement value, string field) => value.GetProperty(field).GetString() ?? throw new InvalidDataException();
    private static string Label(string label) => label.Replace('\\', '/');
    private static bool IdentityEquals(JsonElement left, JsonElement right) => left.GetProperty("bytes").GetInt64() == right.GetProperty("bytes").GetInt64() && SameHash(Text(left, "sha256"), Text(right, "sha256"));
    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool SameHash(string left, string right) => IsHash(left) && IsHash(right) && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static bool IsHash(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    internal static void Require(bool condition) { if (!condition) throw new InvalidDataException(); }
}
