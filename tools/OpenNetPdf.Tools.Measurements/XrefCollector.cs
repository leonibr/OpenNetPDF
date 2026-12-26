using System.Security.Cryptography;
using System.Text.Json;

// Independent index profiles project real reader windows without altering old schemas.
internal static class XrefCollector
{
    internal static bool IsWorkload(string workload) => workload is "classic-small" or "xref-small" or "flate-small" or "classic-1000" or "xref-1000" or "flate-1000";

    internal readonly record struct ProfileData(int Length, string Hash, string Representation, int Entries, int? C, int? D, string? PayloadHash);
    internal static ProfileData Profile(string workload) => workload switch
    {
        "classic-small" => new(593, "B0A9DC349E1F7AA25D1EDBE17B6F56A09DBFB4FDE1A147051B7AF34DCFD1CD62", "classic", 7, null, null, null),
        "xref-small" => new(531, "7B0C6DCAB3D32D58986754992A946E9402F6569C3571CCEC46CFD3907DB62262", "xref", 7, 49, 49, "F209FBB80D3173674A883EF3D43385259D95054E43CAE527EC733E382ECB7F95"),
        "flate-small" => new(538, "CBEFCBD67E663B51D5B0266FD4D0D6BCFB21AD9014F2C50AC7EAB16209221196", "flate", 7, 35, 49, "F209FBB80D3173674A883EF3D43385259D95054E43CAE527EC733E382ECB7F95"),
        "classic-1000" => new(43204, "A2AB185407913F410E8B77532A6154FBD441DE56892F5336164C3B797C7F3901", "classic", 1000, null, null, null),
        "xref-1000" => new(30232, "3F0E6D8BEE00FA0DCE0F66166BF95EB9BA3FF2839DB5C10A5D3C9D2B3BA833AC", "xref", 1000, 7000, 7000, "FC9293A35A56294C177C581A8621746D91F1E90E5F003832FDE728116EA6F0D4"),
        "flate-1000" => new(25580, "9E684AF3BB496DC5490486E0D96890485BA3BF283355EA5FA7C569EA2C7D6564", "flate", 1000, 2327, 7000, "FC9293A35A56294C177C581A8621746D91F1E90E5F003832FDE728116EA6F0D4"),
        _ => throw new ArgumentOutOfRangeException(nameof(workload))
    };

    internal static byte[] Load(string workload)
    {
        if (!IsWorkload(workload)) throw new ArgumentOutOfRangeException(nameof(workload));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        var path = Path.Combine(root.FullName, "tests", "fixtures", "I08", $"measurement-{workload}.pdf");
        for (var entry = new FileInfo(path) as FileSystemInfo; entry is not null;
             entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent)
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var profile = Profile(workload);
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
        var result = FlateReaderCollector.Collect(workload, input, phase, index, token, heap, expectedTitle: "xref index");
        var row = JsonSerializer.SerializeToNode(result)!.AsObject();
        row["schemaVersion"] = 4;
        row["recordKind"] = heap ? "xref-reader-heap" : "xref-reader-timing";
        row["profile"] = workload;
        var profile = Profile(workload);
        var classic = profile.Representation == "classic";
        var compressed = profile.Representation == "flate";
        row["representation"] = profile.Representation;
        row["indexedEntryCount"] = profile.Entries;
        row["Size"] = profile.Entries;
        row["W"] = classic ? null : JsonSerializer.SerializeToNode(new[] { 1, 4, 2 });
        row["Index"] = null;
        row["indexEncodedBytes"] = profile.C;
        row["finalDecodedBytes"] = profile.D;
        row["indexPayloadSha256"] = profile.PayloadHash;
        row["classicTableRowBytes"] = classic ? 20 * profile.Entries : null;
        row["orderedFilters"] = JsonSerializer.SerializeToNode(compressed ? new[] { "FlateDecode" } : Array.Empty<string>());
        row["parameterSlots"] = JsonSerializer.SerializeToNode(compressed ? new object?[] { null } : Array.Empty<object?>());
        row["indexStageOutputs"] = JsonSerializer.SerializeToNode(compressed ? new[] { profile.D!.Value } : Array.Empty<int>());
        row["fixtureContentBytes"] = 36;
        row["fixtureContentSha256"] = VectorCollector.ContentHash("simple");
        row["finiteOptions"]!["MaxFilterChainLength"] = 4;
        row["contentAccounting"] = JsonSerializer.SerializeToNode(new { C = 36, U = 36, P = (int?)null, R = (int?)null,
            stageOutputs = Array.Empty<int>(), actualAcceptedBytes = (long?)null, exactPrivateWork = (long?)null,
            scope = "Independent unfiltered page content literal; index metadata declared separately. Private parser counters unavailable." });
        row["projectionPlacement"] = "Schema4 projection after whole-workflow counters; Title validation inside inspect window; no subtraction.";
        return row;
    }
}
