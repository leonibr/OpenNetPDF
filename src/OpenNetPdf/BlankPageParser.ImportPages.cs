namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private int[]? importSelection;
    private PdfImportOptions? importLimits;
    private Action<int, PdfPageGeometry, CopiedPdfValue, CopiedPdfValue>? importStage;
    private Action<long, int, int>? importIdentity;
    private Action? importCheckpoint;
    private Action<int, int, int, int, PdfCompatibilityReport?>? importPageDepth;
    private Action<int, int>? importTransparencyBounds;

    internal void SelectBlankImport(int[] selection, PdfImportOptions limits,
        Action<int, PdfPageGeometry, CopiedPdfValue, CopiedPdfValue> stage, Action<long, int, int> identity, Action checkpoint,
        Action<int, int, int, int, PdfCompatibilityReport?> pageDepth, Action<int, int> transparencyBounds)
    {
        importSelection = selection; importLimits = limits;
        importStage = stage; importIdentity = identity; importCheckpoint = checkpoint;
        importPageDepth = pageDepth; importTransparencyBounds = transparencyBounds;
    }

    private void ProjectBlankPage(int pageIndex, Reference reference, int depth, Frame? parent,
        long catalogObject, Dictionary node, Value? resources, PdfPageGeometry geometry)
    {
        importCurrentPage = false;
        importMaximumGraphicsDepth = 0; importContentCommands = 0;
        if (importSelection is null) return;
        var selected = false;
        foreach (var index in importSelection)
        {
            importCheckpoint!(); budget.Work(1);
            if (index == pageIndex) selected = true;
        }
        if (!selected) return;
        importCurrentPage = true;
        var limits = importLimits!;
        if (depth > limits.MaxReferenceDepth) throw budget.Limit("MaxReferenceDepth");
        AdmitSanitizationFormXmpForPage(pageIndex, depth, parent, node);
        AdmitSanitizationImageXmpForPage(pageIndex, depth, parent, node);
        AdmitSanitizationIccXmpForPage(pageIndex, depth, parent, node);
        importIdentity!(catalogObject, index[catalogObject].Generation, 0);
        importIdentity(reference.Object, reference.Generation, depth);
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            importCheckpoint!(); budget.Work(1);
            importIdentity(ancestor.Reference.Object, ancestor.Reference.Generation, ancestor.Depth);
        }
        var hiddenOptionalForm = AdmitSanitizationHiddenOptionalForm(pageIndex, depth, parent, node);
        var transparentImage = !hiddenOptionalForm
            && AdmitSanitizationTransparentImage(pageIndex, depth, parent, node);
        var hiddenOptionalImage = !hiddenOptionalForm && !transparentImage
            && AdmitSanitizationHiddenOptionalImage(pageIndex, depth, parent, node);
        var removeHiddenImageContent = hiddenOptionalForm || hiddenOptionalImage || transparentImage;
        if (removeHiddenImageContent) sourceInertOptionalContent = false;
        TryGet(node, "Contents", out var contents);
        var removeHiddenVectorContent = !removeHiddenImageContent
            && AdmitSanitizationHiddenPageVectorContent(pageIndex, depth, parent, node);
        var removeOffPageVectorContent = !removeHiddenImageContent && !removeHiddenVectorContent
            && AdmitSanitizationOffPageVectorContent(pageIndex, depth, parent, node);
        var removeHiddenPageText = !removeHiddenImageContent && !removeHiddenVectorContent && !removeOffPageVectorContent
            && AdmitSanitizationHiddenPageText(pageIndex, depth, parent, node);
        var copier = importCopier!;
        if (!removeHiddenImageContent && !removeHiddenPageText) copier.AdmitFonts(ReadTextResources(resources));
        var copiedResources = removeHiddenImageContent || removeHiddenVectorContent || removeOffPageVectorContent || removeHiddenPageText
            ? new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: [])
            : copier.Clone(resources, 0, CopiedPdfStreamKind.None);
        var copiedContents = removeHiddenImageContent || removeHiddenVectorContent || removeOffPageVectorContent
            || removeHiddenPageText
            ? new CopiedPdfValue(CopiedPdfKind.Array, items: [])
            : copier.Clone(contents, 0, CopiedPdfStreamKind.ContentRoot);
        if (TryGet(node, "Group", out var group)) geometry = geometry with { ImportedTransparencyGroup = copier.Clone(group, 0, CopiedPdfStreamKind.None) };
        importStage!(pageIndex, geometry, copiedResources, copiedContents);
    }

    private void FinishImportedPage(int pageIndex, PdfCompatibilityReport? compatibility)
    {
        if (!importCurrentPage) return;
        var copies = 0;
        foreach (var selected in importSelection!) { budget.Work(1); if (selected == pageIndex) copies++; }
        importCopier?.ObservePatternTraversal(sourcePatternMaximumDepth, sourcePatternInvocations, copies);
        var colorMask = 0;
        for (var color = sourceColorDefinitions; color is not null; color = color.Next)
        {
            budget.Work(1);
            colorMask |= color.Kind == SourceColorSpaceKind.Gray ? 1 : color.Kind == SourceColorSpaceKind.Rgb ? 2 : color.Kind == SourceColorSpaceKind.Cmyk ? 4 : 0;
        }
        importCopier?.RecordPageColorDevices(pageIndex, colorMask);
        importPageDepth!(pageIndex, importMaximumGraphicsDepth, importContentCommands, sourcePatternMaximumDepth, compatibility);
    }

    private async ValueTask ProjectImportedPageAsync(int pageIndex, Reference reference, int depth, Frame? parent,
        long catalogObject, Dictionary node, Value? resources, PdfPageGeometry geometry, Dictionary? effective)
    {
        importCurrentPage = false;
        importMaximumGraphicsDepth = 0; importContentCommands = 0;
        if (importSelection is null) return;
        budget.Storage(512);
        try
        {
        var selected = false;
        foreach (var selectedIndex in importSelection)
        {
            importCheckpoint!(); budget.Work(1);
            if (selectedIndex == pageIndex) selected = true;
        }
        if (!selected) return;
        importCurrentPage = true;
        if (depth > importLimits!.MaxReferenceDepth) throw budget.Limit("MaxReferenceDepth");
        await AdmitSanitizationFormXmpForPageAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        await AdmitSanitizationImageXmpForPageAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        await AdmitSanitizationIccXmpForPageAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        if (!TryAsyncEntry(catalogObject, out var catalog)) throw budget.Malformed();
        importIdentity!(catalogObject, catalog.Generation, 0);
        importIdentity(reference.Object, reference.Generation, depth);
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            importCheckpoint!(); budget.Work(1);
            importIdentity(ancestor.Reference.Object, ancestor.Reference.Generation, ancestor.Depth);
        }
        var hiddenOptionalForm = await AdmitSanitizationHiddenOptionalFormAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        var transparentImage = !hiddenOptionalForm
            && await AdmitSanitizationTransparentImageAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        var hiddenOptionalImage = !hiddenOptionalForm && !transparentImage
            && await AdmitSanitizationHiddenOptionalImageAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        var removeHiddenImageContent = hiddenOptionalForm || hiddenOptionalImage || transparentImage;
        if (removeHiddenImageContent) sourceInertOptionalContent = false;
        TryGet(node, "Contents", out var contents);
        var removeHiddenVectorContent = !removeHiddenImageContent
            && await AdmitSanitizationHiddenPageVectorContentAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        var removeOffPageVectorContent = !removeHiddenImageContent && !removeHiddenVectorContent
            && await AdmitSanitizationOffPageVectorContentAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        var removeHiddenPageText = !removeHiddenImageContent && !removeHiddenVectorContent && !removeOffPageVectorContent
            && await AdmitSanitizationHiddenPageTextAsync(pageIndex, depth, parent, node).ConfigureAwait(false);
        var copier = importCopier!;
        if (!removeHiddenImageContent && !removeHiddenPageText)
            await copier.AdmitFontsAsync(effective).ConfigureAwait(false);
        var copiedResources = removeHiddenImageContent || removeHiddenVectorContent || removeOffPageVectorContent || removeHiddenPageText
            ? new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: [])
            : copier.Clone(resources, 0, CopiedPdfStreamKind.None);
        var removePageContents = removeHiddenImageContent || removeHiddenVectorContent || removeOffPageVectorContent
            || removeHiddenPageText;
        var copiedContents = removePageContents
            ? new CopiedPdfValue(CopiedPdfKind.Array, items: [])
            : copier.Clone(contents, 0, CopiedPdfStreamKind.ContentRoot);
        if (TryGet(node, "Group", out var group)) geometry = geometry with { ImportedTransparencyGroup = copier.Clone(group, 0, CopiedPdfStreamKind.None) };
        importStage!(pageIndex, geometry, copiedResources, copiedContents);
        }
        finally
        {
            parent = null; node = null!; resources = null; effective = null;
            budget.ReleaseStorage(512);
        }
    }
}
