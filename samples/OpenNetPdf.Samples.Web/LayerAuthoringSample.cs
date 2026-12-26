namespace OpenNetPdf.Samples.Web;

internal static class LayerAuthoringSample
{
    internal const string Status = "Implemented; verification deferred";
    internal const int OutputLimit = 1_048_576;
    internal static readonly string[] Recipes = ["markers", "programs"];
    internal static readonly string[] Controls = ["unmatched-end", "unfinished-save", "unknown-membership", "referenced-deletion",
        "inert-appearance-activation", "inert-appearance-import"];
    internal sealed record Result(byte[] Pdf, object Description);

    internal static PdfOptionalContent Graph() => new(
        [new("a", "Shared display name", ["View"]), new("b", "Shared display name", ["View"])],
        [new("any-on", ["a", "b"], PdfOptionalContentPolicy.AnyOn),
            new("all-on", ["a", "b"], PdfOptionalContentPolicy.AllOn),
            new("any-off", ["a", "b"], PdfOptionalContentPolicy.AnyOff),
            new("all-off", ["a", "b"], PdfOptionalContentPolicy.AllOff),
            new("unused-declaration", ["a", "b"], PdfOptionalContentPolicy.AnyOn),
            new("expression", ["a", "b"], PdfOptionalContentPolicy.AllOff,
                new PdfOptionalContentOr([new PdfOptionalContentGroupExpression("a"),
                    new PdfOptionalContentNot(new PdfOptionalContentGroupExpression("b"))]))],
        new("default", OffGroupIds: ["b"], Order:
            [new PdfOptionalContentOrderFolder("Two distinct identities",
                [new PdfOptionalContentOrderGroup("a"), new PdfOptionalContentOrderGroup("b")])]),
        [new("both-off", OffGroupIds: ["a", "b"])]);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 4, MaxFonts = 1, MaxImages = 1, MaxIndirectObjects = 512,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 16,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 1024,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 16_384,
        MaxPatterns = 4, MaxPatternDepth = 8, MaxPatternInvocations = 64,
        MaxPatternDataBytes = 65_536, MaxTransparencyGroups = 4,
        MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxContentCommandsPerPage = 512, MaxGraphicsStateDepth = 16,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 8192,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 16_384, MaxLifetimeImageDecodedBytes = 32_768,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 150_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 4, MaxIndirectObjects = 512,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 16,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 1024,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 16_384,
        MaxPatterns = 4, MaxPatternDepth = 8, MaxPatternInvocations = 64,
        MaxPatternDataBytes = 65_536, MaxTransparencyGroups = 4,
        MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 4096,
        MaxGraphicsStateDepth = 16, MaxContentBytesPerStream = OutputLimit,
        MaxLifetimeContentBytes = 4_194_304, MaxAccountedStorageBytes = 33_554_432,
        MaxWorkPerOperation = 20_000_000, MaxLifetimeWork = 150_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    };

    internal static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }

    internal static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }

    internal static async Task<PdfFont> Font(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var source = typeof(LayerAuthoringSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
            MaxSubsetBytes = 65_536, MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(source, options, token);
    }

    internal static async Task<PdfImage> Image(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var source = typeof(LayerAuthoringSample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed original PNG is missing.");
        var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65_536,
            MaxDimension = 64, MaxPixels = 4096, MaxChunks = 64,
            MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 };
        return asynchronous ? await builder.AddPngAsync(source, options, token).ConfigureAwait(false)
            : builder.AddPng(source, options, token);
    }

    private static void Box(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + width, y, token);
        page.LineTo(x + width, y + height, token); page.LineTo(x, y + height, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }

    private static void Markers(PdfDocumentBuilder builder, PdfFont font, PdfImage image, CancellationToken token)
    {
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "Native optional-content markers", 28, 752, 16, token);
        page.DrawText(font, "Layer hiding keeps content in the PDF. Verification deferred.", 28, 724, 10, token);
        string[] memberships = ["any-on", "all-on", "any-off", "all-off", "expression"];
        for (var i = 0; i < memberships.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var y = 650 - i * 85;
            page.DrawText(font, memberships[i], 28, y + 32, 11, token);
            page.BeginOptionalContent(memberships[i], token);
            page.SetFillRgb(.15m, .45m, .8m, token); Box(page, 180, y, 180, 30, token);
            page.SetFillGray(0, token); page.DrawText(font, "Retained layer text", 185, y + 9, 10, token);
            page.DrawImage(image, 390, y, 30, 30, token);
            page.EndOptionalContent(token);
        }
        page.BeginOptionalContent("a", token);
        page.SaveGraphicsState(token);
        page.BeginOptionalContent("b", token);
        page.DrawText(font, "Nested a AND b, including after Q", 28, 175, 11, token);
        page.RestoreGraphicsState(token);
        // Q restores graphics state; the inner optional marker still requires EMC.
        page.DrawImage(image, 360, 160, 30, 30, token);
        page.EndOptionalContent(token);
        page.DrawText(font, "Only outer a remains here", 28, 130, 11, token);
        page.EndOptionalContent(token);
        page.DrawText(font, "Unconditional tail after both EMC operators", 28, 85, 11, token);
    }

    private static void Programs(PdfDocumentBuilder builder, PdfFont font, PdfImage image, CancellationToken token)
    {
        var group = builder.BeginTransparencyGroup(new() { Bounds = new PdfPageBox(0, 0, 220, 80) }, token);
        group.BeginOptionalContent("a", token);
        group.DrawText(font, "Group program: a", 5, 60, 12, token);
        group.BeginOptionalContent("any-off", token);
        group.SetFillRgb(.2m, .7m, .4m, token);
        group.MoveTo(5, 5, token); group.LineTo(180, 5, token); group.LineTo(180, 40, token);
        group.LineTo(5, 40, token); group.ClosePath(token); group.Fill(PdfFillRule.Nonzero, token);
        group.DrawImage(image, 185, 5, 30, 30, token);
        group.EndOptionalContent(token); group.EndOptionalContent(token);
        var form = group.Complete(token);

        var cell = builder.BeginTilingPattern(new()
        { Bounds = new PdfPageBox(0, 0, 80, 50), XStep = 90, YStep = 60 }, token);
        cell.BeginOptionalContent("expression", token);
        cell.SetFillRgb(.7m, .25m, .5m, token);
        cell.MoveTo(0, 0, token); cell.LineTo(70, 0, token); cell.LineTo(70, 40, token);
        cell.LineTo(0, 40, token); cell.ClosePath(token); cell.Fill(PdfFillRule.Nonzero, token);
        cell.DrawText(font, "CELL", 3, 25, 10, token); cell.DrawImage(image, 45, 4, 20, 20, token);
        cell.EndOptionalContent(token);
        var pattern = cell.Complete(token);

        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "Independent Form and tiling programs", 28, 752, 16, token);
        page.DrawText(font, "Each recorded program balances its own optional markers.", 28, 724, 10, token);
        page.DrawTransparencyGroup(form, 1, 0, 0, 1, 40, 575, token);
        page.BeginOptionalContent("b", token);
        page.DrawTransparencyGroup(form, 1, 0, 0, 1, 320, 575, token);
        page.EndOptionalContent(token);
        page.DrawText(font, "Second Form also inherits the enclosing page b marker.", 28, 545, 10, token);
        page.BeginOptionalContent("any-off", token);
        page.SaveGraphicsState(token); page.SetFillPattern(pattern, default, token);
        Box(page, 40, 250, 500, 240, token); page.RestoreGraphicsState(token);
        page.EndOptionalContent(token);
        page.DrawText(font, "Pattern cell text is decorative; text extraction is not rasterization.", 28, 210, 10, token);
        page.DrawText(font, "No marker opens in one program and closes in another.", 28, 180, 10, token);
    }

    internal static object Snapshot(PdfOptionalContent graph, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Explicit projections preserve expression and Order variants in JSON.
        object Expression(PdfOptionalContentExpression expression) => expression switch
        {
            PdfOptionalContentGroupExpression group => new { kind = "group", group.GroupId },
            PdfOptionalContentNot negation => new { kind = "not", operand = Expression(negation.Operand) },
            PdfOptionalContentAnd conjunction => new { kind = "and", operands = conjunction.Operands.Select(Expression).ToArray() },
            PdfOptionalContentOr disjunction => new { kind = "or", operands = disjunction.Operands.Select(Expression).ToArray() },
            _ => throw new InvalidOperationException("Unknown fixed expression variant.")
        };
        object Order(PdfOptionalContentOrderNode node) => node switch
        {
            PdfOptionalContentOrderGroup group => new { kind = "group", group.GroupId },
            PdfOptionalContentOrderFolder folder => new { kind = "folder", folder.Label, children = folder.Children.Select(Order).ToArray() },
            _ => throw new InvalidOperationException("Unknown fixed Order variant.")
        };
        var initial = graph.Evaluate(new() { MaxWork = 1_000_000, MaxAccountedStorageBytes = 8_388_608,
            Deadline = TimeSpan.FromSeconds(30) }, token);
        var alternate = graph.Evaluate(new() { ConfigurationId = graph.Configurations[0].Id,
            MaxWork = 1_000_000, MaxAccountedStorageBytes = 8_388_608,
            Deadline = TimeSpan.FromSeconds(30) }, token);
        object Decisions(PdfOptionalContentState state) => new
        {
            state.ConfigurationId, state.Intents, state.GroupStates,
            memberships = graph.Memberships.Select(item => new
            { item.Id, visible = graph.IsVisible(item.Id, state, token) }).ToArray()
        };
        return new { groups = graph.Groups.Select(group => new { group.Id, group.Name, group.Intents }).ToArray(),
            memberships = graph.Memberships.Select(item => new
            { item.Id, item.GroupIds, policy = item.Policy.ToString(), expression = item.Expression is null ? null : Expression(item.Expression) }).ToArray(),
            configuration = new { graph.DefaultConfiguration.Id,
                baseState = graph.DefaultConfiguration.BaseState.ToString(), graph.DefaultConfiguration.OnGroupIds,
                graph.DefaultConfiguration.OffGroupIds, graph.DefaultConfiguration.Intents,
                order = graph.DefaultConfiguration.Order.Select(Order).ToArray() },
            alternateConfigurations = graph.Configurations.Select(item => new { item.Id,
                baseState = item.BaseState.ToString(), item.OnGroupIds, item.OffGroupIds, item.Intents }).ToArray(),
            initial = Decisions(initial), alternate = Decisions(alternate) };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var generated = Slab(); using var repeated = Slab();
        PdfOptionalContent builderSnapshot;
        using (var builder = Builder())
        {
            builder.SetOptionalContent(Graph(), token);
            var font = await Font(builder, asynchronous, token).ConfigureAwait(false);
            var image = await Image(builder, asynchronous, token).ConfigureAwait(false);
            if (recipe == "markers") Markers(builder, font, image, token); else Programs(builder, font, image, token);
            builderSnapshot = builder.GetOptionalContent(token);
            await Save(builder, generated, asynchronous, token).ConfigureAwait(false);
            await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        generated.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(generated, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(generated, OpenOptions(), token);
        PdfOptionalContent reopened;
        object[] text;
        try
        {
            reopened = asynchronous ? await reader.GetOptionalContentAsync(token).ConfigureAwait(false) : reader.GetOptionalContent(token);
            text = new object[reader.PageCount];
            for (var i = 0; i < text.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                // AllContent is the default; no layer-state projection is requested in I37-03.
                var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 8192,
                    MaxFormDepth = 8, MaxFormInvocations = 64, Deadline = TimeSpan.FromSeconds(30) };
                var extraction = asynchronous ? await reader.GetPageTextAsync(i, options, token).ConfigureAwait(false)
                    : reader.GetPageText(i, options, token);
                text[i] = new { page = i, extraction.Text, glyphCount = extraction.Glyphs.Count };
            }
        }
        finally
        { if (asynchronous) await reader.DisposeAsync().ConfigureAwait(false); else reader.Dispose(); }
        token.ThrowIfCancellationRequested();
        var bytes = generated.ToArray(); var repeatedBytes = repeated.Length;
        generated.Dispose(); repeated.Dispose();
        // The detached graphs are consumed after builder, reader and source stream close.
        var report = new { status = Status, recipe, asynchronous,
            authored = Snapshot(builderSnapshot, token), reopened = Snapshot(reopened, token),
            allContentText = text, outputBytes = bytes.Length, repeatedOutputBytes = repeatedBytes,
            buffers = "Two fixed nonexpanding 1 MiB output slabs; one detached response array at most 1 MiB. No payload deduplication or byte-equality assertion.",
            note = "Runtime observations only. Hidden logical text remains retained and inspectable; no rendering, secure erasure, independent output validation or performance measurement.",
            ownerClosure = "Font/PNG sources close before saves; builder and reopened reader/source close before detached graph projection." };
        return new(bytes, report);
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(60)); token = deadline.Token;
        if (control is "inert-appearance-activation" or "inert-appearance-import")
            return await InertAppearanceControl(control, asynchronous, token).ConfigureAwait(false);
        PdfOptionalContent observed;
        string? parameter = null;
        var refused = false;
        using (var builder = Builder())
        {
            builder.SetOptionalContent(Graph(), token);
            var empty = new PdfOptionalContent([], [], new PdfOptionalContentConfiguration("default"), []);
            var page = builder.AddPage(new PdfPageSize(612, 792));
            using var output = Slab();
            if (control == "unfinished-save") page.BeginOptionalContent("a", token);
            if (control == "referenced-deletion")
            { page.BeginOptionalContent("a", token); Box(page, 10, 10, 20, 20, token); page.EndOptionalContent(token); }
            // Setup is outside this narrow diagnostic catch; unrelated errors propagate.
            try
            {
                switch (control)
                {
                    case "unmatched-end": page.EndOptionalContent(token); break;
                    case "unfinished-save": await Save(builder, output, asynchronous, token).ConfigureAwait(false); break;
                    case "unknown-membership": page.BeginOptionalContent("unlisted", token); break;
                    case "referenced-deletion": builder.SetOptionalContent(empty, token); break;
                }
            }
            catch (InvalidOperationException) when (control != "unknown-membership") { refused = true; }
            catch (ArgumentException exception) when (control == "unknown-membership" &&
                exception.GetType() == typeof(ArgumentException) && exception.ParamName == "membershipId")
            { refused = true; parameter = exception.ParamName; }
            if (!refused) throw new InvalidOperationException("The fixed refusal unexpectedly succeeded.");
            observed = builder.GetOptionalContent(token);
        }
        return new { status = Status, control, asynchronous, refused, parameter,
            observedGroupIds = observed.Groups.Select(group => group.Id).ToArray(),
            note = "Only the specified authoring-state or unknown-membership diagnostic is handled. No success/output oracle or verification claim." };
    }

    private static async Task<object> InertAppearanceControl(string control, bool asynchronous, CancellationToken token)
    {
        using var source = typeof(LayerAuthoringSample).Assembly.GetManifestResourceStream("sample-layers/activation-link-appearance.pdf")
            ?? throw new InvalidOperationException("The fixed inert appearance fixture is missing.");
        var reader = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(source, OpenOptions(), token);
        try
        {
            using var builder = Builder();
            if (control == "inert-appearance-activation") await Import().ConfigureAwait(false);
            else { builder.SetOptionalContent(Graph(), token); builder.AddPage(new PdfPageSize(612, 792)); }
            bool refused = false;
            try
            {
                if (control == "inert-appearance-activation") builder.SetOptionalContent(Graph(), token);
                else await Import().ConfigureAwait(false);
            }
            catch (InvalidOperationException) { refused = true; }
            if (!refused) throw new InvalidOperationException("The fixed inert appearance activation unexpectedly succeeded.");
            var retained = builder.GetOptionalContent(token);
            return new { status = Status, control, asynchronous, refused,
                retainedGroupIds = retained.Groups.Select(group => group.Id).ToArray(),
                note = "The source has no OCProperties and no link OC entry; only its admitted appearance Form has inert OC. The fixed URI is retained metadata and never opened. No successful output or correctness claim." };

            async Task Import()
            {
                var options = new PdfNavigationImportOptions { DestinationNamePrefix = "inert/" };
                if (asynchronous) _ = await builder.ImportPagesWithNavigationAsync(reader, [0], options, cancellationToken: token).ConfigureAwait(false);
                else _ = builder.ImportPagesWithNavigation(reader, [0], options, cancellationToken: token);
            }
        }
        finally { if (asynchronous) await reader.DisposeAsync().ConfigureAwait(false); else reader.Dispose(); }
    }
}
