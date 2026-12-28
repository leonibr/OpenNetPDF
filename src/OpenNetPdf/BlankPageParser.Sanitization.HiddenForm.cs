namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationHiddenFormPageProgram = "q /Fm Do Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenFormProgram = "0 0 10 10 re f"u8.ToArray();

    private static bool SanitizationHiddenFormHasIdentityMatrix(Value value) =>
        value is Array { Items.Count: 6 } matrix
        && matrix.Items[0] is Number { Value: 1 }
        && matrix.Items[1] is Number { Value: 0 }
        && matrix.Items[2] is Number { Value: 0 }
        && matrix.Items[3] is Number { Value: 1 }
        && matrix.Items[4] is Number { Value: 0 }
        && matrix.Items[5] is Number { Value: 0 };

    private static bool SanitizationHiddenFormHasExactBounds(Value value) =>
        value is Array { Items.Count: 4 } bounds
        && bounds.Items[0] is Number { Value: 0 }
        && bounds.Items[1] is Number { Value: 0 }
        && bounds.Items[2] is Number { Value: 10 }
        && bounds.Items[3] is Number { Value: 10 };

    private bool AdmitSanitizationHiddenOptionalForm(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || !TryGet(page, "Contents", out var rawContents))
            return false;
        if (!TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 2 || !TryGet(resources, "XObject", out var rawXObjects)
            || rawXObjects is not Dictionary xObjects || xObjects.Items.Count != 1
            || !TryGet(xObjects, "Fm", out var rawForm) || rawForm is not Reference formReference
            || !TryGet(resources, "Properties", out var rawProperties) || rawProperties is not Dictionary properties
            || properties.Items.Count != 1 || !TryGet(properties, "OC0", out var rawGroup)
            || rawGroup is not Reference groupReference)
            return false;
        Reference contentReference;
        Reference? contentsArrayReference = null;
        Reference? companionContentReference = null;
        bool contentsShapeSupported;
        var contentBodyValidated = false;
        (Value Value, long Start, long Length, bool Stream) content;
        if (rawContents is Reference directContentReference)
        {
            var resolvedContents = ReadImportObject(directContentReference);
            if (resolvedContents.Stream)
            {
                contentReference = directContentReference;
                content = resolvedContents;
                contentsShapeSupported = true;
            }
            else if (resolvedContents.Value is Array indirectContentsArray)
            {
                contentsArrayReference = directContentReference;
                var arrayMatch = TryMatchSanitizationHiddenFormContentsArray(indirectContentsArray);
                if (arrayMatch is not { } match) return false;
                contentReference = match.ContentReference;
                content = match.Content;
                companionContentReference = match.Companion;
                contentsShapeSupported = true;
                contentBodyValidated = true;
            }
            else
            {
                return false;
            }
        }
        else if (rawContents is Array contentArray)
        {
            var arrayMatch = TryMatchSanitizationHiddenFormContentsArray(contentArray);
            if (arrayMatch is not { } match) return false;
            contentReference = match.ContentReference;
            content = match.Content;
            companionContentReference = match.Companion;
            contentsShapeSupported = true;
            contentBodyValidated = true;
        }
        else
        {
            return false;
        }
        if (!content.Stream || content.Value is not Dictionary contentDictionary
            || !TryGet(contentDictionary, "Length", out var contentLength)
            || contentLength is not Number { Integer: >= 0 }
            || !SanitizationHiddenFormStreamShape(contentDictionary, 1)
            || !contentBodyValidated && !SanitizationHiddenFormStreamBodyMatches(contentReference, content,
                sanitizationHiddenFormPageProgram))
            return false;

        budget.Work(32, content.Start);
        if (!contentsShapeSupported || depth != 1 || parent is null || parent.Parent is not null || page.Items.Count != 5
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || contentReference == formReference || contentReference == groupReference || formReference == groupReference
            || contentReference == pageParent || formReference == pageParent || groupReference == pageParent)
            throw UnsupportedHiddenOptionalForm();

        var form = ReadImportObject(formReference);
        if (!form.Stream || form.Value is not Dictionary formDictionary)
            throw UnsupportedHiddenOptionalForm();
        var formEntryCount = 5;
        if (TryGet(formDictionary, "Resources", out var rawFormResources))
        {
            if (rawFormResources is Dictionary { Items.Count: 0 })
            {
                formEntryCount++;
            }
            else if (rawFormResources is Reference formResourcesReference)
            {
                var formResources = ReadImportObject(formResourcesReference);
                if (formResources.Stream || formResources.Value is not Dictionary { Items.Count: 0 })
                    throw UnsupportedHiddenOptionalForm();
                formEntryCount++;
            }
            else
            {
                throw UnsupportedHiddenOptionalForm();
            }
        }
        if (TryGet(formDictionary, "Matrix", out var rawFormMatrix))
        {
            if (!SanitizationHiddenFormHasIdentityMatrix(rawFormMatrix))
                throw UnsupportedHiddenOptionalForm();
            formEntryCount++;
        }
        if (TryGet(formDictionary, "FormType", out var rawFormTypeValue))
        {
            if (rawFormTypeValue is not Number { Integer: 1 })
                throw UnsupportedHiddenOptionalForm();
            formEntryCount++;
        }
        if (TryGet(formDictionary, "Name", out var rawFormName))
        {
            if (rawFormName is not Name)
                throw UnsupportedHiddenOptionalForm();
            formEntryCount++;
        }
        if (!TryGet(formDictionary, "Type", out var rawFormType) || rawFormType is not Name formType || !Matches(formType.Bytes, "XObject")
            || !TryGet(formDictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype || !Matches(subtype.Bytes, "Form")
            || !TryGet(formDictionary, "BBox", out var rawBounds) || !SanitizationHiddenFormHasExactBounds(rawBounds)
            || !TryGet(formDictionary, "OC", out var rawFormGroup) || rawFormGroup is not Reference formMembership
            || formMembership == contentReference || formMembership == formReference || formMembership == pageParent
            || !TryGet(formDictionary, "Length", out var rawFormLength)
            || rawFormLength is not Number { Integer: >= 0 }
            || !SanitizationHiddenFormStreamShape(formDictionary, formEntryCount)
            || !SanitizationHiddenFormStreamBodyMatches(formReference, form,
                sanitizationHiddenFormProgram))
            throw UnsupportedHiddenOptionalForm();

        if (!IsHiddenOptionalContentMembership(formMembership,
                "I65-hidden-optional-content-form-unsupported",
                "I65-hidden-optional-content-form-visible-unsupported",
                () => budget.Work(1, content.Start), allowAllGroupsOffBaseState: true,
                allowInheritedOnBaseState: true,
                allowDefaultOnEmptyOnOverride: true,
                expectedGroupReference: groupReference,
                allowExactFormMembershipDictionary: true,
                allowImplicitAnyOnMembership: true, allowIndirectOffArray: true,
                allowAllOnMembership: true, allowAnyOffAllOffMembership: true,
                allowMultipleGroupOffPolicyMembership: true,
                allowIndirectMultiGroupMembershipArray: true,
                allowBoundedVisibilityExpression: true,
                allowBoundedVisibilityExpressionProperSubset: true).GetAwaiter().GetResult())
            throw UnsupportedHiddenOptionalForm();

        CaptureSanitizationHiddenOptionalForm(contentReference, formReference, contentsArrayReference,
            companionContentReference);
        return true;
    }

    private async ValueTask<bool> AdmitSanitizationHiddenOptionalFormAsync(int pageIndex, int depth,
        Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || !TryGet(page, "Contents", out var rawContents))
            return false;
        if (!TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 2 || !TryGet(resources, "XObject", out var rawXObjects)
            || rawXObjects is not Dictionary xObjects || xObjects.Items.Count != 1
            || !TryGet(xObjects, "Fm", out var rawForm) || rawForm is not Reference formReference
            || !TryGet(resources, "Properties", out var rawProperties) || rawProperties is not Dictionary properties
            || properties.Items.Count != 1 || !TryGet(properties, "OC0", out var rawGroup)
            || rawGroup is not Reference groupReference)
            return false;
        Reference contentReference;
        Reference? contentsArrayReference = null;
        Reference? companionContentReference = null;
        bool contentsShapeSupported;
        var contentBodyValidated = false;
        (Value Value, long Start, long Length, bool Stream) content;
        if (rawContents is Reference directContentReference)
        {
            var resolvedContents = await ReadImportObjectAsync(directContentReference).ConfigureAwait(false);
            if (resolvedContents.Stream)
            {
                contentReference = directContentReference;
                content = resolvedContents;
                contentsShapeSupported = true;
            }
            else if (resolvedContents.Value is Array indirectContentsArray)
            {
                contentsArrayReference = directContentReference;
                var arrayMatch = await TryMatchSanitizationHiddenFormContentsArrayAsync(indirectContentsArray)
                    .ConfigureAwait(false);
                if (arrayMatch is not { } match) return false;
                contentReference = match.ContentReference;
                content = match.Content;
                companionContentReference = match.Companion;
                contentsShapeSupported = true;
                contentBodyValidated = true;
            }
            else
            {
                return false;
            }
        }
        else if (rawContents is Array contentArray)
        {
            var arrayMatch = await TryMatchSanitizationHiddenFormContentsArrayAsync(contentArray)
                .ConfigureAwait(false);
            if (arrayMatch is not { } match) return false;
            contentReference = match.ContentReference;
            content = match.Content;
            companionContentReference = match.Companion;
            contentsShapeSupported = true;
            contentBodyValidated = true;
        }
        else
        {
            return false;
        }
        if (!content.Stream || content.Value is not Dictionary contentDictionary
            || !TryGet(contentDictionary, "Length", out var contentLength)
            || contentLength is not Number { Integer: >= 0 }
            || !SanitizationHiddenFormStreamShape(contentDictionary, 1)
            || !contentBodyValidated && !await SanitizationHiddenFormStreamBodyMatchesAsync(contentReference, content,
                sanitizationHiddenFormPageProgram).ConfigureAwait(false))
            return false;

        budget.Work(32, content.Start);
        if (!contentsShapeSupported || depth != 1 || parent is null || parent.Parent is not null || page.Items.Count != 5
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || contentReference == formReference || contentReference == groupReference || formReference == groupReference
            || contentReference == pageParent || formReference == pageParent || groupReference == pageParent)
            throw UnsupportedHiddenOptionalForm();

        var form = await ReadImportObjectAsync(formReference).ConfigureAwait(false);
        if (!form.Stream || form.Value is not Dictionary formDictionary)
            throw UnsupportedHiddenOptionalForm();
        var formEntryCount = 5;
        if (TryGet(formDictionary, "Resources", out var rawFormResources))
        {
            if (rawFormResources is Dictionary { Items.Count: 0 })
            {
                formEntryCount++;
            }
            else if (rawFormResources is Reference formResourcesReference)
            {
                var formResources = await ReadImportObjectAsync(formResourcesReference).ConfigureAwait(false);
                if (formResources.Stream || formResources.Value is not Dictionary { Items.Count: 0 })
                    throw UnsupportedHiddenOptionalForm();
                formEntryCount++;
            }
            else
            {
                throw UnsupportedHiddenOptionalForm();
            }
        }
        if (TryGet(formDictionary, "Matrix", out var rawFormMatrix))
        {
            if (!SanitizationHiddenFormHasIdentityMatrix(rawFormMatrix))
                throw UnsupportedHiddenOptionalForm();
            formEntryCount++;
        }
        if (TryGet(formDictionary, "FormType", out var rawFormTypeValue))
        {
            if (rawFormTypeValue is not Number { Integer: 1 })
                throw UnsupportedHiddenOptionalForm();
            formEntryCount++;
        }
        if (TryGet(formDictionary, "Name", out var rawFormName))
        {
            if (rawFormName is not Name)
                throw UnsupportedHiddenOptionalForm();
            formEntryCount++;
        }
        if (!TryGet(formDictionary, "Type", out var rawFormType) || rawFormType is not Name formType || !Matches(formType.Bytes, "XObject")
            || !TryGet(formDictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype || !Matches(subtype.Bytes, "Form")
            || !TryGet(formDictionary, "BBox", out var rawBounds) || !SanitizationHiddenFormHasExactBounds(rawBounds)
            || !TryGet(formDictionary, "OC", out var rawFormGroup) || rawFormGroup is not Reference formMembership
            || formMembership == contentReference || formMembership == formReference || formMembership == pageParent
            || !TryGet(formDictionary, "Length", out var rawFormLength)
            || rawFormLength is not Number { Integer: >= 0 }
            || !SanitizationHiddenFormStreamShape(formDictionary, formEntryCount)
            || !await SanitizationHiddenFormStreamBodyMatchesAsync(formReference, form,
                sanitizationHiddenFormProgram).ConfigureAwait(false))
            throw UnsupportedHiddenOptionalForm();

        if (!await IsHiddenOptionalContentMembership(formMembership,
                "I65-hidden-optional-content-form-unsupported",
                "I65-hidden-optional-content-form-visible-unsupported",
                () => budget.Work(1, content.Start), allowAllGroupsOffBaseState: true,
                allowInheritedOnBaseState: true,
                allowDefaultOnEmptyOnOverride: true,
                expectedGroupReference: groupReference,
                allowExactFormMembershipDictionary: true,
                allowImplicitAnyOnMembership: true, allowIndirectOffArray: true,
                allowAllOnMembership: true, allowAnyOffAllOffMembership: true,
                allowMultipleGroupOffPolicyMembership: true,
                allowIndirectMultiGroupMembershipArray: true,
                allowBoundedVisibilityExpression: true,
                allowBoundedVisibilityExpressionProperSubset: true).ConfigureAwait(false))
            throw UnsupportedHiddenOptionalForm();

        CaptureSanitizationHiddenOptionalForm(contentReference, formReference, contentsArrayReference,
            companionContentReference);
        return true;
    }

    private (Reference ContentReference, (Value Value, long Start, long Length, bool Stream) Content,
        Reference? Companion)? TryMatchSanitizationHiddenFormContentsArray(Array array)
    {
        if (array.Items.Count == 0) return null;

        Reference? hiddenContentReference = null;
        (Value Value, long Start, long Length, bool Stream)? hiddenContent = null;
        Reference? emptyContentReference = null;
        var emptyContentCount = 0;
        var unsupportedEntry = array.Items.Count is not (1 or 2);
        foreach (var item in array.Items)
        {
            budget.Work(1);
            if (item is not Reference streamReference)
            {
                unsupportedEntry = true;
                continue;
            }
            var candidate = ReadImportObject(streamReference);
            if (!candidate.Stream || candidate.Value is not Dictionary dictionary
                || !TryGet(dictionary, "Length", out var rawLength)
                || rawLength is not Number { Integer: >= 0 })
            {
                unsupportedEntry = true;
                continue;
            }

            if (candidate.Length == 0)
            {
                if (dictionary.Items.Count != 1 || TryGet(dictionary, "Filter", out _)
                    || !SanitizationStreamBodyMatches(candidate.Start, candidate.Length, []))
                    unsupportedEntry = true;
                emptyContentCount++;
                emptyContentReference = streamReference;
                continue;
            }

            if (SanitizationHiddenFormStreamShape(dictionary, 1)
                && SanitizationHiddenFormStreamBodyMatches(streamReference, candidate, []))
            {
                emptyContentCount++;
                emptyContentReference = streamReference;
                continue;
            }

            if (hiddenContentReference is null
                && SanitizationHiddenFormStreamShape(dictionary, 1)
                && SanitizationHiddenFormStreamBodyMatches(streamReference, candidate,
                    sanitizationHiddenFormPageProgram))
            {
                hiddenContentReference = streamReference;
                hiddenContent = candidate;
            }
            else
            {
                unsupportedEntry = true;
            }
        }

        if (hiddenContentReference is null || hiddenContent is null) return null;
        if (unsupportedEntry || array.Items.Count == 1 && emptyContentCount != 0
            || array.Items.Count == 2 && emptyContentCount != 1)
            throw UnsupportedHiddenOptionalForm();

        return (hiddenContentReference, hiddenContent.Value, emptyContentReference);
    }

    private async ValueTask<(Reference ContentReference, (Value Value, long Start, long Length, bool Stream) Content,
        Reference? Companion)?> TryMatchSanitizationHiddenFormContentsArrayAsync(Array array)
    {
        if (array.Items.Count == 0) return null;

        Reference? hiddenContentReference = null;
        (Value Value, long Start, long Length, bool Stream)? hiddenContent = null;
        Reference? emptyContentReference = null;
        var emptyContentCount = 0;
        var unsupportedEntry = array.Items.Count is not (1 or 2);
        foreach (var item in array.Items)
        {
            budget.Work(1);
            if (item is not Reference streamReference)
            {
                unsupportedEntry = true;
                continue;
            }
            var candidate = await ReadImportObjectAsync(streamReference).ConfigureAwait(false);
            if (!candidate.Stream || candidate.Value is not Dictionary dictionary
                || !TryGet(dictionary, "Length", out var rawLength)
                || rawLength is not Number { Integer: >= 0 })
            {
                unsupportedEntry = true;
                continue;
            }

            if (candidate.Length == 0)
            {
                if (dictionary.Items.Count != 1 || TryGet(dictionary, "Filter", out _)
                    || !await SanitizationStreamBodyMatchesAsync(candidate.Start, candidate.Length, []).ConfigureAwait(false))
                    unsupportedEntry = true;
                emptyContentCount++;
                emptyContentReference = streamReference;
                continue;
            }

            if (SanitizationHiddenFormStreamShape(dictionary, 1)
                && await SanitizationHiddenFormStreamBodyMatchesAsync(streamReference, candidate, [])
                    .ConfigureAwait(false))
            {
                emptyContentCount++;
                emptyContentReference = streamReference;
                continue;
            }

            if (hiddenContentReference is null
                && SanitizationHiddenFormStreamShape(dictionary, 1)
                && await SanitizationHiddenFormStreamBodyMatchesAsync(streamReference, candidate,
                    sanitizationHiddenFormPageProgram).ConfigureAwait(false))
            {
                hiddenContentReference = streamReference;
                hiddenContent = candidate;
            }
            else
            {
                unsupportedEntry = true;
            }
        }

        if (hiddenContentReference is null || hiddenContent is null) return null;
        if (unsupportedEntry || array.Items.Count == 1 && emptyContentCount != 0
            || array.Items.Count == 2 && emptyContentCount != 1)
            throw UnsupportedHiddenOptionalForm();

        return (hiddenContentReference, hiddenContent.Value, emptyContentReference);
    }

    private bool SanitizationHiddenFormStreamShape(Dictionary dictionary, int unfilteredEntryCount)
    {
        bool hasFilter = TryGet(dictionary, "Filter", out var rawFilter);
        return dictionary.Items.Count == unfilteredEntryCount + (hasFilter ? 1 : 0)
            && (!hasFilter || rawFilter is Name filter && Matches(filter.Bytes, "FlateDecode"));
    }

    private bool SanitizationHiddenFormStreamBodyMatches(Reference reference,
        (Value Value, long Start, long Length, bool Stream) source, byte[] expectedProgram)
    {
        var dictionary = (Dictionary)source.Value;
        if (!TryGet(dictionary, "Filter", out _))
            return source.Length == expectedProgram.Length
                && SanitizationStreamBodyMatches(source.Start, source.Length, expectedProgram);

        ContentLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = new ContentLease(this, reference);
            foreach (var expected in expectedProgram)
            {
                budget.Work(1, source.Start);
                if (lease.ReadByte() != expected) return false;
            }
            if (lease.ReadByte() != -1) return false;
            lease.Close(null, seal: true);
            lease = null;
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally { lease?.Close(primary, seal: false); }
    }

    private async ValueTask<bool> SanitizationHiddenFormStreamBodyMatchesAsync(Reference reference,
        (Value Value, long Start, long Length, bool Stream) source, byte[] expectedProgram)
    {
        var dictionary = (Dictionary)source.Value;
        if (!TryGet(dictionary, "Filter", out _))
            return source.Length == expectedProgram.Length
                && await SanitizationStreamBodyMatchesAsync(source.Start, source.Length,
                    expectedProgram).ConfigureAwait(false);

        AsyncRawVectorLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = await OpenAsyncVectorLease(reference, allowFlate: true).ConfigureAwait(false);
            if (lease.Flate is not { } flate) return false;
            foreach (var expected in expectedProgram)
            {
                budget.Work(1, source.Start);
                if (await flate.ReadByteAsync().ConfigureAwait(false) != expected) return false;
            }
            if (await flate.ReadByteAsync().ConfigureAwait(false) != -1) return false;
            await lease.SealAsync().ConfigureAwait(false);
            lease = null;
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (lease is not null && !lease.IsClosed)
                await lease.CloseAsync(true, primary).ConfigureAwait(false);
        }
    }

    private void CaptureSanitizationHiddenOptionalForm(Reference content, Reference form,
        Reference? contentsArray, Reference? companionContent)
    {
        if (sanitizationHiddenOptionalForm is not null || sanitizationHiddenOptionalFormStorage != 0)
            throw UnsupportedHiddenOptionalForm();
        const long storage = 160;
        budget.Storage(storage);
        sanitizationHiddenOptionalForm = (content, form, contentsArray, companionContent);
        sanitizationHiddenOptionalFormStorage = storage;
    }

    private PdfException UnsupportedHiddenOptionalForm()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-hidden-optional-content-form-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}
