namespace OpenNetPdf.Samples.Web;

internal static class LayerObjectSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["bindings"];
    internal static readonly string[] Controls = ["foreign-image", "unknown-image-membership", "unknown-form-membership",
        "unknown-link-membership", "remove-image-binding", "remove-form-binding", "remove-link-binding"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 1, MaxImages = 8, MaxIndirectObjects = 512,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 16,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 2048,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 16_384,
        MaxTransparencyGroups = 4, MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxNavigationNodes = 512, MaxNavigationDepth = 16, MaxNavigationTextBytes = 8192, MaxLinksPerPage = 8,
        MaxContentCommandsPerPage = 512, MaxGraphicsStateDepth = 16,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 8192,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 16_384, MaxLifetimeImageDecodedBytes = 65_536,
        MaxContentBytesPerStream = LayerAuthoringSample.OutputLimit, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 150_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = LayerAuthoringSample.OutputLimit, MaxPages = 2, MaxIndirectObjects = 512,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 16,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 2048,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 16_384,
        MaxNavigationNodes = 512, MaxNavigationDepth = 16, MaxNavigationTextBytes = 8192, MaxLinksPerPage = 8,
        MaxTransparencyGroups = 4, MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxImageResources = 8, MaxImageMaskResources = 8, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = LayerAuthoringSample.OutputLimit, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 150_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfLinkAnnotation Link(string? membership, bool print, double bottom, bool external) =>
        new(new PdfPageBox(30, bottom, 550, bottom + 24), external
            ? new PdfUriTarget("https://example.invalid/optional-content")
            : new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)),
            "Inert optional-content link", Print: print) { OptionalContentMembershipId = membership };

    private static PdfTransparencyGroup Swatch(PdfDocumentBuilder builder, string membership, CancellationToken token)
    {
        var group = builder.BeginTransparencyGroup(new()
        { Bounds = new PdfPageBox(0, 0, 80, 40), OptionalContentMembershipId = membership }, token);
        group.SetFillRgb(.2m, .6m, .8m, token);
        group.MoveTo(0, 0, token); group.LineTo(80, 0, token); group.LineTo(80, 40, token);
        group.LineTo(0, 40, token); group.ClosePath(token); group.Fill(PdfFillRule.Nonzero, token);
        return group.Complete(token);
    }

    private static object Navigation(PdfNavigation navigation) => new
    {
        pageLinks = navigation.PageLinks.Select(page => new { page.PageIndex,
            links = page.Links.Select(link => new { link.Rectangle, target = (object?)link.Target,
                link.Contents, link.Print, link.OptionalContentMembershipId }).ToArray() }).ToArray()
    };

    private static object Constraints(PdfOptionalContent graph, CancellationToken token)
    {
        var initial = graph.Evaluate(new() { MaxWork = 1_000_000,
            MaxAccountedStorageBytes = 8_388_608, Deadline = TimeSpan.FromSeconds(30) }, token);
        var allOn = graph.Evaluate(new() { Overrides = [new("a", true), new("b", true)],
            MaxWork = 1_000_000, MaxAccountedStorageBytes = 8_388_608, Deadline = TimeSpan.FromSeconds(30) }, token);
        object Row(PdfOptionalContentState state) => new
        {
            state.ConfigurationId, state.GroupStates,
            a = graph.IsVisible("a", state, token), b = graph.IsVisible("b", state, token),
            expression = graph.IsVisible("expression", state, token),
            anyOff = graph.IsVisible("any-off", state, token),
            explanation = "Each applicable object membership and enclosing marker must permit painting. These are pure membership decisions, excluding pixels, clipping, alpha and annotation display/print flags."
        };
        return new { initial = Row(initial), suppliedAllOn = Row(allOn) };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var first = LayerAuthoringSample.Slab(); using var repeated = LayerAuthoringSample.Slab();
        PdfOptionalContent authored;
        PdfNavigation authoredNavigation;
        object declared;
        using (var builder = Builder())
        {
            builder.SetOptionalContent(LayerAuthoringSample.Graph(), token);
            var font = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            var image = await LayerAuthoringSample.Image(builder, asynchronous, token).ConfigureAwait(false);
            var group = builder.BeginTransparencyGroup(new()
            { Bounds = new PdfPageBox(0, 0, 220, 70), OptionalContentMembershipId = "expression" }, token);
            group.BeginOptionalContent("a", token);
            group.DrawText(font, "Bound Form; internal marker a", 5, 50, 11, token);
            group.DrawImage(image, 5, 5, 30, 30, token);
            group.EndOptionalContent(token);
            var form = group.Complete(token);
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawText(font, "Object membership and enclosing markers", 28, 752, 15, token);
            page.DrawText(font, "Original PNG, bound variant, original PNG reused", 28, 720, 10, token);
            page.DrawImage(image, 40, 650, 60, 60, token);
            var bound = builder.WithImageOptionalContent(image, "b", token);
            page.DrawImage(bound, 220, 650, 60, 60, token);
            page.DrawImage(image, 400, 650, 60, 60, token);
            page.BeginOptionalContent("a", token);
            page.DrawImage(bound, 40, 560, 60, 60, token);
            page.BeginOptionalContent("any-off", token);
            page.DrawImage(bound, 220, 560, 60, 60, token);
            page.EndOptionalContent(token); page.EndOptionalContent(token);
            page.DrawTransparencyGroup(form, 1, 0, 0, 1, 30, 450, token);
            page.BeginOptionalContent("b", token);
            page.DrawTransparencyGroup(form, 1, 0, 0, 1, 310, 450, token);
            page.EndOptionalContent(token);
            page.BeginOptionalContent("a", token); page.BeginOptionalContent("any-off", token);
            page.DrawTransparencyGroup(form, 1, 0, 0, 1, 30, 350, token);
            page.EndOptionalContent(token); page.EndOptionalContent(token);
            page.DrawText(font, "Link annotations retain their own Print flag and membership", 28, 310, 10, token);
            builder.SetPageLinks(0,
                [Link("a", true, 260, false), Link("b", true, 220, true),
                    Link("a", false, 180, false), Link(null, true, 140, true)], token);
            authored = builder.GetOptionalContent(token); authoredNavigation = builder.GetNavigation(token);
            declared = new
            {
                image = new { image.PixelWidth, image.PixelHeight,
                    variantBinding = "b", sourceHandleReusedAfterBinding = true,
                    payload = "Immutable variant shares owned payload/codec state by contract; no allocation measurement or byte comparison." },
                occurrences = new[]
                {
                    new { objectKind = "image", objectMembership = (string?)null, enclosing = Array.Empty<string>() },
                    new { objectKind = "image", objectMembership = (string?)"b", enclosing = Array.Empty<string>() },
                    new { objectKind = "image", objectMembership = (string?)"b", enclosing = new[] { "a" } },
                    new { objectKind = "image", objectMembership = (string?)"b", enclosing = new[] { "a", "any-off" } },
                    new { objectKind = "Form", objectMembership = (string?)"expression", enclosing = Array.Empty<string>() },
                    new { objectKind = "Form", objectMembership = (string?)"expression", enclosing = new[] { "b" } },
                    new { objectKind = "Form", objectMembership = (string?)"expression", enclosing = new[] { "a", "any-off" } }
                },
                innerFormMarker = "a"
            };
            await LayerAuthoringSample.Save(builder, first, asynchronous, token).ConfigureAwait(false);
            await LayerAuthoringSample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        first.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(first, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(first, OpenOptions(), token);
        PdfOptionalContent reopened;
        PdfNavigation navigation;
        PdfPageText text;
        try
        {
            reopened = asynchronous ? await reader.GetOptionalContentAsync(token).ConfigureAwait(false) : reader.GetOptionalContent(token);
            navigation = asynchronous ? await reader.GetNavigationAsync(token).ConfigureAwait(false) : reader.GetNavigation(token);
            var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 8192,
                MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192, MaxFormDepth = 8,
                MaxFormInvocations = 64, Deadline = TimeSpan.FromSeconds(30) };
            text = asynchronous ? await reader.GetPageTextAsync(0, options, token).ConfigureAwait(false)
                : reader.GetPageText(0, options, token);
        }
        finally { if (asynchronous) await reader.DisposeAsync().ConfigureAwait(false); else reader.Dispose(); }
        token.ThrowIfCancellationRequested(); var bytes = first.ToArray(); var repeatBytes = repeated.Length;
        first.Dispose(); repeated.Dispose();
        return new(bytes, new
        {
            status = Status, recipe, asynchronous, declared,
            authoredGraph = LayerAuthoringSample.Snapshot(authored, token), authoredDecisions = Constraints(authored, token),
            authoredLinks = Navigation(authoredNavigation), reopenedGraph = LayerAuthoringSample.Snapshot(reopened, token),
            reopenedLinks = Navigation(navigation), allContentText = text.Text,
            outputBytes = bytes.Length, repeatedOutputBytes = repeatBytes, limits = Limits(),
            note = "Detached reports after builder, reader and input closure. Declared object bindings are not a native-object getter or pixel observation. Native graph/link and AllContent projections are observations without comparisons or independent oracles. No URI is opened; no active page import runs."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        PdfOptionalContent before, after;
        PdfNavigation navigation;
        object diagnostic = new { };
        using (var builder = Builder())
        using (var foreign = Builder())
        {
            builder.SetOptionalContent(LayerAuthoringSample.Graph(), token);
            var page = builder.AddPage(new PdfPageSize(612, 792));
            PdfImage? image = null, foreignImage = null;
            if (control is "unknown-image-membership" or "remove-image-binding")
                image = await LayerAuthoringSample.Image(builder, asynchronous, token).ConfigureAwait(false);
            if (control == "foreign-image") foreignImage = await LayerAuthoringSample.Image(foreign, asynchronous, token).ConfigureAwait(false);
            if (control == "remove-image-binding")
                page.DrawImage(builder.WithImageOptionalContent(image!, "b", token), 20, 20, 30, 30, token);
            if (control == "remove-form-binding")
                page.DrawTransparencyGroup(Swatch(builder, "b", token), 1, 0, 0, 1, 0, 0, token);
            if (control is "remove-link-binding" or "unknown-link-membership")
                builder.SetPageLinks(0, [Link("a", true, 20, false)], token);
            var empty = new PdfOptionalContent([], [], new PdfOptionalContentConfiguration("default"), []);
            var badLink = Link("unknown", true, 20, false);
            before = builder.GetOptionalContent(token);
            var refused = false;
            var expectedParameter = control switch
            {
                "foreign-image" => "image", "unknown-image-membership" => "membershipId",
                "unknown-form-membership" => "options", "unknown-link-membership" => "links", _ => null
            };
            // Asset loading, graph/page setup and existing binding publication are outside the catch.
            try
            {
                switch (control)
                {
                    case "foreign-image": builder.WithImageOptionalContent(foreignImage!, "a", token); break;
                    case "unknown-image-membership": builder.WithImageOptionalContent(image!, "unknown", token); break;
                    case "unknown-form-membership":
                        builder.BeginTransparencyGroup(new() { Bounds = new PdfPageBox(0, 0, 20, 20),
                            OptionalContentMembershipId = "unknown" }, token); break;
                    case "unknown-link-membership": builder.SetPageLinks(0, [badLink], token); break;
                    default: builder.SetOptionalContent(empty, token); break;
                }
            }
            catch (ArgumentException error) when (expectedParameter is not null &&
                error.GetType() == typeof(ArgumentException) && error.ParamName == expectedParameter)
            { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
            catch (InvalidOperationException) when (expectedParameter is null)
            { refused = true; diagnostic = new { exception = "InvalidOperationException" }; }
            if (!refused) throw new InvalidOperationException("The fixed object-membership refusal unexpectedly succeeded.");
            after = builder.GetOptionalContent(token); navigation = builder.GetNavigation(token);
        }
        return new { status = Status, control, asynchronous, refused = true, diagnostic,
            before = LayerAuthoringSample.Snapshot(before, token), after = LayerAuthoringSample.Snapshot(after, token),
            retainedLinks = Navigation(navigation), limits = Limits(),
            note = "Only the intended diagnostic is handled. Unexpected success, unrelated errors and cancellation propagate. Detached observations are not an equality assertion or output oracle." };
    }

    private static object Limits() => new { outputBytes = LayerAuthoringSample.OutputLimit, pages = 2,
        imageHandles = 8, imageResources = 8, imageMaskResources = 8, groups = 8, memberships = 16,
        graphNodes = 2048, graphDepth = 16, graphTextBytes = 16_384, formDepth = 8, formInvocations = 64,
        linksPerPage = 8, objects = 512, storageBytesPerOwner = 33_554_432,
        operationWork = 20_000_000, lifetimeWork = 150_000_000, operationDeadlineSeconds = 30,
        requestDeadlineSeconds = 120, controlDeadlineSeconds = 90,
        buffers = "Two fixed nonexpanding 1 MiB slabs and one detached response array at most 1 MiB; original PNG and licensed font only." };
}
