using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationSquigglySample
{
    internal static readonly string[] Recipes = ["baseline", "oriented", "multi-quad", "partial-wave", "opacity", "transparent", "popup", "replace-remove", "native-order", "source-close", "page-lifecycle"];
    internal static readonly string[] Controls = ["clockwise", "empty-quads", "outside-quad", "stroke-outside", "zero-width", "opacity-range", "locked-remove", "point-cap", "native-invalid-quads", "zero-amplitude", "zero-wavelength", "wave-outside", "expansion-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(bool cap = false, bool expansion = false) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 4, MaxFonts = 2, MaxIndirectObjects = 2048,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 32_768, MaxAnnotationPoints = cap ? 1 : expansion ? 32 : 16_384,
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

    private static PdfAnnotationQuad Quad(double y = 650) => new(new(40, y), new(210, y), new(210, y + 20), new(40, y + 20));
    private static PdfSquigglyAnnotationDefinition Definition(string recipe) => new(new(30, 630, 230, 730),
        recipe == "oriented" ? [new(new(60, 650), new(180, 680), new(175, 700), new(55, 670))]
            : recipe == "multi-quad" ? [Quad(), Quad(690)] : [Quad()]) {
        Name = "fixed-squiggly", Contents = "Independent squiggly comment\rSecond paragraph", Author = "Sample author",
        Subject = "Original bounded oriented zigzags", CreationDate = "D:20261019120000Z", StrokeWidth = 1,
        SquiggleAmplitude = 1, SquiggleWavelength = recipe == "partial-wave" ? 7 : 4,
        Color = recipe == "transparent" ? new([]) : recipe == "opacity" ? new([.1, .35, .8]) : null,
        Opacity = recipe == "opacity" ? .4m : 1,
        Popup = recipe is "popup" or "source-close" or "page-lifecycle" or "replace-remove" ? new(new(250, 500, 450, 650)) : null
    };

    private static void Author(PdfDocumentBuilder builder, string recipe, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, Definition(recipe), token);
    }

    private static object Project(PdfPageAnnotations page) => new { page.PageIndex, items = page.Items.Select(item => new {
        item.Index, kind = item.GetType().Name, item.Rectangle, item.Flags, item.Name, item.Contents,
        item.ModifiedDate, item.OptionalContentId, item.Appearance, item.BorderStyle, item.LegacyBorder,
        squiggly = item is PdfSquigglyAnnotationInfo line ? new { line.Author, line.Subject, line.CreationDate,
            line.RichTextXml, line.DefaultStyle, line.Opacity, line.Color, line.Quads, line.PopupIndex, line.ReplyToIndex, line.ReplyType, line.Intent } : null,
        popup = item is PdfPopupAnnotationInfo popup ? new { popup.ParentIndex, popup.Open } : null
    }).ToArray() };

    private static object[] Snapshot(PdfDocumentBuilder builder, int count, CancellationToken token)
    { var result = new object[count]; for (int i = 0; i < count; i++) { token.ThrowIfCancellationRequested(); result[i] = Project(builder.GetAnnotations(i, token)); } return result; }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = ContentInventorySample.Slab(); using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        object? original = null, before, after; int pages = 2;
        using (var builder = Builder()) {
            if (recipe is "native-order" or "source-close" or "page-lifecycle") {
                if (recipe == "native-order") {
                    byte[] bytes = NativeInput(); if (asynchronous) await input.WriteAsync(bytes.AsMemory(), token).ConfigureAwait(false); else input.Write(bytes);
                }
                else using (var author = Builder()) { Author(author, recipe, token); await ContentInventorySample.Save(author, input, asynchronous, token).ConfigureAwait(false); }
                input.Position = 0;
                var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(), token);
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
                builder.ReplaceAnnotation(0, 0, new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad(680)]) {
                    Name = "replacement", Contents = "Whole replacement comment", StrokeWidth = 3, Color = new([.6, .15, .2])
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
            qualification = "Original fixed annotation data. Actual authored paths are triangular zigzags under P1-to-P2, with butt caps and bevel joins. The final partial segment retains its waveform phase; no text recognition. Native producer-order QuadPoints and N/R/D states stay raw; no baseline or visual fidelity is inferred. Comments are independent from painted lines. Sources/builders close before reopened reports; snapshots are observations without output checks or assertions. No annotation flattening, UI popup rendering, accessibility or secure-erasure claim." });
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

    private static byte[] NativeInput(bool malformed = false)
    {
        string normal = "q 0 G 1 w 0 J 2 j 10 12 m 14 10 l 18 12 l 22 10 l 26 12 l S Q\n", alternate = "q .3 G 1 w 0 J 2 j 10 17 m 14 15 l 18 17 l 22 15 l 26 17 l S Q\n";
        string Stream(string data) => "<< /Type /XObject /Subtype /Form /BBox [0 0 160 40] /Resources << >> /Length "
            + Encoding.ASCII.GetByteCount(data).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + data + "endstream";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>",
            "<< /Type /Annot /Subtype /Squiggly /Rect [30 640 210 690] /P 3 0 R /F 4 /NM (native-squiggly) /Contents (Independent native comment) /T (Sample author) /Subj (Stored producer order) /C [.1 .2 .8] /CA .5 /QuadPoints [40 650 180 650 40 670 180 670] /Popup 6 0 R /AP << /N << /Keep 7 0 R /Other 8 0 R >> /R 8 0 R /D 7 0 R >> /AS /Keep >>",
            "<< /Type /Annot /Subtype /Popup /Rect [240 500 440 650] /Parent 5 0 R /P 3 0 R /Open false >>", Stream(normal), Stream(alternate)
        ];
        if (malformed) objects[4] = objects[4].Replace("40 650 180 650 40 670 180 670", "40 650 180 650 40 670 180", StringComparison.Ordinal);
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
        if (control == "native-invalid-quads") return await NativeControl(asynchronous, token).ConfigureAwait(false);
        using var builder = Builder(control == "point-cap", control == "expansion-cap"); builder.AddPage(PdfPageSize.Letter);
        if (control == "locked-remove") builder.AddAnnotation(0, new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) {
            Flags = PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked
        }, token);
        var before = Project(builder.GetAnnotations(0, token)); object? diagnostic = null;
        try {
            if (control == "locked-remove") builder.RemoveAnnotation(0, 0, token);
            else builder.AddAnnotation(0, control switch {
                "clockwise" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [new(new(40, 650), new(40, 670), new(210, 670), new(210, 650))]),
                "empty-quads" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), []),
                "outside-quad" => new PdfSquigglyAnnotationDefinition(new(30, 630, 100, 730), [Quad()]),
                "stroke-outside" => new PdfSquigglyAnnotationDefinition(new(30, 650, 230, 730), [Quad()]) { StrokeWidth = 2 },
                "zero-amplitude" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) { SquiggleAmplitude = 0 },
                "zero-wavelength" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) { SquiggleWavelength = 0 },
                "wave-outside" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) { SquiggleAmplitude = 50 },
                "expansion-cap" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) { SquiggleWavelength = .01m },
                "zero-width" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) { StrokeWidth = 0 },
                "opacity-range" => new PdfSquigglyAnnotationDefinition(new(30, 630, 230, 730), [Quad()]) { Opacity = 2 },
                _ => Definition("baseline")
            }, token);
        }
        catch (ArgumentOutOfRangeException error) when (control is "zero-width" or "zero-amplitude" or "zero-wavelength" && error.ParamName == "annotation")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (ArgumentException error) when (control is "clockwise" or "empty-quads" or "outside-quad" or "stroke-outside" or "wave-outside" or "opacity-range" && error.GetType() == typeof(ArgumentException) && error.ParamName == "annotation")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (InvalidOperationException error) when (control == "locked-remove" && error.GetType() == typeof(InvalidOperationException))
        { diagnostic = new { exception = error.GetType().Name }; }
        catch (PdfException error) when (control is "point-cap" or "expansion-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxAnnotationPoints" && error.Operation == "AddAnnotation")
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (diagnostic is null) throw new InvalidOperationException("The squiggly refusal unexpectedly succeeded.");
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic, before,
            after = Project(builder.GetAnnotations(0, token)), qualification = "Valid setup is outside the narrow mutation catch. Authoring is synchronous in-memory work for either I/O selection. Observations are not rollback assertions; unrelated errors/cancellation propagate." };
    }

    private static async Task<object> NativeControl(bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(NativeInput(true), false);
        var options = OpenOptions(); string operation = asynchronous ? "OpenAsync" : "Open";
        PdfDocument? source = null; object? diagnostic = null;
        try {
            source = asynchronous ? await PdfDocument.OpenAsync(input, options, token).ConfigureAwait(false) : PdfDocument.Open(input, options, token);
        }
        catch (PdfException error) when (error.Code == "MalformedInput" && error.FeatureId == "PDF-043" && error.Operation == operation && error.LimitName is null)
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The malformed native squiggly unexpectedly opened.");
        return new { status = "Implemented — verification deferred", control = "native-invalid-quads", asynchronous, diagnostic,
            qualification = "Original seven-coordinate native QuadPoints fails all-page Open admission. Only the exact owning-operation diagnostic is caught; no generic open failure is treated as success." };
    }
}
