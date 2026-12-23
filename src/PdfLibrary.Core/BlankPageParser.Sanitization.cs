namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool sanitizationMetadataSelected;
    private bool sanitizationAttachmentsSelected;
    private bool sanitizationActionsSelected;
    private bool sanitizationHiddenContentSelected;
    private int sanitizationHiddenAnnotationOwnerOccurrences;
    private int sanitizationHiddenTextAnnotationOwnerOccurrences;
    private int sanitizationHiddenAnnotationRetainedOccurrences;
    private PdfRedactionSourceIdentity? sanitizationHiddenAnnotationRetainedIdentity;
    private PdfRedactionSourceIdentity? sanitizationHiddenAnnotationRemovedIdentity;
    private bool sanitizationAttachmentPassThrough;
    private int sanitizationOpenActionOwnerOccurrences;
    private int sanitizationJavaScriptNameTreeOwnerOccurrences;
    private int sanitizationCatalogAdditionalActionOwnerOccurrences;
    private int sanitizationPageAdditionalActionOwnerOccurrences;
    private int sanitizationPagePieceInfoOwnerOccurrences;
    private long sanitizationPagePieceInfoBytes;
    private int sanitizationCatalogPieceInfoOwnerOccurrences;
    private long sanitizationCatalogPieceInfoBytes;
    private int sanitizationPageTreeAdditionalActionOwnerOccurrences;
    private int sanitizationOutlineAdditionalActionOwnerOccurrences;
    private int sanitizationOutlinePrimaryActionOwnerOccurrences;
    private int sanitizationAnnotationAdditionalActionOwnerOccurrences;
    private List<Reference>? sanitizationFormFieldMetadataReferences;
    private long sanitizationFormFieldMetadataStorage;
    private int sanitizationFormFieldMetadataOwnerOccurrences;
    private (Reference Form, Reference Metadata, Reference PageContent)? sanitizationFormXmp;
    private long sanitizationFormXmpStorage;
    private (Reference Image, Reference Metadata, Reference PageContent)? sanitizationImageXmp;
    private long sanitizationImageXmpStorage;
    private (Reference Profile, Reference Metadata, Reference PageContent, int Components)? sanitizationIccXmp;
    private long sanitizationIccXmpStorage;
    private Reference? sanitizationHiddenPageText;
    private Reference? sanitizationHiddenPageTextFont;
    private Reference? sanitizationHiddenPageTextDescendantFont;
    private Reference[]? sanitizationHiddenPageTextFontClosure;
    private Reference? sanitizationHiddenPageTextCompanion;
    private Reference? sanitizationHiddenPageTextContentsArray;
    private long sanitizationHiddenPageTextStorage;
    private (Reference Content, Reference GraphicsState)? sanitizationHiddenPageVectorContent;
    private (Reference Content, Reference? Companion, Reference? ContentsArray)? sanitizationOffPageVectorContent;
    private long sanitizationOffPageVectorContentStorage;
    private (Reference Content, Reference Form, Reference? ContentsArray, Reference? Companion)? sanitizationHiddenOptionalForm;
    private long sanitizationHiddenOptionalFormStorage;
    private (Reference Content, Reference Image)? sanitizationHiddenOptionalImage;
    private long sanitizationHiddenOptionalImageStorage;
    private (Reference Content, Reference Image, Reference? Mask)? sanitizationTransparentImage;
    private long sanitizationTransparentImageStorage;
    private (Reference Field, Reference? Widget, Reference? Child, Reference? Grandchild, Reference? SecondWidget)? sanitizationHiddenTextField;
    private long sanitizationHiddenTextFieldStorage;
    private (Reference[] Fields, Reference[] Widgets)[]? sanitizationHiddenWidgetedTextFieldRoots;
    private long sanitizationHiddenWidgetedTextFieldRootsStorage;
    private Reference[]? sanitizationHiddenTextFieldChain;
    private (Reference Field, Reference Stream)[]? sanitizationHiddenTextFieldChainRichValueStreams;
    private long sanitizationHiddenTextFieldChainRichValueStreamsStorage;
    private int sanitizationHiddenTextFieldTerminalCount;
    private long sanitizationHiddenTextFieldChainStorage;
    private (Reference Field, Reference? Widget)? sanitizationHiddenChoiceField;
    private long sanitizationHiddenChoiceFieldStorage;
    private Reference? sanitizationHiddenChoiceRichValueStream;
    private Reference[]? sanitizationHiddenChoiceFieldRoots;
    private long sanitizationHiddenChoiceFieldRootsStorage;
    private (Reference Field, Reference Stream)[]? sanitizationHiddenChoiceRootRichValueStreams;
    private long sanitizationHiddenChoiceRootRichValueStreamsStorage;
    private (Reference Field, Reference? Widget, Reference? Child)? sanitizationHiddenButtonField;
    private long sanitizationHiddenButtonFieldStorage;
    private Reference[]? sanitizationHiddenButtonFieldRoots;
    private long sanitizationHiddenButtonFieldRootsStorage;
    private (Reference Field, Reference Widget, Reference? Child)[]? sanitizationHiddenWidgetedButtonFieldRoots;
    private long sanitizationHiddenWidgetedButtonFieldRootsStorage;
    private (Reference Field, Reference Widget)[]? sanitizationHiddenWidgetedChoiceFieldRoots;
    private long sanitizationHiddenWidgetedChoiceFieldRootsStorage;
    private Reference[]? sanitizationHiddenMixedFormRoots;
    private (Reference Field, Reference Stream)[]? sanitizationHiddenMixedRichValueStreams;
    private long sanitizationHiddenMixedRichValueStreamsStorage;
    private int sanitizationHiddenMixedTextTerminalCount;
    private int sanitizationHiddenMixedChoiceRootCount;
    private int sanitizationHiddenMixedButtonRootCount;
    private long sanitizationHiddenMixedFormRootsStorage;
    private int sanitizationLinkPrimaryActionOwnerOccurrences;
    private int sanitizationShapePrimaryActionOwnerOccurrences;
    private int sanitizationTextPrimaryActionOwnerOccurrences;
    private int sanitizationFreeTextPrimaryActionOwnerOccurrences;
    private int sanitizationCaretPrimaryActionOwnerOccurrences;
    private int sanitizationTextMarkupPrimaryActionOwnerOccurrences;
    private int sanitizationRedactPrimaryActionOwnerOccurrences;
    private int sanitizationDrawnAnnotationPrimaryActionOwnerOccurrences;
    private int sanitizationFieldAdditionalActionOwnerOccurrences;
    private int sanitizationFieldPrimaryActionOwnerOccurrences;
    private int sanitizationWidgetPrimaryActionOwnerOccurrences;
    private PdfSanitizationAttachmentSnapshot? sanitizationAttachments;
    private List<Reference>? sanitizationPageAfArrayReferences;
    private List<Reference>? sanitizationPageAfFileReferences;
    private Reference[]? sanitizationWidgetedTextFieldAfFileReferences;
    private long sanitizationWidgetedTextFieldAfFileStorage;
    private int sanitizationWidgetedTextFieldAfOwnerOccurrences;
    private PdfSanitizationTextFieldAssociatedFileIdentity? sanitizationWidgetedTextFieldAfRetainedIdentity;
    private Reference[]? sanitizationWidgetedChoiceAppearanceReferences;
    private long sanitizationWidgetedChoiceAppearanceStorage;
    private List<Reference>? sanitizationFileAttachmentAnnotations;
    private List<Reference>? sanitizationFileAttachmentFiles;
    private long sanitizationPageAfStorage;
    private int sanitizationPageAfOwnerOccurrences;
    private int sanitizationPageAfOwnerSlots;
    private int sanitizationNonLeafPageAfOwnerOccurrences;
    private int sanitizationFileAttachmentOwnerOccurrences;
    private int sanitizationFileAttachmentPrimaryActionOwnerOccurrences;
    private int sanitizationPopupPrimaryActionOwnerOccurrences;
    private bool sanitizationHasNonAttachmentAnnotations;
    private int sanitizationFileAttachmentAnnotationNodes;
    private int sanitizationNonemptyAnnotationArrayOccurrences;

    internal void ConfigureSanitization(bool removeDocumentMetadata, bool removeAttachmentsAndPortfolio,
        bool removeActionsAndScripts = false, bool removeHiddenContent = false)
    {
        sanitizationMetadataSelected = removeDocumentMetadata;
        sanitizationAttachmentsSelected = removeAttachmentsAndPortfolio;
        sanitizationActionsSelected = removeActionsAndScripts;
        sanitizationHiddenContentSelected = removeHiddenContent;
        sanitizationAttachmentPassThrough = !removeAttachmentsAndPortfolio
            && (removeDocumentMetadata || removeActionsAndScripts);
    }

    internal void ClearSanitizationState()
    {
        if (sanitizationAttachments is { } snapshot)
        {
            System.Array.Clear(snapshot.Identities);
            if (snapshot.RetainedTextField is { } retained)
            {
                System.Array.Clear(retained.Fields); System.Array.Clear(retained.Widgets);
                if (retained.Appearances is { } appearances) System.Array.Clear(appearances);
                if (retained.OwnerRoots is { } ownerRoots) System.Array.Clear(ownerRoots);
                if (retained.OwnerFileCounts is { } ownerFileCounts) System.Array.Clear(ownerFileCounts);
            }
        }
        sanitizationAttachments = null;
        sanitizationPageAfArrayReferences?.Clear();
        sanitizationPageAfArrayReferences = null;
        sanitizationPageAfFileReferences?.Clear();
        sanitizationPageAfFileReferences = null;
        if (sanitizationWidgetedTextFieldAfFileReferences is { } fieldFiles)
            System.Array.Clear(fieldFiles);
        sanitizationWidgetedTextFieldAfFileReferences = null;
        if (sanitizationWidgetedTextFieldAfFileStorage != 0) budget.ReleaseStorage(sanitizationWidgetedTextFieldAfFileStorage);
        sanitizationWidgetedTextFieldAfFileStorage = 0;
        sanitizationWidgetedTextFieldAfOwnerOccurrences = 0;
        if (sanitizationWidgetedTextFieldAfRetainedIdentity is { } retainedTextField)
        {
            System.Array.Clear(retainedTextField.Fields);
            System.Array.Clear(retainedTextField.Widgets);
            if (retainedTextField.Owners is { } owners) System.Array.Clear(owners);
            if (retainedTextField.Appearances is { } appearances) System.Array.Clear(appearances);
            if (retainedTextField.OwnerRoots is { } ownerRoots) System.Array.Clear(ownerRoots);
            if (retainedTextField.OwnerFileCounts is { } ownerFileCounts) System.Array.Clear(ownerFileCounts);
            budget.ReleaseStorage(retainedTextField.Storage);
        }
        sanitizationWidgetedTextFieldAfRetainedIdentity = null;
        if (sanitizationWidgetedChoiceAppearanceReferences is { } choiceAppearances)
            System.Array.Clear(choiceAppearances);
        sanitizationWidgetedChoiceAppearanceReferences = null;
        if (sanitizationWidgetedChoiceAppearanceStorage != 0)
            budget.ReleaseStorage(sanitizationWidgetedChoiceAppearanceStorage);
        sanitizationWidgetedChoiceAppearanceStorage = 0;
        sanitizationFileAttachmentAnnotations?.Clear();
        sanitizationFileAttachmentAnnotations = null;
        sanitizationFileAttachmentFiles?.Clear();
        sanitizationFileAttachmentFiles = null;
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
        sanitizationHiddenPageText = null;
        sanitizationHiddenPageTextFont = null;
        sanitizationHiddenPageTextDescendantFont = null;
        sanitizationHiddenPageTextFontClosure = null;
        sanitizationHiddenPageTextCompanion = null;
        sanitizationHiddenPageTextContentsArray = null;
        if (sanitizationHiddenPageTextStorage != 0) budget.ReleaseStorage(sanitizationHiddenPageTextStorage);
        sanitizationHiddenPageTextStorage = 0;
        sanitizationHiddenPageVectorContent = null;
        sanitizationOffPageVectorContent = null;
        if (sanitizationOffPageVectorContentStorage != 0) budget.ReleaseStorage(sanitizationOffPageVectorContentStorage);
        sanitizationOffPageVectorContentStorage = 0;
        sanitizationHiddenOptionalForm = null;
        if (sanitizationHiddenOptionalFormStorage != 0) budget.ReleaseStorage(sanitizationHiddenOptionalFormStorage);
        sanitizationHiddenOptionalFormStorage = 0;
        sanitizationHiddenOptionalImage = null;
        if (sanitizationHiddenOptionalImageStorage != 0) budget.ReleaseStorage(sanitizationHiddenOptionalImageStorage);
        sanitizationHiddenOptionalImageStorage = 0;
        sanitizationTransparentImage = null;
        if (sanitizationTransparentImageStorage != 0) budget.ReleaseStorage(sanitizationTransparentImageStorage);
        sanitizationTransparentImageStorage = 0;
        sanitizationHiddenTextField = null;
        if (sanitizationHiddenTextFieldStorage != 0) budget.ReleaseStorage(sanitizationHiddenTextFieldStorage);
        sanitizationHiddenTextFieldStorage = 0;
        sanitizationHiddenWidgetedTextFieldRoots = null;
        if (sanitizationHiddenWidgetedTextFieldRootsStorage != 0) budget.ReleaseStorage(sanitizationHiddenWidgetedTextFieldRootsStorage);
        sanitizationHiddenWidgetedTextFieldRootsStorage = 0;
        sanitizationHiddenTextFieldChain = null;
        sanitizationHiddenTextFieldChainRichValueStreams = null;
        if (sanitizationHiddenTextFieldChainRichValueStreamsStorage != 0) budget.ReleaseStorage(sanitizationHiddenTextFieldChainRichValueStreamsStorage);
        sanitizationHiddenTextFieldChainRichValueStreamsStorage = 0;
        sanitizationHiddenTextFieldTerminalCount = 0;
        if (sanitizationHiddenTextFieldChainStorage != 0) budget.ReleaseStorage(sanitizationHiddenTextFieldChainStorage);
        sanitizationHiddenTextFieldChainStorage = 0;
        sanitizationHiddenChoiceField = null;
        sanitizationHiddenChoiceRichValueStream = null;
        if (sanitizationHiddenChoiceFieldStorage != 0) budget.ReleaseStorage(sanitizationHiddenChoiceFieldStorage);
        sanitizationHiddenChoiceFieldStorage = 0;
        sanitizationHiddenChoiceFieldRoots = null;
        if (sanitizationHiddenChoiceFieldRootsStorage != 0) budget.ReleaseStorage(sanitizationHiddenChoiceFieldRootsStorage);
        sanitizationHiddenChoiceFieldRootsStorage = 0;
        sanitizationHiddenChoiceRootRichValueStreams = null;
        if (sanitizationHiddenChoiceRootRichValueStreamsStorage != 0) budget.ReleaseStorage(sanitizationHiddenChoiceRootRichValueStreamsStorage);
        sanitizationHiddenChoiceRootRichValueStreamsStorage = 0;
        sanitizationHiddenButtonField = null;
        if (sanitizationHiddenButtonFieldStorage != 0) budget.ReleaseStorage(sanitizationHiddenButtonFieldStorage);
        sanitizationHiddenButtonFieldStorage = 0;
        sanitizationHiddenButtonFieldRoots = null;
        if (sanitizationHiddenButtonFieldRootsStorage != 0) budget.ReleaseStorage(sanitizationHiddenButtonFieldRootsStorage);
        sanitizationHiddenButtonFieldRootsStorage = 0;
        sanitizationHiddenWidgetedButtonFieldRoots = null;
        if (sanitizationHiddenWidgetedButtonFieldRootsStorage != 0) budget.ReleaseStorage(sanitizationHiddenWidgetedButtonFieldRootsStorage);
        sanitizationHiddenWidgetedButtonFieldRootsStorage = 0;
        sanitizationHiddenWidgetedChoiceFieldRoots = null;
        if (sanitizationHiddenWidgetedChoiceFieldRootsStorage != 0) budget.ReleaseStorage(sanitizationHiddenWidgetedChoiceFieldRootsStorage);
        sanitizationHiddenWidgetedChoiceFieldRootsStorage = 0;
        sanitizationHiddenMixedFormRoots = null;
        sanitizationHiddenMixedRichValueStreams = null;
        if (sanitizationHiddenMixedRichValueStreamsStorage != 0) budget.ReleaseStorage(sanitizationHiddenMixedRichValueStreamsStorage);
        sanitizationHiddenMixedRichValueStreamsStorage = 0;
        sanitizationHiddenMixedTextTerminalCount = 0;
        sanitizationHiddenMixedChoiceRootCount = 0;
        sanitizationHiddenMixedButtonRootCount = 0;
        if (sanitizationHiddenMixedFormRootsStorage != 0) budget.ReleaseStorage(sanitizationHiddenMixedFormRootsStorage);
        sanitizationHiddenMixedFormRootsStorage = 0;
        if (sanitizationPageAfStorage != 0) budget.ReleaseStorage(sanitizationPageAfStorage);
        sanitizationPageAfStorage = 0;
        sanitizationPageAfOwnerOccurrences = 0;
        sanitizationPageAfOwnerSlots = 0;
        sanitizationNonLeafPageAfOwnerOccurrences = 0;
        sanitizationFileAttachmentOwnerOccurrences = 0;
        sanitizationFileAttachmentPrimaryActionOwnerOccurrences = 0;
        sanitizationPopupPrimaryActionOwnerOccurrences = 0;
        sanitizationHasNonAttachmentAnnotations = false;
        sanitizationFileAttachmentAnnotationNodes = 0;
        sanitizationNonemptyAnnotationArrayOccurrences = 0;
        sanitizationMetadataSelected = sanitizationAttachmentsSelected = false;
        sanitizationAttachmentPassThrough = false;
        sanitizationActionsSelected = false;
        sanitizationHiddenContentSelected = false;
        sanitizationHiddenAnnotationOwnerOccurrences = 0;
        sanitizationHiddenTextAnnotationOwnerOccurrences = 0;
        sanitizationHiddenAnnotationRetainedOccurrences = 0;
        sanitizationHiddenAnnotationRetainedIdentity = sanitizationHiddenAnnotationRemovedIdentity = null;
        sanitizationOpenActionOwnerOccurrences = 0;
        sanitizationJavaScriptNameTreeOwnerOccurrences = 0;
        sanitizationCatalogAdditionalActionOwnerOccurrences = 0;
        sanitizationPageAdditionalActionOwnerOccurrences = 0;
        sanitizationPagePieceInfoOwnerOccurrences = 0;
        sanitizationPagePieceInfoBytes = 0;
        sanitizationCatalogPieceInfoOwnerOccurrences = 0;
        sanitizationCatalogPieceInfoBytes = 0;
        sanitizationPageTreeAdditionalActionOwnerOccurrences = 0;
        sanitizationOutlineAdditionalActionOwnerOccurrences = 0;
        sanitizationOutlinePrimaryActionOwnerOccurrences = 0;
        sanitizationAnnotationAdditionalActionOwnerOccurrences = 0;
        sanitizationLinkPrimaryActionOwnerOccurrences = 0;
        sanitizationShapePrimaryActionOwnerOccurrences = 0;
        sanitizationTextPrimaryActionOwnerOccurrences = 0;
        sanitizationFreeTextPrimaryActionOwnerOccurrences = 0;
        sanitizationCaretPrimaryActionOwnerOccurrences = 0;
        sanitizationTextMarkupPrimaryActionOwnerOccurrences = 0;
        sanitizationRedactPrimaryActionOwnerOccurrences = 0;
        sanitizationDrawnAnnotationPrimaryActionOwnerOccurrences = 0;
        sanitizationFieldAdditionalActionOwnerOccurrences = 0;
        sanitizationFieldPrimaryActionOwnerOccurrences = 0;
        sanitizationWidgetPrimaryActionOwnerOccurrences = 0;
    }

    private void CaptureSanitizationHiddenTextField(Reference field, Reference? widget, long origin,
        Reference? child = null, Reference? grandchild = null, Reference? secondWidget = null)
    {
        if (sanitizationHiddenTextField is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = (child is null ? 128 : grandchild is null ? 192 : 256) + (secondWidget is null ? 0 : 64);
        budget.Storage(storage, origin);
        sanitizationHiddenTextField = (field, widget, child, grandchild, secondWidget);
        sanitizationHiddenTextFieldStorage = storage;
    }

    private void CaptureSanitizationHiddenWidgetedTextFieldRoots(List<FormNode[]> paths, long origin)
    {
        if (paths.Count < 1 || paths.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenWidgetedTextFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long fieldCount = 0;
        long widgetCount = 0;
        foreach (var path in paths)
        {
            if (path.Length < 1 || path.Length > budget.Limits.MaxFormDepth || path[^1].Widgets.Count < 1)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
            fieldCount = checked(fieldCount + path.Length);
            widgetCount = checked(widgetCount + path[^1].Widgets.Count);
        }
        long storage = checked(64L + 64L * paths.Count + 64L * (fieldCount + widgetCount));
        budget.Storage(storage, origin);
        try
        {
            var roots = new (Reference[] Fields, Reference[] Widgets)[paths.Count];
            for (int i = 0; i < paths.Count; i++)
            {
                budget.Work(1, origin);
                var path = paths[i];
                var widgets = new Reference[path[^1].Widgets.Count];
                for (int widget = 0; widget < widgets.Length; widget++)
                {
                    budget.Work(1, origin);
                    widgets[widget] = path[^1].Widgets[widget].Reference;
                }
                var fields = new Reference[path.Length];
                for (int field = 0; field < fields.Length; field++)
                {
                    budget.Work(1, origin);
                    fields[field] = path[field].Reference;
                }
                roots[i] = (fields, widgets);
            }
            sanitizationHiddenWidgetedTextFieldRoots = roots;
            sanitizationHiddenWidgetedTextFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationWidgetedTextRichValueStreams(List<FormNode> nodes, long origin)
    {
        int streamCount = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            budget.Work(1, origin);
            if (nodes[i].SanitizationHiddenRichValueStream is not null) streamCount++;
        }
        if (streamCount == 0) return;
        if (sanitizationHiddenTextFieldChainRichValueStreams is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = checked(64L + 64L * streamCount + 8L);
        budget.Storage(storage, origin);
        try
        {
            var streams = new (Reference Field, Reference Stream)[streamCount];
            int streamIndex = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                if (nodes[i].SanitizationHiddenRichValueStream is { } stream)
                    streams[streamIndex++] = (nodes[i].Reference, stream);
            }
            sanitizationHiddenTextFieldChainRichValueStreams = streams;
            sanitizationHiddenTextFieldChainRichValueStreamsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationMixedWidgetedTextFieldRoots(
        List<(Reference[] Fields, Reference[] Widgets)> roots, long origin)
    {
        if (roots.Count < 1 || roots.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenWidgetedTextFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long fieldIdentityCount = 0;
        foreach (var root in roots) fieldIdentityCount = checked(fieldIdentityCount + root.Fields.Length);
        long widgetIdentityCount = 0;
        foreach (var root in roots) widgetIdentityCount = checked(widgetIdentityCount + root.Widgets.Length);
        long storage = checked(64L + 64L * roots.Count + 64L * (fieldIdentityCount + widgetIdentityCount));
        budget.Storage(storage, origin);
        try
        {
            var captured = new (Reference[] Fields, Reference[] Widgets)[roots.Count];
            for (int i = 0; i < roots.Count; i++)
            {
                budget.Work(1, origin);
                if (roots[i].Fields.Length < 1 || roots[i].Fields.Length > budget.Limits.MaxFormFields || roots[i].Widgets.Length < 1)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                captured[i] = (roots[i].Fields.ToArray(), roots[i].Widgets.ToArray());
            }
            sanitizationHiddenWidgetedTextFieldRoots = captured;
            sanitizationHiddenWidgetedTextFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationHiddenTextFieldChain(List<FormNode> nodes, int terminalCount, long origin)
    {
        if (nodes.Count < 2 || sanitizationHiddenTextField is not null
            || terminalCount < 1 || terminalCount > nodes.Count
            || nodes.Count > budget.Limits.MaxFormFields)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = checked(64L + 64L * (nodes.Count - 1));
        budget.Storage(storage, origin);
        long streamStorage = 0;
        try
        {
            var descendants = new Reference[nodes.Count - 1];
            for (int i = 1; i < nodes.Count; i++)
            {
                budget.Work(1);
                descendants[i - 1] = nodes[i].Reference;
            }
            int streamCount = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                if (nodes[i].SanitizationHiddenRichValueStream is not null) streamCount++;
            }
            (Reference Field, Reference Stream)[]? streams = null;
            if (streamCount != 0)
            {
                streamStorage = checked(64L + 64L * streamCount + 8L);
                budget.Storage(streamStorage, origin);
                streams = new (Reference Field, Reference Stream)[streamCount];
                int streamIndex = 0;
                for (int i = 0; i < nodes.Count; i++)
                {
                    budget.Work(1, origin);
                    if (nodes[i].SanitizationHiddenRichValueStream is { } stream)
                        streams[streamIndex++] = (nodes[i].Reference, stream);
                }
            }
            CaptureSanitizationHiddenTextField(nodes[0].Reference, null, origin);
            sanitizationHiddenTextFieldChain = descendants;
            sanitizationHiddenTextFieldChainRichValueStreams = streams;
            sanitizationHiddenTextFieldChainRichValueStreamsStorage = streamStorage;
            sanitizationHiddenTextFieldTerminalCount = terminalCount;
            sanitizationHiddenTextFieldChainStorage = storage;
        }
        catch
        {
            if (streamStorage != 0) budget.ReleaseStorage(streamStorage);
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationHiddenChoiceField(Reference field, Reference? widget, long origin,
        Reference? richValueStream = null)
    {
        if (sanitizationHiddenChoiceField is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = richValueStream is null ? 128 : 192;
        budget.Storage(storage, origin);
        sanitizationHiddenChoiceField = (field, widget);
        sanitizationHiddenChoiceRichValueStream = richValueStream;
        sanitizationHiddenChoiceFieldStorage = storage;
    }

    private void CaptureSanitizationHiddenChoiceFieldRoots(List<FormNode> nodes, long origin)
    {
        if (nodes.Count < 2 || nodes.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenChoiceFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        CaptureSanitizationHiddenChoiceField(nodes[0].Reference, null, origin);
        long storage = checked(64L + 64L * (nodes.Count - 1) + 8L);
        budget.Storage(storage, origin);
        try
        {
            var roots = new Reference[nodes.Count - 1];
            for (int i = 1; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                roots[i - 1] = nodes[i].Reference;
            }
            int richValueStreamCount = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                if (nodes[i].SanitizationHiddenRichValueStream is not null) richValueStreamCount++;
            }
            if (richValueStreamCount != 0)
            {
                long streamStorage = checked(64L + 64L * richValueStreamCount + 8L);
                budget.Storage(streamStorage, origin);
                try
                {
                    var richValueStreams = new (Reference Field, Reference Stream)[richValueStreamCount];
                    int streamIndex = 0;
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        budget.Work(1, origin);
                        if (nodes[i].SanitizationHiddenRichValueStream is { } stream)
                            richValueStreams[streamIndex++] = (nodes[i].Reference, stream);
                    }
                    sanitizationHiddenChoiceRootRichValueStreams = richValueStreams;
                    sanitizationHiddenChoiceRootRichValueStreamsStorage = streamStorage;
                }
                catch
                {
                    budget.ReleaseStorage(streamStorage);
                    throw;
                }
            }
            sanitizationHiddenChoiceFieldRoots = roots;
            sanitizationHiddenChoiceFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationHiddenButtonField(Reference field, long origin, Reference? widget = null,
        Reference? child = null)
    {
        if (sanitizationHiddenButtonField is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = 128L + (widget is null ? 0 : 64) + (child is null ? 0 : 64);
        budget.Storage(storage, origin);
        sanitizationHiddenButtonField = (field, widget, child);
        sanitizationHiddenButtonFieldStorage = storage;
    }

    private void CaptureSanitizationHiddenButtonFieldRoots(List<FormNode> nodes, long origin)
    {
        if (nodes.Count < 2 || nodes.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenButtonFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        CaptureSanitizationHiddenButtonField(nodes[0].Reference, origin);
        long storage = checked(64L + 64L * (nodes.Count - 1) + 8L);
        budget.Storage(storage, origin);
        try
        {
            var roots = new Reference[nodes.Count - 1];
            for (int i = 1; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                roots[i - 1] = nodes[i].Reference;
            }
            sanitizationHiddenButtonFieldRoots = roots;
            sanitizationHiddenButtonFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationHiddenWidgetedButtonFieldRoots(List<FormNode> nodes, long origin)
    {
        if (nodes.Count < 2 || nodes.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenWidgetedButtonFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = checked(64L + 128L * nodes.Count);
        budget.Storage(storage, origin);
        try
        {
            var roots = new (Reference Field, Reference Widget, Reference? Child)[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                if (nodes[i].Widgets.Count != 1)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                roots[i] = (nodes[i].Reference, nodes[i].Widgets[0].Reference, null);
            }
            sanitizationHiddenWidgetedButtonFieldRoots = roots;
            sanitizationHiddenWidgetedButtonFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationMixedWidgetedButtonFieldRoots(
        List<(Reference Field, Reference Widget, Reference? Child)> roots, long origin)
    {
        if (roots.Count < 2 || roots.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenWidgetedButtonFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = checked(64L + 192L * roots.Count);
        budget.Storage(storage, origin);
        try
        {
            var captured = new (Reference Field, Reference Widget, Reference? Child)[roots.Count];
            for (int i = 0; i < roots.Count; i++)
            {
                budget.Work(1, origin);
                captured[i] = roots[i];
            }
            sanitizationHiddenWidgetedButtonFieldRoots = captured;
            sanitizationHiddenWidgetedButtonFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationHiddenWidgetedChoiceFieldRoots(List<FormNode> nodes, long origin)
    {
        if (nodes.Count < 2 || nodes.Count > budget.Limits.MaxFormFields
            || sanitizationHiddenWidgetedChoiceFieldRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = checked(64L + 128L * nodes.Count);
        budget.Storage(storage, origin);
        try
        {
            var roots = new (Reference Field, Reference Widget)[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                if (nodes[i].Widgets.Count != 1)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                roots[i] = (nodes[i].Reference, nodes[i].Widgets[0].Reference);
            }
            sanitizationHiddenWidgetedChoiceFieldRoots = roots;
            sanitizationHiddenWidgetedChoiceFieldRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private void CaptureSanitizationHiddenMixedFormRoots(List<FormNode> nodes, int textTerminalCount,
        int choiceRootCount, int buttonRootCount, long origin)
    {
        if (nodes.Count < 2 || nodes.Count > budget.Limits.MaxFormFields
            || (textTerminalCount == 0 ? 0 : 1) + (choiceRootCount == 0 ? 0 : 1) + (buttonRootCount == 0 ? 0 : 1) < 2
            || sanitizationHiddenMixedFormRoots is not null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        long storage = checked(64L + 64L * nodes.Count + 8L);
        budget.Storage(storage, origin);
        try
        {
            var roots = new Reference[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                roots[i] = nodes[i].Reference;
            }
            int richValueStreamCount = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                budget.Work(1, origin);
                if ((nodes[i].RemoveSanitizationHiddenTextField || nodes[i].RemoveSanitizationHiddenChoiceField)
                    && nodes[i].SanitizationHiddenRichValueStream is not null) richValueStreamCount++;
            }
            if (richValueStreamCount != 0)
            {
                long streamStorage = checked(64L + 64L * richValueStreamCount + 8L);
                budget.Storage(streamStorage, origin);
                try
                {
                    var richValueStreams = new (Reference Field, Reference Stream)[richValueStreamCount];
                    int streamIndex = 0;
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        budget.Work(1, origin);
                        if ((nodes[i].RemoveSanitizationHiddenTextField || nodes[i].RemoveSanitizationHiddenChoiceField)
                            && nodes[i].SanitizationHiddenRichValueStream is { } stream)
                            richValueStreams[streamIndex++] = (nodes[i].Reference, stream);
                    }
                    sanitizationHiddenMixedRichValueStreams = richValueStreams;
                    sanitizationHiddenMixedRichValueStreamsStorage = streamStorage;
                }
                catch
                {
                    budget.ReleaseStorage(streamStorage);
                    throw;
                }
            }
            sanitizationHiddenMixedFormRoots = roots;
            sanitizationHiddenMixedTextTerminalCount = textTerminalCount;
            sanitizationHiddenMixedChoiceRootCount = choiceRootCount;
            sanitizationHiddenMixedButtonRootCount = buttonRootCount;
            sanitizationHiddenMixedFormRootsStorage = storage;
        }
        catch
        {
            budget.ReleaseStorage(storage);
            throw;
        }
    }

    private async ValueTask CaptureSanitizationPageAf(Dictionary page, Reference pageReference, long origin, bool asynchronous)
    {
        if (!sanitizationAttachmentsSelected && !sanitizationAttachmentPassThrough) return;
        if (TryGet(page, "AF", out var raw) && raw is not Null)
        {
            if (sanitizationNonLeafPageAfOwnerOccurrences != 0)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            sanitizationPageAfOwnerSlots = checked(sanitizationPageAfOwnerSlots + 1);
            if (sanitizationAttachmentPassThrough)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            Value resolved = asynchronous
                ? await PatternResolveAsync(raw).ConfigureAwait(false)
                : PatternResolve(raw);
            if (resolved is not Array associatedFiles)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            if (raw is Reference arrayReference)
                sanitizationPageAfArrayReferences = Add(sanitizationPageAfArrayReferences, arrayReference, origin);
            foreach (var item in associatedFiles.Items)
            {
                budget.Work(1, origin);
                if (item is not Reference fileReference)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                sanitizationPageAfFileReferences = Add(sanitizationPageAfFileReferences, fileReference, origin);
                sanitizationPageAfOwnerOccurrences = checked(sanitizationPageAfOwnerOccurrences + 1);
            }
        }
        await CaptureSanitizationFileAttachmentAnnotations(page, pageReference, origin, asynchronous).ConfigureAwait(false);
    }

    private async ValueTask CaptureSanitizationPageTreeAf(Dictionary pages, long origin, bool asynchronous)
    {
        if (!sanitizationAttachmentsSelected || !TryGet(pages, "AF", out var raw) || raw is Null) return;
        if (sanitizationPageAfOwnerSlots != 0 || sanitizationNonLeafPageAfOwnerOccurrences != 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);

        sanitizationPageAfOwnerSlots = checked(sanitizationPageAfOwnerSlots + 1);
        var associatedFiles = asynchronous
            ? await PatternResolveAsync(raw).ConfigureAwait(false)
            : PatternResolve(raw);
        if (associatedFiles is not Array values || values.Items.Count is < 1 or > 2)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        if (raw is Reference arrayReference)
            sanitizationPageAfArrayReferences = Add(sanitizationPageAfArrayReferences, arrayReference, origin);
        foreach (var item in values.Items)
        {
            budget.Work(1, origin);
            if (item is not Reference fileReference
                || sanitizationPageAfFileReferences is { } existing && existing.Contains(fileReference))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            sanitizationPageAfFileReferences = Add(sanitizationPageAfFileReferences, fileReference, origin);
            sanitizationPageAfOwnerOccurrences = checked(sanitizationPageAfOwnerOccurrences + 1);
        }
        sanitizationNonLeafPageAfOwnerOccurrences = 1;
    }

    private async ValueTask CaptureSanitizationOpenAction(SourceNavigationContext context, Dictionary catalog)
    {
        var action = await SourceNavigationOptional(context, catalog, "OpenAction").ConfigureAwait(false);
        if (action is null) return;
        if (action is not Dictionary and not Array and not Name and not Text)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: context.Origin);
        sanitizationOpenActionOwnerOccurrences = 1;
    }

    private void CaptureSanitizationJavaScriptNameTreeOwner(Value value, long origin)
    {
        budget.Work(1, origin);
        if (value is not Null)
            sanitizationJavaScriptNameTreeOwnerOccurrences = checked(sanitizationJavaScriptNameTreeOwnerOccurrences + 1);
    }

    private void CaptureSanitizationCatalogAdditionalActions(Dictionary catalog, long origin)
    {
        budget.Work(1, origin);
        if (TryGet(catalog, "AA", out var value) && value is not Null)
            sanitizationCatalogAdditionalActionOwnerOccurrences = 1;
    }

    private void CaptureSanitizationPageAdditionalActions(Dictionary page, Reference pageReference, bool asynchronous)
    {
        if (!sanitizationActionsSelected) return;
        long origin = AttachmentOwnerOrigin(pageReference, 0, asynchronous);
        budget.Work(1, origin);
        if (TryGet(page, "AA", out var value) && value is not Null)
            sanitizationPageAdditionalActionOwnerOccurrences = checked(sanitizationPageAdditionalActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationPageTreeAdditionalActions(Dictionary pages, Reference pagesReference, bool asynchronous)
    {
        if (!sanitizationActionsSelected) return;
        long origin = AttachmentOwnerOrigin(pagesReference, 0, asynchronous);
        budget.Work(1, origin);
        if (TryGet(pages, "AA", out var value) && value is not Null)
            sanitizationPageTreeAdditionalActionOwnerOccurrences =
                checked(sanitizationPageTreeAdditionalActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationOutlineAdditionalActions(Dictionary item, long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        if (TryGet(item, "AA", out var value) && value is not Null)
            sanitizationOutlineAdditionalActionOwnerOccurrences =
                checked(sanitizationOutlineAdditionalActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationOutlinePrimaryActions(Dictionary item, long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        if (TryGet(item, "A", out var value) && value is not Null)
            sanitizationOutlinePrimaryActionOwnerOccurrences =
                checked(sanitizationOutlinePrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationAnnotationAdditionalActions(Dictionary annotation, long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        if (TryGet(annotation, "AA", out var value) && value is not Null)
            sanitizationAnnotationAdditionalActionOwnerOccurrences = checked(sanitizationAnnotationAdditionalActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationLinkPrimaryAction(long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        sanitizationLinkPrimaryActionOwnerOccurrences = checked(sanitizationLinkPrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationShapePrimaryAction(long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        sanitizationShapePrimaryActionOwnerOccurrences =
            checked(sanitizationShapePrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationShapePrimaryAction(Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount,
        Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || annotationEntry is not Reference annotationReference
            || annotationCount != 1 || pageEntries is not { Count: 1 })
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);
        if (TryGet(annotation, "P", out var pageOwner)
            && (pageOwner is not Reference pageOwnerReference || pageOwnerReference != pageReference))
            throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (!SanitizationShapePrimaryActionAnnotationKey(entry.Key))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        CaptureSanitizationShapePrimaryAction(origin);
    }

    private bool SanitizationShapePrimaryActionAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "T")
        || Matches(key, "Subj") || Matches(key, "CreationDate") || Matches(key, "RC")
        || Matches(key, "DS") || Matches(key, "CA") || Matches(key, "IT")
        || Matches(key, "IC") || Matches(key, "RD") || Matches(key, "BE");

    private void CaptureSanitizationTextPrimaryAction(Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount,
        Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || annotationEntry is not Reference
            || annotationCount != 1 || pageEntries is not { Count: 1 })
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);
        if (TryGet(annotation, "P", out var pageOwner)
            && (pageOwner is not Reference pageOwnerReference || pageOwnerReference != pageReference))
            throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (!SanitizationTextPrimaryActionAnnotationKey(entry.Key))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationTextPrimaryActionOwnerOccurrences =
            checked(sanitizationTextPrimaryActionOwnerOccurrences + 1);
    }

    private bool SanitizationTextPrimaryActionAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "T")
        || Matches(key, "Subj") || Matches(key, "CreationDate") || Matches(key, "RC")
        || Matches(key, "DS") || Matches(key, "CA") || Matches(key, "Name")
        || Matches(key, "Open") || Matches(key, "IT");

    private void CaptureSanitizationFreeTextPrimaryAction(Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount, int pageCount,
        Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || annotationEntry is not Reference annotationReference
            || pageCount != 1
            || annotationCount != 1 || pageEntries is not { Count: 1 }
            || !TryGet(page, "Annots", out var rawAnnots)
            || rawAnnots is not Array { Items.Count: 1 } directAnnots
            || directAnnots.Items[0] is not Reference directAnnotation
            || directAnnotation != annotationReference
            || !AnnotationReference(annotation, "P", pageReference)
            || !TryGet(annotation, "Type", out var rawType)
            || rawType is not Name type || !Matches(type.Bytes, "Annot")
            || !TryGet(annotation, "F", out var rawFlags)
            || rawFlags is not Number { Integer: 4 }
            || !TryGet(annotation, "Rect", out var rawRectangle)
            || rawRectangle is not Array { Items.Count: 4 } rectangle
            || rectangle.Items[0] is not Number { Integer: 10 }
            || rectangle.Items[1] is not Number { Integer: 20 }
            || rectangle.Items[2] is not Number { Integer: 80 }
            || rectangle.Items[3] is not Number { Integer: 40 }
            || !TryGet(annotation, "Contents", out var rawContents)
            || rawContents is not Text)
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (!(Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                || Matches(entry.Key, "P") || Matches(entry.Key, "Rect")
                || Matches(entry.Key, "F") || Matches(entry.Key, "Contents")))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationFreeTextPrimaryActionOwnerOccurrences =
            checked(sanitizationFreeTextPrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationCaretPrimaryAction(Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount, int pageCount,
        Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || annotationEntry is not Reference annotationReference
            || pageCount != 1
            || annotationCount != 1 || pageEntries is not { Count: 1 }
            || !TryGet(page, "Annots", out var rawAnnots)
            || rawAnnots is not Array { Items.Count: 1 } directAnnots
            || directAnnots.Items[0] is not Reference directAnnotation
            || directAnnotation != annotationReference
            || !AnnotationReference(annotation, "P", pageReference)
            || !TryGet(annotation, "Type", out var rawType)
            || rawType is not Name type || !Matches(type.Bytes, "Annot")
            || !TryGet(annotation, "Subtype", out var rawSubtype)
            || rawSubtype is not Name subtype || !Matches(subtype.Bytes, "Caret")
            || !TryGet(annotation, "F", out var rawFlags)
            || rawFlags is not Number { Integer: 4 }
            || !TryGet(annotation, "Rect", out var rawRectangle)
            || rawRectangle is not Array { Items.Count: 4 } rectangle
            || rectangle.Items[0] is not Number { Integer: 10 }
            || rectangle.Items[1] is not Number { Integer: 20 }
            || rectangle.Items[2] is not Number { Integer: 80 }
            || rectangle.Items[3] is not Number { Integer: 40 }
            || !TryGet(annotation, "Contents", out var rawContents)
            || rawContents is not Text)
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (!(Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                || Matches(entry.Key, "P") || Matches(entry.Key, "Rect")
                || Matches(entry.Key, "F") || Matches(entry.Key, "Contents")))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationCaretPrimaryActionOwnerOccurrences =
            checked(sanitizationCaretPrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationTextMarkupPrimaryAction(Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount,
        Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || annotationEntry is not Reference
            || annotationCount != 1 || pageEntries is not { Count: 1 })
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);
        if (TryGet(annotation, "P", out var pageOwner)
            && (pageOwner is not Reference pageOwnerReference || pageOwnerReference != pageReference))
            throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (!SanitizationTextMarkupPrimaryActionAnnotationKey(entry.Key))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationTextMarkupPrimaryActionOwnerOccurrences =
            checked(sanitizationTextMarkupPrimaryActionOwnerOccurrences + 1);
    }

    private bool SanitizationTextMarkupPrimaryActionAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "QuadPoints")
        || Matches(key, "T") || Matches(key, "Subj") || Matches(key, "CreationDate")
        || Matches(key, "RC") || Matches(key, "DS") || Matches(key, "CA")
        || Matches(key, "IT");

    private void CaptureSanitizationRedactPrimaryAction(Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount, int pageCount,
        Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || pageCount != 1 || annotationCount != 1
            || pageEntries is not { Count: 1 } || annotationEntry is not Reference annotationReference
            || !TryGet(page, "Annots", out var rawAnnots)
            || rawAnnots is not Array { Items.Count: 1 } directAnnots
            || directAnnots.Items[0] is not Reference directAnnotation
            || directAnnotation != annotationReference
            || !TryGet(annotation, "Type", out var rawType)
            || rawType is not Name type || !Matches(type.Bytes, "Annot")
            || !TryGet(annotation, "Subtype", out var rawSubtype)
            || rawSubtype is not Name subtype || !Matches(subtype.Bytes, "Redact")
            || !AnnotationReference(annotation, "P", pageReference)
            || !TryGet(annotation, "F", out var rawFlags) || rawFlags is not Number { Integer: 4 }
            || !TryGet(annotation, "Rect", out var rawRectangle)
            || rawRectangle is not Array { Items.Count: 4 } rectangle
            || rectangle.Items[0] is not Number { Integer: 10 }
            || rectangle.Items[1] is not Number { Integer: 20 }
            || rectangle.Items[2] is not Number { Integer: 80 }
            || rectangle.Items[3] is not Number { Integer: 40 }
            || !TryGet(annotation, "Contents", out var rawContents) || rawContents is not Text
            || !TryGet(annotation, "QuadPoints", out var rawQuadPoints)
            || rawQuadPoints is not Array { Items.Count: 8 } quadPoints
            || quadPoints.Items[0] is not Number { Integer: 10 }
            || quadPoints.Items[1] is not Number { Integer: 40 }
            || quadPoints.Items[2] is not Number { Integer: 80 }
            || quadPoints.Items[3] is not Number { Integer: 40 }
            || quadPoints.Items[4] is not Number { Integer: 10 }
            || quadPoints.Items[5] is not Number { Integer: 20 }
            || quadPoints.Items[6] is not Number { Integer: 80 }
            || quadPoints.Items[7] is not Number { Integer: 20 })
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (!(Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                || Matches(entry.Key, "P") || Matches(entry.Key, "F")
                || Matches(entry.Key, "Rect") || Matches(entry.Key, "Contents")
                || Matches(entry.Key, "QuadPoints")))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationRedactPrimaryActionOwnerOccurrences =
            checked(sanitizationRedactPrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationDrawnAnnotationPrimaryAction(string subtype,
        Dictionary annotation, Value annotationEntry, IReadOnlyList<Value>? pageEntries,
        int annotationCount, Dictionary page, Reference pageReference, long origin)
    {
        if (!sanitizationActionsSelected || annotationEntry is not Reference
            || annotationCount != 1 || pageEntries is not { Count: 1 })
            throw AnnotationUnsupported(origin);

        int pageAnnotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) pageAnnotsEntries++;
        }
        if (pageAnnotsEntries != 1) throw AnnotationUnsupported(origin);
        if (TryGet(annotation, "P", out var pageOwner)
            && (pageOwner is not Reference pageOwnerReference || pageOwnerReference != pageReference))
            throw AnnotationUnsupported(origin);

        int actionOwners = 0;
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            if (Matches(entry.Key, "A"))
            {
                if (entry.Value is Null) throw AnnotationUnsupported(origin);
                actionOwners++;
            }
            else if (Matches(entry.Key, "Metadata")
                || !SanitizationDrawnAnnotationPrimaryActionKey(subtype, entry.Key))
                throw AnnotationUnsupported(origin);

            for (int j = 0; j < i; j++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                    throw AnnotationUnsupported(origin);
            }
        }
        if (actionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationDrawnAnnotationPrimaryActionOwnerOccurrences =
            checked(sanitizationDrawnAnnotationPrimaryActionOwnerOccurrences + 1);
    }

    private bool SanitizationDrawnAnnotationPrimaryActionKey(string subtype, byte[] key) =>
        subtype switch
        {
            "Stamp" => SanitizationStampAnnotationKey(key),
            "Ink" => SanitizationInkAnnotationKey(key),
            "Line" => SanitizationLineAnnotationKey(key),
            "Polygon" => SanitizationPolygonAnnotationKey(key),
            "PolyLine" => SanitizationPolyLineAnnotationKey(key),
            _ => false
        };

    private void CaptureSanitizationFieldAdditionalActionOwner(long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        sanitizationFieldAdditionalActionOwnerOccurrences =
            checked(sanitizationFieldAdditionalActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationFormFieldXmpMetadata(Reference metadataReference, long origin)
    {
        if (redactionOperation is not IPdfSanitizationOperation sanitization
            || (sanitizationFormFieldMetadataReferences?.Count ?? 0) >= sanitization.MaximumSanitizationReferences)
            throw budget.Limit("MaxReferences", origin);
        budget.Storage(64, origin);
        try
        {
            sanitizationFormFieldMetadataReferences ??= new();
            sanitizationFormFieldMetadataReferences.Add(metadataReference);
            sanitizationFormFieldMetadataStorage = checked(sanitizationFormFieldMetadataStorage + 64);
            sanitizationFormFieldMetadataOwnerOccurrences = checked(sanitizationFormFieldMetadataOwnerOccurrences + 1);
        }
        catch
        {
            budget.ReleaseStorage(64);
            throw;
        }
    }

    private void CaptureSanitizationFormXmpMetadata(Reference formReference, Reference metadataReference,
        Reference pageContentReference, long origin)
    {
        if (redactionOperation is not IPdfSanitizationOperation sanitization
            || sanitizationFormXmp is not null
            || sanitizationFormXmpStorage != 0
            || sanitizationImageXmp is not null
            || sanitizationImageXmpStorage != 0
            || sanitizationIccXmp is not null
            || sanitizationIccXmpStorage != 0
            || sanitization.MaximumSanitizationReferences < 3)
            throw budget.Limit("MaxReferences", origin);
        budget.Storage(128, origin);
        sanitizationFormXmp = (formReference, metadataReference, pageContentReference);
        sanitizationFormXmpStorage = 128;
    }

    private void CaptureSanitizationImageXmpMetadata(Reference imageReference, Reference metadataReference,
        Reference pageContentReference, long origin)
    {
        if (redactionOperation is not IPdfSanitizationOperation sanitization
            || sanitizationImageXmp is not null || sanitizationImageXmpStorage != 0
            || sanitization.MaximumSanitizationReferences < 3)
            throw budget.Limit("MaxReferences", origin);
        budget.Storage(128, origin);
        sanitizationImageXmp = (imageReference, metadataReference, pageContentReference);
        sanitizationImageXmpStorage = 128;
    }

    private void CaptureSanitizationIccXmpMetadata(Reference profileReference, Reference metadataReference,
        Reference pageContentReference, int components, long origin)
    {
        if (redactionOperation is not IPdfSanitizationOperation sanitization
            || sanitizationIccXmp is not null || sanitizationIccXmpStorage != 0
            || sanitization.MaximumSanitizationReferences < 3)
            throw budget.Limit("MaxReferences", origin);
        budget.Storage(128, origin);
        sanitizationIccXmp = (profileReference, metadataReference, pageContentReference, components);
        sanitizationIccXmpStorage = 128;
    }

    private void CaptureSanitizationFieldPrimaryActionOwner(long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        sanitizationFieldPrimaryActionOwnerOccurrences =
            checked(sanitizationFieldPrimaryActionOwnerOccurrences + 1);
    }

    private void CaptureSanitizationWidgetPrimaryActionOwner(long origin)
    {
        if (!sanitizationActionsSelected) return;
        budget.Work(1, origin);
        sanitizationWidgetPrimaryActionOwnerOccurrences =
            checked(sanitizationWidgetPrimaryActionOwnerOccurrences + 1);
    }

    private async ValueTask CaptureSanitizationFileAttachmentAnnotations(Dictionary page, Reference pageReference, long origin, bool asynchronous)
    {
        if (!TryGet(page, "Annots", out var raw) || raw is Null) return;
        Value resolved = asynchronous ? await PatternResolveAsync(raw).ConfigureAwait(false) : PatternResolve(raw);
        if (resolved is not Array annotations)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        if (annotations.Items.Count != 0)
        {
            sanitizationNonemptyAnnotationArrayOccurrences = checked(sanitizationNonemptyAnnotationArrayOccurrences + 1);
            if (sanitizationAttachmentPassThrough
                && (sanitizationNonemptyAnnotationArrayOccurrences > 1 || annotations.Items.Count is < 1 or > 2
                    || annotations.Items.Count == 2 && (!sanitizationMetadataSelected || sanitizationActionsSelected)))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        }
        if (annotations.Items.Count > budget.Limits.MaxAnnotationsPerPage)
            throw budget.Limit("MaxAnnotationsPerPage", origin);
        long temporaryStorage = checked(128L + 16L * annotations.Items.Count);
        budget.Storage(temporaryStorage, origin);
        try
        {
        var pageAnnotations = new List<Reference>(annotations.Items.Count);
        var pageFiles = new List<Reference>(annotations.Items.Count);
        for (int i = 0; i < annotations.Items.Count; i++)
        {
            AnnotationNode();
            if (annotations.Items[i] is not Reference annotationReference)
            { sanitizationHasNonAttachmentAnnotations = true; continue; }
            Value item = asynchronous ? await PatternResolveAsync(annotationReference).ConfigureAwait(false) : PatternResolve(annotationReference);
            if (item is not Dictionary annotation || !TryGet(annotation, "Subtype", out var subtypeValue))
            { sanitizationHasNonAttachmentAnnotations = true; continue; }
            Value subtype = asynchronous ? await PatternResolveAsync(subtypeValue).ConfigureAwait(false) : PatternResolve(subtypeValue);
            if (subtype is not Name name || !Matches(name.Bytes, "FileAttachment"))
            { sanitizationHasNonAttachmentAnnotations = true; continue; }
            if (!TryGet(annotation, "FS", out var fileValue) || fileValue is not Reference fileReference)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            if (TryGet(annotation, "Type", out var typeValue))
            {
                Value type = await PatternResolveMaybeAsync(typeValue, asynchronous).ConfigureAwait(false);
                if (type is not Name typeName || !Matches(typeName.Bytes, "Annot"))
                    throw new PdfException("MalformedInput", budget.OperationName, featureId: "PDF-043", sourceOffset: origin);
            }
            if (TryGet(annotation, "P", out var owner) && owner is not Null
                && (owner is not Reference ownerReference || ownerReference != pageReference))
                throw new PdfException("MalformedInput", budget.OperationName, featureId: "PDF-043", sourceOffset: origin);
            bool hasAdditionalActionEntry = TryGet(annotation, "AA", out var additionalActions);
            bool hasAdditionalActions = hasAdditionalActionEntry && additionalActions is not Null;
            bool hasPrimaryActionEntry = TryGet(annotation, "A", out var primaryAction);
            bool hasPrimaryAction = hasPrimaryActionEntry
                && primaryAction is not Null;
            bool removeFileAttachmentPrimaryAction = sanitizationAttachmentPassThrough
                && sanitizationActionsSelected && hasPrimaryAction && !hasAdditionalActionEntry;
            if ((TryGet(annotation, "AF", out var af) && af is not Null)
                || (sanitizationAttachmentPassThrough && hasPrimaryActionEntry && !removeFileAttachmentPrimaryAction)
                || (sanitizationAttachmentPassThrough && sanitizationActionsSelected
                    && hasAdditionalActions == hasPrimaryAction)
                || (sanitizationAttachmentPassThrough && !sanitizationActionsSelected
                    && (hasAdditionalActions || hasPrimaryActionEntry))
                || (hasAdditionalActions && !sanitizationAttachmentsSelected
                    && !(sanitizationAttachmentPassThrough && sanitizationActionsSelected)))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            if (hasAdditionalActions) CaptureSanitizationAnnotationAdditionalActions(annotation, origin);
            int primaryActionEntries = 0;
            int annotationEntryIndex = 0;
            foreach (var entry in annotation.Items)
            {
                AnnotationNode();
                if (removeFileAttachmentPrimaryAction)
                {
                    for (int previous = 0; previous < annotationEntryIndex; previous++)
                    {
                        AnnotationNode();
                        if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(previous).Key))
                            throw new PdfException("UnsupportedFeature", budget.OperationName,
                                featureId: "PDF-023", sourceOffset: origin);
                    }
                    annotationEntryIndex++;
                    bool allowed = Matches(entry.Key, "A") || Matches(entry.Key, "Type")
                        || Matches(entry.Key, "Subtype") || Matches(entry.Key, "Rect")
                        || Matches(entry.Key, "F") || Matches(entry.Key, "FS")
                        || Matches(entry.Key, "Contents") || Matches(entry.Key, "NM")
                        || Matches(entry.Key, "M") || Matches(entry.Key, "P")
                        || Matches(entry.Key, "Name");
                    if (!allowed) throw new PdfException("UnsupportedFeature", budget.OperationName,
                        featureId: "PDF-023", sourceOffset: origin);
                }
                if (Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype") || Matches(entry.Key, "Rect")
                    || Matches(entry.Key, "F") || Matches(entry.Key, "FS") || Matches(entry.Key, "Contents")
                    || Matches(entry.Key, "NM") || Matches(entry.Key, "M") || Matches(entry.Key, "P")
                    || Matches(entry.Key, "Name")
                    || Matches(entry.Key, "Metadata") && sanitizationMetadataSelected
                        && sanitizationAttachmentPassThrough && !sanitizationActionsSelected
                        && annotations.Items.Count == 1
                    || (Matches(entry.Key, "AA") && (sanitizationAttachmentsSelected
                        || sanitizationAttachmentPassThrough && sanitizationActionsSelected))) continue;
                if (Matches(entry.Key, "A") && removeFileAttachmentPrimaryAction)
                {
                    primaryActionEntries++;
                    continue;
                }
                if (await PatternResolveMaybeAsync(entry.Value, asynchronous).ConfigureAwait(false) is not Null)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
            if (removeFileAttachmentPrimaryAction)
            {
                if (primaryActionEntries != 1)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                sanitizationFileAttachmentPrimaryActionOwnerOccurrences =
                    checked(sanitizationFileAttachmentPrimaryActionOwnerOccurrences + 1);
            }
            pageAnnotations.Add(annotationReference);
            pageFiles.Add(fileReference);
        }
        if (pageAnnotations.Count == 0)
        {
            if (sanitizationFileAttachmentAnnotations is { Count: > 0 } && sanitizationHasNonAttachmentAnnotations)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            return;
        }
        if (sanitizationHasNonAttachmentAnnotations)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        sanitizationFileAttachmentAnnotations ??= new();
        sanitizationFileAttachmentFiles ??= new();
        foreach (var annotation in pageAnnotations)
        {
            sanitizationFileAttachmentAnnotations = Add(sanitizationFileAttachmentAnnotations, annotation, origin);
            sanitizationFileAttachmentOwnerOccurrences = checked(sanitizationFileAttachmentOwnerOccurrences + 1);
        }
        foreach (var file in pageFiles) sanitizationFileAttachmentFiles = Add(sanitizationFileAttachmentFiles, file, origin);
        }
        finally { budget.ReleaseStorage(temporaryStorage); }

        void AnnotationNode()
        {
            budget.Work(1, origin);
            if (++sanitizationFileAttachmentAnnotationNodes > budget.Limits.MaxAnnotationNodes)
                throw budget.Limit("MaxAnnotationNodes", origin);
        }
    }

    private async ValueTask<Value> PatternResolveMaybeAsync(Value value, bool asynchronous)
        => asynchronous ? await PatternResolveAsync(value).ConfigureAwait(false) : PatternResolve(value);

    private List<Reference> Add(List<Reference>? references, Reference reference, long sourceOffset)
    {
        if (redactionOperation is IPdfSanitizationOperation sanitization
            && (sanitizationPageAfArrayReferences?.Count ?? 0) + (sanitizationPageAfFileReferences?.Count ?? 0)
                + (sanitizationFileAttachmentAnnotations?.Count ?? 0) + (sanitizationFileAttachmentFiles?.Count ?? 0)
                >= sanitization.MaximumSanitizationReferences)
            throw sanitization.Limit("MaxReferences");
        budget.Storage(64, sourceOffset);
        sanitizationPageAfStorage = checked(sanitizationPageAfStorage + 64);
        var result = references ?? new();
        result.Add(reference);
        return result;
    }
}
