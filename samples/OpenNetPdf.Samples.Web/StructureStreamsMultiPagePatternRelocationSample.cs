using System.Text;
using System.Text.RegularExpressions;
using OpenNetPdf;

namespace OpenNetPdf.Samples.Web;

internal static class StructureStreamsMultiPagePatternRelocationSample
{
    private const string Status = "Implemented — verification deferred";

    internal sealed record Result(byte[] Pdf, object Description);

    internal static async Task<Result> Run(bool asynchronous, CancellationToken token)
    {
        using var output = ContentInventorySample.Slab();
        using var repeated = ContentInventorySample.Slab();
        object? before;
        object? after;
        object? reopened;
        object? repeatedReopened;
        int[] formParentTreeKeys;
        using (var builder = ContentInventorySample.Builder())
        {
            var pages = new[] { builder.AddPage(PdfPageSize.Letter), builder.AddPage(PdfPageSize.Letter) };
            var patternBuilder = builder.BeginTilingPattern(new() { Bounds = new(0, 0, 12, 12), XStep = 12, YStep = 12 }, token);
            patternBuilder.SetFillRgb(.1m, .35m, .8m, token);
            patternBuilder.MoveTo(0, 0, token); patternBuilder.LineTo(12, 12, token); patternBuilder.Stroke(token);
            var pattern = patternBuilder.Complete(token);
            foreach (var page in pages)
            {
                page.SetFillPattern(pattern, cancellationToken: token);
                page.MoveTo(20, 20, token); page.LineTo(90, 90, token); page.Stroke(token);
            }
            builder.ResizePage(0, new(620, 800), PdfPageResizeMode.ScaleContent, token);
            builder.ResizePage(1, new(620, 800), PdfPageResizeMode.ScaleContent, token);

            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            foreach (var page in pages)
            {
                var paragraph = builder.AddStructureElement(new("P"), root, token);
                page.BeginStructure(paragraph, token);
                page.MoveTo(30, 30, token); page.LineTo(110, 30, token); page.Stroke(token);
                page.EndStructure(token);
            }

            before = StructureFoundationSample.Project(builder.GetStructure(token));
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
            after = StructureFoundationSample.Project(builder.GetStructure(token));
            formParentTreeKeys = Regex.Matches(Encoding.ASCII.GetString(output.ToArray()), @"/StructParents\s+(\d+)")
                .Cast<Match>().Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }

        reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        var refusal = LateFrameRefusal(token);
        var reopenedDomains = await ReadDomainSummary(output, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new
        {
            status = Status,
            recipe = "multi-page-generated-pattern-page-mcid-relocation",
            asynchronous,
            before,
            after,
            reopened,
            repeatedReopened,
            generatedFormDomains = reopenedDomains.FormDomains,
            pageDomains = reopenedDomains.PageDomains,
            formParentTreeKeys,
            refusal,
            qualification = "Two builder-owned framed pages use the same numeric MCID in independent generated Form domains. Reports reopen both saves; this is an observation, not independent-reader or visual verification. Late framing after page structure authoring remains refused."
        });
    }

    private static async Task<object?> Reopen(Stream output, bool asynchronous, CancellationToken token)
    {
        output.Position = 0;
        using var document = asynchronous
            ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        var structure = asynchronous
            ? await document.GetStructureAsync(token).ConfigureAwait(false)
            : document.GetStructure(token);
        var validation = asynchronous
            ? await document.ValidateStructureAsync(token).ConfigureAwait(false)
            : document.ValidateStructure(token);
        return new { structure = StructureFoundationSample.Project(structure), validation = validation.Issue?.Code };
    }

    private static async Task<(int FormDomains, int PageDomains)> ReadDomainSummary(Stream output, bool asynchronous, CancellationToken token)
    {
        output.Position = 0;
        using var document = asynchronous
            ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        var structure = asynchronous
            ? await document.GetStructureAsync(token).ConfigureAwait(false)
            : document.GetStructure(token);
        var marked = structure!.RootElements.SelectMany(Flatten).OfType<PdfStructureMarkedContentInfo>().ToArray();
        return (marked.Where(item => item.Scope == PdfStructureStreamScope.FormXObject).Select(item => item.StreamIndex).Distinct().Count(),
            marked.Count(item => item.Scope == PdfStructureStreamScope.Page));
    }

    private static IEnumerable<PdfStructureItem> Flatten(PdfStructureElementInfo element)
    {
        foreach (var item in element.Children)
        {
            yield return item;
            if (item is PdfStructureElementInfo child)
                foreach (var nested in Flatten(child)) yield return nested;
        }
    }

    private static object LateFrameRefusal(CancellationToken token)
    {
        using var builder = ContentInventorySample.Builder();
        var page = builder.AddPage(PdfPageSize.Letter);
        var pattern = builder.BeginTilingPattern(new(), token).Complete(token);
        page.SetFillPattern(pattern, cancellationToken: token);
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var paragraph = builder.AddStructureElement(new("P"), root, token);
        page.BeginStructure(paragraph, token);
        page.MoveTo(10, 10, token); page.LineTo(20, 20, token); page.Stroke(token); page.EndStructure(token);
        try
        {
            builder.ResizePage(0, new(620, 800), PdfPageResizeMode.ScaleContent, token);
            throw new InvalidOperationException("Late frame after page structure authoring unexpectedly succeeded.");
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-055")
        {
            return new { error.Code, error.FeatureId, reason = "Frame changes after page structure authoring remain refused." };
        }
    }
}
