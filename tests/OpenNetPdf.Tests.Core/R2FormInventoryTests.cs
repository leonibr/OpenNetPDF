using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormInventoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SevenFieldKindsRetainIndependentValuesWidgetsAndDetachedSnapshots(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        PdfForm authored;
        byte[] pdf;
        using (var builder = PdfDocumentBuilder.Create())
        {
            builder.AddPage(new(612, 792));
            builder.AddPage(new(612, 792));
            using var fontSource = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
            var font = asynchronous
                ? await builder.EmbedTrueTypeFontAsync(fontSource, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token)
                : builder.EmbedTrueTypeFont(fontSource, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
            var style = new PdfFormTextStyle(font);
            PdfFormChoiceOption[] choices = [new("a-id", "Alpha"), new("b-id", "Beta"), new("c-id", "Gamma")];
            builder.SetForm(new([
                new PdfTextFieldDefinition("profile.name", style)
                {
                    Value = "Current Ω", DefaultValue = "Reset value", MaximumLength = 40,
                    AlternateName = "Display name", MappingName = "export-name",
                    Widgets = [Widget()]
                },
                new PdfCheckBoxFieldDefinition("profile.consent", [new(Widget(), "Yes")])
                    { Value = "Yes", DefaultValue = "Off" },
                new PdfRadioFieldDefinition("profile.option", [new(Widget(), "First"), new(Widget(1), "Second")])
                    { Value = "Second", DefaultValue = "First" },
                new PdfPushButtonFieldDefinition("profile.action")
                    { Widgets = [new(0, new(30, 500, 180, 540)) { Caption = "Inert button" }] },
                new PdfComboBoxFieldDefinition("profile.combo", choices, style)
                    { Value = "Beta", DefaultValue = "Alpha", Widgets = [Widget()] },
                new PdfListBoxFieldDefinition("profile.list", choices, style)
                {
                    MultiSelect = true, SelectedIndexes = [0, 2], DefaultSelectedIndexes = [1],
                    TopIndex = 1, Widgets = [Widget()]
                },
                new PdfUnsignedSignatureFieldDefinition("profile.signature")
                    { Widgets = [new(1, new(30, 450, 30, 450))] }
            ]), token);
            authored = Assert.IsType<PdfForm>(builder.GetForm(token));
            using var output = new MemoryStream();
            var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None };
            if (asynchronous) await builder.SaveAsync(output, options, token);
            else builder.Save(output, options, token);
            pdf = output.ToArray();
        }

        PdfForm reopened;
        using (var source = new MemoryStream(pdf, writable: false))
        {
            await using var reader = asynchronous
                ? await PdfDocument.OpenAsync(source, new PdfOpenOptions { LeaveOpen = true }, token)
                : PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, token);
            reopened = Assert.IsType<PdfForm>(asynchronous
                ? await reader.GetFormAsync(token) : reader.GetForm(token));
        }

        // Literal expectations from the authored contract, checked after both owners close.
        AssertSevenKinds(authored);
        AssertSevenKinds(reopened);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AbsentAndPresentEmptyFormsRemainDistinctAfterSave(bool present, bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        if (present) builder.SetForm(new([]), token);
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true };
        if (asynchronous) await builder.SaveAsync(output, options, token);
        else builder.Save(output, options, token);
        output.Position = 0;
        await using var reader = await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token);
        var form = await reader.GetFormAsync(token);
        if (present)
        {
            Assert.Empty(Assert.IsType<PdfForm>(form).Fields);
            Assert.Empty(form!.Hierarchy);
        }
        else Assert.Null(form);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WidgetlessButtonWithoutPageContentSavesAndReopens(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        builder.SetForm(new([new PdfCheckBoxFieldDefinition("data", []) { Value = null, DefaultValue = "Off" }]), token);
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true };
        if (asynchronous) await builder.SaveAsync(output, options, token);
        else builder.Save(output, options, token);
        output.Position = 0;
        await using var reader = await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token);
        var field = Assert.IsType<PdfCheckBoxFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(await reader.GetFormAsync(token)).Fields));
        Assert.Equal("data", field.FullName);
        Assert.Null(field.Value);
        Assert.Equal("Off", field.DefaultValue);
        Assert.Empty(field.Widgets);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RichMetadataAndAdmittedWidgetSnapshotSurviveCallerMutationAndOwnerDisposal(bool asynchronous)
    {
        const string xml = "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>Rich text</p></body>";
        const string style = "font:normal normal 12pt ABeeZee";
        var token = TestContext.Current.CancellationToken;
        byte[] pdf;
        PdfForm snapshot;
        using (var builder = PdfDocumentBuilder.Create())
        {
            builder.AddPage(new(612, 792));
            using var fontSource = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
            var font = builder.EmbedTrueTypeFont(fontSource, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
            PdfFormWidgetDefinition[] widgets = [Widget()];
            builder.SetForm(new([new PdfTextFieldDefinition("notes", new(font))
            {
                Value = "Independent plain fallback", DefaultValue = "Independent reset",
                RichText = new(xml, style), Widgets = widgets
            }]), token);
            snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
            widgets[0] = new(0, new(1, 2, 3, 4));
            using var output = new MemoryStream();
            if (asynchronous) await builder.SaveAsync(output, new PdfSaveOptions { LeaveOpen = true }, token);
            else builder.Save(output, new PdfSaveOptions { LeaveOpen = true }, token);
            pdf = output.ToArray();
        }
        using var source = new MemoryStream(pdf, writable: false);
        PdfForm reopened;
        await using (var reader = await PdfDocument.OpenAsync(source, new PdfOpenOptions { LeaveOpen = true }, token))
            reopened = Assert.IsType<PdfForm>(await reader.GetFormAsync(token));
        foreach (var form in new[] { snapshot, reopened })
        {
            var field = Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields));
            Assert.Equal("Independent plain fallback", field.Value);
            Assert.Equal("Independent reset", field.DefaultValue);
            Assert.Equal(new PdfFormRichText(xml, style), field.RichText);
            Assert.True(field.Flags.HasFlag(PdfFormFieldFlags.RichText));
            Assert.Equal(new PdfPageBox(30, 650, 300, 710), Assert.Single(field.Widgets).Rectangle);
        }
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("prefix")]
    [InlineData("state")]
    public void InvalidReplacementLeavesTheOriginalFormAndSerializedOutputIntact(string invalid)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.SetForm(new([Check("original")]), token);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var before = Save(builder);
        var candidate = invalid switch
        {
            "duplicate" => new PdfFormDefinition([Check("other"), Check("other")]),
            "prefix" => new PdfFormDefinition([Check("parent"), Check("parent.child")]),
            _ => new PdfFormDefinition([new PdfCheckBoxFieldDefinition("other", [new(Widget(), "Yes")])
                { Value = "Missing" }])
        };
        var error = Assert.Throws<ArgumentException>(() => builder.SetForm(candidate, token));
        Assert.Equal("form", error.ParamName);
        AssertOriginal(builder.GetForm(token));
        AssertOriginal(snapshot);
        Assert.Equal(before, Save(builder));
    }

    [Theory]
    [InlineData(false, "MaxFormFields")]
    [InlineData(true, "MaxFormWidgets")]
    public void CandidateQuotaFailureLeavesTheAdmittedFormIntact(bool widgets, string limit)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFormFields = 1, MaxFormWidgets = 1 });
        builder.AddPage(new(612, 792));
        builder.SetForm(new([Check("original")]), token);
        var before = Save(builder);
        var candidate = widgets
            ? new PdfFormDefinition([new PdfCheckBoxFieldDefinition("other", [new(Widget(), "Yes"), new(Widget(), "Yes")])])
            : new PdfFormDefinition([Check("one"), Check("two")]);
        var error = Assert.Throws<PdfException>(() => builder.SetForm(candidate, token));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("SetForm", error.Operation);
        Assert.Equal(limit, error.LimitName);
        AssertOriginal(builder.GetForm(token));
        Assert.Equal(before, Save(builder));
    }

    [Fact]
    public void PreCancelledRemovalKeepsTheFormAndItsPreviousSnapshot()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.SetForm(new([Check("original")]), token);
        var snapshot = builder.GetForm(token);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => builder.SetForm(null, cancellation.Token));
        AssertOriginal(builder.GetForm(token));
        builder.SetForm(null, token);
        Assert.Null(builder.GetForm(token));
        AssertOriginal(snapshot);
    }

    private static PdfCheckBoxFieldDefinition Check(string name) => new(name, [new(Widget(), "Yes")])
        { Value = "Yes", DefaultValue = "Off" };

    private static void AssertOriginal(PdfForm? form)
    {
        var field = Assert.IsType<PdfCheckBoxFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(form).Fields));
        Assert.Equal("original", field.FullName);
        Assert.Equal("Yes", field.Value);
        Assert.Equal("Off", field.DefaultValue);
        Assert.Equal("Yes", Assert.Single(field.Widgets).AppearanceState);
    }

    private static byte[] Save(PdfDocumentBuilder builder)
    {
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None },
            TestContext.Current.CancellationToken);
        return output.ToArray();
    }

    private static PdfFormWidgetDefinition Widget(int page = 0) => new(page, new(30, 650, 300, 710));

    private static void AssertSevenKinds(PdfForm form)
    {
        Assert.Equal(7, form.Fields.Count);
        Assert.Equal(8, form.Hierarchy.Count);
        var parent = Assert.Single(form.Hierarchy, node => !node.IsTerminal);
        Assert.Equal("profile", parent.FullName);
        Assert.Null(parent.ParentIndex);
        Assert.Equal(7, parent.ChildIndexes.Count);
        foreach (var field in form.Fields)
        {
            var node = form.Hierarchy[field.HierarchyIndex];
            Assert.Equal(field.FullName, node.FullName);
            Assert.True(node.IsTerminal);
            Assert.Equal(parent.Index, node.ParentIndex);
        }
        Assert.Equal(1u, form.SignatureFlags);
        Assert.True(form.NeedAppearances);
        var fields = form.Fields.ToDictionary(field => field.FullName);
        var text = Assert.IsType<PdfTextFieldInfo>(fields["profile.name"]);
        Assert.Equal("Current Ω", text.Value);
        Assert.Equal("Reset value", text.DefaultValue);
        Assert.Equal(40, text.MaximumLength);
        Assert.Equal("Display name", text.AlternateName);
        Assert.Equal("export-name", text.MappingName);
        Assert.False(text.ValueRedacted);
        var textWidget = Assert.Single(text.Widgets);
        Assert.Equal(0, textWidget.PageIndex);
        Assert.Equal(new PdfPageBox(30, 650, 300, 710), textWidget.Rectangle);
        Assert.False(textWidget.HasNormalAppearance);
        var checkbox = Assert.IsType<PdfCheckBoxFieldInfo>(fields["profile.consent"]);
        Assert.Equal("Yes", checkbox.Value);
        Assert.Equal("Off", checkbox.DefaultValue);
        var checkboxWidget = Assert.Single(checkbox.Widgets);
        Assert.Equal("Yes", checkboxWidget.AppearanceState);
        Assert.Equal("Yes", checkboxWidget.OnStateName);
        Assert.Equal(new[] { "Off", "Yes" }, checkboxWidget.NormalAppearanceStates.Order());
        Assert.True(checkboxWidget.HasNormalAppearance);
        var radio = Assert.IsType<PdfRadioFieldInfo>(fields["profile.option"]);
        Assert.Equal("Second", radio.Value);
        Assert.Equal("First", radio.DefaultValue);
        Assert.Equal(new[] { 0, 1 }, radio.Widgets.Select(widget => widget.PageIndex));
        Assert.Equal(new[] { "Off", "Second" }, radio.Widgets.Select(widget => widget.AppearanceState));
        var push = Assert.IsType<PdfPushButtonFieldInfo>(fields["profile.action"]);
        Assert.Equal("Inert button", Assert.Single(push.Widgets).Caption);
        var combo = Assert.IsType<PdfComboBoxFieldInfo>(fields["profile.combo"]);
        Assert.Equal("Beta", combo.Value);
        Assert.Equal("Alpha", combo.DefaultValue);
        Assert.Equal(new[] { "a-id", "b-id", "c-id" }, combo.Options.Select(option => option.ExportValue));
        Assert.False(combo.Editable);
        var list = Assert.IsType<PdfListBoxFieldInfo>(fields["profile.list"]);
        Assert.True(list.MultiSelect);
        Assert.Equal(new[] { 0, 2 }, list.SelectedIndexes);
        Assert.Equal(new[] { 1 }, list.DefaultSelectedIndexes);
        Assert.Equal(new[] { "Alpha", "Gamma" }, list.Value);
        Assert.Equal(new[] { "Beta" }, list.DefaultValue);
        Assert.Equal(1, list.TopIndex);
        var signature = Assert.IsType<PdfUnsignedSignatureFieldInfo>(fields["profile.signature"]);
        var signatureWidget = Assert.Single(signature.Widgets);
        Assert.Equal(1, signatureWidget.PageIndex);
        Assert.Equal(new PdfPageBox(30, 450, 30, 450), signatureWidget.Rectangle);
        Assert.False(signatureWidget.HasNormalAppearance);
    }
}
