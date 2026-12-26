namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfSanitizationFormXObjectXmpSnapshot? sanitizationFormXmpRemoval;
    private int removedFormXObjectXmpMetadataOwnerOccurrences;
    private PdfSanitizationImageXObjectXmpSnapshot? sanitizationImageXmpRemoval;
    private int removedImageXObjectXmpMetadataOwnerOccurrences;
    private PdfSanitizationIccProfileXmpSnapshot? sanitizationIccProfileXmpRemoval;
    private int removedIccProfileXmpMetadataOwnerOccurrences;
    private PdfRedactionSourceIdentity? sanitizationHiddenPopupIdentity;
    private int removedHiddenOptionalContentFormXObjectOccurrences;
    private int removedHiddenOptionalContentImageXObjectOccurrences;
    private int removedTransparentImageOccurrences;
    private int removedHiddenPageVectorContentOccurrences;
    private int removedOffPageVectorContentOccurrences;

    internal int RemovedFormXObjectXmpMetadataOwnerOccurrences
        => removedFormXObjectXmpMetadataOwnerOccurrences;
    internal int RemovedImageXObjectXmpMetadataOwnerOccurrences
        => removedImageXObjectXmpMetadataOwnerOccurrences;
    internal int RemovedIccProfileXmpMetadataOwnerOccurrences
        => removedIccProfileXmpMetadataOwnerOccurrences;
    internal int RemovedHiddenOptionalContentFormXObjectOccurrences
        => removedHiddenOptionalContentFormXObjectOccurrences;
    internal int RemovedHiddenOptionalContentImageXObjectOccurrences
        => removedHiddenOptionalContentImageXObjectOccurrences;
    internal int RemovedTransparentImageOccurrences => removedTransparentImageOccurrences;
    internal int RemovedHiddenPageVectorContentOccurrences => removedHiddenPageVectorContentOccurrences;
    internal int RemovedOffPageVectorContentOccurrences => removedOffPageVectorContentOccurrences;

    internal int AuditSanitizationHiddenPageVectorContentRemoval(PdfRedactionSourceIdentity? contentIdentity,
        PdfRedactionSourceIdentity? graphicsStateIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-page-vector-content-unsupported");
        if (contentIdentity is null && graphicsStateIdentity is null) return 0;
        if (contentIdentity is not { } content || graphicsStateIdentity is not { } graphicsState
            || content == graphicsState || pages.Length != 1 || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-page-vector-content-unsupported");
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == content.Object && obj.SourceGeneration == content.Generation
                || obj.SourceObject == graphicsState.Object && obj.SourceGeneration == graphicsState.Generation)
                throw operation.UnsupportedSanitization("I65-hidden-page-vector-content-unsupported");
        }
        operation.Work(1);
        removedHiddenPageVectorContentOccurrences = 1;
        return removedHiddenPageVectorContentOccurrences;
    }

    internal int AuditSanitizationOffPageVectorContentRemoval(PdfRedactionSourceIdentity? contentIdentity,
        PdfRedactionSourceIdentity? companionIdentity, PdfRedactionSourceIdentity? contentsArrayIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-off-page-vector-content-unsupported");
        if (contentIdentity is null)
        {
            if (companionIdentity is not null || contentsArrayIdentity is not null)
                throw operation.UnsupportedSanitization("I65-off-page-vector-content-unsupported");
            return 0;
        }
        if (companionIdentity == contentIdentity || contentsArrayIdentity == contentIdentity
            || companionIdentity is not null && companionIdentity == contentsArrayIdentity)
            throw operation.UnsupportedSanitization("I65-off-page-vector-content-unsupported");
        if (pages.Length != 1 || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-off-page-vector-content-unsupported");
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == contentIdentity.Value.Object && obj.SourceGeneration == contentIdentity.Value.Generation
                || companionIdentity is { } companion && obj.SourceObject == companion.Object && obj.SourceGeneration == companion.Generation
                || contentsArrayIdentity is { } array && obj.SourceObject == array.Object && obj.SourceGeneration == array.Generation)
                throw operation.UnsupportedSanitization("I65-off-page-vector-content-unsupported");
        }
        operation.Work(1);
        removedOffPageVectorContentOccurrences = 1;
        return removedOffPageVectorContentOccurrences;
    }

    internal int AuditSanitizationHiddenAnnotationRemoval(int expected, int expectedRetained,
        PdfRedactionSourceIdentity? retainedIdentity, PdfRedactionSourceIdentity? removedIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent || expected is < 0 or > 1 || expectedRetained is < 0 or > 1
            || pages.Length != 1 || pages[0].AnnotationOrder.Length != expectedRetained)
            throw operation.UnsupportedSanitization("I65-hidden-text-annotation-unsupported");
        if (expected == 0)
        {
            if (expectedRetained != 0 || retainedIdentity is not null || removedIdentity is not null)
                throw operation.UnsupportedSanitization("I65-hidden-text-annotation-unsupported");
            operation.Work(1);
            return 0;
        }
        if (expectedRetained == 0)
        {
            if (retainedIdentity is not null || removedIdentity is not null)
                throw operation.UnsupportedSanitization("I65-hidden-text-annotation-unsupported");
        }
        else
        {
            if (retainedIdentity is not { } retained || removedIdentity is not { } removed || retained == removed)
                throw operation.UnsupportedSanitization("I65-hidden-popup-annotation-unsupported");
            CopiedPdfObject? text = null;
            int matches = 0;
            foreach (var batch in RedactionBatches()) foreach (var slot in batch.AnnotationSlots)
            {
                operation.Work(1);
                if (slot.SourceObject != retained.Object || slot.SourceGeneration != retained.Generation) continue;
                if (slot.Info is not PdfTextAnnotationInfo || slot.Annotation is null)
                    throw operation.UnsupportedSanitization("I65-hidden-popup-annotation-unsupported");
                text = slot.Annotation;
                matches++;
            }
            if (matches != 1 || text is null)
                throw operation.UnsupportedSanitization("I65-hidden-popup-annotation-unsupported");
            var output = text.FormOutputValue ?? text.Value;
            if (output.Kind != CopiedPdfKind.Dictionary)
                throw operation.UnsupportedSanitization("I65-hidden-popup-annotation-unsupported");
            foreach (var entry in output.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, "Popup", operation.Work))
                    throw operation.UnsupportedSanitization("I65-hidden-popup-annotation-unsupported");
            }
            sanitizationHiddenPopupIdentity = removed;
        }
        operation.Work(1);
        return expected;
    }

    internal int AuditSanitizationHiddenTextFieldRemoval(PdfRedactionSourceIdentity? fieldIdentity,
        PdfRedactionSourceIdentity? widgetIdentity, PdfRedactionSourceIdentity? childIdentity = null,
        PdfRedactionSourceIdentity? grandchildIdentity = null,
        PdfRedactionSourceIdentity[]? fieldChainIdentities = null, int fieldTerminalCount = 1,
        PdfSanitizationRichValueStreamIdentity[]? fieldChainRichValueStreamIdentities = null,
        PdfSanitizationTextWidgetRootIdentity[]? widgetedTextRootIdentities = null,
        PdfRedactionSourceIdentity? secondWidgetIdentity = null)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
        if (fieldIdentity is null && widgetIdentity is null && secondWidgetIdentity is null
            && childIdentity is null && grandchildIdentity is null
            && (fieldChainIdentities is null || fieldChainIdentities.Length == 0)) return 0;
        if (fieldChainIdentities is { Length: > 0 } && (fieldTerminalCount < 1 || fieldTerminalCount > fieldChainIdentities.Length + 1))
            throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
        if (fieldIdentity is not { } field || widgetIdentity is { } associatedWidget && field == associatedWidget
            || secondWidgetIdentity is { } secondWidgetValue
                && (widgetIdentity is not { } firstWidget || field == secondWidgetValue || firstWidget == secondWidgetValue
                    || childIdentity == secondWidgetValue || grandchildIdentity == secondWidgetValue)
            || childIdentity is { } child && (child == field || grandchildIdentity is { } grandchild && child == grandchild)
            || grandchildIdentity is { } terminal && (terminal == field || widgetIdentity is { } widget && terminal == widget)
            || pages.Length == 0 || widgetedTextRootIdentities is null && pages.Length != 1)
            throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
        for (int pageIndex = 0; pageIndex < pages.Length; pageIndex++)
        {
            operation.Work(1);
            if (pages[pageIndex].AnnotationOrder.Length != 0
                || pages[pageIndex].Geometry?.MediaBox != new PdfPageBox(0, 0, 200, 100)
                || pages[pageIndex].Copied is not { } copied
                || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
                || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
                throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
        }
        if (fieldChainIdentities is { } chain)
        {
            for (int i = 0; i < chain.Length; i++)
            {
                operation.Work(1);
                var identity = chain[i];
                if (identity == field || widgetIdentity is { } chainWidget && identity == chainWidget
                    || secondWidgetIdentity is { } secondWidgetChainIdentity && identity == secondWidgetChainIdentity
                    || childIdentity is { } chainChild && identity == chainChild
                    || grandchildIdentity is { } chainGrandchild && identity == chainGrandchild)
                    throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (identity == chain[previous])
                        throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                }
            }
        }
        if (fieldChainRichValueStreamIdentities is { } chainStreams)
        {
            for (int i = 0; i < chainStreams.Length; i++)
            {
                operation.Work(1);
                var pair = chainStreams[i];
                bool fieldFound = pair.Field == field
                    || childIdentity is { } childField && pair.Field == childField
                    || grandchildIdentity is { } grandchildField && pair.Field == grandchildField
                    || ChainContains(pair.Field.Object, pair.Field.Generation)
                    || WidgetedTextRootFieldContains(pair.Field.Object, pair.Field.Generation);
                if (!fieldFound || pair.Field == pair.Stream
                    || pair.Stream == field || widgetIdentity is { } widgetOwner && pair.Stream == widgetOwner
                    || secondWidgetIdentity is { } secondWidgetStreamOwner && pair.Stream == secondWidgetStreamOwner
                    || childIdentity is { } childOwner && pair.Stream == childOwner
                    || grandchildIdentity is { } grandchildOwner && pair.Stream == grandchildOwner
                    || ChainContains(pair.Stream.Object, pair.Stream.Generation)
                    || WidgetedTextRootContains(pair.Stream.Object, pair.Stream.Generation))
                    throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (pair.Field == chainStreams[previous].Field
                        || pair.Stream == chainStreams[previous].Stream)
                        throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                }
            }
        }
        if (widgetedTextRootIdentities is { } widgetedTextRoots)
        {
            if (widgetedTextRoots.Length < 1 || widgetedTextRoots[0].Fields.Length < 1
                || widgetedTextRoots[0].Fields[0] != field || widgetIdentity is not { } rootFirstWidget
                || widgetedTextRoots[0].Widgets.Length < 1 || widgetedTextRoots[0].Widgets[0] != rootFirstWidget
                || childIdentity is { } firstChild && (widgetedTextRoots[0].Fields.Length < 2
                    || widgetedTextRoots[0].Fields[1] != firstChild)
                || grandchildIdentity is { } firstGrandchild && (widgetedTextRoots[0].Fields.Length < 3
                    || widgetedTextRoots[0].Fields[2] != firstGrandchild)
                || secondWidgetIdentity is { } secondWidget
                    && (widgetedTextRoots[0].Widgets.Length < 2
                        || widgetedTextRoots[0].Widgets[1] != secondWidget))
                throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
            for (int i = 0; i < widgetedTextRoots.Length; i++)
            {
                operation.Work(1);
                var pair = widgetedTextRoots[i];
                if (pair.Fields.Length < 1 || pair.Widgets.Length < 1)
                    throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                for (int fieldIndex = 0; fieldIndex < pair.Fields.Length; fieldIndex++)
                {
                    operation.Work(1);
                    for (int priorField = 0; priorField < fieldIndex; priorField++)
                    {
                        operation.Work(1);
                        if (pair.Fields[fieldIndex] == pair.Fields[priorField])
                            throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                    }
                    for (int widgetIndex = 0; widgetIndex < pair.Widgets.Length; widgetIndex++)
                    {
                        operation.Work(1);
                        if (pair.Fields[fieldIndex] == pair.Widgets[widgetIndex])
                            throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                    }
                }
                for (int widgetIndex = 0; widgetIndex < pair.Widgets.Length; widgetIndex++)
                {
                    operation.Work(1);
                    for (int priorWidget = 0; priorWidget < widgetIndex; priorWidget++)
                    {
                        operation.Work(1);
                        if (pair.Widgets[widgetIndex] == pair.Widgets[priorWidget])
                            throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                    }
                }
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    var prior = widgetedTextRoots[previous];
                    foreach (var currentIdentity in Identities(pair))
                        foreach (var priorIdentity in Identities(prior))
                        {
                            operation.Work(1);
                            if (currentIdentity == priorIdentity)
                                throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
                        }
                }
            }
        }
        foreach (var batch in RedactionBatches())
        {
            operation.Work(1);
            if (batch.FormWidgets.Length != 0 || batch.FormSnapshot is { Fields.Count: > 0 })
                throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
            foreach (var obj in batch.Objects)
            {
                operation.Work(1);
                if (obj.SourceObject is not { } sourceObject
                    || sourceObject == field.Object && obj.SourceGeneration == field.Generation
                    || childIdentity is { } childOwner
                        && sourceObject == childOwner.Object && obj.SourceGeneration == childOwner.Generation
                    || grandchildIdentity is { } grandchildOwner
                        && sourceObject == grandchildOwner.Object && obj.SourceGeneration == grandchildOwner.Generation
                    || ChainContains(sourceObject, obj.SourceGeneration)
                    || widgetIdentity is { } widgetOwner
                        && sourceObject == widgetOwner.Object && obj.SourceGeneration == widgetOwner.Generation
                    || secondWidgetIdentity is { } secondWidgetBatchOwner
                        && sourceObject == secondWidgetBatchOwner.Object && obj.SourceGeneration == secondWidgetBatchOwner.Generation
                    || WidgetedTextRootContains(sourceObject, obj.SourceGeneration)
                    || StreamContains(sourceObject, obj.SourceGeneration))
                    throw operation.UnsupportedSanitization("I65-hidden-text-field-unsupported");
            }
        }
        operation.Work(1);
        return widgetedTextRootIdentities is { Length: > 0 } ? widgetedTextRootIdentities.Length
            : fieldChainIdentities is { Length: > 0 } ? fieldTerminalCount : 1;

        bool WidgetedTextRootContains(long objectNumber, int generation)
        {
            if (widgetedTextRootIdentities is not { } widgetedRoots) return false;
            foreach (var pair in widgetedRoots)
            {
                operation.Work(1);
                foreach (var identity in Identities(pair))
                {
                    operation.Work(1);
                    if (identity.Object == objectNumber && identity.Generation == generation) return true;
                }
            }
            return false;
        }

        bool WidgetedTextRootFieldContains(long objectNumber, int generation)
        {
            if (widgetedTextRootIdentities is not { } widgetedRoots) return false;
            foreach (var pair in widgetedRoots)
            {
                operation.Work(1);
                foreach (var identity in pair.Fields)
                {
                    operation.Work(1);
                    if (identity.Object == objectNumber && identity.Generation == generation) return true;
                }
            }
            return false;
        }

        bool ChainContains(long objectNumber, int generation)
        {
            if (fieldChainIdentities is not { } chain) return false;
            foreach (var identity in chain)
            {
                operation.Work(1);
                if (identity.Object == objectNumber && identity.Generation == generation) return true;
            }
            return false;
        }

        bool StreamContains(long objectNumber, int generation)
        {
            if (fieldChainRichValueStreamIdentities is not { } streams) return false;
            foreach (var pair in streams)
            {
                operation.Work(1);
                if (pair.Stream.Object == objectNumber && pair.Stream.Generation == generation) return true;
            }
            return false;
        }

        static IEnumerable<PdfRedactionSourceIdentity> Identities(PdfSanitizationTextWidgetRootIdentity root)
        {
            foreach (var field in root.Fields) yield return field;
            foreach (var widget in root.Widgets) yield return widget;
        }
    }

    internal int AuditSanitizationHiddenButtonFieldRemoval(PdfRedactionSourceIdentity? fieldIdentity,
        PdfRedactionSourceIdentity? widgetIdentity = null,
        PdfRedactionSourceIdentity[]? fieldRootIdentities = null,
        PdfSanitizationButtonWidgetIdentity[]? widgetedRootIdentities = null,
        PdfRedactionSourceIdentity? childIdentity = null)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
        if (fieldIdentity is null && widgetIdentity is null && childIdentity is null
            && fieldRootIdentities is not { Length: > 0 }
            && widgetedRootIdentities is not { Length: > 0 }) return 0;
        bool hasWidgetedRoots = widgetedRootIdentities is { Length: > 0 };
        if ((hasWidgetedRoots
                ? widgetedRootIdentities!.Length < 2 || fieldIdentity is not null || widgetIdentity is not null
                    || fieldRootIdentities is not null || childIdentity is not null
                : fieldIdentity is null || widgetIdentity is not null && fieldRootIdentities is not null
                    || childIdentity is { } childField && (widgetIdentity is null || fieldRootIdentities is not null
                        || childField == fieldIdentity || childField == widgetIdentity))
            || pages.Length != 1 || pages[0].AnnotationOrder.Length != 0
            || pages[0].Geometry?.MediaBox != new PdfPageBox(0, 0, 200, 100)
            || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
        if (widgetedRootIdentities is { } widgetedRoots)
        {
            for (int i = 0; i < widgetedRoots.Length; i++)
            {
                operation.Work(1);
                var pair = widgetedRoots[i];
                if (pair.Field == pair.Widget || pair.Child is { } childInWidgetPair
                    && (childInWidgetPair == pair.Field || childInWidgetPair == pair.Widget))
                    throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    var prior = widgetedRoots[previous];
                    if (pair.Field == prior.Field || pair.Widget == prior.Widget
                        || pair.Field == prior.Widget || pair.Widget == prior.Field
                        || prior.Child is { } priorChildReference
                            && (pair.Field == priorChildReference || pair.Widget == priorChildReference)
                        || pair.Child is { } currentChild && (currentChild == prior.Field
                            || currentChild == prior.Widget || currentChild == prior.Child)
                        || prior.Child is { } priorChild && (priorChild == pair.Field || priorChild == pair.Widget))
                        throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
                }
            }
        }
        if (widgetIdentity is { } widgetIdentityValue && fieldIdentity == widgetIdentityValue)
            throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
        if (childIdentity is { } childIdentityValue
            && (childIdentityValue == fieldIdentity || childIdentityValue == widgetIdentity))
            throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
        if (fieldRootIdentities is { } roots)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                operation.Work(1);
                if (fieldIdentity is { } first && roots[i] == first)
                    throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
                if (widgetIdentity is { } rootWidgetIdentity && roots[i] == rootWidgetIdentity)
                    throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (roots[i] == roots[previous])
                        throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
                }
            }
        }
        foreach (var batch in RedactionBatches())
        {
            operation.Work(1);
            if (batch.FormWidgets.Length != 0 || batch.FormSnapshot is { Fields.Count: > 0 })
                throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
            foreach (var obj in batch.Objects)
            {
                operation.Work(1);
                if (obj.SourceObject is not { } sourceObject
                    || fieldIdentity is { } field && sourceObject == field.Object && obj.SourceGeneration == field.Generation
                    || widgetIdentity is { } widget && sourceObject == widget.Object && obj.SourceGeneration == widget.Generation
                    || childIdentity is { } child && sourceObject == child.Object && obj.SourceGeneration == child.Generation
                    || ButtonRootContains(sourceObject, obj.SourceGeneration)
                    || WidgetedButtonRootContains(sourceObject, obj.SourceGeneration))
                    throw operation.UnsupportedSanitization("I65-hidden-button-field-unsupported");
            }
        }
        operation.Work(1);
        return widgetedRootIdentities is { Length: > 0 } ? widgetedRootIdentities.Length
            : fieldRootIdentities is { Length: > 0 } ? fieldRootIdentities.Length + 1 : 1;

        bool ButtonRootContains(long objectNumber, int generation)
        {
            if (fieldRootIdentities is not { } identities) return false;
            foreach (var identity in identities)
            {
                operation.Work(1);
                if (identity.Object == objectNumber && identity.Generation == generation) return true;
            }
            return false;
        }

        bool WidgetedButtonRootContains(long objectNumber, int generation)
        {
            if (widgetedRootIdentities is not { } identities) return false;
            foreach (var pair in identities)
            {
                operation.Work(1);
                if (pair.Field.Object == objectNumber && pair.Field.Generation == generation
                    || pair.Widget.Object == objectNumber && pair.Widget.Generation == generation
                    || pair.Child is { } child && child.Object == objectNumber && child.Generation == generation) return true;
            }
            return false;
        }
    }

    internal int AuditSanitizationHiddenChoiceFieldRemoval(PdfRedactionSourceIdentity? fieldIdentity,
        PdfRedactionSourceIdentity? widgetIdentity,
        PdfRedactionSourceIdentity[]? fieldRootIdentities = null,
        PdfRedactionSourceIdentity? richValueStreamIdentity = null,
        PdfSanitizationRichValueStreamIdentity[]? rootRichValueStreamIdentities = null,
        PdfSanitizationButtonWidgetIdentity[]? widgetedRootIdentities = null)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
        if (fieldIdentity is null && widgetIdentity is null && fieldRootIdentities is not { Length: > 0 }
            && richValueStreamIdentity is null && rootRichValueStreamIdentities is not { Length: > 0 }
            && widgetedRootIdentities is not { Length: > 0 }) return 0;
        bool hasWidgetedRoots = widgetedRootIdentities is { Length: > 0 };
        if ((hasWidgetedRoots
                ? fieldIdentity is not null || widgetIdentity is not null || fieldRootIdentities is not null
                : fieldIdentity is null && (widgetIdentity is not null || fieldRootIdentities is not { Length: > 0 }))
            || pages.Length != 1 || pages[0].AnnotationOrder.Length != 0
            || pages[0].Geometry?.MediaBox != new PdfPageBox(0, 0, 200, 100)
            || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
        if (hasWidgetedRoots && (widgetedRootIdentities!.Length < 2 || fieldIdentity is not null
                || widgetIdentity is not null || fieldRootIdentities is not null
                || richValueStreamIdentity is not null || rootRichValueStreamIdentities is not null))
            throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
        if (fieldIdentity is { } field && (widgetIdentity is { } associatedWidget && field == associatedWidget
            || richValueStreamIdentity is { } richStream && field == richStream))
            throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
        if (richValueStreamIdentity is { } stream && widgetIdentity is { } widget && stream == widget)
            throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
        if (rootRichValueStreamIdentities is { } richStreams)
        {
            if (fieldRootIdentities is not { Length: > 0 } rootIdentities
                || richStreams.Length == 0)
                throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
            for (int i = 0; i < richStreams.Length; i++)
            {
                operation.Work(1);
                var pair = richStreams[i];
                bool foundField = fieldIdentity == pair.Field;
                foreach (var root in rootIdentities)
                {
                    operation.Work(1);
                    if (root == pair.Field) foundField = true;
                    if (root == pair.Stream)
                        throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                }
                if (!foundField || pair.Field == pair.Stream
                    || fieldIdentity == pair.Stream
                    || richValueStreamIdentity == pair.Stream
                    || widgetIdentity == pair.Stream)
                    throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (richStreams[previous].Field == pair.Field
                        || richStreams[previous].Stream == pair.Stream)
                        throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                }
            }
        }
        if (widgetedRootIdentities is { } widgetedRoots)
        {
            for (int i = 0; i < widgetedRoots.Length; i++)
            {
                operation.Work(1);
                var pair = widgetedRoots[i];
                if (pair.Field == pair.Widget)
                    throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    var prior = widgetedRoots[previous];
                    if (pair.Field == prior.Field || pair.Widget == prior.Widget
                        || pair.Field == prior.Widget || pair.Widget == prior.Field)
                        throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                }
            }
        }
        if (fieldRootIdentities is { } roots)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                operation.Work(1);
                if (fieldIdentity is { } first && roots[i] == first)
                    throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                if (richValueStreamIdentity is { } streamOwner && roots[i] == streamOwner)
                    throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (roots[i] == roots[previous])
                        throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
                }
            }
        }
        foreach (var batch in RedactionBatches())
        {
            operation.Work(1);
            if (batch.FormWidgets.Length != 0 || batch.FormSnapshot is { Fields.Count: > 0 })
                throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
            foreach (var obj in batch.Objects)
            {
                operation.Work(1);
                if (obj.SourceObject is not { } sourceObject
                    || fieldIdentity is { } fieldOwner
                        && sourceObject == fieldOwner.Object && obj.SourceGeneration == fieldOwner.Generation
                    || widgetIdentity is { } widgetOwner
                        && sourceObject == widgetOwner.Object && obj.SourceGeneration == widgetOwner.Generation
                    || richValueStreamIdentity is { } richOwner
                        && sourceObject == richOwner.Object && obj.SourceGeneration == richOwner.Generation
                    || RootRichValueStreamContains(sourceObject, obj.SourceGeneration)
                    || ChoiceRootContains(sourceObject, obj.SourceGeneration)
                    || WidgetedChoiceRootContains(sourceObject, obj.SourceGeneration))
                    throw operation.UnsupportedSanitization("I65-hidden-choice-field-unsupported");
            }
        }
        operation.Work(1);
        return widgetedRootIdentities is { Length: > 0 } ? widgetedRootIdentities.Length
            : fieldRootIdentities is { Length: > 0 } ? fieldRootIdentities.Length + 1 : 1;

        bool ChoiceRootContains(long objectNumber, int generation)
        {
            if (fieldRootIdentities is not { } identities) return false;
            foreach (var identity in identities)
            {
                operation.Work(1);
                if (identity.Object == objectNumber && identity.Generation == generation) return true;
            }
            return false;
        }

        bool RootRichValueStreamContains(long objectNumber, int generation)
        {
            if (rootRichValueStreamIdentities is not { } identities) return false;
            foreach (var identity in identities)
            {
                operation.Work(1);
                if (identity.Stream.Object == objectNumber && identity.Stream.Generation == generation) return true;
            }
            return false;
        }

        bool WidgetedChoiceRootContains(long objectNumber, int generation)
        {
            if (widgetedRootIdentities is not { } identities) return false;
            foreach (var pair in identities)
            {
                operation.Work(1);
                if (pair.Field.Object == objectNumber && pair.Field.Generation == generation
                    || pair.Widget.Object == objectNumber && pair.Widget.Generation == generation) return true;
            }
            return false;
        }
    }

    internal void AuditSanitizationHiddenMixedFormRootsRemoval(PdfRedactionSourceIdentity[] identities,
        PdfSanitizationRichValueStreamIdentity[]? richValueStreamIdentities = null)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent || identities.Length < 2 || pages.Length != 1
            || pages[0].AnnotationOrder.Length != 0
            || pages[0].Geometry?.MediaBox != new PdfPageBox(0, 0, 200, 100)
            || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");

        for (int i = 0; i < identities.Length; i++)
        {
            operation.Work(1);
            for (int previous = 0; previous < i; previous++)
            {
                operation.Work(1);
                if (identities[i] == identities[previous])
                    throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
            }
        }
        if (richValueStreamIdentities is { Length: > 0 } streamIdentities)
        {
            for (int i = 0; i < streamIdentities.Length; i++)
            {
                operation.Work(1);
                var pair = streamIdentities[i];
                bool fieldFound = false;
                for (int fieldIndex = 0; fieldIndex < identities.Length; fieldIndex++)
                {
                    operation.Work(1);
                    if (pair.Field == identities[fieldIndex]) fieldFound = true;
                    if (pair.Stream == identities[fieldIndex])
                        throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
                }
                if (!fieldFound || pair.Field == pair.Stream)
                    throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (pair.Field == streamIdentities[previous].Field
                        || pair.Stream == streamIdentities[previous].Stream)
                        throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
                }
            }
        }
        foreach (var batch in RedactionBatches())
        {
            operation.Work(1);
            if (batch.FormWidgets.Length != 0 || batch.FormSnapshot is { Fields.Count: > 0 })
                throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
            foreach (var obj in batch.Objects)
            {
                operation.Work(1);
                for (int i = 0; i < identities.Length; i++)
                {
                    operation.Work(1);
                    if (obj.SourceObject == identities[i].Object
                        && obj.SourceGeneration == identities[i].Generation)
                        throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
                }
                if (richValueStreamIdentities is not null)
                    for (int i = 0; i < richValueStreamIdentities.Length; i++)
                    {
                        operation.Work(1);
                        var stream = richValueStreamIdentities[i].Stream;
                        if (obj.SourceObject == stream.Object && obj.SourceGeneration == stream.Generation)
                            throw operation.UnsupportedSanitization("I65-hidden-mixed-form-roots-unsupported");
                    }
            }
        }
        operation.Work(1);
    }

    internal int AuditSanitizationHiddenPageTextRemoval(PdfRedactionSourceIdentity? removedIdentity,
        PdfRedactionSourceIdentity? fontIdentity, PdfRedactionSourceIdentity? descendantFontIdentity,
        PdfRedactionSourceIdentity[]? fontClosureIdentities,
        PdfRedactionSourceIdentity? contentsArrayIdentity,
        PdfRedactionSourceIdentity? companionIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        if (removedIdentity is not { } removed)
        {
            if (fontIdentity is not null || descendantFontIdentity is not null || fontClosureIdentities is { Length: > 0 }
                || contentsArrayIdentity is not null || companionIdentity is not null)
                throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
            return 0;
        }
        if (pages.Length != 1 || redactionContents is not { Length: 1 }
            || redactionContents[0] is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        if (fontIdentity is not { } font || font == removed
            || descendantFontIdentity == removed || descendantFontIdentity == font
            || pages[0].Copied is not { Resources: { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 } })
            throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        var captured = new HashSet<(long Object, int Generation)> { (removed.Object, removed.Generation), (font.Object, font.Generation) };
        if (descendantFontIdentity is { } descendantIdentity && !captured.Add((descendantIdentity.Object, descendantIdentity.Generation)))
            throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        if (fontClosureIdentities is not null)
            foreach (var identity in fontClosureIdentities)
                if (!captured.Add((identity.Object, identity.Generation)))
                    throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        if (contentsArrayIdentity is { } arrayIdentity && !captured.Add((arrayIdentity.Object, arrayIdentity.Generation))
            || companionIdentity is { } companionIdentityValue && !captured.Add((companionIdentityValue.Object, companionIdentityValue.Generation)))
            throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject is not { } sourceObject
                || captured.Contains((sourceObject, obj.SourceGeneration)))
                throw operation.UnsupportedSanitization("I65-hidden-page-text-unsupported");
        }
        operation.Work(1);
        return 1;
    }

    internal int AuditSanitizationHiddenOptionalFormRemoval(PdfRedactionSourceIdentity? contentIdentity,
        PdfRedactionSourceIdentity? formIdentity, PdfRedactionSourceIdentity? contentsArrayIdentity,
        PdfRedactionSourceIdentity? companionIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-optional-content-form-unsupported");
        if (contentIdentity is null && formIdentity is null && contentsArrayIdentity is null
            && companionIdentity is null) return 0;
        if (contentIdentity is not { } content || formIdentity is not { } form || content == form
            || contentsArrayIdentity is { } contentsArray && (contentsArray == content || contentsArray == form)
            || companionIdentity is { } companion && (companion == content || companion == form
                || contentsArrayIdentity is { } arrayIdentity && companion == arrayIdentity)
            || pages.Length != 1 || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-optional-content-form-unsupported");
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == content.Object && obj.SourceGeneration == content.Generation
                || obj.SourceObject == form.Object && obj.SourceGeneration == form.Generation
                || contentsArrayIdentity is { } contentsArrayOwner
                && obj.SourceObject == contentsArrayOwner.Object && obj.SourceGeneration == contentsArrayOwner.Generation
                || companionIdentity is { } companionOwner
                && obj.SourceObject == companionOwner.Object && obj.SourceGeneration == companionOwner.Generation)
                throw operation.UnsupportedSanitization("I65-hidden-optional-content-form-unsupported");
        }
        operation.Work(1);
        removedHiddenOptionalContentFormXObjectOccurrences = 1;
        return removedHiddenOptionalContentFormXObjectOccurrences;
    }

    internal int AuditSanitizationHiddenOptionalImageRemoval(PdfRedactionSourceIdentity? contentIdentity,
        PdfRedactionSourceIdentity? imageIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-hidden-optional-content-image-unsupported");
        if (contentIdentity is null && imageIdentity is null) return 0;
        if (contentIdentity is not { } content || imageIdentity is not { } image || content == image
            || pages.Length != 1 || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-hidden-optional-content-image-unsupported");
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == content.Object && obj.SourceGeneration == content.Generation
                || obj.SourceObject == image.Object && obj.SourceGeneration == image.Generation)
                throw operation.UnsupportedSanitization("I65-hidden-optional-content-image-unsupported");
        }
        operation.Work(1);
        removedHiddenOptionalContentImageXObjectOccurrences = 1;
        return removedHiddenOptionalContentImageXObjectOccurrences;
    }

    internal int AuditSanitizationTransparentImageRemoval(PdfRedactionSourceIdentity? contentIdentity,
        PdfRedactionSourceIdentity? imageIdentity, PdfRedactionSourceIdentity? maskIdentity)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveHiddenContent)
            throw operation.UnsupportedSanitization("I65-transparent-smask-image-unsupported");
        if (contentIdentity is null && imageIdentity is null && maskIdentity is null) return 0;
        if (contentIdentity is not { } content || imageIdentity is not { } image || content == image
            || maskIdentity is { } maskForEquality && (content == maskForEquality || image == maskForEquality)
            || pages.Length != 1 || pages[0].Copied is not { } copied
            || copied.Resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 }
            || copied.Contents is not { Kind: CopiedPdfKind.Array, Items.Length: 0 })
            throw operation.UnsupportedSanitization("I65-transparent-smask-image-unsupported");
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == content.Object && obj.SourceGeneration == content.Generation
                || obj.SourceObject == image.Object && obj.SourceGeneration == image.Generation
                || maskIdentity is { } maskForAudit && obj.SourceObject == maskForAudit.Object && obj.SourceGeneration == maskForAudit.Generation)
                throw operation.UnsupportedSanitization("I65-transparent-smask-image-unsupported");
        }
        operation.Work(1);
        removedTransparentImageOccurrences = 1;
        return removedTransparentImageOccurrences;
    }


    internal void PrepareFormXmpRemoval(PdfSanitizationFormXObjectXmpSnapshot? profile)
    {
        if (profile is null) return;
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveDocumentMetadata || sanitizationFormXmpRemoval is not null
            || profile.FormObject == profile.MetadataObject || profile.FormObject == profile.PageContentObject
            || profile.MetadataObject == profile.PageContentObject)
            throw operation.UnsupportedSanitization("I65-form-xobject-xmp-unsupported");
        sanitizationFormXmpRemoval = profile;
    }

    internal void PrepareImageXmpRemoval(PdfSanitizationImageXObjectXmpSnapshot? profile)
    {
        if (profile is null) return;
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveDocumentMetadata || sanitizationImageXmpRemoval is not null
            || profile.ImageObject == profile.MetadataObject || profile.ImageObject == profile.PageContentObject
            || profile.MetadataObject == profile.PageContentObject)
            throw operation.UnsupportedSanitization("I65-image-xobject-xmp-unsupported");
        sanitizationImageXmpRemoval = profile;
    }

    internal void PrepareIccProfileXmpRemoval(PdfSanitizationIccProfileXmpSnapshot? profile)
    {
        if (profile is null) return;
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (!operation.RemoveDocumentMetadata || sanitizationIccProfileXmpRemoval is not null
            || profile.ProfileObject == profile.MetadataObject || profile.ProfileObject == profile.PageContentObject
            || profile.MetadataObject == profile.PageContentObject)
            throw operation.UnsupportedSanitization("I65-icc-profile-xmp-unsupported");
        sanitizationIccProfileXmpRemoval = profile;
    }

    internal async ValueTask PreserveSanitizationFileAttachment(PdfDocument source,
        PdfSanitizationFileAttachmentPassThrough retainedSource, CancellationToken token, bool asynchronous)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        if (sanitizationRetainedAttachmentCount >= 2
            || sanitizationRetainedAttachmentCount != 0 && (!operation.RemoveDocumentMetadata || operation.RemoveActionsAndScripts))
            throw operation.UnsupportedSanitization("I65-attachments-unsupported");
        for (var i = 0; i < sanitizationRetainedAttachmentCount; i++)
        {
            operation.Work(1);
            var previous = sanitizationRetainedAttachments[i].Source;
            if (previous.Name == retainedSource.Name || previous.FileSpecification == retainedSource.FileSpecification
                || previous.Annotation == retainedSource.Annotation)
                throw operation.UnsupportedSanitization("I65-attachments-unsupported");
        }
        if (sanitizationRetainedAttachments.Length == 0)
        {
            long storage = checked(64L + ImportArrayStorage(2, 128));
            operation.Reserve(storage);
            try { sanitizationRetainedAttachments = new SanitizationRetainedAttachment[2]; }
            catch { operation.Release(storage); throw; }
            sanitizationRetainedAttachmentStorage = storage;
        }

        var imported = await ImportSanitizationFileAttachment(source, retainedSource.Name, token, asynchronous).ConfigureAwait(false);
        if (imported.FileSpecification.SourceObject != retainedSource.FileSpecification.Object
            || imported.FileSpecification.SourceGeneration != retainedSource.FileSpecification.Generation
            || imported.Payload.SourceObject != retainedSource.Payload.Object
            || imported.Payload.SourceGeneration != retainedSource.Payload.Generation)
            throw operation.UnsupportedSanitization("I65-attachments-unsupported");

        var batch = lastCopiedBatch ?? throw operation.UnsupportedSanitization("I65-attachments-unsupported");
        CopiedPdfObject? annotation = null;
        int matches = 0;
        foreach (var slot in batch.AnnotationSlots)
        {
            operation.Work(1);
            if (slot.SourceObject != retainedSource.Annotation.Object || slot.SourceGeneration != retainedSource.Annotation.Generation
                || slot.Info is not PdfFileAttachmentAnnotationInfo || slot.Annotation is null) continue;
            annotation = slot.Annotation;
            matches++;
        }
        if (matches != 1 || annotation?.FormOutputValue is not { Kind: CopiedPdfKind.Dictionary } output)
            throw operation.UnsupportedSanitization("I65-attachments-unsupported");
        foreach (var entry in output.Entries)
        {
            operation.Work(1);
            if (CopiedKey(entry.Name, "FS", operation.Work))
                throw operation.UnsupportedSanitization("I65-attachments-unsupported");
        }
        operation.Reserve(256 + ImportArrayStorage(output.Entries.Length + 1, 24));
        operation.Work(output.Entries.Length + 1);
        var entries = new CopiedPdfEntry[output.Entries.Length + 1];
        output.Entries.CopyTo(entries, 0);
        entries[^1] = new("FS"u8.ToArray(), new(CopiedPdfKind.Reference, target: imported.FileSpecification));
        annotation.FormOutputValue = new(CopiedPdfKind.Dictionary, entries: entries);
        sanitizationRetainedAttachments[sanitizationRetainedAttachmentCount++] =
            new(retainedSource, imported.FileSpecification, imported.Payload, annotation);
    }

    internal void PrepareMetadataSanitization(PdfRedactionSourceIdentity[] selected)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        operation.Work(selected.Length);
        documentInfo = null;
        documentInfoStorage = 0;
        RetireRedactionSources(selected);
    }

    internal void PrepareAttachmentSanitization(PdfRedactionSourceIdentity[] selected,
        PdfSanitizationTextFieldAssociatedFileIdentity? retainedTextField = null)
    {
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        operation.Work(selected.Length);
        if (retainedTextField is { } retained)
        {
            var owners = retained.Owners ?? [retained.Field];
            var ownerRoots = retained.OwnerRoots;
            var ownerFileCounts = retained.OwnerFileCounts;
            long ownerMappingStorage = checked(16L * (ownerRoots?.Length ?? 0)
                + 4L * (ownerFileCounts?.Length ?? 0));
            if (retained.Fields.Length == 0 || retained.Widgets.Length == 0 || owners.Length == 0 || retained.Field.Object < 0
                || retained.Storage != checked(64L + 16L * retained.Fields.Length + 16L * retained.Widgets.Length
                    + 16L * (owners.Length - 1) + 16L * (retained.Appearances?.Length ?? 0)
                    + ownerMappingStorage))
                throw operation.UnsupportedSanitization("I65-attachments-unsupported");
            if (ownerRoots is not null || ownerFileCounts is not null)
            {
                if (ownerRoots is null || ownerFileCounts is null || ownerRoots.Length != owners.Length
                    || ownerFileCounts.Length != owners.Length)
                    throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                operation.Reserve(checked(64L + 4L * retained.Fields.Length));
                var ownerCountsByRoot = new int[retained.Fields.Length];
                int mappedFileCount = 0;
                for (int ownerIndex = 0; ownerIndex < owners.Length; ownerIndex++)
                {
                    operation.Work(1);
                    var ownerRoot = ownerRoots[ownerIndex];
                    int rootIndex = -1;
                    for (int fieldIndex = 0; fieldIndex < retained.Fields.Length; fieldIndex++)
                    {
                        operation.Work(1);
                        if (retained.Fields[fieldIndex] != ownerRoot) continue;
                        if (rootIndex >= 0) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                        rootIndex = fieldIndex;
                    }
                    if (rootIndex < 0 || ownerFileCounts[ownerIndex] < 1)
                        throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    operation.Work(2);
                    bool ownerIsField = retained.Fields[rootIndex] == owners[ownerIndex];
                    bool ownerIsWidget = retained.Widgets[rootIndex] == owners[ownerIndex];
                    if (ownerIsField == ownerIsWidget)
                        throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    ownerCountsByRoot[rootIndex] = checked(ownerCountsByRoot[rootIndex] + 1);
                    mappedFileCount = checked(mappedFileCount + ownerFileCounts[ownerIndex]);
                }
                for (int rootIndex = 0; rootIndex < ownerCountsByRoot.Length; rootIndex++)
                {
                    operation.Work(1);
                    if (ownerCountsByRoot[rootIndex] is < 1 or > 2)
                        throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                }
                if (mappedFileCount is < 1 || mappedFileCount > operation.MaximumAttachments)
                    throw operation.UnsupportedSanitization("I65-attachments-unsupported");
            }
            int ownerFound = 0;
            for (int fieldIndex = 0; fieldIndex < retained.Fields.Length; fieldIndex++)
            {
                operation.Work(1);
                var identity = retained.Fields[fieldIndex];
                if (identity.Object < 0)
                    throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                bool selectedField = false;
                foreach (var candidate in selected)
                {
                    operation.Work(1);
                    if (candidate == identity) selectedField = true;
                }
                if (selectedField) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                for (int previous = 0; previous < fieldIndex; previous++)
                {
                    operation.Work(1);
                    if (identity == retained.Fields[previous])
                        throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                }
            }
            for (int ownerIndex = 0; ownerIndex < owners.Length; ownerIndex++)
            {
                operation.Work(1);
                var owner = owners[ownerIndex];
                bool ownerIsRetainedObject = false;
                foreach (var field in retained.Fields)
                {
                    operation.Work(1);
                    if (field == owner) ownerIsRetainedObject = true;
                }
                foreach (var widget in retained.Widgets)
                {
                    operation.Work(1);
                    if (widget == owner) ownerIsRetainedObject = true;
                }
                if (owner.Object < 0 || !ownerIsRetainedObject)
                    throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                for (int previous = 0; previous < ownerIndex; previous++)
                {
                    operation.Work(1);
                    if (owner == owners[previous]) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                }
                ownerFound += ownerIsRetainedObject ? 1 : 0;
            }
            if (ownerFound != owners.Length)
                throw operation.UnsupportedSanitization("I65-attachments-unsupported");
            for (int i = 0; i < retained.Widgets.Length; i++)
            {
                operation.Work(1);
                var identity = retained.Widgets[i];
                bool selectedField = false, selectedWidget = false;
                foreach (var candidate in selected)
                {
                    operation.Work(1);
                    if (candidate == retained.Field) selectedField = true;
                    if (candidate == identity) selectedWidget = true;
                }
                if (identity.Object < 0 || identity == retained.Field
                    || selectedField || selectedWidget)
                    throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                foreach (var fieldIdentity in retained.Fields)
                {
                    operation.Work(1);
                    if (identity == fieldIdentity)
                        throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                }
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Work(1);
                    if (identity == retained.Widgets[previous])
                        throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                }
            }
            if (retained.Appearances is { } appearances)
                for (int i = 0; i < appearances.Length; i++)
                {
                    operation.Work(1);
                    var identity = appearances[i];
                    if (identity.Object < 0) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    foreach (var candidate in selected)
                    {
                        operation.Work(1);
                        if (candidate == identity) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    }
                    foreach (var field in retained.Fields)
                    {
                        operation.Work(1);
                        if (identity == field) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    }
                    foreach (var widget in retained.Widgets)
                    {
                        operation.Work(1);
                        if (identity == widget) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    }
                    for (int previous = 0; previous < i; previous++)
                    {
                        operation.Work(1);
                        if (identity == appearances[previous]) throw operation.UnsupportedSanitization("I65-attachments-unsupported");
                    }
                }
            sanitizationRetainedTextField = retained;
        }
        if (redactionRetired.Length == 0) { RetireRedactionSources(selected); return; }
        operation.Reserve(checked(64L + 40L * (redactionRetired.Length + selected.Length)));
        var retiredIdentities = new HashSet<PdfRedactionSourceIdentity>();
        foreach (var identity in redactionRetired) { operation.Work(1); retiredIdentities.Add(identity); }
        foreach (var identity in selected) { operation.Work(1); retiredIdentities.Add(identity); }
        var merged = new PdfRedactionSourceIdentity[retiredIdentities.Count]; int index = 0;
        foreach (var identity in retiredIdentities) { operation.Work(1); merged[index++] = identity; }
        redactionRetired = merged;
    }

    internal void PreserveSanitizationMetadata(byte[]? packet)
    {
        if (packet is null) return;
        var operation = redactionParent as IPdfSanitizationOperation
            ?? throw new InvalidOperationException("Sanitization candidate is not active.");
        long storage = ImportArrayStorage(packet.Length, 1);
        operation.Rewritten(packet.LongLength);
        operation.Reserve(storage);
        operation.Work(packet.Length);
        var retained = new byte[packet.Length];
        packet.AsSpan().CopyTo(retained);
        xmpPacket = retained;
        xmpPacketStorage = storage;
        liveStorage = checked(liveStorage + storage);
        redactionOwners.Add(retained);
    }
}
