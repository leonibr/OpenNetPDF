using System.Globalization;
using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureInspectionTests
{
    [Fact]
    public void SupportedStructureReturnsDetachedSnapshotAndNoIssue()
    {
        using var source = new MemoryStream(SupportedPdf(), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var existing = document.GetStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Null(result.Issue);
        Assert.NotNull(existing);
        Assert.Equal(existing.RootElements.Select(element => element.Role), result.Structure.RootElements.Select(element => element.Role));
    }

    [Fact]
    public void MissingStructureReturnsTheDistinctAbsentState()
    {
        using var source = new MemoryStream(PlainPdf(""), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Null(result.Issue);
    }

    [Theory]
    [InlineData("<< /UserProperties true >>", "UnsupportedStructureProfile", "UnsupportedFeature")]
    [InlineData("true", "MalformedStructure", "MalformedInput")]
    public void RefusalReturnsOnlyFixedIssueAndPreservesParserOffset(string markInfo, string issueCode, string parserCode)
    {
        using var source = new MemoryStream(PlainPdf("/MarkInfo " + markInfo), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(parserCode, original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.NotNull(result.Issue);
        Assert.Equal(issueCode, result.Issue.Code);
        Assert.Equal(original.SourceOffset, result.Issue.SourceOffset);
        Assert.Null(result.Issue.PageIndex);
        Assert.Null(result.Issue.MarkedContentId);
        Assert.Equal(new[] { "ActualElementIndex", "Code", "ExpectedElementIndex", "MarkedContentId", "PageIndex", "SourceOffset", "StreamIndex", "StructureChildIndex", "StructureParentElementIndex" }, typeof(PdfStructureInspectionIssue).GetProperties()
            .Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public async Task UnassociatedPageMarkedContentHasFixedLocationAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: 7), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("UnsupportedFeature", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("UnassociatedPageMarkedContent", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.PageIndex);
        Assert.Equal<int?>(7, result.Issue?.MarkedContentId);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);

        using var asyncSource = new MemoryStream(SupportedPdf(contentMcid: 7), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public async Task AsyncInspectionReportsTheSameUnassociatedPageMarkedContentLocation()
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: 7), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("UnassociatedPageMarkedContent", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.PageIndex);
        Assert.Equal<int?>(7, result.Issue?.MarkedContentId);
    }

    [Fact]
    public async Task UnobservedPageMcrWithValidInverseHasFixedLocationAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: null, structureMcid: 7), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("UnobservedPageMcr", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.PageIndex);
        Assert.Equal<int?>(7, result.Issue?.MarkedContentId);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("UnobservedPageMcr", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.PageIndex, asyncResult.Issue?.PageIndex);
        Assert.Equal(result.Issue?.MarkedContentId, asyncResult.Issue?.MarkedContentId);

        using var asyncSource = new MemoryStream(SupportedPdf(contentMcid: null, structureMcid: 7), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public async Task AggregatesPageAndOrdinaryFormMcrFindingsInDeterministicOrder()
    {
        byte[] pdf = PageAndFormContentFindingsPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(4, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] {
            "UnassociatedPageMarkedContent", "UnobservedPageMcr",
            "UnassociatedStreamMarkedContent", "UnobservedStreamMcr"
        }, result.Issues.Select(issue => issue.Code));
        Assert.Equal<int?>(0, result.Issues[0].PageIndex);
        Assert.Equal<int?>(7, result.Issues[0].MarkedContentId);
        Assert.Equal<int?>(0, result.Issues[1].PageIndex);
        Assert.Equal<int?>(8, result.Issues[1].MarkedContentId);
        Assert.Null(result.Issues[2].PageIndex);
        Assert.Equal<int?>(4, result.Issues[2].MarkedContentId);
        Assert.Null(result.Issues[3].PageIndex);
        Assert.Equal<int?>(3, result.Issues[3].MarkedContentId);
        Assert.Equal<int?>(2, result.Issues[3].ExpectedElementIndex);
        Assert.Equal(result.Issues.Select(issue => issue.Code), asyncResult.Issues.Select(issue => issue.Code));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 2
        }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(4, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(new[] { "UnassociatedPageMarkedContent", "UnobservedPageMcr" },
            capped.Issues.Select(issue => issue.Code));

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);
    }

    [Fact]
    public void LaterUnsafeContentRefusalDiscardsEarlierContentFindings()
    {
        using var source = new MemoryStream(PageAndFormContentFindingsPdf(malformedLaterPageMarker: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task DuplicatePageAndFormMcidsAreReportedOncePerRepeatedOccurrence()
    {
        using var source = new MemoryStream(DuplicateObservedContentPdf(), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(3, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { "DuplicateObservedMarkedContentId", "DuplicateObservedMarkedContentId" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal<int?>(0, result.Issues[0].PageIndex);
        Assert.Equal<int?>(0, result.Issues[0].MarkedContentId);
        Assert.Null(result.Issues[0].StreamIndex);
        Assert.Equal<int?>(0, result.Issues[1].PageIndex);
        Assert.Equal<int?>(0, result.Issues[1].MarkedContentId);
        Assert.Equal<int?>(0, result.Issues[1].StreamIndex);
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.PageIndex, issue.MarkedContentId, issue.StreamIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.PageIndex, issue.MarkedContentId, issue.StreamIndex)));

        using var cappedSource = new MemoryStream(DuplicateObservedContentPdf(), writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Single(capped.Issues);
        Assert.Null(capped.Issue?.StreamIndex);

        using var strictSource = new MemoryStream(DuplicateObservedContentPdf(), writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);

        using var strictAsyncSource = new MemoryStream(DuplicateObservedContentPdf(), writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsync = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictAsync.Code);
        Assert.Equal("PDF-055", strictAsync.FeatureId);
    }

    [Fact]
    public void UniquePageAndFormMcidsRemainValidAndLaterUnsafeContentDiscardsDuplicateFindings()
    {
        using var validSource = new MemoryStream(DuplicateObservedContentPdf(duplicatePage: false, duplicateForm: false), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var valid = validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(valid.Structure);
        Assert.Empty(valid.Issues);

        using var unsafeSource = new MemoryStream(DuplicateObservedContentPdf(malformedLaterPageMarker: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(unsafeResult.Structure);
        Assert.Single(unsafeResult.Issues);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Null(unsafeResult.Issue?.PageIndex);
        Assert.Null(unsafeResult.Issue?.MarkedContentId);
        Assert.Null(unsafeResult.Issue?.StreamIndex);
    }

    [Fact]
    public async Task SameOwnerDuplicatePageAndFormMcrsReportBoundedChildLocations()
    {
        byte[] pdf = DuplicateSameOwnerMcrPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { "DuplicateSameOwnerMcrAssociation", "DuplicateSameOwnerMcrAssociation" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal<int?>(1, result.Issues[0].StructureParentElementIndex);
        Assert.Equal<int?>(1, result.Issues[0].StructureChildIndex);
        Assert.Equal<int?>(0, result.Issues[0].PageIndex);
        Assert.Equal<int?>(0, result.Issues[0].MarkedContentId);
        Assert.Null(result.Issues[0].StreamIndex);
        Assert.Equal<int?>(1, result.Issues[1].StructureParentElementIndex);
        Assert.Equal<int?>(3, result.Issues[1].StructureChildIndex);
        Assert.Null(result.Issues[1].PageIndex);
        Assert.Equal<int?>(0, result.Issues[1].MarkedContentId);
        Assert.Equal<int?>(0, result.Issues[1].StreamIndex);
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.PageIndex, issue.MarkedContentId,
                issue.StructureParentElementIndex, issue.StructureChildIndex, issue.StreamIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.PageIndex, issue.MarkedContentId,
                issue.StructureParentElementIndex, issue.StructureChildIndex, issue.StreamIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(1, Assert.Single(capped.Issues).StructureChildIndex);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);

        using var strictAsyncSource = new MemoryStream(pdf, writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsync = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictAsync.Code);
        Assert.Equal("PDF-055", strictAsync.FeatureId);
    }

    [Fact]
    public async Task UniquePageAndFormMcrsRemainValidAndCrossOwnerDuplicatesReportOwners()
    {
        using var validSource = new MemoryStream(
            DuplicateSameOwnerMcrPdf(duplicatePage: false, duplicateForm: false), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var valid = validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(valid.Structure);
        Assert.Empty(valid.Issues);

        byte[] duplicatePdf = CrossOwnerDuplicateMcrPdf();
        using var crossOwnerSource = new MemoryStream(duplicatePdf, writable: false);
        using var crossOwnerDocument = PdfDocument.Open(crossOwnerSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var crossOwner = crossOwnerDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var crossOwnerAsync = await crossOwnerDocument.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(crossOwner.Structure);
        Assert.Equal(2, crossOwner.TotalIssueCount);
        Assert.Equal(new[] { "DuplicateMcrAssociationAcrossOwners", "DuplicateMcrAssociationAcrossOwners" },
            crossOwner.Issues.Select(issue => issue.Code));
        Assert.Equal<int?>(1, crossOwner.Issues[0].ExpectedElementIndex);
        Assert.Equal<int?>(2, crossOwner.Issues[0].ActualElementIndex);
        Assert.Equal<int?>(2, crossOwner.Issues[0].StructureParentElementIndex);
        Assert.Equal<int?>(0, crossOwner.Issues[0].StructureChildIndex);
        Assert.Equal<int?>(0, crossOwner.Issues[0].PageIndex);
        Assert.Equal<int?>(0, crossOwner.Issues[0].MarkedContentId);
        Assert.Null(crossOwner.Issues[0].StreamIndex);
        Assert.Equal<int?>(1, crossOwner.Issues[1].ExpectedElementIndex);
        Assert.Equal<int?>(2, crossOwner.Issues[1].ActualElementIndex);
        Assert.Equal<int?>(1, crossOwner.Issues[1].StructureChildIndex);
        Assert.Null(crossOwner.Issues[1].PageIndex);
        Assert.Equal<int?>(0, crossOwner.Issues[1].StreamIndex);
        Assert.Equal(crossOwner.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex,
                issue.ActualElementIndex, issue.StructureChildIndex, issue.PageIndex, issue.MarkedContentId,
                issue.StreamIndex)),
            crossOwnerAsync.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex,
                issue.ActualElementIndex, issue.StructureChildIndex, issue.PageIndex, issue.MarkedContentId,
                issue.StreamIndex)));

        using var cappedSource = new MemoryStream(duplicatePdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal("DuplicateMcrAssociationAcrossOwners", Assert.Single(capped.Issues).Code);

        using var strictSource = new MemoryStream(duplicatePdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var unsafeSource = new MemoryStream(CrossOwnerDuplicateMcrPdf(malformedLaterPageMarker: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(unsafeResult.Structure);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Null(unsafeResult.Issue?.ExpectedElementIndex);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task InvalidScalarStructureChildrenReportOnlyBoundedOwnerAndOrdinal()
    {
        byte[] pdf = InvalidStructureChildValuePdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(12, result.TotalIssueCount);
        Assert.All(result.Issues, issue => Assert.Equal("InvalidStructureChildValue", issue.Code));
        Assert.Equal(new int?[] { null, null, null, null, null, null, 0, 0, 0, 0, 0, 0 },
            result.Issues.Select(issue => issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5 },
            result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.All(result.Issues, issue =>
        {
            Assert.Null(issue.ExpectedElementIndex);
            Assert.Null(issue.ActualElementIndex);
            Assert.Null(issue.PageIndex);
            Assert.Null(issue.MarkedContentId);
            Assert.Null(issue.StreamIndex);
        });
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 3 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(12, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(new int?[] { 0, 1, 2 }, capped.Issues.Select(issue => issue.StructureChildIndex));

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("UnsupportedFeature", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var unsafeSource = new MemoryStream(InvalidStructureChildValuePdf(malformedLater: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(unsafeResult.Structure);
        Assert.Single(unsafeResult.Issues);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Null(unsafeResult.Issue?.StructureChildIndex);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task DirectNullStructureChildrenAreDistinctFromIndirectNullReferences()
    {
        byte[] pdf = DirectNullStructureChildPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.Equal(new[] { "NullStructureChild", "NullStructureChild" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal(new int?[] { null, 0 },
            result.Issues.Select(issue => issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 0 },
            result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal("NullStructureChild", Assert.Single(capped.Issues).Code);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var validSource = new MemoryStream(DirectNullStructureChildPdf(null, null), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken).Structure);

        using var unsafeSource = new MemoryStream(DirectNullStructureChildPdf(malformedLater: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("UnsupportedStructureProfile", unsafeResult.Issue?.Code);
        Assert.Single(unsafeResult.Issues);
        Assert.Null(unsafeResult.Issue?.StructureChildIndex);

        using var indirectSource = new MemoryStream(
            DirectNullStructureChildPdf("9 0 R", "9 0 R"), writable: false);
        using var indirectDocument = PdfDocument.Open(indirectSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var indirect = indirectDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, indirect.TotalIssueCount);
        Assert.All(indirect.Issues, issue => Assert.Equal("BrokenStructureChildReference", issue.Code));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task UnsupportedTypedStructureChildrenReportOnlyBoundedOwnerAndOrdinal()
    {
        byte[] pdf = UnsupportedTypedStructureChildPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(4, result.TotalIssueCount);
        Assert.All(result.Issues, issue => Assert.Equal("UnsupportedStructureChildProfile", issue.Code));
        Assert.Equal(new int?[] { null, null, 0, 0 },
            result.Issues.Select(issue => issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 1, 0, 1 },
            result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.All(result.Issues, issue =>
        {
            Assert.Null(issue.ExpectedElementIndex);
            Assert.Null(issue.ActualElementIndex);
            Assert.Null(issue.PageIndex);
            Assert.Null(issue.MarkedContentId);
            Assert.Null(issue.StreamIndex);
        });
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 2 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(4, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(new int?[] { 0, 1 }, capped.Issues.Select(issue => issue.StructureChildIndex));

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("UnsupportedFeature", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var validSource = new MemoryStream(SupportedPdf(), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken).Structure);

        using var unsafeSource = new MemoryStream(
            UnsupportedTypedStructureChildPdf(malformedLater: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Single(unsafeResult.Issues);
        Assert.Null(unsafeResult.Issue?.StructureParentElementIndex);
        Assert.Null(unsafeResult.Issue?.StructureChildIndex);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task InvalidMcrMcidsReportBoundedOwnerAndOrdinal()
    {
        byte[] pdf = InvalidMcrMcidPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(6, result.TotalIssueCount);
        Assert.All(result.Issues, issue => Assert.Equal("InvalidMarkedContentReference", issue.Code));
        Assert.All(result.Issues, issue => Assert.Equal(0, issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 1, 2, 3, 4, 5 },
            result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.All(result.Issues, issue =>
        {
            Assert.Null(issue.ExpectedElementIndex);
            Assert.Null(issue.ActualElementIndex);
            Assert.Null(issue.PageIndex);
            Assert.Null(issue.MarkedContentId);
            Assert.Null(issue.StreamIndex);
        });
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 2 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(6, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(new int?[] { 0, 1 }, capped.Issues.Select(issue => issue.StructureChildIndex));

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var validSource = new MemoryStream(SupportedPdf(), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken).Structure);

        using var unsafeSource = new MemoryStream(InvalidMcrMcidPdf(malformedLater: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Single(unsafeResult.Issues);
        Assert.Null(unsafeResult.Issue?.StructureParentElementIndex);
        Assert.Null(unsafeResult.Issue?.StructureChildIndex);
    }

    [Fact]
    public async Task InvalidMcrPageAndStreamFieldShapesReportSafeCoordinates()
    {
        byte[] pdf = InvalidMcrAssociationFieldsPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(3, result.TotalIssueCount);
        Assert.All(result.Issues, issue => Assert.Equal("InvalidMarkedContentReference", issue.Code));
        Assert.All(result.Issues, issue => Assert.Equal(0, issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 1, 2 }, result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex,
                issue.StructureChildIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(0, capped.Issues[0].StructureChildIndex);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var validSource = new MemoryStream(SupportedPdf(), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken).Structure);

        using var unsafeSource = new MemoryStream(
            InvalidMcrAssociationFieldsPdf(malformedLater: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Single(unsafeResult.Issues);
        Assert.Null(unsafeResult.Issue?.StructureParentElementIndex);
        Assert.Null(unsafeResult.Issue?.StructureChildIndex);
    }

    [Fact]
    public void LaterUnsafeContentRefusalDiscardsSameOwnerMcrFindings()
    {
        using var source = new MemoryStream(
            DuplicateSameOwnerMcrPdf(malformedLaterPageMarker: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.StructureParentElementIndex);
        Assert.Null(result.Issue?.StructureChildIndex);
        Assert.Null(result.Issue?.MarkedContentId);
    }

    [Theory]
    [InlineData("terminal", "UnsupportedStructureRole", "UnsupportedFeature")]
    [InlineData("cycle", "UnsupportedStructureRole", "UnsupportedFeature")]
    [InlineData("malformed", "MalformedStructure", "MalformedInput")]
    public async Task RoleResolutionRefusalReportsOnlySafeElementIndex(string roleMap,
        string issueCode, string parserCode)
    {
        byte[] pdf = RoleMapPdf(roleMap);
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(parserCode, original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.Equal(issueCode, result.Issue?.Code);
        if (issueCode == "UnsupportedStructureRole")
        {
            Assert.Equal<int?>(1, result.Issue?.ExpectedElementIndex);
            Assert.Null(result.Issue?.ActualElementIndex);
            Assert.Null(result.Issue?.PageIndex);
            Assert.Null(result.Issue?.MarkedContentId);
        }
        else
        {
            Assert.Null(result.Issue?.ExpectedElementIndex);
            Assert.Null(result.Issue?.ActualElementIndex);
        }
        Assert.Null(asyncResult.Structure);
        Assert.Equal(issueCode, asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.ExpectedElementIndex, asyncResult.Issue?.ExpectedElementIndex);

        using var strictAsyncSource = new MemoryStream(pdf, writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsync = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(parserCode, strictAsync.Code);
        Assert.Equal("PDF-055", strictAsync.FeatureId);
    }

    [Fact]
    public async Task MultipleUnsupportedRolesAggregateInPreorderAndRetainStrictFailure()
    {
        byte[] pdf = MultipleUnsupportedRolePdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { "UnsupportedStructureRole", "UnsupportedStructureRole" }, result.Issues.Select(issue => issue.Code));
        Assert.Equal(new int?[] { 1, 2 }, result.Issues.Select(issue => issue.ExpectedElementIndex));
        Assert.All(result.Issues, issue => {
            Assert.NotNull(issue.SourceOffset);
            Assert.Null(issue.ActualElementIndex);
            Assert.Null(issue.PageIndex);
            Assert.Null(issue.MarkedContentId);
        });
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal<int?>(1, Assert.Single(capped.Issues).ExpectedElementIndex);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);
    }

    [Fact]
    public async Task NestedParentBacklinkMismatchesAggregateWithExpectedAndActualElementIndices()
    {
        byte[] pdf = ParentBacklinkPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { "ElementParentMismatch", "ElementParentMismatch" }, result.Issues.Select(issue => issue.Code));
        Assert.Equal(new int?[] { 0, 0 }, result.Issues.Select(issue => issue.ExpectedElementIndex));
        Assert.Equal(new int?[] { 2, 1 }, result.Issues.Select(issue => issue.ActualElementIndex));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal<int?>(2, Assert.Single(capped.Issues).ActualElementIndex);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);
    }

    [Fact]
    public void ValidAndMalformedParentBacklinksKeepTheirExistingStates()
    {
        using var validSource = new MemoryStream(ParentBacklinkPdf(valid: true), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var valid = validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(valid.Structure);
        Assert.Empty(valid.Issues);

        using var malformedSource = new MemoryStream(ParentBacklinkPdf(unsafeLaterElement: true), writable: false);
        using var malformedDocument = PdfDocument.Open(malformedSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var malformed = malformedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(malformed.Structure);
        Assert.Single(malformed.Issues);
        Assert.Equal("MalformedStructure", malformed.Issue?.Code);
        Assert.Equal(1, malformed.TotalIssueCount);
        Assert.False(malformed.IsTruncated);
        Assert.Null(malformed.Issue?.ExpectedElementIndex);
        Assert.Null(malformed.Issue?.ActualElementIndex);
    }

    [Fact]
    public async Task BrokenNestedParentBacklinksAreAggregatedAndUnsafeLaterInputDiscardsThem()
    {
        using var source = new MemoryStream(ParentBacklinkPdf(figureParent: null, formulaParent: "true"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.True(result.IsTruncated);
        Assert.Equal("BrokenStructureParentBacklink", result.Issue?.Code);
        Assert.Equal<int?>(1, result.Issue?.ExpectedElementIndex);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)));

        using var strictSource = new MemoryStream(ParentBacklinkPdf(figureParent: "null"), writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);

        using var unsafeSource = new MemoryStream(ParentBacklinkPdf(figureParent: "null", unsafeLaterElement: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(unsafeResult.Structure);
        Assert.Single(unsafeResult.Issues);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Null(unsafeResult.Issue?.ExpectedElementIndex);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("99 0 R")]
    [InlineData("6 0 R")]
    public async Task BrokenRootParentBacklinksUseFixedFindingAndRemainStrictlyRejected(string? parent)
    {
        using var source = new MemoryStream(ParentBacklinkPdf(rootParent: parent,
            figureParent: "5 0 R", formulaParent: "5 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("BrokenStructureParentBacklink", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Equal((result.Issue?.Code, result.Issue?.ExpectedElementIndex, result.Issue?.ActualElementIndex),
            (asyncResult.Issue?.Code, asyncResult.Issue?.ExpectedElementIndex, asyncResult.Issue?.ActualElementIndex));

        using var strictSource = new MemoryStream(ParentBacklinkPdf(rootParent: parent,
            figureParent: "5 0 R", formulaParent: "5 0 R"), writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);

        using var asyncStrictSource = new MemoryStream(ParentBacklinkPdf(rootParent: parent,
            figureParent: "5 0 R", formulaParent: "5 0 R"), writable: false);
        using var asyncStrictDocument = PdfDocument.Open(asyncStrictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncStrict = await Assert.ThrowsAsync<PdfException>(() => asyncStrictDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncStrict.Code);
        Assert.Equal("PDF-055", asyncStrict.FeatureId);
    }

    [Fact]
    public async Task RootAndNestedBacklinkFindingsAggregateInPreorderAndHonorTheIssueCap()
    {
        byte[] pdf = ParentBacklinkPdf(rootParent: "true", figureParent: "3 0 R", formulaParent: "5 0 R");
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "BrokenStructureParentBacklink", "BrokenStructureParentBacklink" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal(new int?[] { 0, 1 }, result.Issues.Select(issue => issue.ExpectedElementIndex));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal<int?>(0, Assert.Single(capped.Issues).ExpectedElementIndex);
    }

    [Fact]
    public void NestedBacklinkToResolvedNonElementUsesFixedFindingAndLaterUnsafeInputDiscardsIt()
    {
        using var source = new MemoryStream(
            ParentBacklinkPdf(figureParent: "5 0 R", formulaParent: "3 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("BrokenStructureParentBacklink", result.Issue?.Code);
        Assert.Equal<int?>(2, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);

        using var strictSource = new MemoryStream(
            ParentBacklinkPdf(figureParent: "5 0 R", formulaParent: "3 0 R"), writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strict = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strict.Code);
        Assert.Equal("PDF-055", strict.FeatureId);

        using var unsafeSource = new MemoryStream(
            ParentBacklinkPdf(rootParent: "true", formulaParent: "3 0 R", unsafeLaterElement: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(unsafeResult.Structure);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Null(unsafeResult.Issue?.ExpectedElementIndex);
        Assert.Null(unsafeResult.Issue?.ActualElementIndex);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("99 0 R", Skip = R1PausedStructureQuarantine.Reason)]
    public void DirectNullNonReferenceAndDanglingReferenceParentsUseFixedFinding(string parent)
    {
        using var source = new MemoryStream(ParentBacklinkPdf(figureParent: parent), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("BrokenStructureParentBacklink", result.Issue?.Code);
        Assert.Equal<int?>(1, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Fact]
    public void LaterGenericRefusalDiscardsAggregatedUnsupportedRoles()
    {
        using var source = new MemoryStream(MultipleUnsupportedRolePdf(malformedLaterIdTreeValue: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
    }

    [Fact]
    public void RoleDependentAttributeValidationUsesGenericRefusalAndDiscardsRoleFindings()
    {
        using var source = new MemoryStream(MultipleUnsupportedRolePdf(roleDependentAttributes: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.Equal("UnsupportedStructureProfile", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
    }

    [Fact]
    public async Task ValidButWrongPageParentTreeOwnerReportsFixedFindingAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: 7, structureMcid: 7, parentSlot: "6 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("PageParentTreeElementMismatch", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.PageIndex);
        Assert.Equal<int?>(7, result.Issue?.MarkedContentId);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("PageParentTreeElementMismatch", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.PageIndex, asyncResult.Issue?.PageIndex);
        Assert.Equal(result.Issue?.MarkedContentId, asyncResult.Issue?.MarkedContentId);

        using var asyncSource = new MemoryStream(SupportedPdf(contentMcid: 7, structureMcid: 7, parentSlot: "6 0 R"), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(7)]
    public async Task MissingPageParentTreeSlotReportsFixedLocation(int parentArrayLength)
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: 7, structureMcid: 7,
            parentSlot: parentArrayLength == 8 ? "null" : null, parentArrayLength: parentArrayLength), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("MissingPageParentTreeEntry", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.PageIndex);
        Assert.Equal<int?>(7, result.Issue?.MarkedContentId);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("MissingPageParentTreeEntry", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.PageIndex, asyncResult.Issue?.PageIndex);
        Assert.Equal(result.Issue?.MarkedContentId, asyncResult.Issue?.MarkedContentId);

        using var asyncSource = new MemoryStream(SupportedPdf(contentMcid: 7, structureMcid: 7,
            parentSlot: parentArrayLength == 8 ? "null" : null, parentArrayLength: parentArrayLength), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public void MissingPageParentTreeArrayKeepsGenericFinding()
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: null, structureMcid: 7, includeParentTree: false), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
    }

    [Fact]
    public async Task PageParentTreeSlotWithoutMcrReportsFixedLocationAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: null, includePageMcr: false), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("OrphanPageParentTreeEntry", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.PageIndex);
        Assert.Equal<int?>(0, result.Issue?.MarkedContentId);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("OrphanPageParentTreeEntry", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.PageIndex, asyncResult.Issue?.PageIndex);
        Assert.Equal(result.Issue?.MarkedContentId, asyncResult.Issue?.MarkedContentId);

        using var asyncSource = new MemoryStream(SupportedPdf(contentMcid: null, includePageMcr: false), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("99 0 R")]
    public void InvalidOrUnadmittedPageParentTreeOwnerRetainsGenericFinding(string parentSlot)
    {
        using var source = new MemoryStream(SupportedPdf(contentMcid: null, structureMcid: 7, parentSlot: parentSlot), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
    }

    [Fact]
    public async Task IdTreeEntryForDifferentAdmittedElementReportsSafeIndicesAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(IdTreePdf(firstTreeValue: "7 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("IdTreeElementMismatch", result.Issue?.Code);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Equal<int?>(1, result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("IdTreeElementMismatch", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.ExpectedElementIndex, asyncResult.Issue?.ExpectedElementIndex);
        Assert.Equal(result.Issue?.ActualElementIndex, asyncResult.Issue?.ActualElementIndex);

        using var asyncSource = new MemoryStream(IdTreePdf(firstTreeValue: "7 0 R"), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public async Task IdTreeInspectionAggregatesDeterministicFindingsButAcquisitionStillThrowsFirst()
    {
        byte[] pdf = IdTreePdf(firstTreeValue: "7 0 R", secondTreeValue: "6 0 R");
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var firstError = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", firstError.Code);
        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { "IdTreeElementMismatch", "IdTreeElementMismatch" },
            result.Issues.Select(issue => issue.Code));
        Assert.Same(result.Issues[0], result.Issue);
        Assert.Equal(new int?[] { 0, 1 }, result.Issues.Select(issue => issue.ExpectedElementIndex));
        Assert.Equal(new int?[] { 1, 0 }, result.Issues.Select(issue => issue.ActualElementIndex));
        Assert.Null(asyncResult.Structure);
        Assert.Equal(result.TotalIssueCount, asyncResult.TotalIssueCount);
        Assert.Equal(result.Issues.Select(issue => issue.Code), asyncResult.Issues.Select(issue => issue.Code));
        Assert.Throws<NotSupportedException>(() => ((IList<PdfStructureInspectionIssue>)result.Issues)
            .Add(result.Issue!));

        using var asyncSource = new MemoryStream(pdf, writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public void IdTreeIssueCapRetainsDeterministicPrefixAndExactTotal()
    {
        using var source = new MemoryStream(IdTreePdf(firstTreeValue: "7 0 R", secondTreeValue: "6 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.True(result.IsTruncated);
        Assert.Same(result.Issues[0], result.Issue);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
    }

    [Fact]
    public void UnsafeLaterIdTreeEntryDiscardsEarlierClassifiableFinding()
    {
        using var source = new MemoryStream(IdTreePdf(firstTreeValue: "7 0 R", secondTreeValue: "true"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Fact]
    public async Task ParentTreeInspectionAggregatesInKeyAndArrayOrderButAcquisitionStillThrowsFirst()
    {
        byte[] pdf = MultiMissingPageParentTreePdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var strictError = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", strictError.Code);
        Assert.Null(result.Structure);
        Assert.Equal(new[] { "MissingPageParentTreeEntry", "MissingPageParentTreeEntry" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal(2, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new int?[] { 0, 1 }, result.Issues.Select(issue => issue.MarkedContentId));
        Assert.Null(asyncResult.Structure);
        Assert.Equal(result.TotalIssueCount, asyncResult.TotalIssueCount);
        Assert.Equal(result.Issues.Select(issue => issue.Code), asyncResult.Issues.Select(issue => issue.Code));

        using var strictAsyncSource = new MemoryStream(pdf, writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsyncError = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictAsyncError.Code);
        Assert.Equal("PDF-055", strictAsyncError.FeatureId);
    }

    [Fact]
    public void ParentTreeNextKeyAboveEveryDomainKeyIsAccepted()
    {
        using var source = new MemoryStream(SupportedPdf(parentTreeNextKey: "1"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Empty(result.Issues);
        Assert.Equal(0, result.TotalIssueCount);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public async Task ParentTreeNextKeyAtOrBelowGreatestDomainKeyIsFixedFindingAndStrictAcquisitionRefuses(string nextKey)
    {
        byte[] pdf = SupportedPdf(parentTreeNextKey: nextKey, parentTreeDomainKey: 1);
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("ParentTreeNextKeyNotGreaterThanExistingKey", result.Issue?.Code);
        Assert.NotNull(result.Issue?.SourceOffset);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("ParentTreeNextKeyNotGreaterThanExistingKey", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.SourceOffset, asyncResult.Issue?.SourceOffset);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var strictAsyncSource = new MemoryStream(pdf, writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsyncError = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictAsyncError.Code);
        Assert.Equal("PDF-055", strictAsyncError.FeatureId);
    }

    [Fact]
    public void ParentTreeNextKeyFindingRespectsIssueCapAndParentTreeOrder()
    {
        using var source = new MemoryStream(MultiMissingPageParentTreePdf(nextKey: "0"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(result.Issues);
        Assert.Equal(3, result.TotalIssueCount);
        Assert.True(result.IsTruncated);
        Assert.Equal("MissingPageParentTreeEntry", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.MarkedContentId);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task ScalarParentTreeDomainValuesReportOnlyPageCoordinates()
    {
        byte[] pdf = InvalidParentTreeDomainValuesPdf();
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(5, result.TotalIssueCount);
        Assert.All(result.Issues, issue => Assert.Equal("InvalidParentTreeValue", issue.Code));
        Assert.Equal(new int?[] { 0, 1, 2, 3, 4 }, result.Issues.Select(issue => issue.PageIndex));
        Assert.All(result.Issues, issue =>
        {
            Assert.Null(issue.MarkedContentId);
            Assert.Null(issue.ExpectedElementIndex);
            Assert.Null(issue.ActualElementIndex);
            Assert.Null(issue.StreamIndex);
        });
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.PageIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.PageIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 2 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(5, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(new int?[] { 0, 1 }, capped.Issues.Select(issue => issue.PageIndex));

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var validSource = new MemoryStream(SupportedPdf(), writable: false);
        using var validDocument = PdfDocument.Open(validSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(validDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken).Structure);

        using var unsafeSource = new MemoryStream(
            InvalidParentTreeDomainValuesPdf(malformedLater: true), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Single(unsafeResult.Issues);
        Assert.Null(unsafeResult.Issue?.PageIndex);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task ScalarFormStreamParentTreeValueReportsOnlyStreamCoordinate()
    {
        using var source = new MemoryStream(InvalidParentTreeFormStreamValuePdf(), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("InvalidParentTreeValue", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.StreamIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Equal(result.Issue?.Code, asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.StreamIndex, asyncResult.Issue?.StreamIndex);
        using var strictSource = new MemoryStream(InvalidParentTreeFormStreamValuePdf(), writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("-1")]
    [InlineData("2147483648")]
    public async Task MalformedParentTreeNextKeyRetainsGenericFailClosedRefusal(string nextKey)
    {
        byte[] pdf = SupportedPdf(parentTreeNextKey: nextKey);
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Equal("MalformedStructure", asyncResult.Issue?.Code);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedInput", Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var strictAsyncSource = new MemoryStream(pdf, writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsyncError = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictAsyncError.Code);
    }

    [Fact]
    public void ParentTreeIssuesPrecedeIdTreeIssuesWhenBothAreAggregated()
    {
        using var source = new MemoryStream(MultiMissingPageParentTreePdf(includeIdTree: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4, result.TotalIssueCount);
        Assert.Equal(new[] {
            "MissingPageParentTreeEntry", "MissingPageParentTreeEntry",
            "IdTreeElementMismatch", "IdTreeElementMismatch"
        }, result.Issues.Select(issue => issue.Code));
        Assert.Equal(new int?[] { 0, 1, null, null }, result.Issues.Select(issue => issue.MarkedContentId));
        Assert.Equal(new int?[] { null, null, 1, 2 }, result.Issues.Select(issue => issue.ExpectedElementIndex));
        Assert.Equal(new int?[] { null, null, 2, 0 }, result.Issues.Select(issue => issue.ActualElementIndex));
    }

    [Fact]
    public void UnsafeLaterParentTreeEntryDiscardsEarlierFindingAndCapKeepsOrderedPrefix()
    {
        using var unsafeSource = new MemoryStream(ObjrPdf("true", pageParentTreeSlot: "6 0 R"), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Single(unsafeResult.Issues);
        Assert.Equal(1, unsafeResult.TotalIssueCount);

        using var cappedSource = new MemoryStream(MultiMissingPageParentTreePdf(), writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(capped.Issues);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal<int?>(0, capped.Issue?.MarkedContentId);
    }

    [Fact]
    public void StructureInspectionIssueCapMustBePositive()
    {
        using var source = new MemoryStream(PlainPdf(""), writable: false);

        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 0
        }, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task IdTreeValueToAdmittedPageReportsExpectedElementWithoutTargetIdentity()
    {
        using var source = new MemoryStream(IdTreePdf(firstTreeValue: "3 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("IdTreeValueNotElement", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("IdTreeValueNotElement", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.ExpectedElementIndex, asyncResult.Issue?.ExpectedElementIndex);

        using var asyncSource = new MemoryStream(IdTreePdf(firstTreeValue: "3 0 R"), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public async Task IdTreeKeyWithoutMatchingElementIdReportsOnlySafeTargetIndex()
    {
        using var source = new MemoryStream(IdTreePdf(firstTreeKey: "aardvark"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("IdTreeKeyWithoutElementId", result.Issue?.Code);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Equal<int?>(0, result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("IdTreeKeyWithoutElementId", asyncResult.Issue?.Code);
        Assert.Null(asyncResult.Issue?.ExpectedElementIndex);
        Assert.Equal(result.Issue?.ActualElementIndex, asyncResult.Issue?.ActualElementIndex);

        using var asyncSource = new MemoryStream(IdTreePdf(firstTreeKey: "aardvark"), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public void CorrectIdTreePairRemainsSupported()
    {
        using var source = new MemoryStream(StructureFixture("structure-idtree-valid-control.pdf"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Null(result.Issue);
    }

    [Fact]
    public async Task MissingIdTreeEntryReportsFirstUnmappedElementAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(IdTreePdf(omitSecondEntry: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("MissingIdTreeEntry", result.Issue?.Code);
        Assert.Equal<int?>(1, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("MissingIdTreeEntry", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.ExpectedElementIndex, asyncResult.Issue?.ExpectedElementIndex);

        using var asyncSource = new MemoryStream(IdTreePdf(omitSecondEntry: true), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public async Task AbsentIdTreeReportsEveryUniqueElementIdAndStrictAcquisitionRemainsMalformed()
    {
        byte[] pdf = IdTreePdf(omitIdTree: true);
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { ("MissingIdTreeEntry", (int?)0), ("MissingIdTreeEntry", (int?)1) },
            result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex)));
        Assert.Equal(result.TotalIssueCount, asyncResult.TotalIssueCount);

        var strictError = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictError.Code);
        using var asyncStrictSource = new MemoryStream(pdf, writable: false);
        using var asyncStrictDocument = PdfDocument.Open(asyncStrictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncStrictError = await Assert.ThrowsAsync<PdfException>(() => asyncStrictDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncStrictError.Code);
    }

    [Fact]
    public void AbsentIdTreeWithoutElementIdsRemainsValid()
    {
        using var source = new MemoryStream(IdTreePdf(omitIdTree: true, omitElementIds: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Empty(result.Issues);
        Assert.Equal(0, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task AbsentIdTreeReportsDuplicateIdAtFirstIndexAndHonorsIssueCap()
    {
        byte[] pdf = IdTreePdf(omitIdTree: true, duplicateElementId: true);
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, result.TotalIssueCount);
        Assert.Equal(new[]
        {
            ("DuplicateStructureIdentifier", (int?)0, (int?)1),
            ("MissingIdTreeEntry", (int?)0, (int?)null)
        }, result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)));

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource,
            new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Single(capped.Issues);
        Assert.Equal("DuplicateStructureIdentifier", capped.Issue?.Code);
    }

    [Theory]
    [InlineData("over-count")]
    [InlineData("malformed-key")]
    public void IdTreeCountAndMalformedKeyKeepGenericFinding(string defect)
    {
        var pdf = defect switch
        {
            "over-count" => IdTreePdf(extraTreeEntry: true),
            "malformed-key" => IdTreePdf(malformedFirstKey: true),
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task DuplicateElementIdentifiersReportFirstAndRepeatedElementIndicesButAcquisitionRemainsStrict()
    {
        using var source = new MemoryStream(StructureFixture("structure-duplicate-element-id.pdf"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("DuplicateStructureIdentifier", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Equal<int?>(1, result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.ExpectedElementIndex, issue.ActualElementIndex)));

        var syncError = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", syncError.Code);
        using var asyncSource = new MemoryStream(StructureFixture("structure-duplicate-element-id.pdf"), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
    }

    [Fact]
    public async Task DuplicateIdTreeKeysReportSafeTargetIndicesAndRespectIssueCap()
    {
        byte[] pdf = StructureFixture("structure-duplicate-idtree-key.pdf");
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.Equal(new[] { "DuplicateStructureIdentifier", "MissingIdTreeEntry" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal<int?>(0, result.Issues[0].ExpectedElementIndex);
        Assert.Equal<int?>(0, result.Issues[0].ActualElementIndex);
        Assert.Equal<int?>(1, result.Issues[1].ExpectedElementIndex);
        Assert.Null(result.Issues[0].PageIndex);
        Assert.Null(result.Issues[0].MarkedContentId);
        Assert.Equal(result.Issues.Select(issue => issue.Code), asyncResult.Issues.Select(issue => issue.Code));

        var strictError = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictError.Code);
        using var asyncStrictSource = new MemoryStream(pdf, writable: false);
        using var asyncStrictDocument = PdfDocument.Open(asyncStrictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncStrictError = await Assert.ThrowsAsync<PdfException>(() => asyncStrictDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncStrictError.Code);

        using var cappedSource = new MemoryStream(pdf, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal("DuplicateStructureIdentifier", capped.Issue?.Code);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void DuplicateElementAndTreeIdentifiersAreReportedIndependentlyAndLaterUnsafeDuplicateDiscardsFindings()
    {
        using var source = new MemoryStream(StructureFixture("structure-duplicate-identifiers.pdf"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "DuplicateStructureIdentifier", "DuplicateStructureIdentifier" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal<int?>(0, result.Issues[0].ExpectedElementIndex);
        Assert.Equal<int?>(1, result.Issues[0].ActualElementIndex);
        Assert.Equal<int?>(0, result.Issues[1].ExpectedElementIndex);
        Assert.Equal<int?>(0, result.Issues[1].ActualElementIndex);

        using var unsafeSource = new MemoryStream(StructureFixture("structure-duplicate-idtree-key-unsafe.pdf"), writable: false);
        using var unsafeDocument = PdfDocument.Open(unsafeSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var unsafeResult = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MalformedStructure", unsafeResult.Issue?.Code);
        Assert.Equal(1, unsafeResult.TotalIssueCount);
        Assert.Null(unsafeResult.Issue?.ExpectedElementIndex);
        Assert.Null(unsafeResult.Issue?.ActualElementIndex);
    }

    [Fact]
    public void RepeatedIdTreeKeyWithDifferentAdmittedTargetsRemainsGeneric()
    {
        using var source = new MemoryStream(StructureFixture("structure-duplicate-idtree-key-inconsistent.pdf"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Theory]
    [InlineData("unmatched-key")]
    [InlineData("wrong-owner")]
    [InlineData("invalid-reference")]
    public void IncompleteIdTreeWithInvalidExistingPairRemainsGeneric(string defect)
    {
        var pdf = defect switch
        {
            "unmatched-key" => IdTreePdf(firstTreeKey: "aardvark", omitSecondEntry: true),
            "wrong-owner" => IdTreePdf(firstTreeValue: "7 0 R", omitSecondEntry: true),
            "invalid-reference" => IdTreePdf(firstTreeValue: "true", omitSecondEntry: true),
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Fact]
    public async Task ObjrScalarWithWrongAdmittedOwnerReportsSafeIndicesAndAcquisitionStillThrows()
    {
        using var source = new MemoryStream(ObjrPdf("7 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("ObjrParentTreeElementMismatch", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Equal<int?>(1, result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("ObjrParentTreeElementMismatch", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.ExpectedElementIndex, asyncResult.Issue?.ExpectedElementIndex);
        Assert.Equal(result.Issue?.ActualElementIndex, asyncResult.Issue?.ActualElementIndex);

        using var asyncSource = new MemoryStream(ObjrPdf("7 0 R"), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public void CorrectObjrScalarOwnerRemainsSupported()
    {
        using var source = new MemoryStream(ObjrPdf("6 0 R"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Null(result.Issue);
    }

    [Fact]
    public async Task MissingObjrScalarReportsExpectedOwnerAfterParentTreeTraversal()
    {
        using var source = new MemoryStream(ObjrPdf("6 0 R", omitParentTreeEntry: true), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var original = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("MalformedInput", original.Code);
        Assert.Equal("PDF-055", original.FeatureId);
        Assert.Null(result.Structure);
        Assert.Equal("MissingObjrParentTreeEntry", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Equal(original.SourceOffset, result.Issue?.SourceOffset);
        Assert.Null(asyncResult.Structure);
        Assert.Equal("MissingObjrParentTreeEntry", asyncResult.Issue?.Code);
        Assert.Equal(result.Issue?.ExpectedElementIndex, asyncResult.Issue?.ExpectedElementIndex);
        Assert.Null(asyncResult.Issue?.ActualElementIndex);

        using var asyncSource = new MemoryStream(ObjrPdf("6 0 R", omitParentTreeEntry: true), writable: false);
        using var asyncDocument = PdfDocument.Open(asyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var asyncError = await Assert.ThrowsAsync<PdfException>(() => asyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", asyncError.Code);
        Assert.Equal("PDF-055", asyncError.FeatureId);
    }

    [Fact]
    public void MissingObjrParentTreeRootRemainsGeneric()
    {
        using var source = new MemoryStream(ObjrPdf("6 0 R", includeParentTreeRoot: false), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("99 0 R")]
    public void InvalidObjrScalarOwnerRemainsGeneric(string scalar)
    {
        using var source = new MemoryStream(ObjrPdf(scalar), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
    }

    [Theory]
    [InlineData("true", "alpha")]
    [InlineData("99 0 R", "alpha")]
    [InlineData("true", "aardvark")]
    [InlineData("99 0 R", "aardvark")]
    public void NonReferenceOrUnadmittedIdTreeValueRetainsGenericFinding(string firstTreeValue, string firstTreeKey)
    {
        using var source = new MemoryStream(IdTreePdf(firstTreeValue, firstTreeKey: firstTreeKey), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Theory]
    [InlineData("<< /UserProperties true >>", "UnsupportedStructureProfile")]
    [InlineData("true", "MalformedStructure")]
    public async Task AsyncInspectionMatchesTheSynchronousRefusal(string markInfo, string issueCode)
    {
        using var source = new MemoryStream(PlainPdf("/MarkInfo " + markInfo), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(issueCode, result.Issue?.Code);
    }

    [Fact]
    public async Task AsyncInspectionPreservesSupportedAndAbsentStates()
    {
        using var supportedSource = new MemoryStream(SupportedPdf(), writable: false);
        using var supportedDocument = PdfDocument.Open(supportedSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var supported = await supportedDocument.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(supported.Structure);
        Assert.Null(supported.Issue);

        using var absentSource = new MemoryStream(PlainPdf(""), writable: false);
        using var absentDocument = PdfDocument.Open(absentSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var absent = await absentDocument.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(absent.Structure);
        Assert.Null(absent.Issue);
    }

    [Fact]
    public void ResourceLimitCancellationDisposalAndExistingThrowingApiRemainUnchanged()
    {
        using var limitedSource = new MemoryStream(SupportedPdf(), writable: false);
        using var limited = PdfDocument.Open(limitedSource, new PdfOpenOptions { LeaveOpen = true, MaxStructureElements = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var limit = Assert.Throws<PdfException>(() => limited.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", limit.Code);
        Assert.Equal("PDF-080", limit.FeatureId);

        using var unsupportedSource = new MemoryStream(PlainPdf("/MarkInfo << /UserProperties true >>"), writable: false);
        using var unsupported = PdfDocument.Open(unsupportedSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("UnsupportedStructureProfile", unsupported.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken).Issue?.Code);
        Assert.Equal("UnsupportedFeature", Assert.Throws<PdfException>(() => unsupported.GetStructure(cancellationToken: TestContext.Current.CancellationToken)).Code);

        using var canceledSource = new MemoryStream(PlainPdf(""), writable: false);
        using var canceled = PdfDocument.Open(canceledSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var canceledError = Assert.Throws<OperationCanceledException>(() => canceled.ValidateStructure(cancellation.Token));
        Assert.Equal(cancellation.Token, canceledError.CancellationToken);

        var disposedSource = new MemoryStream(PlainPdf(""), writable: false);
        var disposed = PdfDocument.Open(disposedSource, cancellationToken: TestContext.Current.CancellationToken);
        disposed.Dispose();
        Assert.Throws<ObjectDisposedException>(() => disposed.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken));
    }

    private static byte[] PlainPdf(string catalogEntries)
        => WritePdf([
            "<< /Type /Catalog /Pages 2 0 R " + catalogEntries + " >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>"
        ]);

    private static byte[] SupportedPdf(int? contentMcid = 0, int structureMcid = 0, string? parentSlot = null,
        int? parentArrayLength = null, bool includeParentTree = true, bool includePageMcr = true,
        string parentTreeNextKey = "1", int parentTreeDomainKey = 0)
    {
        string content = contentMcid is int witnessedMcid
            ? "/Figure <</MCID " + witnessedMcid.ToString(CultureInfo.InvariantCulture)
                + ">> BDC 10 10 m 30 10 l 20 30 l h f EMC\n"
            : string.Empty;
        string parentArray = parentArrayLength is int length
            ? string.Join(" ", Enumerable.Repeat("null", length))
            : string.Join(" ", Enumerable.Repeat("null", structureMcid).Append(parentSlot ?? "7 0 R"));
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents "
                + parentTreeDomainKey.ToString(CultureInfo.InvariantCulture) + " >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] " + (includeParentTree ? "/ParentTree 8 0 R " : string.Empty)
                + "/ParentTreeNextKey " + parentTreeNextKey + " >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K 7 0 R >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R " + (includePageMcr
                ? "/Pg 3 0 R /K " + structureMcid.ToString(CultureInfo.InvariantCulture)
                : string.Empty) + " >>",
            "<< /Nums [" + parentTreeDomainKey.ToString(CultureInfo.InvariantCulture) + " [" + parentArray + "]] >>"
        ]);
    }

    private static byte[] PageAndFormContentFindingsPdf(bool malformedLaterPageMarker = false)
    {
        string pageContent = "/P <</MCID 7>> BDC 10 10 m 20 20 l S EMC\n"
            + (malformedLaterPageMarker ? "/P <</MCID (bad)>> BDC EMC\n" : string.Empty)
            + "/F Do\n";
        const string formContent = "/P <</MCID 4>> BDC 10 10 m 20 20 l S EMC\n";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Resources << /XObject << /F 5 0 R >> >> /Contents 4 0 R >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 19 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream",
            "<< /Type /StructTreeRoot /K 7 0 R /ParentTree 10 0 R /ParentTreeNextKey 20 >>",
            "<< /Type /StructElem /S /Document /P 6 0 R /K [8 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K << /Type /MCR /MCID 8 >> >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K << /Type /MCR /Stm 5 0 R /MCID 3 >> >>",
            "<< /Nums [0 [null null null null null null null null 8 0 R] 19 [null null null 9 0 R]] >>"
        ]);
    }

    private static byte[] DuplicateObservedContentPdf(bool duplicatePage = true, bool duplicateForm = true,
        bool malformedLaterPageMarker = false)
    {
        const string pageMarker = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string formMarker = "/Figure <</MCID 0>> BDC 30 30 m 40 40 l S EMC\n";
        string pageContent = pageMarker + (duplicatePage ? pageMarker : string.Empty) + "/F Do\n"
            + (malformedLaterPageMarker ? "/Figure <</MCID (bad)>> BDC EMC\n" : string.Empty);
        string formContent = formMarker + (duplicateForm ? formMarker : string.Empty);
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Resources << /XObject << /F 5 0 R >> >> /Contents 4 0 R >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 19 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream",
            "<< /Type /StructTreeRoot /K 7 0 R /ParentTree 10 0 R /ParentTreeNextKey 20 >>",
            "<< /Type /StructElem /S /Document /P 6 0 R /K [8 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K << /Type /MCR /MCID 0 >> >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K << /Type /MCR /Stm 5 0 R /MCID 0 >> >>",
            "<< /Nums [0 [8 0 R] 19 [9 0 R]] >>"
        ]);
    }

    private static byte[] DuplicateSameOwnerMcrPdf(bool duplicatePage = true, bool duplicateForm = true,
        bool malformedLaterPageMarker = false)
    {
        const string pageMarker = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string formMarker = "/Figure <</MCID 0>> BDC 30 30 m 40 40 l S EMC\n";
        string pageContent = pageMarker + "/F Do\n"
            + (malformedLaterPageMarker ? "/Figure <</MCID (bad)>> BDC EMC\n" : string.Empty);
        string formContent = formMarker;
        string pageMcr = "<< /Type /MCR /Pg 3 0 R /MCID 0 >>";
        string formMcr = "<< /Type /MCR /Pg 3 0 R /Stm 5 0 R /MCID 0 >>";
        string kids = "[" + pageMcr + (duplicatePage ? " " + pageMcr : string.Empty)
            + " " + formMcr + (duplicateForm ? " " + formMcr : string.Empty) + "]";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Resources << /XObject << /F 5 0 R >> >> /Contents 4 0 R >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 19 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream",
            "<< /Type /StructTreeRoot /K 7 0 R /ParentTree 9 0 R /ParentTreeNextKey 20 >>",
            "<< /Type /StructElem /S /Document /P 6 0 R /K 8 0 R >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K " + kids + " >>",
            "<< /Nums [0 [8 0 R] 19 [8 0 R]] >>"
        ]);
    }

    private static byte[] CrossOwnerDuplicateMcrPdf(bool malformedLaterPageMarker = false)
    {
        string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n/F Do\n"
            + (malformedLaterPageMarker ? "/Figure <</MCID (bad)>> BDC EMC\n" : string.Empty);
        const string formContent = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string pageMcr = "<< /Type /MCR /Pg 3 0 R /MCID 0 >>";
        const string formMcr = "<< /Type /MCR /Pg 3 0 R /Stm 10 0 R /MCID 0 >>";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /XObject << /F 10 0 R >> >> /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 20 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K [" + pageMcr + " " + formMcr + "] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K [" + pageMcr + " " + formMcr + "] >>",
            "<< /Nums [0 [7 0 R] 19 [7 0 R]] >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 19 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream"
        ]);
    }

    private static byte[] InvalidStructureChildValuePdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string invalidChildren = "true (private) /PrivateName 9 0 R 10 0 R 11 0 R";
        string rootChildren = "[" + invalidChildren + " 6 0 R]";
        string elementChildren = "[" + invalidChildren + " 7 0 R" + (malformedLater ? " << /Type /Other >>" : string.Empty) + "]";
        return WritePdf([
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
        ]);
    }

    private static byte[] DirectNullStructureChildPdf(string? rootNullChild = "null",
        string? elementNullChild = "null", bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string rootChildren = rootNullChild is null ? "6 0 R" : rootNullChild + " 6 0 R";
        string elementChildren = (elementNullChild is null ? string.Empty : elementNullChild + " ")
            + "0" + (malformedLater ? " << /Type /MCR /MCID true >>" : string.Empty);
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [" + rootChildren + "] /ParentTree 8 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [" + elementChildren + "] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R]] >>",
            "null"
        ]);
    }

    private static byte[] UnsupportedTypedStructureChildPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        const string directUnsupported = "<< /Type /VendorGroup /Private (private) >>";
        string figureChildren = malformedLater
            ? "[0 << /Type /MCR /MCID true >>]"
            : "0";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [" + directUnsupported + " 9 0 R 6 0 R] /ParentTree 8 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [" + directUnsupported + " 9 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K " + figureChildren + " >>",
            "<< /Nums [0 [7 0 R]] >>",
            "<< /Type /VendorGroup /Private (private) >>"
        ]);
    }

    private static byte[] InvalidMcrMcidPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 7>> BDC 10 10 m 20 20 l S EMC\n";
        string last = malformedLater
            ? "<< /Type /MCR /MCID 7 /Pg 99 0 R >>"
            : "<< /Type /MCR /MCID 7 >>";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 7 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K [<< /Type /MCR >> << /Type /MCR /MCID null >> << /Type /MCR /MCID true >> << /Type /MCR /MCID -1 >> << /Type /MCR /MCID 1.5 >> << /Type /MCR /MCID 2147483648 >> " + last + "] >>",
            "<< /Nums [0 [6 0 R]] >>"
        ]);
    }

    private static byte[] InvalidMcrAssociationFieldsPdf(bool malformedLater = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string last = malformedLater ? " << /Type /MCR /MCID 0 /Pg 99 0 R >>" : string.Empty;
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 7 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K [<< /Type /MCR /MCID 0 /Pg true >> << /Type /MCR /MCID 1 /Stm null >> << /Type /MCR /MCID 1 /Stm true >> << /Type /MCR /MCID 0 >>" + last + "] >>",
            "<< /Nums [0 [6 0 R]] >>"
        ]);
    }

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
        return WritePdf(objects.ToArray());
    }

    private static byte[] InvalidParentTreeFormStreamValuePdf()
    {
        const string pageContent = "q /Fm Do Q\n";
        const string formContent = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R /Resources << /XObject << /Fm 5 0 R >> >> >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 1 /Length "
                + formContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + formContent + "endstream",
            "<< /Type /StructTreeRoot /K [7 0 R] /ParentTree 8 0 R /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K << /Type /MCR /MCID 0 /Stm 5 0 R >> >>",
            "<< /Nums [0 [] 1 true] >>"
        ]);
    }

    private static byte[] RoleMapPdf(string defect)
    {
        string roleMap = defect switch {
            "terminal" => "/RoleMap << /VendorRole /UnknownTerminal >>",
            "cycle" => "/RoleMap << /CycleA /CycleB /CycleB /CycleA >>",
            "malformed" => "/RoleMap << /VendorRole true >>",
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
        string elementRole = defect == "cycle" ? "CycleA" : defect == "malformed" ? "Figure" : "VendorRole";
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 8 0 R /ParentTreeNextKey 1 " + roleMap + " >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K 7 0 R >>",
            "<< /Type /StructElem /S /" + elementRole + " /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R]] >>"
        ]);
    }

    private static byte[] MultipleUnsupportedRolePdf(bool malformedLaterIdTreeValue = false,
        bool roleDependentAttributes = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n"
            + "/Formula <</MCID 1>> BDC 30 30 m 40 40 l S EMC\n";
        string idTree = malformedLaterIdTreeValue ? "/IDTree << /Names [(alpha) true] >>" : string.Empty;
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /StructParents 0 >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 1 "
                + "/RoleMap << /VendorTerminal /UnknownTerminal /CycleA /CycleB /CycleB /CycleA >> " + idTree + " >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /VendorTerminal /P 6 0 R /Pg 3 0 R /K 0 "
                + (roleDependentAttributes ? "/A << /O /Layout /W 10 >> " : string.Empty) + ">>",
            "<< /Type /StructElem /S /CycleA /P 6 0 R /Pg 3 0 R /K 1 >>",
            "<< /Nums [0 [7 0 R 8 0 R]] >>"
        ]);
    }

    private static byte[] StructureFixture(string filename)
        => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I66", filename));

    private static byte[] IdTreePdf(string firstTreeValue = "6 0 R", string secondTreeValue = "7 0 R",
        string firstTreeKey = "alpha", bool omitSecondEntry = false,
        bool malformedFirstKey = false, bool extraTreeEntry = false, bool omitIdTree = false,
        bool omitElementIds = false, bool duplicateElementId = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        string firstKey = malformedFirstKey ? "1" : "(" + firstTreeKey + ")";
        string secondEntry = omitSecondEntry ? string.Empty : " (beta) " + secondTreeValue;
        string extraEntry = extraTreeEntry ? " (zeta) 7 0 R" : string.Empty;
        string firstElementId = omitElementIds ? string.Empty : "/ID (alpha) ";
        string secondElementId = omitElementIds ? string.Empty : duplicateElementId ? "/ID (alpha) " : "/ID (beta) ";
        string idTree = omitIdTree ? string.Empty : " /IDTree << /Names [ " + firstKey + " "
            + firstTreeValue + secondEntry + extraEntry + "] >>";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 8 0 R /ParentTreeNextKey 1" + idTree + " >>",
            "<< /Type /StructElem /S /Document " + firstElementId + "/P 5 0 R /K 7 0 R >>",
            "<< /Type /StructElem /S /Figure " + secondElementId + "/P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R]] >>"
        ]);
    }

    private static byte[] ObjrPdf(string parentTreeScalar, bool omitParentTreeEntry = false,
        bool includeParentTreeRoot = true, string pageParentTreeSlot = "7 0 R")
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 /Annots [9 0 R] >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] " + (includeParentTreeRoot ? "/ParentTree 8 0 R " : "") + "/ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R << /Type /OBJR /Pg 3 0 R /Obj 9 0 R >>] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [" + pageParentTreeSlot + "]" + (omitParentTreeEntry ? "" : " 1 " + parentTreeScalar) + "] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /StructParent 1 >>"
        ]);
    }

    private static byte[] MultiMissingPageParentTreePdf(bool includeIdTree = false, string nextKey = "1")
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 20 l S EMC\n"
            + "/Formula <</MCID 1>> BDC 30 30 m 40 40 l S EMC\n";
        string figureId = includeIdTree ? "/ID (alpha) " : string.Empty;
        string formulaId = includeIdTree ? "/ID (beta) " : string.Empty;
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 8 0 R /ParentTreeNextKey " + nextKey
                + (includeIdTree ? " /IDTree << /Names [(alpha) 9 0 R (beta) 6 0 R] >>" : "") + " >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Figure " + figureId + "/P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [null null]] >>",
            "<< /Type /StructElem /S /Formula " + formulaId + "/P 6 0 R /Pg 3 0 R /K 1 >>"
        ]);
    }

    private static byte[] ParentBacklinkPdf(bool valid = false, string? rootParent = "4 0 R",
        string? figureParent = "", string? formulaParent = "", bool unsafeLaterElement = false)
    {
        string rootBacklink = rootParent is null ? "" : "/P " + rootParent + " ";
        string? figureValue = valid ? "5 0 R" : figureParent != "" ? figureParent : "7 0 R";
        string? formulaValue = valid ? "5 0 R" : formulaParent != "" ? formulaParent : "6 0 R";
        string figureBacklink = figureParent is null ? "" : "/P " + figureValue + " ";
        string formulaBacklink = formulaParent is null ? "" : "/P " + formulaValue + " ";
        string formula = unsafeLaterElement
            ? "<< /Type /StructElem /S true /P 6 0 R >>"
            : "<< /Type /StructElem /S /Formula " + formulaBacklink + ">>";
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            "<< /Type /StructElem /S /Document " + rootBacklink + "/K [6 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /Figure " + figureBacklink + ">>",
            formula
        ]);
    }

    private static byte[] WritePdf(string[] objects)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++)
        {
            offsets[index + 1] = text.Length;
            text.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }
        var start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
