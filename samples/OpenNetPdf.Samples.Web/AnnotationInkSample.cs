using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationInkSample
{
    internal static readonly string[] Recipes = ["strokes", "dashed", "opacity", "transparent", "popup", "replace-remove", "native-paths", "source-close", "page-lifecycle"];
    internal static readonly string[] Controls = ["no-strokes", "one-point", "outside-stroke", "stroke-overflow", "unsupported-border", "opacity-range", "locked-remove", "point-cap", "native-odd-coordinates"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(bool cap = false) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 4, MaxIndirectObjects = 2048, MaxAnnotationsPerPage = 64,
        MaxAnnotationNodes = 32_768, MaxAnnotationPoints = cap ? 1 : 16_384,
        MaxAnnotationTextBytes = 262_144, MaxAnnotationAppearanceBytes = 1_048_576, MaxAnnotationDepth = 32,
        MaxContentCommandsPerPage = 16_384, MaxContentBytesPerStream = 1_048_576,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    });

    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 4, MaxIndirectObjects = 2048,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 32_768, MaxAnnotationPoints = 16_384,
        MaxAnnotationTextBytes = 262_144, MaxAnnotationAppearanceBytes = 1_048_576, MaxAnnotationDepth = 32,
        MaxCollectionEntries = 4096, MaxTokenBytes = 16_384, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 48,
        MaxContentOperatorsPerPage = 16_384, MaxContentBytesPerStream = 1_048_576, MaxLifetimeContentBytes = 16_777_216,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static IReadOnlyList<IReadOnlyList<PdfAnnotationPoint>> Strokes() => new PdfAnnotationPoint[][] {
        [new(45, 655), new(80, 685), new(110, 650), new(155, 700), new(205, 665)],
        [new(55, 720), new(120, 715), new(200, 725)]
    };

    private static PdfInkAnnotationDefinition Definition(string recipe) => new(new(30, 635, 225, 740), Strokes()) {
        Name = "fixed-ink", Contents = "Independent ink comment\rSecond paragraph", Author = "Sample author",
        Subject = "Original independent paths", CreationDate = "D:20261019120000Z",
        Border = recipe == "dashed" ? new(3, PdfAnnotationBorderStyle.Dashed, [6, 3]) : new(3),
        Color = recipe == "transparent" ? new([]) : recipe == "opacity" ? new([.15, .35, .75]) : null,
        Opacity = recipe == "opacity" ? .4m : 1,
        Popup = recipe is "popup" or "source-close" or "page-lifecycle" or "replace-remove" ? new(new(250, 500, 450, 650)) : null
    };

    private static void Author(PdfDocumentBuilder builder, string recipe, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, Definition(recipe), token);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(250, 700, 274, 724)) { Contents = "Separate note owner" }, token);
    }

    private static object Project(PdfPageAnnotations page) => new { page.PageIndex, items = page.Items.Select(item => new {
        item.Index, kind = item.GetType().Name, item.Rectangle, item.Flags, item.Name, item.Contents,
        item.ModifiedDate, item.OptionalContentId, item.Appearance, item.BorderStyle, item.LegacyBorder,
        ink = item is PdfInkAnnotationInfo ink ? new { ink.Author, ink.Subject, ink.CreationDate,
            ink.RichTextXml, ink.DefaultStyle, ink.Opacity, ink.Color, ink.Strokes, ink.PopupIndex, ink.ReplyToIndex, ink.ReplyType, ink.Intent } : null,
        popup = item is PdfPopupAnnotationInfo popup ? new { popup.ParentIndex, popup.Open } : null
    }).ToArray() };

    private static object[] Snapshot(PdfDocumentBuilder builder, int count, CancellationToken token)
    {
        var result = new object[count];
        for (int i = 0; i < count; i++) { token.ThrowIfCancellationRequested(); result[i] = Project(builder.GetAnnotations(i, token)); }
        return result;
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = ContentInventorySample.Slab(); using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        object? original = null, before, after; int pages = 2;
        using (var builder = Builder()) {
            if (recipe is "native-paths" or "source-close" or "page-lifecycle") {
                if (recipe == "native-paths") {
                    byte[] bytes = NativeInput();
                    if (asynchronous) await input.WriteAsync(bytes.AsMemory(), token).ConfigureAwait(false); else input.Write(bytes);
                }
                else using (var author = Builder()) { Author(author, recipe, token); await ContentInventorySample.Save(author, input, asynchronous, token).ConfigureAwait(false); }
                input.Position = 0;
                var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token);
                try {
                    original = Project(asynchronous ? await source.GetAnnotationsAsync(0, token).ConfigureAwait(false) : source.GetAnnotations(0, token));
                    var options = new PdfImportOptions { MaxPagesPerImport = 3, MaxCopiedBytes = 4_194_304,
                        MaxClosureObjects = 1024, MaxReferenceDepth = 48, Deadline = TimeSpan.FromSeconds(60) };
                    if (asynchronous) await builder.ImportPagesAsync(source, [0, 1, 0], options, token).ConfigureAwait(false);
                    else builder.ImportPages(source, [0, 1, 0], options, token);
                    pages = 3;
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
                input.Dispose();
            }
            else Author(builder, recipe, token);
            before = Snapshot(builder, pages, token);
            if (recipe == "replace-remove") {
                builder.ReplaceAnnotation(0, 0, new PdfInkAnnotationDefinition(new(30, 635, 225, 740), Strokes()) {
                    Name = "replacement-ink", Contents = "Whole replacement comment", Border = new(5), Color = new([.6, .15, .2])
                }, token);
                builder.AddAnnotation(1, Definition("popup"), token); builder.RemoveAnnotation(1, 0, token);
            }
            if (recipe == "page-lifecycle") {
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
            qualification = "Original fixed independent paths with real round-cap/join painting, without handwriting recognition, smoothing or pressure inference. Native paths and appearances remain distinct. Comments are not painted text. Sources/builders close before reopened observations; no rendering, output assertions, accessibility, flattening or secure-erasure claim." });
    }

    private static async Task<object[]> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token);
        try {
            var result = new object[source.PageCount];
            for (int i = 0; i < result.Length; i++) result[i] = Project(asynchronous ? await source.GetAnnotationsAsync(i, token).ConfigureAwait(false) : source.GetAnnotations(i, token));
            return result;
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static byte[] NativeInput(bool malformed = false)
    {
        const string normal = "q 0 G 3 w 1 J 1 j 10 10 m 60 35 l 120 10 l S 20 50 m 130 50 l S Q\n";
        const string alternate = "q .3 G 1 w 1 J 1 j 10 15 m 120 15 l S Q\n";
        string Stream(string data) => "<< /Type /XObject /Subtype /Form /BBox [0 0 160 70] /Resources << >> /Length "
            + Encoding.ASCII.GetByteCount(data).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + data + "endstream";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>",
            "<< /Type /Annot /Subtype /Ink /Rect [30 635 225 740] /P 3 0 R /F 4 /NM (native-ink) /Contents (Independent native ink comment) /T (Sample author) /C [.1 .2 .8] /CA .5 /BS << /W 3 /S /D /D [6 3] >> /InkList [[45 655 80 685 110 650 155 700 205 665] [55 720 120 715 200 725]] /Popup 6 0 R /AP << /N << /Keep 7 0 R /Other 8 0 R >> /R 8 0 R /D 7 0 R >> /AS /Keep >>",
            "<< /Type /Annot /Subtype /Popup /Rect [250 500 450 650] /Parent 5 0 R /P 3 0 R /Open false >>", Stream(normal), Stream(alternate)
        ];
        if (malformed) objects[4] = objects[4].Replace("55 720 120 715 200 725", "55 720 120 715 200", StringComparison.Ordinal);
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++) { offsets[i + 1] = text.Length; text.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        if (control == "native-odd-coordinates") return await NativeControl(asynchronous, token).ConfigureAwait(false);
        using var builder = Builder(control == "point-cap"); builder.AddPage(PdfPageSize.Letter);
        if (control == "locked-remove") builder.AddAnnotation(0, new PdfInkAnnotationDefinition(new(30, 635, 225, 740), Strokes()) {
            Flags = PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked
        }, token);
        var before = Project(builder.GetAnnotations(0, token)); object? diagnostic = null;
        try {
            if (control == "locked-remove") builder.RemoveAnnotation(0, 0, token);
            else builder.AddAnnotation(0, control switch {
                "no-strokes" => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), []),
                "one-point" => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), new PdfAnnotationPoint[][] { [new(45, 655)] }),
                "outside-stroke" => new PdfInkAnnotationDefinition(new(30, 635, 100, 740), Strokes()),
                "stroke-overflow" => new PdfInkAnnotationDefinition(new(45, 635, 225, 740), Strokes()) { Border = new(3) },
                "unsupported-border" => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), Strokes()) { Border = new(1, PdfAnnotationBorderStyle.Beveled) },
                "opacity-range" => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), Strokes()) { Opacity = 2 },
                _ => Definition("strokes")
            }, token);
        }
        catch (ArgumentException error) when (control is "no-strokes" or "one-point" or "outside-stroke" or "stroke-overflow" or "unsupported-border" or "opacity-range" && error.GetType() == typeof(ArgumentException) && error.ParamName == "annotation")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (InvalidOperationException error) when (control == "locked-remove" && error.GetType() == typeof(InvalidOperationException))
        { diagnostic = new { exception = error.GetType().Name }; }
        catch (PdfException error) when (control == "point-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxAnnotationPoints" && error.Operation == "AddAnnotation")
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (diagnostic is null) throw new InvalidOperationException("The ink refusal unexpectedly succeeded.");
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic, before,
            after = Project(builder.GetAnnotations(0, token)), qualification = "Valid setup precedes the narrow mutation catch. In-memory authoring is synchronous for either I/O selection. Snapshots are observations, not rollback assertions; unexpected failures and cancellation propagate." };
    }

    private static async Task<object> NativeControl(bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(NativeInput(true), false); string operation = asynchronous ? "OpenAsync" : "Open";
        PdfDocument? source = null; object? diagnostic = null;
        try { source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token); }
        catch (PdfException error) when (error.Code == "MalformedInput" && error.FeatureId == "PDF-043" && error.Operation == operation && error.LimitName is null)
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The malformed native ink unexpectedly opened.");
        return new { status = "Implemented — verification deferred", control = "native-odd-coordinates", asynchronous, diagnostic,
            qualification = "Original odd-length InkList path fails all-page Open admission. Only the exact expected owning diagnostic is caught." };
    }
}
