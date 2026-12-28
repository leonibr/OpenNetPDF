using System.Text.Json;

internal static class ExtractionPreflightBatch
{
    private static readonly string[] Profiles =
    [
        "simple-short", "identity-short", "simple-long", "identity-long", "form-short", "form-repeated"
    ];

    internal static Task<int> Run(string destinationRoot) => Run(destinationRoot, PrepareProfile);

    internal static async Task<int> Run(string destinationRoot,
        Func<string, string, List<MultipageExperiment.FileIdentity>, CancellationToken, Task> prepareProfile)
    {
        string root;
        try
        {
            if (string.IsNullOrWhiteSpace(destinationRoot)) return 2;
            root = Path.GetFullPath(destinationRoot);
            if (File.Exists(root) || Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) return 2;
            Directory.CreateDirectory(root);
            MultipageExperiment.RejectReparse(root);
        }
        catch (Exception) { return 2; }

        var outcomes = new List<object>(Profiles.Length);
        var overall = "accepted";
        var acceptedProfiles = 0;
        using var cancellation = new CancellationTokenSource();
        foreach (var profile in Profiles)
        {
            var directory = Path.Combine(root, profile);
            Directory.CreateDirectory(directory);
            var files = new List<MultipageExperiment.FileIdentity>();
            try
            {
                await prepareProfile(profile, directory, files, cancellation.Token);
                var capturedFiles = CaptureFiles(directory);
                MultipageEvidence.Require(files.Select(file => file.path).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(capturedFiles.Select(file => file.path)));
                MultipageEvidence.Require(files.All(file => capturedFiles.Any(captured => captured.path == file.path &&
                    captured.bytes == file.bytes && captured.sha256 == file.sha256)));
                outcomes.Add(new
                {
                    profile, outcome = "accepted", directory = profile,
                    files = FileIdentities(profile, capturedFiles)
                });
                acceptedProfiles++;
            }
            catch (Exception failure)
            {
                overall = "failed";
                outcomes.Add(new
                {
                    profile, outcome = "failed", error = failure.GetType().Name, directory = profile,
                    files = FileIdentities(profile, CaptureFiles(directory))
                });
                break;
            }
        }

        while (outcomes.Count < Profiles.Length)
        {
            var profile = Profiles[outcomes.Count];
            outcomes.Add(new { profile, outcome = "not-run", directory = profile, files = Array.Empty<object>() });
        }

        var receipt = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1,
            recordKind = "extraction-preflight-batch",
            status = overall,
            profileOrder = Profiles,
            childrenLaunched = 0,
            timingRecords = 0,
            outcomes,
            fileIdentityScope = "All files written under the six profile directories; this receipt is excluded from its own file list."
        });
        using (var stream = new FileStream(Path.Combine(root, "batch-receipt.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            stream.Write(receipt);

        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = 1, recordKind = "extraction-preflight-batch-status", status = overall,
            profilesCompleted = acceptedProfiles
        }));
        return overall == "accepted" ? 0 : 1;
    }

    private static async Task PrepareProfile(string profile, string directory,
        List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        await FlateSources.Archive(directory, files, token);
        ExtractionPreflight.Write(profile, directory, files, token);
    }

    private static object[] FileIdentities(string profile, IEnumerable<MultipageExperiment.FileIdentity> files) =>
        files.Select(identity => (object)new
        {
            path = profile + "/" + identity.path.Replace('\\', '/'),
            identity.bytes,
            identity.sha256
        }).ToArray();

    private static List<MultipageExperiment.FileIdentity> CaptureFiles(string directory)
    {
        var root = Path.GetFullPath(directory);
        MultipageExperiment.RejectReparse(root);
        var files = new List<MultipageExperiment.FileIdentity>();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative)) throw new InvalidDataException();
            files.Add(MultipageExperiment.Identity(root, relative));
        }
        return files;
    }
}
