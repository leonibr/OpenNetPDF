using OpenNetPdf;

namespace OpenNetPdf.Samples.Web;

internal static class TaggedStructureTextEditSample
{
    internal static object Run(CancellationToken token)
    {
        using var sourceBuilder = PdfDocumentBuilder.Create();
        using (var fontBytes = typeof(TaggedStructureTextEditSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed font is missing."))
        {
            var font = sourceBuilder.EmbedTrueTypeFont(fontBytes, new PdfFontOptions { LeaveOpen = true }, token);
            var page = sourceBuilder.AddPage(new(300, 200));
            var root = sourceBuilder.AddStructureElement(new("Document") { Language = "en-GB" }, cancellationToken: token);
            var paragraph = sourceBuilder.AddStructureElement(new("P"), root, token);
            page.BeginStructure(paragraph, token);
            page.DrawText(font, "Tagged", 10, 160, 12, token);
            using (var shaped = sourceBuilder.ShapeParagraph("Actual", [new PdfParagraphFontSpan
                { Utf16Start = 0, Utf16Length = 6, Font = font, Profile = PdfParagraphTextProfile.Latin }],
                new PdfParagraphShapingOptions { MaxFontSpans = 2, MaxLines = 2, MaxRuns = 4,
                    MaxFontTrials = 8, MaxOutputGlyphs = 32, MaxWork = 10000000,
                    MaxAccountedStorageBytes = 16777216, Deadline = TimeSpan.FromSeconds(30) }, token))
                page.DrawShapedParagraph(shaped, 10, 130, 12, 24, token);
            page.EndStructure(token);
            page.DrawText(font, "Loose", 10, 100, 12, token);
            var group = sourceBuilder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 100, 40) }, token);
            group.DrawText(font, "Nested", 5, 20, 12, token);
            var nested = group.Complete(token);
            page.DrawTransparencyGroup(nested, 1, 0, 0, 1, 10, 60, token);
        }

        using var sourceBytes = new MemoryStream();
        sourceBuilder.Save(sourceBytes, cancellationToken: token);
        sourceBytes.Position = 0;
        using var source = PdfDocument.Open(sourceBytes, new PdfOpenOptions { LeaveOpen = true });
        string[] expectedRelationships = Relationships(source.GetStructure(token)
            ?? throw new InvalidOperationException("The fixed tagged source is missing structure."));

        var looseReplaced = Edit(source, "Loose", "Free", replace: true, token);
        var looseRemoved = Edit(source, "Loose", "", replace: false, token);
        var taggedReplaced = Edit(source, "Tagged", "Changed", replace: true, token);
        var taggedRemoved = Edit(source, "Tagged", "", replace: false, token);
        var actualTextRefusal = RefuseSelection(source, "A", token);
        var nestedRefusal = RefuseSelection(source, "Nested", token);
        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = expectedRelationships.Length != 0, structureRelationships = expectedRelationships },
            unassociatedRootText = new { replaced = looseReplaced, removed = looseRemoved },
            singleMcidRootText = new { replaced = taggedReplaced, removed = taggedRemoved },
            actualTextSelectionRefusal = actualTextRefusal,
            nestedSelectionRefusal = nestedRefusal,
            limitations = "Only root text selections in exactly one page MCID with one matching MCR owner and no ActualText scope, or root text proven outside every MCID/ActualText scope, are editable. Nested or ambiguous content, stamps and non-text edits remain refused. Replaced wording remains associated with its caller-authored structure element; the library does not judge its semantic suitability or claim accessibility conformance."
        };
    }

    private static object Edit(PdfDocument source, string selectedText, string replacement, bool replace, CancellationToken token)
    {
        using var builder = Import(source, token);
        var before = Relationships(builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing."));
        var selection = Select(builder, selectedText, token);
        if (replace) builder.ReplaceText(selection, replacement, token);
        else builder.RemoveText(selection, token);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: token);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true });
        var structure = reopened.GetStructure(token)
            ?? throw new InvalidOperationException("The saved structure is missing.");
        var extraction = reopened.GetPageText(0, cancellationToken: token);
        var validation = reopened.ValidateStructure(token);
        string[] after = Relationships(structure);
        return new {
            operation = replace ? "ReplaceText" : "RemoveText",
            extractedText = extraction.Text,
            structureRelationshipsPreserved = before.SequenceEqual(after),
            structureRelationships = after,
            parentTreeValidationIssueCount = validation.TotalIssueCount
        };
    }

    private static object RefuseSelection(PdfDocument source, string selectedText, CancellationToken token)
    {
        using var builder = Import(source, token);
        try
        {
            var selection = Select(builder, selectedText, token);
            builder.ReplaceText(selection, "Changed", token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055" && error.Code == "UnsupportedFeature")
        { return new { refused = true, error.Code, error.FeatureId, error.Operation }; }
        throw new InvalidOperationException("The fixed unsupported selection unexpectedly succeeded.");
    }

    private static PdfContentElement Select(PdfDocumentBuilder builder, string text, CancellationToken token)
        => builder.GetPageContent(0, token).Elements.Single(element => element.Kind == PdfContentElementKind.Text
            && element.Text == text);

    private static PdfDocumentBuilder Import(PdfDocument source, CancellationToken token)
    {
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.ImportPages(source, [0], new PdfImportOptions {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, token);
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static string[] Relationships(PdfStructure structure)
        => structure.RootElements.SelectMany(root => new[] { root }.Concat(root.Children.OfType<PdfStructureElementInfo>()))
            .SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>()
                .Select(marked => $"{element.Role}:{marked.PageIndex}:{marked.MarkedContentId}:{marked.Scope}"))
            .ToArray();
}
