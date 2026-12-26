using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2AnnotationRetirementTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static PdfPageBox Rect => new(80, 500, 520, 700);

    [Theory]
    [InlineData(PdfStampName.Approved, "Approved")]
    [InlineData(PdfStampName.Experimental, "Experimental")]
    [InlineData(PdfStampName.NotApproved, "NotApproved")]
    [InlineData(PdfStampName.AsIs, "AsIs")]
    [InlineData(PdfStampName.Expired, "Expired")]
    [InlineData(PdfStampName.NotForPublicRelease, "NotForPublicRelease")]
    [InlineData(PdfStampName.Confidential, "Confidential")]
    [InlineData(PdfStampName.Final, "Final")]
    [InlineData(PdfStampName.Sold, "Sold")]
    [InlineData(PdfStampName.Departmental, "Departmental")]
    [InlineData(PdfStampName.ForComment, "ForComment")]
    [InlineData(PdfStampName.TopSecret, "TopSecret")]
    [InlineData(PdfStampName.Draft, "Draft")]
    [InlineData(PdfStampName.ForPublicRelease, "ForPublicRelease")]
    public async Task StampNamesRemainMetadataIndependentOfSuppliedImageArtwork(PdfStampName name, string nativeName)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792));
        var image = Image(builder);
        builder.AddAnnotation(0, new PdfStampAnnotationDefinition(Rect, new PdfAnnotationStampImage(image))
        {
            Name = "independent-stamp", StampName = name, Contents = "Independent comment\rNot inferred artwork",
            Author = "AM", Subject = "Supplied image", CreationDate = "D:20261026120000Z", Opacity = .5m,
            Color = new([]), Popup = new(new(300, 250, 540, 470), true)
        }, Token);
        var bytes = await Save(builder, true);
        foreach (var page in new[] { builder.GetAnnotations(0, Token), await Read(bytes, 0, true) })
        {
            Assert.Equal(2, page.Items.Count); var stamp = Assert.IsType<PdfStampAnnotationInfo>(page.Items[0]);
            Assert.Equal(name, stamp.RecognizedStampName); Assert.Equal(nativeName, stamp.StampName);
            Assert.Equal("independent-stamp", stamp.Name); Assert.Equal("Independent comment\rNot inferred artwork", stamp.Contents);
            Assert.Equal("AM", stamp.Author); Assert.Equal("Supplied image", stamp.Subject); Assert.Equal("D:20261026120000Z", stamp.CreationDate);
            Assert.Equal(.5, stamp.Opacity); Assert.Empty(Assert.IsType<PdfAnnotationColor>(stamp.Color).Components);
            Assert.True(stamp.Appearance.HasNormal); Assert.False(stamp.Appearance.NormalIsStateDictionary);
            Assert.Equal(1, stamp.PopupIndex); var popup = Assert.IsType<PdfPopupAnnotationInfo>(page.Items[1]);
            Assert.Equal(0, popup.ParentIndex); Assert.True(popup.Open); Assert.False(popup.Appearance.HasNormal);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextArtworkRetainsItsPrivateRecordingAcrossParagraphDisposalFormClearAndRetirement(bool asynchronous)
    {
        // ART is an explicitly supported fixed glyph set. No host font or rounded-compound glyph profile is selected.
        using var builder = Builder(64); builder.AddPage(new(612, 792)); var ordinary = builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792)); var font = Font(builder);
        using (var paragraph = Paragraph(builder, font))
        {
            ordinary.DrawShapedParagraph(paragraph, 30, 710, 14, 22, Token);
            builder.AddAnnotation(0, Stamp("survivor", new PdfAnnotationStampText(paragraph, 14, 22)), Token);
            builder.AddAnnotation(0, Stamp("target", new PdfAnnotationStampText(paragraph, 14, 22), true), Token);
        }
        builder.SetForm(new([new PdfTextFieldDefinition("independent", new(font))
            { Value = "ART", Widgets = [new(2, new(30, 600, 400, 650))] }]), Token);
        var old = builder.GetAnnotations(0, Token);
        builder.SetForm(null, Token); builder.RemovePage(2, Token);
        for (int cycle = 0; cycle < 12; cycle++)
        {
            using var paragraph = Paragraph(builder, font);
            builder.ReplaceAnnotation(0, Target(builder), Stamp("target", new PdfAnnotationStampText(paragraph, 14, 22), cycle % 2 == 0), Token);
        }
        builder.RemoveAnnotation(0, Target(builder), Token);
        var bytes = await Save(builder, asynchronous); Assert.Equal(bytes, await Save(builder, asynchronous));
        foreach (var page in new[] { builder.GetAnnotations(0, Token), await Read(bytes, 0, asynchronous) })
        {
            var survivor = Assert.IsType<PdfStampAnnotationInfo>(Assert.Single(page.Items));
            Assert.Equal("survivor", survivor.Name); Assert.True(survivor.Appearance.HasNormal); Assert.Null(survivor.PopupIndex);
        }
        Assert.Equal("ART", await Text(bytes, 1, asynchronous)); Assert.Null(builder.GetForm(Token));
        Assert.Equal(3, old.Items.Count); Assert.Equal("target", old.Items[1].Name);
        Assert.Equal(2, Assert.IsType<PdfStampAnnotationInfo>(old.Items[1]).PopupIndex);
        // Retiring all annotation uses does not revoke a registered public font handle.
        builder.RemoveAnnotation(0, 0, Token); builder.RemovePage(1, Token);
        using (var paragraph = Paragraph(builder, font)) builder.AddAnnotation(0, Stamp("reused", new PdfAnnotationStampText(paragraph, 14, 22)), Token);
        Assert.True(Assert.Single((await Read(await Save(builder, asynchronous), 0, asynchronous)).Items).Appearance.HasNormal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImageArtworkSurvivesIndependentPageAndAnnotationRemovalAndRegisteredHandleReuse(bool asynchronous)
    {
        using var builder = Builder(64); builder.AddPage(new(612, 792)); var ordinary = builder.AddPage(new(612, 792));
        var image = Image(builder); ordinary.DrawImage(image, 30, 500, 120, 120, Token);
        builder.AddAnnotation(0, Stamp("survivor", new PdfAnnotationStampImage(image)), Token);
        var old = builder.GetAnnotations(0, Token);
        for (int cycle = 0; cycle < 12; cycle++)
        {
            int index = builder.AddAnnotation(0, Stamp("target", new PdfAnnotationStampImage(image), true), Token);
            Assert.Equal(1, index); builder.RemoveAnnotation(0, index, Token);
        }
        Assert.Single(builder.GetPageContent(1, Token).Elements, element => element.Kind == PdfContentElementKind.Image);
        builder.RemovePage(1, Token); builder.SetForm(null, Token);
        var bytes = await Save(builder, asynchronous); Assert.Equal(bytes, await Save(builder, asynchronous));
        var retained = Assert.IsType<PdfStampAnnotationInfo>(Assert.Single((await Read(bytes, 0, asynchronous)).Items));
        Assert.Equal("survivor", retained.Name); Assert.True(retained.Appearance.HasNormal);
        builder.RemoveAnnotation(0, 0, Token); Assert.Empty(builder.GetAnnotations(0, Token).Items);
        builder.AddAnnotation(0, Stamp("reused", new PdfAnnotationStampImage(image)), Token);
        Assert.True(Assert.Single((await Read(await Save(builder, asynchronous), 0, asynchronous)).Items).Appearance.HasNormal);
        Assert.Equal("survivor", Assert.Single(old.Items).Name);
        // Successful bounded loops establish survival under the consumer cap, not measured allocation reduction or erasure.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportedStampArtworkRemainsOwnedAfterSourceCloseAndSiblingReplacement(bool asynchronous)
    {
        byte[] seed;
        using (var sourceBuilder = Builder())
        {
            sourceBuilder.AddPage(new(612, 792)); var image = Image(sourceBuilder);
            sourceBuilder.AddAnnotation(0, Stamp("native-copy", new PdfAnnotationStampImage(image)), Token);
            seed = await Save(sourceBuilder, asynchronous);
        }
        using var builder = Builder(); PdfPageAnnotations original;
        using (var input = new MemoryStream(seed, false))
        {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(input, Options(), Token) : PdfDocument.Open(input, Options(), Token);
            original = asynchronous ? await source.GetAnnotationsAsync(0, Token) : source.GetAnnotations(0, Token);
            if (asynchronous) await builder.ImportPagesAsync(source, [0, 0], cancellationToken: Token);
            else builder.ImportPages(source, [0, 0], cancellationToken: Token);
        }
        var replacement = Image(builder);
        builder.ReplaceAnnotation(0, 0, Stamp("replacement", new PdfAnnotationStampImage(replacement)), Token);
        builder.RemovePage(0, Token); builder.SetPageRotation(0, 90, Token);
        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, Token);
        var bytes = await Save(builder, asynchronous); Assert.Equal(bytes, await Save(builder, asynchronous));
        var survivor = Assert.IsType<PdfStampAnnotationInfo>(Assert.Single((await Read(bytes, 0, asynchronous)).Items));
        Assert.Equal("native-copy", survivor.Name); Assert.Equal(new(40, 250, 260, 350), survivor.Rectangle); Assert.True(survivor.Appearance.HasNormal);
        Assert.Equal(Rect, Assert.Single(original.Items).Rectangle); Assert.Equal("native-copy", original.Items[0].Name);
    }

    [Theory]
    [InlineData("foreign-image")]
    [InlineData("foreign-paragraph")]
    [InlineData("disposed-paragraph")]
    [InlineData("text-overflow")]
    [InlineData("invalid-name")]
    public async Task RejectedStampCannotReplaceExistingArtwork(string failure)
    {
        using var builder = Builder(); builder.AddPage(new(612, 792)); var image = Image(builder);
        builder.AddAnnotation(0, Stamp("kept", new PdfAnnotationStampImage(image)), Token);
        var before = await Save(builder, false);
        using var foreign = Builder(); var font = Font(failure == "foreign-paragraph" ? foreign : builder);
        using var paragraph = Paragraph(failure == "foreign-paragraph" ? foreign : builder, font);
        if (failure == "disposed-paragraph") paragraph.Dispose();
        PdfStampAnnotationDefinition candidate = failure switch
        {
            "foreign-image" => Stamp("rejected", new PdfAnnotationStampImage(Image(foreign))),
            "invalid-name" => new(Rect, new PdfAnnotationStampImage(image)) { StampName = (PdfStampName)999 },
            "text-overflow" => new(new(80, 500, 84, 504), new PdfAnnotationStampText(paragraph, 14, 22)),
            _ => Stamp("rejected", new PdfAnnotationStampText(paragraph, 14, 22))
        };
        if (failure == "disposed-paragraph") Assert.Throws<ObjectDisposedException>(() => builder.ReplaceAnnotation(0, 0, candidate, Token));
        else if (failure == "invalid-name")
            Assert.Equal("annotation", Assert.Throws<ArgumentOutOfRangeException>(() => builder.ReplaceAnnotation(0, 0, candidate, Token)).ParamName);
        else Assert.Throws<ArgumentException>(() => builder.ReplaceAnnotation(0, 0, candidate, Token));
        Assert.Equal("kept", Assert.Single(builder.GetAnnotations(0, Token).Items).Name);
        Assert.Equal(before, await Save(builder, true));
    }

    private static int Target(PdfDocumentBuilder builder) => Assert.Single(builder.GetAnnotations(0, Token).Items, item => item.Name == "target").Index;
    private static PdfStampAnnotationDefinition Stamp(string name, PdfAnnotationStampContent content, bool popup = false) => new(Rect, content)
        { Name = name, Contents = "Independent comment", Popup = popup ? new(new(300, 250, 540, 470)) : null };
    private static PdfDocumentBuilder Builder(int objectLimit = 8192) => R2AnnotationShapesStampsLinksTests.Builder(objectLimit);
    private static PdfOpenOptions Options() => R2AnnotationShapesStampsLinksTests.OpenOptions();
    private static Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous) => R2AnnotationShapesStampsLinksTests.Save(builder, asynchronous);
    private static string Fixture(params string[] parts)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("The repository fixture root is missing.");
        return Path.Combine([root.FullName, "samples", "OpenNetPdf.Samples.Web", "Fixtures", .. parts]);
    }
    private static PdfFont Font(PdfDocumentBuilder builder)
    {
        using var input = File.OpenRead(Fixture("I43", "AMFormText-Regular.ttf"));
        return builder.EmbedTrueTypeFont(input, new PdfFontOptions
            { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Full, MaxInputBytes = 65536, MaxTables = 32, MaxGlyphs = 512 }, Token);
    }
    private static PdfShapedParagraph Paragraph(PdfDocumentBuilder builder, PdfFont font) => builder.ShapeParagraph("ART",
        [new() { Utf16Start = 0, Utf16Length = 3, Font = font, Profile = PdfParagraphTextProfile.Latin }],
        new() { LineEnds = [3], MaxFontSpans = 4, MaxLines = 4, MaxRuns = 32, MaxFontTrials = 128,
            MaxOutputGlyphs = 256, MaxWork = 10000000, MaxAccountedStorageBytes = 16777216 }, Token);
    private static PdfImage Image(PdfDocumentBuilder builder)
    {
        using var input = File.OpenRead(Fixture("I15", "rgba.png"));
        return builder.AddPng(input, new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxDimension = 64,
            MaxPixels = 4096, MaxChunks = 64, MaxDecodedBytes = 65536, MaxInflatedBytes = 65536 }, Token);
    }
    private static async Task<PdfPageAnnotations> Read(byte[] bytes, int page, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, Options(), Token) : PdfDocument.Open(input, Options(), Token);
        return asynchronous ? await reader.GetAnnotationsAsync(page, Token) : reader.GetAnnotations(page, Token);
    }
    private static async Task<string> Text(byte[] bytes, int page, bool asynchronous)
    {
        using var input = new MemoryStream(bytes, false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, Options(), Token) : PdfDocument.Open(input, Options(), Token);
        return (asynchronous ? await reader.GetPageTextAsync(page, cancellationToken: Token) : reader.GetPageText(page, cancellationToken: Token)).Text;
    }
}
