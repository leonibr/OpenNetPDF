using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormNativeAppearanceTests
{
    [Theory]
    [InlineData("offset", false)]
    [InlineData("offset", true)]
    [InlineData("reflected", false)]
    [InlineData("reflected", true)]
    [InlineData("rotated", false)]
    [InlineData("rotated", true)]
    [InlineData("group-layer", false)]
    [InlineData("group-layer", true)]
    public async Task NativeTextPreservesItsDesignAndUpdatesBothWidgetsAfterSourceClosure(string profile, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        PdfForm before, filled, regenerated;
        byte[] pdf;
        using (var builder = Builder())
        {
            await Import(builder, "I43", $"native-text-{profile}.pdf", asynchronous);
            before = Assert.IsType<PdfForm>(builder.GetForm(token));
            var font = Font(builder);
            builder.FillForm([new PdfFormTextUpdate("profile.name", "After update")], Appearance(font, "profile.name"), token);
            filled = Assert.IsType<PdfForm>(builder.GetForm(token));
            builder.RegenerateFormAppearances(Appearance(font, "profile.name", regenerate: true), token);
            regenerated = Assert.IsType<PdfForm>(builder.GetForm(token));
            pdf = await Save(builder, asynchronous);
            Assert.Equal(pdf, await Save(builder, asynchronous));
        }

        AssertNativeText(before, "Before");
        AssertNativeText(filled, "After update");
        AssertNativeText(regenerated, "After update");
        AssertNativeText(await Reopen(pdf, asynchronous), "After update");

        // Serialized dictionary/program preservation is structural evidence only.
        // These checks do not establish rendered geometry or visual fidelity.
        string serialized = Encoding.Latin1.GetString(pdf);
        Assert.Matches(@"/BBox\s*\[\s*10\s+20\s+330\s+120\s*\]", serialized);
        string matrix = profile switch
        {
            "reflected" => @"-1\s+0\.0001\s+0\s+1\s+340\s+0",
            "rotated" => @"0\s+1\s+-1\s+0\s+200\s+0",
            _ => @"1\s+0\s+0\s+1\s+0\s+0"
        };
        Assert.Matches(@"/Matrix\s*\[\s*" + matrix + @"\s*\]", serialized);
        Assert.Contains("0.95 g 10 20 320 100 re f", serialized, StringComparison.Ordinal);
        foreach (string state in new[] { "N", "R", "D" })
            Assert.Matches(@"/AP\s*<<[^>]*?/" + state + @"\s+\d+\s+0\s+R", serialized);
        var appearances = Regex.Matches(serialized, @"/AP\s*<<(?<states>[^>]+)>>");
        Assert.Equal(2, appearances.Count);
        foreach (Match appearance in appearances)
        {
            // Original N/R/D share one stream. Preserve that identity within
            // each widget after filling and regeneration; this remains structural.
            string normal = Reference("N");
            Assert.Equal(normal, Reference("R"));
            Assert.Equal(normal, Reference("D"));

            string Reference(string state)
            {
                var match = Regex.Match(appearance.Groups["states"].Value,
                    @"/" + state + @"\s+(?<object>\d+)\s+(?<generation>\d+)\s+R");
                Assert.True(match.Success);
                return match.Groups["object"].Value + ":" + match.Groups["generation"].Value;
            }
        }
        if (profile == "group-layer")
        {
            Assert.Matches(@"/Group\s*<<[^>]*?/S\s*/Transparency", serialized);
            Assert.Matches(@"/Group\s*<<[^>]*?/I\s+false", serialized);
            Assert.Matches(@"/Group\s*<<[^>]*?/K\s+false", serialized);
            Assert.DoesNotMatch(@"/Group\s*<<[^>]*?/CS\b", serialized);
            Assert.Matches(@"/OC\s+\d+\s+0\s+R", serialized);
        }
    }

    [Theory]
    [InlineData("ambiguous", false)]
    [InlineData("ambiguous", true)]
    [InlineData("outside-text", false)]
    [InlineData("outside-text", true)]
    public async Task UnclassifiedNativeDesignRequiresExplicitReplacementAndRefusalIsAtomic(string profile, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        await Import(builder, "I43", $"native-text-{profile}.pdf", asynchronous);
        var font = Font(builder);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var original = await Save(builder, asynchronous);
        var error = Assert.Throws<PdfException>(() => builder.FillForm(
            [new PdfFormTextUpdate("profile.name", "After update")], Appearance(font, "profile.name"), token));
        AssertUnsupported(error, "FillForm");
        AssertNativeText(Assert.IsType<PdfForm>(builder.GetForm(token)), "Before");
        Assert.Equal(original, await Save(builder, asynchronous));

        builder.FillForm([new PdfFormTextUpdate("profile.name", "After update")],
            Appearance(font, "profile.name", replace: true), token);
        AssertNativeText(await Reopen(await Save(builder, asynchronous), asynchronous), "After update");
        AssertNativeText(snapshot, "Before");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeFontDataDoesNotReplaceAnExplicitDestinationOwnedFont(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        await Import(builder, "I43", "native-text-offset.pdf", asynchronous);
        using var foreign = Builder();
        var foreignFont = Font(foreign);
        var original = await Save(builder, asynchronous);
        var noFont = Assert.Throws<PdfException>(() => builder.FillForm(
            [new PdfFormTextUpdate("profile.name", "After update")], cancellationToken: token));
        AssertUnsupported(noFont, "FillForm");
        Assert.Equal(original, await Save(builder, asynchronous));
        Assert.Throws<ArgumentException>(() => builder.FillForm(
            [new PdfFormTextUpdate("profile.name", "After update")], Appearance(foreignFont, "profile.name"), token));
        Assert.Equal(original, await Save(builder, asynchronous));

        builder.FillForm([new PdfFormTextUpdate("profile.name", "After update")], Appearance(Font(builder), "profile.name"), token);
        AssertNativeText(await Reopen(await Save(builder, asynchronous), asynchronous), "After update");
    }

    [Fact]
    public async Task DeviceGridRoundedCompositeGlyphRefusesWithoutChangingNativeArtworkOrValues()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        await Import(builder, "I43", "native-text-offset.pdf", asynchronous: false);
        var font = Font(builder);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var original = await Save(builder, asynchronous: false);
        // The licensed ABeeZee 'i' uses ROUND_XY_TO_GRID in a composite glyph.
        // This ink profile is explicitly refused by the settled appearance contract.
        var error = Assert.Throws<PdfException>(() => builder.FillForm(
            [new PdfFormTextUpdate("profile.name", "i")], Appearance(font, "profile.name"), token));
        AssertUnsupported(error, "FillForm");
        Assert.Equal(original, await Save(builder, asynchronous: false));
        AssertNativeText(Assert.IsType<PdfForm>(builder.GetForm(token)), "Before");
        AssertNativeText(snapshot, "Before");
    }

    [Theory]
    [InlineData("password-rich", null, false)]
    [InlineData("password-rich", null, true)]
    [InlineData("password-rich", "", false)]
    [InlineData("password-rich", "", true)]
    [InlineData("password-style-only", null, false)]
    [InlineData("password-style-only", null, true)]
    [InlineData("password-empty-style", null, false)]
    [InlineData("password-empty-style", null, true)]
    [InlineData("password-no-rich-data", null, false)]
    [InlineData("password-no-rich-data", null, true)]
    public async Task PasswordClearingAndRegenerationKeepDefaultsAndTruthfulDetachedRedaction(
        string name, string? value, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        PdfForm before, after, regenerated;
        byte[] output;
        using (var builder = Builder())
        {
            await Import(builder, "I42", "password-rich.pdf", asynchronous);
            var font = Font(builder);
            before = Assert.IsType<PdfForm>(builder.GetForm(token));
            builder.FillForm([new PdfFormTextUpdate(name, value)], Appearance(font, name, replace: true), token);
            after = Assert.IsType<PdfForm>(builder.GetForm(token));
            builder.RegenerateFormAppearances(Appearance(font, name, regenerate: true, replace: true), token);
            regenerated = Assert.IsType<PdfForm>(builder.GetForm(token));
            output = await Save(builder, asynchronous);
            Assert.Equal(output, await Save(builder, asynchronous));
        }

        AssertPasswordOriginal(before);
        foreach (var (stage, form) in new[] { ("after-fill", after), ("after-regenerate", regenerated), ("reopened", await Reopen(output, asynchronous)) })
        {
            Assert.Equal(4, form.Fields.Count);
            var field = Text(form, name);
            Assert.Equal(value, field.Value);
            Assert.False(field.ValueRedacted);
            Assert.Null(field.DefaultValue);
            Assert.Equal(name == "password-rich", field.DefaultValueRedacted);
            Assert.Null(field.RichText);
            Assert.True((name != "password-no-rich-data") == field.RichTextRedacted,
                $"{stage}: {name} retained native DS presence must be redacted.");
            Assert.True(Assert.Single(field.Widgets).HasNormalAppearance);
            foreach (var other in form.Fields.OfType<PdfTextFieldInfo>().Where(field => field.FullName != name))
                AssertPasswordOriginalField(other);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NonemptyNativePasswordCannotBeRegeneratedOrReplacedByANewSecret(bool regenerate)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        await Import(builder, "I42", "password-rich.pdf", asynchronous: false);
        var font = Font(builder);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var original = await Save(builder, asynchronous: false);
        if (regenerate)
        {
            var error = Assert.Throws<PdfException>(() => builder.RegenerateFormAppearances(
                Appearance(font, "password-rich", regenerate: true, replace: true), token));
            AssertUnsupported(error, "RegenerateFormAppearances");
            Assert.DoesNotContain("synthetic-only", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("synthetic-reset", error.Message, StringComparison.Ordinal);
        }
        else
        {
            const string refused = "fixed-new-value-is-forbidden";
            var error = Assert.Throws<ArgumentException>(() => builder.FillForm(
                [new PdfFormTextUpdate("password-rich", refused)], Appearance(font, "password-rich", replace: true), token));
            Assert.Equal("updates", error.ParamName);
            Assert.DoesNotContain(refused, error.Message, StringComparison.Ordinal);
        }
        Assert.Equal(original, await Save(builder, asynchronous: false));
        AssertPasswordOriginal(Assert.IsType<PdfForm>(builder.GetForm(token)));
        AssertPasswordOriginal(snapshot);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearingInheritedValueDoesNotExposeTheAncestorValue(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = Builder();
        await Import(builder, "I42", "inheritance.pdf", asynchronous);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        builder.FillForm([new PdfFormTextUpdate("parent.child", null)],
            Appearance(Font(builder), "parent.child", replace: true), token);
        foreach (var form in new[] { Assert.IsType<PdfForm>(builder.GetForm(token)), await Reopen(await Save(builder, asynchronous), asynchronous) })
        {
            var field = Text(form, "parent.child");
            Assert.Null(field.Value);
            Assert.Equal("Inherited default", field.DefaultValue);
            Assert.Equal(80, field.MaximumLength);
            Assert.Equal(PdfFormQuadding.Right, field.Quadding);
            Assert.Equal(1, Assert.Single(field.Widgets).PageIndex);
            Assert.True(field.Widgets[0].HasNormalAppearance);
        }
        Assert.Equal("Inherited value", Text(snapshot, "parent.child").Value);
    }

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 2, MaxIndirectObjects = 256,
        MaxFormFields = 64, MaxFormWidgets = 64, MaxFormDepth = 16, MaxFormOptions = 256,
        MaxFormTextBytes = 65536, MaxFormAppearanceBytes = 65536, MaxFormNodes = 4096,
        MaxContentBytesPerStream = 1048576, MaxAccountedStorageBytes = 33554432,
        MaxWorkPerOperation = 50000000, MaxLifetimeWork = 250000000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfFont Font(PdfDocumentBuilder builder)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        return builder.EmbedTrueTypeFont(source, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full },
            TestContext.Current.CancellationToken);
    }

    private static PdfFormAppearanceOptions Appearance(PdfFont font, string name, bool regenerate = false, bool replace = false) => new()
    {
        FieldNames = regenerate ? [name] : null, ReplaceNativeAppearance = replace,
        Styles = [new(name) { TextStyle = new(font, 8, .1m, .2m, .4m) }]
    };

    private static async Task Import(PdfDocumentBuilder builder, string family, string fixture, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("The repository fixture root is missing.");
        using var source = File.OpenRead(Path.Combine(root.FullName, "samples", "OpenNetPdf.Samples.Web", "Fixtures", family, fixture));
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, cancellationToken: token)
            : PdfDocument.Open(source, cancellationToken: token);
        var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 262144, MaxClosureObjects = 256, MaxReferenceDepth = 32 };
        if (asynchronous) await builder.ImportPagesAsync(reader, [0, 1], options, token);
        else builder.ImportPages(reader, [0, 1], options, token);
        // Reader and file close here, before the caller obtains snapshots or edits.
    }

    private static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None };
        if (asynchronous) await builder.SaveAsync(output, options, TestContext.Current.CancellationToken);
        else builder.Save(output, options, TestContext.Current.CancellationToken);
        return output.ToArray();
    }

    private static async Task<PdfForm> Reopen(byte[] pdf, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream(pdf, writable: false);
        // Match the existing shared native-appearance consumer's bounded work
        // profile (FormAppearanceSampleOptions.Open), without changing defaults.
        var options = new PdfOpenOptions { MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000 };
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, options, token)
            : PdfDocument.Open(source, options, token);
        return Assert.IsType<PdfForm>(asynchronous ? await reader.GetFormAsync(token) : reader.GetForm(token));
    }

    private static PdfTextFieldInfo Text(PdfForm form, string name) =>
        Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields, field => field.FullName == name));

    private static void AssertNativeText(PdfForm form, string value)
    {
        var field = Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields));
        Assert.Equal("profile.name", field.FullName);
        Assert.Equal(value, field.Value);
        Assert.Equal("Reset", field.DefaultValue);
        Assert.Equal(PdfFormQuadding.Center, field.Quadding);
        Assert.Equal(200, field.MaximumLength);
        Assert.Equal(new[] { 0, 1 }, field.Widgets.Select(widget => widget.PageIndex));
        Assert.All(field.Widgets, widget =>
        {
            Assert.Equal(new PdfPageBox(30, 500, 350, 600), widget.Rectangle);
            Assert.True(widget.HasNormalAppearance);
            Assert.False(widget.NormalAppearanceIsStateDictionary);
        });
    }

    private static void AssertPasswordOriginal(PdfForm form)
    {
        Assert.Equal(4, form.Fields.Count);
        Assert.All(form.Fields, field => AssertPasswordOriginalField(Assert.IsType<PdfTextFieldInfo>(field)));
    }

    private static void AssertPasswordOriginalField(PdfTextFieldInfo field)
    {
        Assert.True(field.Flags.HasFlag(PdfFormFieldFlags.Password));
        Assert.Null(field.Value);
        Assert.Null(field.DefaultValue);
        Assert.Null(field.RichText);
        Assert.Equal(field.FullName == "password-rich", field.ValueRedacted);
        Assert.Equal(field.FullName == "password-rich", field.DefaultValueRedacted);
        Assert.Equal(field.FullName != "password-no-rich-data", field.RichTextRedacted);
    }

    private static void AssertUnsupported(PdfException error, string operation)
    {
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.Equal(operation, error.Operation);
        Assert.Null(error.LimitName);
    }
}
