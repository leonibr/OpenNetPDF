namespace PdfLibrary;

internal sealed record PdfSanitizationSourceSnapshot(
    PdfRedactionSourceIdentity[] Identities, long MetadataBytesAccounted, long Storage,
    bool HasInfo, bool HasXmp, int PageXmpMetadataOwnerOccurrences, int PagePieceInfoOwnerOccurrences,
    int CatalogPieceInfoOwnerOccurrences,
    int AnnotationXmpMetadataOwnerOccurrences, int FormFieldXmpMetadataOwnerOccurrences,
    PdfSanitizationFormXObjectXmpSnapshot? FormXObjectXmp,
    PdfSanitizationImageXObjectXmpSnapshot? ImageXObjectXmp, byte[]? PreservedXmp,
    PdfSanitizationIccProfileXmpSnapshot? IccProfileXmp,
    PdfSanitizationAttachmentSnapshot Attachments, PdfSanitizationActionSnapshot Actions,
    int HiddenAnnotationOwnerOccurrences, int HiddenTextAnnotationOwnerOccurrences,
    int HiddenAnnotationRetainedOccurrences,
    PdfRedactionSourceIdentity? HiddenAnnotationRetainedIdentity,
    PdfRedactionSourceIdentity? HiddenAnnotationRemovedIdentity,
    PdfRedactionSourceIdentity? HiddenPageTextContent,
    PdfRedactionSourceIdentity? HiddenPageTextFont,
    PdfRedactionSourceIdentity? HiddenPageTextDescendantFont,
    PdfRedactionSourceIdentity[]? HiddenPageTextFontClosure,
    PdfRedactionSourceIdentity? HiddenPageTextContentsArray,
    PdfRedactionSourceIdentity? HiddenPageTextCompanion,
    PdfRedactionSourceIdentity? HiddenPageVectorContent,
    PdfRedactionSourceIdentity? HiddenPageVectorGraphicsState,
    PdfRedactionSourceIdentity? OffPageVectorContent,
    PdfRedactionSourceIdentity? OffPageVectorCompanion,
    PdfRedactionSourceIdentity? OffPageVectorContentsArray,
    PdfRedactionSourceIdentity? HiddenOptionalFormContent,
    PdfRedactionSourceIdentity? HiddenOptionalFormObject,
    PdfRedactionSourceIdentity? HiddenOptionalFormContentsArray,
    PdfRedactionSourceIdentity? HiddenOptionalFormCompanion,
    PdfRedactionSourceIdentity? HiddenOptionalImageContent,
    PdfRedactionSourceIdentity? HiddenOptionalImageObject,
    PdfRedactionSourceIdentity? TransparentImageContent,
    PdfRedactionSourceIdentity? TransparentImageObject,
    PdfRedactionSourceIdentity? TransparentImageMaskObject,
    PdfRedactionSourceIdentity? HiddenTextField,
    PdfRedactionSourceIdentity? HiddenTextWidget,
    PdfRedactionSourceIdentity? HiddenTextSecondWidget,
    PdfRedactionSourceIdentity? HiddenTextFieldChild,
    PdfRedactionSourceIdentity? HiddenTextFieldGrandchild,
    PdfSanitizationTextWidgetRootIdentity[]? HiddenWidgetedTextFieldRoots,
    PdfRedactionSourceIdentity? HiddenChoiceField,
    PdfRedactionSourceIdentity? HiddenChoiceWidget,
    PdfRedactionSourceIdentity? HiddenChoiceRichValueStream,
    PdfRedactionSourceIdentity[]? HiddenChoiceFieldRoots,
    PdfSanitizationRichValueStreamIdentity[]? HiddenChoiceRootRichValueStreams,
    PdfRedactionSourceIdentity? HiddenButtonField,
    PdfRedactionSourceIdentity? HiddenButtonWidget,
    PdfRedactionSourceIdentity? HiddenButtonFieldChild,
    PdfRedactionSourceIdentity[]? HiddenButtonFieldRoots,
    PdfSanitizationButtonWidgetIdentity[]? HiddenWidgetedButtonRoots,
    PdfSanitizationButtonWidgetIdentity[]? HiddenWidgetedChoiceRoots,
    PdfRedactionSourceIdentity[]? HiddenTextFieldChain,
    PdfSanitizationRichValueStreamIdentity[]? HiddenTextFieldChainRichValueStreams,
    int HiddenTextFieldTerminalCount,
    PdfRedactionSourceIdentity[]? HiddenMixedFormRoots,
    PdfSanitizationRichValueStreamIdentity[]? HiddenMixedRichValueStreams,
    int HiddenMixedTextTerminalCount,
    int HiddenMixedChoiceRootCount, int HiddenMixedButtonRootCount);

internal readonly record struct PdfSanitizationRichValueStreamIdentity(
    PdfRedactionSourceIdentity Field, PdfRedactionSourceIdentity Stream);

internal readonly record struct PdfSanitizationButtonWidgetIdentity(
    PdfRedactionSourceIdentity Field, PdfRedactionSourceIdentity Widget,
    PdfRedactionSourceIdentity? Child = null,
    PdfRedactionSourceIdentity? Grandchild = null,
    PdfRedactionSourceIdentity? SecondWidget = null);

internal readonly record struct PdfSanitizationTextWidgetRootIdentity(
    PdfRedactionSourceIdentity[] Fields, PdfRedactionSourceIdentity[] Widgets);

internal sealed record PdfSanitizationFormXObjectXmpSnapshot(
    PdfRedactionSourceIdentity FormObject, PdfRedactionSourceIdentity MetadataObject,
    PdfRedactionSourceIdentity PageContentObject);

internal sealed record PdfSanitizationImageXObjectXmpSnapshot(
    PdfRedactionSourceIdentity ImageObject, PdfRedactionSourceIdentity MetadataObject,
    PdfRedactionSourceIdentity PageContentObject);

internal sealed record PdfSanitizationIccProfileXmpSnapshot(
    PdfRedactionSourceIdentity ProfileObject, PdfRedactionSourceIdentity MetadataObject,
    PdfRedactionSourceIdentity PageContentObject, int Components);

internal sealed record PdfSanitizationAttachmentSnapshot(
    PdfRedactionSourceIdentity[] Identities, int AttachmentOwnerOccurrences,
    int PortfolioOwnerOccurrences, long Storage,
    PdfSanitizationFileAttachmentPassThrough[]? PassThroughAttachments = null,
    PdfSanitizationTextFieldAssociatedFileIdentity? RetainedTextField = null);

internal sealed record PdfSanitizationTextFieldAssociatedFileIdentity(
    PdfRedactionSourceIdentity Field, PdfRedactionSourceIdentity[] Fields,
    PdfRedactionSourceIdentity[] Widgets, long Storage,
    PdfRedactionSourceIdentity[]? Owners = null,
    PdfRedactionSourceIdentity[]? Appearances = null,
    PdfRedactionSourceIdentity[]? OwnerRoots = null,
    int[]? OwnerFileCounts = null);

internal sealed record PdfSanitizationFileAttachmentPassThrough(string Name,
    PdfRedactionSourceIdentity FileSpecification, PdfRedactionSourceIdentity Payload,
    PdfRedactionSourceIdentity Annotation);

internal sealed record PdfSanitizationActionSnapshot(int OwnerOccurrences);

internal interface IPdfSanitizationOperation : IPdfRedactionOperation
{
    bool RemoveDocumentMetadata { get; }
    bool RemoveAttachmentsAndPortfolio { get; }
    bool RemoveActionsAndScripts { get; }
    bool RemoveHiddenContent { get; }
    bool HasAnnotationXmpMetadataOwners { get; }
    int MaximumAttachments { get; }
    long MaximumSanitizationReferences { get; }
    void Rewritten(long amount);
    PdfException UnsupportedSanitization(string reason);
}

internal sealed partial class PdfRedactionCandidate
{
    internal bool IsSanitizationScratchAlias(Stream scratch) => IsScratchAlias(scratch);
    internal int RetainedSanitizationFileAttachmentAnnotationOccurrences
        => builder.RetainedSanitizationFileAttachmentAnnotationOccurrences;
    internal int RetainedSanitizationEmbeddedFilesEntryOccurrences
        => builder.RetainedSanitizationEmbeddedFilesEntryOccurrences;
    internal int RemovedSanitizationFormXmpMetadataOwnerOccurrences
        => builder.RemovedFormXObjectXmpMetadataOwnerOccurrences;
    internal int RemovedSanitizationImageXmpMetadataOwnerOccurrences
        => builder.RemovedImageXObjectXmpMetadataOwnerOccurrences;
    internal int RemovedSanitizationIccProfileXmpMetadataOwnerOccurrences
        => builder.RemovedIccProfileXmpMetadataOwnerOccurrences;
    internal int RemovedSanitizationHiddenAnnotationOwnerOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenTextAnnotationOwnerOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenTextContentOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenPageVectorContentOccurrences { get; private set; }
    internal int RemovedSanitizationOffPageVectorContentOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenOptionalFormOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenOptionalImageOccurrences { get; private set; }
    internal int RemovedSanitizationTransparentImageOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenTextFieldOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenChoiceFieldOccurrences { get; private set; }
    internal int RemovedSanitizationHiddenButtonFieldOccurrences { get; private set; }

    internal async ValueTask ApplySanitization(PdfDocument source, PdfSanitizationSourceSnapshot snapshot,
        IPdfSanitizationOperation policy, bool asynchronous)
    {
        if (policy.RemoveDocumentMetadata)
        {
            builder.PrepareMetadataSanitization(snapshot.Identities);
            builder.PrepareFormXmpRemoval(snapshot.FormXObjectXmp);
            builder.PrepareImageXmpRemoval(snapshot.ImageXObjectXmp);
            builder.PrepareIccProfileXmpRemoval(snapshot.IccProfileXmp);
        }
        else builder.PreserveSanitizationMetadata(snapshot.PreservedXmp);
        if (policy.RemoveHiddenContent)
        {
            RemovedSanitizationHiddenAnnotationOwnerOccurrences =
                builder.AuditSanitizationHiddenAnnotationRemoval(snapshot.HiddenAnnotationOwnerOccurrences,
                    snapshot.HiddenAnnotationRetainedOccurrences, snapshot.HiddenAnnotationRetainedIdentity,
                    snapshot.HiddenAnnotationRemovedIdentity);
            RemovedSanitizationHiddenTextAnnotationOwnerOccurrences =
                snapshot.HiddenTextAnnotationOwnerOccurrences;
            RemovedSanitizationHiddenTextContentOccurrences =
                builder.AuditSanitizationHiddenPageTextRemoval(snapshot.HiddenPageTextContent,
                    snapshot.HiddenPageTextFont, snapshot.HiddenPageTextDescendantFont,
                    snapshot.HiddenPageTextFontClosure, snapshot.HiddenPageTextContentsArray,
                    snapshot.HiddenPageTextCompanion);
            RemovedSanitizationHiddenPageVectorContentOccurrences =
                builder.AuditSanitizationHiddenPageVectorContentRemoval(snapshot.HiddenPageVectorContent,
                    snapshot.HiddenPageVectorGraphicsState);
            RemovedSanitizationOffPageVectorContentOccurrences =
                builder.AuditSanitizationOffPageVectorContentRemoval(snapshot.OffPageVectorContent,
                    snapshot.OffPageVectorCompanion, snapshot.OffPageVectorContentsArray);
            RemovedSanitizationHiddenOptionalFormOccurrences =
                builder.AuditSanitizationHiddenOptionalFormRemoval(snapshot.HiddenOptionalFormContent,
                    snapshot.HiddenOptionalFormObject, snapshot.HiddenOptionalFormContentsArray,
                    snapshot.HiddenOptionalFormCompanion);
            RemovedSanitizationHiddenOptionalImageOccurrences =
                builder.AuditSanitizationHiddenOptionalImageRemoval(snapshot.HiddenOptionalImageContent,
                    snapshot.HiddenOptionalImageObject);
            RemovedSanitizationTransparentImageOccurrences =
                builder.AuditSanitizationTransparentImageRemoval(snapshot.TransparentImageContent,
                    snapshot.TransparentImageObject, snapshot.TransparentImageMaskObject);
            if (snapshot.HiddenMixedFormRoots is { Length: > 0 } mixedRoots)
            {
                builder.AuditSanitizationHiddenMixedFormRootsRemoval(mixedRoots,
                    snapshot.HiddenMixedRichValueStreams);
                RemovedSanitizationHiddenTextFieldOccurrences = snapshot.HiddenMixedTextTerminalCount;
                RemovedSanitizationHiddenChoiceFieldOccurrences = snapshot.HiddenMixedChoiceRootCount;
                RemovedSanitizationHiddenButtonFieldOccurrences = snapshot.HiddenMixedButtonRootCount;
            }
            else
            {
                RemovedSanitizationHiddenTextFieldOccurrences =
                    builder.AuditSanitizationHiddenTextFieldRemoval(snapshot.HiddenTextField, snapshot.HiddenTextWidget,
                        snapshot.HiddenTextFieldChild, snapshot.HiddenTextFieldGrandchild, snapshot.HiddenTextFieldChain,
                        snapshot.HiddenTextFieldTerminalCount, snapshot.HiddenTextFieldChainRichValueStreams,
                        snapshot.HiddenWidgetedTextFieldRoots, snapshot.HiddenTextSecondWidget);
                RemovedSanitizationHiddenChoiceFieldOccurrences =
                    builder.AuditSanitizationHiddenChoiceFieldRemoval(snapshot.HiddenChoiceField, snapshot.HiddenChoiceWidget,
                    snapshot.HiddenChoiceFieldRoots, snapshot.HiddenChoiceRichValueStream,
                    snapshot.HiddenChoiceRootRichValueStreams, snapshot.HiddenWidgetedChoiceRoots);
                RemovedSanitizationHiddenButtonFieldOccurrences =
                    builder.AuditSanitizationHiddenButtonFieldRemoval(snapshot.HiddenButtonField,
                        snapshot.HiddenButtonWidget, snapshot.HiddenButtonFieldRoots,
                        snapshot.HiddenWidgetedButtonRoots, snapshot.HiddenButtonFieldChild);
            }
        }
        if (policy.RemoveAttachmentsAndPortfolio)
            builder.PrepareAttachmentSanitization(snapshot.Attachments.Identities,
                snapshot.Attachments.RetainedTextField);
        else if (snapshot.Attachments.PassThroughAttachments is { } attachments)
            foreach (var attachment in attachments)
                await builder.PreserveSanitizationFileAttachment(source, attachment, policy.Token, asynchronous)
                    .ConfigureAwait(false);
    }

    internal ValueTask WriteSanitizedCandidateAsync(Stream scratch, bool asynchronous)
        => WriteAsync(scratch, asynchronous);
}
