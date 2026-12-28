using OpenNetPdf;

namespace OpenNetPdf.Samples.Web;

internal static class TaggedFormTextEditSample
{
    internal static object Run(CancellationToken token)
    {
        using var source = Source(repeated: false);
        string[] before = Relationships(source.GetStructure(token)
            ?? throw new InvalidOperationException("The tagged Form source is missing structure."));

        var replaced = Edit(source, "Inside Form", "Changed", remove: false, token);
        var removed = Edit(source, "Inside Form", "", remove: true, token);
        var repeatedInvocation = RefuseRepeatedInvocation(token);
        using var multipleMcrSource = Source("tagged-form-multiple-mcr");
        string[] multipleMcrRelationships = Relationships(multipleMcrSource.GetStructure(token)
            ?? throw new InvalidOperationException("The multiple-MCR Form source is missing structure."));
        var multipleMcrReplace = Edit(multipleMcrSource, "Inside Figure", "Changed Figure", remove: false, token);
        var multipleMcrRemove = Edit(multipleMcrSource, "Inside Formula", "", remove: true, token);
        using var nestedSource = Source("tagged-form-nested");
        string[] nestedRelationships = Relationships(nestedSource.GetStructure(token)
            ?? throw new InvalidOperationException("The nested tagged Form source is missing structure."));
        var nestedReplace = Edit(nestedSource, "Inside Form", "Nested changed", remove: false, token);
        var nestedRemove = Edit(nestedSource, "Inside Form", "", remove: true, token);
        var taggedAncestor = RefuseTaggedAncestor(token);
        return new
        {
            sourceRelationships = before,
            singleInvocation = new { replaced, removed },
            multipleMcr = new { sourceRelationships = multipleMcrRelationships, replace = multipleMcrReplace, remove = multipleMcrRemove },
            nestedInvocation = new { sourceRelationships = nestedRelationships, replace = nestedReplace, remove = nestedRemove },
            repeatedInvocation,
            taggedAncestor,
            limitations = "One uniquely invoked imported ordinary Form XObject is editable when its distinct MCID/MCR relationships are admitted and the selected text show is inside exactly one MCID scope with no ActualText. Nested paths are supported only through untagged Forms with no StructParents/MCR domain and no marked-content scope around the call. Repeated/shared selected-Form invocations, tagged ancestors, annotation appearances, malformed or ambiguous associations, ActualText and non-text edits remain refused. Replacement wording remains caller-authored; this sample makes no accessibility-conformance claim."
        };
    }

    private static object Edit(PdfDocument source, string selectedText, string replacement, bool remove, CancellationToken token)
    {
        using var builder = Import(source, token);
        var before = Relationships(builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing."));
        var selection = Select(builder, selectedText, token);
        if (remove) builder.RemoveText(selection, token);
        else builder.ReplaceText(selection, replacement, token);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: token);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true });
        var structure = reopened.GetStructure(token)
            ?? throw new InvalidOperationException("The saved structure is missing.");
        return new
        {
            operation = remove ? "RemoveText" : "ReplaceText",
            extractedText = reopened.GetPageText(0, cancellationToken: token).Text,
            structureRelationshipsPreserved = before.SequenceEqual(Relationships(structure)),
            relationships = Relationships(structure),
            parentTreeIssueCount = reopened.ValidateStructure(token).TotalIssueCount
        };
    }

    private static object RefuseRepeatedInvocation(CancellationToken token)
    {
        try
        {
            using var source = Source(repeated: true);
            using var builder = Import(source, token);
            var before = Relationships(builder.GetStructure(token)!);
            try { builder.ReplaceText(Select(builder, "Repeated Form", token), "Changed", token); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-055")
            {
                return new
                {
                    refused = true,
                    stage = "ReplaceText",
                    error.Code,
                    error.FeatureId,
                    error.Operation,
                    structureUnchanged = before.SequenceEqual(Relationships(builder.GetStructure(token)!)),
                    extractedText = string.Join(" ", builder.GetPageContent(0, token).Elements
                        .Where(element => element.Kind == PdfContentElementKind.Text).Select(element => element.Text))
                };
            }
            throw new InvalidOperationException("The repeated tagged Form invocation unexpectedly succeeded.");
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-055")
        {
            return new
            {
                refused = true,
                stage = "OpenOrImport",
                error.Code,
                error.FeatureId,
                error.Operation,
                editedResultProduced = false
            };
        }
    }

    private static object RefuseTaggedAncestor(CancellationToken token)
    {
        using var source = Source("tagged-form-nested-tagged-parent");
        using var builder = Import(source, token);
        var before = Relationships(builder.GetStructure(token)
            ?? throw new InvalidOperationException("The tagged-ancestor structure is missing."));
        var selection = Select(builder, "Inside Form", token);
        try { builder.ReplaceText(selection, "Changed", token); }
        catch (PdfException error) when (error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-055" && error.Operation == "ReplaceText")
        {
            return new
            {
                refused = true,
                stage = "ReplaceText",
                error.Code,
                error.FeatureId,
                error.Operation,
                structureUnchanged = before.SequenceEqual(Relationships(builder.GetStructure(token)!)),
                extractedText = string.Join(" ", builder.GetPageContent(0, token).Elements
                    .Where(element => element.Kind == PdfContentElementKind.Text).Select(element => element.Text))
            };
        }
        throw new InvalidOperationException("The tagged-ancestor nested Form edit unexpectedly succeeded.");
    }

    private static PdfDocument Source(bool repeated)
        => Source($"tagged-form-{(repeated ? "repeated" : "ordinary")}");

    private static PdfDocument Source(string fixtureName)
    {
        var bytes = typeof(TaggedFormTextEditSample).Assembly
            .GetManifestResourceStream($"sample-tagged-form/{fixtureName}.pdf")
            ?? throw new InvalidOperationException("The fixed tagged Form source PDF is missing.");
        return PdfDocument.Open(bytes, new PdfOpenOptions { LeaveOpen = false });
    }

    private static PdfDocumentBuilder Import(PdfDocument source, CancellationToken token)
    {
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.ImportPages(source, [0], new PdfImportOptions
            {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, token);
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static PdfContentElement Select(PdfDocumentBuilder builder, string text, CancellationToken token)
        => builder.GetPageContent(0, token).Elements.First(element => element.Kind == PdfContentElementKind.Text
            && element.Text == text);

    private static string[] Relationships(PdfStructure structure)
        => structure.RootElements.SelectMany(Elements)
            .SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>()
                .Select(marked => $"{element.Role}:{marked.PageIndex}:{marked.MarkedContentId}:{marked.Scope}"))
            .ToArray();

    private static IEnumerable<PdfStructureElementInfo> Elements(PdfStructureElementInfo element)
    {
        yield return element;
        foreach (var child in element.Children.OfType<PdfStructureElementInfo>())
            foreach (var nested in Elements(child)) yield return nested;
    }
}
