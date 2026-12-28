using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class StructureValidationSample
{
    internal const string Recipe = "fixed-semantics";
    internal const string Control = "traversal-items";
    internal const string AggregateRecipe = "aggregate-idtree";
    internal const string AggregateParentTreeRecipe = "aggregate-parenttree";
    internal const string AggregateContentRecipe = "aggregate-content";
    internal const string UnsupportedRoleRecipe = "unsupported-role";
    internal const string AggregateUnsupportedRolesRecipe = "aggregate-unsupported-roles";
    internal const string AggregateParentBacklinksRecipe = "aggregate-parent-backlinks";
    internal const string AggregateBrokenParentBacklinksRecipe = "aggregate-broken-parent-backlinks";
    internal const string AggregateRootContentRecipe = "aggregate-root-content-children";
    internal const string AggregateRepeatedStructureRecipe = "aggregate-repeated-structure-references";
    internal const string AggregateDuplicateIdentifiersRecipe = "aggregate-duplicate-identifiers";
    internal const string AggregateMissingIdTreeRecipe = "aggregate-missing-idtree";

    internal static object Run(CancellationToken token)
    {
        var supportedInspection = InspectNative(false, token);
        var unsupportedInspection = InspectNative(true, token);
        var unassociatedInspection = InspectNative(false, token, figureContentMcid: 7);
        var unobservedMcrInspection = InspectNative(false, token, figureContentMcid: null, figureStructureMcid: 7);
        var mismatchedParentTreeInspection = InspectNative(false, token, figureContentMcid: 7,
            figureStructureMcid: 7, parentTreeSlot: "6 0 R");
        var missingParentTreeInspection = InspectNative(false, token, figureContentMcid: 7,
            figureStructureMcid: 7, parentTreeSlot: "null");
        var orphanParentTreeInspection = InspectNative(false, token, figureContentMcid: null, omitFigurePageMcr: true);
        var mismatchedIdTreeInspection = InspectNative(false, token, idTreeMismatch: true);
        var unmatchedIdTreeKeyInspection = InspectNative(false, token, idTreeKeyWithoutElementId: true);
        var missingIdTreeInspection = InspectNative(false, token, omitIdTreeEntry: true);
        var nonElementIdTreeInspection = InspectNative(false, token, idTreeValueNotElement: true);
        var correctObjrInspection = InspectObjr(token, "6 0 R");
        var mismatchedObjrInspection = InspectObjr(token, "7 0 R");
        var missingObjrInspection = InspectObjr(token, "6 0 R", omitParentTreeEntry: true);
        var before = supportedInspection.Structure
            ?? throw new InvalidOperationException("The fixed supported structure was not inspected.");
        var after = AuthorCorrected(token);
        var imported = ImportAndCorrect(token);
        var beforeReport = before.ValidateSemantics(Options(), token);
        var cappedReport = before.ValidateSemantics(Options(maxReportedIssues: 2), token);
        var afterReport = after.ValidateSemantics(Options(), token);
        var importedBeforeReport = imported.Before.ValidateSemantics(Options(), token);
        var importedAfterReport = imported.After.ValidateSemantics(Options(), token);
        token.ThrowIfCancellationRequested();
        return new {
            status = "implemented — verification deferred",
            scope = "Fixed source-inspection, imported-element editing and caller-authored examples; no broad import-preservation or accessibility claim.",
            sourceInspection = new {
                supported = new { structurePresent = supportedInspection.Structure is not null, issueCode = supportedInspection.Issue?.Code },
                unsupported = new { structurePresent = unsupportedInspection.Structure is not null, issueCode = unsupportedInspection.Issue?.Code },
                unassociatedPageMarkedContent = new {
                    structurePresent = unassociatedInspection.Structure is not null,
                    issueCode = unassociatedInspection.Issue?.Code,
                    pageIndex = unassociatedInspection.Issue?.PageIndex,
                    markedContentId = unassociatedInspection.Issue?.MarkedContentId
                },
                unobservedPageMcr = new {
                    structurePresent = unobservedMcrInspection.Structure is not null,
                    issueCode = unobservedMcrInspection.Issue?.Code,
                    pageIndex = unobservedMcrInspection.Issue?.PageIndex,
                    markedContentId = unobservedMcrInspection.Issue?.MarkedContentId
                },
                pageParentTreeElementMismatch = new {
                    structurePresent = mismatchedParentTreeInspection.Structure is not null,
                    issueCode = mismatchedParentTreeInspection.Issue?.Code,
                    pageIndex = mismatchedParentTreeInspection.Issue?.PageIndex,
                    markedContentId = mismatchedParentTreeInspection.Issue?.MarkedContentId
                },
                missingPageParentTreeEntry = new {
                    structurePresent = missingParentTreeInspection.Structure is not null,
                    issueCode = missingParentTreeInspection.Issue?.Code,
                    pageIndex = missingParentTreeInspection.Issue?.PageIndex,
                    markedContentId = missingParentTreeInspection.Issue?.MarkedContentId
                },
                orphanPageParentTreeEntry = new {
                    structurePresent = orphanParentTreeInspection.Structure is not null,
                    issueCode = orphanParentTreeInspection.Issue?.Code,
                    pageIndex = orphanParentTreeInspection.Issue?.PageIndex,
                    markedContentId = orphanParentTreeInspection.Issue?.MarkedContentId
                },
                idTree = new {
                    correctSource = new {
                        structurePresent = supportedInspection.Structure is not null,
                        issueCode = supportedInspection.Issue?.Code
                    },
                    mismatch = new {
                        structurePresent = mismatchedIdTreeInspection.Structure is not null,
                        issueCode = mismatchedIdTreeInspection.Issue?.Code,
                        expectedElementIndex = mismatchedIdTreeInspection.Issue?.ExpectedElementIndex,
                        actualElementIndex = mismatchedIdTreeInspection.Issue?.ActualElementIndex
                    },
                    keyWithoutElementId = new {
                        structurePresent = unmatchedIdTreeKeyInspection.Structure is not null,
                        issueCode = unmatchedIdTreeKeyInspection.Issue?.Code,
                        actualElementIndex = unmatchedIdTreeKeyInspection.Issue?.ActualElementIndex
                    },
                    missingEntry = new {
                        structurePresent = missingIdTreeInspection.Structure is not null,
                        issueCode = missingIdTreeInspection.Issue?.Code,
                        expectedElementIndex = missingIdTreeInspection.Issue?.ExpectedElementIndex
                    },
                    valueNotElement = new {
                        structurePresent = nonElementIdTreeInspection.Structure is not null,
                        issueCode = nonElementIdTreeInspection.Issue?.Code,
                        expectedElementIndex = nonElementIdTreeInspection.Issue?.ExpectedElementIndex
                    }
                },
                objr = new {
                    correctSource = new {
                        structurePresent = correctObjrInspection.Structure is not null,
                        issueCode = correctObjrInspection.Issue?.Code
                    },
                    mismatch = new {
                        structurePresent = mismatchedObjrInspection.Structure is not null,
                        issueCode = mismatchedObjrInspection.Issue?.Code,
                        expectedElementIndex = mismatchedObjrInspection.Issue?.ExpectedElementIndex,
                        actualElementIndex = mismatchedObjrInspection.Issue?.ActualElementIndex
                    },
                    missingEntry = new {
                        structurePresent = missingObjrInspection.Structure is not null,
                        issueCode = missingObjrInspection.Issue?.Code,
                        expectedElementIndex = missingObjrInspection.Issue?.ExpectedElementIndex
                    }
                }
            },
            before = new { snapshot = Project(before), report = beforeReport },
            cappedBeforeReport = cappedReport,
            after = new { snapshot = Project(after), report = afterReport },
            importedEdit = new {
                before = new { snapshot = Project(imported.Before), report = importedBeforeReport },
                after = new { snapshot = Project(imported.After), report = importedAfterReport },
                suppliedValues = new { documentLanguage = "en-GB", elementLanguage = "en-GB",
                    figureAlternateDescription = "A solid triangular marker.", formulaActualText = "+" }
            },
            limitations = "Snapshot-local indices are not editing handles. Imported edits require the exact current builder snapshot and exact element instance; reacquire after every mutation. Caller-supplied values and these three missing-value advisories do not assess structural validity, preservation, PDF/UA, reading order, screen readers or human semantic correctness."
        };
    }

    internal static object TraversalRefusal(CancellationToken token)
    {
        var snapshot = ReadIncomplete(token);
        try { _ = snapshot.ValidateSemantics(Options(maxTraversalItems: 1), token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "ValidateSemantics" && error.LimitName == "MaxTraversalItems")
        {
            token.ThrowIfCancellationRequested();
            return new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                message = "The fixed snapshot exceeds the one-item traversal allowance; no partial report is returned." };
        }
        throw new InvalidOperationException("The fixed traversal allowance unexpectedly admitted the complete snapshot.");
    }

    internal static object AggregateIdTree(CancellationToken token)
    {
        var control = InspectBytes(Native(), token);
        var complete = InspectBytes(Native(idTreeMismatch: true, idTreeSecondMismatch: true), token,
            maxInspectionIssues: 2);
        var capped = InspectBytes(Native(idTreeMismatch: true, idTreeSecondMismatch: true), token,
            maxInspectionIssues: 1);
        var nonElementValues = InspectBytes(Native(idTreeNonElementValues: true), token);
        var cappedNonElementValues = InspectBytes(Native(idTreeNonElementValues: true), token,
            maxInspectionIssues: 2);
        var unsafeAfterNonElementValues = InspectBytes(Native(idTreeNonElementValues: true,
            malformedThirdIdTreeValue: true), token);
        var unsafeLaterEntry = InspectBytes(Native(idTreeMismatch: true, malformedSecondIdTreeValue: true), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(Native(idTreeMismatch: true, idTreeSecondMismatch: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectInspection(complete),
            capped = ProjectInspection(capped),
            nonElementValues = ProjectInspection(nonElementValues),
            cappedNonElementValues = ProjectInspection(cappedNonElementValues),
            unsafeAfterNonElementValues = ProjectInspection(unsafeAfterNonElementValues),
            unsafeLaterEntry = ProjectInspection(unsafeLaterEntry),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "A matching key in an equal-cardinality IDTree can report an admitted non-element target or an indirect Null/scalar value. Other malformed, unresolved, unmatched or incomplete relationships remain generic. A later malformed entry discards earlier findings. ID bytes and object identities are never returned."
        };
    }

    internal static object AggregateDuplicateIdentifiers(CancellationToken token)
    {
        var control = InspectBytes(Native(), token);
        var complete = InspectBytes(Native(duplicateStructureIds: true, duplicateIdTreeKey: true), token,
            maxInspectionIssues: 2);
        var capped = InspectBytes(Native(duplicateStructureIds: true, duplicateIdTreeKey: true), token,
            maxInspectionIssues: 1);
        var unsafeLater = InspectBytes(Native(duplicateStructureIds: true, duplicateIdTreeKey: true,
            unadmittedThirdIdTreeValue: true), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(Native(duplicateStructureIds: true, duplicateIdTreeKey: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectInspection(complete),
            capped = ProjectInspection(capped),
            unsafeLater = ProjectInspection(unsafeLater),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "Only duplicate element IDs and repeated IDTree keys with admitted, consistent targets are reported. Findings contain element indices only. Other malformed, unsorted, unresolved or ambiguous IDTree structures remain generic fail-closed refusals."
        };
    }

    internal static object AggregateMissingIdTree(CancellationToken token)
    {
        var control = InspectBytes(Native(), token);
        var complete = InspectBytes(Native(idTreeAbsent: true), token);
        var capped = InspectBytes(Native(idTreeAbsent: true), token, maxInspectionIssues: 2);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(Native(idTreeAbsent: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectInspection(complete),
            capped = ProjectInspection(capped),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "When the IDTree is absent, inspection reports one MissingIdTreeEntry per unique admitted element ID using snapshot-local element indices only. A document with no element IDs remains valid without an IDTree. Strict GetStructure continues to reject IDs without their tree."
        };
    }

    internal static object AggregateParentTree(CancellationToken token)
    {
        var control = InspectBytes(NativeObjr("6 0 R"), token);
        var complete = InspectBytes(NativeObjr("6 0 R", omitParentTreeEntry: true,
            pageParentTreeSlot: "6 0 R"), token, maxInspectionIssues: 2);
        var capped = InspectBytes(NativeObjr("6 0 R", omitParentTreeEntry: true,
            pageParentTreeSlot: "6 0 R"), token, maxInspectionIssues: 1);
        var unsafeLaterEntry = InspectBytes(NativeObjr("true", pageParentTreeSlot: "6 0 R"), token);
        var nextKeyControl = InspectBytes(NativeObjr("6 0 R", parentTreeNextKey: 2), token);
        var invalidNextKey = InspectBytes(NativeObjr("6 0 R", parentTreeNextKey: 1), token);
        var cappedNextKey = InspectBytes(NativeObjr("6 0 R", pageParentTreeSlot: "6 0 R",
            parentTreeNextKey: 1), token, maxInspectionIssues: 1);
        var invalidDomainValues = InspectBytes(InvalidParentTreeDomainValuesPdf(), token);
        var cappedDomainValues = InspectBytes(InvalidParentTreeDomainValuesPdf(), token,
            maxInspectionIssues: 2);
        var unsafeAfterDomainValues = InspectBytes(
            InvalidParentTreeDomainValuesPdf(malformedLater: true), token);
        var invalidStreamDomainValue = InspectBytes(InvalidParentTreeFormStreamValuePdf(), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(NativeObjr("6 0 R", omitParentTreeEntry: true,
                pageParentTreeSlot: "6 0 R"), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        string? strictNextKeyErrorCode = null;
        try
        {
            using var input = new MemoryStream(NativeObjr("6 0 R", parentTreeNextKey: 1), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictNextKeyErrorCode = error.Code; }

        string? strictDomainValueErrorCode = null;
        try
        {
            using var input = new MemoryStream(InvalidParentTreeDomainValuesPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictDomainValueErrorCode = error.Code; }

        string? strictStreamDomainValueErrorCode = null;
        try
        {
            using var input = new MemoryStream(InvalidParentTreeFormStreamValuePdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictStreamDomainValueErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectParentTreeInspection(complete),
            capped = ProjectParentTreeInspection(capped),
            unsafeLaterEntry = ProjectParentTreeInspection(unsafeLaterEntry),
            nextKeyControl = new { structurePresent = nextKeyControl.Structure is not null, totalIssueCount = nextKeyControl.TotalIssueCount },
            invalidNextKey = ProjectParentTreeInspection(invalidNextKey),
            cappedNextKey = ProjectParentTreeInspection(cappedNextKey),
            invalidDomainValues = ProjectParentTreeInspection(invalidDomainValues),
            cappedDomainValues = ProjectParentTreeInspection(cappedDomainValues),
            unsafeAfterDomainValues = ProjectParentTreeInspection(unsafeAfterDomainValues),
            invalidStreamDomainValue = ProjectParentTreeInspection(invalidStreamDomainValue),
            strictGetStructureErrorCode = strictErrorCode,
            strictNextKeyErrorCode,
            strictDomainValueErrorCode,
            strictStreamDomainValueErrorCode,
            limitations = "Only bounded, safely classified ParentTree relationships and the integer next-key ordering invariant are aggregated. Scalar values at known page or ordinary Form-stream ParentTree keys report InvalidParentTreeValue with only the page/stream index; dictionaries, unknown keys, and object/OBJR mapping defects remain generic. Wrong-type and out-of-range next-key values remain generic refusals. Inspection does not assess PDF/UA conformance."
        };
    }

    internal static object AggregateContent(CancellationToken token)
    {
        var control = InspectBytes(Native(), token);
        var complete = InspectBytes(ContentRelationshipsPdf(), token);
        var capped = InspectBytes(ContentRelationshipsPdf(), token, maxInspectionIssues: 2);
        var unsafeLaterEntry = InspectBytes(ContentRelationshipsPdf(malformedLaterPageMarker: true), token);
        var duplicateOccurrences = InspectBytes(ContentRelationshipsPdf(
            duplicatePageMcid: true, duplicateFormMcid: true), token);
        var cappedDuplicates = InspectBytes(ContentRelationshipsPdf(
            duplicatePageMcid: true, duplicateFormMcid: true), token, maxInspectionIssues: 2);
        var unsafeAfterDuplicates = InspectBytes(ContentRelationshipsPdf(
            duplicatePageMcid: true, duplicateFormMcid: true, malformedLaterPageMarker: true), token);
        var duplicateMcrAssociations = InspectBytes(ContentRelationshipsPdf(
            duplicatePageMcr: true, duplicateFormMcr: true), token);
        var cappedDuplicateMcrAssociations = InspectBytes(ContentRelationshipsPdf(
            duplicatePageMcr: true, duplicateFormMcr: true), token, maxInspectionIssues: 2);
        var unsafeAfterDuplicateMcrAssociations = InspectBytes(ContentRelationshipsPdf(
            duplicatePageMcr: true, duplicateFormMcr: true, malformedLaterPageMarker: true), token);
        var crossOwnerDuplicateMcrAssociations = InspectBytes(ContentRelationshipsPdf(
            crossOwnerPageMcr: true, crossOwnerFormMcr: true), token);
        var cappedCrossOwnerDuplicateMcrAssociations = InspectBytes(ContentRelationshipsPdf(
            crossOwnerPageMcr: true, crossOwnerFormMcr: true), token, maxInspectionIssues: 1);
        var unsafeAfterCrossOwnerDuplicateMcrAssociations = InspectBytes(ContentRelationshipsPdf(
            crossOwnerPageMcr: true, crossOwnerFormMcr: true, malformedLaterPageMarker: true), token);
        var invalidStructureChildValues = InspectBytes(InvalidStructureChildValuePdf(), token);
        var cappedInvalidStructureChildValues = InspectBytes(InvalidStructureChildValuePdf(), token,
            maxInspectionIssues: 3);
        var unsafeAfterInvalidStructureChildValues = InspectBytes(InvalidStructureChildValuePdf(
            malformedLater: true), token);
        var directNullStructureChildren = InspectBytes(DirectNullStructureChildPdf(), token);
        var cappedDirectNullStructureChildren = InspectBytes(DirectNullStructureChildPdf(), token,
            maxInspectionIssues: 1);
        var unsafeAfterDirectNullStructureChildren = InspectBytes(DirectNullStructureChildPdf(
            malformedLater: true), token);
        var indirectNullStructureReferences = InspectBytes(DirectNullStructureChildPdf(
            indirectNull: true), token);
        var unsupportedTypedStructureChildren = InspectBytes(UnsupportedTypedStructureChildPdf(), token);
        var cappedUnsupportedTypedStructureChildren = InspectBytes(UnsupportedTypedStructureChildPdf(), token,
            maxInspectionIssues: 2);
        var unsafeAfterUnsupportedTypedStructureChildren = InspectBytes(UnsupportedTypedStructureChildPdf(
            malformedLater: true), token);
        var invalidMcrMcids = InspectBytes(InvalidMcrMcidPdf(), token);
        var cappedInvalidMcrMcids = InspectBytes(InvalidMcrMcidPdf(), token, maxInspectionIssues: 2);
        var unsafeAfterInvalidMcrMcids = InspectBytes(InvalidMcrMcidPdf(malformedLater: true), token);
        var invalidMcrAssociationFields = InspectBytes(InvalidMcrAssociationFieldsPdf(), token);
        var cappedInvalidMcrAssociationFields = InspectBytes(InvalidMcrAssociationFieldsPdf(), token,
            maxInspectionIssues: 1);
        var unsafeAfterInvalidMcrAssociationFields = InspectBytes(
            InvalidMcrAssociationFieldsPdf(malformedLater: true), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(ContentRelationshipsPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        string? strictDuplicateErrorCode = null;
        try
        {
            using var input = new MemoryStream(ContentRelationshipsPdf(
                duplicatePageMcid: true, duplicateFormMcid: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictDuplicateErrorCode = error.Code; }

        string? strictDuplicateMcrErrorCode = null;
        try
        {
            using var input = new MemoryStream(ContentRelationshipsPdf(
                duplicatePageMcr: true, duplicateFormMcr: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictDuplicateMcrErrorCode = error.Code; }

        string? strictCrossOwnerDuplicateMcrErrorCode = null;
        try
        {
            using var input = new MemoryStream(ContentRelationshipsPdf(
                crossOwnerPageMcr: true, crossOwnerFormMcr: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictCrossOwnerDuplicateMcrErrorCode = error.Code; }

        string? strictInvalidStructureChildErrorCode = null;
        try
        {
            using var input = new MemoryStream(InvalidStructureChildValuePdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictInvalidStructureChildErrorCode = error.Code; }

        string? strictDirectNullStructureChildErrorCode = null;
        try
        {
            using var input = new MemoryStream(DirectNullStructureChildPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictDirectNullStructureChildErrorCode = error.Code; }

        string? strictUnsupportedTypedStructureChildErrorCode = null;
        try
        {
            using var input = new MemoryStream(UnsupportedTypedStructureChildPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictUnsupportedTypedStructureChildErrorCode = error.Code; }

        string? strictInvalidMcrMcidErrorCode = null;
        try
        {
            using var input = new MemoryStream(InvalidMcrMcidPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictInvalidMcrMcidErrorCode = error.Code; }

        string? strictInvalidMcrAssociationFieldErrorCode = null;
        try
        {
            using var input = new MemoryStream(InvalidMcrAssociationFieldsPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictInvalidMcrAssociationFieldErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectContentInspection(complete),
            capped = ProjectContentInspection(capped),
            unsafeLaterEntry = ProjectContentInspection(unsafeLaterEntry),
            duplicateOccurrences = ProjectContentInspection(duplicateOccurrences),
            cappedDuplicates = ProjectContentInspection(cappedDuplicates),
            unsafeAfterDuplicates = ProjectContentInspection(unsafeAfterDuplicates),
            duplicateMcrAssociations = ProjectContentInspection(duplicateMcrAssociations),
            cappedDuplicateMcrAssociations = ProjectContentInspection(cappedDuplicateMcrAssociations),
            unsafeAfterDuplicateMcrAssociations = ProjectContentInspection(unsafeAfterDuplicateMcrAssociations),
            crossOwnerDuplicateMcrAssociations = ProjectContentInspection(crossOwnerDuplicateMcrAssociations),
            cappedCrossOwnerDuplicateMcrAssociations = ProjectContentInspection(cappedCrossOwnerDuplicateMcrAssociations),
            unsafeAfterCrossOwnerDuplicateMcrAssociations = ProjectContentInspection(unsafeAfterCrossOwnerDuplicateMcrAssociations),
            invalidStructureChildValues = ProjectContentInspection(invalidStructureChildValues),
            cappedInvalidStructureChildValues = ProjectContentInspection(cappedInvalidStructureChildValues),
            unsafeAfterInvalidStructureChildValues = ProjectContentInspection(unsafeAfterInvalidStructureChildValues),
            directNullStructureChildren = ProjectContentInspection(directNullStructureChildren),
            cappedDirectNullStructureChildren = ProjectContentInspection(cappedDirectNullStructureChildren),
            unsafeAfterDirectNullStructureChildren = ProjectContentInspection(unsafeAfterDirectNullStructureChildren),
            indirectNullStructureReferences = ProjectContentInspection(indirectNullStructureReferences),
            unsupportedTypedStructureChildren = ProjectContentInspection(unsupportedTypedStructureChildren),
            cappedUnsupportedTypedStructureChildren = ProjectContentInspection(cappedUnsupportedTypedStructureChildren),
            unsafeAfterUnsupportedTypedStructureChildren = ProjectContentInspection(unsafeAfterUnsupportedTypedStructureChildren),
            invalidMcrMcids = ProjectContentInspection(invalidMcrMcids),
            cappedInvalidMcrMcids = ProjectContentInspection(cappedInvalidMcrMcids),
            unsafeAfterInvalidMcrMcids = ProjectContentInspection(unsafeAfterInvalidMcrMcids),
            invalidMcrAssociationFields = ProjectContentInspection(invalidMcrAssociationFields),
            cappedInvalidMcrAssociationFields = ProjectContentInspection(cappedInvalidMcrAssociationFields),
            unsafeAfterInvalidMcrAssociationFields = ProjectContentInspection(unsafeAfterInvalidMcrAssociationFields),
            strictGetStructureErrorCode = strictErrorCode,
            strictDuplicateGetStructureErrorCode = strictDuplicateErrorCode,
            strictDuplicateMcrGetStructureErrorCode = strictDuplicateMcrErrorCode,
            strictCrossOwnerDuplicateMcrGetStructureErrorCode = strictCrossOwnerDuplicateMcrErrorCode,
            strictInvalidStructureChildGetStructureErrorCode = strictInvalidStructureChildErrorCode,
            strictDirectNullStructureChildGetStructureErrorCode = strictDirectNullStructureChildErrorCode,
            strictUnsupportedTypedStructureChildGetStructureErrorCode = strictUnsupportedTypedStructureChildErrorCode,
            strictInvalidMcrMcidGetStructureErrorCode = strictInvalidMcrMcidErrorCode,
            strictInvalidMcrAssociationFieldGetStructureErrorCode = strictInvalidMcrAssociationFieldErrorCode,
            limitations = "Only explicitly admitted page and ordinary Form-stream marker/MCR relationships are aggregated, including repeated observed MCIDs and same-owner or cross-owner duplicate MCRs. Invalid /MCR /MCID values and direct non-reference /Pg or /Stm values report only the containing owner and child ordinal; unresolved references, /StmOwn semantics and other unsupported profiles remain generic. Direct or resolved String, Boolean and Name values in admitted structure-root or StructElem /K sequences report only owner and child ordinal. Direct null children use NullStructureChild; an indirect reference resolving to null remains BrokenStructureChildReference. Unknown typed /K dictionaries report only UnsupportedStructureChildProfile coordinates. Appearance-stream duplicates and unsupported profiles outside this bounded diagnostic remain generic. Later malformed input discards earlier findings. Object identities and PDF bytes are never returned; PDF/UA conformance is not assessed."
        };
    }

    internal static object UnsupportedRole(CancellationToken token)
    {
        var inspection = InspectBytes(Native(unsupportedStructureRole: true), token);
        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(Native(unsupportedStructureRole: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            structurePresent = inspection.Structure is not null,
            issues = inspection.Issues.Select(issue => new {
                issue.Code, issue.SourceOffset, issue.ExpectedElementIndex,
                issue.ActualElementIndex, issue.PageIndex, issue.MarkedContentId
            }).ToArray(),
            inspection.TotalIssueCount, inspection.IsTruncated,
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "A single unsupported terminal or cyclic structure role is classified. Malformed RoleMap entries and other unsupported profiles remain generic. Role text, mappings and object identities are not returned."
        };
    }

    internal static object AggregateUnsupportedRoles(CancellationToken token)
    {
        var control = InspectBytes(Native(), token);
        var complete = InspectBytes(Native(aggregateUnsupportedRoles: true), token, maxInspectionIssues: 2);
        var capped = InspectBytes(Native(aggregateUnsupportedRoles: true), token, maxInspectionIssues: 1);
        var unsafeLaterEntry = InspectBytes(Native(aggregateUnsupportedRoles: true,
            malformedSecondIdTreeValue: true), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(Native(aggregateUnsupportedRoles: true), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectInspection(complete),
            capped = ProjectInspection(capped),
            unsafeLaterEntry = ProjectInspection(unsafeLaterEntry),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "Only unsupported terminal roles and cyclic mappings are aggregated, in element preorder. If later validation depends on unresolved role meaning or encounters another unsafe input, the report is discarded for a generic refusal. Role text, mappings and object identities are not returned."
        };
    }

    internal static object AggregateParentBacklinks(CancellationToken token)
    {
        var control = InspectBytes(ParentBacklinkPdf(valid: true), token);
        var complete = InspectBytes(ParentBacklinkPdf(), token, maxInspectionIssues: 2);
        var capped = InspectBytes(ParentBacklinkPdf(), token, maxInspectionIssues: 1);
        var unsafeLaterParent = InspectBytes(ParentBacklinkPdf(unsafeLaterElement: true), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(ParentBacklinkPdf(), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectInspection(complete),
            capped = ProjectInspection(capped),
            unsafeLaterParent = ProjectInspection(unsafeLaterParent),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "Only nested StructElem /P references to a different admitted element are classified. Missing, direct, unresolved and non-element parents remain generic; parent links are never repaired. These findings do not assess PDF/UA conformance."
        };
    }

    internal static object AggregateBrokenParentBacklinks(CancellationToken token)
    {
        var control = InspectBytes(ParentBacklinkPdf(valid: true), token);
        var complete = InspectBytes(ParentBacklinkPdf(documentParent: null, figureParent: "3 0 R", formulaParent: "5 0 R"), token, maxInspectionIssues: 2);
        var capped = InspectBytes(ParentBacklinkPdf(documentParent: null, figureParent: "3 0 R", formulaParent: "5 0 R"), token, maxInspectionIssues: 1);
        var unsafeLaterElement = InspectBytes(ParentBacklinkPdf(figureParent: "null", unsafeLaterElement: true), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(ParentBacklinkPdf(documentParent: null, figureParent: "3 0 R", formulaParent: "5 0 R"), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectInspection(complete),
            capped = ProjectInspection(capped),
            unsafeLaterElement = ProjectInspection(unsafeLaterElement),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "The journey demonstrates a missing top-level /P and a nested /P resolving to a page object. Different admitted StructElem targets continue to use ElementParentMismatch. Parent links are never repaired, and these findings do not assess PDF/UA conformance."
        };
    }

    internal static object AggregateRootContentChildren(CancellationToken token)
    {
        const string rootItems = "[0 null << /Type /MCR >> << /Type /OBJR >> 5 0 R]";
        var control = InspectBytes(RootContentChildrenPdf("5 0 R"), token);
        var complete = InspectBytes(RootContentChildrenPdf(rootItems), token);
        var capped = InspectBytes(RootContentChildrenPdf(rootItems), token, maxInspectionIssues: 2);
        var unsafeLaterChild = InspectBytes(RootContentChildrenPdf("[0 << /Type /MCR >> true]"), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(RootContentChildrenPdf(rootItems), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            complete = ProjectRootContentInspection(complete),
            capped = ProjectRootContentInspection(capped),
            unsafeLaterChild = ProjectRootContentInspection(unsafeLaterChild),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "Only integer MCID, MCR and OBJR items directly in the StructTreeRoot /K sequence are reported. Valid content items under StructElem remain on the existing path; other root child shapes retain generic fail-closed behavior. These findings do not assess PDF/UA conformance."
        };
    }

    internal static object AggregateRepeatedStructureReferences(CancellationToken token)
    {
        var control = InspectBytes(RootContentChildrenPdf("5 0 R"), token);
        var repeated = InspectBytes(RootContentChildrenPdf("[5 0 R 5 0 R]"), token);

        string? strictErrorCode = null;
        try
        {
            using var input = new MemoryStream(RootContentChildrenPdf("[5 0 R 5 0 R]"), writable: false);
            using var document = PdfDocument.Open(input, OpenOptions());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        { strictErrorCode = error.Code; }

        var unsafeLaterEdge = InspectBytes(RootContentChildrenPdf("[5 0 R 5 0 R true]"), token);
        token.ThrowIfCancellationRequested();
        return new {
            control = new { structurePresent = control.Structure is not null, totalIssueCount = control.TotalIssueCount },
            repeated = ProjectRepeatedStructureInspection(repeated),
            unsafeLaterEdge = ProjectRepeatedStructureInspection(unsafeLaterEdge),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "Only repeated indirect StructElem identity on a /K edge is reported. The first preorder occurrence and its subtree remain the inspection basis; the repeated subtree is not traversed again. Distinct objects with matching contents are not merged. This is not comprehensive structure validation or a PDF/UA assessment."
        };
    }

    private static object ProjectContentInspection(PdfStructureInspectionResult result) => new {
        structurePresent = result.Structure is not null,
        issues = result.Issues.Select(issue => new {
            issue.Code, issue.PageIndex, issue.MarkedContentId,
            issue.ExpectedElementIndex, issue.ActualElementIndex,
            issue.StructureParentElementIndex, issue.StructureChildIndex, issue.StreamIndex
        }).ToArray(),
        result.TotalIssueCount, result.IsTruncated
    };

    private static object ProjectParentTreeInspection(PdfStructureInspectionResult result) => new {
        structurePresent = result.Structure is not null,
        issues = result.Issues.Select(issue => new {
            issue.Code, issue.PageIndex, issue.MarkedContentId,
            issue.ExpectedElementIndex, issue.ActualElementIndex
        }).ToArray(),
        result.TotalIssueCount, result.IsTruncated
    };

    private static object ProjectInspection(PdfStructureInspectionResult result) => new {
        structurePresent = result.Structure is not null,
        issues = result.Issues.Select(issue => new {
            issue.Code, issue.SourceOffset, issue.ExpectedElementIndex, issue.ActualElementIndex
        }).ToArray(),
        result.TotalIssueCount, result.IsTruncated
    };

    private static object ProjectRootContentInspection(PdfStructureInspectionResult result) => new {
        structurePresent = result.Structure is not null,
        issues = result.Issues.Select(issue => new {
            issue.Code, issue.StructureParentElementIndex, issue.StructureChildIndex
        }).ToArray(),
        result.TotalIssueCount, result.IsTruncated
    };

    private static object ProjectRepeatedStructureInspection(PdfStructureInspectionResult result) => new {
        structurePresent = result.Structure is not null,
        issues = result.Issues.Select(issue => new {
            issue.Code, issue.ExpectedElementIndex,
            issue.StructureParentElementIndex, issue.StructureChildIndex
        }).ToArray(),
        result.TotalIssueCount, result.IsTruncated
    };

    private static PdfStructureValidationOptions Options(int maxTraversalItems = 16, int maxReportedIssues = 8) => new() {
        MaxTraversalItems = maxTraversalItems, MaxDepth = 4, MaxWorkUnits = 4096,
        MaxReportedIssues = maxReportedIssues, MaxAccountedStorageBytes = 65536
    };

    private static PdfStructure ReadIncomplete(CancellationToken token)
        => InspectNative(false, token).Structure
            ?? throw new InvalidOperationException("The fixed structure is missing.");

    private static PdfStructureInspectionResult InspectNative(bool unsupported, CancellationToken token,
        int? figureContentMcid = 0, int figureStructureMcid = 0, string? parentTreeSlot = null,
        bool idTreeMismatch = false, bool idTreeKeyWithoutElementId = false, bool omitFigurePageMcr = false,
        bool omitIdTreeEntry = false, bool idTreeValueNotElement = false)
    {
        token.ThrowIfCancellationRequested();
        return InspectBytes(Native(unsupported, figureContentMcid, figureStructureMcid, parentTreeSlot,
            idTreeMismatch, idTreeKeyWithoutElementId, omitFigurePageMcr, omitIdTreeEntry,
            idTreeValueNotElement), token);
    }

    private static PdfStructureInspectionResult InspectObjr(CancellationToken token, string parentTreeScalar,
        bool omitParentTreeEntry = false)
    {
        token.ThrowIfCancellationRequested();
        return InspectBytes(NativeObjr(parentTreeScalar, omitParentTreeEntry), token);
    }

    private static PdfStructureInspectionResult InspectBytes(byte[] bytes, CancellationToken token,
        int maxInspectionIssues = 256)
    {
        token.ThrowIfCancellationRequested();
        using var input = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(input, OpenOptions(maxInspectionIssues), token);
        return document.ValidateStructure(token);
    }

    private static PdfOpenOptions OpenOptions(int maxInspectionIssues = 256) => new() {
        LeaveOpen = true, MaxInputBytes = 16384, MaxPages = 1, MaxIndirectObjects = 32,
        MaxStructureElements = 8, MaxStructureNodes = 8192, MaxStructureDepth = 4,
        MaxStructureContentItems = 8, MaxStructureTextBytes = 1024, MaxStructureParentTreeEntries = 16,
        MaxStructureInspectionIssues = maxInspectionIssues,
        MaxContentOperatorsPerPage = 128, MaxContentBytesPerStream = 4096,
        MaxAccountedStorageBytes = 8388608, MaxWorkPerOperation = 1000000,
        MaxLifetimeWork = 4000000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static byte[] InvalidParentTreeDomainValuesPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        var objects = new List<string> {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 13 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 5 0 R 7 0 R 9 0 R 11 0 R] /Count 5 >>"
        };
        for (int page = 0; page < 5; page++)
        {
            int pageObject = 3 + page * 2;
            int contentObject = pageObject + 1;
            objects.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents "
                + page.ToString(CultureInfo.InvariantCulture) + " /Contents "
                + contentObject.ToString(CultureInfo.InvariantCulture) + " 0 R >>");
            objects.Add("<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture)
                + " >>\nstream\n" + content + "endstream");
        }
        objects.Add("<< /Type /StructTreeRoot /K [14 0 R 15 0 R 16 0 R 17 0 R 18 0 R] "
            + "/ParentTree 19 0 R /ParentTreeNextKey 5 >>");
        for (int page = 0; page < 5; page++)
        {
            int pageObject = 3 + page * 2;
            objects.Add("<< /Type /StructElem /S /Figure /P 13 0 R /Pg "
                + pageObject.ToString(CultureInfo.InvariantCulture) + " 0 R /K 0 >>");
        }
        string final = malformedLater ? "<< /Private (private) >>" : "(private)";
        objects.Add("<< /Nums [0 true 1 null 2 42 3 /PrivateName 4 " + final + "] >>");
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] InvalidParentTreeFormStreamValuePdf()
    {
        const string pageContent = "q /Fm Do Q\n";
        const string formContent = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R /Resources << /XObject << /Fm 5 0 R >> >> >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 1 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream",
            "<< /Type /StructTreeRoot /K [7 0 R] /ParentTree 8 0 R /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K << /Type /MCR /MCID 0 /Stm 5 0 R >> >>",
            "<< /Nums [0 [] 1 true] >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] NativeObjr(string parentTreeScalar, bool omitParentTreeEntry = false,
        string pageParentTreeSlot = "7 0 R", int parentTreeNextKey = 2)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 /Annots [9 0 R] >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 8 0 R /ParentTreeNextKey "
                + parentTreeNextKey.ToString(CultureInfo.InvariantCulture) + " >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R << /Type /OBJR /Pg 3 0 R /Obj 9 0 R >>] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [" + pageParentTreeSlot + "]" + (omitParentTreeEntry ? "" : " 1 " + parentTreeScalar) + "] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /StructParent 1 >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        var start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static PdfStructure AuthorCorrected(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxPages = 1, MaxIndirectObjects = 32, MaxStructureElements = 8,
            MaxStructureNodes = 8192, MaxStructureDepth = 4, MaxStructureContentItems = 8,
            MaxStructureTextBytes = 1024, MaxStructureParentTreeEntries = 8,
            MaxContentCommandsPerPage = 128, MaxContentBytesPerStream = 4096,
            MaxAccountedStorageBytes = 8388608, MaxWorkPerOperation = 1000000,
            MaxLifetimeWork = 4000000, Deadline = TimeSpan.FromSeconds(30)
        });
        var page = builder.AddPage(new(100, 100));
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, cancellationToken: token);
        var figure = builder.AddStructureElement(new("Figure") {
            AlternateDescription = "A solid triangular marker."
        }, root, token);
        var formula = builder.AddStructureElement(new("Formula"), root, token);
        builder.SetStructureDocumentLanguage("en-GB", token);
        builder.SetStructureElementActualText(formula, "+", token);
        page.BeginStructure(figure, token);
        page.MoveTo(10, 10, token); page.LineTo(30, 10, token); page.LineTo(20, 30, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token); page.EndStructure(token);
        page.BeginStructure(formula, token);
        page.MoveTo(50, 20, token); page.LineTo(70, 20, token); page.Stroke(token);
        page.MoveTo(60, 10, token); page.LineTo(60, 30, token); page.Stroke(token); page.EndStructure(token);
        return builder.GetStructure(token) ?? throw new InvalidOperationException("The authored structure is missing.");
    }

    private static (PdfStructure Before, PdfStructure After) ImportAndCorrect(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var input = new MemoryStream(Native(), writable: false);
        using var source = PdfDocument.Open(input, new PdfOpenOptions {
            LeaveOpen = true, MaxInputBytes = 16384, MaxPages = 1, MaxIndirectObjects = 32,
            MaxStructureElements = 8, MaxStructureNodes = 8192, MaxStructureDepth = 4,
            MaxStructureContentItems = 8, MaxStructureTextBytes = 1024, MaxStructureParentTreeEntries = 8,
            MaxContentOperatorsPerPage = 128, MaxContentBytesPerStream = 4096,
            MaxAccountedStorageBytes = 8388608, MaxWorkPerOperation = 1000000,
            MaxLifetimeWork = 4000000, Deadline = TimeSpan.FromSeconds(30)
        }, token);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxPages = 1, MaxIndirectObjects = 32, MaxStructureElements = 8,
            MaxStructureNodes = 8192, MaxStructureDepth = 4, MaxStructureContentItems = 8,
            MaxStructureTextBytes = 1024, MaxStructureParentTreeEntries = 8,
            MaxContentCommandsPerPage = 128, MaxContentBytesPerStream = 4096,
            MaxAccountedStorageBytes = 8388608, MaxWorkPerOperation = 1000000,
            MaxLifetimeWork = 4000000, Deadline = TimeSpan.FromSeconds(30)
        });

        builder.ImportPages(source, [0], new PdfImportOptions {
            Structure = PdfStructureImportMode.RequireClosedComponents,
            MaxPagesPerImport = 1, MaxCopiedBytes = 16384, MaxClosureObjects = 32,
            MaxReferenceDepth = 16, Deadline = TimeSpan.FromSeconds(30)
        }, token);
        var before = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing.");

        builder.SetStructureDocumentLanguage("en-GB", token);
        var current = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing after document-language editing.");
        var document = current.RootElements.Single(element => element.Role == "Document");
        var documentHandle = builder.GetStructureElementHandle(current, document, token);
        builder.SetStructureElementLanguage(documentHandle, "en-GB", token);

        current = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing after element-language editing.");
        var figure = FindElement(current, "Figure");
        var figureHandle = builder.GetStructureElementHandle(current, figure, token);
        builder.SetStructureElementAlternateDescription(figureHandle, "A solid triangular marker.", token);

        current = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing after Figure editing.");
        var formula = FindElement(current, "Formula");
        var formulaHandle = builder.GetStructureElementHandle(current, formula, token);
        builder.SetStructureElementActualText(formulaHandle, "+", token);

        var after = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The imported structure is missing after semantic editing.");
        return (before, after);
    }

    private static PdfStructureElementInfo FindElement(PdfStructure structure, string role)
    {
        foreach (var root in structure.RootElements)
        {
            if (root.Role == role) return root;
            foreach (var child in root.Children.OfType<PdfStructureElementInfo>())
            {
                if (child.Role == role) return child;
                foreach (var grandchild in child.Children.OfType<PdfStructureElementInfo>())
                    if (grandchild.Role == role) return grandchild;
            }
        }
        throw new InvalidOperationException("The fixed sample structure is missing a required role.");
    }

    private static object Project(PdfStructure snapshot) => new {
        snapshot.DocumentLanguage,
        elements = snapshot.RootElements.SelectMany(root => new[] { root }
            .Concat(root.Children.OfType<PdfStructureElementInfo>())).Select(element => new {
                element.Index, element.Role, element.Language, element.AlternateDescription, element.ActualText
            }).ToArray()
    };

    private static byte[] Native(bool unsupported = false, int? figureContentMcid = 0, int figureStructureMcid = 0,
        string? parentTreeSlot = null, bool idTreeMismatch = false, bool idTreeKeyWithoutElementId = false,
        bool omitFigurePageMcr = false, bool omitIdTreeEntry = false, bool idTreeValueNotElement = false,
        bool idTreeSecondMismatch = false, bool malformedSecondIdTreeValue = false,
        bool unsupportedStructureRole = false, bool aggregateUnsupportedRoles = false,
        bool idTreeNonElementValues = false, bool malformedThirdIdTreeValue = false,
        bool duplicateStructureIds = false, bool duplicateIdTreeKey = false,
        bool unadmittedThirdIdTreeValue = false, bool idTreeAbsent = false)
    {
        // Original fixed ASCII fixture. No uploaded or product-generated PDF is used.
        string content = unsupported ? string.Empty : (figureContentMcid is int witnessedMcid
                ? "/Figure <</MCID " + witnessedMcid.ToString(CultureInfo.InvariantCulture)
                    + ">> BDC 10 10 m 30 10 l 20 30 l h f EMC\n"
                : string.Empty)
            + (figureStructureMcid == 0
                ? "/Formula <</MCID 1>> BDC 50 20 m 70 20 l S 60 10 m 60 30 l S EMC\n"
                : string.Empty);
        string parentArray = string.Join(" ", Enumerable.Repeat("null", figureStructureMcid).Append(parentTreeSlot ?? "7 0 R"));
        string catalog = unsupported
            ? "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true /UserProperties true >> >>"
            : "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>";
        string documentKids = figureStructureMcid == 0 ? "[7 0 R 8 0 R]" : "[7 0 R]";
        string firstIdTreePair = "(" + (idTreeKeyWithoutElementId ? "aardvark" : "alpha") + ") "
            + (idTreeNonElementValues ? "10 0 R" : idTreeMismatch ? "7 0 R" : idTreeValueNotElement ? "3 0 R" : "6 0 R");
        string secondIdTreeValue = idTreeNonElementValues ? "11 0 R"
            : malformedSecondIdTreeValue ? "true" : idTreeSecondMismatch ? "8 0 R" : "7 0 R";
        string thirdIdTreeValue = malformedThirdIdTreeValue ? "true" : idTreeNonElementValues ? "12 0 R" : "8 0 R";
        string duplicateScenarioThirdIdTreeValue = unadmittedThirdIdTreeValue ? "99 0 R"
            : malformedThirdIdTreeValue ? "true" : "8 0 R";
        string idTreeNames = duplicateStructureIds
            ? duplicateIdTreeKey ? "[(alpha) 6 0 R (alpha) 6 0 R (gamma) " + duplicateScenarioThirdIdTreeValue + "]"
                : "[(alpha) 6 0 R (gamma) " + duplicateScenarioThirdIdTreeValue + "]"
            : duplicateIdTreeKey ? "[(alpha) 6 0 R (beta) 7 0 R (beta) 7 0 R (gamma) " + duplicateScenarioThirdIdTreeValue + "]"
            : figureStructureMcid == 0
            ? omitIdTreeEntry ? "[" + firstIdTreePair + " (beta) " + secondIdTreeValue + "]"
                : "[" + firstIdTreePair + " (beta) " + secondIdTreeValue + " (gamma) " + thirdIdTreeValue + "]"
            : omitIdTreeEntry ? "[" + firstIdTreePair + "]"
                : "[" + firstIdTreePair + " (beta) 7 0 R]";
        string formulaRole = aggregateUnsupportedRoles ? "CycleA" : "Formula";
        string formulaObject = figureStructureMcid == 0
            ? "<< /Type /StructElem /S /" + formulaRole + " /ID (gamma) /P 6 0 R /Pg 3 0 R /K 1 >>"
            : "<< >>";
        var objects = new List<string> {
            catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 9 0 R /ParentTreeNextKey 1 "
                + (aggregateUnsupportedRoles
                    ? "/RoleMap << /VendorRole /UnknownTerminal /CycleA /CycleB /CycleB /CycleA >> "
                    : unsupportedStructureRole ? "/RoleMap << /VendorRole /UnknownTerminal >> " : string.Empty)
                + (idTreeAbsent ? string.Empty : "/IDTree << /Names " + idTreeNames + " >> ") + ">>",
            "<< /Type /StructElem /S /Document /ID (alpha) /P 5 0 R /K " + documentKids + " >>",
            "<< /Type /StructElem /S /" + (unsupportedStructureRole || aggregateUnsupportedRoles ? "VendorRole" : "Figure")
                + " /ID (" + (duplicateStructureIds ? "alpha" : "beta") + ") /P 6 0 R " + (omitFigurePageMcr
                ? string.Empty
                : "/Pg 3 0 R /K " + figureStructureMcid.ToString(CultureInfo.InvariantCulture)) + " >>",
            formulaObject,
            "<< /Nums [0 [" + parentArray + (figureStructureMcid == 0 ? " 8 0 R" : string.Empty) + "]] >>"
        };
        if (idTreeNonElementValues)
        {
            objects.Add("null");
            objects.Add("42");
            objects.Add("true");
        }
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] ParentBacklinkPdf(bool valid = false,
        string? figureParent = "", string? formulaParent = "", bool unsafeLaterElement = false,
        string? documentParent = "4 0 R")
    {
        string? figureValue = valid ? "5 0 R" : figureParent != "" ? figureParent : "7 0 R";
        string? formulaValue = valid ? "5 0 R" : formulaParent != "" ? formulaParent : "6 0 R";
        string figureBacklink = figureParent is null ? "" : "/P " + figureValue + " ";
        string formulaBacklink = formulaParent is null ? "" : "/P " + formulaValue + " ";
        string documentBacklink = documentParent is null ? "" : "/P " + documentParent + " ";
        string formula = unsafeLaterElement
            ? "<< /Type /StructElem /S true /P 6 0 R >>"
            : "<< /Type /StructElem /S /Formula " + formulaBacklink + ">>";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            "<< /Type /StructElem /S /Document " + documentBacklink + "/K [6 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /Figure " + figureBacklink + ">>",
            formula
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] RootContentChildrenPdf(string rootKids)
    {
        const string content = "/Span <</MCID 0>> BDC EMC\n";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 8 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K " + rootKids + " /ParentTree 7 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 4 0 R /Pg 3 0 R /K << /Type /MCR /Pg 3 0 R /MCID 0 >> >>",
            "<< >>",
            "<< /Nums [0 [5 0 R]] >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] ContentRelationshipsPdf(bool malformedLaterPageMarker = false,
        bool duplicatePageMcid = false, bool duplicateFormMcid = false,
        bool duplicatePageMcr = false, bool duplicateFormMcr = false,
        bool crossOwnerPageMcr = false, bool crossOwnerFormMcr = false)
    {
        int pageMcid = duplicatePageMcid || crossOwnerPageMcr ? 8 : 7;
        int formMcid = duplicateFormMcid || crossOwnerFormMcr ? 3 : 4;
        string pageMarker = "/P <</MCID " + pageMcid.ToString(CultureInfo.InvariantCulture) + ">> BDC 10 10 m 20 20 l S EMC\n";
        string formMarker = "/P <</MCID " + formMcid.ToString(CultureInfo.InvariantCulture) + ">> BDC 10 10 m 20 20 l S EMC\n";
        string pageContent = pageMarker
            + (duplicatePageMcid ? pageMarker : string.Empty)
            + (malformedLaterPageMarker ? "/P <</MCID (bad)>> BDC EMC\n" : string.Empty)
            + "/F Do\n";
        string formContent = formMarker + (duplicateFormMcid ? formMarker : string.Empty);
        string pageStructure = duplicatePageMcr ? "[8 8]" : "8";
        const string formMcr = "<< /Type /MCR /Stm 5 0 R /MCID 3 >>";
        string formStructure = duplicateFormMcr ? "[" + formMcr + " " + formMcr + "]" : formMcr;
        var extraMcrs = new List<string>(2);
        if (crossOwnerPageMcr) extraMcrs.Add("<< /Type /MCR /Pg 3 0 R /MCID 8 >>");
        if (crossOwnerFormMcr) extraMcrs.Add(formMcr);
        bool hasCrossOwnerMcrs = extraMcrs.Count != 0;
        string rootChildren = hasCrossOwnerMcrs ? "[8 0 R 9 0 R 11 0 R]" : "[8 0 R 9 0 R]";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Resources << /XObject << /F 5 0 R >> >> /Contents 4 0 R >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 19 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream",
            "<< /Type /StructTreeRoot /K 7 0 R /ParentTree 10 0 R /ParentTreeNextKey 20 >>",
            "<< /Type /StructElem /S /Document /P 6 0 R /K " + rootChildren + " >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K " + pageStructure + " >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K " + formStructure + " >>",
            "<< /Nums [0 [null null null null null null null null 8 0 R] 19 [null null null 9 0 R]] >>"
        ];
        if (hasCrossOwnerMcrs)
            objects = [.. objects, "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K ["
                + string.Join(" ", extraMcrs) + "] >>"];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] InvalidStructureChildValuePdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string invalidChildren = "true (private) /PrivateName 9 0 R 10 0 R 11 0 R";
        string rootChildren = "[" + invalidChildren + " 6 0 R]";
        string elementChildren = "[" + invalidChildren + " 7 0 R"
            + (malformedLater ? " << /Type /Other >>" : string.Empty) + "]";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K " + rootChildren + " /ParentTree 8 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K " + elementChildren + " >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R]] >>",
            "true",
            "/PrivateName",
            "(private)"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] DirectNullStructureChildPdf(bool indirectNull = false, bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string nullChild = indirectNull ? "9 0 R" : "null";
        string elementChildren = nullChild + " 0"
            + (malformedLater ? " << /Type /MCR /MCID true >>" : string.Empty);
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [" + nullChild + " 6 0 R] /ParentTree 8 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [" + elementChildren + "] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R]] >>",
            "null"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] UnsupportedTypedStructureChildPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string directUnsupported = "<< /Type /VendorGroup /Private (private) >>";
        string figureChildren = malformedLater
            ? "[0 << /Type /MCR /MCID true >>]"
            : "0";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [" + directUnsupported + " 9 0 R 6 0 R] /ParentTree 8 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [" + directUnsupported + " 9 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K " + figureChildren + " >>",
            "<< /Nums [0 [7 0 R]] >>",
            "<< /Type /VendorGroup /Private (private) >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] InvalidMcrMcidPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 7>> BDC 10 10 m 20 20 l S EMC\n";
        string last = malformedLater
            ? "<< /Type /MCR /MCID 7 /Pg 99 0 R >>"
            : "<< /Type /MCR /MCID 7 >>";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 7 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K [<< /Type /MCR >> << /Type /MCR /MCID null >> << /Type /MCR /MCID true >> << /Type /MCR /MCID -1 >> << /Type /MCR /MCID 1.5 >> << /Type /MCR /MCID 2147483648 >> " + last + "] >>",
            "<< /Nums [0 [6 0 R]] >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] InvalidMcrAssociationFieldsPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string last = malformedLater ? " << /Type /MCR /MCID 0 /Pg 99 0 R >>" : string.Empty;
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 7 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K [<< /Type /MCR /MCID 0 /Pg true >> << /Type /MCR /MCID 1 /Stm null >> << /Type /MCR /MCID 1 /Stm true >> << /Type /MCR /MCID 0 >>" + last + "] >>",
            "<< /Nums [0 [6 0 R]] >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++) {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
