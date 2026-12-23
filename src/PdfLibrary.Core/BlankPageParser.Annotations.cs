namespace PdfLibrary;

// Sanitizer-only marker. It is never produced by ordinary Open/GetAnnotations.
internal sealed class PdfFileAttachmentAnnotationInfo(PdfAnnotationCommonInfo common) : PdfAnnotationInfo(common) { }

internal sealed partial class BlankPageParser
{
    private List<Reference>? sanitizationAnnotationMetadataReferences;
    private long sanitizationAnnotationMetadataStorage;
    private int sanitizationAnnotationMetadataOwnerOccurrences;
    private System.Collections.Generic.Dictionary<Reference, Reference>? sanitizationWidgetXmpMetadataOwners;
    private long sanitizationWidgetXmpStorage;
    private Action<long>? annotationGeometryObserver;
    private Action<long>? annotationCommandObserver;
    private PdfRedactionSourceIdentity? redactionAppearanceAnnotation;
    private sealed record SourceAnnotationPage(Value[] Originals, Dictionary[] Dictionaries, PdfAnnotationInfo[] Items,
        int[] LinkIndexes, bool[] InertOptionalContent, bool[] RemovedHiddenContent);
    private PdfException AnnotationMalformed(long origin) => new("MalformedInput", budget.OperationName, featureId: "PDF-043", sourceOffset: origin);
    private PdfException AnnotationUnsupported(long origin) => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-043", sourceOffset: origin);

    private async ValueTask<bool> CaptureSanitizationAnnotationXmp(SourceNavigationContext context, Dictionary annotation, Value annotationEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount, int pageCount, string subtype, Reference pageReference,
        int pageIndex, long origin, bool asynchronous)
    {
        bool hasMetadata = TryGet(annotation, "Metadata", out var raw);
        if (!sanitizationMetadataSelected) return false;
        if (!hasMetadata && subtype is not ("FreeText" or "Caret" or "Redact")) return false;
        if (subtype == "Popup")
            return await CaptureSanitizationPopupXmp(annotation, annotationEntry, raw, pageEntries,
                annotationCount, pageCount, pageReference, origin, asynchronous).ConfigureAwait(false);
        if (subtype == "Widget")
        {
            if (annotationEntry is Reference widgetReference
                && sanitizationWidgetXmpMetadataOwners is { } widgetMetadataOwners
                && widgetMetadataOwners.TryGetValue(widgetReference, out var widgetMetadataReference)
                && raw is Reference rawWidgetMetadataReference
                && widgetMetadataReference == rawWidgetMetadataReference)
                return true;
            throw AnnotationUnsupported(origin);
        }
        if (subtype == "Link")
        {
            if (pageCount == 1)
            {
                if (pageIndex != 0 || context.Pages.Count != 1 || annotationCount != 1
                    || sanitizationAttachmentsSelected
                    || pageEntries is not { Count: 1 } || annotationEntry is not Reference annotationReference
                    || !AnnotationReference(annotation, "P", pageReference)
                    || !TryGet(annotation, "A", out var rawAction) || rawAction is not Dictionary action
                    || action.Items.Count != 2
                    || !TryGet(action, "S", out var actionKind) || actionKind is not Name actionName
                    || !Matches(actionName.Bytes, "URI")
                    || !TryGet(action, "URI", out var rawUri) || rawUri is not Text uriText
                    || SourceNavigationText(context, uriText) != "https://example.invalid/retained"
                    || !TryGet(annotation, "Rect", out var rawUriRectangle)
                    || rawUriRectangle is not Array { Items.Count: 4 } uriRectangle
                    || uriRectangle.Items[0] is not Number { Integer: 10 }
                    || uriRectangle.Items[1] is not Number { Integer: 20 }
                    || uriRectangle.Items[2] is not Number { Integer: 80 }
                    || uriRectangle.Items[3] is not Number { Integer: 40 }
                    || !TryGet(annotation, "F", out var rawUriFlags)
                    || rawUriFlags is not Number { Integer: 4 }
                    || !TryGet(annotation, "Contents", out var rawUriContents)
                    || rawUriContents is not Text uriContents
                    || SourceNavigationText(context, uriContents) != "Retained URI metadata Link"
                    || raw is not Reference uriMetadataReference
                    || uriMetadataReference == annotationReference || uriMetadataReference == pageReference)
                    throw AnnotationUnsupported(origin);

                var uriPage = context.Pages[0].Dictionary;
                if (!TryGet(uriPage, "Resources", out var rawUriResources)
                    || rawUriResources is not Dictionary { Items.Count: 0 }
                    || !TryGet(uriPage, "Contents", out var rawUriPageContents)
                    || rawUriPageContents is not Reference uriPageContent)
                    throw AnnotationUnsupported(origin);
                var uriContent = asynchronous
                    ? await ReadImportObjectAsync(uriPageContent).ConfigureAwait(false)
                    : ReadImportObject(uriPageContent);
                if (!uriContent.Stream || uriContent.Length != 0
                    || uriContent.Value is not Dictionary { Items.Count: 1 } uriContentDictionary
                    || !TryGet(uriContentDictionary, "Length", out var uriContentLength)
                    || uriContentLength is not Number { Integer: 0 })
                    throw AnnotationUnsupported(origin);

                int singlePageMetadataOwners = 0;
                for (int i = 0; i < annotation.Items.Count; i++)
                {
                    var entry = annotation.Items.ElementAt(i);
                    budget.Work(1, origin);
                    bool known = Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                        || Matches(entry.Key, "Rect") || Matches(entry.Key, "P") || Matches(entry.Key, "F")
                        || Matches(entry.Key, "Contents")
                        || Matches(entry.Key, "A") || Matches(entry.Key, "Metadata");
                    if (!known) throw AnnotationUnsupported(origin);
                    for (int j = 0; j < i; j++)
                    {
                        budget.Work(1, origin);
                        if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                            throw AnnotationUnsupported(origin);
                    }
                    if (Matches(entry.Key, "Metadata")) singlePageMetadataOwners++;
                }
                if (annotation.Items.Count != 8 || singlePageMetadataOwners != 1)
                    throw AnnotationUnsupported(origin);

                for (int i = 0; i < action.Items.Count; i++)
                {
                    budget.Work(1, origin);
                    if (!Matches(action.Items.ElementAt(i).Key, "S") && !Matches(action.Items.ElementAt(i).Key, "URI"))
                        throw AnnotationUnsupported(origin);
                    for (int j = 0; j < i; j++)
                    {
                        budget.Work(1, origin);
                        if (action.Items.ElementAt(i).Key.AsSpan().SequenceEqual(action.Items.ElementAt(j).Key))
                            throw AnnotationUnsupported(origin);
                    }
                }

                CaptureSanitizationAnnotationMetadataReference(uriMetadataReference, origin);
                return true;
            }

            if (pageCount != 2 || pageIndex != 0 || context.Pages.Count != 2
                || annotationCount != 1 || pageEntries is null || pageEntries.Count != 1
                || annotationEntry is not Reference || raw is not Reference destinationMetadataReference)
                throw AnnotationUnsupported(origin);

            int pageOneAnnotsEntries = 0;
            foreach (var entry in context.Pages[0].Dictionary.Items)
            {
                budget.Work(1, origin);
                if (Matches(entry.Key, "Annots")) pageOneAnnotsEntries++;
            }
            if (pageOneAnnotsEntries != 1) throw AnnotationUnsupported(origin);

            int pageTwoAnnotsEntries = 0;
            Value? pageTwoAnnots = null;
            foreach (var entry in context.Pages[1].Dictionary.Items)
            {
                budget.Work(1, origin);
                if (!Matches(entry.Key, "Annots")) continue;
                pageTwoAnnotsEntries++;
                pageTwoAnnots = entry.Value;
            }
            if (pageTwoAnnotsEntries > 1
                || pageTwoAnnots is not null
                    && await PatternResolveMaybeAsync(pageTwoAnnots, asynchronous).ConfigureAwait(false) is not Array { Items.Count: 0 })
                throw AnnotationUnsupported(origin);

            if (!AnnotationReference(annotation, "P", pageReference)
                || !TryGet(annotation, "Dest", out var destination)
                || destination is not Array { Items.Count: 2 } destinationItems
                || destinationItems.Items[0] is not Reference destinationPage
                || destinationPage != context.Pages[1].Reference
                || destinationItems.Items[1] is not Name destinationKind
                || !Matches(destinationKind.Bytes, "Fit"))
                throw AnnotationUnsupported(origin);

            int destinationMetadataOwners = 0;
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                budget.Work(1, origin);
                bool known = Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                    || Matches(entry.Key, "Rect") || Matches(entry.Key, "P") || Matches(entry.Key, "F")
                    || Matches(entry.Key, "C") || Matches(entry.Key, "Border") || Matches(entry.Key, "BS")
                    || Matches(entry.Key, "H") || Matches(entry.Key, "Dest") || Matches(entry.Key, "Metadata");
                if (!known) throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
                if (Matches(entry.Key, "Metadata")) destinationMetadataOwners++;
            }
            if (destinationMetadataOwners != 1) throw AnnotationUnsupported(origin);

            CaptureSanitizationAnnotationMetadataReference(destinationMetadataReference, origin);
            return true;
        }
        if (subtype == "FileAttachment")
        {
            if (!sanitizationMetadataSelected || !sanitizationAttachmentPassThrough
                || sanitizationAttachmentsSelected || sanitizationActionsSelected
                || annotationCount != 1 || pageEntries is null || pageEntries.Count != 1
                || annotationEntry is not Reference annotationReference
                || sanitizationFileAttachmentAnnotations is not { Count: 1 } admittedAnnotations
                || admittedAnnotations[0] != annotationReference
                || raw is not Reference attachmentMetadataReference)
                throw AnnotationUnsupported(origin);

            int attachmentMetadataOwners = 0;
            foreach (var entry in annotation.Items)
            {
                budget.Work(1, origin);
                if (Matches(entry.Key, "Metadata")) attachmentMetadataOwners++;
            }
            if (attachmentMetadataOwners != 1) throw AnnotationUnsupported(origin);

            CaptureSanitizationAnnotationMetadataReference(attachmentMetadataReference, origin);
            return true;
        }
        if (subtype is "FreeText" or "Caret" or "Redact")
        {
            Reference? textAnnotationMetadataReference = null;
            if (hasMetadata)
            {
                if (raw is not Reference parsedMetadataReference || parsedMetadataReference == pageReference)
                    throw AnnotationUnsupported(origin);
                textAnnotationMetadataReference = parsedMetadataReference;
            }
            if (pageCount != 1 || pageIndex != 0 || context.Pages.Count != 1
                || annotationCount != 1 || pageEntries is not { Count: 1 }
                || annotationEntry is not Reference annotationReference
                || !AnnotationReference(annotation, "P", pageReference)
                || !TryGet(annotation, "Type", out var freeTextType)
                || freeTextType is not Name freeTextTypeName || !Matches(freeTextTypeName.Bytes, "Annot")
                || !TryGet(annotation, "Subtype", out var freeTextSubtype)
                || freeTextSubtype is not Name freeTextSubtypeName || !Matches(freeTextSubtypeName.Bytes, subtype)
                || !TryGet(annotation, "F", out var freeTextFlags)
                || freeTextFlags is not Number { Integer: 4 }
                || !TryGet(annotation, "Rect", out var freeTextRectangleValue)
                || freeTextRectangleValue is not Array { Items.Count: 4 } freeTextRectangle
                || freeTextRectangle.Items[0] is not Number { Integer: 10 }
                || freeTextRectangle.Items[1] is not Number { Integer: 20 }
                || freeTextRectangle.Items[2] is not Number { Integer: 80 }
                || freeTextRectangle.Items[3] is not Number { Integer: 40 }
                || !TryGet(annotation, "Contents", out var freeTextContents)
                || freeTextContents is not Text
                || subtype == "Redact" && (!TryGet(annotation, "QuadPoints", out var freeTextQuadPointsValue)
                    || freeTextQuadPointsValue is not Array { Items.Count: 8 } freeTextQuadPoints
                    || freeTextQuadPoints.Items[0] is not Number { Integer: 10 }
                    || freeTextQuadPoints.Items[1] is not Number { Integer: 40 }
                    || freeTextQuadPoints.Items[2] is not Number { Integer: 80 }
                    || freeTextQuadPoints.Items[3] is not Number { Integer: 40 }
                    || freeTextQuadPoints.Items[4] is not Number { Integer: 10 }
                    || freeTextQuadPoints.Items[5] is not Number { Integer: 20 }
                    || freeTextQuadPoints.Items[6] is not Number { Integer: 80 }
                    || freeTextQuadPoints.Items[7] is not Number { Integer: 20 }))
                throw AnnotationUnsupported(origin);
            if (annotationEntry is Reference annotationIdentity
                && textAnnotationMetadataReference is { } annotationMetadataIdentity
                && annotationMetadataIdentity == annotationIdentity)
                throw AnnotationUnsupported(origin);

            var page = context.Pages[0].Dictionary;
            int pageAnnotsOwners = 0;
            foreach (var entry in page.Items)
            {
                budget.Work(1, origin);
                if (Matches(entry.Key, "Annots")) pageAnnotsOwners++;
            }
            if (pageAnnotsOwners != 1
                || !TryGet(page, "Annots", out var pageAnnotsValue)
                || pageAnnotsValue is not Array { Items.Count: 1 } pageAnnots
                || pageAnnots.Items[0] is not Reference pageAnnotation
                || pageAnnotation != annotationReference
                || !TryGet(page, "Resources", out var pageResources)
                || pageResources is not Dictionary { Items.Count: 0 }
                || !TryGet(page, "Contents", out var pageContentValue)
                || pageContentValue is not Reference pageContentReference)
                throw AnnotationUnsupported(origin);

            var pageContent = asynchronous
                ? await ReadImportObjectAsync(pageContentReference).ConfigureAwait(false)
                : ReadImportObject(pageContentReference);
            if (!pageContent.Stream || pageContent.Length != 0
                || pageContent.Value is not Dictionary { Items.Count: 1 } pageContentDictionary
                || !TryGet(pageContentDictionary, "Length", out var pageContentLength)
                || pageContentLength is not Number { Integer: 0 })
                throw AnnotationUnsupported(origin);

            int textAnnotationMetadataOwners = 0;
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                budget.Work(1, origin);
                bool known = Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                    || Matches(entry.Key, "P") || Matches(entry.Key, "Rect") || Matches(entry.Key, "F")
                    || Matches(entry.Key, "Contents") || Matches(entry.Key, "Metadata")
                    || subtype == "Redact" && Matches(entry.Key, "QuadPoints");
                if (!known) throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
                if (Matches(entry.Key, "Metadata")) textAnnotationMetadataOwners++;
            }
            int expectedMetadataOwners = hasMetadata ? 1 : 0;
            if (annotation.Items.Count != (subtype == "Redact" ? 7 : 6) + expectedMetadataOwners
                || textAnnotationMetadataOwners != expectedMetadataOwners)
                throw AnnotationUnsupported(origin);

            if (textAnnotationMetadataReference is { } acceptedMetadataReference)
                CaptureSanitizationAnnotationMetadataReference(acceptedMetadataReference, origin);
            return hasMetadata;
        }
        if (raw is Null) throw AnnotationUnsupported(origin);
        int fallbackMetadataOwners = 0;
        foreach (var entry in annotation.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Metadata")) fallbackMetadataOwners++;
        }
        if (fallbackMetadataOwners != 1) throw AnnotationUnsupported(origin);
        if (subtype is "Square" or "Circle")
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationShapeAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
            }
        }
        bool textMarkup = subtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly";
        if (textMarkup)
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationTextMarkupAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
            }
        }
        bool stamp = subtype == "Stamp";
        if (stamp)
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationStampAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
            }
        }
        bool ink = subtype == "Ink";
        if (ink)
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationInkAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
            }
        }
        bool line = subtype == "Line";
        if (line)
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationLineAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
            }
        }
        bool polygon = subtype == "Polygon";
        if (polygon)
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationPolygonAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
                if (Matches(entry.Key, "BE"))
                    await ValidateSanitizationPolygonBorderEffect(entry.Value, origin, asynchronous).ConfigureAwait(false);
            }
        }
        bool polyline = subtype == "PolyLine";
        if (polyline)
        {
            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                if (!SanitizationPolyLineAnnotationKey(entry.Key))
                    throw AnnotationUnsupported(origin);
                for (int j = 0; j < i; j++)
                {
                    budget.Work(1, origin);
                    if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key))
                        throw AnnotationUnsupported(origin);
                }
                if (Matches(entry.Key, "BE"))
                    await ValidateSanitizationPolygonBorderEffect(entry.Value, origin, asynchronous).ConfigureAwait(false);
            }
        }
        if (annotationCount != 1 || pageEntries is null || pageEntries.Count != 1
            || annotationEntry is not Reference || subtype is not ("Text" or "Square" or "Circle"
                or "Highlight" or "Underline" or "StrikeOut" or "Squiggly" or "Stamp" or "Ink" or "Line" or "Polygon" or "PolyLine"))
            throw AnnotationUnsupported(origin);
        if (raw is not Reference metadataReference)
            throw AnnotationUnsupported(origin);
        if (TryGet(annotation, "P", out var owner) && ((textMarkup || stamp || ink || line || polygon || polyline) || owner is not Null)
            && (owner is not Reference ownerReference || ownerReference != pageReference))
            throw AnnotationMalformed(origin);

        foreach (var entry in annotation.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "A") || Matches(entry.Key, "AA") || Matches(entry.Key, "AF")
                || Matches(entry.Key, "FS") || Matches(entry.Key, "StructParent") || Matches(entry.Key, "Popup")
                || Matches(entry.Key, "IRT") || Matches(entry.Key, "RT") || Matches(entry.Key, "Dest")
                || Matches(entry.Key, "Measure") || Matches(entry.Key, "ExData"))
                throw AnnotationUnsupported(origin);
            bool known = Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype") || Matches(entry.Key, "Rect")
                || Matches(entry.Key, "Contents") || Matches(entry.Key, "P") || Matches(entry.Key, "NM")
                || Matches(entry.Key, "M") || Matches(entry.Key, "F") || Matches(entry.Key, "C")
                || Matches(entry.Key, "Border") || Matches(entry.Key, "BS") || Matches(entry.Key, "OC")
                || Matches(entry.Key, "AP") || Matches(entry.Key, "AS")
                || Matches(entry.Key, "Name") || Matches(entry.Key, "Open") || Matches(entry.Key, "T")
                || Matches(entry.Key, "Subj") || Matches(entry.Key, "CreationDate") || Matches(entry.Key, "RC")
                || Matches(entry.Key, "DS") || Matches(entry.Key, "CA") || Matches(entry.Key, "Popup")
                || Matches(entry.Key, "IRT") || Matches(entry.Key, "RT") || Matches(entry.Key, "IT")
                || Matches(entry.Key, "State") || Matches(entry.Key, "StateModel") || Matches(entry.Key, "Metadata");
            known |= subtype == "Ink" && Matches(entry.Key, "InkList");
            known |= subtype == "Line" && SanitizationLineAnnotationKey(entry.Key);
            known |= subtype == "Polygon" && SanitizationPolygonAnnotationKey(entry.Key);
            known |= subtype == "PolyLine" && SanitizationPolyLineAnnotationKey(entry.Key);
            if (!known && await PatternResolveMaybeAsync(entry.Value, asynchronous).ConfigureAwait(false) is not Null)
                throw AnnotationUnsupported(origin);
        }

        CaptureSanitizationAnnotationMetadataReference(metadataReference, origin);
        return true;
    }

    private async ValueTask CaptureSanitizationPopupPrimaryAction(Dictionary popup, Value popupEntry,
        IReadOnlyList<Value>? pageEntries, int annotationCount, int pageCount, Dictionary page,
        Reference pageReference, long origin, bool asynchronous)
    {
        if (!sanitizationActionsSelected || sanitizationMetadataSelected || sanitizationAttachmentsSelected
            || pageCount != 1
            || annotationCount != 2 || pageEntries is not { Count: 2 }
            || popupEntry is not Reference popupReference
            || TryGet(popup, "Metadata", out _))
            throw AnnotationUnsupported(origin);

        int annotsEntries = 0;
        foreach (var entry in page.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Annots")) annotsEntries++;
        }
        if (annotsEntries != 1) throw AnnotationUnsupported(origin);

        Reference? parentReference = null;
        bool popupListed = false;
        foreach (var entry in pageEntries)
        {
            budget.Work(1, origin);
            if (entry is not Reference reference) throw AnnotationUnsupported(origin);
            if (reference == popupReference)
            {
                if (popupListed) throw AnnotationUnsupported(origin);
                popupListed = true;
                continue;
            }
            if (parentReference is not null) throw AnnotationUnsupported(origin);
            var candidate = await PatternResolveMaybeAsync(entry, asynchronous).ConfigureAwait(false) as Dictionary
                ?? throw AnnotationMalformed(origin);
            if (!TryGet(candidate, "Subtype", out var subtypeValue)
                || await PatternResolveMaybeAsync(subtypeValue, asynchronous).ConfigureAwait(false) is not Name candidateSubtype
                || !Matches(candidateSubtype.Bytes, "Text"))
                throw AnnotationUnsupported(origin);
            parentReference = reference;
        }
        if (!popupListed || parentReference is not { } parent || parent == popupReference)
            throw AnnotationUnsupported(origin);

        var parentDictionary = await PatternResolveMaybeAsync(parent, asynchronous).ConfigureAwait(false) as Dictionary
            ?? throw AnnotationMalformed(origin);
        if (!SanitizationPopupPairKeys(popup, popupOwner: true, origin: origin, allowPrimaryAction: true)
            || !SanitizationPopupPairKeys(parentDictionary, popupOwner: false, origin)
            || !AnnotationReference(popup, "Parent", parent)
            || !AnnotationReference(parentDictionary, "Popup", popupReference)
            || !AnnotationReference(popup, "P", pageReference)
            || !AnnotationReference(parentDictionary, "P", pageReference)
            || TryGet(parentDictionary, "Metadata", out _)
            || TryGet(popup, "AA", out _)
            || TryGet(parentDictionary, "A", out _)
            || TryGet(parentDictionary, "AA", out _))
            throw AnnotationUnsupported(origin);

        int primaryActionOwners = 0;
        foreach (var entry in popup.Items)
        {
            budget.Work(1, origin);
            if (!Matches(entry.Key, "A")) continue;
            if (entry.Value is Null) throw AnnotationUnsupported(origin);
            primaryActionOwners++;
        }
        if (primaryActionOwners != 1) throw AnnotationUnsupported(origin);

        budget.Work(1, origin);
        sanitizationPopupPrimaryActionOwnerOccurrences =
            checked(sanitizationPopupPrimaryActionOwnerOccurrences + 1);
    }

    private async ValueTask<bool> CaptureSanitizationPopupXmp(Dictionary popup, Value popupEntry, Value rawMetadata,
        IReadOnlyList<Value>? pageEntries, int annotationCount, int pageCount, Reference pageReference, long origin, bool asynchronous)
    {
        if (pageCount != 1 || annotationCount != 2 || pageEntries is null || pageEntries.Count != 2
            || popupEntry is not Reference popupReference || rawMetadata is not Reference metadataReference)
            throw AnnotationUnsupported(origin);

        Reference? parentReference = null;
        bool popupListed = false;
        foreach (var entry in pageEntries)
        {
            budget.Work(1, origin);
            if (entry is not Reference reference)
                throw AnnotationUnsupported(origin);
            if (reference == popupReference)
            {
                if (popupListed) throw AnnotationUnsupported(origin);
                popupListed = true;
                continue;
            }
            if (parentReference is not null) throw AnnotationUnsupported(origin);
            var candidate = await PatternResolveMaybeAsync(reference, asynchronous).ConfigureAwait(false) as Dictionary ?? throw AnnotationMalformed(origin);
            if (!TryGet(candidate, "Subtype", out var subtypeValue)
                || await PatternResolveMaybeAsync(subtypeValue, asynchronous).ConfigureAwait(false) is not Name candidateSubtype)
                throw AnnotationUnsupported(origin);
            if (Matches(candidateSubtype.Bytes, "Text")) parentReference = reference;
            else if (!Matches(candidateSubtype.Bytes, "Popup")) throw AnnotationUnsupported(origin);
        }
        if (!popupListed || parentReference is not { } parent || parent == popupReference)
            throw AnnotationUnsupported(origin);

        var parentDictionary = await PatternResolveMaybeAsync(parent, asynchronous).ConfigureAwait(false) as Dictionary ?? throw AnnotationMalformed(origin);
        if (!SanitizationPopupPairKeys(popup, popupOwner: true, origin)
            || !SanitizationPopupPairKeys(parentDictionary, popupOwner: false, origin))
            throw AnnotationUnsupported(origin);

        if (!AnnotationReference(popup, "Parent", parent)
            || !AnnotationReference(parentDictionary, "Popup", popupReference)
            || !AnnotationReference(popup, "P", pageReference)
            || !AnnotationReference(parentDictionary, "P", pageReference)
            || TryGet(parentDictionary, "Metadata", out _))
            throw AnnotationUnsupported(origin);

        int metadataOwners = 0;
        foreach (var entry in popup.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "Metadata")) metadataOwners++;
        }
        if (metadataOwners != 1) throw AnnotationUnsupported(origin);

        CaptureSanitizationAnnotationMetadataReference(metadataReference, origin);
        return true;
    }

    private bool SanitizationPopupPairKeys(Dictionary annotation, bool popupOwner, long origin,
        bool allowPrimaryAction = false)
    {
        for (int i = 0; i < annotation.Items.Count; i++)
        {
            var entry = annotation.Items.ElementAt(i);
            budget.Work(1, origin);
            bool known = Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype") || Matches(entry.Key, "Rect")
                || Matches(entry.Key, "Contents") || Matches(entry.Key, "P") || Matches(entry.Key, "NM")
                || Matches(entry.Key, "M") || Matches(entry.Key, "F") || Matches(entry.Key, "C")
                || Matches(entry.Key, "Border") || Matches(entry.Key, "BS") || Matches(entry.Key, "OC");
            known |= popupOwner
                ? Matches(entry.Key, "Parent") || Matches(entry.Key, "Open") || Matches(entry.Key, "Metadata")
                    || allowPrimaryAction && Matches(entry.Key, "A")
                : Matches(entry.Key, "Name") || Matches(entry.Key, "Open") || Matches(entry.Key, "T")
                    || Matches(entry.Key, "Subj") || Matches(entry.Key, "CreationDate") || Matches(entry.Key, "RC")
                    || Matches(entry.Key, "DS") || Matches(entry.Key, "CA") || Matches(entry.Key, "Popup")
                    || Matches(entry.Key, "IRT") || Matches(entry.Key, "RT") || Matches(entry.Key, "IT")
                    || Matches(entry.Key, "State") || Matches(entry.Key, "StateModel");
            if (!known) return false;
            for (int previous = 0; previous < i; previous++)
            {
                budget.Work(1, origin);
                if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(previous).Key)) return false;
            }
        }
        return true;
    }

    private bool AnnotationReference(Dictionary annotation, string key, Reference expected) =>
        TryGet(annotation, key, out var value) && value is Reference actual && actual == expected;

    private void CaptureSanitizationWidgetXmp(Reference widgetReference, Reference metadataReference, long origin)
    {
        if (redactionOperation is not IPdfSanitizationOperation
            || sanitizationWidgetXmpMetadataOwners?.ContainsKey(widgetReference) == true
            || sanitizationWidgetXmpMetadataOwners?.ContainsValue(metadataReference) == true)
            throw AnnotationUnsupported(origin);
        long nextStorage = checked(sanitizationWidgetXmpStorage + 64);
        budget.Storage(64, origin);
        try
        {
            CaptureSanitizationAnnotationMetadataReference(metadataReference, origin);
            sanitizationWidgetXmpMetadataOwners ??= new();
            sanitizationWidgetXmpMetadataOwners.Add(widgetReference, metadataReference);
            sanitizationWidgetXmpStorage = nextStorage;
        }
        catch
        {
            budget.ReleaseStorage(64);
            throw;
        }
    }

    private void CaptureSanitizationAnnotationMetadataReference(Reference metadataReference, long origin)
    {
        if (redactionOperation is not IPdfSanitizationOperation sanitization
            || (sanitizationAnnotationMetadataReferences?.Count ?? 0) >= sanitization.MaximumSanitizationReferences)
            throw budget.Limit("MaxReferences", origin);
        budget.Storage(64, origin);
        try
        {
            sanitizationAnnotationMetadataReferences ??= new();
            sanitizationAnnotationMetadataReferences.Add(metadataReference);
            sanitizationAnnotationMetadataStorage = checked(sanitizationAnnotationMetadataStorage + 64);
            sanitizationAnnotationMetadataOwnerOccurrences = checked(sanitizationAnnotationMetadataOwnerOccurrences + 1);
        }
        catch
        {
            budget.ReleaseStorage(64);
            throw;
        }
    }

    private bool SanitizationShapeAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "T")
        || Matches(key, "Subj") || Matches(key, "CreationDate") || Matches(key, "RC")
        || Matches(key, "DS") || Matches(key, "CA") || Matches(key, "IT")
        || Matches(key, "IC") || Matches(key, "RD") || Matches(key, "BE")
        || Matches(key, "Metadata");

    private bool SanitizationTextMarkupAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "QuadPoints")
        || Matches(key, "T") || Matches(key, "Subj") || Matches(key, "CreationDate")
        || Matches(key, "RC") || Matches(key, "DS") || Matches(key, "CA")
        || Matches(key, "IT") || Matches(key, "Metadata");

    private bool SanitizationStampAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "T")
        || Matches(key, "Subj") || Matches(key, "CreationDate") || Matches(key, "RC")
        || Matches(key, "DS") || Matches(key, "CA") || Matches(key, "IT")
        || Matches(key, "Name") || Matches(key, "Metadata");

    private bool SanitizationInkAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "InkList")
        || Matches(key, "T") || Matches(key, "Subj") || Matches(key, "CreationDate")
        || Matches(key, "RC") || Matches(key, "DS") || Matches(key, "CA")
        || Matches(key, "IT") || Matches(key, "Metadata");

    private bool SanitizationLineAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "T")
        || Matches(key, "Subj") || Matches(key, "CreationDate") || Matches(key, "RC")
        || Matches(key, "DS") || Matches(key, "CA") || Matches(key, "IT")
        || Matches(key, "L") || Matches(key, "LE") || Matches(key, "IC")
        || Matches(key, "LL") || Matches(key, "LLE") || Matches(key, "LLO")
        || Matches(key, "Cap") || Matches(key, "CP") || Matches(key, "CO")
        || Matches(key, "RD") || Matches(key, "Metadata");

    private bool SanitizationPolygonAnnotationKey(byte[] key) =>
        Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect")
        || Matches(key, "Contents") || Matches(key, "P") || Matches(key, "NM")
        || Matches(key, "M") || Matches(key, "F") || Matches(key, "C")
        || Matches(key, "Border") || Matches(key, "BS") || Matches(key, "OC")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "T")
        || Matches(key, "Subj") || Matches(key, "CreationDate") || Matches(key, "RC")
        || Matches(key, "DS") || Matches(key, "CA") || Matches(key, "IT")
        || Matches(key, "IC") || Matches(key, "Vertices") || Matches(key, "BE")
        || Matches(key, "Metadata");

    private bool SanitizationPolyLineAnnotationKey(byte[] key) =>
        SanitizationPolygonAnnotationKey(key) || Matches(key, "LE");

    private async ValueTask ValidateSanitizationPolygonBorderEffect(Value raw, long origin, bool asynchronous)
    {
        Value resolved = await PatternResolveMaybeAsync(raw, asynchronous).ConfigureAwait(false);
        if (resolved is not Dictionary effect) throw AnnotationMalformed(origin);
        bool hasStyle = false, hasIntensity = false;
        foreach (var entry in effect.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "S"))
            {
                if (hasStyle) throw AnnotationUnsupported(origin);
                hasStyle = true;
            }
            else if (Matches(entry.Key, "I"))
            {
                if (hasIntensity) throw AnnotationUnsupported(origin);
                hasIntensity = true;
            }
            else throw AnnotationUnsupported(origin);
        }
    }

    private async ValueTask ReadSourceAnnotations(SourceNavigationContext c, PdfPageLinks[] links)
    {
        c.Reserve(128L + 8L * c.Pages.Count); var pages = new SourceAnnotationPage[c.Pages.Count];
        if (sanitizationAttachmentsSelected && sanitizationFileAttachmentAnnotations is { Count: > 0 })
        {
            for (int p = 0; p < pages.Length; p++)
            {
                c.Reserve(64);
                pages[p] = new([], [], [], [], [], []);
            }
            c.Data.AnnotationPages = pages;
            return;
        }
        var appearances = new HashSet<Reference>(); c.Reserve(128); int annotationAppearancePage = -1;
        for (int p = 0; p < pages.Length; p++)
        {
            long pageAppearanceCommands = 0;
            var page = c.Pages[p]; var raw = await SourceNavigationOptional(c, page.Dictionary, "Annots").ConfigureAwait(false);
            var entries = raw is Array a ? a.Items : null; int count = entries?.Count ?? 0;
            if (count > c.Limits.Annotations.MaxAnnotationsPerPage) throw budget.Limit("MaxAnnotationsPerPage", c.Origin);
            c.Reserve(256L + 40L * count + (sanitizationHiddenContentSelected ? 24L + count : 0), true);
            var originals = new Value[count]; var dictionaries = new Dictionary[count]; var inert = new bool[count];
            var items = new PdfAnnotationInfo[count]; var indexes = new int[count];
            var removedHidden = sanitizationHiddenContentSelected ? new bool[count] : System.Array.Empty<bool>();
            for (int i = 0; i < count; i++)
            {
                Node(); originals[i] = entries![i]; indexes[i] = -1;
                dictionaries[i] = await c.Resolve(originals[i]).ConfigureAwait(false) as Dictionary ?? throw AnnotationMalformed(c.Origin);
            }
            int nextLink = 0; PdfPageLinks? pageLinks = null;
            foreach (var group in links) { Node(); if (group.PageIndex == p) pageLinks = group; }
            for (int i = 0; i < count; i++)
            {
                Node(); var d = dictionaries[i];
                await AdmitSourceStructureObjectParent(d,originals[i] as Reference,c.Asynchronous).ConfigureAwait(false);
                string subtype = await Name(d, "Subtype", true).ConfigureAwait(false) ?? throw AnnotationMalformed(c.Origin);
                if (await Get(d, "Type").ConfigureAwait(false) is { } type && (type is not Name tn || !Matches(tn.Bytes, "Annot"))) throw AnnotationMalformed(c.Origin);
                if (TryGet(d, "P", out var owner) && owner is not Null && (owner is not Reference pr || pr != page.Reference)) throw AnnotationMalformed(c.Origin);
                bool removeShapePrimaryAction = false;
                bool removeTextPrimaryAction = false;
                bool removeFreeTextPrimaryAction = false;
                bool removeCaretPrimaryAction = false;
                bool removeTextMarkupPrimaryAction = false;
                bool removeRedactPrimaryAction = false;
                bool removeDrawnAnnotationPrimaryAction = false;
                bool removePopupPrimaryAction = false;
                if (sanitizationActionsSelected && subtype is not ("Link" or "Widget") && TryGet(d, "A", out _))
                {
                    if (subtype is "Square" or "Circle")
                    {
                        CaptureSanitizationShapePrimaryAction(d, originals[i], entries, count,
                            page.Dictionary, page.Reference, c.Origin);
                        removeShapePrimaryAction = true;
                    }
                    else if (subtype == "Text")
                    {
                        CaptureSanitizationTextPrimaryAction(d, originals[i], entries, count,
                            page.Dictionary, page.Reference, c.Origin);
                        removeTextPrimaryAction = true;
                    }
                    else if (subtype == "FreeText")
                    {
                        CaptureSanitizationFreeTextPrimaryAction(d, originals[i], entries, count,
                            c.Pages.Count, page.Dictionary, page.Reference, c.Origin);
                        removeFreeTextPrimaryAction = true;
                    }
                    else if (subtype == "Caret")
                    {
                        CaptureSanitizationCaretPrimaryAction(d, originals[i], entries, count,
                            c.Pages.Count, page.Dictionary, page.Reference, c.Origin);
                        removeCaretPrimaryAction = true;
                    }
                    else if (subtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly")
                    {
                        CaptureSanitizationTextMarkupPrimaryAction(d, originals[i], entries, count,
                            page.Dictionary, page.Reference, c.Origin);
                        removeTextMarkupPrimaryAction = true;
                    }
                    else if (subtype == "Redact")
                    {
                        CaptureSanitizationRedactPrimaryAction(d, originals[i], entries, count,
                            c.Pages.Count, page.Dictionary, page.Reference, c.Origin);
                        removeRedactPrimaryAction = true;
                    }
                    else if (subtype is "Stamp" or "Ink" or "Line" or "Polygon" or "PolyLine")
                    {
                        CaptureSanitizationDrawnAnnotationPrimaryAction(subtype, d, originals[i], entries,
                            count, page.Dictionary, page.Reference, c.Origin);
                        removeDrawnAnnotationPrimaryAction = true;
                    }
                    else if (subtype == "Popup")
                    {
                        await CaptureSanitizationPopupPrimaryAction(d, originals[i], entries, count,
                            c.Pages.Count, page.Dictionary, page.Reference, c.Origin, c.Asynchronous)
                            .ConfigureAwait(false);
                        removePopupPrimaryAction = true;
                    }
                    else throw AnnotationUnsupported(c.Origin);
                }
                bool removeAnnotationXmp = await CaptureSanitizationAnnotationXmp(c, d, originals[i], entries, count, c.Pages.Count,
                    subtype, page.Reference, p, c.Origin, c.Asynchronous).ConfigureAwait(false);
                if (subtype != "FileAttachment" || !sanitizationAttachmentsSelected && !sanitizationAttachmentPassThrough)
                    CaptureSanitizationAnnotationAdditionalActions(d, c.Origin);
                var rect = await Rectangle(d).ConfigureAwait(false);
                uint flags = 0; if (await Get(d, "F").ConfigureAwait(false) is { } fv)
                { if (fv is not Number { Integer: >= 0 and <= uint.MaxValue } fn) throw AnnotationMalformed(c.Origin); flags = (uint)fn.Integer!.Value; if ((flags & ~1023u) != 0) throw AnnotationUnsupported(c.Origin); }
                if (sanitizationHiddenContentSelected)
                    await CaptureSanitizationHiddenAnnotation(c, page, p, entries, count, originals[i], d,
                        subtype, rect, flags, removedHidden, i).ConfigureAwait(false);
                string? oc = null;
                if (TryGet(d, "OC", out var membership) && await c.Resolve(membership).ConfigureAwait(false) is not Null)
                { inert[i] = sourceOptionalContent is not { Active: true }; oc = c.Asynchronous ? await ReadSourceOptionalMembershipAsync(membership, c.Origin).ConfigureAwait(false) : ReadSourceOptionalMembership(membership, c.Origin); if (oc is not null) Text(2L * oc.Length); }
                var appearance = await Appearance(d).ConfigureAwait(false);
                bool discardAnnotationContents = ((subtype is "Text" or "FreeText" or "Caret" or "Redact")
                    && removedHidden.Length != 0 && removedHidden[i])
                    || subtype == "Redact" && removeRedactPrimaryAction
                    || (subtype is "FreeText" or "Caret")
                        && (removeFreeTextPrimaryAction || removeCaretPrimaryAction)
                    || sanitizationMetadataSelected && (subtype is "FreeText" or "Caret" or "Redact");
                c.Reserve(512, true); var common = new PdfAnnotationCommonInfo(i, rect, (PdfAnnotationFlags)flags,
                    await String(d, "NM").ConfigureAwait(false), discardAnnotationContents ? null : await String(d, "Contents").ConfigureAwait(false), await String(d, "M").ConfigureAwait(false), oc, appearance)
                { BorderStyle = await BorderStyle(d).ConfigureAwait(false), LegacyBorder = await LegacyBorder(d).ConfigureAwait(false) };
                if (subtype == "FileAttachment" && sanitizationAttachmentPassThrough)
                { c.Reserve(128, true); items[i] = new PdfFileAttachmentAnnotationInfo(common); continue; }
                if (subtype != "Popup") await AdmitAppearance(d, i).ConfigureAwait(false);
                if (subtype == "Widget") { c.Reserve(128, true); items[i] = new PdfWidgetAnnotationInfo(common); continue; }
                if (rect.Left >= rect.Right || rect.Bottom >= rect.Top) throw AnnotationUnsupported(c.Origin);
                if (subtype == "Link")
                {
                    if (pageLinks is null || nextLink >= pageLinks.Links.Count) throw AnnotationMalformed(c.Origin);
                    indexes[i] = nextLink; c.Reserve(256, true);
                    items[i] = new PdfLinkAnnotationInfo(common, pageLinks.Links[nextLink++], await Color(d, "C").ConfigureAwait(false), common.BorderStyle,
                        await Highlight(d).ConfigureAwait(false), await Quads(d).ConfigureAwait(false)); continue;
                }
                if (discardAnnotationContents)
                { c.Reserve(128, true); items[i] = new PdfRemovedAnnotationInfo(common); continue; }
                if (subtype is not ("Text" or "Popup" or "Highlight" or "Underline" or "StrikeOut" or "Squiggly" or "Ink" or "Line" or "Square" or "Polygon" or "PolyLine" or "Stamp" or "Circle")) throw AnnotationUnsupported(c.Origin);
                if(subtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly")
                {RequireEdition(subtype=="Squiggly"?4:3,c.Origin);if(rect.Left< -1_000_000||rect.Bottom< -1_000_000||rect.Right>1_000_000||rect.Top>1_000_000)throw AnnotationUnsupported(c.Origin);}
                if (subtype == "Ink") RequireEdition(3, c.Origin);
                if(subtype is not("Line" or "Square" or "Polygon" or "PolyLine" or "Stamp" or "Circle")) foreach (var pair in d.Items)
                {
                    Node(); string key = System.Text.Encoding.ASCII.GetString(pair.Key); c.Reserve(64L + 2L * pair.Key.Length);
                    bool known = key is "Type" or "Subtype" or "Rect" or "Contents" or "P" or "NM" or "M" or "F" or "C" or "Border" or "BS" or "OC" or "AP" or "AS" or "StructParent"
                        || removeAnnotationXmp && key == "Metadata"
                        || sanitizationActionsSelected && key == "AA"
                        || removeTextPrimaryAction && key == "A"
                        || removeFreeTextPrimaryAction && key == "A"
                        || removeCaretPrimaryAction && key == "A"
                        || removeTextMarkupPrimaryAction && key == "A"
                        || removeRedactPrimaryAction && key == "A"
                        || removeDrawnAnnotationPrimaryAction && key == "A"
                        || removePopupPrimaryAction && key == "A"
                        || subtype == "Text" && key is "Name" or "Open" or "T" or "Subj" or "CreationDate" or "RC" or "DS" or "CA" or "Popup" or "IRT" or "RT" or "IT" or "State" or "StateModel"
                        || subtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly" && key is "QuadPoints" or "T" or "Subj" or "CreationDate" or "RC" or "DS" or "CA" or "Popup" or "IRT" or "RT" or "IT"
                        || subtype == "Ink" && key is "InkList" or "T" or "Subj" or "CreationDate" or "RC" or "DS" or "CA" or "Popup" or "IRT" or "RT" or "IT"
                        || subtype == "Popup" && key is "Parent" or "Open";
                    if (!known && await c.Resolve(pair.Value).ConfigureAwait(false) is not Null) throw AnnotationUnsupported(c.Origin);
                }
                if (subtype == "Popup")
                {
                    if (await Get(d, "AP").ConfigureAwait(false) is not null || await Get(d, "AS").ConfigureAwait(false) is not null) throw AnnotationUnsupported(c.Origin);
                    int parent = await Target(d, "Parent", true).ConfigureAwait(false); c.Reserve(128, true);
                    items[i] = new PdfPopupAnnotationInfo(common, parent, await Flag(d, "Open").ConfigureAwait(false)); continue;
                }
                int popup = await Target(d, "Popup", false).ConfigureAwait(false), reply = await Target(d, "IRT", false).ConfigureAwait(false);
                string? rc = await String(d, "RC", true).ConfigureAwait(false), ds = await String(d, "DS").ConfigureAwait(false);
                if (rc is not null)
                {
                    RequireEdition(5, c.Origin); c.Reserve(256); var rich = new PdfFormRichText(rc, ds ?? "");
                    FormRichTextValidation.Validate(rich, c.Limits.Annotations.MaxAnnotationTextBytes, c.Limits.Annotations.MaxAnnotationDepth,
                        VersionInfo?.EffectiveVersion?.Minor ?? 7, bytes => c.Reserve(bytes), amount => budget.Work(amount, c.Origin), Node,
                        () => AnnotationUnsupported(c.Origin), () => AnnotationMalformed(c.Origin), name => budget.Limit(name == "MaxFormDepth" ? "MaxAnnotationDepth" : name, c.Origin));
                }
                else if (ds is not null) FormRichTextValidation.ValidateStyle(ds, bytes => c.Reserve(bytes), amount => budget.Work(amount, c.Origin), () => AnnotationUnsupported(c.Origin));
                double? opacity = null; if (await Get(d, "CA").ConfigureAwait(false) is { } ca)
                { opacity = Coordinate(ca); if (opacity < 0 || opacity > 1) throw AnnotationMalformed(c.Origin); RequireEdition(4, c.Origin); }
                if(subtype == "Stamp")
                {
                    var stampDictionary = d;
                    if (removeAnnotationXmp)
                    {
                        c.Reserve(checked(64L + 32L * d.Items.Count));
                        var stampItems = new SortedDictionary<byte[], Value>(d.Items.Comparer);
                        foreach (var entry in d.Items)
                        {
                            Node();
                            if (!Matches(entry.Key, "Metadata")) stampItems.Add(entry.Key, entry.Value);
                        }
                        stampDictionary = new Dictionary(stampItems);
                    }
                    items[i]=await ReadSourceStampAnnotation(c,stampDictionary,common,popup<0?null:popup,reply<0?null:reply,rc,ds,opacity).ConfigureAwait(false);continue;
                }
                if(subtype is "Polygon" or "PolyLine")
                {
                    var pathDictionary = d;
                    if ((subtype is "Polygon" or "PolyLine") && removeAnnotationXmp)
                    {
                        c.Reserve(checked(64L + 32L * d.Items.Count));
                        var pathItems = new SortedDictionary<byte[], Value>(d.Items.Comparer);
                        foreach (var entry in d.Items)
                        {
                            Node();
                            if (!Matches(entry.Key, "Metadata")) pathItems.Add(entry.Key, entry.Value);
                        }
                        pathDictionary = new Dictionary(pathItems);
                    }
                    items[i]=await ReadSourcePathAnnotation(c,pathDictionary,common,popup<0?null:popup,reply<0?null:reply,rc,ds,opacity,subtype=="Polygon").ConfigureAwait(false);continue;
                }
                if(subtype is "Square" or "Circle")
                {
                    items[i]=await ReadSourceShapeAnnotation(c,d,common,popup<0?null:popup,reply<0?null:reply,rc,ds,opacity,
                        subtype=="Circle", removeShapePrimaryAction).ConfigureAwait(false);continue;
                }
                if(subtype == "Line")
                {
                    var lineDictionary = d;
                    if (removeAnnotationXmp)
                    {
                        c.Reserve(checked(64L + 32L * d.Items.Count));
                        var lineItems = new SortedDictionary<byte[], Value>(d.Items.Comparer);
                        foreach (var entry in d.Items)
                        {
                            Node();
                            if (!Matches(entry.Key, "Metadata")) lineItems.Add(entry.Key, entry.Value);
                        }
                        lineDictionary = new Dictionary(lineItems);
                    }
                    items[i]=await ReadSourceLineAnnotation(c,lineDictionary,common,popup<0?null:popup,reply<0?null:reply,rc,ds,opacity).ConfigureAwait(false);continue;
                }
                if (subtype == "Ink")
                {
                    var strokes = await InkPaths(d).ConfigureAwait(false);
                    c.Reserve(384, true);
                    items[i] = new PdfInkAnnotationInfo(common, await String(d, "T").ConfigureAwait(false),
                        await String(d, "Subj").ConfigureAwait(false), await String(d, "CreationDate").ConfigureAwait(false),
                        rc, ds, opacity, await Color(d, "C").ConfigureAwait(false), strokes,
                        popup < 0 ? null : popup, reply < 0 ? null : reply,
                        await Name(d, "RT").ConfigureAwait(false), await Name(d, "IT").ConfigureAwait(false));
                    continue;
                }
                if(subtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly")
                {
                    c.Reserve(384,true);var author=await String(d,"T").ConfigureAwait(false);var subject=await String(d,"Subj").ConfigureAwait(false);
                    var created=await String(d,"CreationDate").ConfigureAwait(false);var color=await Color(d,"C").ConfigureAwait(false);
                    var quads=await Quads(d,true).ConfigureAwait(false);if(removeTextMarkupPrimaryAction&&quads.Length!=1)throw AnnotationUnsupported(c.Origin);var replyType=await Name(d,"RT").ConfigureAwait(false);var intent=await Name(d,"IT").ConfigureAwait(false);
                    items[i]=subtype switch {
                        "Highlight"=>new PdfHighlightAnnotationInfo(common,author,subject,created,rc,ds,opacity,color,quads,popup<0?null:popup,reply<0?null:reply,replyType,intent),
                        "Underline"=>new PdfUnderlineAnnotationInfo(common,author,subject,created,rc,ds,opacity,color,quads,popup<0?null:popup,reply<0?null:reply,replyType,intent),
                        "StrikeOut"=>new PdfStrikeOutAnnotationInfo(common,author,subject,created,rc,ds,opacity,color,quads,popup<0?null:popup,reply<0?null:reply,replyType,intent),
                        "Squiggly"=>new PdfSquigglyAnnotationInfo(common,author,subject,created,rc,ds,opacity,color,quads,popup<0?null:popup,reply<0?null:reply,replyType,intent),
                        _=>throw AnnotationUnsupported(c.Origin)
                    };
                    continue;
                }
                c.Reserve(384, true); items[i] = new PdfTextAnnotationInfo(common, await String(d, "T").ConfigureAwait(false), await String(d, "Subj").ConfigureAwait(false),
                    await String(d, "CreationDate").ConfigureAwait(false), rc, ds, opacity, await Color(d, "C").ConfigureAwait(false), await Name(d, "Name").ConfigureAwait(false),
                    await Flag(d, "Open").ConfigureAwait(false), popup < 0 ? null : popup, reply < 0 ? null : reply, await Name(d, "RT").ConfigureAwait(false),
                    await String(d, "State").ConfigureAwait(false), await String(d, "StateModel").ConfigureAwait(false), await Name(d, "IT").ConfigureAwait(false));
            }
            c.Reserve(128L + 4L * count); var replyMarks = new int[count];
            for (int i = 0; i < count; i++)
            {
                Node();
                if (items[i].Name is { } uniqueName) for (int previous = 0; previous < i; previous++)
                { Node(); if (items[previous].Name == uniqueName) throw AnnotationMalformed(c.Origin); }
                if (items[i] is PdfPopupAnnotationInfo popup)
                { if (!AnnotationMarkupMetadata.IsMarkup(items[popup.ParentIndex]) || AnnotationMarkupMetadata.Popup(items[popup.ParentIndex]) != i) throw AnnotationMalformed(c.Origin); }
                if (!AnnotationMarkupMetadata.IsMarkup(items[i])) continue;
                var markup=items[i];var replyType=AnnotationMarkupMetadata.ReplyType(markup);var replyTo=AnnotationMarkupMetadata.Reply(markup);
                if (AnnotationMarkupMetadata.Popup(markup) is { } child && (items[child] is not PdfPopupAnnotationInfo cp || cp.ParentIndex != i)) throw AnnotationMalformed(c.Origin);
                if (replyType is not (null or "R" or "Group")) throw AnnotationUnsupported(c.Origin);
                if (replyType is not null && replyTo is null) throw AnnotationMalformed(c.Origin);
                if (markup is PdfTextAnnotationInfo note&&note.StateModel is not null)
                {
                    if (note.ReplyToIndex is null) throw AnnotationMalformed(c.Origin);
                    bool valid = note.StateModel == "Marked" ? note.State is "Marked" or "Unmarked" : note.StateModel == "Review" && note.State is "Accepted" or "Rejected" or "Cancelled" or "Completed" or "None";
                    if (!valid) throw AnnotationUnsupported(c.Origin);
                }
                else if (markup is PdfTextAnnotationInfo {State:not null}) throw AnnotationMalformed(c.Origin);
                int cursor = i, depth = 0;
                while (AnnotationMarkupMetadata.IsMarkup(items[cursor]) && AnnotationMarkupMetadata.Reply(items[cursor]) is { } target)
                {
                    if (replyMarks[cursor] == i + 1) throw AnnotationMalformed(c.Origin); replyMarks[cursor] = i + 1;
                    Node(); if (++depth > c.Limits.Annotations.MaxAnnotationDepth) throw budget.Limit("MaxAnnotationDepth", c.Origin);
                    if (target == i || !AnnotationMarkupMetadata.IsMarkup(items[target])) throw AnnotationMalformed(c.Origin);
                    if (AnnotationMarkupMetadata.ReplyType(items[cursor]) == "Group" && AnnotationMarkupMetadata.ReplyType(items[target]) == "Group") throw AnnotationMalformed(c.Origin);
                    cursor = target;
                }
            }
            pages[p] = new(originals, dictionaries, items, indexes, inert, removedHidden);
            if(p==renderingPage)await RenderingAnnotations(c,p,pages[p]).ConfigureAwait(false);

            async ValueTask AdmitAppearance(Dictionary d, int slotIndex)
            {
                if (await Get(d, "AP").ConfigureAwait(false) is null) return;
                if (annotationAppearancePage != p)
                {
                    ResetAsyncTextProgram(); ResetColorResources(); ResetPatternResources(); ResetTransparencyResourceGraph();
                    patternDecodedDataBytes = 0; SeedCatalogOutputIntentProfiles(); transparencyInvocations = maskTextDepth = 0;
                    if (c.Asynchronous) await ReadAsyncTextResources(page.Resources).ConfigureAwait(false); else ReadTextResources(page.Resources);
                    if(c.Asynchronous)await ValidateQueuedTransparencyResourcesAsync().ConfigureAwait(false);else ValidateQueuedTransparencyResources();
                    c.AppearancePage = p; annotationAppearancePage = p;
                }
                var previousObserver = annotationGeometryObserver; var previousCommands = annotationCommandObserver; c.Reserve(384);
                var previousAppearanceOwner = redactionAppearanceAnnotation;
                redactionAppearanceAnnotation = redactionOperation is IPdfImageRedactionOperation
                    { ImageRemovalRequestCount: > 0 } && originals[slotIndex] is Reference appearanceOwner
                    ? new(appearanceOwner.Object, appearanceOwner.Generation) : null;
                annotationGeometryObserver = n =>
                {
                    if (currentTransparencyResource is not { } resource) { Points(n); return; }
                    if (c.Data.AnnotationGeometryComplete.Contains(resource.Identity)) return;
                    Points(n);
                    if (!c.Data.AnnotationGeometry.ContainsKey(resource.Identity)) c.Reserve(96);
                    c.Data.AnnotationGeometry.TryGetValue(resource.Identity, out long old); c.Data.AnnotationGeometry[resource.Identity] = checked(old + n);
                };
                annotationCommandObserver = n => { budget.Work(n, c.Origin); pageAppearanceCommands = checked(pageAppearanceCommands + n); if (pageAppearanceCommands > budget.Limits.MaxContentOperatorsPerPage) throw budget.Limit("MaxContentOperatorsPerPage", c.Origin); };
                try { await ReadSourceLinkAppearancesCore(d, page.Resources, c.Origin, c.Asynchronous, true,originals[slotIndex] as Reference).ConfigureAwait(false); }
                catch (PdfException e) when (e.FeatureId is not ("PDF-055" or "PDF-050") && e.Code is "MalformedInput" or "UnsupportedFeature")
                { var translated = new PdfException(e.Code, budget.OperationName, featureId: "PDF-043", sourceOffset: e.SourceOffset ?? c.Origin); if (e.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true; throw translated; }
                finally
                {
                    annotationGeometryObserver = previousObserver; annotationCommandObserver = previousCommands;
                    redactionAppearanceAnnotation = previousAppearanceOwner;
                }
                for (var resource = transparencyResourceNodes; resource is not null; resource = resource.Next)
                {
                    Node(); if (appearances.Contains(resource.Identity)) continue;
                    var header = c.Asynchronous ? await ReadImportObjectAsync(resource.Identity).ConfigureAwait(false) : ReadImportObject(resource.Identity);
                    if (header.Stream && header.Value is Dictionary rd)
                    {
                        bool program = TryGet(rd, "Subtype", out var st) && await c.Resolve(st).ConfigureAwait(false) is Name sn && Matches(sn.Bytes, "Form");
                        program |= TryGet(rd, "PatternType", out var pt) && await c.Resolve(pt).ConfigureAwait(false) is Number { Integer: 1 };
                        if (program) await ChargeAppearance(resource.Identity).ConfigureAwait(false);
                    }
                }
                for (var resource = transparencyResourceNodes; resource is not null; resource = resource.Next)
                { Node(); if (!c.Data.AnnotationGeometryComplete.Contains(resource.Identity)) { c.Reserve(96); c.Data.AnnotationGeometryComplete.Add(resource.Identity); } }
                if (importCopier is not null && sourceOptionalContent is not { Active: true } && await Get(d, "AP").ConfigureAwait(false) is Dictionary apMap)
                    inert[slotIndex] |= await SourceLinkAppearanceHasInertOptionalContent(c, apMap, page.Resources).ConfigureAwait(false);
            }

            async ValueTask<int> Target(Dictionary d, string key, bool required)
            {
                if (!TryGet(d, key, out var rawTarget) || rawTarget is Null) { if (required) throw AnnotationUnsupported(c.Origin); return -1; }
                for (int i = 0; i < originals.Length; i++) { Node(); if (rawTarget is Reference a && originals[i] is Reference b && a == b || ReferenceEquals(rawTarget, originals[i])) return i; }
                var target = await c.Resolve(rawTarget).ConfigureAwait(false);
                for (int i = 0; i < dictionaries.Length; i++) { Node(); if (ReferenceEquals(target, dictionaries[i])) return i; }
                throw AnnotationUnsupported(c.Origin);
            }
        }

        async ValueTask CaptureSanitizationHiddenAnnotation(SourceNavigationContext context,
            SourceNavigationPage page, int pageIndex, IReadOnlyList<Value>? annotationEntries, int annotationCount, Value annotationEntry,
            Dictionary annotation, string annotationSubtype, PdfPageBox rectangle, uint annotationFlags,
            bool[] removals, int annotationIndex)
        {
            bool hiddenByOptionalContent = annotationCount == 1
                && annotationSubtype is ("Text" or "Square" or "Circle" or "Stamp" or "Line" or "Ink" or "Polygon" or "PolyLine" or "Highlight" or "Underline" or "StrikeOut" or "Squiggly" or "Link" or "FreeText" or "Caret" or "Redact")
                && (annotationFlags == 0 || annotationFlags == 32)
                && TryGet(annotation, "OC", out var optionalMembership)
                && await IsHiddenOptionalContentMembership(optionalMembership).ConfigureAwait(false);

            if (annotationCount == 2 && (annotationSubtype is "Text" or "Popup"))
            {
                await CaptureHiddenPopupPair().ConfigureAwait(false);
                return;
            }

            if (context.Pages.Count != 1 || pageIndex != 0 || annotationCount != 1
                || annotationEntries is not { Count: 1 } || annotationEntry is not Reference annotationReference
                || annotationSubtype is not ("Text" or "Square" or "Circle" or "Stamp" or "Line" or "Ink" or "Polygon" or "PolyLine" or "Highlight" or "Underline" or "StrikeOut" or "Squiggly" or "Link" or "FreeText" or "Caret" or "Redact")
                || ((annotationFlags & 2u) == 0
                    && !hiddenByOptionalContent
                    && ((annotationFlags & 32u) == 0
                        || (annotationFlags & 256u) != 0
                        || (annotationFlags & ~0x3FFu) != 0))
                || rectangle != new PdfPageBox(10, 20, 80, 40)
                || !TryGet(page.Dictionary, "Annots", out var rawAnnots)
                || rawAnnots is not Array { Items.Count: 1 } directAnnots
                || directAnnots.Items[0] is not Reference directAnnotation || directAnnotation != annotationReference
                || !TryGet(page.Dictionary, "Resources", out var rawResources)
                || rawResources is not Dictionary { Items.Count: 0 }
                || !TryGet(page.Dictionary, "Contents", out var rawContents)
                || rawContents is not Reference contentReference)
                throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");

            var content = context.Asynchronous
                ? await ReadImportObjectAsync(contentReference).ConfigureAwait(false)
                : ReadImportObject(contentReference);
            if (!content.Stream || content.Length != 0
                || content.Value is not Dictionary { Items.Count: 1 } contentDictionary
                || !TryGet(contentDictionary, "Length", out var length)
                || length is not Number { Integer: 0 })
                throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");

            if (annotationSubtype == "Text")
            {
                if (annotation.Items.Count != (hiddenByOptionalContent ? 9 : 8)
                    || !TryGet(annotation, "Contents", out var rawTextContents) || rawTextContents is not BlankPageParser.Text
                    || !TryGet(annotation, "T", out var rawTextAuthor) || rawTextAuthor is not BlankPageParser.Text)
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
                if (!TryGet(annotation, "Name", out var rawName)
                    || rawName is not Name icon || !Matches(icon.Bytes, "Note"))
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype == "Stamp")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
                    || !TryGet(annotation, "Name", out var rawName)
                    || rawName is not Name stampName || !Matches(stampName.Bytes, "Draft"))
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype == "Line")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
                    || !TryGet(annotation, "L", out var rawLine)
                    || rawLine is not Array { Items.Count: 4 } line
                    || line.Items[0] is not Number { Integer: 10 }
                    || line.Items[1] is not Number { Integer: 20 }
                    || line.Items[2] is not Number { Integer: 80 }
                    || line.Items[3] is not Number { Integer: 40 })
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype == "Ink")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
                    || !TryGet(annotation, "InkList", out var rawInkList)
                    || rawInkList is not Array { Items.Count: 1 } inkPaths
                    || inkPaths.Items[0] is not Array { Items.Count: 4 } inkPath
                    || inkPath.Items[0] is not Number { Integer: 10 }
                    || inkPath.Items[1] is not Number { Integer: 20 }
                    || inkPath.Items[2] is not Number { Integer: 80 }
                    || inkPath.Items[3] is not Number { Integer: 40 })
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype == "Polygon")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
                    || !TryGet(annotation, "Vertices", out var rawVertices)
                    || rawVertices is not Array { Items.Count: 6 } vertices
                    || vertices.Items[0] is not Number { Integer: 10 }
                    || vertices.Items[1] is not Number { Integer: 20 }
                    || vertices.Items[2] is not Number { Integer: 80 }
                    || vertices.Items[3] is not Number { Integer: 20 }
                    || vertices.Items[4] is not Number { Integer: 40 }
                    || vertices.Items[5] is not Number { Integer: 40 })
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype == "PolyLine")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
                    || !TryGet(annotation, "Vertices", out var rawVertices)
                    || rawVertices is not Array { Items.Count: 4 } vertices
                    || vertices.Items[0] is not Number { Integer: 10 }
                    || vertices.Items[1] is not Number { Integer: 20 }
                    || vertices.Items[2] is not Number { Integer: 80 }
                    || vertices.Items[3] is not Number { Integer: 40 })
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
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
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype == "Link")
            {
                if (TryGet(annotation, "A", out var rawAction) && rawAction is not Null)
                {
                    if (!sanitizationActionsSelected || annotationFlags != 2
                        || annotation.Items.Count != 6
                        || rawAction is not (Dictionary or Reference))
                        throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
                }
                else if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0)
                    || !TryGet(annotation, "Dest", out var rawDestination)
                    || rawDestination is not Array { Items.Count: 2 } destination
                    || destination.Items[0] is not Reference destinationPage
                    || destinationPage != page.Reference
                    || destination.Items[1] is not Name destinationFit
                    || !Matches(destinationFit.Bytes, "Fit"))
                    throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            }
            else if (annotationSubtype is "FreeText" or "Caret")
            {
                if (annotation.Items.Count != 6 + (hiddenByOptionalContent ? 1 : 0) || !TryGet(annotation, "Contents", out var rawFreeTextContents)
                    || rawFreeTextContents is not BlankPageParser.Text)
                    throw SanitizationUnsupported(annotationSubtype == "Caret"
                        ? "I65-hidden-caret-annotation-unsupported" : "I65-hidden-freetext-annotation-unsupported");
            }
            else if (annotationSubtype == "Redact")
            {
                if (annotation.Items.Count != 7 + (hiddenByOptionalContent ? 1 : 0) || !TryGet(annotation, "Contents", out var rawRedactContents)
                    || rawRedactContents is not BlankPageParser.Text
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
                    throw SanitizationUnsupported("I65-hidden-redact-annotation-unsupported");
            }
            else if (annotation.Items.Count != 5 + (hiddenByOptionalContent ? 1 : 0))
                throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");

            for (int i = 0; i < annotation.Items.Count; i++)
            {
                var entry = annotation.Items.ElementAt(i);
                Node();
                bool known = Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                    || Matches(entry.Key, "P") || Matches(entry.Key, "Rect") || Matches(entry.Key, "F")
                    || annotationSubtype == "Text" && (Matches(entry.Key, "Contents") || Matches(entry.Key, "T") || Matches(entry.Key, "Name"))
                    || hiddenByOptionalContent && Matches(entry.Key, "OC")
                    || annotationSubtype == "Stamp" && Matches(entry.Key, "Name")
                    || annotationSubtype == "Line" && Matches(entry.Key, "L")
                    || annotationSubtype == "Ink" && Matches(entry.Key, "InkList")
                    || (annotationSubtype is "Polygon" or "PolyLine") && Matches(entry.Key, "Vertices")
                    || (annotationSubtype is "Highlight" or "Underline" or "StrikeOut" or "Squiggly") && Matches(entry.Key, "QuadPoints")
                    || annotationSubtype == "Link" && (Matches(entry.Key, "Dest")
                        || sanitizationActionsSelected && Matches(entry.Key, "A"))
                    || (annotationSubtype is "FreeText" or "Caret" or "Redact") && Matches(entry.Key, "Contents")
                    || annotationSubtype == "Redact" && Matches(entry.Key, "QuadPoints");
                if (!known) throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
                for (int j = 0; j < i; j++)
                { Node(); if (entry.Key.AsSpan().SequenceEqual(annotation.Items.ElementAt(j).Key)) throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported"); }
            }
            if (!AnnotationReference(annotation, "P", page.Reference))
                throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");
            removals[annotationIndex] = true;
            sanitizationHiddenAnnotationOwnerOccurrences = checked(sanitizationHiddenAnnotationOwnerOccurrences + 1);
            if (annotationSubtype == "Text")
                sanitizationHiddenTextAnnotationOwnerOccurrences = checked(sanitizationHiddenTextAnnotationOwnerOccurrences + 1);
            if (sanitizationHiddenAnnotationOwnerOccurrences != 1)
                throw SanitizationUnsupported("I65-hidden-text-annotation-unsupported");

            ValueTask<bool> IsHiddenOptionalContentMembership(Value membership)
                => this.IsHiddenOptionalContentMembership(membership,
                    "I65-hidden-optional-content-annotation-unsupported",
                    "I65-hidden-optional-content-annotation-visible-unsupported", Node);

            async ValueTask CaptureHiddenPopupPair()
            {
                if (context.Pages.Count != 1 || pageIndex != 0 || annotationEntries is not { Count: 2 }
                    || annotationEntry is not Reference currentReference
                    || annotationEntries[0] is not Reference textReference
                    || annotationEntries[1] is not Reference popupReference
                    || textReference == popupReference
                    || !TryGet(page.Dictionary, "Annots", out var pairRawAnnots)
                    || pairRawAnnots is not Array { Items.Count: 2 } pairAnnots
                    || pairAnnots.Items[0] is not Reference directText || directText != textReference
                    || pairAnnots.Items[1] is not Reference directPopup || directPopup != popupReference
                    || !TryGet(page.Dictionary, "Resources", out var pairRawResources)
                    || pairRawResources is not Dictionary { Items.Count: 0 }
                    || !TryGet(page.Dictionary, "Contents", out var pairRawContents)
                    || pairRawContents is not Reference pairContentReference)
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");

                var textDictionary = await context.Resolve(textReference).ConfigureAwait(false) as Dictionary;
                var popupDictionary = await context.Resolve(popupReference).ConfigureAwait(false) as Dictionary;
                if (textDictionary is null || popupDictionary is null
                    || await Name(textDictionary, "Subtype", true).ConfigureAwait(false) != "Text"
                    || await Name(popupDictionary, "Subtype", true).ConfigureAwait(false) != "Popup"
                    || !TryGet(textDictionary, "Type", out var rawTextType)
                    || rawTextType is not Name textType || !Matches(textType.Bytes, "Annot")
                    || !TryGet(popupDictionary, "Type", out var rawPopupType)
                    || rawPopupType is not Name popupType || !Matches(popupType.Bytes, "Annot")
                    || !TryGet(textDictionary, "F", out var rawTextFlags)
                    || rawTextFlags is not Number { Integer: 0 }
                    || !TryGet(popupDictionary, "F", out var rawPopupFlags)
                    || rawPopupFlags is not Number popupFlags || popupFlags.Integer < 0
                    || popupFlags.Integer > uint.MaxValue
                    || (popupFlags.Integer & 2L) == 0
                        && ((popupFlags.Integer & 32L) == 0
                            || (popupFlags.Integer & 256L) != 0
                            || (popupFlags.Integer & ~0x3FFL) != 0)
                    || !AnnotationReference(textDictionary, "P", page.Reference)
                    || !AnnotationReference(popupDictionary, "P", page.Reference)
                    || !TryGet(textDictionary, "Popup", out var rawTextPopup)
                    || rawTextPopup is not Reference textPopupReference || textPopupReference != popupReference
                    || !TryGet(popupDictionary, "Parent", out var rawPopupParent)
                    || rawPopupParent is not Reference popupParentReference || popupParentReference != textReference
                    || await Rectangle(textDictionary).ConfigureAwait(false) != new PdfPageBox(10, 20, 80, 40)
                    || await Rectangle(popupDictionary).ConfigureAwait(false) != new PdfPageBox(10, 20, 80, 40))
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");

                bool popupHasOptionalContent = TryGet(popupDictionary, "OC", out var popupOptionalContent);
                bool popupHiddenByOptionalContent = popupFlags.Integer == 32 && popupHasOptionalContent
                    && await IsHiddenOptionalContentMembership(popupOptionalContent).ConfigureAwait(false);
                bool popupHiddenByFlags = !popupHasOptionalContent
                    && ((popupFlags.Integer & 2L) != 0 || popupFlags.Integer == 32);
                if (!popupHiddenByFlags && !popupHiddenByOptionalContent)
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");

                ValidateKeys(textDictionary, "Popup");
                ValidateKeys(popupDictionary, "Parent", popupHiddenByOptionalContent);
                var pairContent = context.Asynchronous
                    ? await ReadImportObjectAsync(pairContentReference).ConfigureAwait(false)
                    : ReadImportObject(pairContentReference);
                if (!pairContent.Stream || pairContent.Length != 0
                    || pairContent.Value is not Dictionary { Items.Count: 1 } pairContentDictionary
                    || !TryGet(pairContentDictionary, "Length", out var pairLength)
                    || pairLength is not Number { Integer: 0 })
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");

                if (sanitizationHiddenAnnotationRetainedOccurrences is not (0 or 1))
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");
                sanitizationHiddenAnnotationRetainedOccurrences = 1;
                sanitizationHiddenAnnotationRetainedIdentity = new(textReference.Object, textReference.Generation);
                sanitizationHiddenAnnotationRemovedIdentity = new(popupReference.Object, popupReference.Generation);
                if (annotationSubtype == "Text")
                {
                    if (currentReference != textReference || annotationFlags != 0 || rectangle != new PdfPageBox(10, 20, 80, 40))
                        throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");
                    return;
                }
                if (currentReference != popupReference || rectangle != new PdfPageBox(10, 20, 80, 40))
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");
                removals[annotationIndex] = true;
                sanitizationHiddenAnnotationOwnerOccurrences = checked(sanitizationHiddenAnnotationOwnerOccurrences + 1);
                if (sanitizationHiddenAnnotationOwnerOccurrences != 1)
                    throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");

                void ValidateKeys(Dictionary dictionary, string associationKey, bool optionalContent = false)
                {
                    if (dictionary.Items.Count != 6 + (optionalContent ? 1 : 0))
                        throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");
                    for (int i = 0; i < dictionary.Items.Count; i++)
                    {
                        var entry = dictionary.Items.ElementAt(i);
                        Node();
                        if (!(Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                            || Matches(entry.Key, "P") || Matches(entry.Key, "Rect") || Matches(entry.Key, "F")
                            || Matches(entry.Key, associationKey) || optionalContent && Matches(entry.Key, "OC")))
                            throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");
                        for (int j = 0; j < i; j++)
                        {
                            Node();
                            if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(j).Key))
                                throw SanitizationUnsupported("I65-hidden-popup-annotation-unsupported");
                        }
                    }
                }
            }
        }

        PdfException SanitizationUnsupported(string reason)
            => redactionOperation is IPdfSanitizationOperation sanitization
                ? sanitization.UnsupportedSanitization(reason) : AnnotationUnsupported(c.Origin);
        c.Data.AnnotationPages = pages;

        void Node() { budget.Work(1, c.Origin); if (++c.AnnotationNodes > c.Limits.Annotations.MaxAnnotationNodes) throw budget.Limit("MaxAnnotationNodes", c.Origin); }
        void Text(long n) { budget.Work(n, c.Origin); c.AnnotationTextBytes = checked(c.AnnotationTextBytes + n); if (c.AnnotationTextBytes > c.Limits.Annotations.MaxAnnotationTextBytes) throw budget.Limit("MaxAnnotationTextBytes", c.Origin); }
        ValueTask<Value?> Get(Dictionary d, string key) => SourceNavigationOptional(c, d, key);
        async ValueTask<string?> String(Dictionary d, string key, bool stream = false)
        {
            if (!TryGet(d, key, out var raw) || raw is Null) return null;
            byte[]? payload = null; long held = 0;
            try
            {
                if (stream && raw is Reference r)
                {
                    var header = c.Asynchronous ? await ReadImportObjectAsync(r).ConfigureAwait(false) : ReadImportObject(r);
                    if (header.Stream)
                    {
                        if (header.Value is not Dictionary sd) throw AnnotationMalformed(c.Origin);
                        foreach (var pair in sd.Items) { Node(); if (!Matches(pair.Key, "Length") && !Matches(pair.Key, "Filter") && !Matches(pair.Key, "DecodeParms") && !Matches(pair.Key, "DL") && await c.Resolve(pair.Value).ConfigureAwait(false) is not Null) throw AnnotationUnsupported(c.Origin); }
                        payload = c.Asynchronous ? await ReadImageCodecPayloadAsync(r, c.Origin, false, maximumBytes: c.Limits.Annotations.MaxAnnotationTextBytes - c.AnnotationTextBytes, useImageLimit: false, limitName: "MaxAnnotationTextBytes").ConfigureAwait(false)
                            : ReadImageCodecPayload(r, c.Origin, false, maximumBytes: c.Limits.Annotations.MaxAnnotationTextBytes - c.AnnotationTextBytes, useImageLimit: false, limitName: "MaxAnnotationTextBytes");
                        held = ImageCodecArrayStorage(payload.Length); raw = new Text(payload);
                    }
                }
                var value = await c.Resolve(raw).ConfigureAwait(false); if (value is Null) return null;
                if (value is not BlankPageParser.Text) throw AnnotationMalformed(c.Origin); string result = SourceNavigationText(c, value); Text(3L * result.Length); return result;
            }
            finally { RetireSecurityPayload(payload); payload = null; budget.ReleaseStorage(held); }
        }
        async ValueTask<string?> Name(Dictionary d, string key, bool required = false)
        {
            var value = await Get(d, key).ConfigureAwait(false); if (value is null) { if (required) throw AnnotationMalformed(c.Origin); return null; }
            if (value is not BlankPageParser.Name) throw AnnotationMalformed(c.Origin); string result = SourceNavigationText(c, value, true); Text(3L * result.Length); return result;
        }
        async ValueTask<bool> Flag(Dictionary d, string key) { var value = await Get(d, key).ConfigureAwait(false); return value is null ? false : value is Boolean b ? b.IsTrue : throw AnnotationMalformed(c.Origin); }
        double Coordinate(Value value) { Node(); if (value is not Number n) throw AnnotationMalformed(c.Origin); double result = n.Integer is { } integer ? integer : n.Real; return double.IsFinite(result) ? result : throw AnnotationMalformed(c.Origin); }
        async ValueTask<PdfPageBox> Rectangle(Dictionary d)
        {
            Points(4);
            if (await Get(d, "Rect").ConfigureAwait(false) is not Array { Items.Count: 4 } a) throw AnnotationMalformed(c.Origin);
            var values = new double[4]; c.Reserve(64); for (int i = 0; i < 4; i++) values[i] = Coordinate(await c.Resolve(a.Items[i]).ConfigureAwait(false));
            c.Reserve(128, true); return new(values[0], values[1], values[2], values[3]);
        }
        async ValueTask<PdfAnnotationColor?> Color(Dictionary d, string key)
        {
            var value = await Get(d, key).ConfigureAwait(false); if (value is null) return null;
            if (value is not Array a || a.Items.Count is not (0 or 1 or 3 or 4)) throw AnnotationMalformed(c.Origin);
            c.Reserve(256L + 16L * a.Items.Count, true); var components = new double[a.Items.Count];
            for (int i = 0; i < components.Length; i++) { components[i] = Coordinate(await c.Resolve(a.Items[i]).ConfigureAwait(false)); if (components[i] is < 0 or > 1) throw AnnotationMalformed(c.Origin); }
            return new(components);
        }
        async ValueTask<PdfAnnotationAppearanceInfo> Appearance(Dictionary d)
        {
            var value = await Get(d, "AP").ConfigureAwait(false); bool n = false, r = false, down = false, stateMap = false; var names = new List<string>(); c.Reserve(128);
            if (value is not null)
            {
                if (value is not Dictionary map) throw AnnotationMalformed(c.Origin);
                foreach (var entry in map.Items)
                {
                    Node(); bool normal = Matches(entry.Key, "N"); if (!normal && !Matches(entry.Key, "R") && !Matches(entry.Key, "D")) { if (await c.Resolve(entry.Value).ConfigureAwait(false) is not Null) throw AnnotationUnsupported(c.Origin); continue; }
                    bool present = false; var raw = entry.Value;
                    if (raw is Reference reference)
                    {
                        var header = c.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                        if (header.Stream) { await ChargeAppearance(reference).ConfigureAwait(false); present = true; }
                        else raw = header.Value;
                    }
                    if (!present && raw is not Null)
                    {
                        if (await c.Resolve(raw).ConfigureAwait(false) is not Dictionary states) throw AnnotationMalformed(c.Origin);
                        if (normal) stateMap = true;
                        foreach (var state in states.Items)
                        { Node(); if (state.Value is not Reference sr) throw AnnotationMalformed(c.Origin); await ChargeAppearance(sr).ConfigureAwait(false); if (normal) { c.Reserve(192L + state.Key.Length * 4L, true); names.Add(SourceNavigationText(c, new Name(state.Key), true)); } }
                        present = true;
                    }
                    if (normal) n = present; else if (Matches(entry.Key, "R")) r = present; else down = present;
                }
            }
            c.Reserve(256L + names.Count * 16L, true); return new(n, r, down, stateMap, await Name(d, "AS").ConfigureAwait(false), names.ToArray());
        }
        async ValueTask ChargeAppearance(Reference reference)
        {
            Node(); if (appearances.Contains(reference)) return; c.Reserve(96); appearances.Add(reference);
            byte[]? bytes = null; long held = 0;
            try
            {
                bytes = c.Asynchronous ? await ReadImageCodecPayloadAsync(reference, c.Origin, false, maximumBytes: c.Limits.Annotations.MaxAnnotationAppearanceBytes - c.AnnotationAppearanceBytes, useImageLimit: false, limitName: "MaxAnnotationAppearanceBytes").ConfigureAwait(false)
                    : ReadImageCodecPayload(reference, c.Origin, false, maximumBytes: c.Limits.Annotations.MaxAnnotationAppearanceBytes - c.AnnotationAppearanceBytes, useImageLimit: false, limitName: "MaxAnnotationAppearanceBytes");
                held = ImageCodecArrayStorage(bytes.Length); c.AnnotationAppearanceBytes += bytes.Length;
                c.Reserve(96); c.Data.AnnotationDecoded[reference] = bytes.Length;
                Points(4); c.Data.AnnotationGeometry.TryGetValue(reference, out long geometry); if (!c.Data.AnnotationGeometry.ContainsKey(reference)) c.Reserve(96); c.Data.AnnotationGeometry[reference] = checked(geometry + 4);
            }
            finally { RetireSecurityPayload(bytes); bytes = null; budget.ReleaseStorage(held); }
        }
        async ValueTask<PdfLinkHighlightMode?> Highlight(Dictionary d)
        { string? value = await Name(d, "H").ConfigureAwait(false); return value switch { null => null, "N" => PdfLinkHighlightMode.None, "I" => PdfLinkHighlightMode.Invert, "O" => PdfLinkHighlightMode.Outline, "P" => PdfLinkHighlightMode.Push, _ => throw AnnotationUnsupported(c.Origin) }; }
        async ValueTask<PdfAnnotationQuad[]> Quads(Dictionary d,bool markup=false)
        {
            var value = await Get(d, "QuadPoints").ConfigureAwait(false); if (value is null) {if(markup)throw AnnotationMalformed(c.Origin);return [];}
            if (value is not Array a || a.Items.Count % 8 != 0) throw AnnotationMalformed(c.Origin);
            if(markup)
            {
                c.Reserve(96L+8L*a.Items.Count);var numbers=new double[a.Items.Count];
                for(int at=0;at<numbers.Length;at++)numbers[at]=Coordinate(await c.Resolve(a.Items[at]).ConfigureAwait(false));
                return AnnotationMarkupQuadGeometry.CaptureNative(numbers,n=>c.Reserve(n,true),budget.ReleaseStorage,
                    n=>budget.Work(n,c.Origin),Points,()=>AnnotationMalformed(c.Origin),()=>AnnotationUnsupported(c.Origin),n=>budget.Storage(n,c.Origin));
            }
            Points(a.Items.Count / 2);
            c.Reserve(128L + 160L * (a.Items.Count / 8), true); var result = new PdfAnnotationQuad[a.Items.Count / 8];
            for (int q = 0; q < result.Length; q++) { var points = new PdfAnnotationPoint[4]; c.Reserve(128); for (int i = 0; i < 4; i++) points[i] = new(Coordinate(await c.Resolve(a.Items[q * 8 + i * 2]).ConfigureAwait(false)), Coordinate(await c.Resolve(a.Items[q * 8 + i * 2 + 1]).ConfigureAwait(false))); result[q] = new(points[0], points[1], points[2], points[3]); } return result;
        }
        async ValueTask<IReadOnlyList<PdfAnnotationPoint>[]> InkPaths(Dictionary d)
        {
            if (await Get(d, "InkList").ConfigureAwait(false) is not Array paths) throw AnnotationMalformed(c.Origin);
            if (paths.Items.Count == 0) throw AnnotationUnsupported(c.Origin);
            c.Reserve(64L + 8L * paths.Items.Count); var raw = new double[paths.Items.Count][];
            for (int i = 0; i < raw.Length; i++)
            {
                Node();
                if (await c.Resolve(paths.Items[i]).ConfigureAwait(false) is not Array path || path.Items.Count % 2 != 0)
                    throw AnnotationMalformed(c.Origin);
                if (path.Items.Count < 4) throw AnnotationUnsupported(c.Origin);
                Points(path.Items.Count / 2);
                c.Reserve(64L + 8L * path.Items.Count); var coordinates = new double[path.Items.Count];
                for (int j = 0; j < coordinates.Length; j++) coordinates[j] = Coordinate(await c.Resolve(path.Items[j]).ConfigureAwait(false));
                raw[i] = coordinates;
            }
            return AnnotationInkGeometry.CaptureNative(raw, n => c.Reserve(n, true), n => budget.Work(n, c.Origin),
                n => budget.Work(n, c.Origin), () => AnnotationMalformed(c.Origin), () => AnnotationUnsupported(c.Origin));
        }
        void Points(long n) { Node(); c.AnnotationPoints += n; if (c.AnnotationPoints > c.Limits.Annotations.MaxAnnotationPoints) throw budget.Limit("MaxAnnotationPoints", c.Origin); }
        async ValueTask<PdfAnnotationBorder?> BorderStyle(Dictionary d)
        {
            var value = await Get(d, "BS").ConfigureAwait(false); if (value is null) return null;
            if (value is not Dictionary bs) throw AnnotationMalformed(c.Origin);
            foreach (var entry in bs.Items) { Node(); if (!Matches(entry.Key, "Type") && !Matches(entry.Key, "W") && !Matches(entry.Key, "S") && !Matches(entry.Key, "D") && await c.Resolve(entry.Value).ConfigureAwait(false) is not Null) throw AnnotationUnsupported(c.Origin); }
            if (await Get(bs, "Type").ConfigureAwait(false) is { } type && (type is not Name name || !Matches(name.Bytes, "Border"))) throw AnnotationMalformed(c.Origin);
            double width = await Get(bs, "W").ConfigureAwait(false) is { } w ? Coordinate(w) : 1;
            if (width < 0 || width > 1000) throw AnnotationUnsupported(c.Origin);
            string? style = await Name(bs, "S").ConfigureAwait(false); var kind = style switch { null or "S" => PdfAnnotationBorderStyle.Solid, "D" => PdfAnnotationBorderStyle.Dashed, "B" => PdfAnnotationBorderStyle.Beveled, "I" => PdfAnnotationBorderStyle.Inset, "U" => PdfAnnotationBorderStyle.Underline, _ => throw AnnotationUnsupported(c.Origin) };
            decimal[]? dash = null; if (await Get(bs, "D").ConfigureAwait(false) is { } dv)
            { if (dv is not Array da) throw AnnotationMalformed(c.Origin); Points(da.Items.Count); c.Reserve(128L + 32L * da.Items.Count, true); dash = new decimal[da.Items.Count]; for (int i = 0; i < dash.Length; i++) { double v = Coordinate(await c.Resolve(da.Items[i]).ConfigureAwait(false)); if (v < 0 || v > 1000) throw AnnotationUnsupported(c.Origin); dash[i] = (decimal)v; } }
            c.Reserve(256, true); return new((decimal)width, kind, dash);
        }
        async ValueTask<PdfAnnotationLegacyBorderInfo?> LegacyBorder(Dictionary d)
        {
            var value = await Get(d, "Border").ConfigureAwait(false); if (value is null) return null;
            if (value is not Array a || a.Items.Count is not (3 or 4)) throw AnnotationMalformed(c.Origin);
            double h = Coordinate(await c.Resolve(a.Items[0]).ConfigureAwait(false)), v = Coordinate(await c.Resolve(a.Items[1]).ConfigureAwait(false)), w = Coordinate(await c.Resolve(a.Items[2]).ConfigureAwait(false));
            if (h < 0 || v < 0 || w < 0) throw AnnotationMalformed(c.Origin);
            double[]? dash = null; if (a.Items.Count == 4) { if (await c.Resolve(a.Items[3]).ConfigureAwait(false) is not Array da) throw AnnotationMalformed(c.Origin); Points(da.Items.Count); c.Reserve(128L + 16L * da.Items.Count, true); dash = new double[da.Items.Count]; for (int i = 0; i < dash.Length; i++) dash[i] = Coordinate(await c.Resolve(da.Items[i]).ConfigureAwait(false)); }
            if (dash is not null) { bool positive = dash.Length == 0; foreach (double n in dash) { Node(); if (n < 0) throw AnnotationMalformed(c.Origin); positive |= n > 0; } if (!positive) throw AnnotationMalformed(c.Origin); }
            c.Reserve(256, true); return new(h, v, w, dash);
        }
    }
}
