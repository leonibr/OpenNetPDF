namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private ValueTask<PdfPageGeometry[]> ReadPagesAsync(Reference root, long catalogObject)
    {
        budget.Storage(512);
        return ReadPagesCoreAsync(root, catalogObject);
    }
    private async ValueTask<PdfPageGeometry[]> ReadPagesCoreAsync(Reference root, long catalogObject)
    {
        SortedSet<long> visited = null!;
        PdfPageGeometry[] boxes = [];
        Frame? current = null;
        AsyncResourceScope? resourceScope = null;
        var scopeReserved = false;
        try
        {
        budget.Storage(512); scopeReserved = true; resourceScope = new AsyncResourceScope();
        visited = new SortedSet<long>(); // Fixed headers covered by parser/workspace reservation.
        var count = 0;
        current = await VisitAsync(root, 1, null).ConfigureAwait(false);
        while (current is not null)
        {
            budget.Work(1); // Child/completion visit.
            if (LazySource is { } selection)
            {
                if (current.Kids is null)
                {
                    if (current.Depth != selection.lazyPath!.Count + 1) throw budget.Malformed();
                    budget.ReleaseStorage(512L * current.Depth);
                    break;
                }
                if (current.Depth > selection.lazyPath!.Count) throw budget.Malformed();
                var selected = selection.lazyPath[current.Depth - 1];
                current = await VisitAsync(selected, checked(current.Depth + 1), current).ConfigureAwait(false);
                continue;
            }
            if (current.Kids is not null && current.NextChild < current.Kids.Items.Count)
            {
                var child = current.Kids.Items[current.NextChild++];
                if (child is not Reference reference) throw budget.Malformed();
                current = await VisitAsync(reference, checked(current.Depth + 1), current).ConfigureAwait(false);
                continue;
            }
            budget.Work(1); // Completed descendant-count check.
            if (current.Descendants != current.DeclaredCount) throw budget.Malformed();
            var completed = current.Descendants;
            current = current.Parent;
            budget.ReleaseStorage(512);
            if (current is not null) current.Descendants = checked(current.Descendants + completed);
        }
        if (count == 0) throw budget.Unsupported();
        if (count == boxes.Length) return boxes;
        var exact = new PdfPageGeometry[count]; // Same256/page reservation covers old/new arrays.
        for (var i = 0; i < count; i++) { budget.Work(1); exact[i] = boxes[i]; }
        return exact;

        async ValueTask<Frame> VisitAsync(Reference reference, int depth, Frame? parent)
        {
            budget.Storage(512);
            try
            {
            budget.Work(1); // Page-tree identity/node visit.
            if (reference.Object == catalogObject || visited.Contains(reference.Object)) throw budget.Malformed();
            budget.Storage(256);
            visited.Add(reference.Object);
            var node = LazySource is { } retained
                ? RequireDictionary(retained.resolved[reference.Object])
                : RequireDictionary(await ResolveAsync(reference, depth).ConfigureAwait(false));
            if (parent is null)
            {
                if (TryGet(node, "Parent", out var rootParent) && rootParent is not Null) throw budget.Malformed();
                RequireName(node, "Type", "Pages");
            }
            else
            {
                budget.Work(1); // Immediate parent backlink, without traversing it.
                if (RequiredReference(node, "Parent") != parent.Reference) throw budget.Malformed();
                if ((long)depth + 1 > budget.Limits.MaxReferenceTraversalDepth)
                    throw budget.Limit("MaxReferenceTraversalDepth");
            }
            if (Required(node, "Type") is not Name type) throw budget.Malformed();
            var isPages = Matches(type.Bytes, "Pages");
            var isPage = Matches(type.Bytes, "Page");
            if (!isPages && !isPage) throw budget.Malformed();
            if (parent is null && !isPages) throw budget.Malformed();
            budget.Work(3); // Declared inheritable-field visits, independently nearest.
            var boxValue = parent?.Box;
            var resourceValue = parent?.Resources;
            var rotationValue = parent?.Rotation;
            var cropValue = parent?.Crop;
            if (TryGet(node, "CropBox", out var declaredCrop) && declaredCrop is not Null)
            {
                if (declaredCrop is not Array cropArray || cropArray.Items.Count != 4) throw budget.Malformed();
                foreach (var coordinate in cropArray.Items)
                { budget.Work(1); if (coordinate is not Number) throw budget.Malformed(); }
                cropValue = declaredCrop;
            }
            if (TryGet(node, "MediaBox", out var declaredBox) && declaredBox is not Null)
            {
                if (declaredBox is not Array boxArray || boxArray.Items.Count != 4) throw budget.Malformed();
                for (var i = 0; i < 4; i++)
                {
                    budget.Work(1);
                    if (boxArray.Items[i] is not Number) throw budget.Malformed();
                }
                boxValue = declaredBox;
            }
            if (TryGet(node, "Resources", out var declaredResources) && declaredResources is not Null)
            {
                if (declaredResources is not Dictionary and not Reference) throw budget.Malformed();
                resourceValue = declaredResources;
            }
            if (TryGet(node, "Rotate", out var declaredRotation) && declaredRotation is not Null)
            {
                if (declaredRotation is not Number { Integer: not null } rotate || rotate.Integer % 90 != 0)
                    throw budget.Malformed();
                rotationValue = declaredRotation;
            }
            Array? kids = null;
            long declared = 1;
            if (isPages)
            {
                await RefuseSourceAttachmentAssociationsAsync(node, AttachmentOwnerOrigin(reference, 0, true), allowSanitizationPageAf: true).ConfigureAwait(false);
                await CaptureSanitizationPageTreeAf(node, AttachmentOwnerOrigin(reference, 0, true), asynchronous: true).ConfigureAwait(false);
                CaptureSanitizationPageMetadata(node, AttachmentOwnerOrigin(reference, 0, true));
                CaptureSanitizationPageTreeAdditionalActions(node, reference, asynchronous: true);
                if (sanitizationActionsSelected && sanitizationMetadataSelected)
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship", "AA", "Metadata");
                else if (sanitizationActionsSelected)
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship", "AA");
                else if (sanitizationMetadataSelected)
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship", "Metadata");
                else
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship");
                declared = RequiredInteger(node, "Count");
                if (declared < 0 || Required(node, "Kids") is not Array array) throw budget.Malformed();
                kids = array;
            }
            else
            {
                await RefuseSourceAttachmentAssociationsAsync(node, AttachmentOwnerOrigin(reference, 0, true), allowSanitizationPageAf: true).ConfigureAwait(false);
                await CaptureSanitizationPageAf(node, reference, AttachmentOwnerOrigin(reference, 0, true), asynchronous: true).ConfigureAwait(false);
                CaptureSanitizationPageMetadata(node, AttachmentOwnerOrigin(reference, 0, true));
                CaptureSanitizationPageAdditionalActions(node, reference, asynchronous: true);
                CaptureSanitizationPagePieceInfo(node, AttachmentOwnerOrigin(reference, 0, true));
                if (sanitizationMetadataSelected && sanitizationActionsSelected)
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent", "AA", "Metadata", "PieceInfo");
                else if (sanitizationMetadataSelected)
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent", "Metadata", "PieceInfo");
                else if (sanitizationActionsSelected)
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent", "AA");
                else
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent");
                if (!GeometryOnly && sourceStructure is null) await RequireNoRootStructureParentAsync(node).ConfigureAwait(false);
                if (TryGet(node, "Annots", out var annotations) && annotations is not Null) sourcePageAnnotations = true;
                if (count >= budget.Limits.MaxPages) throw budget.Limit("MaxPages");
                budget.Storage(768); // Detached geometry/boxes and amortized array old/new capacity.
                if (count == boxes.Length)
                {
                    var capacity = (int)Math.Min(int.MaxValue, Math.Max(1L, 2L * boxes.Length));
                    var grown = new PdfPageGeometry[capacity];
                    for (var i = 0; i < count; i++) { budget.Work(1); grown[i] = boxes[i]; }
                    boxes = grown;
                }
                if (GeometryOnly)
                {
                    boxes[count++] = ReadPageGeometry(node, boxValue, cropValue, rotationValue);
                    return PreviewLeaf(reference, depth, parent);
                }
                budget.Work(3); // Effective required fields/rotation visits, as the synchronous admission seam.
                var savedCurrent = resourceScope!.Current;
                var savedRoot = resourceScope.Root;
                try
                {
                    sourceInertOptionalContent = false;
                    ResetAsyncTextProgram(); ResetColorResources(); ResetPatternResources(); ResetTransparencyResourceGraph(); patternDecodedDataBytes = 0;
                    TryGet(node, "Contents", out var contents);
                    int pageNumber = SelectedPage ?? count;
                    BeginInlineSourcePage(pageNumber, contents);
                    SeedCatalogOutputIntentProfiles();
                    resourceScope.Current = resourceScope.Root = await ReadAsyncTextResources(resourceValue).ConfigureAwait(false);
                    PdfPageTransparencyGroup? groupMetadata = null;
                    if (TryGet(node, "Group", out var pageGroup)) groupMetadata = await ReadPageTransparencyGroupAsync(pageGroup, TryAsyncEntry(reference.Object, out var pageEntry) ? pageEntry.Offset : 0).ConfigureAwait(false);
                    transparencyInvocations = maskTextDepth = 0;
                    extractCurrentPage = extractionPage == pageNumber;
                    AssetBeginPage(pageNumber, pageGroup);
                    ResetAsyncTextProgram();
                    var geometry = ReadPageGeometry(node, boxValue, cropValue, rotationValue) with { SourceTransparencyGroup = groupMetadata };
                    await ProjectImportedPageAsync(pageNumber, reference, depth, parent, catalogObject, node,
                        resourceValue, geometry, resourceScope.Current).ConfigureAwait(false);
                    boxes[count++] = geometry;
                    RenderingBeginPage(pageNumber,geometry,resourceScope.Current,groupMetadata is not null?pageGroup:null);
                    if (contents is not null and not Null)
                    { structureWitnessPage = pageNumber; await ReadAsyncTextProgram(contents, resourceScope.Current, resourceScope.Root).ConfigureAwait(false); }
                    structureWitnessPage = null;
                    if(renderingCurrent)FinishRenderingExecution();
                    if (sourceStructure is { } structured) CompleteSourceStructurePage(structured, pageNumber);
                    await ValidateQueuedTransparencyResourcesAsync().ConfigureAwait(false);
                    await PreflightEditionResources(resourceValue, contents, true).ConfigureAwait(false);
                    boxes[count - 1] = boxes[count - 1] with { CompatibilityReport = FinishCompatibility(pageNumber) };
                    FinishImportedPage(pageNumber, boxes[count - 1].CompatibilityReport);
                    renderingCurrent=false;
                }
                finally
                {
                    resourceScope.Current = savedCurrent; resourceScope.Root = savedRoot;
                    savedCurrent = savedRoot = null;
                }
            }
            budget.Storage(512); // Reserve active explicit frame before allocation.
            var frame = new Frame(reference, depth, parent, kids, declared, boxValue, resourceValue, rotationValue, cropValue);
            if (isPage) frame.Descendants = 1;
            return frame;
            }
            finally { parent = null; reference = null!; budget.ReleaseStorage(512); }
        }
        }
        finally
        {
            resourceScope?.Clear(); resourceScope = null;
            current = null; boxes = []; visited = null!; root = null!;
            if (scopeReserved) budget.ReleaseStorage(512);
            budget.ReleaseStorage(512);
        }
    }

}
