namespace OpenNetPdf.Samples.Web;

internal static class ContentImageSample
{
    internal static readonly string[] Recipes = ["copied-replace", "copied-remove", "authored-replace", "authored-remove", "bound-replace",
        "copied-bound-group", "copied-bound-member", "copied-bound-overlay"];
    internal static readonly string[] Controls = ["foreign-image", "foreign-selection", "stale", "replacement-cap", "membership", "copied-membership"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static async Task<PdfImage> Image(PdfDocumentBuilder builder, bool alpha, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ContentImageSample).Assembly.GetManifestResourceStream(alpha ? "sample-png/rgba.png" : "sample-png/rgb.png")
            ?? throw new InvalidOperationException("The fixed original PNG is missing.");
        var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64,
            MaxPixels = 4096, MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 };
        return asynchronous ? await builder.AddPngAsync(input, options, token).ConfigureAwait(false)
            : builder.AddPng(input, options, token);
    }

    private static async Task Populate(PdfDocumentBuilder builder, bool authored, bool bound, bool asynchronous, CancellationToken token)
    {
        if (authored)
        {
            var image = await Image(builder, false, asynchronous, token).ConfigureAwait(false);
            if (bound)
            {
                builder.SetOptionalContent(new([new("a", "Retained image membership", ["View"]),
                    new("b", "Incompatible replacement membership", ["View"])], [], new("default"), []), token);
                image = builder.WithImageOptionalContent(image, "a", token);
            }
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawImage(image, 30, 640, 80, 40, token);
            page.DrawImage(image, 180, 640, 40, 80, token);
            return;
        }
        using var input = typeof(ContentImageSample).Assembly.GetManifestResourceStream("sample-content/inventory-images.pdf")
            ?? throw new InvalidOperationException("The original shared-image input is missing.");
        var source = asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
        try { await ContentInventorySample.Import(builder, source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static async Task<PdfOptionalContent> PopulateCopiedBound(PdfDocumentBuilder builder, bool membership,
        bool repeatImport, bool asynchronous, CancellationToken token)
    {
        using var generated = ContentInventorySample.Slab();
        using (var original = ContentInventorySample.Builder())
        {
            PdfOptionalContentMembership[] members = membership ? [new("member", ["group"])] : [];
            original.SetOptionalContent(new([new("group", "Fixed source membership", ["View"])],
                members, new("default"), []), token);
            var image = await Image(original, false, asynchronous, token).ConfigureAwait(false);
            image = original.WithImageOptionalContent(image, membership ? "member" : "group", token);
            var page = original.AddPage(new(612, 792));
            page.DrawImage(image, 30, 640, 80, 40, token);
            page.DrawImage(image, 180, 640, 40, 80, token);
            await ContentInventorySample.Save(original, generated, asynchronous, token).ConfigureAwait(false);
        }
        generated.Position = 0;
        var source = asynchronous
            ? await PdfDocument.OpenAsync(generated, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(generated, ContentInventorySample.OpenOptions(), token);
        try
        {
            await ContentInventorySample.Import(builder, source, asynchronous, token).ConfigureAwait(false);
            if (repeatImport) await ContentInventorySample.Import(builder, source, asynchronous, token).ConfigureAwait(false);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        return builder.GetOptionalContent(token);
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        bool bound = recipe == "bound-replace";
        using var output = ContentInventorySample.Slab();
        using var repeated = ContentInventorySample.Slab();
        PdfPageContentSnapshot before, after;
        PdfContentEditReport edit;
        PdfContentEditReport? preliminaryEdit = null;
        string? explicitMembershipId = null;
        using (var builder = ContentInventorySample.Builder())
        {
            PdfOptionalContent? imported = null;
            if (recipe is "copied-bound-group" or "copied-bound-member" or "copied-bound-overlay")
                imported = await PopulateCopiedBound(builder, recipe != "copied-bound-group", false, asynchronous, token).ConfigureAwait(false);
            else await Populate(builder, !recipe.StartsWith("copied-", StringComparison.Ordinal), bound, asynchronous, token).ConfigureAwait(false);
            var replacement = await Image(builder, true, asynchronous, token).ConfigureAwait(false);
            before = builder.GetPageContent(0, token);
            var selected = before.Elements.First(element => element.Kind == PdfContentElementKind.Image);
            if (recipe == "copied-bound-overlay")
            {
                preliminaryEdit = builder.ReplaceImage(selected, replacement, token);
                selected = builder.GetPageContent(0, token).Elements.First(element => element.Kind == PdfContentElementKind.Image);
            }
            if (imported is not null)
            {
                explicitMembershipId = recipe == "copied-bound-group" ? imported.Groups[0].Id : imported.Memberships[0].Id;
                replacement = builder.WithImageOptionalContent(replacement, explicitMembershipId, token);
            }
            edit = recipe.EndsWith("remove", StringComparison.Ordinal) ? builder.RemoveImage(selected, token)
                : builder.ReplaceImage(selected, replacement, token);
            after = builder.GetPageContent(0, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reopened = asynchronous ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        PdfPageContentSnapshot? roundtrip = null;
        PdfOptionalContent graph;
        try
        {
            graph = asynchronous ? await reopened.GetOptionalContentAsync(token).ConfigureAwait(false) : reopened.GetOptionalContent(token);
            using var owned = ContentInventorySample.Builder();
            await ContentInventorySample.Import(owned, reopened, asynchronous, token).ConfigureAwait(false);
            roundtrip = owned.GetPageContent(0, token);
        }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred",
            recipe, asynchronous, explicitMembershipId, preliminaryEdit, edit, before = ContentInventorySample.Describe(before, token),
            after = ContentInventorySample.Describe(after, token),
            reopened = roundtrip is null ? null : ContentInventorySample.Describe(roundtrip, token), graph,
            repeatedOutputBytes = repeated.Length,
            assembly = "Bound output reimport implemented — verification deferred.",
            note = "One shared image use changes; source closes before editing. Reports include the saved graph and a new owner's inventory after reimport, without byte/pixel comparisons. No secure-erasure or fidelity result is claimed." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = ContentInventorySample.Builder(control == "replacement-cap" ? 1 : 16_777_216);
        PdfOptionalContent? imported = null;
        if (control == "copied-membership")
            imported = await PopulateCopiedBound(builder, true, true, asynchronous, token).ConfigureAwait(false);
        else await Populate(builder, control == "membership", control == "membership", asynchronous, token).ConfigureAwait(false);
        var replacement = await Image(builder, true, asynchronous, token).ConfigureAwait(false);
        if (control == "membership") replacement = builder.WithImageOptionalContent(replacement, "b", token);
        if (imported is not null)
            replacement = builder.WithImageOptionalContent(replacement, imported.Memberships[imported.Memberships.Count - 1].Id, token);
        var snapshot = builder.GetPageContent(0, token);
        var selected = snapshot.Elements.First(element => element.Kind == PdfContentElementKind.Image &&
            element.InvocationPath.Count == 1);
        using var other = ContentInventorySample.Builder();
        var foreign = control == "foreign-image" ? await Image(other, true, asynchronous, token).ConfigureAwait(false) : null;
        if (control == "stale") builder.RemoveImage(selected, token);
        bool refused = false; object? diagnostic = null;
        try
        {
            if (control == "foreign-selection") other.RemoveImage(selected, token);
            else builder.ReplaceImage(selected, foreign ?? replacement, token);
        }
        catch (ArgumentException error) when (error.GetType() == typeof(ArgumentException) &&
            error.ParamName == (control == "foreign-selection" ? "element" : "image") &&
            (control is "foreign-image" or "foreign-selection" or "membership" or "copied-membership"))
        { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
        catch (InvalidOperationException error) when (control == "stale" && error.GetType() == typeof(InvalidOperationException))
        { refused = true; diagnostic = new { exception = "InvalidOperationException" }; }
        catch (PdfException error) when (error.Operation == "ReplaceImage" &&
            control == "replacement-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxContentEditReplacementBytes")
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The image-edit refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused, diagnostic, note = "Unexecuted consumer; setup outside catch, unrelated errors/cancellation propagate." };
    }
}
