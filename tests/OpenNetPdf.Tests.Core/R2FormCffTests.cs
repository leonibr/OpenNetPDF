using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormCffTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RichFillPreservesFlagsAndDefaultsAndCannotPublishAnInconsistentRichValue(bool originallyRich)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
            { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 });
        builder.AddPage(new(612, 792));
        using var source = File.OpenRead(Fixture());
        var font = builder.EmbedOpenTypeFont(source, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        builder.SetForm(new([new PdfTextFieldDefinition("rich", new(font))
        {
            Value = "Before", DefaultValue = "Reset",
            RichText = originallyRich ? Rich("Before", 12) : null, Widgets = [new(0, new(30, 600, 500, 720))]
        }]), token);
        var original = Assert.IsType<PdfForm>(builder.GetForm(token));
        PdfFormFieldFlags expectedFlags = originallyRich ? PdfFormFieldFlags.RichText : PdfFormFieldFlags.None;
        builder.FillForm([new PdfFormTextUpdate("rich", "After", Rich("After", 12))], new()
            { Styles = [new("rich") { TextStyle = new(font), RichTextFontFamily = "Demo" }] }, token);
        var filled = Assert.IsType<PdfTextFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields));
        Assert.Equal(expectedFlags, filled.Flags); Assert.Equal("After", filled.Value); Assert.Equal("Reset", filled.DefaultValue);
        Assert.Equal(Rich("After", 12), filled.RichText);
        byte[] before = await R2FormFillTests.Save(builder, false);
        var reopenedRich = Assert.IsType<PdfTextFieldInfo>(Assert.Single((await R2FormFillTests.Read(before, true)).Fields));
        Assert.Equal(expectedFlags, reopenedRich.Flags); Assert.Equal("After", reopenedRich.Value);
        Assert.Equal("Reset", reopenedRich.DefaultValue); Assert.Equal(Rich("After", 12), reopenedRich.RichText);
        var plainStyle = new PdfFormAppearanceOptions { Styles = [new("rich") { TextStyle = new(font) }] };
        if (originallyRich)
        {
            var error = Assert.Throws<ArgumentException>(() => builder.FillForm([new PdfFormTextUpdate("rich", "Plain")], plainStyle, token));
            Assert.Equal("updates", error.ParamName); Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        }
        else
        {
            builder.FillForm([new PdfFormTextUpdate("rich", "Plain")], plainStyle, token);
            var plain = Assert.IsType<PdfTextFieldInfo>(Assert.Single((await R2FormFillTests.Read(await R2FormFillTests.Save(builder, true), true)).Fields));
            Assert.Equal(expectedFlags, plain.Flags); Assert.Equal("Plain", plain.Value); Assert.Null(plain.RichText);
        }
        builder.FillForm([new PdfFormTextUpdate("rich", null)], plainStyle, token);
        var cleared = Assert.IsType<PdfTextFieldInfo>(Assert.Single((await R2FormFillTests.Read(await R2FormFillTests.Save(builder, true), true)).Fields));
        Assert.Equal(expectedFlags, cleared.Flags); Assert.Null(cleared.Value); Assert.Null(cleared.RichText); Assert.Equal("Reset", cleared.DefaultValue);
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(original.Fields)).Value);
        Assert.Equal("After", filled.Value); Assert.Equal(Rich("After", 12), filled.RichText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BasicRichCffTextReopensWithoutReadingTheWholeFontForEveryGlyph(bool asynchronous)
    {
        const string expected = "A complete mapped ASCII rich value";
        byte[] pdf = Create(expected, 12);
        var token = TestContext.Current.CancellationToken;
        using var input = new MemoryStream(pdf, writable: false);
        // Existing form sample limits, including its unchanged 8 MiB lifetime content cap.
        var options = OpenOptions();
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, options, token) : PdfDocument.Open(input, options, token);
        var form = Assert.IsType<PdfForm>(asynchronous ? await reader.GetFormAsync(token) : reader.GetForm(token));
        var field = Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields));
        Assert.Equal(expected, field.Value); Assert.Equal("Reset", field.DefaultValue);
        Assert.Contains(expected, Assert.IsType<PdfFormRichText>(field.RichText).Xml, StringComparison.Ordinal);
        Assert.All(field.Widgets, widget => Assert.True(widget.HasNormalAppearance));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReusedBasicCffMetadataStillAdmitsEveryCharacterMapUse(bool asynchronous)
    {
        byte[] pdf = Create(new string('A', 700), 1);
        var token = TestContext.Current.CancellationToken;
        using var input = new MemoryStream(pdf, writable: false);
        PdfException error;
        if (asynchronous) error = await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(input, OpenOptions(), token));
        else error = Assert.Throws<PdfException>(() => PdfDocument.Open(input, OpenOptions(), token));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxCMapEntries", error.LimitName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DistinctCffFontsWithIdenticalNamesCannotBorrowDescriptorAdmission(bool asynchronous)
    {
        byte[] valid = PlainCff(twoFonts: true);
        string pdf = Encoding.Latin1.GetString(valid);
        const string metric = "/StemV ";
        int first = pdf.IndexOf(metric, StringComparison.Ordinal);
        int second = pdf.IndexOf(metric, first + metric.Length, StringComparison.Ordinal);
        Assert.True(first >= 0 && second > first);
        int digit = second + metric.Length;
        Assert.InRange(pdf[digit], '0', '9');
        // Change one descriptor digit without changing offsets, program bytes or
        // the other same-name font. The real CFF program remains contradictory.
        var changed = valid.ToArray(); changed[digit] = pdf[digit] == '9' ? (byte)'8' : (byte)'9';
        var token = TestContext.Current.CancellationToken;
        using var input = new MemoryStream(changed, writable: false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token)
            : PdfDocument.Open(input, OpenOptions(), token);
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextAsync(0, cancellationToken: token))
            : Assert.Throws<PdfException>(() => reader.GetPageText(0, cancellationToken: token));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-013", error.FeatureId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CffProgramAdmissionReuseDoesNotWaivePerUseMappingLimits(bool asynchronous, bool codeUnits)
    {
        var token = TestContext.Current.CancellationToken;
        using var input = new MemoryStream(PlainCff(twoFonts: false), writable: false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token)
            : PdfDocument.Open(input, OpenOptions(), token);
        var limited = codeUnits ? new PdfTextExtractionOptions { MaxCMapEntries = 190, MaxCMapCodeUnits = 95 }
            : new PdfTextExtractionOptions { MaxCMapEntries = 95, MaxCMapCodeUnits = 190 };
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextAsync(0, limited, token))
            : Assert.Throws<PdfException>(() => reader.GetPageText(0, limited, token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal(codeUnits ? "MaxCMapCodeUnits" : "MaxCMapEntries", error.LimitName);
        var allowed = new PdfTextExtractionOptions { MaxCMapEntries = 190, MaxCMapCodeUnits = 190 };
        Assert.Equal("AA", (asynchronous ? await reader.GetPageTextAsync(0, allowed, token)
            : reader.GetPageText(0, allowed, token)).Text);
    }

    private static byte[] PlainCff(bool twoFonts)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
            { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 });
        using var source = File.OpenRead(Fixture());
        var first = builder.EmbedOpenTypeFont(source, cancellationToken: token);
        source.Position = 0;
        var second = twoFonts ? builder.EmbedOpenTypeFont(source, cancellationToken: token) : first;
        var page = builder.AddPage(new(612, 792));
        page.DrawText(first, "A", 30, 700, 12, token);
        page.DrawText(second, "A", 50, 700, 12, token);
        using var output = new MemoryStream(); builder.Save(output, new PdfSaveOptions { LeaveOpen = true }, token);
        return output.ToArray();
    }

    private static byte[] Create(string value, int size)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
            { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 });
        builder.AddPage(new(1200, 792)); builder.AddPage(new(1200, 792));
        using var source = File.OpenRead(Fixture());
        var font = builder.EmbedOpenTypeFont(source, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        var rich = Rich(value, size);
        builder.SetForm(new([new PdfTextFieldDefinition("rich", new(font, size))
        {
            Value = value, DefaultValue = "Reset", RichText = rich,
            Widgets = [new(0, new(30, 600, 1130, 720)), new(1, new(30, 600, 1130, 720))]
        }]), token);
        builder.RegenerateFormAppearances(new()
            { Styles = [new("rich") { TextStyle = new(font, size), RichTextFontFamily = "Demo" }] }, token);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { LeaveOpen = true }, token);
        return output.ToArray();
    }
    private static PdfOpenOptions OpenOptions() => new()
    {
        MaxContentBytesPerStream = 1_048_576, MaxLifetimeContentBytes = 8_388_608,
        MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000
    };
    private static PdfFormRichText Rich(string value, int size) => new(
        "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\""
        + " xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>" + value + "</p></body>",
        "font:normal normal " + size + "pt Demo;color:#102030");
    private static string Fixture()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props"))) directory = directory.Parent;
        return Path.Combine((directory ?? throw new InvalidOperationException("Repository fixture root missing.")).FullName,
            "samples", "OpenNetPdf.Samples.Web", "Fixtures", "I43", "AMFormSans-Regular.otf");
    }
}
