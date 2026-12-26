namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    // Fixed teaching credentials never enter query strings, report values or filenames.
    private const string TeachingUser = "linearization-teaching-user";
    private static string[] CreateProtectedRecipes() => new[] {
        "catalog-authored-resources", "catalog-authored-form", "catalog-navigation", "catalog-optional", "catalog-structure",
        "catalog-attachments", "catalog-portfolio", "catalog-icc-metadata", "catalog-native-ap", "catalog-native-hidden-ap",
        "catalog-native-form", "catalog-native-attributes", "catalog-native-objr", "catalog-form-domains", "catalog-ap-domains",
        "catalog-ap-states", "catalog-reordered", "catalog-repeated", "catalog-native-pattern", "catalog-native-color", "catalog-native-metadata"
    }.Select(name => "protected-" + name).Concat(Enumerable.Range(1, 15).Select(bits => "protected-options-" + bits))
        .Concat(new[] { "protected-origin-user", "protected-origin-owner" }).ToArray();
    private static string[] CreateCompositionControls() => ["composition-encrypted-bytes-cap", "composition-optimization-work-cap",
        "composition-lossy-decoded-cap", "composition-pre-cancel", "composition-destination-open", "composition-destination-close",
        "composition-destination-cleanup", "composition-scratch-cleanup", "composition-missing-password", "composition-wrong-password",
        "composition-restricted-widen", "composition-restricted-known-owner"];

    private static PdfOptimizationLimits CompositionLimits(string? control) => new() {
        MaxOptimizationObjects = 4096, MaxOptimizationEdges = 32768, MaxOptimizationDepth = 64,
        MaxOptimizationComparedBytes = 16777216, MaxOptimizationDecodedBytes = control == "lossy-decoded-cap" ? 1 : 16777216,
        MaxOptimizationEncodedBytes = 16777216, MaxOptimizationStreamBytes = 4194304,
        MaxOptimizationAccountedStorageBytes = 33554432, MaxOptimizationWork = control == "optimization-work-cap" ? 1 : 50000000,
        MaxOptimizationDiagnostics = 128
    };

    private static async Task<Setup> CompositionWitness(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        var authored = await Populate(builder, "text", asynchronous, token).ConfigureAwait(false);
        var native = await ImportSource(builder, NativeSource(token, optimizationWitness: true), [0, 1, 2], asynchronous, token).ConfigureAwait(false);
        return new(4, [.. authored.Sources, native, new {
            witness = "Original native resources /Im and /Twin are distinct equal painted opaque32x32 Gray image objects; /Unused is an unpainted retained native1x1 binding. An independent uncompressed page path stream repeats256 times.",
            observation = "These actual source witnesses exercise selected passes. Reported retained decisions and physical bytes determine outcomes; no reduction or equivalence result is preclaimed."
        }], authored.Reuse);
    }

    private static async Task<object> ImportProtectedOrigin(PdfDocumentBuilder builder, bool owner, bool asynchronous, CancellationToken token)
    {
        byte[] bytes = SecurityReadSample.ImportSource("user", -12, token);
        var input = new Input(bytes, asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            var options = OpenOptions((owner ? "sample-owner" : "sample-user").AsMemory());
            document = asynchronous ? await PdfDocument.OpenAsync(input, options, token).ConfigureAwait(false) : PdfDocument.Open(input, options, token);
            var security = asynchronous ? await document.GetSecurityInfoAsync(token).ConfigureAwait(false) : document.GetSecurityInfo(token);
            var import = new PdfImportOptions { MaxPagesPerImport = 1, MaxClosureObjects = 4096, MaxCopiedBytes = SourceLimit,
                MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await builder.ImportPagesAsync(document, [0], import, token).ConfigureAwait(false);
            else builder.ImportPages(document, [0], import, token);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return new { security, authorization = builder.GetAuthorizationInfo(token), input.Closed, input.AsyncReads, input.AsyncDisposed,
                provenance = "Existing fixed protected reader fixture imported through actual User/Owner authentication. Source closes before any output save; no password or original bytes enter reports." };
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            try { if (document is not null) {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            } }
            finally { try { await input.Close().ConfigureAwait(false); } finally { Array.Clear(bytes); } }
        }
    }

    private static async Task<Result> RunComposition(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        char[] password = TeachingUser.ToCharArray();
        var outputs = Enumerable.Range(0, 4).Select(_ => new Destination(asynchronous)).ToArray();
        try {
            int bits = recipe.StartsWith("protected-options-", StringComparison.Ordinal)
                ? int.Parse(recipe[18..], System.Globalization.CultureInfo.InvariantCulture) : 0;
            bool origin = recipe.StartsWith("protected-origin-", StringComparison.Ordinal), owner = recipe == "protected-origin-owner";
            var reports = new PdfSaveReport[4]; object before, after; object[] sources; bool reused;
            using (var builder = Builder()) {
                var setup = bits != 0 ? await CompositionWitness(builder, asynchronous, token).ConfigureAwait(false)
                    : await Populate(builder, origin ? "catalog-portfolio" : recipe[10..], asynchronous, token).ConfigureAwait(false);
                int pages = setup.Pages;
                sources = setup.Sources;
                if (origin) { sources = [.. sources, await ImportProtectedOrigin(builder, owner, asynchronous, token).ConfigureAwait(false)]; pages++; }
                before = new { content = Snapshot(builder, pages, token), catalog = BuilderCatalog(builder, pages, token), authorization = builder.GetAuthorizationInfo(token) };
                for (int i = 0; i < 4; i++)
                    reports[i] = await Save(builder, outputs[i], Options(i is 1 or 2, asynchronous, password: password.AsMemory(),
                        transforms: bits, knownOwner: owner), asynchronous, token).ConfigureAwait(false);
                reused = setup.Reuse is not null; setup.Reuse?.Invoke();
                after = new { content = Snapshot(builder, pages, token), catalog = BuilderCatalog(builder, pages, token), authorization = builder.GetAuthorizationInfo(token) };
            }
            var reopened = new object[4];
            for (int i = 0; i < 4; i++) reopened[i] = await Reopen(outputs[i].Buffer, outputs[i].Count, asynchronous, token, password.AsMemory()).ConfigureAwait(false);
            return new(outputs.Select(output => output.Take()).ToArray(), outputs.Select(output => output.Count).ToArray(), new {
                status = CompositionStatus, recipe, asynchronous, sources, before, after, originalHandleReused = reused,
                requested = new { deduplicate = (bits & 1) != 0, removeUnused = (bits & 2) != 0, recompress = (bits & 4) != 0, downsample = (bits & 8) != 0 },
                reports, physicalCensus = reports.Select(report => new { report.BytesWritten, report.EncryptedSecurity, report.Optimization, report.LossyImages, report.Linearization }).ToArray(),
                reopened, fileBytes = outputs.Select(output => output.Count).ToArray(),
                outputOrder = new[] { "protected-ordinary-baseline", "protected-first-linearized", "protected-second-linearized", "protected-restored-ordinary" },
                destinations = outputs.Select(output => new { output.Closed, output.AsyncWrites, output.AsyncDisposed, output.SeekCalls }).ToArray(),
                owner = owner ? "Fixed explicit teaching Owner selected for Owner-authenticated origin." : "Privately generated Owner is unavailable; no Owner reopen is attempted.",
                qualification = "All four variants explicitly request R6 and refuse clear output. Full detached reports include actual baseline/final protected stream census, reasons and dimensions; file size also includes layout/xrefs/hints. Equal plaintext does not imply equal randomized ciphertext. No visual, range, integrity, size-gain or performance verification is claimed."
            });
        }
        finally {
            Array.Clear(password);
            foreach (var output in outputs) { try { await output.Close().ConfigureAwait(false); } finally { output.Clear(); } }
        }
    }
}
