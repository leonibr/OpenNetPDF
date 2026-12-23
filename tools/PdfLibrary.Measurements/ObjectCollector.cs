using System.Security.Cryptography;
using System.Text.Json;

// Fixed object profiles project declared structure after actual reader workflow counters.
internal static class ObjectCollector
{
    internal static bool IsWorkload(string workload) => workload is "ordinary-small" or "object-small" or "flate-small" or "ordinary-1000" or "object-1000" or "flate-1000";
    internal readonly record struct ProfileData(int Length, string Hash, string Representation, int Members, int Entries, string IndexHash, int? First, int? C, int? D, string? PayloadHash);
    internal static ProfileData Profile(string workload) => workload switch
    {
        "ordinary-small" => new(544, "A4BF221C465AB2933635164CC6B50FA2D731AE42E66A113A9158950205803A6C", "ordinary", 3, 8, "F9648714C2CFB6B33F556389736102559156DECB1E2956582A605FBA258DC191", null, null, null, null),
        "object-small" => new(593, "E874557C13612158676AA90953E4C52BD5A89EA964B1439DF9852084B78359DD", "object-unfiltered", 3, 8, "9327C69B07503085CF85ED8A67ACAAD4AA93164F5E1E43B2D89D375CCED9B49B", 15, 189, 189, "6B3D5960FC394DCEEA2B925B15074507B3C1AC95D7B0DB90F21F2E82A666919B"),
        "flate-small" => new(574, "D261B6C3E653D56AC56747AB2980AD162C3FA16827907BC016F93C437ACA42E9", "object-flate", 3, 8, "84E91452C7D37D88C7C605869CD533627FD32BABF54AFAD84B728DE9011968D5", 15, 149, 189, "6B3D5960FC394DCEEA2B925B15074507B3C1AC95D7B0DB90F21F2E82A666919B"),
        "ordinary-1000" => new(29375, "DBB7264FA8F115DEC905091B175572D2074E564EADFB3A34C00627780ED0D1B3", "ordinary", 1000, 1005, "0EEA981F28FCC2ECF1B91D788C8B26C2352DCDC775DC8EA7B1382C259B80D024", null, null, null, null),
        "object-1000" => new(21290, "BF488E8BDC00F9D806814FAF8F8386FDC368D53C916C1DD782EDFA8AE02A083C", "object-unfiltered", 1000, 1005, "0E941D03F6FC00B4C6BB5F7C1E1A882EA53BBBE893A9899338A6CB03193007CF", 8734, 13893, 13893, "314F82FF4D7B8DB724306BFD5A7EAA5B001B1B10AD95A4F1FC66754F03F41F5F"),
        "flate-1000" => new(11442, "8EFFEEC4351E46CAF12DBEBB8CF8E0B8D86AB531567AD66FC4F34FC51E72B909", "object-flate", 1000, 1005, "4D7E5835B1A52F3123F87D76EA3700534437E3444BA038B970E56E86809CBCD6", 8734, 4026, 13893, "314F82FF4D7B8DB724306BFD5A7EAA5B001B1B10AD95A4F1FC66754F03F41F5F"),
        _ => throw new ArgumentOutOfRangeException(nameof(workload))
    };

    internal static byte[] Load(string workload)
    {
        if (!IsWorkload(workload)) throw new ArgumentOutOfRangeException(nameof(workload));
        var path = Path.Combine(FlateSources.Repository(), "tests", "fixtures", "I09", "object-measurement-" + workload + ".pdf");
        MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var profile = Profile(workload);
        if (source.Length != profile.Length) throw new InvalidDataException();
        var input = new byte[profile.Length];
        source.ReadExactly(input);
        if (source.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(input)) != profile.Hash) throw new InvalidDataException();
        return input;
    }

    internal static object Collect(string workload, byte[] input, string phase, int index, CancellationToken token, bool heap = false)
    {
        if (!IsWorkload(workload)) throw new ArgumentOutOfRangeException(nameof(workload));
        var result = FlateReaderCollector.Collect(workload, input, phase, index, token, heap, expectedTitle: "object stream");
        var row = JsonSerializer.SerializeToNode(result)!.AsObject();
        var profile = Profile(workload);
        var ordinary = profile.Representation == "ordinary";
        var compressed = profile.Representation == "object-flate";
        row["schemaVersion"] = 5; row["recordKind"] = heap ? "object-reader-heap" : "object-reader-timing";
        row["profile"] = workload; row["representation"] = profile.Representation;
        row["correspondingMemberCount"] = profile.Members; row["indexedEntryCount"] = profile.Entries; row["Size"] = profile.Entries;
        row["W"] = JsonSerializer.SerializeToNode(new[] { 1, 4, 2 }); row["Index"] = null;
        row["indexEncodedBytes"] = 7 * profile.Entries; row["indexDecodedBytes"] = 7 * profile.Entries;
        row["indexPayloadSha256"] = profile.IndexHash;
        row["objectStreamN"] = ordinary ? null : profile.Members; row["objectStreamFirst"] = profile.First;
        row["objectEncodedBytes"] = profile.C; row["objectDecodedBytes"] = profile.D;
        row["objectPayloadSha256"] = profile.PayloadHash;
        row["objectOrderedFilters"] = JsonSerializer.SerializeToNode(compressed ? new[] { "FlateDecode" } : Array.Empty<string>());
        row["objectParameterSlots"] = JsonSerializer.SerializeToNode(compressed ? new object?[] { null } : Array.Empty<object?>());
        row["objectStageOutputs"] = JsonSerializer.SerializeToNode(compressed ? new[] { profile.D!.Value } : Array.Empty<int>());
        row["declaredRequiredValueCount"] = 3; row["declaredDistinctMemberDecodes"] = ordinary ? 0 : 3;
        row["declaredRepeatedDecodedBytes"] = 3 * (profile.D ?? 0); row["declaredDecodedLifetimeBytes"] = 7 * profile.Entries + 36 + 3 * (profile.D ?? 0);
        row["finiteOptions"]!["MaxFilterChainLength"] = 4;
        foreach (var name in new[] { "actualMemberDecodes", "actualAcceptedBytes", "exactPrivateWork", "exactPeakLogicalStorage" }) row[name] = null;
        row["privateAccountingScope"] = "Fixture/source-derived full distinct-member redecode declarations; private counters and exact logical peak unavailable.";
        row["fixtureContentBytes"] = 36; row["fixtureContentSha256"] = VectorCollector.ContentHash("simple");
        row["contentAccounting"] = JsonSerializer.SerializeToNode(new { C = 36, U = 36, P = (int?)null, R = (int?)null,
            stageOutputs = Array.Empty<int>(), actualAcceptedBytes = (long?)null, exactPrivateWork = (long?)null,
            scope = "Independent unfiltered content literal; index/object stream declared separately; private counters unavailable." });
        row["projectionPlacement"] = "Schema5 projection after whole-workflow counters; Title validation inside inspect; no subtraction.";
        return row;
    }
}
