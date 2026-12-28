namespace OpenNetPdf.Samples.Web;

internal static class LayerAssemblySample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["adopt-off", "inline-membership", "empty-catalog", "shared-selection", "separate-imports", "merge-lifecycle", "set-graph", "prune-unused", "revision"];
    internal static readonly string[] Controls = ["intent-conflict", "node-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(int graphNodes = 16_384) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 4, MaxFonts = 4, MaxImages = 4, MaxIndirectObjects = 1024,
        MaxOptionalContentGroups = 32, MaxOptionalContentMemberships = 64,
        MaxOptionalContentConfigurations = 32, MaxOptionalContentNodes = graphNodes,
        MaxOptionalContentDepth = 32, MaxOptionalContentTextBytes = 65_536,
        MaxContentCommandsPerPage = 2048, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 16_384,
        MaxContentBytesPerStream = 262_144, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 240_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = LayerAuthoringSample.OutputLimit,
        MaxPages = 4, MaxIndirectObjects = 1024, MaxTokenBytes = 8192,
        MaxCollectionEntries = 4096, MaxDirectNesting = 64, MaxReferenceTraversalDepth = 64,
        MaxOptionalContentGroups = 32, MaxOptionalContentMemberships = 64,
        MaxOptionalContentConfigurations = 32, MaxOptionalContentNodes = 16_384,
        MaxOptionalContentDepth = 32, MaxOptionalContentTextBytes = 65_536,
        MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = 262_144, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 240_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfOptionalContent Graph(bool conflictingAlternate = false)
    {
        var graph = LayerAuthoringSample.Graph();
        var configuration = graph.DefaultConfiguration;
        IReadOnlyList<PdfOptionalContentConfiguration> alternates = conflictingAlternate
            ? [new("design-alternate", OffGroupIds: ["a", "b"], Intents: ["Design"])]
            : graph.Configurations;
        return new(graph.Groups, graph.Memberships,
            new(configuration.Id, OffGroupIds: ["b"],
                Intents: ["View"], Order: configuration.Order), alternates);
    }

    private static void Page(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = builder.AddPage(PdfPageSize.Letter);
        page.DrawText(font, "Unconditional assembly source", 28, 748, 14, token);
        page.BeginOptionalContent("a", token);
        page.DrawText(font, "Group a retained text", 28, 700, 12, token);
        page.EndOptionalContent(token);
        page.BeginOptionalContent("b", token);
        page.DrawText(font, "Group b hidden by the initial configuration", 28, 660, 12, token);
        page.EndOptionalContent(token);
        page.BeginOptionalContent("expression", token);
        page.DrawText(font, "Expression membership retained text", 28, 620, 12, token);
        page.EndOptionalContent(token);
    }

    private static async Task<byte[]> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        using var output = LayerAuthoringSample.Slab();
        if (recipe is "adopt-off" or "inline-membership" or "set-graph" or "empty-catalog")
        {
            // OFF is an admitted source state, not an authored setter default.
            string resource = recipe switch
            {
                "empty-catalog" => "sample-layers/assembly-empty.pdf",
                "inline-membership" => "sample-layers/assembly-inline.pdf",
                _ => "sample-layers/assembly-off.pdf"
            };
            using var source = typeof(LayerAssemblySample).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("The original assembly source is missing.");
            if (asynchronous) await source.CopyToAsync(output, 8192, token).ConfigureAwait(false);
            else { token.ThrowIfCancellationRequested(); source.CopyTo(output, 8192); }
            return output.ToArray();
        }
        using (var builder = Builder())
        {
            builder.SetOptionalContent(Graph(recipe == "intent-conflict"), token);
            var font = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            Page(builder, font, token);
            await LayerAuthoringSample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        }
        return output.ToArray();
    }

    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] selection,
        bool asynchronous, CancellationToken token)
    {
        var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 524_288,
            MaxClosureObjects = 512, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.ImportPagesAsync(source, selection, options, token).ConfigureAwait(false);
        else builder.ImportPages(source, selection, options, token);
    }

    private static Task<PdfDocument> Open(Stream source, bool asynchronous, CancellationToken token) => asynchronous
        ? PdfDocument.OpenAsync(source, OpenOptions(), token)
        : Task.FromResult(PdfDocument.Open(source, OpenOptions(), token));

    private static object Snapshot(PdfOptionalContent graph, CancellationToken token)
    {
        var initial = graph.Evaluate(new() { MaxWork = 1_000_000,
            MaxAccountedStorageBytes = 8_388_608, Deadline = TimeSpan.FromSeconds(30) }, token);
        var alternates = new object[graph.Configurations.Count];
        for (int i = 0; i < alternates.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var configuration = graph.Configurations[i];
            // Merged alternates deliberately preserve unrelated groups through
            // Unchanged; apply them interactively to this same graph's initial state.
            var state = graph.Evaluate(new() { ConfigurationId = configuration.Id,
                Mode = PdfOptionalContentEvaluationMode.Interactive, PreviousState = initial,
                MaxWork = 1_000_000, MaxAccountedStorageBytes = 8_388_608,
                Deadline = TimeSpan.FromSeconds(30) }, token);
            alternates[i] = new { configuration.Id, configuration.Name,
                baseState = configuration.BaseState.ToString(), configuration.OnGroupIds,
                configuration.OffGroupIds, configuration.Intents, state.GroupStates };
        }
        return new { graph.Groups, memberships = graph.Memberships.Select(item => new
            { item.Id, item.GroupIds, policy = item.Policy.ToString(), hasExpression = item.Expression is not null }).ToArray(),
            configuration = graph.DefaultConfiguration, initial.GroupStates, alternates };
    }

    private static async Task<object> Observe(Stream source, bool asynchronous, CancellationToken token)
    {
        source.Position = 0;
        var reader = await Open(source, asynchronous, token).ConfigureAwait(false);
        PdfOptionalContent graph; object[] pages;
        try
        {
            graph = asynchronous ? await reader.GetOptionalContentAsync(token).ConfigureAwait(false) : reader.GetOptionalContent(token);
            pages = new object[reader.PageCount];
            for (int i = 0; i < pages.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var allOptions = new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 4096,
                    OptionalContentMode = PdfOptionalContentMode.AllContent, Deadline = TimeSpan.FromSeconds(30) };
                var visibleOptions = new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 4096,
                    OptionalContentMode = PdfOptionalContentMode.VisibleOnly, Deadline = TimeSpan.FromSeconds(30) };
                var all = asynchronous ? await reader.GetPageTextAsync(i, allOptions, token).ConfigureAwait(false)
                    : reader.GetPageText(i, allOptions, token);
                var visible = asynchronous ? await reader.GetPageTextAsync(i, visibleOptions, token).ConfigureAwait(false)
                    : reader.GetPageText(i, visibleOptions, token);
                pages[i] = new { pageIndex = i, allContent = all.Text, visibleOnly = visible.Text };
            }
        }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
        return new { graph = Snapshot(graph, token), pages,
            metadataLifetime = "Snapshot evaluated after reader disposal; observations have no assertions or rendering oracle." };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] sourceBytes = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        using var generated = LayerAuthoringSample.Slab(); using var repeated = LayerAuthoringSample.Slab();
        object before, afterImport, afterEdits;
        object? afterExplicitEmptySet = null;
        using (var builder = Builder())
        {
            if (recipe == "merge-lifecycle")
            {
                builder.SetOptionalContent(Graph(), token);
                var font = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                Page(builder, font, token);
            }
            before = new { authoredDestinationPages = recipe == "merge-lifecycle" ? 1 : 0,
                groups = builder.GetOptionalContent(token).Groups.Count };
            using (var source = new MemoryStream(sourceBytes, false))
            {
                var reader = await Open(source, asynchronous, token).ConfigureAwait(false);
                try
                {
                    await Import(builder, reader, recipe is "shared-selection" or "merge-lifecycle" ? [0, 0] : [0], asynchronous, token).ConfigureAwait(false);
                    if (recipe is "separate-imports" or "merge-lifecycle")
                        await Import(builder, reader, [0], asynchronous, token).ConfigureAwait(false);
                }
                finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
            }
            sourceBytes = null!;
            afterImport = new { graph = Snapshot(builder.GetOptionalContent(token), token) };
            if (recipe is "set-graph" or "prune-unused")
            {
                var graph = builder.GetOptionalContent(token);
                var groups = graph.Groups.Select(group => new PdfOptionalContentGroup(group.Id,
                    "Renamed retained group", group.Intents, group.Usage)).ToArray();
                var configuration = new PdfOptionalContentConfiguration(graph.DefaultConfiguration.Id,
                    Name: "Explicit replacement", OffGroupIds: groups.Select(group => group.Id).ToArray());
                var memberships = recipe == "prune-unused"
                    ? graph.Memberships.Where(item => item.Expression is not null).ToArray()
                    : graph.Memberships.ToArray();
                // This fixed source only paints a, b and the expression member;
                // the five other memberships are declarations, never consumers.
                builder.SetOptionalContent(new(groups, memberships, configuration, graph.Configurations), token);
            }
            if (recipe == "merge-lifecycle")
            {
                builder.ReorderPages([3, 2, 1, 0], token);
                builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
                var stampFont = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                builder.AddTextStamp(0, stampFont, "Unconditional assembly stamp", new()
                    { Layer = PdfStampLayer.Overlay, X = 12, Y = 24, FontSize = 10 }, token);
                builder.RemovePage(3, token);
            }
            afterEdits = new { graph = Snapshot(builder.GetOptionalContent(token), token) };
            await LayerAuthoringSample.Save(builder, generated, asynchronous, token).ConfigureAwait(false);
            if (recipe == "empty-catalog")
            {
                builder.SetOptionalContent(new([], [], new("default"), []), token);
                afterExplicitEmptySet = Snapshot(builder.GetOptionalContent(token), token);
            }
            await LayerAuthoringSample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Observe(generated, asynchronous, token).ConfigureAwait(false);
        object? explicitEmptyReopened = recipe == "empty-catalog"
            ? await Observe(repeated, asynchronous, token).ConfigureAwait(false) : null;
        PdfRevisionSaveReport? revision = null;
        object? revised = null;
        byte[] pdf;
        if (recipe == "revision")
        {
            generated.Position = 0; repeated.SetLength(0); repeated.Position = 0;
            var options = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = LayerAuthoringSample.OutputLimit,
                MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
                MaxWorkPerOperation = 32_000_000, Deadline = TimeSpan.FromSeconds(30) };
            var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)] };
            revision = asynchronous
                ? await PdfRevisionWriter.SaveAsync(generated, repeated, changes, OpenOptions(), options, token).ConfigureAwait(false)
                : PdfRevisionWriter.Save(generated, repeated, changes, OpenOptions(), options, token);
            revised = await Observe(repeated, asynchronous, token).ConfigureAwait(false);
            pdf = repeated.ToArray();
        }
        else pdf = generated.ToArray();
        return new(pdf, new { status = Status, recipe, asynchronous, before, afterImport, afterEdits,
            firstSaveBytes = generated.Length, secondSaveOrRevisionBytes = repeated.Length, reopened,
            afterExplicitEmptySet, explicitEmptyReopened, revision, revised,
            limitation = "Native layer state is retained content, not redaction. Reports do not compare bytes or validate outputs. Verification deferred." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        var bytes = await Source(control == "intent-conflict" ? control : "shared-selection", asynchronous, token).ConfigureAwait(false);
        using var source = new MemoryStream(bytes, false);
        var reader = await Open(source, asynchronous, token).ConfigureAwait(false);
        try
        {
            using var builder = Builder(control == "node-cap" ? 1 : 16_384);
            if (control == "intent-conflict")
            {
                builder.SetOptionalContent(Graph(), token);
                var font = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                Page(builder, font, token);
            }
            try { await Import(builder, reader, [0], asynchronous, token).ConfigureAwait(false); }
            catch (PdfException error) when (error.Operation == (asynchronous ? "ImportPagesAsync" : "ImportPages")
                && (control == "intent-conflict" && error.FeatureId == "PDF-023" && error.Code == "UnsupportedFeature"
                    || control == "node-cap" && error.FeatureId == "PDF-080" && error.Code == "ResourceLimitExceeded"
                        && error.LimitName == "MaxOptionalContentNodes"))
            { return new { status = Status, control, asynchronous, error.Code, error.FeatureId, error.Operation, error.LimitName,
                note = "Only the intended import refusal is handled; no acceptance or rollback assertion." }; }
            throw new InvalidOperationException("The fixed refusal recipe unexpectedly completed.");
        }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
    }
}
