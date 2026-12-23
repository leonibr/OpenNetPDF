using System.Globalization;
using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R2AnnotationNotesMarkupInkTests
{
    [Theory]
    [InlineData(PdfNoteIcon.Comment, "Comment")]
    [InlineData(PdfNoteIcon.Key, "Key")]
    [InlineData(PdfNoteIcon.Note, "Note")]
    [InlineData(PdfNoteIcon.Help, "Help")]
    [InlineData(PdfNoteIcon.NewParagraph, "NewParagraph")]
    [InlineData(PdfNoteIcon.Paragraph, "Paragraph")]
    [InlineData(PdfNoteIcon.Insert, "Insert")]
    public async Task SevenNoteIconsRetainExplicitMetadataAndOwnedPopup(PdfNoteIcon icon, string name)
    {
        using var builder = Builder();
        builder.AddPage(new(612, 792));
        Assert.Equal(0, builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) {
            Name = "independent-note", Contents = "First paragraph\rSecond paragraph", ModifiedDate = "Modification text",
            Author = "AM", Subject = "Fixed comment", CreationDate = "D:20261026120000Z", Icon = icon,
            Open = true, Opacity = .5m, Color = new([.2, .4, .8]), Popup = new(new(65, 490, 285, 640), true)
        }, Token));
        var before = builder.GetAnnotations(0, Token);
        foreach (bool asynchronous in new[] { false, true }) {
            var page = await Read(await Save(builder, asynchronous), asynchronous);
            Assert.Equal(2, page.Items.Count);
            var note = Assert.IsType<PdfTextAnnotationInfo>(page.Items[0]);
            Assert.Equal(name, note.IconName); Assert.Equal("independent-note", note.Name);
            Assert.Equal("First paragraph\rSecond paragraph", note.Contents);
            Assert.Equal("Modification text", note.ModifiedDate); Assert.Equal("AM", note.Author);
            Assert.Equal("Fixed comment", note.Subject); Assert.Equal("D:20261026120000Z", note.CreationDate);
            Assert.Equal(.5, note.Opacity); Assert.Equal(new[] { .2, .4, .8 }, note.Color!.Components);
            Assert.Equal(new PdfPageBox(30, 650, 54, 674), note.Rectangle);
            Assert.Equal(PdfAnnotationFlags.Print, note.Flags); Assert.True(note.Open);
            Assert.Equal(1, note.PopupIndex); Assert.Null(note.ReplyToIndex); Assert.Null(note.RichTextXml);
            AssertCanonicalAppearance(note);
            var popup = Assert.IsType<PdfPopupAnnotationInfo>(page.Items[1]);
            Assert.Equal(0, popup.ParentIndex); Assert.True(popup.Open);
            Assert.Equal(new PdfPageBox(65, 490, 285, 640), popup.Rectangle);
            Assert.False(popup.Appearance.HasNormal);
        }
        Assert.Equal(name, Assert.IsType<PdfTextAnnotationInfo>(before.Items[0]).IconName);
    }

    [Theory]
    [InlineData("highlight", false)]
    [InlineData("highlight", true)]
    [InlineData("underline", false)]
    [InlineData("underline", true)]
    [InlineData("strikeout", false)]
    [InlineData("strikeout", true)]
    [InlineData("squiggly", false)]
    [InlineData("squiggly", true)]
    public async Task MarkupOwnsIndependentQuadCopiesAndSurvivesSourceClosureAndScaling(string kind, bool asynchronous)
    {
        PdfAnnotationQuad[] supplied = [Quad(), new(new(50, 550), new(200, 550), new(200, 570), new(50, 570))];
        byte[] sourceBytes;
        PdfPageAnnotations detached;
        using (var author = Builder()) {
            author.AddPage(new(612, 792));
            author.AddAnnotation(0, Markup(kind, supplied), Token);
            detached = author.GetAnnotations(0, Token);
            supplied[0] = new(new(1, 1), new(2, 1), new(2, 2), new(1, 2));
            Assert.Equal(Quad(), Quads(detached.Items[0])[0]);
            sourceBytes = await Save(author, asynchronous);
        }
        using var destination = Builder();
        using (var input = new MemoryStream(sourceBytes, false)) {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: Token)
                : PdfDocument.Open(input, cancellationToken: Token);
            if (asynchronous) await destination.ImportPagesAsync(source, [0, 0], cancellationToken: Token);
            else destination.ImportPages(source, [0, 0], cancellationToken: Token);
        }
        destination.SetPageRotation(0, 90, Token);
        destination.SetPageCropBox(0, new(10, 20, 590, 760), Token);
        destination.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token);
        var scaled = destination.GetAnnotations(0, Token);
        Assert.Equal(new PdfPageBox(20, 265, 130, 315), scaled.Items[0].Rectangle);
        Assert.Equal(new PdfAnnotationQuad(new(25, 300), new(100, 300), new(100, 310), new(25, 310)), Quads(scaled.Items[0])[0]);
        Assert.Equal(Quad(), Quads(destination.GetAnnotations(1, Token).Items[0])[0]);
        Assert.Equal(Quad(), Quads(detached.Items[0])[0]);
        destination.RemovePage(1, Token);
        var output = await Save(destination, asynchronous);
        Assert.Equal(output, await Save(destination, asynchronous));
        var reopened = await Read(output, asynchronous);
        Assert.Equal(2, reopened.Items.Count);
        Assert.Equal("independent-markup", reopened.Items[0].Name);
        Assert.Equal("Markup comment\rSecond paragraph", reopened.Items[0].Contents);
        AssertCanonicalAppearance(reopened.Items[0]);
        Assert.Equal(new PdfAnnotationQuad(new(25, 300), new(100, 300), new(100, 310), new(25, 310)), Quads(reopened.Items[0])[0]);
        Assert.Equal(0, Assert.IsType<PdfPopupAnnotationInfo>(reopened.Items[1]).ParentIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InkKeepsDisjointPathsBorderAndMetadataThroughRepeatedImportAndSave(bool asynchronous)
    {
        PdfAnnotationPoint[] first = [new(45, 655), new(80, 685), new(110, 650)];
        PdfAnnotationPoint[] second = [new(55, 720), new(120, 715), new(200, 725)];
        PdfAnnotationPoint[][] paths = [first, second];
        byte[] bytes;
        PdfInkAnnotationInfo detached;
        using (var author = Builder()) {
            author.AddPage(new(612, 792));
            author.AddAnnotation(0, new PdfInkAnnotationDefinition(new(30, 635, 225, 740), paths) {
                Name = "independent-ink", Contents = "Two separate strokes", Author = "AM", Subject = "Fixed paths",
                Border = new(4, PdfAnnotationBorderStyle.Dashed, [6, 2]), Opacity = .25m, Color = new([.1, .2, .8]),
                Popup = new(new(250, 500, 450, 650))
            }, Token);
            detached = Assert.IsType<PdfInkAnnotationInfo>(author.GetAnnotations(0, Token).Items[0]);
            first[0] = new(1, 1); paths[1] = [new(2, 2), new(3, 3)];
            Assert.Equal(new PdfAnnotationPoint(45, 655), detached.Strokes[0][0]);
            Assert.Equal(new PdfAnnotationPoint(55, 720), detached.Strokes[1][0]);
            bytes = await Save(author, asynchronous);
        }
        using var destination = Builder();
        using (var input = new MemoryStream(bytes, false)) {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: Token)
                : PdfDocument.Open(input, cancellationToken: Token);
            if (asynchronous) await destination.ImportPagesAsync(source, [0, 0], cancellationToken: Token);
            else destination.ImportPages(source, [0, 0], cancellationToken: Token);
        }
        destination.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token);
        destination.ReorderPages([1, 0], Token); destination.RemovePage(0, Token);
        var output = await Save(destination, asynchronous);
        Assert.Equal(output, await Save(destination, asynchronous));
        var ink = Assert.IsType<PdfInkAnnotationInfo>((await Read(output, asynchronous)).Items[0]);
        Assert.Equal(new PdfPageBox(15, 317.5, 112.5, 370), ink.Rectangle);
        Assert.Equal(2, ink.Strokes.Count);
        Assert.Equal(new PdfAnnotationPoint[] { new(22.5, 327.5), new(40, 342.5), new(55, 325) }, ink.Strokes[0]);
        Assert.Equal(new PdfAnnotationPoint[] { new(27.5, 360), new(60, 357.5), new(100, 362.5) }, ink.Strokes[1]);
        Assert.Equal("Two separate strokes", ink.Contents); Assert.Equal("AM", ink.Author);
        Assert.Equal("Fixed paths", ink.Subject); Assert.Equal(.25, ink.Opacity);
        Assert.Equal(new[] { .1, .2, .8 }, ink.Color!.Components);
        Assert.Equal(2m, ink.BorderStyle!.Width); Assert.Equal(PdfAnnotationBorderStyle.Dashed, ink.BorderStyle.Style);
        Assert.Equal(new decimal[] { 3, 1 }, ink.BorderStyle.DashPattern);
        AssertCanonicalAppearance(ink);
        Assert.Equal(new PdfAnnotationPoint(45, 655), detached.Strokes[0][0]);
        Assert.Equal(4m, detached.BorderStyle!.Width);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoteFixedViewAnchorsAndMixedOwnerOrderSurviveCurrentIndexEdits(bool asynchronous)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.SetPageLinks(0, [new(new(100, 700, 200, 720), new PdfUriTarget("https://example.org/initial"))], Token);
        Assert.Equal(1, builder.AddAnnotation(0, Note("first", popup: true), Token));
        builder.SetForm(new([new PdfCheckBoxFieldDefinition("approval", [new(new(0, new(100, 580, 124, 604)), "Yes")])]), Token);
        Assert.Equal(4, builder.AddAnnotation(0, Note("last"), Token));
        var detached = builder.GetAnnotations(0, Token);
        Assert.IsType<PdfLinkAnnotationInfo>(detached.Items[0]);
        Assert.IsType<PdfWidgetAnnotationInfo>(detached.Items[3]);
        builder.SetPageLinks(0, [new(new(100, 700, 200, 720), new PdfUriTarget("https://example.org/replaced")),
            new(new(100, 740, 200, 760), new PdfUriTarget("https://example.org/appended"))], Token);
        builder.ReplaceAnnotation(0, 1, new PdfTextAnnotationDefinition(new(60, 610, 84, 634)) {
            Name = "replacement", Contents = "Replacement comment", Icon = PdfNoteIcon.Comment,
            Popup = new(new(95, 450, 315, 600))
        }, Token);
        builder.RemoveAnnotation(0, 4, Token);
        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token);
        var page = builder.GetAnnotations(0, Token);
        Assert.Equal(5, page.Items.Count);
        var note = Assert.IsType<PdfTextAnnotationInfo>(page.Items[1]);
        Assert.Equal("replacement", note.Name); Assert.Equal("Comment", note.IconName);
        Assert.Equal(new PdfPageBox(30, 293, 54, 317), note.Rectangle);
        Assert.Equal(new PdfPageBox(47.5, 150, 267.5, 300), page.Items[2].Rectangle);
        Assert.Equal(1, Assert.IsType<PdfPopupAnnotationInfo>(page.Items[2]).ParentIndex);
        Assert.IsType<PdfWidgetAnnotationInfo>(page.Items[3]); Assert.IsType<PdfLinkAnnotationInfo>(page.Items[4]);
        builder.SetForm(null, Token);
        builder.RemoveAnnotation(0, 1, Token);
        var reopened = await Read(await Save(builder, asynchronous), asynchronous);
        Assert.Equal(2, reopened.Items.Count); Assert.All(reopened.Items, item => Assert.IsType<PdfLinkAnnotationInfo>(item));
        Assert.Equal(new PdfPageBox(30, 650, 54, 674), detached.Items[1].Rectangle);
        Assert.Equal("last", detached.Items[4].Name);
    }

    [Theory]
    [InlineData("note-lf")]
    [InlineData("note-rectangle")]
    [InlineData("markup-empty")]
    [InlineData("markup-clockwise")]
    [InlineData("markup-outside")]
    [InlineData("ink-empty")]
    [InlineData("ink-one-point")]
    [InlineData("ink-outside")]
    [InlineData("ink-border")]
    public async Task InvalidGeometryAndCommentProfilesCannotPublishPartialAnnotations(string scenario)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.AddAnnotation(0, Note("keep", popup: true), Token);
        var before = await Save(builder, false);
        PdfAnnotationDefinition invalid = scenario switch {
            "note-lf" => new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) { Contents = "First\nSecond" },
            "note-rectangle" => new PdfTextAnnotationDefinition(new(30, 650, 30, 674)),
            "markup-empty" => new PdfHighlightAnnotationDefinition(new(40, 530, 260, 630), []),
            "markup-clockwise" => new PdfHighlightAnnotationDefinition(new(40, 530, 260, 630), [new(new(50, 600), new(50, 620), new(200, 620), new(200, 600))]),
            "markup-outside" => new PdfUnderlineAnnotationDefinition(new(60, 530, 260, 630), [Quad()]),
            "ink-empty" => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), []),
            "ink-one-point" => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), new PdfAnnotationPoint[][] { [new(45, 655)] }),
            "ink-outside" => new PdfInkAnnotationDefinition(new(30, 635, 100, 740), Paths()),
            _ => new PdfInkAnnotationDefinition(new(30, 635, 225, 740), Paths()) { Border = new(1, PdfAnnotationBorderStyle.Beveled) }
        };
        var error = Assert.Throws<ArgumentException>(() => builder.AddAnnotation(0, invalid, Token));
        Assert.Equal("annotation", error.ParamName);
        Assert.Equal(before, await Save(builder, false));
        Assert.Equal(2, builder.GetAnnotations(0, Token).Items.Count);
    }

    [Theory]
    [InlineData("MaxAnnotationsPerPage")]
    [InlineData("MaxAnnotationPoints")]
    [InlineData("MaxAnnotationAppearanceBytes")]
    [InlineData("MaxAnnotationTextBytes")]
    public async Task AnnotationSpecificCeilingsRefuseWithoutPublishingCandidate(string limit)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxAnnotationsPerPage = limit == "MaxAnnotationsPerPage" ? 1 : 4096,
            MaxAnnotationPoints = limit == "MaxAnnotationPoints" ? 1 : 262144,
            MaxAnnotationAppearanceBytes = limit == "MaxAnnotationAppearanceBytes" ? 1 : 16777216,
            MaxAnnotationTextBytes = limit == "MaxAnnotationTextBytes" ? 1 : 4194304
        });
        builder.AddPage(new(612, 792));
        var before = await Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.AddAnnotation(0, Note("bounded", popup: true), Token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("AddAnnotation", error.Operation); Assert.Equal(limit, error.LimitName);
        Assert.Empty(builder.GetAnnotations(0, Token).Items);
        Assert.Equal(before, await Save(builder, false));
    }

    [Theory]
    [InlineData(PdfAnnotationFlags.Locked)]
    [InlineData(PdfAnnotationFlags.LockedContents)]
    public async Task LockedNoteReplacementRemovalAndScalingAreAtomic(PdfAnnotationFlags restriction)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674)) {
            Name = "locked", Contents = "Retain comment", Flags = PdfAnnotationFlags.Print | restriction
        }, Token);
        var before = await Save(builder, false);
        Assert.Throws<InvalidOperationException>(() => builder.ReplaceAnnotation(0, 0, Note("replacement"), Token));
        Assert.Throws<InvalidOperationException>(() => builder.RemoveAnnotation(0, 0, Token));
        Assert.Throws<InvalidOperationException>(() => builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token));
        Assert.Equal(before, await Save(builder, false));
    }

    [Fact]
    public async Task PopupOwnershipSubtypeBoundaryDuplicateNamesAndCancellationPreserveOldState()
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.AddAnnotation(0, Note("keep", popup: true), Token);
        var before = await Save(builder, false);
        var popup = Assert.Throws<PdfException>(() => builder.RemoveAnnotation(0, 1, Token));
        Assert.Equal("UnsupportedFeature", popup.Code); Assert.Equal("PDF-043", popup.FeatureId);
        Assert.Equal("RemoveAnnotation", popup.Operation);
        Assert.Throws<ArgumentException>(() => builder.ReplaceAnnotation(0, 0, Markup("highlight", [Quad()]), Token));
        Assert.Throws<ArgumentException>(() => builder.AddAnnotation(0, Note("keep"), Token));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token); cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => builder.AddAnnotation(0, Note("new"), cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => builder.ReplaceAnnotation(0, 0, Note("new"), cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => builder.RemoveAnnotation(0, 0, cancellation.Token));
        Assert.Equal(before, await Save(builder, false));
    }

    [Theory]
    [InlineData(PdfAnnotationFlags.NoZoom)]
    [InlineData(PdfAnnotationFlags.NoRotate)]
    [InlineData(PdfAnnotationFlags.ToggleNoView)]
    public async Task UnsupportedViewDependentInkScalingPreservesGeometryAndOutput(PdfAnnotationFlags flag)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.AddAnnotation(0, new PdfInkAnnotationDefinition(new(30, 635, 225, 740), Paths()) { Flags = PdfAnnotationFlags.Print | flag }, Token);
        var before = await Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-043", error.FeatureId);
        Assert.Equal("ResizePage", error.Operation);
        Assert.Equal(before, await Save(builder, false));
        Assert.Equal(new PdfPageBox(30, 635, 225, 740), Assert.Single(builder.GetAnnotations(0, Token).Items).Rectangle);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NativeUnknownIconAndReplyFactsRemainDetachedWithoutInventedAppearances(bool reply, bool asynchronous)
    {
        using var destination = Builder();
        PdfPageAnnotations detached;
        using (var input = new MemoryStream(Native(reply), false)) {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: Token)
                : PdfDocument.Open(input, cancellationToken: Token);
            detached = asynchronous ? await source.GetAnnotationsAsync(0, Token) : source.GetAnnotations(0, Token);
            if (asynchronous) await destination.ImportPagesAsync(source, [0, 0], cancellationToken: Token);
            else destination.ImportPages(source, [0, 0], cancellationToken: Token);
        }
        var before = await Save(destination, asynchronous);
        if (reply) {
            Assert.Throws<InvalidOperationException>(() => destination.RemoveAnnotation(0, 0, Token));
            Assert.Throws<InvalidOperationException>(() => destination.ReplaceAnnotation(0, 2, Note("replacement"), Token));
            Assert.Equal(before, await Save(destination, asynchronous));
        }
        var page = await Read(before, asynchronous);
        Assert.Equal(reply ? 3 : 2, page.Items.Count);
        var note = Assert.IsType<PdfTextAnnotationInfo>(page.Items[0]);
        Assert.Equal("FutureIcon", note.IconName); Assert.Equal("Native comment\nUnchanged separator", note.Contents);
        Assert.Null(note.Author); Assert.Null(note.CreationDate); Assert.False(note.Appearance.HasNormal);
        Assert.Equal(1, note.PopupIndex); Assert.Equal(0, Assert.IsType<PdfPopupAnnotationInfo>(page.Items[1]).ParentIndex);
        if (reply) {
            var response = Assert.IsType<PdfTextAnnotationInfo>(page.Items[2]);
            Assert.Equal(0, response.ReplyToIndex); Assert.Equal("R", response.ReplyType);
            Assert.Equal("Accepted", response.State); Assert.Equal("Review", response.StateModel);
            Assert.False(response.Appearance.HasNormal);
        }
        Assert.Equal("FutureIcon", Assert.IsType<PdfTextAnnotationInfo>(detached.Items[0]).IconName);
    }

    [Theory]
    [InlineData("action", false, "UnsupportedFeature")]
    [InlineData("action", true, "UnsupportedFeature")]
    [InlineData("external-popup-parent", false, "UnsupportedFeature")]
    [InlineData("external-popup-parent", true, "UnsupportedFeature")]
    [InlineData("popup-self-parent", false, "MalformedInput")]
    [InlineData("popup-self-parent", true, "MalformedInput")]
    public async Task NativeActionsAndUnownedOrMalformedPopupCannotBecomeSuccessfulInventory(string profile, bool asynchronous, string code)
    {
        using var input = new MemoryStream(Native(false, profile), false);
        var error = await Assert.ThrowsAsync<PdfException>(async () => {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: Token)
                : PdfDocument.Open(input, cancellationToken: Token);
            if (asynchronous) await source.GetAnnotationsAsync(0, Token); else source.GetAnnotations(0, Token);
        });
        Assert.Equal(code, error.Code); Assert.Equal("PDF-043", error.FeatureId); Assert.Null(error.LimitName);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create();
    private static PdfTextAnnotationDefinition Note(string name, bool popup = false) => new(new(30, 650, 54, 674)) {
        Name = name, Contents = "Retain comment", Popup = popup ? new(new(65, 490, 285, 640)) : null
    };
    private static PdfAnnotationQuad Quad() => new(new(50, 600), new(200, 600), new(200, 620), new(50, 620));
    private static PdfAnnotationPoint[][] Paths() => [[new(45, 655), new(80, 685), new(110, 650)], [new(55, 720), new(120, 715), new(200, 725)]];
    private static PdfMarkupAnnotationDefinition Markup(string kind, PdfAnnotationQuad[] quads) => kind switch {
        "highlight" => new PdfHighlightAnnotationDefinition(new(40, 530, 260, 630), quads) { Name = "independent-markup", Contents = "Markup comment\rSecond paragraph", Popup = new(new(280, 450, 480, 600)) },
        "underline" => new PdfUnderlineAnnotationDefinition(new(40, 530, 260, 630), quads) { Name = "independent-markup", Contents = "Markup comment\rSecond paragraph", Popup = new(new(280, 450, 480, 600)) },
        "strikeout" => new PdfStrikeOutAnnotationDefinition(new(40, 530, 260, 630), quads) { Name = "independent-markup", Contents = "Markup comment\rSecond paragraph", Popup = new(new(280, 450, 480, 600)) },
        "squiggly" => new PdfSquigglyAnnotationDefinition(new(40, 530, 260, 630), quads) { Name = "independent-markup", Contents = "Markup comment\rSecond paragraph", Popup = new(new(280, 450, 480, 600)) },
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    private static IReadOnlyList<PdfAnnotationQuad> Quads(PdfAnnotationInfo info) => info switch {
        PdfHighlightAnnotationInfo highlight => highlight.Quads,
        PdfUnderlineAnnotationInfo underline => underline.Quads,
        PdfStrikeOutAnnotationInfo strikeout => strikeout.Quads,
        PdfSquigglyAnnotationInfo squiggly => squiggly.Quads,
        _ => throw new InvalidOperationException("A text markup annotation was required.")
    };
    private static void AssertCanonicalAppearance(PdfAnnotationInfo annotation)
    {
        Assert.True(annotation.Appearance.HasNormal); Assert.False(annotation.Appearance.HasRollover);
        Assert.False(annotation.Appearance.HasDown); Assert.False(annotation.Appearance.NormalIsStateDictionary);
        Assert.Empty(annotation.Appearance.NormalStates); Assert.Null(annotation.Appearance.AppearanceState);
    }
    private static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None };
        if (asynchronous) await builder.SaveAsync(output, options, Token); else builder.Save(output, options, Token);
        return output.ToArray();
    }
    private static async Task<PdfPageAnnotations> Read(byte[] bytes, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false);
        await using var document = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: Token)
            : PdfDocument.Open(input, cancellationToken: Token);
        return asynchronous ? await document.GetAnnotationsAsync(0, Token) : document.GetAnnotations(0, Token);
    }
    private static byte[] Native(bool reply, string? profile = null)
    {
        // Independent fixed PDF facts, not captured output from the implementation.
        var objects = new List<string> {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [4 0 R 5 0 R" + (reply ? " 6 0 R" : "") + "] >>",
            "<< /Type /Annot /Subtype /Text /Rect [30 650 54 674] /P 3 0 R /F 4 /NM (native-note) /Contents (Native comment\\nUnchanged separator) /Name /FutureIcon /Popup 5 0 R"
                + (profile == "action" ? " /A << /S /JavaScript /JS (app.alert\\(1\\)) >>" : "") + " >>",
            // External owners are outside the selected same-page owned profile.
            // A self-parent is instead a corrupt relationship within that profile.
            "<< /Type /Annot /Subtype /Popup /Rect [65 490 285 640] /P 3 0 R /Parent " + (profile == "external-popup-parent" ? "3" : profile == "popup-self-parent" ? "5" : "4") + " 0 R /Open true >>"
        };
        if (reply) objects.Add("<< /Type /Annot /Subtype /Text /Rect [90 650 114 674] /P 3 0 R /F 4 /NM (native-reply) /Contents (Independent reply) /Name /Comment /IRT 4 0 R /RT /R /StateModel (Review) /State (Accepted) >>");
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int i = 0; i < objects.Count; i++) {
            offsets[i + 1] = text.Length;
            text.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
