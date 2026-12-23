using System.Security.Cryptography;
using System.Text.Json;

// Schema3 projection reuses the accepted reader-only operation/owner boundaries.
internal static class AsciiCollector
{
    internal static bool IsWorkload(string workload) => workload is "plain-dense" or "hex-dense" or "a85-dense" or "hex-flate-flate-dense" or "intermediate-limit";

    internal static (int Length, string Hash, int C, string[] Filters, int[] Stages) Profile(string workload) => workload switch
    {
        "plain-dense" => (60434, "E5581FACB4142826EDC9DCED6E75DB122177675BBFA7AB6F36824DD4426937E3", 59997, [], []),
        "hex-dense" => (120458, "24B4B266C5CA4F4896304EA3BC5FB1CA4343332E1BEB696193E9E4DC01D52E94", 119995, ["ASCIIHexDecode"], [59997]),
        "a85-dense" => (75459, "3435860AFA7B0494CB56AB65859256AF3EFF22E24FD8C5F4BF9CCE804C9A1636", 74999, ["ASCII85Decode"], [59997]),
        "hex-flate-flate-dense" => (684, "BCA444A82AD60E72F9EFACEE738BBE2267159317271664089DDCAC5F5D2B9954", 169, ["ASCIIHexDecode", "FlateDecode", "FlateDecode"], [84, 240, 59997]),
        "intermediate-limit" => (240497, "4CFF088EE2F7330128C1B0414182013B193A6E0F8AE7A7D62364BACD7AFA1C71", 239991, ["ASCIIHexDecode", "ASCIIHexDecode"], [119995, 59997]),
        _ => throw new ArgumentOutOfRangeException(nameof(workload))
    };

    internal static byte[] Load(string workload)
    {
        if (!IsWorkload(workload)) throw new ArgumentOutOfRangeException(nameof(workload));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        var profile = Profile(workload);
        var path = Path.Combine(root.FullName, "tests", "fixtures", "I07", $"measurement-{workload}.pdf");
        for (var entry = new FileInfo(path) as FileSystemInfo; entry is not null;
             entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent)
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (source.Length != profile.Length) throw new InvalidDataException();
        var input = new byte[profile.Length];
        source.ReadExactly(input);
        if (source.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(input)) != profile.Hash)
            throw new InvalidDataException();
        return input;
    }

    internal static object Collect(string workload, byte[] input, string phase, int index, CancellationToken token, bool heap = false)
    {
        if (!IsWorkload(workload)) throw new ArgumentOutOfRangeException(nameof(workload));
        var refusal = workload == "intermediate-limit";
        var result = FlateReaderCollector.Collect(workload, input, phase, index, token, heap,
            expectedRefusalOverride: refusal, contentLimit: refusal ? 65536 : 64 * 1024 * 1024);
        var record = JsonSerializer.SerializeToNode(result)!.AsObject();
        var profile = Profile(workload);
        record["schemaVersion"] = 3;
        record["recordKind"] = heap ? (refusal ? "ascii-reader-refusal-heap" : "ascii-reader-heap") :
            (refusal ? "ascii-reader-refusal" : "ascii-reader-timing");
        record["fixtureContentBytes"] = 59997;
        record["fixtureContentSha256"] = VectorCollector.ContentHash("dense");
        record["orderedFilters"] = JsonSerializer.SerializeToNode(profile.Filters);
        record["parameterSlots"] = JsonSerializer.SerializeToNode(new object?[profile.Filters.Length]);
        record["finiteOptions"]!["MaxFilterChainLength"] = 4;
        record["contentAccounting"] = JsonSerializer.SerializeToNode(new
        {
            C = profile.C, U = 59997, P = (int?)null, R = (int?)null,
            stageOutputs = profile.Stages, actualAcceptedBytes = (long?)null, exactPrivateWork = (long?)null,
            scope = "Independent fixed literal/stage declarations; private accepted-byte and work counters unavailable. Preflight required before capture."
        });
        record["projectionPlacement"] = "Schema3 projection after whole-workflow counters; no subtraction from measured windows.";
        return record;
    }
}
