using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationNotesSample
{
    internal static readonly string[] Recipes = ["note", "icons", "popup", "rich-comment", "opacity", "transparent", "hidden",
        "replace-remove", "mixed-order", "source-close", "fixed-view-scale", "native-fallback", "native-unknown-icon", "native-reply"];
    internal static readonly string[] Controls = ["contents-lf", "invalid-rectangle", "invalid-icon", "unknown-flags", "locked-remove", "locked-replace", "popup-direct", "reply-member", "point-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(bool pointCap = false) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 4, MaxFonts = 4, MaxIndirectObjects = 2048, MaxLinksPerPage = 32, MaxFormFields = 16, MaxFormWidgets = 16,
        MaxFormNodes = 16_384, MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 262_144,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 32_768, MaxAnnotationPoints = pointCap ? 1 : 16_384,
        MaxAnnotationTextBytes = 262_144, MaxAnnotationAppearanceBytes = 1_048_576, MaxAnnotationDepth = 32,
        MaxContentCommandsPerPage = 16_384, MaxGraphicsStateDepth = 64, MaxContentBytesPerStream = 1_048_576,
        MaxLifetimeContentBytes = 16_777_216, MaxAccountedStorageBytes = 268_435_456,
        MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    });

    // Repeated import can produce three pages; keep acquisition bounded by the
    // same four-page journey limit instead of the unrelated two-page sample.
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit,
        MaxPages = 4, MaxIndirectObjects = 2048, MaxLinksPerPage = 32,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 32_768,
        MaxAnnotationPoints = 16_384, MaxAnnotationTextBytes = 262_144,
        MaxAnnotationAppearanceBytes = 1_048_576, MaxAnnotationDepth = 32,
        MaxContentBytesPerStream = 1_048_576, MaxContentOperatorsPerPage = 16_384,
        MaxGraphicsStateDepth = 64, MaxLifetimeContentBytes = 16_777_216,
        MaxAccountedStorageBytes = 268_435_456, MaxWorkPerOperation = 300_000_000,
        MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static PdfTextAnnotationDefinition Note(string name, PdfNoteIcon icon = PdfNoteIcon.Note, bool popup = false) => new(new(30, 650, 54, 674)) {
        Name = name, Contents = "Fixed plain comment\rA separate paragraph", ModifiedDate = "Fixed modification text",
        Author = "Sample author", Subject = "Original bounded note", CreationDate = "D:20261019120000Z",
        Icon = icon, Popup = popup ? new(new(65, 490, 285, 640), true) : null
    };

    private static void Populate(PdfDocumentBuilder builder, string recipe, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        if (recipe == "icons") {
            var icons = Enum.GetValues<PdfNoteIcon>();
            for (int i = 0; i < icons.Length; i++) builder.AddAnnotation(i / 4, new PdfTextAnnotationDefinition(new(30 + 70 * (i % 4), 650, 54 + 70 * (i % 4), 674)) {
                Name = "icon-" + icons[i], Contents = "Fixed " + icons[i] + " icon comment", Icon = icons[i]
            }, token);
        }
        else if (recipe == "rich-comment") builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) {
            Name = "rich-comment", Contents = "Literal <b>comment</b>\rIndependent plain text",
            RichTextXml = "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>Independent <b>rich</b> comment</p></body>",
            Popup = new(new(65, 490, 285, 640)), Open = false
        }, token);
        else if (recipe is "opacity" or "transparent" or "hidden") builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) {
            Name = recipe, Contents = "Fixed visibility and color data",
            Opacity = recipe == "opacity" ? .4m : 1,
            Color = recipe == "transparent" ? new([]) : new([.15, .6, .85]),
            Flags = recipe == "hidden" ? PdfAnnotationFlags.Hidden | PdfAnnotationFlags.Print : PdfAnnotationFlags.Print
        }, token);
        else builder.AddAnnotation(0, Note("first", popup: recipe is "popup" or "replace-remove" or "source-close" or "fixed-view-scale"), token);
    }

    internal static object Project(PdfPageAnnotations page) => new {
        page.PageIndex, Items = page.Items.Select(item => new {
            kind = item switch { PdfTextAnnotationInfo => "Text", PdfPopupAnnotationInfo => "Popup", PdfLinkAnnotationInfo => "Link", PdfWidgetAnnotationInfo => "Widget", _ => throw new InvalidOperationException("Unknown admitted snapshot kind.") },
            item.Index, item.Rectangle, item.Flags, item.Name, item.Contents, item.ModifiedDate, item.OptionalContentId,
            item.Appearance, item.BorderStyle, item.LegacyBorder,
            note = item is PdfTextAnnotationInfo text ? new { text.Author, text.Subject, text.CreationDate, text.RichTextXml, text.DefaultStyle,
                text.Opacity, text.Color, text.IconName, text.Open, text.PopupIndex, text.ReplyToIndex, text.ReplyType, text.State, text.StateModel, text.Intent } : null,
            popup = item is PdfPopupAnnotationInfo popup ? new { popup.ParentIndex, popup.Open } : null,
            link = item is PdfLinkAnnotationInfo link ? new { link.Link.Rectangle, Target = (object?)link.Link.Target,
                link.Link.Contents, link.Link.Print, link.Color, link.Border, link.HighlightMode, link.Quads } : null
        }).ToArray()
    };

    private static object[] Snapshot(PdfDocumentBuilder builder, int pages, CancellationToken token)
    {
        var result = new object[pages]; for (int i = 0; i < pages; i++) result[i] = Project(builder.GetAnnotations(i, token)); return result;
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab(); using var input = ContentInventorySample.Slab();
        object? original = null, before, after; int pages = 2;
        using (var builder = Builder()) {
            bool imported = recipe is "source-close" or "fixed-view-scale" || recipe.StartsWith("native-", StringComparison.Ordinal);
            if (imported) {
                if (recipe.StartsWith("native-", StringComparison.Ordinal)) {
                    byte[] bytes = NativeInput(recipe); input.Write(bytes);
                }
                else using (var sourceBuilder = Builder()) {
                    Populate(sourceBuilder, recipe, token); await ContentInventorySample.Save(sourceBuilder, input, asynchronous, token).ConfigureAwait(false);
                }
                input.Position = 0;
                var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(), token);
                try {
                    original = Project(asynchronous ? await source.GetAnnotationsAsync(0, token).ConfigureAwait(false) : source.GetAnnotations(0, token));
                    int[] selection = recipe.StartsWith("native-", StringComparison.Ordinal) ? [0, 0] : [0, 1, 0]; pages = selection.Length;
                    var options = new PdfImportOptions { MaxPagesPerImport = 3, MaxCopiedBytes = 4_194_304, MaxClosureObjects = 1024,
                        MaxReferenceDepth = 48, Deadline = TimeSpan.FromSeconds(60) };
                    if (asynchronous) await builder.ImportPagesAsync(source, selection, options, token).ConfigureAwait(false);
                    else builder.ImportPages(source, selection, options, token);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            }
            else if (recipe == "mixed-order") {
                builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
                builder.SetPageLinks(0, [new(new(100, 650, 250, 680), new PdfUriTarget("https://example.org/fixed"), "Inert fixed URI")], token);
                builder.AddAnnotation(0, Note("before-widget", popup: true), token);
                var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("fixed.field", new(font, 12)) { Value = "Independent field", Widgets = [new(0, new(100, 580, 350, 620))] }]), token);
                builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 540, 54, 564)) { Name = "after-widget", Contents = "After the widget" }, token);
                builder.SetPageLinks(0, [new(new(100, 650, 250, 680), new PdfUriTarget("https://example.org/replaced")),
                    new(new(100, 490, 250, 520), new PdfUriTarget("https://example.org/appended"))], token);
            }
            else Populate(builder, recipe, token);
            before = Snapshot(builder, pages, token);
            if (recipe == "replace-remove") {
                builder.ReplaceAnnotation(0, 0, new PdfTextAnnotationDefinition(new(60, 610, 84, 634)) {
                    Name = "replacement", Contents = "Whole replacement comment", Icon = PdfNoteIcon.Comment, Popup = new(new(95, 450, 315, 600))
                }, token);
                builder.AddAnnotation(1, Note("removed-parent", popup: true), token); builder.RemoveAnnotation(1, 0, token);
            }
            if (recipe == "fixed-view-scale") {
                builder.ReorderPages([2, 1, 0], token); builder.SetPageRotation(0, 90, token);
                builder.SetPageCropBox(0, new(10, 20, 590, 760), token);
                builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
                builder.RemovePage(1, token); pages--;
            }
            after = Snapshot(builder, pages, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, original, before, after, reopened, repeatedReopened,
            repeatedSaveBytes = repeated.Length,
            note = "Only Text notes and owned Popup are newly authorable. Comments/RC are inert data; vector APs paint only the selected icon. Popup UI and opening behavior belong to the viewer. Native missing AP and unknown icon names retain explicit viewer fallback, not generated-fidelity claims. Notes intrinsically keep fixed-size upright icons regardless of stored F; scale changes their upper-left anchor and keeps popup UI size. Mixed order includes independently owned links/widgets; URI strings are inert. Sources/builders close before snapshots of the two reopened saves. Indices are snapshot-local; reports are observations without assertions, rendering, output checks or secure-erasure claims." });
    }

    private static async Task<object[]> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        try {
            var result = new object[source.PageCount];
            for (int i = 0; i < result.Length; i++) result[i] = Project(asynchronous ? await source.GetAnnotationsAsync(i, token).ConfigureAwait(false) : source.GetAnnotations(i, token));
            return result;
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    // Original fixed ASCII source, not another library's output. The page has a
    // Text parent, owned Popup, and optionally a same-page reply/state member.
    // No appearance, actions, tags, external resources or invented author exist.
    private static byte[] NativeInput(string recipe)
    {
        bool reply = recipe == "native-reply";
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R 6 0 R" + (reply ? " 7 0 R" : "") + "] >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Text /Rect [30 650 54 674] /P 3 0 R /F 4 /Contents (Native fixed comment\\nunchanged LF) /NM (fixed-native) /Name /" + (recipe == "native-unknown-icon" ? "FutureIcon" : "Note") + " /Open false /Popup 6 0 R /C [1 1 0] >>",
            "<< /Type /Annot /Subtype /Popup /Rect [65 490 285 640] /P 3 0 R /Parent 5 0 R /Open true >>"];
        var rows = objects.ToList();
        if (reply) rows.Add("<< /Type /Annot /Subtype /Text /Rect [90 650 114 674] /P 3 0 R /F 4 /Contents (Fixed native reply) /NM (fixed-reply) /Name /Comment /IRT 5 0 R /RT /R /StateModel (Review) /State (Accepted) >>");
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[rows.Count + 1];
        for (int i = 0; i < rows.Count; i++) { offsets[i + 1] = text.Length; text.Append(i + 1).Append(" 0 obj\n").Append(rows[i]).Append("\nendobj\n"); }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder(control == "point-cap");
        if (control == "reply-member")
        {
            using var input = new MemoryStream(NativeInput("native-reply"), false);
            var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(), token);
            try
            {
                var options = new PdfImportOptions { MaxPagesPerImport = 1, MaxCopiedBytes = 262_144, MaxClosureObjects = 128,
                    MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
                if (asynchronous) await builder.ImportPagesAsync(source, [0], options, token).ConfigureAwait(false);
                else builder.ImportPages(source, [0], options, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        }
        else builder.AddPage(PdfPageSize.Letter);
        if (control is "locked-remove" or "locked-replace") builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) {
            Name = "locked", Contents = "Fixed locked note", Flags = PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked
        }, token);
        else if (control == "popup-direct") builder.AddAnnotation(0, Note("owned-popup", popup: true), token);
        var before = Project(builder.GetAnnotations(0, token)); object? diagnostic = null;
        try {
            if (control is "locked-remove" or "reply-member") builder.RemoveAnnotation(0, 0, token);
            else if (control == "locked-replace") builder.ReplaceAnnotation(0, 0, Note("replacement"), token);
            else if (control == "popup-direct") builder.RemoveAnnotation(0, 1, token);
            else builder.AddAnnotation(0, control switch {
                "contents-lf" => new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) { Contents = "First\nSecond" },
                "invalid-rectangle" => new PdfTextAnnotationDefinition(new(30, 650, 30, 674)),
                "invalid-icon" => new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) { Icon = (PdfNoteIcon)999 },
                "unknown-flags" => new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) { Flags = (PdfAnnotationFlags)0x80000000u },
                _ => Note("point-budget")
            }, token);
        }
        catch (ArgumentException error) when (control is "contents-lf" or "invalid-rectangle" && error.GetType() == typeof(ArgumentException) && error.ParamName == "annotation")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (ArgumentOutOfRangeException error) when (control is "invalid-icon" or "unknown-flags" && error.ParamName == "annotation")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (InvalidOperationException error) when (control is "locked-remove" or "locked-replace" or "reply-member" && error.GetType() == typeof(InvalidOperationException))
        { diagnostic = new { exception = error.GetType().Name }; }
        catch (PdfException error) when (control == "popup-direct" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-043" && error.Operation == "RemoveAnnotation" && error.LimitName is null
            || control == "point-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.Operation == "AddAnnotation" && error.LimitName == "MaxAnnotationPoints")
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (diagnostic is null) throw new InvalidOperationException("The annotation refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused = true, diagnostic, before, after = Project(builder.GetAnnotations(0, token)),
            note = "Fixed valid setup precedes the narrow mutation catch. These synchronous in-memory mutations do not claim asynchronous CPU work. Snapshots are observations, not rollback assertions. Unrelated failures and cancellation propagate; diagnostics do not echo comments." };
    }
}
