namespace OpenNetPdf.Samples.Web;

internal static partial class AnnotationRetirementSample
{
    internal static readonly string[] Recipes = ["notes-add-remove", "popup-replacement", "text-stamps-add-remove",
        "subset-replacement", "image-replacement", "shared-font", "shared-image", "flattened-survivor", "native-shared-ap"];
    private const int Cycles = 48;
    private const int OutputLimit = 4_194_304;
    internal sealed record Result(byte[] Pdf, object Description);

    private static int ObjectLimit(string recipe) => recipe is "notes-add-remove" or "popup-replacement" ? 24
        : recipe == "flattened-survivor" ? 96 : 64;
    private static PdfDocumentBuilder Builder(string recipe) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 2, MaxFonts = 8, MaxImages = 4, MaxIndirectObjects = ObjectLimit(recipe),
        MaxAnnotationsPerPage = 16, MaxAnnotationNodes = 262144, MaxAnnotationDepth = 64,
        MaxAnnotationPoints = 65536, MaxAnnotationTextBytes = 1048576, MaxAnnotationAppearanceBytes = 8388608,
        MaxFormFields = 8, MaxFormWidgets = 8, MaxFormNodes = 32768, MaxFormDepth = 24,
        MaxFormTextBytes = 262144, MaxFormAppearanceBytes = 1048576,
        MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 1048576,
        MaxContentCommandsPerPage = 32768, MaxContentBytesPerStream = 1048576, MaxGraphicsStateDepth = 64,
        MaxLifetimeContentBytes = 67108864, MaxAccountedStorageBytes = 536870912,
        MaxWorkPerOperation = 500000000, MaxLifetimeWork = 16000000000, Deadline = TimeSpan.FromSeconds(90)
    });
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxPages = 2, MaxInputBytes = OutputLimit, MaxIndirectObjects = 4096,
        MaxAnnotationsPerPage = 16, MaxAnnotationNodes = 262144, MaxAnnotationDepth = 64,
        MaxAnnotationPoints = 65536, MaxAnnotationTextBytes = 1048576, MaxAnnotationAppearanceBytes = 8388608,
        MaxFormFields = 8, MaxFormWidgets = 8, MaxFormNodes = 32768, MaxFormDepth = 24,
        MaxFormTextBytes = 262144, MaxFormAppearanceBytes = 1048576,
        MaxTokenBytes = 65536, MaxCollectionEntries = 65536, MaxReferenceTraversalDepth = 64, MaxDirectNesting = 64,
        MaxContentOperatorsPerPage = 32768, MaxContentBytesPerStream = 1048576, MaxGraphicsStateDepth = 64,
        MaxAccountedStorageBytes = 536870912, MaxWorkPerOperation = 500000000,
        MaxLifetimeWork = 16000000000, Deadline = TimeSpan.FromSeconds(90)
    };
    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(90) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }
    private static Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token) => asynchronous
        ? PdfDocument.OpenAsync(input, OpenOptions(), token) : Task.FromResult(PdfDocument.Open(input, OpenOptions(), token));

    private static PdfTextAnnotationDefinition Note(string name, bool popup) => new(new(30, 650, 54, 674)) {
        Name = name, Contents = "Fixed retirement comment", Author = "Sample author", Icon = PdfNoteIcon.Note,
        Popup = popup ? new(new(65, 490, 285, 640), true) : null
    };
    private static PdfStampAnnotationDefinition Stamp(string name, PdfAnnotationStampContent content, bool popup) => new(new(80, 500, 520, 700), content) {
        Name = name, Contents = "Fixed independent stamp comment", StampName = PdfStampName.Draft,
        Popup = popup ? new(new(300, 250, 540, 470)) : null
    };
    private static PdfShapedParagraph Paragraph(PdfDocumentBuilder builder, PdfFont font, bool japanese, CancellationToken token)
    {
        string text = japanese ? "日本語" : "Fixed supplied artwork";
        return builder.ShapeParagraph(text, [new() { Utf16Start = 0, Utf16Length = text.Length, Font = font,
            Profile = japanese ? PdfParagraphTextProfile.Japanese : PdfParagraphTextProfile.Latin }],
            new() { LineEnds = [text.Length], MaxFontSpans = 4, MaxLines = 4, MaxRuns = 32, MaxFontTrials = 128,
                MaxOutputGlyphs = 256, MaxWork = 10000000, MaxAccountedStorageBytes = 16777216,
                Deadline = TimeSpan.FromSeconds(30) }, token);
    }
    private static object Project(PdfPageAnnotations page) => new {
        page.PageIndex, items = page.Items.Select(item => new {
            item.Index, kind = item.GetType().Name, item.Name, item.Rectangle, item.Flags, item.Contents, item.Appearance,
            note = item is PdfTextAnnotationInfo note ? new { note.IconName, note.PopupIndex } : null,
            stamp = item is PdfStampAnnotationInfo stamp ? new { stamp.StampName, stamp.PopupIndex } : null,
            popup = item is PdfPopupAnnotationInfo popup ? new { popup.ParentIndex, popup.Open } : null
        }).ToArray()
    };
    private static object[] Snapshot(PdfDocumentBuilder builder, CancellationToken token) =>
        [Project(builder.GetAnnotations(0, token)), Project(builder.GetAnnotations(1, token))];
    private static object[] Ordinary(PdfDocumentBuilder builder, CancellationToken token) => Enumerable.Range(0, 2).Select(page => {
        var content = builder.GetPageContent(page, token);
        return (object)new { page, elements = content.Elements.Select(element => new {
            element.Index, kind = element.Kind.ToString(), element.Operator,
            textEscaped = element.Text is { } text ? TypographySample.Display(text) : null,
            element.PixelWidth, element.PixelHeight, element.InvocationPath
        }).ToArray() };
    }).ToArray();
    private static int Target(PdfDocumentBuilder builder, CancellationToken token) =>
        builder.GetAnnotations(0, token).Items.Single(item => item.Name == "target").Index;

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(300)); token = deadline.Token;
        using var output = Slab(); using var second = Slab();
        object? original = null, setup = null; object before, after, ordinaryBefore, ordinaryAfter;
        var observations = new List<object>(Cycles); object? oldAfterEdits;
        using (var builder = Builder(recipe)) {
            PdfFont? font = null; PdfImage? image = null;
            bool japanese = recipe is "subset-replacement" or "shared-font";
            bool textStamp = recipe is "text-stamps-add-remove" or "subset-replacement" or "shared-font";
            bool imageStamp = recipe is "image-replacement" or "shared-image";
            if (recipe == "native-shared-ap") {
                using var input = new MemoryStream(Native(), false);
                var source = await Open(input, asynchronous, token).ConfigureAwait(false);
                try {
                    original = Project(asynchronous ? await source.GetAnnotationsAsync(0, token).ConfigureAwait(false) : source.GetAnnotations(0, token));
                    var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxClosureObjects = 128,
                        MaxCopiedBytes = 1048576, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(60) };
                    if (asynchronous) await builder.ImportPagesAsync(source, [0, 0], options, token).ConfigureAwait(false);
                    else builder.ImportPages(source, [0, 0], options, token);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            }
            else {
                builder.AddPage(PdfPageSize.Letter); var survivorPage = builder.AddPage(PdfPageSize.Letter);
                if (textStamp) font = japanese
                    ? await TypographySample.RegisterFormFont(builder, "japanese", asynchronous, token).ConfigureAwait(false)
                    : await AnnotationStampsSample.LatinFont(builder, asynchronous, token).ConfigureAwait(false);
                if (imageStamp) image = await Image(builder, asynchronous, token).ConfigureAwait(false);
                if (recipe == "shared-font") {
                    using var paragraph = Paragraph(builder, font!, true, token);
                    survivorPage.DrawShapedParagraph(paragraph, 30, 710, 14, 22, token);
                    builder.AddAnnotation(0, Stamp("surviving-stamp", new PdfAnnotationStampText(paragraph, 14, 22), false), token);
                }
                if (recipe == "shared-image") {
                    survivorPage.DrawImage(image!, 30, 500, 120, 120, token);
                    builder.AddAnnotation(0, Stamp("surviving-stamp", new PdfAnnotationStampImage(image!), false), token);
                }
                if (recipe == "flattened-survivor") setup = await FlattenedSurvivor(builder, asynchronous, token).ConfigureAwait(false);
            }
            bool removeEach = recipe is "notes-add-remove" or "text-stamps-add-remove" or "shared-image" or "flattened-survivor";
            void Put(bool add) {
                if (textStamp) {
                    using var paragraph = Paragraph(builder, font!, japanese, token);
                    var definition = Stamp("target", new PdfAnnotationStampText(paragraph, 14, 22), !removeEach);
                    if (add) builder.AddAnnotation(0, definition, token); else builder.ReplaceAnnotation(0, Target(builder, token), definition, token);
                }
                else {
                    PdfAnnotationDefinition definition = imageStamp ? Stamp("target", new PdfAnnotationStampImage(image!), true)
                        : Note("target", !removeEach);
                    if (add) builder.AddAnnotation(0, definition, token); else builder.ReplaceAnnotation(0, Target(builder, token), definition, token);
                }
                // Each private text recording is owned before the using scope
                // ends; later removal/replacement never uses a live paragraph.
            }
            if (!removeEach && recipe != "native-shared-ap") Put(true);
            var old = builder.GetAnnotations(0, token); before = Snapshot(builder, token); ordinaryBefore = Ordinary(builder, token);
            for (int cycle = 0; cycle < Cycles; cycle++) {
                token.ThrowIfCancellationRequested(); Put(removeEach);
                object during = Project(builder.GetAnnotations(0, token));
                if (removeEach) builder.RemoveAnnotation(0, Target(builder, token), token);
                observations.Add(new { cycle, during, after = Project(builder.GetAnnotations(0, token)) });
            }
            after = Snapshot(builder, token); ordinaryAfter = Ordinary(builder, token); oldAfterEdits = Project(old);
            await Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await Save(builder, second, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var secondReopened = await Reopen(second, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new {
            status = "Implemented — verification deferred", recipe, asynchronous, cycles = Cycles,
            maxIndirectObjects = ObjectLimit(recipe), original, setup, before, after, oldAfterEdits,
            ordinaryBefore, ordinaryAfter, observations, reopened, secondReopened, secondSaveBytes = second.Length,
            qualification = "Fixed bounded public-API observations, not private live-resource counters or assertions. Paragraphs/input streams close before later edits; native sources close before the loop; builder closes before both reopened observations. Resource retirement preserves surviving consumers and registered handles. Object caps are finite consumer budgets, not measured usage. No handler, test, build, render, output or performance check ran. Removal/replacement is not secure erasure; old snapshots, source bytes and unrelated surviving paint may retain data."
        });
    }

    private static async Task<object> FlattenedSurvivor(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        var seed = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var paint = await TypographySample.RegisterFormFont(builder, "japanese", asynchronous, token).ConfigureAwait(false);
        builder.SetForm(new([new PdfTextFieldDefinition("independent.paint", new(seed, 12)) {
            Value = "日本語", Widgets = [new(1, new(30, 640, 450, 700))]
        }]), token);
        var result = builder.FlattenForm(new() { Appearances = new() { ReplaceNativeAppearance = true,
            Styles = [new("independent.paint") { TextStyle = new(paint, 12), Profile = PdfParagraphTextProfile.Japanese }] } }, token);
        builder.SetForm(null, token);
        return new { result, formAfterClear = FormInventorySample.Project(builder.GetForm(token)),
            note = "Independent Japanese Subset/CID paint stays on page1 after clearing form-scoped font pins; retirement loops touch notes on page0." };
    }

    private static async Task<object[]> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0; var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        try {
            var result = new object[source.PageCount];
            for (int page = 0; page < result.Length; page++) {
                var annotations = asynchronous ? await source.GetAnnotationsAsync(page, token).ConfigureAwait(false) : source.GetAnnotations(page, token);
                var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 4096, MaxCMapEntries = 8192,
                    MaxCMapCodeUnits = 32768, MaxFormInvocations = 128, MaxFormDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
                var text = asynchronous ? await source.GetPageTextAsync(page, options, token).ConfigureAwait(false) : source.GetPageText(page, options, token);
                var assetsOptions = new PdfAssetExtractionOptions { Kinds = PdfAssetKinds.Font | PdfAssetKinds.Image,
                    MaxAssets = 64, MaxOccurrences = 256, MaxMetadataNodes = 65536, MaxMetadataDepth = 64,
                    MaxFormDepth = 32, MaxFormInvocations = 128, MaxEncodedBytes = OutputLimit, MaxDecodedBytes = 16777216,
                    MaxWork = 100000000, MaxAccountedStorageBytes = 67108864, Deadline = TimeSpan.FromSeconds(30) };
                var assets = asynchronous ? await source.GetPageAssetsAsync(page, assetsOptions, token).ConfigureAwait(false) : source.GetPageAssets(page, assetsOptions, token);
                result[page] = new { annotations = Project(annotations), ordinaryTextEscaped = TypographySample.Display(text.Text),
                    ordinaryAssets = assets.Assets.Select(asset => new { asset.Index, kind = asset.Kind.ToString(), asset.EncodedByteLength }).ToArray(),
                    ordinaryAssetOccurrences = assets.Occurrences.Count };
            }
            return result;
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }
}
