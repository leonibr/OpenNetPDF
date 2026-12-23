using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R2AnnotationShapesStampsLinksTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static PdfPageBox Rect => new(40, 520, 550, 745);

    [Theory]
    [InlineData(PdfLineEndingStyle.None, "None")]
    [InlineData(PdfLineEndingStyle.Square, "Square")]
    [InlineData(PdfLineEndingStyle.Circle, "Circle")]
    [InlineData(PdfLineEndingStyle.Diamond, "Diamond")]
    [InlineData(PdfLineEndingStyle.OpenArrow, "OpenArrow")]
    [InlineData(PdfLineEndingStyle.ClosedArrow, "ClosedArrow")]
    [InlineData(PdfLineEndingStyle.Butt, "Butt")]
    [InlineData(PdfLineEndingStyle.ReverseOpenArrow, "ROpenArrow")]
    [InlineData(PdfLineEndingStyle.ReverseClosedArrow, "RClosedArrow")]
    [InlineData(PdfLineEndingStyle.Slash, "Slash")]
    public async Task LineEndingsAndIndependentCommentMetadataSurviveSave(PdfLineEndingStyle ending, string nativeName)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        int index = builder.AddAnnotation(0, new PdfLineAnnotationDefinition(Rect, new(100, 610), new(470, 610))
        {
            Name = "line", Contents = "Independent comment\rSecond paragraph", Author = "AM", Subject = "Vector line",
            CreationDate = "D:20261026120000Z", ModifiedDate = "inert revision label", Border = new(3),
            StartEnding = ending, EndEnding = ending, InteriorColor = new([.2, .6, .8]), Opacity = .5m
        }, Token);
        Assert.Equal(0, index);
        var snapshot = builder.GetAnnotations(0, Token);
        var bytes = await Save(builder, false);
        foreach (var page in new[] { snapshot, await Read(bytes, 0, true) })
        {
            var line = Assert.IsType<PdfLineAnnotationInfo>(Assert.Single(page.Items));
            Assert.Equal(Rect, line.Rectangle); Assert.Equal(new(100, 610), line.Start); Assert.Equal(new(470, 610), line.End);
            Assert.Equal(ending, line.StartEnding); Assert.Equal(ending, line.EndEnding);
            Assert.Equal(nativeName, line.StartEndingName); Assert.Equal(nativeName, line.EndEndingName);
            Assert.Equal("Independent comment\rSecond paragraph", line.Contents); Assert.Equal("AM", line.Author);
            Assert.Equal("Vector line", line.Subject); Assert.Equal("D:20261026120000Z", line.CreationDate);
            Assert.Equal("inert revision label", line.ModifiedDate); Assert.Equal(.5, line.Opacity);
            Assert.Equal(new[] { .2, .6, .8 }, Assert.IsType<PdfAnnotationColor>(line.InteriorColor).Components);
            Assert.Equal(3, Assert.IsType<PdfAnnotationBorder>(line.BorderStyle).Width);
            Assert.Null(line.Caption); Assert.Null(line.LeaderLineLength); Assert.Null(line.ReplyToIndex);
            Normal(line);
        }
        // Inventory is structural evidence; AP presence is not an independent rendering oracle.
        Assert.Equal(bytes, await Save(builder, true));
    }

    [Theory]
    [InlineData("square")]
    [InlineData("circle")]
    [InlineData("polygon")]
    [InlineData("polyline")]
    public async Task ShapesOwnTheirGeometryColorAndDashInputs(string kind)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        PdfAnnotationPoint[] vertices = [new(100, 600), new(260, 700), new(470, 610), new(360, 570)];
        double[] components = [.25, .5, .75]; decimal[] dash = [5, 2];
        var color = new PdfAnnotationColor(components); var border = new PdfAnnotationBorder(3, PdfAnnotationBorderStyle.Dashed, dash);
        PdfMarkupAnnotationDefinition definition = kind switch
        {
            "square" => new PdfSquareAnnotationDefinition(Rect) { Name = kind, Border = border, InteriorColor = color, Opacity = .25m },
            "circle" => new PdfCircleAnnotationDefinition(Rect) { Name = kind, Border = border, InteriorColor = color, Opacity = .25m },
            "polygon" => new PdfPolygonAnnotationDefinition(Rect, vertices) { Name = kind, Border = border, InteriorColor = color, Opacity = .25m },
            _ => new PdfPolyLineAnnotationDefinition(Rect, vertices) { Name = kind, Border = border, InteriorColor = color, Opacity = .25m,
                StartEnding = PdfLineEndingStyle.Circle, EndEnding = PdfLineEndingStyle.ClosedArrow }
        };
        builder.AddAnnotation(0, definition, Token);
        components[0] = 1; dash[0] = 99; vertices[0] = new(0, 0);
        var original = builder.GetAnnotations(0, Token);
        foreach (var page in new[] { original, await Read(await Save(builder, true), 0, true) })
        {
            var item = Assert.Single(page.Items); Assert.Equal(kind, item.Name); Assert.Equal(Rect, item.Rectangle); Normal(item);
            Assert.Equal(3, Assert.IsType<PdfAnnotationBorder>(item.BorderStyle).Width);
            Assert.Equal(PdfAnnotationBorderStyle.Dashed, item.BorderStyle!.Style);
            Assert.Equal(new decimal[] { 5, 2 }, item.BorderStyle.DashPattern);
            PdfAnnotationColor? interior;
            switch (kind)
            {
                case "square":
                    var square = Assert.IsType<PdfSquareAnnotationInfo>(item); interior = square.InteriorColor;
                    Assert.Equal(.25, square.Opacity); Assert.Null(square.RectangleDifferences); Assert.False(square.HasBorderEffect); break;
                case "circle":
                    var circle = Assert.IsType<PdfCircleAnnotationInfo>(item); interior = circle.InteriorColor;
                    Assert.Equal(.25, circle.Opacity); Assert.Null(circle.RectangleDifferences); Assert.False(circle.HasBorderEffect); break;
                case "polygon":
                    var polygon = Assert.IsType<PdfPolygonAnnotationInfo>(item); interior = polygon.InteriorColor;
                    Assert.Equal(new PdfAnnotationPoint[] { new(100, 600), new(260, 700), new(470, 610), new(360, 570) }, polygon.Vertices);
                    Assert.Equal(.25, polygon.Opacity); Assert.Null(polygon.StartEndingName); break;
                default:
                    var path = Assert.IsType<PdfPolyLineAnnotationInfo>(item); interior = path.InteriorColor;
                    Assert.Equal(new PdfAnnotationPoint[] { new(100, 600), new(260, 700), new(470, 610), new(360, 570) }, path.Vertices);
                    Assert.Equal(.25, path.Opacity); Assert.Equal(PdfLineEndingStyle.Circle, path.StartEnding);
                    Assert.Equal(PdfLineEndingStyle.ClosedArrow, path.EndEnding); break;
            }
            Assert.Equal(new[] { .25, .5, .75 }, Assert.IsType<PdfAnnotationColor>(interior).Components);
        }
        builder.RemoveAnnotation(0, 0, Token); Assert.Empty(builder.GetAnnotations(0, Token).Items);
        Assert.Equal(kind, Assert.Single(original.Items).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedImportsKeepIndependentShapesAfterSourceCloseAndPageEdits(bool asynchronous)
    {
        byte[] input;
        using (var seed = Builder())
        {
            seed.AddPage(new(612, 792)); seed.AddPage(new(612, 792));
            seed.AddAnnotation(0, new PdfPolygonAnnotationDefinition(Rect, [new(100, 600), new(260, 700), new(470, 610)])
                { Name = "original", Border = new(2), Popup = new(new(300, 300, 500, 480), true) }, Token);
            input = await Save(seed, asynchronous);
        }
        using var builder = Builder(); PdfPageAnnotations detached;
        using (var stream = new MemoryStream(input, false))
        {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(stream, OpenOptions(), Token) : PdfDocument.Open(stream, OpenOptions(), Token);
            detached = asynchronous ? await source.GetAnnotationsAsync(0, Token) : source.GetAnnotations(0, Token);
            if (asynchronous) await builder.ImportPagesAsync(source, [0, 1, 0], cancellationToken: Token);
            else builder.ImportPages(source, [0, 1, 0], cancellationToken: Token);
        }
        builder.ReorderPages([2, 1, 0], Token); builder.SetPageRotation(0, 90, Token);
        builder.SetPageCropBox(0, new(10, 20, 590, 760), Token);
        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token); builder.RemovePage(1, Token);
        builder.ReplaceAnnotation(1, 0, new PdfPolygonAnnotationDefinition(Rect, [new(100, 600), new(260, 700), new(470, 610)])
            { Name = "replacement", Border = new(4) }, Token);
        var bytes = await Save(builder, asynchronous); Assert.Equal(bytes, await Save(builder, asynchronous));
        foreach (var page in new[] { builder.GetAnnotations(0, Token), await Read(bytes, 0, asynchronous) })
        {
            Assert.Equal(2, page.Items.Count); var shape = Assert.IsType<PdfPolygonAnnotationInfo>(page.Items[0]);
            Assert.Equal(new(20, 260, 275, 372.5), shape.Rectangle);
            Assert.Equal(new PdfAnnotationPoint[] { new(50, 300), new(130, 350), new(235, 305) }, shape.Vertices);
            Assert.Equal(1, shape.PopupIndex); Assert.Equal(0, Assert.IsType<PdfPopupAnnotationInfo>(page.Items[1]).ParentIndex);
            Assert.True(Assert.IsType<PdfPopupAnnotationInfo>(page.Items[1]).Open); Normal(shape);
        }
        Assert.Equal("replacement", Assert.Single((await Read(bytes, 1, asynchronous)).Items).Name);
        Assert.Equal("original", detached.Items[0].Name); Assert.Equal(Rect, detached.Items[0].Rectangle);
        Assert.Equal(2, detached.Items.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinkEditsShareActualIndicesWithShapesAndWidgets(bool asynchronous)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        Assert.Equal(0, builder.AddAnnotation(0, new PdfSquareAnnotationDefinition(Rect) { Name = "shape" }, Token));
        builder.SetForm(new([new PdfCheckBoxFieldDefinition("check", [new(new(0, new(30, 400, 50, 420)), "Yes")])
            { Value = "Yes" }]), Token);
        Assert.Equal(2, builder.AddAnnotation(0, Link("first", "https://example.org/first"), Token));
        Assert.Equal(3, builder.AddAnnotation(0, new PdfLineAnnotationDefinition(Rect, new(100, 610), new(470, 610)) { Name = "line" }, Token));
        var original = builder.GetAnnotations(0, Token);
        Assert.IsType<PdfWidgetAnnotationInfo>(original.Items[1]);
        builder.ReplaceAnnotation(0, 2, Link("edited", "https://example.org/edited"), Token);
        var edited = Assert.IsType<PdfLinkAnnotationInfo>(builder.GetAnnotations(0, Token).Items[2]);
        Assert.Equal("https://example.org/edited", Assert.IsType<PdfUriTarget>(edited.Link.Target).Uri);
        Assert.Equal(PdfLinkHighlightMode.Outline, edited.HighlightMode); Assert.Equal(2, Assert.IsType<PdfAnnotationBorder>(edited.Border).Width);
        Normal(edited);
        builder.SetPageLinks(0, [new(new(60, 400, 200, 440), new PdfUriTarget("https://example.org/replaced"), "replacement"),
            new(new(220, 400, 360, 440), new PdfUriTarget("https://example.org/added"), "added")], Token);
        var slots = builder.GetAnnotations(0, Token).Items;
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, slots.Select(item => item.Index));
        Assert.IsType<PdfSquareAnnotationInfo>(slots[0]); Assert.IsType<PdfWidgetAnnotationInfo>(slots[1]);
        Assert.IsType<PdfLinkAnnotationInfo>(slots[2]); Assert.IsType<PdfLineAnnotationInfo>(slots[3]); Assert.IsType<PdfLinkAnnotationInfo>(slots[4]);
        builder.RemoveAnnotation(0, 3, Token); builder.SetForm(null, Token); builder.RemoveAnnotation(0, 0, Token);
        var bytes = await Save(builder, asynchronous);
        foreach (var page in new[] { builder.GetAnnotations(0, Token), await Read(bytes, 0, asynchronous) })
        {
            Assert.Equal(new[] { 0, 1 }, page.Items.Select(item => item.Index));
            Assert.Equal(new[] { "https://example.org/replaced", "https://example.org/added" },
                page.Items.Cast<PdfLinkAnnotationInfo>().Select(item => Assert.IsType<PdfUriTarget>(item.Link.Target).Uri));
        }
        var navigation = builder.GetNavigation(Token);
        Assert.Equal(2, Assert.Single(navigation.PageLinks).Links.Count);
        Assert.Equal("https://example.org/first", Assert.IsType<PdfUriTarget>(Assert.IsType<PdfLinkAnnotationInfo>(original.Items[2]).Link.Target).Uri);
        Assert.Equal(4, original.Items.Count); Assert.Null(builder.GetForm(Token));
    }

    [Theory]
    [InlineData("coincident")]
    [InlineData("ending-outside")]
    [InlineData("nonfinite")]
    [InlineData("polygon-too-few")]
    [InlineData("polyline-too-few")]
    [InlineData("wrong-subtype")]
    [InlineData("unsupported-border")]
    public async Task InvalidOrUnsupportedShapeCannotReplaceASavableAnnotation(string failure)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.AddAnnotation(0, new PdfLineAnnotationDefinition(Rect, new(100, 610), new(470, 610)) { Name = "kept" }, Token);
        var before = await Save(builder, false);
        PdfAnnotationDefinition candidate = failure switch
        {
            "coincident" => new PdfLineAnnotationDefinition(Rect, new(100, 610), new(100, 610)),
            "ending-outside" => new PdfLineAnnotationDefinition(Rect, new(41, 610), new(470, 610)) { Border = new(8), StartEnding = PdfLineEndingStyle.Circle },
            "nonfinite" => new PdfLineAnnotationDefinition(Rect, new(double.NaN, 610), new(470, 610)),
            "polygon-too-few" => new PdfPolygonAnnotationDefinition(Rect, [new(100, 600), new(470, 610)]),
            "polyline-too-few" => new PdfPolyLineAnnotationDefinition(Rect, [new(100, 600)]),
            "unsupported-border" => new PdfLineAnnotationDefinition(Rect, new(100, 610), new(470, 610)) { Border = new(2, PdfAnnotationBorderStyle.Beveled) },
            _ => new PdfCircleAnnotationDefinition(Rect)
        };
        void Edit()
        {
            if (failure is "polygon-too-few" or "polyline-too-few") builder.AddAnnotation(0, candidate, Token);
            else builder.ReplaceAnnotation(0, 0, candidate, Token);
        }
        Assert.Throws<ArgumentException>(Edit);
        Assert.Equal("kept", Assert.Single(builder.GetAnnotations(0, Token).Items).Name);
        Assert.Equal(before, await Save(builder, true));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("replace")]
    [InlineData("remove")]
    public async Task PreCancellationLeavesAnnotationArtworkAndSequenceUnchanged(string operation)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        var shape = new PdfSquareAnnotationDefinition(Rect) { Name = "kept" }; builder.AddAnnotation(0, shape, Token);
        var before = await Save(builder, false); using var canceled = new CancellationTokenSource(); canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
        {
            if (operation == "add") builder.AddAnnotation(0, shape, canceled.Token);
            else if (operation == "replace") builder.ReplaceAnnotation(0, 0, shape, canceled.Token);
            else builder.RemoveAnnotation(0, 0, canceled.Token);
        });
        Assert.Equal(before, await Save(builder, true)); Assert.Equal("kept", Assert.Single(builder.GetAnnotations(0, Token).Items).Name);
    }

    [Theory]
    [InlineData("points")]
    [InlineData("slots")]
    [InlineData("appearance")]
    public async Task AnnotationQuotaFailureCannotPublishPartialShapes(string quota)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxAnnotationsPerPage = quota == "slots" ? 1 : 32, MaxAnnotationPoints = quota == "points" ? 1 : 65536,
            MaxAnnotationAppearanceBytes = quota == "appearance" ? 1 : 4194304,
            MaxAccountedStorageBytes = 268435456, MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000
        });
        builder.AddPage(new(612, 792));
        if (quota == "slots") builder.AddAnnotation(0, new PdfSquareAnnotationDefinition(Rect) { Name = "kept" }, Token);
        var before = await Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.AddAnnotation(0,
            new PdfLineAnnotationDefinition(Rect, new(100, 610), new(470, 610)), Token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId); Assert.Equal("AddAnnotation", error.Operation);
        Assert.Equal(quota switch { "points" => "MaxAnnotationPoints", "slots" => "MaxAnnotationsPerPage", _ => "MaxAnnotationAppearanceBytes" }, error.LimitName);
        Assert.Equal(before, await Save(builder, true)); Assert.Equal(quota == "slots" ? 1 : 0, builder.GetAnnotations(0, Token).Items.Count);
    }

    private static PdfLinkAnnotationDefinition Link(string name, string uri) => new(new(new(60, 400, 300, 450), new PdfUriTarget(uri), "Inert link"))
        { Name = name, Border = new(2), HighlightMode = PdfLinkHighlightMode.Outline, Color = new([.2, .4, .6]) };
    private static void Normal(PdfAnnotationInfo info)
    { Assert.True(info.Appearance.HasNormal); Assert.False(info.Appearance.HasRollover); Assert.False(info.Appearance.HasDown); Assert.False(info.Appearance.NormalIsStateDictionary); }
    internal static PdfDocumentBuilder Builder(int objectLimit = 8192) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 4, MaxFonts = 8, MaxImages = 4, MaxIndirectObjects = objectLimit, MaxAnnotationsPerPage = 64,
        MaxAnnotationNodes = 262144, MaxAnnotationPoints = 131072, MaxAnnotationAppearanceBytes = 8388608,
        MaxContentBytesPerStream = 8388608, MaxLifetimeContentBytes = 67108864, MaxAccountedStorageBytes = 536870912,
        MaxWorkPerOperation = 500000000, MaxLifetimeWork = 16000000000, Deadline = TimeSpan.FromSeconds(90)
    });
    internal static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxPages = 4, MaxIndirectObjects = 8192, MaxAnnotationNodes = 262144,
        MaxAnnotationPoints = 131072, MaxAnnotationAppearanceBytes = 8388608, MaxContentBytesPerStream = 8388608,
        MaxLifetimeContentBytes = 67108864, MaxAccountedStorageBytes = 536870912,
        MaxWorkPerOperation = 500000000, MaxLifetimeWork = 16000000000, Deadline = TimeSpan.FromSeconds(90)
    };
    internal static Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous) => R2FormFillTests.Save(builder, asynchronous);
    private static async Task<PdfPageAnnotations> Read(byte[] bytes, int page, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), Token) : PdfDocument.Open(input, OpenOptions(), Token);
        return asynchronous ? await reader.GetAnnotationsAsync(page, Token) : reader.GetAnnotations(page, Token);
    }
}
