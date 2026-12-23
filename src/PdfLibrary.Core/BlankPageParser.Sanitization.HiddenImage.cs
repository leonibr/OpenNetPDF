namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationHiddenImagePageProgram = "q /Im Do Q"u8.ToArray();

    private bool AdmitSanitizationHiddenOptionalImage(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference contentReference
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "XObject", out var rawXObjects)
            || rawXObjects is not Dictionary xObjects || xObjects.Items.Count != 1
            || !TryGet(xObjects, "Im", out var rawImage) || rawImage is not Reference imageReference)
            return false;

        var content = ReadImportObject(contentReference);
        if (!content.Stream || content.Value is not Dictionary contentDictionary
            || !TryGet(contentDictionary, "Length", out var contentLength)
            || contentLength is not Number { Integer: 10 }
            || !SanitizationHiddenFormStreamShape(contentDictionary, 1)
            || !SanitizationHiddenFormStreamBodyMatches(contentReference, content,
                sanitizationHiddenImagePageProgram))
            return false;

        if (depth != 1 || parent is null || parent.Parent is not null || page.Items.Count != 5
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || contentReference == imageReference || contentReference == pageParent || imageReference == pageParent)
            throw UnsupportedHiddenOptionalImage();

        var image = ReadImportObject(imageReference);
        if (!image.Stream || image.Value is not Dictionary imageDictionary
            || !SanitizationHiddenImageHasUniqueOwners(imageDictionary, image.Start)
            || !TryGet(imageDictionary, "Type", out var rawImageType)
            || rawImageType is not Name imageType || !Matches(imageType.Bytes, "XObject")
            || !TryGet(imageDictionary, "Subtype", out var rawSubtype)
            || rawSubtype is not Name subtype || !Matches(subtype.Bytes, "Image")
            || !TryGet(imageDictionary, "OC", out var rawMembership)
            || rawMembership is not Reference membership)
            throw UnsupportedHiddenOptionalImage();

        var expectedGroupReference = SanitizationHiddenImageExpectedGroupReference(membership);
        if (!IsHiddenOptionalContentMembership(membership,
                "I65-hidden-optional-content-image-unsupported",
                "I65-hidden-optional-content-image-visible-unsupported",
                () => budget.Work(1, content.Start),
                allowAllGroupsOffBaseState: true,
                allowInheritedOnBaseState: true,
                allowDefaultOnEmptyOnOverride: true,
                expectedGroupReference: expectedGroupReference,
                allowExactFormMembershipDictionary: expectedGroupReference is not null,
                allowImplicitAnyOnMembership: expectedGroupReference is not null,
                allowIndirectOffArray: true,
                allowAllOnMembership: true, allowAnyOffAllOffMembership: true,
                allowMultipleGroupOffPolicyMembership: true,
                allowIndirectMultiGroupMembershipArray: true,
                allowBoundedVisibilityExpression: true,
                allowBoundedVisibilityExpressionProperSubset: true).GetAwaiter().GetResult())
            throw UnsupportedHiddenOptionalImage();

        CaptureSanitizationHiddenOptionalImage(contentReference, imageReference);
        return true;
    }

    private async ValueTask<bool> AdmitSanitizationHiddenOptionalImageAsync(int pageIndex, int depth,
        Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference contentReference
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "XObject", out var rawXObjects)
            || rawXObjects is not Dictionary xObjects || xObjects.Items.Count != 1
            || !TryGet(xObjects, "Im", out var rawImage) || rawImage is not Reference imageReference)
            return false;

        var content = await ReadImportObjectAsync(contentReference).ConfigureAwait(false);
        if (!content.Stream || content.Value is not Dictionary contentDictionary
            || !TryGet(contentDictionary, "Length", out var contentLength)
            || contentLength is not Number { Integer: 10 }
            || !SanitizationHiddenFormStreamShape(contentDictionary, 1)
            || !await SanitizationHiddenFormStreamBodyMatchesAsync(contentReference, content,
                sanitizationHiddenImagePageProgram).ConfigureAwait(false))
            return false;

        if (depth != 1 || parent is null || parent.Parent is not null || page.Items.Count != 5
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || contentReference == imageReference || contentReference == pageParent || imageReference == pageParent)
            throw UnsupportedHiddenOptionalImage();

        var image = await ReadImportObjectAsync(imageReference).ConfigureAwait(false);
        if (!image.Stream || image.Value is not Dictionary imageDictionary
            || !SanitizationHiddenImageHasUniqueOwners(imageDictionary, image.Start)
            || !TryGet(imageDictionary, "Type", out var rawImageType)
            || rawImageType is not Name imageType || !Matches(imageType.Bytes, "XObject")
            || !TryGet(imageDictionary, "Subtype", out var rawSubtype)
            || rawSubtype is not Name subtype || !Matches(subtype.Bytes, "Image")
            || !TryGet(imageDictionary, "OC", out var rawMembership)
            || rawMembership is not Reference membership)
            throw UnsupportedHiddenOptionalImage();

        var expectedGroupReference = await SanitizationHiddenImageExpectedGroupReferenceAsync(membership)
            .ConfigureAwait(false);
        if (!await IsHiddenOptionalContentMembership(membership,
                "I65-hidden-optional-content-image-unsupported",
                "I65-hidden-optional-content-image-visible-unsupported",
                () => budget.Work(1, content.Start),
                allowAllGroupsOffBaseState: true,
                allowInheritedOnBaseState: true,
                allowDefaultOnEmptyOnOverride: true,
                expectedGroupReference: expectedGroupReference,
                allowExactFormMembershipDictionary: expectedGroupReference is not null,
                allowImplicitAnyOnMembership: expectedGroupReference is not null,
                allowIndirectOffArray: true,
                allowAllOnMembership: true, allowAnyOffAllOffMembership: true,
                allowMultipleGroupOffPolicyMembership: true,
                allowIndirectMultiGroupMembershipArray: true,
                allowBoundedVisibilityExpression: true,
                allowBoundedVisibilityExpressionProperSubset: true).ConfigureAwait(false))
            throw UnsupportedHiddenOptionalImage();

        CaptureSanitizationHiddenOptionalImage(contentReference, imageReference);
        return true;
    }

    private void CaptureSanitizationHiddenOptionalImage(Reference content, Reference image)
    {
        if (sanitizationHiddenOptionalImage is not null || sanitizationHiddenOptionalImageStorage != 0)
            throw UnsupportedHiddenOptionalImage();
        const long storage = 96;
        budget.Storage(storage);
        sanitizationHiddenOptionalImage = (content, image);
        sanitizationHiddenOptionalImageStorage = storage;
    }

    private bool SanitizationHiddenImageHasUniqueOwners(Dictionary imageDictionary, long origin)
    {
        var typeCount = 0;
        var subtypeCount = 0;
        var optionalContentCount = 0;
        foreach (var pair in imageDictionary.Items)
        {
            budget.Work(1, origin);
            if (Matches(pair.Key, "Type")) typeCount++;
            else if (Matches(pair.Key, "Subtype")) subtypeCount++;
            else if (Matches(pair.Key, "OC")) optionalContentCount++;
        }
        return typeCount == 1 && subtypeCount == 1 && optionalContentCount == 1;
    }

    private Reference? SanitizationHiddenImageExpectedGroupReference(Reference membership)
    {
        if (sourceOptionalContent is not { Active: true } optional)
            throw UnsupportedHiddenOptionalImage();
        if (OptionalFindGroup(optional, membership) is not null) return null;
        var membershipObject = ReadImportObject(membership);
        if (membershipObject.Stream || membershipObject.Value is not Dictionary membershipDictionary
            || !TryGet(membershipDictionary, "OCGs", out var rawGroups)
            || SanitizationHiddenOptionalGroupReferences(rawGroups, allowMultipleGroups: true) is not { Length: >= 1 } groupReferences)
            throw UnsupportedHiddenOptionalImage();
        return groupReferences[0];
    }

    private async ValueTask<Reference?> SanitizationHiddenImageExpectedGroupReferenceAsync(Reference membership)
    {
        if (sourceOptionalContent is not { Active: true } optional)
            throw UnsupportedHiddenOptionalImage();
        if (OptionalFindGroup(optional, membership) is not null) return null;
        var membershipObject = await ReadImportObjectAsync(membership).ConfigureAwait(false);
        if (membershipObject.Stream || membershipObject.Value is not Dictionary membershipDictionary
            || !TryGet(membershipDictionary, "OCGs", out var rawGroups)
            || await SanitizationHiddenOptionalGroupReferencesAsync(rawGroups, allowMultipleGroups: true).ConfigureAwait(false)
                is not { Length: >= 1 } groupReferences)
            throw UnsupportedHiddenOptionalImage();
        return groupReferences[0];
    }

    private PdfException UnsupportedHiddenOptionalImage()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-hidden-optional-content-image-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}
