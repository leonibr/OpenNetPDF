namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private void CaptureSanitizationPageMetadata(Dictionary page, long origin)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Metadata", out var raw) || raw is Null) return;
        if (raw is not Reference reference) throw budget.Malformed(origin);
        if (redactionOperation is null) return;
        budget.Storage(64, origin);
        try
        {
            sanitizationPageMetadataReferences ??= new();
            sanitizationPageMetadataReferences.Add(reference);
            sanitizationPageMetadataStorage = checked(sanitizationPageMetadataStorage + 64);
            sanitizationPageMetadataOwnerOccurrences = checked(sanitizationPageMetadataOwnerOccurrences + 1);
        }
        catch
        {
            budget.ReleaseStorage(64);
            throw;
        }
    }

    private void CaptureSanitizationPagePieceInfo(Dictionary page, long origin)
    {
        if (!sanitizationMetadataSelected || ValidateSanitizationPieceInfo(page, origin) is not { } privateBytes) return;
        sanitizationPagePieceInfoBytes = checked(sanitizationPagePieceInfoBytes + privateBytes);
        sanitizationPagePieceInfoOwnerOccurrences = checked(sanitizationPagePieceInfoOwnerOccurrences + 1);
    }

    private void CaptureSanitizationCatalogPieceInfo(Dictionary catalog, long origin)
    {
        if (!sanitizationMetadataSelected || ValidateSanitizationPieceInfo(catalog, origin) is not { } privateBytes) return;
        sanitizationCatalogPieceInfoBytes = checked(sanitizationCatalogPieceInfoBytes + privateBytes);
        sanitizationCatalogPieceInfoOwnerOccurrences = checked(sanitizationCatalogPieceInfoOwnerOccurrences + 1);
    }

    private long? ValidateSanitizationPieceInfo(Dictionary owner, long origin)
    {
        if (!TryGet(owner, "PieceInfo", out var raw)) return null;
        int owners = 0;
        foreach (var entry in owner.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "PieceInfo")) owners++;
        }
        if (owners != 1 || raw is not Dictionary { Items.Count: > 0 } pieceInfo) throw Unsupported();

        long privateBytes = 0;
        for (int i = 0; i < pieceInfo.Items.Count; i++)
        {
            var application = pieceInfo.Items.ElementAt(i);
            budget.Work(1, origin);
            if (application.Key.Length == 0 || application.Value is not Dictionary privateData)
                throw Unsupported();
            for (int previous = 0; previous < i; previous++)
            {
                var priorName = pieceInfo.Items.ElementAt(previous).Key;
                budget.Work(1, origin);
                if (priorName.Length != application.Key.Length) continue;
                budget.Work(application.Key.Length, origin);
                if (priorName.AsSpan().SequenceEqual(application.Key)) throw Unsupported();
            }

            int modifiedAtCount = 0;
            int privateValueCount = 0;
            foreach (var entry in privateData.Items)
            {
                budget.Work(1, origin);
                if (Matches(entry.Key, "LastModified"))
                {
                    if (entry.Value is not Text) throw Unsupported();
                    modifiedAtCount++;
                }
                else if (Matches(entry.Key, "Private"))
                {
                    privateValueCount++;
                }
                else
                {
                    throw Unsupported();
                }
            }
            if (modifiedAtCount != 1 || privateValueCount != 1) throw Unsupported();
            privateBytes = checked(privateBytes + application.Key.Length + DirectPieceInfoApplicationBytes(privateData, origin));
        }
        return privateBytes;

        PdfException Unsupported() => new("UnsupportedFeature", budget.OperationName,
            featureId: "PDF-054", sourceOffset: origin);
    }

    private long DirectPieceInfoApplicationBytes(Dictionary application, long origin)
    {
        List<(Value Value, int Depth)>? pending = null;
        long storage = 0, bytes = 0;
        try
        {
            budget.Storage(64, origin);
            storage = 64;
            pending = new();
            Push(application, 0);
            while (pending.Count != 0)
            {
                budget.Work(1, origin);
                var current = pending[^1];
                pending.RemoveAt(pending.Count - 1);
                if (current.Depth > budget.Limits.MaxReferenceTraversalDepth)
                    throw budget.Limit("MaxReferenceTraversalDepth", origin);
                switch (current.Value)
                {
                    case Dictionary dictionary:
                    {
                        bytes = checked(bytes + 2);
                        for (int i = 0; i < dictionary.Items.Count; i++)
                        {
                            var entry = dictionary.Items.ElementAt(i);
                            budget.Work(1, origin);
                            for (int previous = 0; previous < i; previous++)
                            {
                                var previousKey = dictionary.Items.ElementAt(previous).Key;
                                budget.Work(1, origin);
                                if (previousKey.Length != entry.Key.Length) continue;
                                budget.Work(entry.Key.Length, origin);
                                if (previousKey.AsSpan().SequenceEqual(entry.Key))
                                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                            }
                            bytes = checked(bytes + entry.Key.Length);
                            Push(entry.Value, current.Depth + 1);
                        }
                        break;
                    }
                    case Array array:
                        bytes = checked(bytes + 2);
                        foreach (var item in array.Items) Push(item, current.Depth + 1);
                        break;
                    case Name name:
                        budget.Work(name.Bytes.Length, origin);
                        bytes = checked(bytes + name.Bytes.Length);
                        break;
                    case Text text:
                        budget.Work(text.Bytes.Length, origin);
                        bytes = checked(bytes + text.Bytes.Length);
                        break;
                    case Number number:
                    {
                        if (number.ProfileError is not null)
                            throw new PdfException("UnsupportedFeature", budget.OperationName,
                                featureId: "PDF-054", sourceOffset: origin);
                        int tokenBytes = number.SourceToken?.Length ?? sizeof(double);
                        budget.Work(tokenBytes, origin);
                        bytes = checked(bytes + tokenBytes);
                        break;
                    }
                    case Boolean:
                    case Null:
                        budget.Work(1, origin);
                        bytes = checked(bytes + 1);
                        break;
                    default:
                        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                }
            }
            return bytes;
        }
        finally
        {
            pending?.Clear();
            if (storage != 0) budget.ReleaseStorage(storage);
        }

        void Push(Value value, int depth)
        {
            if (pending!.Count == pending.Capacity)
            {
                int capacity = pending.Capacity == 0 ? 4 : checked(pending.Capacity * 2);
                long growth = checked((long)(capacity - pending.Capacity) * 24);
                budget.Storage(growth, origin);
                storage = checked(storage + growth);
                pending.Capacity = capacity;
            }
            budget.Work(1, origin);
            pending.Add((value, depth));
        }
    }

    internal async ValueTask<PdfSanitizationSourceSnapshot> InspectSanitizationMetadata(bool asynchronous,
        int maximumReferences, int maximumDepth, long maximumMetadataBytes)
    {
        if (maximumReferences <= 0 || maximumDepth <= 0 || maximumMetadataBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumReferences));
        budget.Storage(1024);
        var identities = new List<PdfRedactionSourceIdentity>();
        var seen = new HashSet<(long Object, int Generation)>();
        var seenInfo = new HashSet<(long Object, int Generation)>();
        var pending = new List<(Value Value, int Depth, bool CountInfoText)>();
        HashSet<(long Object, int Generation)>? pageMetadataRoots = null;
        long pageMetadataRootsStorage = 0;
        HashSet<(long Object, int Generation)>? annotationMetadataRoots = null;
        long annotationMetadataRootsStorage = 0;
        HashSet<(long Object, int Generation)>? formFieldMetadataRoots = null;
        long formFieldMetadataRootsStorage = 0;
        long formXmpRootsStorage = 0;
        PdfSanitizationFormXObjectXmpSnapshot? formXmpSnapshot = null;
        long imageXmpRootsStorage = 0;
        PdfSanitizationImageXObjectXmpSnapshot? imageXmpSnapshot = null;
        long iccXmpRootsStorage = 0;
        PdfSanitizationIccProfileXmpSnapshot? iccXmpSnapshot = null;
        long held = 1024;
        long metadataBytes = 0;
        var hasInfo = false;
        var hasXmp = false;
        byte[]? preservedXmp = null;
        Dictionary? catalog = null;
        Reference? infoReference = null;
        Reference? metadataReference = null;
        (long Object, int Generation)? metadataIdentity = null;
        try
        {
            if (TryGet(revisionTrailer, "Info", out var rawInfo) && rawInfo is not Null)
            {
                hasInfo = true;
                if (rawInfo is not Reference selectedInfo) throw budget.Malformed(revisionXref);
                infoReference = selectedInfo;
            }

            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            if (TryGet(catalog, "Metadata", out var rawMetadata) && rawMetadata is not Null)
            {
                hasXmp = true;
                if (rawMetadata is not Reference selectedMetadata) throw budget.Malformed(revisionXref);
                metadataReference = selectedMetadata;
                metadataIdentity = (selectedMetadata.Object, selectedMetadata.Generation);
            }
            if (sanitizationMetadataSelected && infoReference is not null)
            {
                var info = await AddReference(infoReference, 0, countInfoText: true).ConfigureAwait(false);
                if (info.Stream || info.Value is not Dictionary) throw budget.Malformed(revisionXref);
            }
            if (sanitizationMetadataSelected && metadataReference is not null)
            {
                var xmp = await AddReference(metadataReference, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                if (!xmp.Stream || xmp.Value is not Dictionary metadata
                    || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                    || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                    throw budget.Malformed(revisionXref);
            }

            if (sanitizationMetadataSelected && sanitizationPageMetadataReferences is { Count: > 0 } pageMetadataReferences)
            {
                pageMetadataRootsStorage = checked(128L + 64L * pageMetadataReferences.Count);
                budget.Storage(pageMetadataRootsStorage, revisionXref);
                held = checked(held + pageMetadataRootsStorage);
                pageMetadataRoots = new();
                foreach (var reference in pageMetadataReferences)
                {
                    budget.Work(1, revisionXref);
                    var identity = (reference.Object, reference.Generation);
                    if (!pageMetadataRoots.Add(identity)
                        || metadataIdentity is { } catalogMetadataIdentity && identity == catalogMetadataIdentity) continue;
                    var pageXmp = await AddReference(reference, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                    if (!pageXmp.Stream || pageXmp.Value is not Dictionary metadata
                        || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                        || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                        throw budget.Malformed(revisionXref);
                }
            }

            if (sanitizationMetadataSelected
                && sanitizationAnnotationMetadataReferences is { Count: > 0 } annotationMetadataReferences)
            {
                annotationMetadataRootsStorage = checked(128L + 64L * annotationMetadataReferences.Count);
                budget.Storage(annotationMetadataRootsStorage, revisionXref);
                held = checked(held + annotationMetadataRootsStorage);
                annotationMetadataRoots = new();
                foreach (var reference in annotationMetadataReferences)
                {
                    budget.Work(1, revisionXref);
                    var identity = (reference.Object, reference.Generation);
                    if (!annotationMetadataRoots.Add(identity)
                        || metadataIdentity is { } catalogMetadataIdentity && identity == catalogMetadataIdentity
                        || pageMetadataRoots?.Contains(identity) == true)
                        throw new PdfException("UnsupportedFeature", budget.OperationName,
                            featureId: "PDF-023", sourceOffset: revisionXref);
                    var annotationXmp = await AddReference(reference, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                    if (!annotationXmp.Stream || annotationXmp.Value is not Dictionary metadata
                        || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                        || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                        throw budget.Malformed(revisionXref);
                }
            }

            if (sanitizationMetadataSelected
                && sanitizationFormFieldMetadataReferences is { Count: > 0 } formFieldMetadataReferences)
            {
                if (formFieldMetadataReferences.Count is not (1 or 2) || metadataIdentity is not null)
                    throw new PdfException("UnsupportedFeature", budget.OperationName,
                        featureId: "PDF-023", sourceOffset: revisionXref);
                formFieldMetadataRootsStorage = checked(128L + 64L * formFieldMetadataReferences.Count);
                budget.Storage(formFieldMetadataRootsStorage, revisionXref);
                held = checked(held + formFieldMetadataRootsStorage);
                formFieldMetadataRoots = new();
                foreach (var reference in formFieldMetadataReferences)
                {
                    budget.Work(1, revisionXref);
                    var identity = (reference.Object, reference.Generation);
                    if (!formFieldMetadataRoots.Add(identity)
                        || pageMetadataRoots?.Contains(identity) == true
                        || annotationMetadataRoots?.Contains(identity) == true)
                        throw new PdfException("UnsupportedFeature", budget.OperationName,
                            featureId: "PDF-023", sourceOffset: revisionXref);
                    var fieldXmp = await AddReference(reference, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                    if (!fieldXmp.Stream || fieldXmp.Value is not Dictionary metadata
                        || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                        || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                        throw budget.Malformed(revisionXref);
                }
            }

            if (sanitizationMetadataSelected && sanitizationFormXmp is { } selectedFormXmp)
            {
                var identity = (selectedFormXmp.Metadata.Object, selectedFormXmp.Metadata.Generation);
                var formIdentity = (selectedFormXmp.Form.Object, selectedFormXmp.Form.Generation);
                var pageContentIdentity = (selectedFormXmp.PageContent.Object, selectedFormXmp.PageContent.Generation);
                if (metadataIdentity is not null || sanitizationPageMetadataOwnerOccurrences != 0
                    || sanitizationAnnotationMetadataOwnerOccurrences != 0
                    || sanitizationFormFieldMetadataOwnerOccurrences != 0
                    || identity == formIdentity || identity == pageContentIdentity || formIdentity == pageContentIdentity
                    || seen.Contains(identity)
                    || pageMetadataRoots?.Contains(identity) == true
                    || annotationMetadataRoots?.Contains(identity) == true
                    || formFieldMetadataRoots?.Contains(identity) == true)
                    throw new PdfException("UnsupportedFeature", budget.OperationName,
                        featureId: "PDF-023", sourceOffset: revisionXref);
                formXmpRootsStorage = 128;
                budget.Storage(formXmpRootsStorage, revisionXref);
                held = checked(held + formXmpRootsStorage);
                var formXmp = await AddReference(selectedFormXmp.Metadata, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                if (!formXmp.Stream || formXmp.Value is not Dictionary metadata
                    || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                    || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                    throw budget.Malformed(revisionXref);
                formXmpSnapshot = new(new(selectedFormXmp.Form.Object, selectedFormXmp.Form.Generation),
                    new(selectedFormXmp.Metadata.Object, selectedFormXmp.Metadata.Generation),
                    new(selectedFormXmp.PageContent.Object, selectedFormXmp.PageContent.Generation));
            }

            if (sanitizationMetadataSelected && sanitizationImageXmp is { } selectedImageXmp)
            {
                var identity = (selectedImageXmp.Metadata.Object, selectedImageXmp.Metadata.Generation);
                var imageIdentity = (selectedImageXmp.Image.Object, selectedImageXmp.Image.Generation);
                var pageContentIdentity = (selectedImageXmp.PageContent.Object, selectedImageXmp.PageContent.Generation);
                if (metadataIdentity is not null || sanitizationPageMetadataOwnerOccurrences != 0
                    || sanitizationAnnotationMetadataOwnerOccurrences != 0
                    || sanitizationFormFieldMetadataOwnerOccurrences != 0 || formXmpSnapshot is not null
                    || identity == imageIdentity || identity == pageContentIdentity || imageIdentity == pageContentIdentity
                    || seen.Contains(identity) || pageMetadataRoots?.Contains(identity) == true
                    || annotationMetadataRoots?.Contains(identity) == true || formFieldMetadataRoots?.Contains(identity) == true)
                    throw new PdfException("UnsupportedFeature", budget.OperationName,
                        featureId: "PDF-023", sourceOffset: revisionXref);
                imageXmpRootsStorage = 128;
                budget.Storage(imageXmpRootsStorage, revisionXref);
                held = checked(held + imageXmpRootsStorage);
                var imageXmp = await AddReference(selectedImageXmp.Metadata, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                if (!imageXmp.Stream || imageXmp.Value is not Dictionary metadata
                    || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                    || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                    throw budget.Malformed(revisionXref);
                imageXmpSnapshot = new(new(selectedImageXmp.Image.Object, selectedImageXmp.Image.Generation),
                    new(selectedImageXmp.Metadata.Object, selectedImageXmp.Metadata.Generation),
                    new(selectedImageXmp.PageContent.Object, selectedImageXmp.PageContent.Generation));
            }

            if (sanitizationMetadataSelected && sanitizationIccXmp is { } selectedIccXmp)
            {
                var identity = (selectedIccXmp.Metadata.Object, selectedIccXmp.Metadata.Generation);
                var profileIdentity = (selectedIccXmp.Profile.Object, selectedIccXmp.Profile.Generation);
                var pageContentIdentity = (selectedIccXmp.PageContent.Object, selectedIccXmp.PageContent.Generation);
                if (metadataIdentity is not null || sanitizationPageMetadataOwnerOccurrences != 0
                    || sanitizationAnnotationMetadataOwnerOccurrences != 0
                    || sanitizationFormFieldMetadataOwnerOccurrences != 0
                    || formXmpSnapshot is not null || imageXmpSnapshot is not null
                    || identity == profileIdentity || identity == pageContentIdentity || profileIdentity == pageContentIdentity
                    || seen.Contains(identity) || pageMetadataRoots?.Contains(identity) == true
                    || annotationMetadataRoots?.Contains(identity) == true || formFieldMetadataRoots?.Contains(identity) == true)
                    throw new PdfException("UnsupportedFeature", budget.OperationName,
                        featureId: "PDF-023", sourceOffset: revisionXref);
                iccXmpRootsStorage = 128;
                budget.Storage(iccXmpRootsStorage, revisionXref);
                held = checked(held + iccXmpRootsStorage);
                var iccXmp = await AddReference(selectedIccXmp.Metadata, 0, countInfoText: false, xmpRoot: true).ConfigureAwait(false);
                if (!iccXmp.Stream || iccXmp.Value is not Dictionary metadata
                    || !TryGet(metadata, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Metadata")
                    || !TryGet(metadata, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "XML"))
                    throw budget.Malformed(revisionXref);
                iccXmpSnapshot = new(new(selectedIccXmp.Profile.Object, selectedIccXmp.Profile.Generation),
                    new(selectedIccXmp.Metadata.Object, selectedIccXmp.Metadata.Generation),
                    new(selectedIccXmp.PageContent.Object, selectedIccXmp.PageContent.Generation), selectedIccXmp.Components);
            }

            if ((sanitizationAttachmentsSelected || sanitizationActionsSelected)
                && !sanitizationMetadataSelected && metadataReference is not null)
            {
                preservedXmp = asynchronous
                    ? await ReadSourceXmpMetadataAsync(catalog, revisionXref).ConfigureAwait(false)
                    : ReadSourceXmpMetadata(catalog, revisionXref);
                if (preservedXmp is not null)
                {
                    metadataBytes = checked(metadataBytes + preservedXmp.LongLength);
                    if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
                    held = checked(held + ImageCodecArrayStorage(preservedXmp.Length));
                }
            }

            for (var at = 0; at < pending.Count; at++)
            {
                budget.Work(1);
                var (value, depth, countInfoText) = pending[at];
                if (depth > maximumDepth) throw budget.Limit("MaxReferenceTraversalDepth", revisionXref);
                switch (value)
                {
                    case Reference reference:
                        await AddReference(reference, depth, countInfoText).ConfigureAwait(false);
                        break;
                    case Dictionary dictionary:
                        foreach (var entry in dictionary.Items)
                        {
                            if (countInfoText)
                            {
                                budget.Work(entry.Key.Length);
                                metadataBytes = checked(metadataBytes + entry.Key.Length);
                                if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
                            }
                            else budget.Work(1);
                            AddValue(entry.Value, depth + 1, countInfoText);
                        }
                        break;
                    case Array array:
                        foreach (var item in array.Items)
                        {
                            budget.Work(1);
                            AddValue(item, depth + 1, countInfoText);
                        }
                        break;
                    case Text text:
                        if (countInfoText)
                        {
                            budget.Work(text.Bytes.Length);
                            metadataBytes = checked(metadataBytes + text.Bytes.Length);
                            if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
                        }
                        break;
                    case Name name when countInfoText:
                        budget.Work(name.Bytes.Length);
                        metadataBytes = checked(metadataBytes + name.Bytes.Length);
                        if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
                        break;
                }
                if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
            }

            metadataBytes = checked(metadataBytes + sanitizationPagePieceInfoBytes);
            metadataBytes = checked(metadataBytes + sanitizationCatalogPieceInfoBytes);
            if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
            budget.Work(identities.Count);
            var attachments = sanitizationAttachmentsSelected || sanitizationAttachmentPassThrough
                ? sanitizationAttachments ?? new([], 0, 0, 0)
                : new PdfSanitizationAttachmentSnapshot([], 0, 0, 0);
            var actions = new PdfSanitizationActionSnapshot(
                sanitizationActionsSelected
                    ? checked(sanitizationOpenActionOwnerOccurrences + sanitizationJavaScriptNameTreeOwnerOccurrences
                        + sanitizationCatalogAdditionalActionOwnerOccurrences + sanitizationPageAdditionalActionOwnerOccurrences
                        + sanitizationPageTreeAdditionalActionOwnerOccurrences
                        + sanitizationOutlineAdditionalActionOwnerOccurrences
                        + sanitizationOutlinePrimaryActionOwnerOccurrences
                        + sanitizationAnnotationAdditionalActionOwnerOccurrences
                        + sanitizationLinkPrimaryActionOwnerOccurrences
                        + sanitizationShapePrimaryActionOwnerOccurrences
                        + sanitizationTextPrimaryActionOwnerOccurrences
                        + sanitizationFreeTextPrimaryActionOwnerOccurrences
                        + sanitizationCaretPrimaryActionOwnerOccurrences
                        + sanitizationTextMarkupPrimaryActionOwnerOccurrences
                        + sanitizationRedactPrimaryActionOwnerOccurrences
                        + sanitizationDrawnAnnotationPrimaryActionOwnerOccurrences
                        + sanitizationFileAttachmentPrimaryActionOwnerOccurrences
                        + sanitizationPopupPrimaryActionOwnerOccurrences
                        + sanitizationFieldAdditionalActionOwnerOccurrences
                        + sanitizationFieldPrimaryActionOwnerOccurrences
                        + sanitizationWidgetPrimaryActionOwnerOccurrences)
                    : 0);
            sanitizationAttachments = null;
            if (attachments.Identities.Length > maximumReferences) throw budget.Limit("MaxReferences", revisionXref);
            budget.Work(attachments.Identities.Length);
            long attachmentStorage = attachments.Storage;
            long preservedStorage = preservedXmp is null ? 0 : ImageCodecArrayStorage(preservedXmp.Length);
            long resultStorage = checked(168L + 16L * identities.Count + attachmentStorage + preservedStorage
                + (formXmpSnapshot is null ? 0 : 64) + (imageXmpSnapshot is null ? 0 : 64)
                + (iccXmpSnapshot is null ? 0 : 64) + (sanitizationHiddenPageText is null ? 0 : 64)
                + (sanitizationHiddenPageTextFont is null ? 0 : 64)
                + (sanitizationHiddenPageTextDescendantFont is null ? 0 : 64)
                + 64L * (sanitizationHiddenPageTextFontClosure?.Length ?? 0)
                + (sanitizationHiddenPageVectorContent is null ? 0 : 128)
                + (sanitizationOffPageVectorContent is null ? 0 : 64
                    + (sanitizationOffPageVectorContent.Value.Companion is null ? 0 : 64)
                    + (sanitizationOffPageVectorContent.Value.ContentsArray is null ? 0 : 64))
                + (sanitizationHiddenPageTextContentsArray is null ? 0 : 64)
                + (sanitizationHiddenPageTextCompanion is null ? 0 : 64)
                + (sanitizationHiddenOptionalForm is null ? 0 : 192)
                + (sanitizationHiddenOptionalImage is null ? 0 : 96)
                + (sanitizationTransparentImage is null ? 0 : 128)
                + (sanitizationHiddenTextField is null ? 0 : 128
                    + (sanitizationHiddenTextField.Value.Child is null ? 0 : 64)
                    + (sanitizationHiddenTextField.Value.Grandchild is null ? 0 : 64)
                    + (sanitizationHiddenTextField.Value.SecondWidget is null ? 0 : 64))
                + (sanitizationHiddenWidgetedTextFieldRoots is null ? 0
                    : 64L + 128L * sanitizationHiddenWidgetedTextFieldRoots.Length
                        + 64L * sanitizationHiddenWidgetedTextFieldRoots.Sum(static root => root.Fields.Length - 1)
                        + 64L * sanitizationHiddenWidgetedTextFieldRoots.Sum(static root => root.Widgets.Length - 1) + 8L)
                + (sanitizationHiddenTextFieldChain is null ? 0 : 64L + 64L * sanitizationHiddenTextFieldChain.Length + 8L)
                + (sanitizationHiddenTextFieldChainRichValueStreams is null ? 0 : 64L + 64L * sanitizationHiddenTextFieldChainRichValueStreams.Length + 8L)
                + (sanitizationHiddenChoiceField is null ? 0 : sanitizationHiddenChoiceRichValueStream is null ? 128 : 192)
                + (sanitizationHiddenChoiceFieldRoots is null ? 0 : 64L + 64L * sanitizationHiddenChoiceFieldRoots.Length + 8L)
                + (sanitizationHiddenChoiceRootRichValueStreams is null ? 0 : 64L + 64L * sanitizationHiddenChoiceRootRichValueStreams.Length + 8L)
                + (sanitizationHiddenButtonField is null ? 0
                    : 128L + (sanitizationHiddenButtonField.Value.Widget is null ? 0 : 64)
                        + (sanitizationHiddenButtonField.Value.Child is null ? 0 : 64))
                + (sanitizationHiddenButtonFieldRoots is null ? 0 : 64L + 64L * sanitizationHiddenButtonFieldRoots.Length + 8L)
                + (sanitizationHiddenWidgetedButtonFieldRoots is null ? 0
                    : 64L + 128L * sanitizationHiddenWidgetedButtonFieldRoots.Length
                        + 64L * sanitizationHiddenWidgetedButtonFieldRoots.Count(static root => root.Child is not null) + 8L)
                + (sanitizationHiddenWidgetedChoiceFieldRoots is null ? 0 : 64L + 128L * sanitizationHiddenWidgetedChoiceFieldRoots.Length + 8L)
                + (sanitizationHiddenMixedFormRoots is null ? 0 : 64L + 64L * sanitizationHiddenMixedFormRoots.Length + 8L)
                + (sanitizationHiddenMixedRichValueStreams is null ? 0 : 64L + 64L * sanitizationHiddenMixedRichValueStreams.Length + 8L));
            long additionalStorage = resultStorage - preservedStorage;
            budget.Storage(additionalStorage, revisionXref); held = checked(held + additionalStorage);
            var resultIdentities = identities.ToArray();
            PdfRedactionSourceIdentity[]? hiddenTextFieldChain = null;
            if (sanitizationHiddenTextFieldChain is { } hiddenTextReferences)
            {
                budget.Work(hiddenTextReferences.Length);
                hiddenTextFieldChain = new PdfRedactionSourceIdentity[hiddenTextReferences.Length];
                for (int i = 0; i < hiddenTextReferences.Length; i++)
                {
                    var reference = hiddenTextReferences[i];
                    hiddenTextFieldChain[i] = new PdfRedactionSourceIdentity(reference.Object, reference.Generation);
                }
            }
            PdfSanitizationRichValueStreamIdentity[]? hiddenTextFieldChainRichValueStreams = null;
            if (sanitizationHiddenTextFieldChainRichValueStreams is { } hiddenTextStreamReferences)
            {
                budget.Work(hiddenTextStreamReferences.Length);
                hiddenTextFieldChainRichValueStreams = new PdfSanitizationRichValueStreamIdentity[hiddenTextStreamReferences.Length];
                for (int i = 0; i < hiddenTextStreamReferences.Length; i++)
                {
                    var (field, stream) = hiddenTextStreamReferences[i];
                    hiddenTextFieldChainRichValueStreams[i] = new PdfSanitizationRichValueStreamIdentity(
                        new PdfRedactionSourceIdentity(field.Object, field.Generation),
                        new PdfRedactionSourceIdentity(stream.Object, stream.Generation));
                }
            }
            PdfRedactionSourceIdentity[]? hiddenChoiceFieldRoots = null;
            if (sanitizationHiddenChoiceFieldRoots is { } hiddenChoiceReferences)
            {
                budget.Work(hiddenChoiceReferences.Length);
                hiddenChoiceFieldRoots = new PdfRedactionSourceIdentity[hiddenChoiceReferences.Length];
                for (int i = 0; i < hiddenChoiceReferences.Length; i++)
                {
                    var reference = hiddenChoiceReferences[i];
                    hiddenChoiceFieldRoots[i] = new PdfRedactionSourceIdentity(reference.Object, reference.Generation);
                }
            }
            PdfSanitizationRichValueStreamIdentity[]? hiddenChoiceRootRichValueStreams = null;
            if (sanitizationHiddenChoiceRootRichValueStreams is { } hiddenChoiceStreamReferences)
            {
                budget.Work(hiddenChoiceStreamReferences.Length);
                hiddenChoiceRootRichValueStreams = new PdfSanitizationRichValueStreamIdentity[hiddenChoiceStreamReferences.Length];
                for (int i = 0; i < hiddenChoiceStreamReferences.Length; i++)
                {
                    var (field, stream) = hiddenChoiceStreamReferences[i];
                    hiddenChoiceRootRichValueStreams[i] = new PdfSanitizationRichValueStreamIdentity(
                        new PdfRedactionSourceIdentity(field.Object, field.Generation),
                        new PdfRedactionSourceIdentity(stream.Object, stream.Generation));
                }
            }
            PdfRedactionSourceIdentity[]? hiddenButtonFieldRoots = null;
            if (sanitizationHiddenButtonFieldRoots is { } hiddenButtonReferences)
            {
                budget.Work(hiddenButtonReferences.Length);
                hiddenButtonFieldRoots = new PdfRedactionSourceIdentity[hiddenButtonReferences.Length];
                for (int i = 0; i < hiddenButtonReferences.Length; i++)
                {
                    var reference = hiddenButtonReferences[i];
                    hiddenButtonFieldRoots[i] = new PdfRedactionSourceIdentity(reference.Object, reference.Generation);
                }
            }
            PdfSanitizationButtonWidgetIdentity[]? hiddenWidgetedButtonRoots = null;
            if (sanitizationHiddenWidgetedButtonFieldRoots is { } hiddenWidgetedReferences)
            {
                budget.Work(hiddenWidgetedReferences.Length);
                hiddenWidgetedButtonRoots = new PdfSanitizationButtonWidgetIdentity[hiddenWidgetedReferences.Length];
                for (int i = 0; i < hiddenWidgetedReferences.Length; i++)
                {
                    var (field, widget, child) = hiddenWidgetedReferences[i];
                    hiddenWidgetedButtonRoots[i] = new PdfSanitizationButtonWidgetIdentity(
                        new PdfRedactionSourceIdentity(field.Object, field.Generation),
                        new PdfRedactionSourceIdentity(widget.Object, widget.Generation),
                        child is { } terminal
                            ? new PdfRedactionSourceIdentity(terminal.Object, terminal.Generation) : null);
                }
            }
            PdfSanitizationTextWidgetRootIdentity[]? hiddenWidgetedTextRoots = null;
            if (sanitizationHiddenWidgetedTextFieldRoots is { } hiddenWidgetedTextReferences)
            {
                budget.Work(hiddenWidgetedTextReferences.Length);
                hiddenWidgetedTextRoots = new PdfSanitizationTextWidgetRootIdentity[hiddenWidgetedTextReferences.Length];
                for (int i = 0; i < hiddenWidgetedTextReferences.Length; i++)
                {
                    var (fields, widgets) = hiddenWidgetedTextReferences[i];
                    budget.Work(fields.Length + widgets.Length);
                    var fieldIdentities = new PdfRedactionSourceIdentity[fields.Length];
                    var widgetIdentities = new PdfRedactionSourceIdentity[widgets.Length];
                    for (int field = 0; field < fields.Length; field++)
                        fieldIdentities[field] = new PdfRedactionSourceIdentity(fields[field].Object, fields[field].Generation);
                    for (int widget = 0; widget < widgets.Length; widget++)
                        widgetIdentities[widget] = new PdfRedactionSourceIdentity(widgets[widget].Object, widgets[widget].Generation);
                    hiddenWidgetedTextRoots[i] = new PdfSanitizationTextWidgetRootIdentity(fieldIdentities, widgetIdentities);
                }
            }
            PdfSanitizationButtonWidgetIdentity[]? hiddenWidgetedChoiceRoots = null;
            if (sanitizationHiddenWidgetedChoiceFieldRoots is { } hiddenWidgetedChoiceReferences)
            {
                budget.Work(hiddenWidgetedChoiceReferences.Length);
                hiddenWidgetedChoiceRoots = new PdfSanitizationButtonWidgetIdentity[hiddenWidgetedChoiceReferences.Length];
                for (int i = 0; i < hiddenWidgetedChoiceReferences.Length; i++)
                {
                    var (field, widget) = hiddenWidgetedChoiceReferences[i];
                    hiddenWidgetedChoiceRoots[i] = new PdfSanitizationButtonWidgetIdentity(
                        new PdfRedactionSourceIdentity(field.Object, field.Generation),
                        new PdfRedactionSourceIdentity(widget.Object, widget.Generation));
                }
            }
            PdfRedactionSourceIdentity[]? hiddenMixedFormRoots = null;
            if (sanitizationHiddenMixedFormRoots is { } hiddenMixedReferences)
            {
                budget.Work(hiddenMixedReferences.Length);
                hiddenMixedFormRoots = new PdfRedactionSourceIdentity[hiddenMixedReferences.Length];
                for (int i = 0; i < hiddenMixedReferences.Length; i++)
                {
                    var reference = hiddenMixedReferences[i];
                    hiddenMixedFormRoots[i] = new PdfRedactionSourceIdentity(reference.Object, reference.Generation);
                }
            }
            PdfSanitizationRichValueStreamIdentity[]? hiddenMixedRichValueStreams = null;
            if (sanitizationHiddenMixedRichValueStreams is { } hiddenMixedStreamReferences)
            {
                budget.Work(hiddenMixedStreamReferences.Length);
                hiddenMixedRichValueStreams = new PdfSanitizationRichValueStreamIdentity[hiddenMixedStreamReferences.Length];
                for (int i = 0; i < hiddenMixedStreamReferences.Length; i++)
                {
                    var (field, stream) = hiddenMixedStreamReferences[i];
                    hiddenMixedRichValueStreams[i] = new PdfSanitizationRichValueStreamIdentity(
                        new PdfRedactionSourceIdentity(field.Object, field.Generation),
                        new PdfRedactionSourceIdentity(stream.Object, stream.Generation));
                }
            }
            var result = new PdfSanitizationSourceSnapshot(resultIdentities, metadataBytes, resultStorage, hasInfo, hasXmp,
                sanitizationPageMetadataOwnerOccurrences, sanitizationPagePieceInfoOwnerOccurrences,
                sanitizationCatalogPieceInfoOwnerOccurrences,
                sanitizationAnnotationMetadataOwnerOccurrences, sanitizationFormFieldMetadataOwnerOccurrences,
                formXmpSnapshot, imageXmpSnapshot, preservedXmp, iccXmpSnapshot, attachments, actions,
                sanitizationHiddenAnnotationOwnerOccurrences, sanitizationHiddenTextAnnotationOwnerOccurrences,
                sanitizationHiddenAnnotationRetainedOccurrences, sanitizationHiddenAnnotationRetainedIdentity,
                sanitizationHiddenAnnotationRemovedIdentity,
                sanitizationHiddenPageText is { } hiddenPageText
                    ? new PdfRedactionSourceIdentity(hiddenPageText.Object, hiddenPageText.Generation) : null,
                sanitizationHiddenPageTextFont is { } hiddenPageTextFont
                    ? new PdfRedactionSourceIdentity(hiddenPageTextFont.Object, hiddenPageTextFont.Generation) : null,
                sanitizationHiddenPageTextDescendantFont is { } hiddenPageTextDescendantFont
                    ? new PdfRedactionSourceIdentity(hiddenPageTextDescendantFont.Object, hiddenPageTextDescendantFont.Generation) : null,
                sanitizationHiddenPageTextFontClosure is { } hiddenPageTextFontClosure
                    ? hiddenPageTextFontClosure.Select(owner => new PdfRedactionSourceIdentity(owner.Object, owner.Generation)).ToArray() : null,
                sanitizationHiddenPageTextContentsArray is { } hiddenPageTextContentsArray
                    ? new PdfRedactionSourceIdentity(hiddenPageTextContentsArray.Object, hiddenPageTextContentsArray.Generation) : null,
                sanitizationHiddenPageTextCompanion is { } hiddenPageTextCompanion
                    ? new PdfRedactionSourceIdentity(hiddenPageTextCompanion.Object, hiddenPageTextCompanion.Generation) : null,
                sanitizationHiddenPageVectorContent is { } hiddenPageVectorContent
                    ? new PdfRedactionSourceIdentity(hiddenPageVectorContent.Content.Object, hiddenPageVectorContent.Content.Generation) : null,
                sanitizationHiddenPageVectorContent is { } hiddenPageVectorGraphicsState
                    ? new PdfRedactionSourceIdentity(hiddenPageVectorGraphicsState.GraphicsState.Object, hiddenPageVectorGraphicsState.GraphicsState.Generation) : null,
                sanitizationOffPageVectorContent is { } offPageVectorContent
                    ? new PdfRedactionSourceIdentity(offPageVectorContent.Content.Object, offPageVectorContent.Content.Generation) : null,
                sanitizationOffPageVectorContent is { Companion: { } offPageVectorCompanion }
                    ? new PdfRedactionSourceIdentity(offPageVectorCompanion.Object, offPageVectorCompanion.Generation) : null,
                sanitizationOffPageVectorContent is { ContentsArray: { } offPageVectorArray }
                    ? new PdfRedactionSourceIdentity(offPageVectorArray.Object, offPageVectorArray.Generation) : null,
                sanitizationHiddenOptionalForm is { } hiddenOptionalFormContent
                    ? new PdfRedactionSourceIdentity(hiddenOptionalFormContent.Content.Object, hiddenOptionalFormContent.Content.Generation) : null,
                sanitizationHiddenOptionalForm is { } hiddenOptionalFormObject
                    ? new PdfRedactionSourceIdentity(hiddenOptionalFormObject.Form.Object, hiddenOptionalFormObject.Form.Generation) : null,
                sanitizationHiddenOptionalForm is { } hiddenOptionalFormArrayIdentity
                    && hiddenOptionalFormArrayIdentity.ContentsArray is { } hiddenOptionalFormContentsArray
                    ? new PdfRedactionSourceIdentity(hiddenOptionalFormContentsArray.Object, hiddenOptionalFormContentsArray.Generation) : null,
                sanitizationHiddenOptionalForm is { } hiddenOptionalFormCompanionIdentity
                    && hiddenOptionalFormCompanionIdentity.Companion is { } hiddenOptionalFormCompanion
                    ? new PdfRedactionSourceIdentity(hiddenOptionalFormCompanion.Object, hiddenOptionalFormCompanion.Generation) : null,
                sanitizationHiddenOptionalImage is { } hiddenOptionalImageContent
                    ? new PdfRedactionSourceIdentity(hiddenOptionalImageContent.Content.Object, hiddenOptionalImageContent.Content.Generation) : null,
                sanitizationHiddenOptionalImage is { } hiddenOptionalImageObject
                    ? new PdfRedactionSourceIdentity(hiddenOptionalImageObject.Image.Object, hiddenOptionalImageObject.Image.Generation) : null,
                sanitizationTransparentImage is { } transparentImageContent
                    ? new PdfRedactionSourceIdentity(transparentImageContent.Content.Object, transparentImageContent.Content.Generation) : null,
                sanitizationTransparentImage is { } transparentImageObject
                    ? new PdfRedactionSourceIdentity(transparentImageObject.Image.Object, transparentImageObject.Image.Generation) : null,
                sanitizationTransparentImage is { Mask: { } transparentImageMask }
                    ? new PdfRedactionSourceIdentity(transparentImageMask.Object, transparentImageMask.Generation) : null,
                sanitizationHiddenTextField is { } hiddenField
                    ? new PdfRedactionSourceIdentity(hiddenField.Field.Object, hiddenField.Field.Generation) : null,
                sanitizationHiddenTextField is { Widget: { } hiddenTextWidgetIdentity }
                    ? new PdfRedactionSourceIdentity(hiddenTextWidgetIdentity.Object, hiddenTextWidgetIdentity.Generation) : null,
                sanitizationHiddenTextField is { SecondWidget: { } hiddenTextSecondWidgetIdentity }
                    ? new PdfRedactionSourceIdentity(hiddenTextSecondWidgetIdentity.Object, hiddenTextSecondWidgetIdentity.Generation) : null,
                sanitizationHiddenTextField is { Child: { } hiddenTextChildIdentity }
                    ? new PdfRedactionSourceIdentity(hiddenTextChildIdentity.Object, hiddenTextChildIdentity.Generation) : null,
                sanitizationHiddenTextField is { Grandchild: { } hiddenTextGrandchildIdentity }
                    ? new PdfRedactionSourceIdentity(hiddenTextGrandchildIdentity.Object, hiddenTextGrandchildIdentity.Generation) : null,
                hiddenWidgetedTextRoots,
                sanitizationHiddenChoiceField is { } hiddenChoiceField
                    ? new PdfRedactionSourceIdentity(hiddenChoiceField.Field.Object, hiddenChoiceField.Field.Generation) : null,
                sanitizationHiddenChoiceField is { Widget: { } hiddenChoiceWidget }
                    ? new PdfRedactionSourceIdentity(hiddenChoiceWidget.Object, hiddenChoiceWidget.Generation) : null,
                sanitizationHiddenChoiceRichValueStream is { } hiddenChoiceRichValueStream
                    ? new PdfRedactionSourceIdentity(hiddenChoiceRichValueStream.Object, hiddenChoiceRichValueStream.Generation) : null,
                hiddenChoiceFieldRoots,
                hiddenChoiceRootRichValueStreams,
                sanitizationHiddenButtonField is { } hiddenButtonField
                    ? new PdfRedactionSourceIdentity(hiddenButtonField.Field.Object, hiddenButtonField.Field.Generation) : null,
                sanitizationHiddenButtonField is { Widget: { } hiddenButtonWidget }
                    ? new PdfRedactionSourceIdentity(hiddenButtonWidget.Object, hiddenButtonWidget.Generation) : null,
                sanitizationHiddenButtonField is { Child: { } hiddenButtonChild }
                    ? new PdfRedactionSourceIdentity(hiddenButtonChild.Object, hiddenButtonChild.Generation) : null,
                hiddenButtonFieldRoots,
                hiddenWidgetedButtonRoots,
                hiddenWidgetedChoiceRoots,
                hiddenTextFieldChain, hiddenTextFieldChainRichValueStreams, sanitizationHiddenTextFieldTerminalCount,
                hiddenMixedFormRoots, hiddenMixedRichValueStreams, sanitizationHiddenMixedTextTerminalCount,
                sanitizationHiddenMixedChoiceRootCount, sanitizationHiddenMixedButtonRootCount);
            preservedXmp = null;
            return result;
        }
        finally
        {
            catalog = null;
            if (preservedXmp is not null) ClearOwnedPlaintext(preservedXmp);
            identities.Clear(); seen.Clear(); seenInfo.Clear(); pending.Clear();
            pageMetadataRoots?.Clear();
            annotationMetadataRoots?.Clear();
            formFieldMetadataRoots?.Clear();
            if (formXmpRootsStorage != 0) budget.ReleaseStorage(formXmpRootsStorage);
            if (imageXmpRootsStorage != 0) budget.ReleaseStorage(imageXmpRootsStorage);
            if (iccXmpRootsStorage != 0) budget.ReleaseStorage(iccXmpRootsStorage);
            sanitizationAnnotationMetadataReferences?.Clear();
            sanitizationAnnotationMetadataReferences = null;
            if (sanitizationAnnotationMetadataStorage != 0) budget.ReleaseStorage(sanitizationAnnotationMetadataStorage);
            sanitizationAnnotationMetadataStorage = 0;
            sanitizationAnnotationMetadataOwnerOccurrences = 0;
            sanitizationWidgetXmpMetadataOwners?.Clear();
            sanitizationWidgetXmpMetadataOwners = null;
            if (sanitizationWidgetXmpStorage != 0) budget.ReleaseStorage(sanitizationWidgetXmpStorage);
            sanitizationWidgetXmpStorage = 0;
            sanitizationFormFieldMetadataReferences?.Clear();
            sanitizationFormFieldMetadataReferences = null;
            if (sanitizationFormFieldMetadataStorage != 0) budget.ReleaseStorage(sanitizationFormFieldMetadataStorage);
            sanitizationFormFieldMetadataStorage = 0;
            sanitizationFormFieldMetadataOwnerOccurrences = 0;
            sanitizationFormXmp = null;
            if (sanitizationFormXmpStorage != 0) budget.ReleaseStorage(sanitizationFormXmpStorage);
            sanitizationFormXmpStorage = 0;
            sanitizationImageXmp = null;
            if (sanitizationImageXmpStorage != 0) budget.ReleaseStorage(sanitizationImageXmpStorage);
            sanitizationImageXmpStorage = 0;
            sanitizationIccXmp = null;
            if (sanitizationIccXmpStorage != 0) budget.ReleaseStorage(sanitizationIccXmpStorage);
            sanitizationIccXmpStorage = 0;
            sanitizationPageMetadataReferences?.Clear();
            sanitizationPageMetadataReferences = null;
            if (sanitizationPageMetadataStorage != 0) budget.ReleaseStorage(sanitizationPageMetadataStorage);
            sanitizationPageMetadataStorage = 0;
            sanitizationPageMetadataOwnerOccurrences = 0;
            budget.ReleaseStorage(held);
        }

        void AddValue(Value value, int depth, bool countInfoText)
        {
            if (value is not Reference and not Dictionary and not Array) return;
            if (pending.Count + identities.Count >= maximumReferences)
                throw budget.Limit("MaxReferences", revisionXref);
            budget.Storage(64, revisionXref); held = checked(held + 64);
            pending.Add((value, depth, countInfoText));
        }

        async ValueTask<(Value? Value, long Length, bool Stream)> AddReference(Reference reference, int depth,
            bool countInfoText, bool xmpRoot = false)
        {
            budget.Work(1);
            if (depth > maximumDepth) throw budget.Limit("MaxReferenceTraversalDepth", revisionXref);
            var identity = (reference.Object, reference.Generation);
            bool newIdentity = !seen.Contains(identity);
            bool newInfoPath = countInfoText && !seenInfo.Contains(identity);
            if (!newIdentity && !newInfoPath && !xmpRoot) return (null, 0, false);
            if (newIdentity && identities.Count >= maximumReferences) throw budget.Limit("MaxReferences", revisionXref);
            if (newIdentity)
            {
                budget.Storage(64, revisionXref); held = checked(held + 64);
                if (seen.Add(identity))
                {
                    budget.Storage(64, revisionXref); held = checked(held + 64);
                    identities.Add(new(reference.Object, reference.Generation));
                }
            }
            if (newInfoPath)
            {
                budget.Storage(64, revisionXref); held = checked(held + 64);
                seenInfo.Add(identity);
            }
            var header = asynchronous
                ? await ReadImportObjectAsync(reference).ConfigureAwait(false)
                : ReadImportObject(reference);
            var value = await RevisionResolve(reference, depth, asynchronous).ConfigureAwait(false);
            if (header.Stream && (countInfoText && identity != metadataIdentity || xmpRoot))
            {
                metadataBytes = checked(metadataBytes + header.Length);
                if (metadataBytes > maximumMetadataBytes) throw budget.Limit("MaxMetadataBytes", revisionXref);
            }
            if (newIdentity || newInfoPath)
            {
                budget.Storage(64, revisionXref); held = checked(held + 64);
                pending.Add((value, depth + 1, countInfoText));
            }
            return (value, header.Length, header.Stream);
        }
    }

    internal async ValueTask<byte[]?> InspectXmpMetadata(bool asynchronous)
    {
        budget.Storage(1024);
        Dictionary? catalog = null;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            return asynchronous ? await ReadSourceXmpMetadataAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceXmpMetadata(catalog, revisionXref);
        }
        finally { catalog = null; budget.ReleaseStorage(1024); }
    }

    private void ValidateSourceCatalogXmp(Dictionary catalog, long origin)
    {
        if (!TryGet(catalog, "Metadata", out var metadata) || metadata is Null) return;
        byte[]? packet = null;
        try { packet = ReadSourceXmpMetadata(catalog, origin); }
        finally { var storage = packet is null ? 0 : ImageCodecArrayStorage(packet.Length); ClearOwnedPlaintext(packet); packet = null; budget.ReleaseStorage(storage); }
    }

    private async ValueTask ValidateSourceCatalogXmpAsync(Dictionary catalog, long origin)
    {
        if (!TryGet(catalog, "Metadata", out var metadata) || metadata is Null) return;
        budget.Storage(512, origin); byte[]? packet = null;
        try { packet = await ReadSourceXmpMetadataAsync(catalog, origin).ConfigureAwait(false); }
        finally
        {
            var storage = packet is null ? 0 : ImageCodecArrayStorage(packet.Length); ClearOwnedPlaintext(packet); packet = null; catalog = null!;
            budget.ReleaseStorage(storage + 512);
        }
    }
}
