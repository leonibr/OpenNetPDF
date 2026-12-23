using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureElementHandleResolutionTests
{
    [Fact]
    public void ResolvesEveryExactCurrentElementAndRejectsStaleAndForeignIdentities()
    {
        using var builder = CreateTaggedBuilder();
        var snapshot = builder.GetStructure()!;
        var elements = Elements(snapshot);

        Assert.Equal(new[] { 0, 1, 2 }, elements.Select(element => element.Index));
        foreach (var element in elements)
            Assert.NotNull(builder.GetStructureElementHandle(snapshot, element));

        var figure = elements.Single(element => element.Role == "Figure");
        var figureHandle = builder.GetStructureElementHandle(snapshot, figure);
        builder.SetStructureElementAlternateDescription(figureHandle, "A fixed triangular marker.");
        Assert.Throws<ArgumentException>(() => builder.GetStructureElementHandle(snapshot, figure));

        var current = builder.GetStructure()!;
        var currentFigure = Elements(current).Single(element => element.Role == "Figure");
        Assert.Equal("A fixed triangular marker.", currentFigure.AlternateDescription);
        Assert.Same(current, builder.GetStructure());
    }

    [Fact]
    public void RejectsForeignSnapshotAndElementWithoutChangingTheCurrentSnapshot()
    {
        using var builder = CreateTaggedBuilder();
        using var foreignBuilder = CreateTaggedBuilder();
        var current = builder.GetStructure()!;
        var foreign = foreignBuilder.GetStructure()!;
        var currentFigure = Elements(current).Single(element => element.Role == "Figure");
        var foreignFigure = Elements(foreign).Single(element => element.Role == "Figure");

        var foreignSnapshot = Assert.Throws<ArgumentException>(
            () => builder.GetStructureElementHandle(foreign, foreignFigure));
        Assert.Equal("snapshot", foreignSnapshot.ParamName);
        var foreignElement = Assert.Throws<ArgumentException>(
            () => builder.GetStructureElementHandle(current, foreignFigure));
        Assert.Equal("element", foreignElement.ParamName);

        using var emptyBuilder = PdfDocumentBuilder.Create();
        var unownedSnapshot = Assert.Throws<ArgumentException>(
            () => emptyBuilder.GetStructureElementHandle(current, currentFigure));
        Assert.Equal("snapshot", unownedSnapshot.ParamName);

        Assert.Same(current, builder.GetStructure());
        Assert.Throws<ArgumentNullException>(() => builder.GetStructureElementHandle(null!, currentFigure));
        Assert.Throws<ArgumentNullException>(() => builder.GetStructureElementHandle(current, null!));
        Assert.Same(current, builder.GetStructure());
    }

    [Theory]
    [InlineData(PdfStructureImportMode.RequireClosedComponents)]
    [InlineData(PdfStructureImportMode.ProjectSelectedPages)]
    public void ImportedElementsCanBeEditedAndReacquiredAfterEveryMutation(PdfStructureImportMode importMode)
    {
        using var sourceBytes = CreateTaggedSource();
        using var source = PdfDocument.Open(sourceBytes, new PdfOpenOptions { LeaveOpen = true });
        var sourceSnapshot = source.GetStructure()!;
        var sourceFigure = Elements(sourceSnapshot).Single(element => element.Role == "Figure");
        using var builder = PdfDocumentBuilder.Create();
        builder.ImportPages(source, [0], new PdfImportOptions {
            Structure = importMode,
            MaxPagesPerImport = 1
        });

        var before = builder.GetStructure()!;
        var importedElements = Elements(before);
        Assert.Equal(3, importedElements.Length);
        Assert.All(importedElements, element => Assert.NotNull(builder.GetStructureElementHandle(before, element)));
        var sourceSnapshotError = Assert.Throws<ArgumentException>(
            () => builder.GetStructureElementHandle(sourceSnapshot, sourceFigure));
        Assert.Equal("snapshot", sourceSnapshotError.ParamName);
        var sourceElementError = Assert.Throws<ArgumentException>(
            () => builder.GetStructureElementHandle(before, sourceFigure));
        Assert.Equal("element", sourceElementError.ParamName);
        Assert.NotEmpty(before.ValidateSemantics().Issues);

        builder.SetStructureDocumentLanguage("en-GB");
        var current = builder.GetStructure()!;
        var document = Elements(current).Single(element => element.Role == "Document");
        builder.SetStructureElementLanguage(builder.GetStructureElementHandle(current, document), "en-GB");

        current = builder.GetStructure()!;
        var figure = Elements(current).Single(element => element.Role == "Figure");
        builder.SetStructureElementAlternateDescription(
            builder.GetStructureElementHandle(current, figure), "A fixed triangular marker.");

        current = builder.GetStructure()!;
        var formula = Elements(current).Single(element => element.Role == "Formula");
        builder.SetStructureElementActualText(builder.GetStructureElementHandle(current, formula), "+");

        var after = builder.GetStructure()!;
        Assert.Equal("en-GB", after.DocumentLanguage);
        Assert.Equal("en-GB", Elements(after).Single(element => element.Role == "Document").Language);
        Assert.Equal("A fixed triangular marker.", Elements(after).Single(element => element.Role == "Figure").AlternateDescription);
        Assert.Equal("+", Elements(after).Single(element => element.Role == "Formula").ActualText);
        Assert.Empty(after.ValidateSemantics().Issues);
    }

    [Fact]
    public void RejectsOldElementAgainstCurrentSnapshotAndPreservesSnapshotOnLookupFailure()
    {
        using var builder = CreateTaggedBuilder();
        var oldSnapshot = builder.GetStructure()!;
        var oldFigure = Elements(oldSnapshot).Single(element => element.Role == "Figure");
        builder.SetStructureDocumentLanguage("en-GB");
        var current = builder.GetStructure()!;

        var staleSnapshot = Assert.Throws<ArgumentException>(
            () => builder.GetStructureElementHandle(oldSnapshot, oldFigure));
        Assert.Equal("snapshot", staleSnapshot.ParamName);
        var staleElement = Assert.Throws<ArgumentException>(
            () => builder.GetStructureElementHandle(current, oldFigure));
        Assert.Equal("element", staleElement.ParamName);
        Assert.Same(current, builder.GetStructure());
    }

    [Fact]
    public void HonorsCancellationAndLifetimeBudgetBeforePublishingAHandle()
    {
        using var builder = CreateSingleElementBuilder(new PdfBuildOptions { MaxLifetimeWork = 1024 });
        var snapshot = builder.GetStructure()!;
        var element = snapshot.RootElements.Single();

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelled = Assert.Throws<OperationCanceledException>(() =>
            builder.GetStructureElementHandle(snapshot, element, cancellation.Token));
        Assert.Equal(cancellation.Token, cancelled.CancellationToken);
        Assert.Same(snapshot, builder.GetStructure());

        bool lifetimeExhausted = false;
        while (!lifetimeExhausted)
        {
            try { _ = builder.GetStructure(); }
            catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.LimitName == "MaxLifetimeWork")
            { lifetimeExhausted = true; }
        }

        var exhausted = Assert.Throws<PdfException>(() => builder.GetStructureElementHandle(snapshot, element));
        Assert.Equal("ResourceLimitExceeded", exhausted.Code);
        Assert.Equal("MaxLifetimeWork", exhausted.LimitName);
    }

    private static PdfDocumentBuilder CreateTaggedBuilder()
    {
        var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" });
        var figure = builder.AddStructureElement(new("Figure") { AlternateDescription = "A triangle." }, document);
        var formula = builder.AddStructureElement(new("Formula"), document);
        page.BeginStructure(figure);
        page.MoveTo(10, 10); page.LineTo(30, 10); page.LineTo(20, 30); page.ClosePath(); page.Fill(PdfFillRule.Nonzero); page.EndStructure();
        page.BeginStructure(formula);
        page.MoveTo(50, 20); page.LineTo(70, 20); page.Stroke(); page.MoveTo(60, 10); page.LineTo(60, 30); page.Stroke(); page.EndStructure();
        return builder;
    }

    private static PdfDocumentBuilder CreateSingleElementBuilder(PdfBuildOptions options)
    {
        var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(10, 10));
        builder.AddStructureElement(new("Document") { Language = "en" });
        return builder;
    }

    private static MemoryStream CreateTaggedSource()
    {
        using var builder = CreateTaggedBuilder();
        var output = new MemoryStream();
        builder.Save(output);
        output.Position = 0;
        return output;
    }

    private static PdfStructureElementInfo[] Elements(PdfStructure snapshot)
    {
        var pending = new Stack<PdfStructureElementInfo>(snapshot.RootElements.Reverse());
        var result = new List<PdfStructureElementInfo>();
        while (pending.TryPop(out var element))
        {
            result.Add(element);
            foreach (var child in element.Children.OfType<PdfStructureElementInfo>().Reverse())
                pending.Push(child);
        }
        return result.ToArray();
    }
}
