using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class AnnotationLinksSample
{
    internal static readonly string[] Recipes = ["solid", "dashed", "beveled", "inset", "underline", "zero-width", "transparent", "gray", "cmyk", "highlight-none", "highlight-invert", "highlight-outline", "highlight-push", "quads", "named", "uri", "metadata-override", "replace-remove", "bulk-replace", "mixed-basic", "basic-wide", "source-close", "page-edits", "native-style", "native-style-scale"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 6, MaxIndirectObjects = 8192, MaxLinksPerPage = 64,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 131072,
        MaxAnnotationPoints = 65536, MaxAnnotationTextBytes = 262144,
        MaxAnnotationAppearanceBytes = 4194304, MaxAnnotationDepth = 48,
        MaxContentBytesPerStream = 2097152, MaxContentCommandsPerPage = 65536,
        MaxAccountedStorageBytes = 268435456, MaxWorkPerOperation = 300000000,
        MaxLifetimeWork = 2000000000, Deadline = TimeSpan.FromSeconds(60)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit,
        MaxPages = 6, MaxIndirectObjects = 8192, MaxLinksPerPage = 64,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 131072,
        MaxAnnotationPoints = 65536, MaxAnnotationTextBytes = 262144,
        MaxAnnotationAppearanceBytes = 4194304, MaxAnnotationDepth = 48,
        MaxContentBytesPerStream = 2097152, MaxContentOperatorsPerPage = 65536,
        MaxAccountedStorageBytes = 268435456, MaxWorkPerOperation = 300000000,
        MaxLifetimeWork = 2000000000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static PdfLinkAnnotationDefinition Definition(string recipe)
    {
        PdfNavigationTarget target = recipe switch
        {
            "uri" => new PdfUriTarget("https://example.invalid/pdf"),
            "named" => new PdfNamedDestinationTarget("fixed-local-destination"),
            _ => new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))
        };
        var link = new PdfLinkAnnotation(new(60, 540, 520, 700), target,
            "Independent inert comment", Print: recipe != "metadata-override");
        var style = recipe switch
        {
            "dashed" => PdfAnnotationBorderStyle.Dashed,
            "beveled" => PdfAnnotationBorderStyle.Beveled,
            "inset" => PdfAnnotationBorderStyle.Inset,
            "underline" => PdfAnnotationBorderStyle.Underline,
            _ => PdfAnnotationBorderStyle.Solid
        };
        PdfAnnotationColor color = recipe switch
        {
            "transparent" => new([]), "gray" => new([.4]),
            "cmyk" => new([.7, .2, .1, .05]), _ => new([.1, .4, .7])
        };
        return new(link)
        {
            Name = "fixed-styled-link", Contents = recipe == "metadata-override" ? "Explicit definition metadata" : link.Contents,
            Flags = PdfAnnotationFlags.Print,
            Border = new(recipe == "zero-width" ? 0 : 4, style,
                style == PdfAnnotationBorderStyle.Dashed ? [6, 3] : null),
            Color = color,
            HighlightMode = recipe switch
            {
                "highlight-invert" => PdfLinkHighlightMode.Invert,
                "highlight-outline" => PdfLinkHighlightMode.Outline,
                "highlight-push" => PdfLinkHighlightMode.Push,
                _ => PdfLinkHighlightMode.None
            },
            Quads = recipe == "quads"
                ? [new(new(80, 570), new(280, 570), new(280, 610), new(80, 610)),
                   new(new(300, 630), new(490, 630), new(490, 670), new(300, 670))]
                : []
        };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = ContentInventorySample.Slab();
        using var output = ContentInventorySample.Slab();
        using var second = ContentInventorySample.Slab();
        object? original = null; object before, after; int pages = 2;
        using (var builder = Builder())
        {
            if (recipe is "source-close" or "native-style" or "native-style-scale")
            {
                bool native = recipe != "source-close";
                if (native) input.Write(Native());
                else
                {
                    using var sourceBuilder = Builder();
                    sourceBuilder.AddPage(PdfPageSize.Letter); sourceBuilder.AddPage(PdfPageSize.Letter);
                    sourceBuilder.AddAnnotation(0, Definition("dashed"), token);
                    await ContentInventorySample.Save(sourceBuilder, input, asynchronous, token).ConfigureAwait(false);
                }
                input.Position = 0;
                var source = asynchronous
                    ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(), token);
                try
                {
                    original = Project(asynchronous
                        ? await source.GetAnnotationsAsync(0, token).ConfigureAwait(false)
                        : source.GetAnnotations(0, token));
                    int[] selection = native ? [0, 0] : [0, 1, 0]; pages = selection.Length;
                    var options = new PdfImportOptions
                    {
                        MaxPagesPerImport = 3, MaxCopiedBytes = 8388608,
                        MaxClosureObjects = 4096, MaxReferenceDepth = 64,
                        Deadline = TimeSpan.FromSeconds(60)
                    };
                    if (asynchronous) await builder.ImportPagesAsync(source, selection, options, token).ConfigureAwait(false);
                    else builder.ImportPages(source, selection, options, token);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            }
            else
            {
                builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
                if (recipe == "named") builder.SetNamedDestinations([new("fixed-local-destination", new(0, PdfDestinationKind.Fit))], token);
                if (recipe == "mixed-basic")
                {
                    builder.SetPageLinks(0, [new(new(60, 300, 520, 380), new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)))], token);
                    builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(40, 400, 80, 440)) { Contents = "Independent note" }, token);
                }
                if (recipe == "basic-wide")
                    builder.SetPageLinks(0, [new(new(1_000_060, 1_000_540, 1_000_520, 1_000_700),
                        new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)))], token);
                else builder.AddAnnotation(0, Definition(recipe), token);
            }
            before = Snapshot(builder, pages, token);
            if (recipe == "bulk-replace")
                builder.SetPageLinks(0, [new(new(60, 300, 520, 380),
                    new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "Independent replacement comment")], token);
            if (recipe == "replace-remove")
            {
                builder.ReplaceAnnotation(0, 0, Definition("dashed"), token);
                int added = builder.AddAnnotation(1, Definition("solid"), token);
                builder.RemoveAnnotation(1, added, token);
            }
            if (recipe == "page-edits")
            {
                builder.ReorderPages([1, 0], token); builder.SetPageRotation(1, 90, token);
                builder.SetPageCropBox(1, new(10, 20, 590, 760), token);
                builder.ResizePage(1, new(306, 396), PdfPageResizeMode.ScaleContent, token);
                builder.RemovePage(0, token); pages--;
            }
            if (recipe == "native-style-scale") builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            after = Snapshot(builder, pages, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, second, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var secondReopened = await Reopen(second, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, asynchronous,
            original, before, after, reopened, secondReopened, secondSaveBytes = second.Length,
            note = "Targets are inert data; this sample never follows URI values. Border artwork and viewer interaction metadata are distinct. Comments are not painted captions. Source and builder lifetimes end before reopen. Reports contain observations, not assertions or fidelity claims."
        });
    }

    private static object Project(PdfPageAnnotations page) => new
    {
        page.PageIndex,
        items = page.Items.Select(item => new
        {
            kind = item.GetType().Name, item.Index, item.Rectangle, item.Flags,
            item.Name, item.Contents, item.Appearance, item.BorderStyle, item.LegacyBorder,
            link = item is PdfLinkAnnotationInfo l
                ? new { Link = new { l.Link.Rectangle, target = (object?)l.Link.Target, l.Link.Contents,
                    l.Link.Print, l.Link.OptionalContentMembershipId }, l.Color, l.Border, l.HighlightMode, l.Quads } : null
        }).ToArray()
    };

    private static object[] Snapshot(PdfDocumentBuilder builder, int pages, CancellationToken token)
    {
        var result = new object[pages];
        for (int i = 0; i < pages; i++) result[i] = Project(builder.GetAnnotations(i, token));
        return result;
    }

    private static async Task<object[]> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        var document = asynchronous
            ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        try
        {
            var pages = new object[document.PageCount];
            for (int i = 0; i < pages.Length; i++) pages[i] = Project(asynchronous
                ? await document.GetAnnotationsAsync(i, token).ConfigureAwait(false)
                : document.GetAnnotations(i, token));
            return pages;
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
    }

    // Original tiny native fixture; no file/host access or external resource acquisition.
    private static byte[] Native()
    {
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [5 0 R] /Contents 4 0 R >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Link /Rect [60 540 520 700] /P 3 0 R /F 4 /Contents (Independent native comment) /Dest [3 0 R /Fit] /C [0.1 0.4 0.7] /BS << /W 4 /S /D /D [6 3] >> /Border [2 3 5 [5 2]] /H /O >>"];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++)
        {
            offsets[i + 1] = text.Length;
            text.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n").Append(start).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
