using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormFlattenTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WholeFieldSelectionUsesLogicalOrderAndExplicitDataRetention(bool retain, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
        var font = Font(builder);
        builder.SetForm(new([
            new PdfTextFieldDefinition("first", new(font)) { Value = "Painted text", DefaultValue = "Reset first",
                Widgets = [Widget(0), Widget(1)] },
            new PdfTextFieldDefinition("second", new(font)) { Value = "Widgetless data", DefaultValue = "Reset second" },
            new PdfTextFieldDefinition("remaining", new(font)) { Value = "Retained data", DefaultValue = "Reset remaining" }
        ]), token);
        var original = Form(builder);
        string[] selection = ["second", "first"];
        var result = builder.FlattenForm(new() { FieldNames = selection,
            DataMode = retain ? PdfFormFlattenDataMode.RetainSelectedFields : PdfFormFlattenDataMode.RemoveSelectedFields }, token);
        selection[0] = "changed by caller";
        Assert.Equal(new[] { "first", "second" }, result.FlattenedFieldNames);
        Assert.Equal(retain ? Array.Empty<string>() : ["first", "second"], result.RemovedFieldNames);
        Assert.Equal(retain ? ["first", "second", "remaining"] : new[] { "remaining" }, result.RetainedFieldNames);
        Assert.Equal(2, result.PaintedWidgetCount); Assert.Equal(0, result.SuppressedWidgetCount);
        Assert.False(result.UsedExistingNormal);
        var bytes = await Save(builder, asynchronous);
        Assert.Equal(bytes, await Save(builder, asynchronous));
        foreach (var form in new[] { Form(builder), await ReopenForm(bytes, asynchronous) })
        {
            Assert.Equal(result.RetainedFieldNames, form.Fields.Select(field => field.FullName));
            var remaining = Text(form, "remaining");
            Assert.Equal("Retained data", remaining.Value); Assert.Equal("Reset remaining", remaining.DefaultValue);
            Assert.All(form.Fields, field => Assert.Empty(field.Widgets));
            if (retain)
            {
                Assert.Equal("Painted text", Text(form, "first").Value);
                Assert.Equal("Reset first", Text(form, "first").DefaultValue);
                Assert.Equal("Widgetless data", Text(form, "second").Value);
                Assert.Equal("Reset second", Text(form, "second").DefaultValue);
            }
        }
        Assert.Equal("Painted text", await PageText(bytes, 0, asynchronous));
        Assert.Equal("Painted text", await PageText(bytes, 1, asynchronous));
        Assert.Equal(2, Text(original, "first").Widgets.Count);
        Assert.Equal("Reset first", Text(original, "first").DefaultValue);
        Assert.Equal(new[] { "first", "second" }, result.FlattenedFieldNames);
    }

    [Theory]
    [InlineData(PdfFormFlattenView.Screen, 3, 2, "Screen text")]
    [InlineData(PdfFormFlattenView.Print, 3, 2, "Print text")]
    public async Task VisibilityPolicySuppressesOnlyWidgetsExcludedByTheSelectedView(
        PdfFormFlattenView view, int painted, int suppressed, string visible)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); builder.AddPage(new(612, 792));
        var font = Font(builder);
        builder.SetForm(new([
            Definition("always", "Always text", PdfFormWidgetFlags.Print, 650),
            Definition("invisible", "Invisible flag text", PdfFormWidgetFlags.Invisible | PdfFormWidgetFlags.Print, 550),
            Definition("screen", "Screen text", PdfFormWidgetFlags.None, 450),
            Definition("print", "Print text", PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoView, 350),
            Definition("hidden", "Hidden text", PdfFormWidgetFlags.Print | PdfFormWidgetFlags.Hidden, 250)
        ]), token);
        var result = builder.FlattenForm(new() { View = view }, token);
        Assert.Equal(painted, result.PaintedWidgetCount); Assert.Equal(suppressed, result.SuppressedWidgetCount);
        Assert.Equal(new[] { "always", "invisible", "screen", "print", "hidden" }, result.RemovedFieldNames);
        Assert.Empty(result.RetainedFieldNames); Assert.Null(builder.GetForm(token));
        var bytes = await Save(builder, true);
        Assert.Null(await MaybeReopenForm(bytes, true));
        string text = await PageText(bytes, 0, true);
        Assert.Contains("Always text", text, StringComparison.Ordinal);
        Assert.Contains("Invisible flag text", text, StringComparison.Ordinal);
        Assert.Contains(visible, text, StringComparison.Ordinal);
        Assert.DoesNotContain(view == PdfFormFlattenView.Screen ? "Print text" : "Screen text", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Hidden text", text, StringComparison.Ordinal);

        PdfTextFieldDefinition Definition(string name, string value, PdfFormWidgetFlags flags, int y) =>
            new(name, new(font)) { Value = value, Widgets = [new(0, new(30, y, 450, y + 60)) { Flags = flags }] };
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OwnedFlattenedAppearanceSurvivesSourceClosureFormReplacementAndUnrelatedPageRemoval(
        bool imported, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        if (imported)
        {
            byte[] seed;
            using (var sourceBuilder = Builder())
            {
                DefinePaintedForm(sourceBuilder);
                sourceBuilder.RegenerateFormAppearances(cancellationToken: token);
                seed = await Save(sourceBuilder, asynchronous);
            }
            using var source = new MemoryStream(seed, writable: false);
            await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token)
                : PdfDocument.Open(source, OpenOptions(), token);
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 16777216, MaxClosureObjects = 1024 };
            if (asynchronous) await builder.ImportPagesAsync(reader, [0, 1], options, token);
            else builder.ImportPages(reader, [0, 1], options, token);
            await reader.DisposeAsync(); // Subsequent flatten has no live source or source font owner.
            source.Dispose();
        }
        else
        {
            DefinePaintedForm(builder);
            builder.RegenerateFormAppearances(cancellationToken: token);
        }
        var original = Form(builder);
        var result = builder.FlattenForm(new() { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal }, token);
        Assert.True(result.UsedExistingNormal); Assert.Equal(1, result.PaintedWidgetCount);
        Assert.Equal(new[] { "painted" }, result.RemovedFieldNames); Assert.Null(builder.GetForm(token));
        builder.SetForm(null, token);
        var replacementFont = Font(builder);
        builder.SetForm(new([new PdfTextFieldDefinition("replacement", new(replacementFont)) { Value = "New data" }]), token);
        builder.RemovePage(1, token);
        var bytes = await Save(builder, asynchronous);
        Assert.Equal(bytes, await Save(builder, asynchronous));
        Assert.Equal("Surviving text", await PageText(bytes, 0, asynchronous));
        Assert.Equal("New data", Text(await ReopenForm(bytes, asynchronous), "replacement").Value);
        Assert.Equal("Surviving text", Text(original, "painted").Value);
        Assert.True(Assert.Single(Text(original, "painted").Widgets).HasNormalAppearance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExistingNativeNormalRetainsAdmittedArtworkAndPaintsBothWidgetsAfterSourceClosure(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("The repository fixture root is missing.");
        using (var source = File.OpenRead(Path.Combine(root.FullName, "samples", "OpenNetPdf.Samples.Web", "Fixtures", "I43", "native-text-offset.pdf")))
        {
            await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token)
                : PdfDocument.Open(source, OpenOptions(), token);
            if (asynchronous) await builder.ImportPagesAsync(reader, [0, 1], cancellationToken: token);
            else builder.ImportPages(reader, [0, 1], cancellationToken: token);
        }
        var original = Form(builder);
        var result = builder.FlattenForm(new() { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal }, token);
        Assert.True(result.UsedExistingNormal); Assert.Equal(2, result.PaintedWidgetCount);
        Assert.Equal(new[] { "profile.name" }, result.FlattenedFieldNames);
        Assert.Null(builder.GetForm(token));
        var bytes = await Save(builder, asynchronous);
        Assert.Equal("Before", await PageText(bytes, 0, asynchronous));
        Assert.Equal("Before", await PageText(bytes, 1, asynchronous));
        // Literal native drawing/BBox retention is structural evidence, not a visual oracle.
        var serialized = Encoding.Latin1.GetString(bytes);
        Assert.Contains("0.95 g 10 20 320 100 re f", serialized, StringComparison.Ordinal);
        Assert.Matches(@"/BBox\s*\[\s*10\s+20\s+330\s+120\s*\]", serialized);
        Assert.Equal("Before", Text(original, "profile.name").Value);
        Assert.Equal("Reset", Text(original, "profile.name").DefaultValue);
        Assert.Equal(2, Text(original, "profile.name").Widgets.Count);
    }

    [Fact]
    public async Task ForeignAppearanceFontRefusesWithoutRemovingTheSelectedField()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); DefinePaintedForm(builder);
        using var foreign = Builder(); var foreignFont = Font(foreign);
        var before = await Save(builder, false);
        Assert.Throws<ArgumentException>(() => builder.FlattenForm(new()
            { Appearances = new() { Styles = [new("painted") { TextStyle = new(foreignFont) }] } }, token));
        Assert.Equal(before, await Save(builder, true));
        Assert.False(Assert.Single(Text(Form(builder), "painted").Widgets).HasNormalAppearance);
        Assert.Equal(1, builder.FlattenForm(cancellationToken: token).PaintedWidgetCount);
    }

    [Fact]
    public async Task ButtonStatePlaceholdersCannotBeMistakenForRealExistingArtwork()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); builder.AddPage(new(612, 792));
        builder.SetForm(new([new PdfCheckBoxFieldDefinition("check", [new(Widget(0), "Yes")]) { Value = "Yes" }]), token);
        var before = await Save(builder, false);
        AssertUnsupported(Assert.Throws<PdfException>(() => builder.FlattenForm(new()
            { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal }, token)));
        Assert.Equal(before, await Save(builder, true));
        var field = Assert.IsType<PdfCheckBoxFieldInfo>(Assert.Single(Form(builder).Fields));
        Assert.Equal("Yes", field.Value); Assert.Equal("Yes", Assert.Single(field.Widgets).AppearanceState);
        Assert.Equal(1, builder.FlattenForm(cancellationToken: token).PaintedWidgetCount);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("null-name")]
    [InlineData("invalid-unicode")]
    [InlineData("nested-selection")]
    [InlineData("existing-style")]
    [InlineData("existing-replace")]
    [InlineData("data-enum")]
    [InlineData("appearance-enum")]
    [InlineData("view-enum")]
    public async Task InvalidSelectionsAndOptionsLeaveAllDataAndArtworkUnchanged(string invalid)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); DefinePaintedForm(builder);
        var font = Font(builder);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var original = Form(builder); var before = await Save(builder, false);
        var options = invalid switch
        {
            "unknown" => new PdfFormFlattenOptions { FieldNames = ["Painted"] },
            "duplicate" => new PdfFormFlattenOptions { FieldNames = ["painted", "painted"] },
            "null-name" => new PdfFormFlattenOptions { FieldNames = [null!] },
            "invalid-unicode" => new PdfFormFlattenOptions { FieldNames = ["\ud800"] },
            "nested-selection" => new PdfFormFlattenOptions { Appearances = new() { FieldNames = ["painted"] } },
            "existing-style" => new PdfFormFlattenOptions { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal,
                Appearances = new() { Styles = [new("painted") { TextStyle = new(font) }] } },
            "existing-replace" => new PdfFormFlattenOptions { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal,
                Appearances = new() { ReplaceNativeAppearance = true } },
            "data-enum" => new PdfFormFlattenOptions { DataMode = (PdfFormFlattenDataMode)99 },
            "appearance-enum" => new PdfFormFlattenOptions { AppearanceMode = (PdfFormFlattenAppearanceMode)99 },
            _ => new PdfFormFlattenOptions { View = (PdfFormFlattenView)99 }
        };
        var error = Assert.ThrowsAny<ArgumentException>(() => builder.FlattenForm(options, token));
        Assert.Equal("options", error.ParamName); Assert.Equal(before, await Save(builder, true));
        Assert.Equal("Surviving text", Text(Form(builder), "painted").Value);
        Assert.True(Assert.Single(Text(original, "painted").Widgets).HasNormalAppearance);
        Assert.Equal(1, builder.FlattenForm(cancellationToken: token).PaintedWidgetCount);
    }

    [Theory]
    [InlineData(PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoZoom)]
    [InlineData(PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoRotate)]
    [InlineData(PdfFormWidgetFlags.Print | PdfFormWidgetFlags.ToggleNoView)]
    public async Task UnsupportedViewDependentFlagsRefuseAfterStagingWithoutPublishingRegeneratedArtwork(PdfFormWidgetFlags flags)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); builder.AddPage(new(612, 792));
        var font = Font(builder);
        builder.SetForm(new([new PdfTextFieldDefinition("text", new(font)) { Value = "Before",
            Widgets = [new(0, new(30, 600, 450, 700)) { Flags = flags }] }]), token);
        var original = Form(builder); var before = await Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.FlattenForm(cancellationToken: token));
        AssertUnsupported(error); Assert.Equal(before, await Save(builder, true));
        Assert.False(Assert.Single(Text(Form(builder), "text").Widgets).HasNormalAppearance);
        Assert.False(Assert.Single(Text(original, "text").Widgets).HasNormalAppearance);
        Assert.Equal("Before", Text(Form(builder), "text").Value);
    }

    [Fact]
    public async Task ExistingNormalRequiresRealArtworkAndRegenerationCanSupplyIt()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); DefinePaintedForm(builder);
        var before = await Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.FlattenForm(new()
            { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal }, token));
        AssertUnsupported(error); Assert.Equal(before, await Save(builder, true));
        var result = builder.FlattenForm(cancellationToken: token);
        Assert.False(result.UsedExistingNormal); Assert.Equal(1, result.PaintedWidgetCount);
        Assert.Null(builder.GetForm(token));
        Assert.Equal("Surviving text", await PageText(await Save(builder, true), 0, true));
    }

    [Fact]
    public async Task AnnotationOrderRefusalDoesNotPublishRemovalOrCandidateAppearances()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); builder.AddPage(new(612, 792));
        var font = Font(builder);
        builder.SetForm(new([
            new PdfTextFieldDefinition("first", new(font)) { Value = "First", Widgets = [Widget(0)] },
            new PdfTextFieldDefinition("last", new(font)) { Value = "Last", Widgets = [Widget(0)] }
        ]), token);
        var original = Form(builder); var before = await Save(builder, false);
        AssertUnsupported(Assert.Throws<PdfException>(() => builder.FlattenForm(new() { FieldNames = ["last"] }, token)));
        Assert.Equal(before, await Save(builder, true));
        Assert.Equal(new[] { "first", "last" }, Form(builder).Fields.Select(field => field.FullName));
        Assert.All(Form(builder).Fields, field => Assert.False(Assert.Single(field.Widgets).HasNormalAppearance));
        Assert.All(original.Fields, field => Assert.Single(field.Widgets));
        Assert.Equal(2, builder.FlattenForm(cancellationToken: token).PaintedWidgetCount);
    }

    [Fact]
    public async Task CancellationPreservesValuesAndAllowsLaterFlatten()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); DefinePaintedForm(builder);
        var original = Form(builder); var before = await Save(builder, false);
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        var error = Assert.ThrowsAny<OperationCanceledException>(() => builder.FlattenForm(cancellationToken: canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
        Assert.Equal(before, await Save(builder, true));
        Assert.Equal("Surviving text", Text(original, "painted").Value);
        Assert.Equal(1, builder.FlattenForm(cancellationToken: token).PaintedWidgetCount);
    }

    [Fact]
    public async Task AppearanceLimitFailureLeavesThePreviouslySavableFormUnchanged()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(appearanceLimit: 128); DefinePaintedForm(builder);
        var original = Form(builder); var before = await Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.FlattenForm(cancellationToken: token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxFormAppearanceBytes", error.LimitName);
        Assert.Equal("FlattenForm", error.Operation); Assert.Equal(before, await Save(builder, true));
        Assert.False(Assert.Single(Text(Form(builder), "painted").Widgets).HasNormalAppearance);
        Assert.Equal("Surviving text", Text(original, "painted").Value);
    }

    [Fact]
    public async Task NoFormAndEmptySelectionHaveNoEffectAndCreateNoArtwork()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder(); builder.AddPage(new(612, 792));
        var before = await Save(builder, false);
        var absent = builder.FlattenForm(cancellationToken: token);
        Assert.Empty(absent.FlattenedFieldNames); Assert.Empty(absent.RemovedFieldNames); Assert.Empty(absent.RetainedFieldNames);
        Assert.Equal(0, absent.PaintedWidgetCount); Assert.Equal(0, absent.SuppressedWidgetCount);
        Assert.Null(builder.GetForm(token)); Assert.Equal(before, await Save(builder, true));
        var font = Font(builder);
        builder.SetForm(new([new PdfTextFieldDefinition("text", new(font)) { Value = "Before", Widgets = [Widget(0)] }]), token);
        before = await Save(builder, false);
        var empty = builder.FlattenForm(new() { FieldNames = [] }, token);
        Assert.Empty(empty.FlattenedFieldNames); Assert.Empty(empty.RemovedFieldNames);
        Assert.Equal(new[] { "text" }, empty.RetainedFieldNames); Assert.Equal(0, empty.PaintedWidgetCount);
        Assert.False(Assert.Single(Text(Form(builder), "text").Widgets).HasNormalAppearance);
        Assert.Equal(before, await Save(builder, true));
    }

    private static PdfDocumentBuilder Builder(long appearanceLimit = 1048576) => PdfDocumentBuilder.Create(new()
    {
        MaxPages = 2, MaxFonts = 8, MaxIndirectObjects = 2048, MaxFormAppearanceBytes = appearanceLimit,
        MaxContentBytesPerStream = 1048576, MaxAccountedStorageBytes = 268435456,
        MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000,
        Deadline = TimeSpan.FromSeconds(60)
    });
    private static void DefinePaintedForm(PdfDocumentBuilder builder)
    {
        builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
        var font = Font(builder);
        builder.SetForm(new([new PdfTextFieldDefinition("painted", new(font))
            { Value = "Surviving text", DefaultValue = "Independent default", Widgets = [Widget(0)] }]), TestContext.Current.CancellationToken);
    }
    private static PdfFormWidgetDefinition Widget(int page) => new(page, new(30, 600, 450, 700));
    private static PdfForm Form(PdfDocumentBuilder builder) => Assert.IsType<PdfForm>(builder.GetForm(TestContext.Current.CancellationToken));
    private static PdfTextFieldInfo Text(PdfForm form, string name) => Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields, field => field.FullName == name));
    private static Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous) => R2FormFillTests.Save(builder, asynchronous);
    private static PdfOpenOptions OpenOptions() => new()
    { MaxContentBytesPerStream = 1048576, MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000 };
    private static PdfFont Font(PdfDocumentBuilder builder)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("The repository fixture root is missing.");
        // Explicit fixed ASCII CFF font, matching the supported form sample.
        // ABeeZee composite glyph admission is a separate, unchanged refusal boundary.
        using var source = File.OpenRead(Path.Combine(root.FullName, "samples", "OpenNetPdf.Samples.Web", "Fixtures", "I43", "AMFormSans-Regular.otf"));
        return builder.EmbedOpenTypeFont(source, new PdfFontOptions
        {
            LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Full,
            MaxInputBytes = 4194304, MaxTables = 64, MaxGlyphs = 32768
        }, TestContext.Current.CancellationToken);
    }
    private static async Task<PdfForm?> MaybeReopenForm(byte[] bytes, bool asynchronous)
    {
        using var source = new MemoryStream(bytes, writable: false); var token = TestContext.Current.CancellationToken;
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token) : PdfDocument.Open(source, OpenOptions(), token);
        return asynchronous ? await reader.GetFormAsync(token) : reader.GetForm(token);
    }
    private static async Task<PdfForm> ReopenForm(byte[] bytes, bool asynchronous) => Assert.IsType<PdfForm>(await MaybeReopenForm(bytes, asynchronous));
    private static async Task<string> PageText(byte[] bytes, int page, bool asynchronous)
    {
        using var source = new MemoryStream(bytes, writable: false); var token = TestContext.Current.CancellationToken;
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token) : PdfDocument.Open(source, OpenOptions(), token);
        return (asynchronous ? await reader.GetPageTextAsync(page, cancellationToken: token) : reader.GetPageText(page, cancellationToken: token)).Text;
    }
    private static void AssertUnsupported(PdfException error)
    {
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-041", error.FeatureId); Assert.Equal("FlattenForm", error.Operation);
    }
}
