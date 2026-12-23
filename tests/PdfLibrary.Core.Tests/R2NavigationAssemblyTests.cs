using System.Globalization;
using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R2NavigationAssemblyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly byte[] Packet = Encoding.UTF8.GetBytes("<?xpacket begin=''?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description xmlns:am='urn:am:navigation' am:value='Independent packet'/></rdf:RDF></x:xmpmeta><?xpacket end='w'?>");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeLinkArtworkAndActivationGeometrySurviveRepeatedScalingAndPageEdits(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        PdfPageAnnotations original;
        using (var input = new MemoryStream(NativeLinks(), false))
        {
            await using var source = await Open(input, asynchronous);
            original = asynchronous ? await source.GetAnnotationsAsync(0, Token) : source.GetAnnotations(0, Token);
            await Import(builder, source, [0, 1], "A/", asynchronous);
        }
        AssertNative(original, 1);
        var beforeNonuniform = await Save(builder, asynchronous);
        var nonuniform = Assert.Throws<PdfException>(() => builder.ResizePage(0, new(400, 150), PdfPageResizeMode.ScaleContent, Token));
        Assert.Equal("UnsupportedFeature", nonuniform.Code); Assert.Equal("PDF-043", nonuniform.FeatureId);
        Assert.Equal("ResizePage", nonuniform.Operation); Assert.Null(nonuniform.LimitName);
        Assert.Equal("I45-link-nonuniform-border-scaling", nonuniform.Data["PdfLibrary.UnsupportedBoundary"]);
        Assert.Equal(beforeNonuniform, await Save(builder, asynchronous));
        AssertNative(builder.GetAnnotations(0, Token), 1);
        builder.ResizePage(0, new(400, 600), PdfPageResizeMode.ScaleContent, Token);
        AssertNative(builder.GetAnnotations(0, Token), 2);
        AssertNative(await ReadAnnotations(await Save(builder, asynchronous), 0, asynchronous), 2);
        Assert.Equal(new PdfDestination(0, PdfDestinationKind.Xyz, Left: 40, Top: 200, Zoom: 0),
            Assert.Single(builder.GetNavigation(Token).NamedDestinations).Destination);
        builder.ResizePage(0, new(200, 300), PdfPageResizeMode.ScaleContent, Token);
        builder.SetPageRotation(0, 90, Token);
        builder.SetPageCropBox(0, new(5, 10, 190, 280), Token);
        builder.ReorderPages([1, 0], Token);
        builder.RemovePage(0, cancellationToken: Token);
        AssertNative(builder.GetAnnotations(0, Token), 1);
        var saved = await Save(builder, asynchronous);
        Assert.Equal(saved, await Save(builder, asynchronous));
        AssertNative(await ReadAnnotations(saved, 0, asynchronous), 1);
        var navigation = await ReadNavigation(saved, asynchronous);
        Assert.Equal(new PdfDestination(0, PdfDestinationKind.Xyz, Left: 20, Top: 100, Zoom: 0),
            Assert.Single(navigation.NamedDestinations).Destination);
        AssertNative(original, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedImportsKeepOccurrenceSelfLinksAndExplicitNamespacesAfterSourcesClose(bool asynchronous)
    {
        var bytes = await Source(false, asynchronous);
        using var builder = PdfDocumentBuilder.Create();
        PdfNavigationImportReport a;
        PdfNavigationImportReport b;
        PdfNavigation detached;
        using (var input = new MemoryStream(bytes, false))
        {
            await using var source = await Open(input, asynchronous);
            detached = asynchronous ? await source.GetNavigationAsync(Token) : source.GetNavigation(Token);
            a = await Import(builder, source, [1, 0, 1], "A/", asynchronous);
            b = await Import(builder, source, [0, 1], "B/", asynchronous);
        }
        Assert.Equal(new[] { new PdfNavigationPageMapping(1, 0, 0), new(0, 0, 1), new(1, 1, 2) }, a.PageMappings);
        Assert.Equal(new[] { new PdfNavigationPageMapping(0, 0, 3), new(1, 0, 4) }, b.PageMappings);
        Assert.Equal(new[] { new PdfNavigationNameMapping("alpha", "A/alpha"), new("beta", "A/beta") }, a.NameMappings);
        Assert.Equal(new[] { new PdfNavigationNameMapping("alpha", "B/alpha"), new("beta", "B/beta") }, b.NameMappings);
        Assert.Empty(a.Changes); Assert.Empty(b.Changes);
        AssertOccurrences(builder.GetNavigation(Token), [0, 1, 2, 3, 4], [1, 0, 1, 4, 3]);
        Assert.Equal(new PdfNamedDestinationTarget("A/beta"), Page(builder.GetNavigation(Token), 1).Links[1].Target);
        Assert.Equal(new PdfNamedDestinationTarget("B/beta"), Page(builder.GetNavigation(Token), 3).Links[1].Target);
        Assert.Equal(new[] { "ii", "i", "ii", "i", "ii" }, builder.GetNavigation(Token).PageLabels.Select(label => label.Text));
        builder.ReorderPages([4, 2, 3, 1, 0], Token);
        builder.SetPageRotation(3, 270, Token);
        builder.SetPageCropBox(3, new(10, 20, 190, 280), Token);
        builder.ResizePage(3, new(100, 150), PdfPageResizeMode.ScaleContent, Token);
        var nav = builder.GetNavigation(Token);
        AssertOccurrences(nav, [0, 1, 2, 3, 4], [2, 3, 0, 4, 3]);
        Assert.Equal(new PdfPageBox(5, 10, 55, 30), Page(nav, 3).Links[0].Rectangle);
        Assert.Equal(new PdfDestination(3, PdfDestinationKind.Xyz, Left: 10, Top: 50, Zoom: 0),
            Assert.Single(nav.NamedDestinations, name => name.Name == "A/alpha").Destination);
        var output = await Save(builder, asynchronous);
        Assert.Equal(output, await Save(builder, asynchronous));
        var reopened = await ReadNavigation(output, asynchronous);
        AssertOccurrences(reopened, [0, 1, 2, 3, 4], [2, 3, 0, 4, 3]);
        Assert.Equal(new PdfNamedDestinationTarget("A/beta"), Page(reopened, 3).Links[1].Target);
        Assert.Equal(new PdfNamedDestinationTarget("B/beta"), Page(reopened, 2).Links[1].Target);
        Assert.Equal(new[] { "ii", "ii", "i", "i", "ii" }, reopened.PageLabels.Select(label => label.Text));
        Assert.Equal(new PdfNamedDestinationTarget("A/alpha"), reopened.Bookmarks[0].Target);
        Assert.Equal(new PdfNamedDestinationTarget("B/alpha"), reopened.Bookmarks[1].Target);
        Assert.Equal(new[] { "B/alpha", "B/beta", "A/alpha", "A/beta" }.Order(), reopened.NamedDestinations.Select(name => name.Name).Order());
        Assert.Equal(new[] { "alpha", "beta" }, detached.NamedDestinations.Select(name => name.Name));
        Assert.Equal(new PdfPageBox(10, 20, 110, 60), Page(detached, 0).Links[0].Rectangle);
        Assert.Equal(new PdfNavigationPageMapping(1, 0, 0), a.PageMappings[0]);
        Assert.False(a.PageMappings is PdfNavigationPageMapping[]);
        Assert.False(a.NameMappings is PdfNavigationNameMapping[]);
        Assert.False(a.Changes is PdfNavigationChange[]);
        Assert.Null(await ReadXmp(output, asynchronous));
        using (var outputInput = new MemoryStream(output, false))
        {
            await using var reader = await Open(outputInput, asynchronous);
            Assert.Null(reader.GetDocumentInfo(Token));
        }
        builder.Dispose();
        Assert.Equal(new PdfNavigationPageMapping(1, 1, 2), a.PageMappings[2]);
        Assert.Equal(new PdfNavigationNameMapping("beta", "B/beta"), b.NameMappings[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvisibleAuthoredLinksAllowIndependentAxisScalingWithoutChangingZoomOrNullCoordinates(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(200, 300)); builder.AddPage(new(200, 300));
        builder.SetNamedDestinations([new("destination", new(1, PdfDestinationKind.Xyz, Left: null, Top: 100, Zoom: 0))], Token);
        builder.SetPageLinks(0, [new(new(10, 20, 110, 60), new PdfPageDestinationTarget(new(1, PdfDestinationKind.Xyz, Left: 20, Top: null, Zoom: 0))),
            new(new(10, 80, 110, 120), new PdfNamedDestinationTarget("destination")),
            new(new(10, 140, 110, 180), new PdfUriTarget("mailto:reader@example.org"))], Token);
        builder.ResizePage(0, new(400, 150), PdfPageResizeMode.ScaleContent, Token);
        builder.ResizePage(1, new(400, 150), PdfPageResizeMode.ScaleContent, Token);
        builder.SetPageRotation(0, 180, Token); builder.SetPageCropBox(0, new(0, 0, 390, 140), Token);
        builder.ReorderPages([1, 0], Token);
        foreach (var nav in new[] { builder.GetNavigation(Token), await ReadNavigation(await Save(builder, asynchronous), asynchronous) })
        {
            var links = Page(nav, 1).Links;
            Assert.Equal(new PdfPageBox(20, 10, 220, 30), links[0].Rectangle);
            Assert.Equal(new PdfPageBox(20, 40, 220, 60), links[1].Rectangle);
            Assert.Equal(new PdfPageBox(20, 70, 220, 90), links[2].Rectangle);
            Assert.Equal(new PdfPageDestinationTarget(new(0, PdfDestinationKind.Xyz, Left: 40, Top: null, Zoom: 0)), links[0].Target);
            Assert.Equal(new PdfNamedDestinationTarget("destination"), links[1].Target);
            Assert.Equal(new PdfUriTarget("mailto:reader@example.org"), links[2].Target);
            Assert.Equal(new PdfDestination(0, PdfDestinationKind.Xyz, Left: null, Top: 50, Zoom: 0), Assert.Single(nav.NamedDestinations).Destination);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryImportRefusesDocumentNavigationLossAndCanceledNavigationImportPublishesNothing(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(200, 300));
        using var input = new MemoryStream(await Source(false, asynchronous), false); await using var source = await Open(input, asynchronous);
        var before = await Save(builder, asynchronous);
        var strict = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            if (asynchronous) await builder.ImportPagesAsync(source, [0, 1], cancellationToken: Token);
            else builder.ImportPages(source, [0, 1], cancellationToken: Token);
        });
        Assert.Equal("UnsupportedFeature", strict.Code); Assert.Equal("PDF-022", strict.FeatureId);
        Assert.Equal(asynchronous ? "ImportPagesAsync" : "ImportPages", strict.Operation); Assert.Null(strict.LimitName);
        Assert.Equal(before, await Save(builder, asynchronous));
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        var options = new PdfNavigationImportOptions { DestinationNamePrefix = "canceled/" };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            if (asynchronous) await builder.ImportPagesWithNavigationAsync(source, [0, 1], options, cancellationToken: canceled.Token);
            else builder.ImportPagesWithNavigation(source, [0, 1], options, cancellationToken: canceled.Token);
        });
        Assert.Equal(before, await Save(builder, asynchronous));
        Assert.Empty(builder.GetNavigation(Token).NamedDestinations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingTargetAndNamespaceCollisionRefuseBeforeChangingAnExistingDestination(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(200, 300));
        builder.SetNamedDestinations([new("taken/alpha", new(0, PdfDestinationKind.Fit))], Token);
        builder.SetXmpMetadata(Packet, Token);
        var before = await Save(builder, asynchronous);
        using var input = new MemoryStream(await Source(true, asynchronous), false);
        await using var source = await Open(input, asynchronous);
        var missing = await Assert.ThrowsAsync<PdfException>(() => Import(builder, source, [0, 1], "new/", asynchronous));
        Conflict(missing, asynchronous ? "ImportPagesWithNavigationAsync" : "ImportPagesWithNavigation");
        Assert.Equal(before, await Save(builder, asynchronous));
        var collision = await Assert.ThrowsAsync<PdfException>(() => Import(builder, source, [0, 1, 2], "taken/", asynchronous));
        Conflict(collision, asynchronous ? "ImportPagesWithNavigationAsync" : "ImportPagesWithNavigation");
        Assert.Equal(before, await Save(builder, asynchronous));
        Assert.Equal("taken/alpha", Assert.Single(builder.GetNavigation(Token).NamedDestinations).Name);
        Assert.Empty(builder.GetNavigation(Token).Bookmarks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitMissingTargetPolicyReportsEveryActualLossAndRetainsBookmarkContainers(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        PdfNavigationImportReport report;
        using (var input = new MemoryStream(await Source(true, asynchronous), false))
        {
            await using var source = await Open(input, asynchronous);
            report = await Import(builder, source, [0, 1], "A/", asynchronous, drop: true);
        }
        Changes(report.Changes, "MissingTarget", 2,
            "/NamedDestinations/2", "/Bookmarks/1", "/Bookmarks/1/Children/1",
            "/PageLinks/0/Links/3", "/PageLinks/0/Links/4");
        Assert.Equal(new[] { new PdfNavigationNameMapping("alpha", "A/alpha"), new("beta", "A/beta") }, report.NameMappings);
        foreach (var nav in new[] { builder.GetNavigation(Token), await ReadNavigation(await Save(builder, asynchronous), asynchronous) })
        {
            Assert.Equal(2, nav.Bookmarks.Count);
            var container = nav.Bookmarks[1]; Assert.Equal("Missing parent", container.Title); Assert.Null(container.Target);
            Assert.Equal(2, container.Children.Count); Assert.Equal("Retained child", container.Children[0].Title);
            Assert.Equal(new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), container.Children[0].Target);
            Assert.Equal("Missing child", container.Children[1].Title); Assert.Null(container.Children[1].Target);
            Assert.Equal(3, Page(nav, 0).Links.Count);
            Assert.Equal("https://example.org/inert?q=1#anchor", Assert.IsType<PdfUriTarget>(Page(nav, 0).Links[2].Target).Uri);
            Assert.Equal(new[] { "i", "ii" }, nav.PageLabels.Select(label => label.Text));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WholeTreeOmissionsReportOnlyTheExplicitNonemptyTrees(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        using var input = new MemoryStream(await Source(true, asynchronous), false);
        await using var source = await Open(input, asynchronous);
        var report = await Import(builder, source, [0, 1], "omitted/", asynchronous, drop: true, omit: true);
        Assert.Contains(new PdfNavigationChange("/Bookmarks", "BookmarksOmitted", null), report.Changes);
        Assert.Contains(new PdfNavigationChange("/PageLabels", "PageLabelsOmitted", null), report.Changes);
        Assert.DoesNotContain(report.Changes, change => change.Path.StartsWith("/Bookmarks/", StringComparison.Ordinal));
        Assert.Equal(5, report.Changes.Count);
        Changes(report.Changes.Where(change => change.Reason == "MissingTarget").ToArray(), "MissingTarget", 2,
            "/NamedDestinations/2", "/PageLinks/0/Links/3", "/PageLinks/0/Links/4");
        Assert.Empty(builder.GetNavigation(Token).Bookmarks);
        Assert.Empty(builder.GetNavigation(Token).PageLabelRanges);
        Assert.Equal(new[] { "1", "2" }, builder.GetNavigation(Token).PageLabels.Select(label => label.Text));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferencedRemovalIsAtomicByDefaultAndExplicitDropReportsPreRemovalPaths(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(await Source(true, asynchronous), false))
        {
            await using var source = await Open(input, asynchronous);
            await Import(builder, source, [0, 1, 2], "A/", asynchronous);
        }
        var detached = builder.GetNavigation(Token); var before = await Save(builder, asynchronous);
        Conflict(Assert.Throws<PdfException>(() => builder.RemovePage(2, cancellationToken: Token)), "RemovePage");
        Assert.Equal(before, await Save(builder, asynchronous));
        var report = builder.RemovePage(2, new PdfNavigationRemovalOptions { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, Token);
        Changes(report.Changes, "RemovedPageTarget", 2,
            "/NamedDestinations/2", "/Bookmarks/1", "/Bookmarks/1/Children/1",
            "/PageLinks/0/Links/3", "/PageLinks/0/Links/4");
        Assert.Equal(3, detached.PageLabels.Count); Assert.Equal(3, detached.NamedDestinations.Count);
        Assert.Equal(5, Page(detached, 0).Links.Count);
        var output = await Save(builder, asynchronous);
        Assert.Equal(output, await Save(builder, asynchronous));
        var nav = await ReadNavigation(output, asynchronous);
        Assert.Equal(2, nav.NamedDestinations.Count); Assert.Equal(3, Page(nav, 0).Links.Count);
        Assert.Null(nav.Bookmarks[1].Target); Assert.Null(nav.Bookmarks[1].Children[1].Target);
        Assert.Equal(new[] { "i", "ii" }, nav.PageLabels.Select(label => label.Text));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DropReferencesCannotAdmitUnsafeActionsEvenWhenItsTreesAreOmitted(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(200, 300));
        var before = await Save(builder, asynchronous);
        using var input = new MemoryStream(NativeLinks(unsafeAction: true), false);
        var error = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            await using var source = await Open(input, asynchronous);
            await Import(builder, source, [0], "unsafe/", asynchronous, drop: true, omit: true);
        });
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-022", error.FeatureId); Assert.Null(error.LimitName);
        Assert.Equal(before, await Save(builder, asynchronous));
        Assert.Empty(builder.GetNavigation(Token).NamedDestinations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InfoOnlyRevisionPreservesTheExactPacketAndNavigationWhileAffectedRemovalWritesNothing(bool asynchronous)
    {
        var bytes = await Source(false, asynchronous);
        var before = await ReadNavigation(bytes, asynchronous);
        using var input = new MemoryStream(bytes, false); using var output = new MemoryStream();
        var changes = new PdfRevisionChanges { ReplaceDocumentInfo = true, DocumentInfo = new() { Title = "Info revised independently" } };
        var report = asynchronous ? await PdfRevisionWriter.SaveAsync(input, output, changes, cancellationToken: Token)
            : PdfRevisionWriter.Save(input, output, changes, cancellationToken: Token);
        Assert.Equal(bytes.Length, report.OriginalBytes); Assert.True(report.AppendedBytes > 0);
        var revised = output.ToArray(); Assert.Equal(bytes, revised[..bytes.Length]);
        Assert.Equal(Packet, await ReadXmp(revised, asynchronous));
        var nav = await ReadNavigation(revised, asynchronous);
        Assert.Equal(before.NamedDestinations, nav.NamedDestinations); Assert.Equal(before.PageLabels, nav.PageLabels);
        Assert.Equal(before.Bookmarks[0].Title, nav.Bookmarks[0].Title);
        Assert.Equal(before.Bookmarks[0].Target, nav.Bookmarks[0].Target);
        for (var page = 0; page < 2; page++) Assert.Equal(Page(before, page).Links, Page(nav, page).Links);
        using (var revisedInput = new MemoryStream(revised, false))
        {
            await using var reader = await Open(revisedInput, asynchronous);
        Assert.Equal("Info revised independently", reader.GetDocumentInfo(Token)?.Title);
        }
        input.Position = 0; using var refused = new MemoryStream();
        var error = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            var removal = new PdfRevisionChanges { RemovePages = [1] };
            if (asynchronous) await PdfRevisionWriter.SaveAsync(input, refused, removal, cancellationToken: Token);
            else PdfRevisionWriter.Save(input, refused, removal, cancellationToken: Token);
        });
        Conflict(error, asynchronous ? "SaveRevisionAsync" : "SaveRevision", "PDF-004");
        Assert.Equal(0, refused.Length); Assert.Equal(bytes, input.ToArray());
    }

    private static void AssertNative(PdfPageAnnotations annotations, int scale)
    {
        Assert.Equal(3, annotations.Items.Count);
        foreach (var item in annotations.Items)
        {
            var link = Assert.IsType<PdfLinkAnnotationInfo>(item);
            Assert.Equal(new PdfPageBox(10 * scale, 20 * scale, 110 * scale, 60 * scale), link.Rectangle);
            Assert.Equal(PdfLinkHighlightMode.Outline, link.HighlightMode);
            var border = Assert.IsType<PdfAnnotationBorder>(link.BorderStyle);
            Assert.Equal(4m * scale, border.Width); Assert.Equal(PdfAnnotationBorderStyle.Dashed, border.Style);
            Assert.Equal(new decimal[] { 6 * scale, 2 * scale }, border.DashPattern);
            var legacy = Assert.IsType<PdfAnnotationLegacyBorderInfo>(link.LegacyBorder);
            Assert.Equal(2d * scale, legacy.HorizontalRadius); Assert.Equal(3d * scale, legacy.VerticalRadius);
            Assert.Equal(4d * scale, legacy.Width); Assert.Equal(new double[] { 6 * scale, 2 * scale }, legacy.DashPattern);
            Assert.True(link.Appearance.HasNormal); Assert.False(link.Appearance.HasRollover); Assert.False(link.Appearance.HasDown);
            Assert.Equal(new PdfAnnotationQuad(new(10 * scale, 20 * scale), new(110 * scale, 20 * scale),
                new(110 * scale, 60 * scale), new(10 * scale, 60 * scale)), Assert.Single(link.Quads));
        }
        Assert.IsType<PdfPageDestinationTarget>(((PdfLinkAnnotationInfo)annotations.Items[0]).Link.Target);
        Assert.IsType<PdfNamedDestinationTarget>(((PdfLinkAnnotationInfo)annotations.Items[1]).Link.Target);
        Assert.Equal("https://example.org/inert", Assert.IsType<PdfUriTarget>(((PdfLinkAnnotationInfo)annotations.Items[2]).Link.Target).Uri);
    }

    private static void AssertOccurrences(PdfNavigation navigation, int[] selfPages, int[] otherPages)
    {
        for (var page = 0; page < selfPages.Length; page++)
        {
            var links = Page(navigation, page).Links;
            Assert.Equal(selfPages[page], Assert.IsType<PdfPageDestinationTarget>(links[0].Target).Destination.PageIndex);
            if (links[1].Target is PdfPageDestinationTarget target) Assert.Equal(otherPages[page], target.Destination.PageIndex);
            else Assert.IsType<PdfNamedDestinationTarget>(links[1].Target);
            Assert.Equal("https://example.org/inert?q=1#anchor", Assert.IsType<PdfUriTarget>(links[2].Target).Uri);
        }
    }

    private static void Changes(IReadOnlyList<PdfNavigationChange> changes, string reason, int sourcePage, params string[] paths)
    {
        Assert.Equal(paths.Length, changes.Count);
        foreach (var path in paths) Assert.Contains(new PdfNavigationChange(path, reason, sourcePage), changes);
        Assert.Equal(paths.Length, changes.Select(change => change.Path).Distinct(StringComparer.Ordinal).Count());
    }

    private static void Conflict(PdfException error, string operation, string feature = "PDF-022")
    {
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal(feature, error.FeatureId);
        Assert.Equal(operation, error.Operation); Assert.Null(error.LimitName);
    }

    private static PdfPageLinks Page(PdfNavigation navigation, int page) => Assert.Single(navigation.PageLinks, item => item.PageIndex == page);

    private static async Task<byte[]> Source(bool missing, bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(200, 300)); builder.AddPage(new(200, 300)); if (missing) builder.AddPage(new(200, 300));
        builder.SetDocumentInfo(new() { Title = "Original independent Info" }, Token);
        builder.SetXmpMetadata(Packet, Token);
        builder.SetNamedDestinations(missing
            ? [new("alpha", new(0, PdfDestinationKind.Xyz, Left: 20, Top: 100, Zoom: 0)), new("beta", new(1, PdfDestinationKind.Fit)), new("lost", new(2, PdfDestinationKind.Fit))]
            : [new("alpha", new(0, PdfDestinationKind.Xyz, Left: 20, Top: 100, Zoom: 0)), new("beta", new(1, PdfDestinationKind.Fit))], Token);
        builder.SetPageLabels([new(0, PdfPageLabelStyle.LowerRoman)], Token);
        var kept = new PdfBookmark("Retained root", new PdfNamedDestinationTarget("alpha"), [], Bold: true);
        builder.SetBookmarks(missing ? [kept, new("Missing parent", new PdfPageDestinationTarget(new(2, PdfDestinationKind.Fit)),
            [new("Retained child", new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), []),
             new("Missing child", new PdfNamedDestinationTarget("lost"), [])])] : [kept], Token);
        var rectangle = new PdfPageBox(10, 20, 110, 60);
        var links = new List<PdfLinkAnnotation> { new(rectangle, new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "Self"),
            new(rectangle, new PdfNamedDestinationTarget("beta"), "Named"), new(rectangle, new PdfUriTarget("https://example.org/inert?q=1#anchor"), "URI") };
        if (missing) { links.Add(new(rectangle, new PdfPageDestinationTarget(new(2, PdfDestinationKind.Fit)), "Missing direct"));
            links.Add(new(rectangle, new PdfNamedDestinationTarget("lost"), "Missing named")); }
        builder.SetPageLinks(0, links, Token);
        builder.SetPageLinks(1, [new(rectangle, new PdfPageDestinationTarget(new(1, PdfDestinationKind.Fit)), "Self"),
            new(rectangle, new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "Other"), links[2]], Token);
        if (missing) builder.SetPageLinks(2, [new(rectangle, new PdfPageDestinationTarget(new(2, PdfDestinationKind.Fit)))], Token);
        return await Save(builder, asynchronous);
    }

    private static async Task<PdfNavigationImportReport> Import(PdfDocumentBuilder builder, PdfDocument source, int[] pages,
        string prefix, bool asynchronous, bool drop = false, bool omit = false)
    {
        var options = new PdfNavigationImportOptions { DestinationNamePrefix = prefix,
            MissingTargets = drop ? PdfNavigationMissingTargetPolicy.DropReferences : PdfNavigationMissingTargetPolicy.Refuse,
            IncludeBookmarks = !omit, IncludePageLabels = !omit };
        return asynchronous ? await builder.ImportPagesWithNavigationAsync(source, pages, options, cancellationToken: Token)
            : builder.ImportPagesWithNavigation(source, pages, options, cancellationToken: Token);
    }

    private static Task<PdfDocument> Open(Stream input, bool asynchronous) => asynchronous
        ? PdfDocument.OpenAsync(input, new PdfOpenOptions { LeaveOpen = true }, Token)
        : Task.FromResult(PdfDocument.Open(input, new PdfOpenOptions { LeaveOpen = true }, Token));

    private static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None };
        if (asynchronous) await builder.SaveAsync(output, options, Token); else builder.Save(output, options, Token);
        return output.ToArray();
    }

    private static async Task<PdfNavigation> ReadNavigation(byte[] bytes, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
        return asynchronous ? await reader.GetNavigationAsync(Token) : reader.GetNavigation(Token);
    }

    private static async Task<byte[]?> ReadXmp(byte[] bytes, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
        return asynchronous ? await reader.GetXmpMetadataAsync(Token) : reader.GetXmpMetadata(Token);
    }

    private static async Task<PdfPageAnnotations> ReadAnnotations(byte[] bytes, int page, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
        return asynchronous ? await reader.GetAnnotationsAsync(page, Token) : reader.GetAnnotations(page, Token);
    }

    private static byte[] NativeLinks(bool unsafeAction = false)
    {
        const string appearance = "q 0.2 0.4 0.6 RG 4 w 2 2 96 36 re S Q\n";
        const string style = "/Rect [10 20 110 60] /F 4 /BS << /W 4 /S /D /D [6 2] >> /Border [2 3 4 [6 2]] /H /O /C [0.2 0.4 0.6] /QuadPoints [10 20 110 20 110 60 10 60] /AP << /N 8 0 R >>";
        var action = unsafeAction ? "/A << /S /JavaScript /JS (hostile-script) >>" : "/A << /S /URI /URI (https://example.org/inert) >>";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /Dests << /self [3 0 R /XYZ 20 100 0] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Resources << >> /Annots [5 0 R 6 0 R 7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Resources << >> >>",
            "<< /Type /Annot /Subtype /Link " + style + " /Dest [3 0 R /Fit] >>",
            "<< /Type /Annot /Subtype /Link " + style + " /Dest /self >>",
            "<< /Type /Annot /Subtype /Link " + style + " " + action + " >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 100 40] /Resources << >> /Length " + Encoding.ASCII.GetByteCount(appearance).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + appearance + "endstream"
        ];
        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new List<int> { 0 };
        for (var i = 0; i < objects.Length; i++)
        { offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString())); pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
