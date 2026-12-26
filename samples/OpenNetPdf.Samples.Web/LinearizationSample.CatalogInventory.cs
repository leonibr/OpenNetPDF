namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    private static object BuilderCatalog(PdfDocumentBuilder builder, int pages, CancellationToken token)
    {
        var attachments = builder.GetAttachments(token);
        try {
            return new { navigation = NavigationView(builder.GetNavigation(token)), optionalContent = builder.GetOptionalContent(token),
                form = FormInventorySample.Project(builder.GetForm(token)), structure = StructureView(builder.GetStructure(token)),
                portfolio = builder.GetPortfolio(token), attachments = attachments.Select(AttachmentView).ToArray(),
                annotations = Enumerable.Range(0, pages).Select(page => new { page,
                    items = builder.GetAnnotations(page, token).Items.Select(item => new { item.Index, kind = item.GetType().Name,
                        item.Name, item.Rectangle, item.Flags, item.Appearance }).ToArray() }).ToArray() };
        }
        finally { foreach (var item in attachments) if (item.OriginalFileNameBytes is { } bytes) Array.Clear(bytes); }
    }
    private static async Task<object> ReadCatalog(PdfDocument document, bool asynchronous, CancellationToken token)
    {
        byte[]? xmp = asynchronous ? await document.GetXmpMetadataAsync(token).ConfigureAwait(false) : document.GetXmpMetadata(token);
        object metadata;
        try { metadata = new { info = document.GetDocumentInfo(token), hasXmp = xmp is not null, xmpBytes = xmp?.Length ?? 0 }; }
        finally { if (xmp is not null) Array.Clear(xmp); }
        var navigation = asynchronous ? await document.GetNavigationAsync(token).ConfigureAwait(false) : document.GetNavigation(token);
        var optional = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false) : document.GetOptionalContent(token);
        var form = asynchronous ? await document.GetFormAsync(token).ConfigureAwait(false) : document.GetForm(token);
        var structure = asynchronous ? await document.GetStructureAsync(token).ConfigureAwait(false) : document.GetStructure(token);
        var portfolio = asynchronous ? await document.GetPortfolioAsync(token).ConfigureAwait(false) : document.GetPortfolio(token);
        var attachments = asynchronous ? await document.GetAttachmentsAsync(token).ConfigureAwait(false) : document.GetAttachments(token);
        object[] payloads = new object[attachments.Count];
        try {
            for (int i = 0; i < attachments.Count; i++) {
                var output = new Destination(asynchronous);
                try {
                    var copied = asynchronous ? await document.CopyAttachmentToAsync(attachments[i].Name, output, token).ConfigureAwait(false)
                        : document.CopyAttachmentTo(attachments[i].Name, output, token);
                    payloads[i] = new { metadata = AttachmentView(attachments[i]), copied.BytesWritten, actualDestinationBytes = output.Count };
                }
                finally { try { await output.Close().ConfigureAwait(false); } finally { output.Clear(); } }
            }
        }
        finally { foreach (var item in attachments) if (item.OriginalFileNameBytes is { } bytes) Array.Clear(bytes); }
        var annotations = new object[document.PageCount];
        for (int page = 0; page < annotations.Length; page++) {
            var items = asynchronous ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false) : document.GetAnnotations(page, token);
            annotations[page] = new { page, items = items.Items.Select(item => new { item.Index, kind = item.GetType().Name,
                item.Name, item.Rectangle, item.Flags, item.Appearance }).ToArray() };
        }
        return new { metadata, navigation = NavigationView(navigation), optionalContent = optional, form = FormInventorySample.Project(form),
            structure = StructureView(structure), portfolio, attachments = payloads, annotations,
            limits = "Detached metadata and actual attachment-copy byte counts, not payload equality, AP rendering or standards validation. ICC/output intent admission has no invented public profile getter." };
    }
    private static async Task<object> TransferDocumentCatalog(PdfDocumentBuilder builder, PdfDocument document, bool asynchronous, CancellationToken token)
    {
        var info = document.GetDocumentInfo(token); if (info is not null) builder.SetDocumentInfo(info, token);
        byte[]? xmp = asynchronous ? await document.GetXmpMetadataAsync(token).ConfigureAwait(false) : document.GetXmpMetadata(token);
        int xmpBytes = xmp?.Length ?? 0;
        try { if (xmp is not null) builder.SetXmpMetadata(xmp, token); }
        finally { if (xmp is not null) Array.Clear(xmp); }
        var attachments = asynchronous ? await document.GetAttachmentsAsync(token).ConfigureAwait(false) : document.GetAttachments(token);
        try {
            if (attachments.Count != 0) {
                var options = new PdfAttachmentImportOptions { NamePrefix = "catalog/", IncludePortfolio = true };
                string[] names = attachments.Select(item => item.Name).ToArray();
                if (asynchronous) await builder.ImportAttachmentsAsync(document, names, options, token).ConfigureAwait(false);
                else builder.ImportAttachments(document, names, options, token);
            }
            return new { infoCopied = info is not null, xmpBytes, attachmentCount = attachments.Count,
                portfolioRequestedWithAttachments = attachments.Count != 0 };
        }
        finally { foreach (var item in attachments) if (item.OriginalFileNameBytes is { } bytes) Array.Clear(bytes); }
    }
    private static object AttachmentView(PdfAttachmentInfo item) => new {
        item.Name, item.DisplayName, item.SuggestedFileName, item.MediaType, item.DeclaredDecodedBytes
    };
    private static object NavigationView(PdfNavigation value) => new { value.PageLabels, value.PageLabelRanges, value.NamedDestinations,
        bookmarks = value.Bookmarks.Select(BookmarkView).ToArray(),
        links = value.PageLinks.Select(page => new { page.PageIndex,
            items = page.Links.Select(link => new { link.Rectangle, target = (object?)link.Target, link.Contents }).ToArray() }).ToArray() };
    private static object BookmarkView(PdfBookmark value) => new { value.Title, target = (object?)value.Target,
        value.Expanded, value.Bold, value.Italic, children = value.Children.Select(BookmarkView).ToArray() };
    private static object? StructureView(PdfStructure? value) => value is null ? null : new {
        value.DocumentLanguage, value.MarkInfo, value.RoleMap,
        classMap = value.ClassMap?.Select(item => new { item.ClassName, item.IsArray,
            objects = item.AttributeObjects.Select(attribute => (object)attribute).ToArray() }).ToArray(),
        roots = value.RootElements.Select(StructureElementView).ToArray()
    };
    private static object StructureElementView(PdfStructureElementInfo item) => new { item.Index, item.Role, item.PageIndex,
        item.Title, item.Language, item.ActualText, item.AlternateDescription, idBytes = item.ElementId?.ToArray(),
        item.Revision, item.EffectiveRevision,
        attributes = item.Attributes is { } attributes ? new { attributes.IsArray,
            entries = attributes.Entries.Select(binding => new { binding.Revision, binding.EffectiveRevision,
                value = (object)binding.AttributeObject }).ToArray() } : null,
        classes = item.AttributeClasses is { } classes ? new { classes.IsArray,
            entries = classes.Entries.Select(binding => new { binding.ClassName, binding.Revision, binding.EffectiveRevision }).ToArray() } : null,
        item.EffectiveLayout, item.EffectiveList, item.EffectiveTable, item.HeaderElementIndices,
        children = item.Children.Select(StructureItemView).ToArray()
    };
    private static object StructureItemView(PdfStructureItem item) => item switch {
        PdfStructureElementInfo element => StructureElementView(element),
        PdfStructureMarkedContentInfo marked => new { kind = "MCID", marked.PageIndex, marked.MarkedContentId,
            scope = marked.Scope.ToString(), marked.StreamIndex, marked.AnnotationIndex,
            appearanceKind = marked.AppearanceKind?.ToString(), stateNameBytes = marked.AppearanceStateName?.ToArray() },
        PdfStructureObjectReferenceInfo reference => new { kind = "OBJR", reference.PageIndex,
            objectKind = reference.Kind.ToString(), reference.AnnotationIndex, reference.ObjectIndex },
        _ => throw new InvalidOperationException("Unknown public structure snapshot item.")
    };
}
