using System.Collections;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormFailureTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateWidgetFitFailureDiscardsStagedArtworkAndNewFontUses(bool regenerate)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFonts = 2 });
        builder.AddPage(new(612, 792));
        var originalFont = R2FormFillTests.Font(builder); var replacementFont = R2FormFillTests.Font(builder);
        builder.SetForm(new([
            new PdfTextFieldDefinition("first", new(originalFont)) { Value = "Before", DefaultValue = "Reset first", Widgets = [Widget()] },
            new PdfTextFieldDefinition("last", new(originalFont)) { Value = "Before", DefaultValue = "Reset last", Widgets = [Widget()] }
        ]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var before = await R2FormFillTests.Save(builder, false);
        var options = new PdfFormAppearanceOptions { Styles = [new("first") { TextStyle = new(replacementFont, 12) },
            new("last") { TextStyle = new(originalFont, regenerate ? 1000 : 12) }] };
        // First widget fits and stages a new owned font/resource; the last cannot fit.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            PdfException error = regenerate
                ? Assert.Throws<PdfException>(() => builder.RegenerateFormAppearances(options, token))
                : Assert.Throws<PdfException>(() => builder.FillForm([new PdfFormTextUpdate("first", "Staged"),
                    new PdfFormTextUpdate("last", new string('W', 100))], options, token));
            Unsupported(error, regenerate ? "RegenerateFormAppearances" : "FillForm");
            Assert.Equal(before, await R2FormFillTests.Save(builder, true));
            Assert.All(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields, field => Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(field).Value));
            Assert.All(snapshot.Fields, field => Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(field).Value));
        }
        builder.FillForm([new PdfFormTextUpdate("first", "After")], new()
            { Styles = [new("first") { TextStyle = new(replacementFont) }] }, token);
        var reopened = await R2FormFillTests.Read(await R2FormFillTests.Save(builder, true), true);
        Assert.Equal("After", Assert.IsType<PdfTextFieldInfo>(Assert.Single(reopened.Fields, f => f.FullName == "first")).Value);
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(reopened.Fields, f => f.FullName == "last")).Value);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("check")]
    [InlineData("radio")]
    [InlineData("combo")]
    [InlineData("list")]
    public async Task ReadOnlyValuesRefuseChangesButAllowRegeneration(string kind)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        var font = R2FormFillTests.Font(builder);
        builder.SetForm(new([Definition(kind, font, PdfFormFieldFlags.ReadOnly)]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var before = await R2FormFillTests.Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.FillForm([Update(kind)], cancellationToken: token));
        Unsupported(error, "FillForm");
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        Assert.True(Assert.Single(snapshot.Fields).Flags.HasFlag(PdfFormFieldFlags.ReadOnly));
        builder.RegenerateFormAppearances(cancellationToken: token);
        Assert.All(Assert.Single((await R2FormFillTests.Read(await R2FormFillTests.Save(builder, true), true)).Fields).Widgets,
            widget => Assert.True(widget.HasNormalAppearance));
    }

    [Theory]
    [InlineData("text", PdfFormWidgetFlags.LockedContents)]
    [InlineData("check", PdfFormWidgetFlags.LockedContents)]
    [InlineData("combo", PdfFormWidgetFlags.LockedContents)]
    [InlineData("list", PdfFormWidgetFlags.LockedContents)]
    [InlineData("radio", PdfFormWidgetFlags.LockedContents)]
    [InlineData("text", PdfFormWidgetFlags.Locked)]
    [InlineData("check", PdfFormWidgetFlags.Locked)]
    public async Task ProtectedWidgetsKeepPriorSerializedState(string kind, PdfFormWidgetFlags flags)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        var font = R2FormFillTests.Font(builder);
        builder.SetForm(new([Definition(kind, font, PdfFormFieldFlags.None, flags)]), token);
        var before = await R2FormFillTests.Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.RegenerateFormAppearances(cancellationToken: token));
        Unsupported(error, "RegenerateFormAppearances");
        if (flags == PdfFormWidgetFlags.LockedContents)
            Unsupported(Assert.Throws<PdfException>(() => builder.FillForm([Update(kind)], cancellationToken: token)), "FillForm");
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        if (flags == PdfFormWidgetFlags.Locked)
        {
            builder.FillForm([Update(kind)], cancellationToken: token); // Locked alone allows an actual value change.
            Assert.All(Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields).Widgets, w => Assert.True(w.HasNormalAppearance));
        }
    }

    [Theory]
    [InlineData("foreign-primary")]
    [InlineData("foreign-unused-fallback")]
    [InlineData("foreign-unused-bold")]
    [InlineData("duplicate-style")]
    [InlineData("unselected-style")]
    [InlineData("widget-index")]
    [InlineData("invalid-profile")]
    [InlineData("fill-selection")]
    public async Task InvalidStyleAdmissionPreservesExistingAppearanceAndFontResources(string invalid)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        using var foreign = PdfDocumentBuilder.Create();
        var font = R2FormFillTests.Font(builder); var other = R2FormFillTests.Font(foreign);
        builder.SetForm(new([Definition("text", font)]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var before = await R2FormFillTests.Save(builder, false);
        PdfFormAppearanceStyle style = invalid switch
        {
            "foreign-primary" => new("target") { TextStyle = new(other) },
            "foreign-unused-fallback" => new("target") { TextStyle = new(font), FallbackFonts = [other] },
            "foreign-unused-bold" => new("target") { TextStyle = new(font), BoldFont = other },
            "unselected-style" => new("missing") { TextStyle = new(font) },
            "widget-index" => new("target") { TextStyle = new(font), WidgetIndex = 1 },
            "invalid-profile" => new("target") { TextStyle = new(font), Profile = (PdfParagraphTextProfile)999 },
            _ => new("target") { TextStyle = new(font) }
        };
        var appearance = new PdfFormAppearanceOptions
        {
            Styles = invalid == "duplicate-style" ? [style, style] : [style],
            FieldNames = invalid == "fill-selection" ? ["target"] : null
        };
        var error = Assert.ThrowsAny<ArgumentException>(() => builder.FillForm([Update("text")], appearance, token));
        Assert.Equal("options", error.ParamName);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields)).Value);
        builder.FillForm([Update("text")], cancellationToken: token);
        Assert.Equal("After", Assert.IsType<PdfTextFieldInfo>(Assert.Single((await R2FormFillTests.Read(await R2FormFillTests.Save(builder, true), true)).Fields)).Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FormResourceLimitsRejectTheCandidateWithoutChangingTheAdmittedForm(bool appearance)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(appearance ? new PdfBuildOptions { MaxFormAppearanceBytes = 64 }
            : new PdfBuildOptions { MaxFormTextBytes = 256 });
        builder.AddPage(new(612, 792)); var font = R2FormFillTests.Font(builder);
        builder.SetForm(new([new PdfTextFieldDefinition("target", new(font))
            { Value = "Before", DefaultValue = "Reset", Widgets = appearance ? [Widget()] : [] }]), token);
        var before = await R2FormFillTests.Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.FillForm(
            [new PdfFormTextUpdate("target", appearance ? "After" : new string('A', 200))], cancellationToken: token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("FillForm", error.Operation); Assert.Equal(appearance ? "MaxFormAppearanceBytes" : "MaxFormTextBytes", error.LimitName);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields)).Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationDuringCallerAdmissionAndBeforeRegenerationKeepsThePreviousCandidate(bool duringAdmission)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        var font = R2FormFillTests.Font(builder);
        builder.SetForm(new([Definition("text", font)]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token)); var before = await R2FormFillTests.Save(builder, false);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (duringAdmission)
            Assert.ThrowsAny<OperationCanceledException>(() => builder.FillForm(new CancelOnRead(cancellation), cancellationToken: cancellation.Token));
        else
        {
            cancellation.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => builder.RegenerateFormAppearances(cancellationToken: cancellation.Token));
        }
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(snapshot.Fields)).Value);
        builder.FillForm([Update("text")], cancellationToken: token);
        Assert.Equal("After", Assert.IsType<PdfTextFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields)).Value);
    }

    private sealed class CancelOnRead(CancellationTokenSource cancellation) : IReadOnlyList<PdfFormFieldUpdate>
    {
        public int Count => 1;
        public PdfFormFieldUpdate this[int index] { get { cancellation.Cancel(); return Update("text"); } }
        public IEnumerator<PdfFormFieldUpdate> GetEnumerator() { yield return this[0]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static PdfFormWidgetDefinition Widget(PdfFormWidgetFlags flags = PdfFormWidgetFlags.Print) => new(0, new(30, 600, 400, 720)) { Flags = flags };
    private static PdfFormFieldDefinition Definition(string kind, PdfFont font, PdfFormFieldFlags flags = PdfFormFieldFlags.None,
        PdfFormWidgetFlags widgetFlags = PdfFormWidgetFlags.Print)
    {
        var widget = Widget(widgetFlags); PdfFormChoiceOption[] choices = [new("a-id", "Alpha"), new("b-id", "Beta")];
        return kind switch
        {
            "check" => new PdfCheckBoxFieldDefinition("target", [new(widget, "Yes")]) { Flags = flags },
            "radio" => new PdfRadioFieldDefinition("target", [new(widget, "First"), new(widget, "Second")]) { Value = "First", Flags = flags },
            "combo" => new PdfComboBoxFieldDefinition("target", choices, new(font)) { Value = "Alpha", Flags = flags, Widgets = [widget] },
            "list" => new PdfListBoxFieldDefinition("target", choices, new(font)) { SelectedIndexes = [0], Flags = flags, Widgets = [widget] },
            _ => new PdfTextFieldDefinition("target", new(font)) { Value = "Before", DefaultValue = "Reset", Flags = flags, Widgets = [widget] }
        };
    }
    private static PdfFormFieldUpdate Update(string kind) => kind switch
    {
        "check" => new PdfFormCheckBoxUpdate("target", "Yes"), "radio" => new PdfFormRadioUpdate("target", 1),
        "combo" => new PdfFormComboBoxUpdate("target", "Beta"), "list" => new PdfFormListBoxUpdate("target", [1]),
        _ => new PdfFormTextUpdate("target", "After")
    };
    private static void Unsupported(PdfException error, string operation)
    { Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-041", error.FeatureId); Assert.Equal(operation, error.Operation); Assert.Null(error.LimitName); }
}
