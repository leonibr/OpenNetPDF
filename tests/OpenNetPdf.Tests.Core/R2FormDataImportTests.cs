using System.Globalization;
using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormDataImportTests
{
    private const string XfdfNamespace = "http://ns.adobe.com/xfdf/";
    private const string RichStyle = "font-family:ABeeZee;font-size:12pt";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf, false)]
    [InlineData(PdfFormDataFormat.Fdf, true)]
    [InlineData(PdfFormDataFormat.Xfdf, false)]
    [InlineData(PdfFormDataFormat.Xfdf, true)]
    public async Task IndependentRecordsApplyAllSevenKindsOnceAndKeepDefaultsAndUnrelatedArtwork(PdfFormDataFormat format, bool asynchronous)
    {
        using var builder = Target(out var font);
        var original = Form(builder);
        byte[] data = format == PdfFormDataFormat.Fdf
            ? Fdf(Leaf("list", "/Opt [(A) (B) (C)] /V [(A) (C)]") + Leaf("text", "/V (B)")
                + Leaf("check", "/V /Off") + Leaf("radio", "/V /Two") + Leaf("combo", "/Opt [(A) (B) (C)] /V (B)")
                + Leaf("rich", "/V (B) /RV " + Hex(Rich("B"))) + Leaf("push") + Leaf("signature"))
            : Xfdf(Field("list", "<value>A</value><value>C</value>") + Field("text", "<value>B</value>")
                + Field("check", "<value>Off</value>") + Field("radio", "<value>Two</value>")
                + Field("combo", "<value>B</value>") + Field("rich", "<value>B</value><value-richtext>" + Rich("B") + "</value-richtext>")
                + Field("push") + Field("signature"));
        var input = new ShortInput(data, asynchronous);
        var report = await Import(builder, input, format, asynchronous, Options(font));
        Assert.Equal(new[] { "list", "text", "check", "radio", "combo", "rich" }, report.AppliedFieldNames);
        Assert.Equal(new[] { "push", "signature" }, report.UnchangedFieldNames);
        Assert.Equal(data.Length, report.BytesRead); Assert.False(input.Closed);
        Assert.True(asynchronous ? input.AsyncReads > 0 : input.SyncReads > 0);
        var current = Form(builder);
        Assert.Equal("B", Get<PdfTextFieldInfo>(current, "text").Value);
        Assert.Equal("C", Get<PdfTextFieldInfo>(current, "text").DefaultValue);
        Assert.Equal("Off", Get<PdfCheckBoxFieldInfo>(current, "check").Value);
        Assert.Equal("Off", Assert.Single(Get<PdfCheckBoxFieldInfo>(current, "check").Widgets).AppearanceState);
        var radio = Get<PdfRadioFieldInfo>(current, "radio");
        Assert.Equal("Two", radio.Value); Assert.Equal(new[] { "Off", "Two" }, radio.Widgets.Select(w => w.AppearanceState));
        Assert.Equal("One", radio.DefaultValue);
        Assert.Equal("B", Get<PdfComboBoxFieldInfo>(current, "combo").Value);
        var list = Get<PdfListBoxFieldInfo>(current, "list");
        Assert.Equal(new[] { 0, 2 }, list.SelectedIndexes); Assert.Equal(1, list.TopIndex);
        Assert.Equal(new[] { 1 }, list.DefaultSelectedIndexes);
        Assert.Equal(new[] { "a-id", "b-id", "c-id" }, list.Options.Select(o => o.ExportValue));
        Assert.Equal("B", Get<PdfTextFieldInfo>(current, "rich").Value);
        Assert.Equal(RichStyle, Get<PdfTextFieldInfo>(current, "rich").RichText!.DefaultStyle);
        Assert.False(Assert.Single(Get<PdfTextFieldInfo>(current, "unrelated").Widgets).HasNormalAppearance);
        Assert.Equal("A", Get<PdfTextFieldInfo>(original, "text").Value);
        Assert.False(Assert.Single(Get<PdfTextFieldInfo>(original, "text").Widgets).HasNormalAppearance);
        await input.DisposeAsync(); Array.Fill(data, (byte)0);
        var saved = await R2FormFillTests.Save(builder, asynchronous);
        Assert.Equal(saved, await R2FormFillTests.Save(builder, !asynchronous));
        var reopened = await R2FormFillTests.Read(saved, asynchronous);
        Assert.Equal("B", Get<PdfTextFieldInfo>(reopened, "text").Value);
        Assert.Equal(new[] { 0, 2 }, Get<PdfListBoxFieldInfo>(reopened, "list").SelectedIndexes);
        Assert.Equal("A", Get<PdfTextFieldInfo>(original, "rich").Value);
        Assert.Equal(new[] { "list", "text", "check", "radio", "combo", "rich" }, report.AppliedFieldNames);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)report.AppliedFieldNames).Add("other"));
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf, false)]
    [InlineData(PdfFormDataFormat.Fdf, true)]
    [InlineData(PdfFormDataFormat.Xfdf, false)]
    [InlineData(PdfFormDataFormat.Xfdf, true)]
    public async Task NameOnlyPreservationAndExplicitClearingDoNotTouchAbsentFields(PdfFormDataFormat format, bool clear)
    {
        using var builder = Target(out var font);
        byte[] bytes = format == PdfFormDataFormat.Fdf
            ? Fdf(Leaf("text") + Leaf("check") + Leaf("radio") + Leaf("combo", "/Opt [(A) (B) (C)]")
                + Leaf("list", "/Opt [(A) (B) (C)]") + Leaf("rich") + Leaf("push") + Leaf("signature"))
            : Xfdf(Field("text") + Field("check") + Field("radio") + Field("combo") + Field("list") + Field("rich") + Field("push") + Field("signature"));
        using var input = new MemoryStream(bytes, false);
        var options = new PdfFormDataImportOptions
        {
            MissingValueBehavior = clear ? PdfFormDataMissingValueBehavior.ClearNamedFields : PdfFormDataMissingValueBehavior.Preserve,
            Appearances = clear ? Options(font).Appearances : new()
        };
        var before = await R2FormFillTests.Save(builder, false);
        var report = builder.ImportFormData(input, format, options, Token);
        if (!clear)
        {
            Assert.Empty(report.AppliedFieldNames);
            Assert.Equal(new[] { "text", "check", "radio", "combo", "list", "rich", "push", "signature" }, report.UnchangedFieldNames);
            Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        }
        else
        {
            Assert.Equal(new[] { "text", "check", "radio", "combo", "list", "rich" }, report.AppliedFieldNames);
            Assert.Equal(new[] { "push", "signature" }, report.UnchangedFieldNames);
            var form = Form(builder);
            Assert.Null(Get<PdfTextFieldInfo>(form, "text").Value); Assert.Null(Get<PdfTextFieldInfo>(form, "rich").RichText);
            Assert.Null(Get<PdfComboBoxFieldInfo>(form, "combo").Value); Assert.Empty(Get<PdfListBoxFieldInfo>(form, "list").SelectedIndexes);
            Assert.Null(Get<PdfCheckBoxFieldInfo>(form, "check").Value); Assert.Null(Get<PdfRadioFieldInfo>(form, "radio").Value);
            Assert.Equal("C", Get<PdfTextFieldInfo>(form, "text").DefaultValue);
        }
        Assert.Equal("A", Get<PdfTextFieldInfo>(Form(builder), "unrelated").Value);
        Assert.False(Assert.Single(Get<PdfTextFieldInfo>(Form(builder), "unrelated").Widgets).HasNormalAppearance);
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf, false)]
    [InlineData(PdfFormDataFormat.Fdf, true)]
    [InlineData(PdfFormDataFormat.Xfdf, false)]
    [InlineData(PdfFormDataFormat.Xfdf, true)]
    public async Task EqualAndExplicitEmptyValuesStillCountAsApplied(PdfFormDataFormat format, bool empty)
    {
        using var builder = Target(out var font);
        byte[] data = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("text", empty ? "/V ()" : "/V (A)"))
            : Xfdf(Field("text", empty ? "<value/>" : "<value>A</value>"));
        using var input = new MemoryStream(data, false);
        var result = await builder.ImportFormDataAsync(input, format, TextOptions(font), Token);
        Assert.Equal(new[] { "text" }, result.AppliedFieldNames); Assert.Empty(result.UnchangedFieldNames);
        Assert.Equal(empty ? "" : "A", Get<PdfTextFieldInfo>(Form(builder), "text").Value);
        Assert.True(Assert.Single(Get<PdfTextFieldInfo>(Form(builder), "text").Widgets).HasNormalAppearance);
    }

    [Fact]
    public void ExplicitFdfNullAndEmptyListClearWithoutMissingValueOption()
    {
        using var builder = Target(out var font);
        using var input = new MemoryStream(Fdf(Leaf("text", "/V null") + Leaf("check", "/V null") + Leaf("radio", "/V null")
            + Leaf("combo", "/Opt [(A) (B) (C)] /V null") + Leaf("list", "/Opt [(A) (B) (C)] /V []")), false);
        var result = builder.ImportFormData(input, PdfFormDataFormat.Fdf, new() { Appearances = new() { Styles = [new("text") { TextStyle = new(font) }, new("combo") { TextStyle = new(font) }, new("list") { TextStyle = new(font) }] } }, Token);
        Assert.Equal(new[] { "text", "check", "radio", "combo", "list" }, result.AppliedFieldNames);
        Assert.Null(Get<PdfTextFieldInfo>(Form(builder), "text").Value);
        Assert.Null(Get<PdfCheckBoxFieldInfo>(Form(builder), "check").Value);
        Assert.Empty(Get<PdfListBoxFieldInfo>(Form(builder), "list").SelectedIndexes);
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf)]
    [InlineData(PdfFormDataFormat.Xfdf)]
    public async Task EmptyInterchangeRequiresAFormButMakesNoAppearanceChanges(PdfFormDataFormat format)
    {
        byte[] data = format == PdfFormDataFormat.Fdf ? Fdf("") : Xfdf("");
        using var absent = PdfDocumentBuilder.Create(); absent.AddPage(new(612, 792));
        using var input = new MemoryStream(data, false);
        Assert.Throws<InvalidOperationException>(() => absent.ImportFormData(input, format, cancellationToken: Token));
        Assert.Equal(0, input.Position);
        using var populated = Target(out _); var before = await R2FormFillTests.Save(populated, false);
        using var good = new MemoryStream(data, false);
        var result = populated.ImportFormData(good, format, cancellationToken: Token);
        Assert.Empty(result.AppliedFieldNames); Assert.Empty(result.UnchangedFieldNames);
        Assert.Equal(before, await R2FormFillTests.Save(populated, true));
        using var empty = PdfDocumentBuilder.Create(); empty.AddPage(new(612, 792)); empty.SetForm(new([]), Token);
        using var emptyInput = new MemoryStream(data, false);
        Assert.Empty(empty.ImportFormData(emptyInput, format, cancellationToken: Token).AppliedFieldNames);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FdfForwardReferencesAndOptionalClassicXrefUseIndependentOffsets(bool xref)
    {
        using var builder = Target(out var font);
        byte[] bytes = Objects(["<< /FDF 2 0 R >>", "<< /Fields [3 0 R] >>", "<< /T (text) /V 4 0 R >>", "(B)"], xref);
        await using var source = new ShortInput(bytes, true);
        var result = await builder.ImportFormDataAsync(source, PdfFormDataFormat.Fdf, TextOptions(font), Token);
        Assert.Equal(bytes.Length, result.BytesRead); Assert.Equal(new[] { "text" }, result.AppliedFieldNames);
        Assert.Equal("B", Get<PdfTextFieldInfo>(Form(builder), "text").Value);
    }

    [Theory]
    [InlineData("", "<FEFF0042>", "B")]
    [InlineData("/Encoding /utf_8", "<42>", "B")]
    [InlineData("/Encoding /utf_8", "<EFBBBF42>", "B")]
    [InlineData("/Encoding /utf_8", "<FEFF0042>", "B")]
    [InlineData("/Encoding /utf_16", "<0042>", "B")]
    [InlineData("/Encoding /utf_16", "<FEFF0042>", "B")]
    [InlineData("/Encoding /utf_16", "<FFFE4200>", "B")]
    [InlineData("/Encoding /PDFDocEncoding", "<FEFF0042FEFF>", "B\uFEFF")]
    public async Task FdfEncodingUsesExplicitSelectionAndPerStringUnicodeOverride(string encoding, string wire, string expected)
    {
        using var builder = Widgetless(out _);
        using var input = new MemoryStream(Fdf("<< /T " + Hex("text") + " /V " + wire + " >>", encoding), false);
        var report = await builder.ImportFormDataAsync(input, PdfFormDataFormat.Fdf, cancellationToken: Token);
        Assert.Equal(new[] { "text" }, report.AppliedFieldNames);
        Assert.Equal(expected, Get<PdfTextFieldInfo>(Form(builder), "text").Value);
    }

    [Theory]
    [InlineData("/Encoding /utf_8", "<C080>", "MalformedInput")]
    [InlineData("/Encoding /utf_8", "<EDA080>", "MalformedInput")]
    [InlineData("/Encoding /utf_8", "<FFFE4200>", "MalformedInput")]
    [InlineData("/Encoding /utf_16", "<00>", "MalformedInput")]
    [InlineData("/Encoding /utf_16", "<D800>", "MalformedInput")]
    [InlineData("/Encoding /utf_16", "<DC00>", "MalformedInput")]
    [InlineData("/Encoding /Shift_JIS", "(B)", "UnsupportedFeature")]
    public async Task InvalidOrUnselectedFdfEncodingIsNotReplacedOrGuessed(string encoding, string wire, string code)
    {
        using var builder = Widgetless(out _);
        await Refused(builder, Fdf("<< /T " + Hex("text") + " /V " + wire + " >>", encoding), PdfFormDataFormat.Fdf, code);
    }

    [Theory]
    [InlineData("nested")]
    [InlineData("flat")]
    [InlineData("prefix")]
    [InlineData("utf16be")]
    [InlineData("utf16le")]
    [InlineData("utf8bom")]
    [InlineData("plain-cdata")]
    public async Task XfdfAdmittedEncodingsNamespacesAndHierarchyPreserveLiteralValues(string variant)
    {
        using var builder = Widgetless(out var font, "profile.name", multiline: true);
        string fields = variant == "nested" ? Field("profile", Field("name", "<value>B</value>"))
            : Field("profile.name", variant == "plain-cdata" ? "<value><![CDATA[A<&]]>&amp;&#13;B</value>" : "<value>B</value>");
        string xml = Encoding.UTF8.GetString(Xfdf(fields));
        if (variant == "prefix") xml = "<x:xfdf xmlns:x=\"" + XfdfNamespace + "\" xml:space=\"preserve\"><x:fields><x:field name=\"profile.name\" xml:space=\"preserve\"><x:value>B</x:value></x:field></x:fields></x:xfdf>";
        Encoding encoding = variant == "utf16be" ? new UnicodeEncoding(true, true, true)
            : variant == "utf16le" ? new UnicodeEncoding(false, true, true) : new UTF8Encoding(variant == "utf8bom", true);
        byte[] data = [.. encoding.GetPreamble(), .. encoding.GetBytes(xml)];
        await using var input = new ShortInput(data, true);
        var result = await builder.ImportFormDataAsync(input, PdfFormDataFormat.Xfdf, cancellationToken: Token);
        Assert.Equal(new[] { "profile.name" }, result.AppliedFieldNames); Assert.Equal(data.Length, result.BytesRead);
        Assert.Equal(variant == "plain-cdata" ? "A<&&\rB" : "B", Get<PdfTextFieldInfo>(Form(builder), "profile.name").Value);
        GC.KeepAlive(font);
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf, "unknown", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "case", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "duplicate", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "check-label", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "check-string", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "radio-state", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "choice-export", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "choice-witness", "UnsupportedFeature")]
    [InlineData(PdfFormDataFormat.Fdf, "list-order", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "list-duplicate", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "rich-mismatch", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "rich-missing", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "rich-plain", "UnsupportedFeature")]
    [InlineData(PdfFormDataFormat.Fdf, "password", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "push-value", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Fdf, "signature-value", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "unknown", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "case", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "duplicate", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "check-label", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "radio-state", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "choice-export", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "list-order", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "list-duplicate", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "rich-mismatch", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "rich-missing", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "rich-plain", "UnsupportedFeature")]
    [InlineData(PdfFormDataFormat.Xfdf, "password", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "push-value", "MalformedInput")]
    [InlineData(PdfFormDataFormat.Xfdf, "signature-value", "MalformedInput")]
    public async Task LateInvalidRecordRollsBackWholeValueAppearanceAndResourceTransaction(PdfFormDataFormat format, string variant, string code)
    {
        using var builder = Target(out var font);
        string name = variant switch
        {
            "unknown" => "absent", "case" => "Text", "duplicate" => "text", "password" => "password",
            "check-label" or "check-string" => "check", "radio-state" => "radio",
            "choice-export" or "choice-witness" => "combo", "list-order" or "list-duplicate" => "list",
            "rich-mismatch" or "rich-missing" => "rich", "signature-value" => "signature", "push-value" => "push", _ => "unrelated"
        };
        string fdf = variant switch
        {
            "check-label" => "/V /label", "check-string" => "/V (0)", "radio-state" => "/V /Three",
            "choice-export" => "/Opt [(A) (B) (C)] /V (b-id)", "choice-witness" => "/Opt [(B) (A) (C)] /V (B)",
            "list-order" => "/Opt [(A) (B) (C)] /V [(C) (A)]", "list-duplicate" => "/Opt [(A) (B) (C)] /V [(A) (A)]",
            "rich-mismatch" => "/V (C) /RV " + Hex(Rich("B")), "rich-missing" => "/V (B)",
            "rich-plain" => "/V (B) /RV " + Hex(Rich("B")), _ => "/V (B)"
        };
        string xfdf = variant switch
        {
            "check-label" => "<value>label</value>", "radio-state" => "<value>Three</value>", "choice-export" => "<value>b-id</value>",
            "list-order" => "<value>C</value><value>A</value>", "list-duplicate" => "<value>A</value><value>A</value>",
            "rich-mismatch" => "<value>C</value><value-richtext>" + Rich("B") + "</value-richtext>",
            "rich-plain" => "<value>B</value><value-richtext>" + Rich("B") + "</value-richtext>", _ => "<value>B</value>"
        };
        byte[] data = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("text", "/V (B)") + Leaf(name, fdf))
            : Xfdf(Field("text", "<value>B</value>") + Field(name, xfdf));
        await Refused(builder, data, format, code, Options(font));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RadioDuplicateOnNamesRequireUnisonRatherThanPickingAnArbitraryWidget(bool unison)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        builder.SetForm(new([new PdfRadioFieldDefinition("radio", [new(Widget(), "Same"), new(Widget(), "Same")])
            { Flags = unison ? PdfFormFieldFlags.RadiosInUnison : PdfFormFieldFlags.None }]), Token);
        byte[] bytes = Xfdf(Field("radio", "<value>Same</value>"));
        if (!unison) await Refused(builder, bytes, PdfFormDataFormat.Xfdf, "UnsupportedFeature");
        else
        {
            using var input = new MemoryStream(bytes, false);
            builder.ImportFormData(input, PdfFormDataFormat.Xfdf, cancellationToken: Token);
            Assert.Equal(new[] { "Same", "Same" }, Get<PdfRadioFieldInfo>(Form(builder), "radio").Widgets.Select(w => w.AppearanceState));
        }
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf)]
    [InlineData(PdfFormDataFormat.Xfdf)]
    public async Task DuplicateChoiceDisplaysCannotBeResolvedByExportValueOrFirstMatch(PdfFormDataFormat format)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792)); var font = R2FormFillTests.Font(builder);
        builder.SetForm(new([new PdfListBoxFieldDefinition("list", [new("a", "A"), new("b", "A")], new(font)) { SelectedIndexes = [0] }]), Token);
        byte[] bytes = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("list", "/Opt [(A) (A)] /V (A)")) : Xfdf(Field("list", "<value>A</value>"));
        await Refused(builder, bytes, format, "UnsupportedFeature");
    }

    [Theory]
    [InlineData("/F (https://example.invalid/unopened.pdf)")]
    [InlineData("/UF (unopened.pdf)")]
    [InlineData("/ID [(one) (two)]")]
    [InlineData("/Annots []")]
    [InlineData("/JavaScript (unexecuted)")]
    [InlineData("/XFA (unprocessed)")]
    public async Task FdfExtraRolesRefuseRatherThanSilentlyStripPayloads(string extra)
    {
        using var builder = Widgetless(out _);
        await Refused(builder, Fdf(Leaf("text", "/V (B)"), extra), PdfFormDataFormat.Fdf, "UnsupportedFeature");
    }

    [Theory]
    [InlineData("duplicate-key", "MalformedInput")]
    [InlineData("duplicate-object", "MalformedInput")]
    [InlineData("unresolved", "MalformedInput")]
    [InlineData("cycle", "MalformedInput")]
    [InlineData("unreachable", "UnsupportedFeature")]
    [InlineData("stream", "UnsupportedFeature")]
    [InlineData("generation", "UnsupportedFeature")]
    [InlineData("wrong-xref", "MalformedInput")]
    public async Task FdfObjectGraphAndXrefCannotHideMalformedOrUnselectedContent(string variant, string code)
    {
        using var builder = Widgetless(out _);
        byte[] bytes = variant switch
        {
            "duplicate-key" => Fdf("<< /T (text) /V (A) /V (B) >>"),
            "duplicate-object" => Encoding.ASCII.GetBytes("%FDF-1.2\n1 0 obj << /FDF << /Fields [] >> >> endobj\n1 0 obj (B) endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n"),
            "unresolved" => Objects(["<< /FDF << /Fields [2 0 R] >> >>"]),
            "cycle" => Objects(["<< /FDF << /Fields [2 0 R] >> >>", "<< /T (text) /Kids [2 0 R] >>"]),
            "unreachable" => Objects(["<< /FDF << /Fields [] >> >>", "(unreachable)" ]),
            "stream" => Objects(["<< /FDF << /Fields [2 0 R] >> >>", "<< /Length 1 >>\nstream\nB\nendstream"]),
            "generation" => Encoding.ASCII.GetBytes("%FDF-1.2\n1 1 obj << /FDF << /Fields [] >> >> endobj\ntrailer << /Root 1 1 R >>\n%%EOF\n"),
            _ => Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(Objects(["<< /FDF << /Fields [] >> >>"], true)).Replace("0000000009 00000 n", "0000000008 00000 n", StringComparison.Ordinal))
        };
        await Refused(builder, bytes, PdfFormDataFormat.Fdf, code);
    }

    [Theory]
    [InlineData("<f href=\"https://example.invalid/unopened.pdf\"/>", "UnsupportedFeature")]
    [InlineData("<ids original=\"one\" modified=\"two\"/>", "UnsupportedFeature")]
    [InlineData("<annots/>", "UnsupportedFeature")]
    [InlineData("<fields><field name=\"text\"><value>B</value><extra/></field></fields>", "UnsupportedFeature")]
    [InlineData("<fields><field name=\"text\" other=\"value\"><value>B</value></field></fields>", "UnsupportedFeature")]
    [InlineData("<fields><field name=\"text\" xml:space=\"default\"><value>B</value></field></fields>", "UnsupportedFeature")]
    [InlineData("<fields><field name=\"text\"><value xsi:nil=\"true\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"/></field></fields>", "UnsupportedFeature")]
    [InlineData("<xfa:datasets xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\"/>", "UnsupportedFeature")]
    [InlineData("<fields><field name=\"profile\"><field name=\"name\"><value>A</value></field></field><field name=\"profile.name\"><value>B</value></field></fields>", "MalformedInput")]
    [InlineData("<fields><field name=\"text\"><value>B</value>", "MalformedInput")]
    public async Task XfdfClosedGrammarRejectsMetadataExternalRolesAndConflictingPaths(string content, string code)
    {
        using var builder = Widgetless(out _);
        var bytes = Encoding.UTF8.GetBytes("<xfdf xmlns=\"" + XfdfNamespace + "\">" + content + "</xfdf>");
        await Refused(builder, bytes, PdfFormDataFormat.Xfdf, code);
    }

    [Theory]
    [InlineData("<!DOCTYPE xfdf [<!ENTITY x SYSTEM 'file:///unopened'>]><xfdf xmlns='http://ns.adobe.com/xfdf/'><fields><field name='text'><value>&x;</value></field></fields></xfdf>")]
    [InlineData("<?xml-stylesheet href='https://example.invalid/unopened.xsl'?><xfdf xmlns='http://ns.adobe.com/xfdf/'><fields/></xfdf>")]
    public async Task XfdfNeverResolvesDoctypeEntitiesOrProcessingInstructions(string xml)
    {
        using var builder = Widgetless(out _);
        var before = await R2FormFillTests.Save(builder, false);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml), false);
        var error = await Assert.ThrowsAsync<PdfException>(() => builder.ImportFormDataAsync(input, PdfFormDataFormat.Xfdf, cancellationToken: Token));
        Assert.Equal("PDF-042", error.FeatureId); Assert.Equal("ImportFormDataAsync", error.Operation);
        Assert.Contains(error.Code, new[] { "MalformedInput", "UnsupportedFeature" });
        Assert.DoesNotContain("unopened", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
    }

    [Fact]
    public async Task CdataInsideRichBodyRemainsOutsideTheRichProfile()
    {
        using var builder = Target(out var font);
        string body = Rich("B").Replace(">B</p>", "><![CDATA[B]]></p>", StringComparison.Ordinal);
        await Refused(builder, Xfdf(Field("rich", "<value>B</value><value-richtext>" + body + "</value-richtext>")), PdfFormDataFormat.Xfdf, "UnsupportedFeature", Options(font));
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf, false)]
    [InlineData(PdfFormDataFormat.Fdf, true)]
    [InlineData(PdfFormDataFormat.Xfdf, false)]
    [InlineData(PdfFormDataFormat.Xfdf, true)]
    public async Task SourceCleanupFaultHappensBeforeCommitAndUsesCorrectIoMode(PdfFormDataFormat format, bool asynchronous)
    {
        using var builder = Target(out var font); var before = await R2FormFillTests.Save(builder, false);
        byte[] bytes = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("text", "/V (B)")) : Xfdf(Field("text", "<value>B</value>"));
        var input = new ShortInput(bytes, asynchronous) { FailCleanup = true };
        var options = new PdfFormDataImportOptions { LeaveOpen = false, Appearances = TextOptions(font).Appearances };
        var error = await Assert.ThrowsAsync<IOException>(() => Import(builder, input, format, asynchronous, options));
        Assert.Equal("cleanup sentinel", error.Message); Assert.True(input.Closed);
        Assert.Equal(asynchronous ? 1 : 0, input.AsyncDisposals); Assert.Equal(asynchronous ? 0 : 1, input.SyncDisposals);
        Assert.Equal("A", Get<PdfTextFieldInfo>(Form(builder), "text").Value);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        using var recovery = new MemoryStream(bytes, false);
        builder.ImportFormData(recovery, format, TextOptions(font), Token);
        Assert.Equal("B", Get<PdfTextFieldInfo>(Form(builder), "text").Value);
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf)]
    [InlineData(PdfFormDataFormat.Xfdf)]
    public async Task AsyncCurrentPositionReadsActualBytesAndClosesBeforePublishing(PdfFormDataFormat format)
    {
        using var builder = Widgetless(out _);
        byte[] bytes = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("text", "/V (B)")) : Xfdf(Field("text", "<value>B</value>"));
        var input = new ShortInput([1, 2, 3, .. bytes], true, start: 3);
        var result = await builder.ImportFormDataAsync(input, format, new() { LeaveOpen = false }, Token);
        Assert.Equal(bytes.Length, result.BytesRead); Assert.True(input.Closed);
        Assert.Equal(bytes.Length, input.BytesRead); Assert.Equal(1, input.AsyncDisposals); Assert.Equal(0, input.SyncReads);
        Assert.Equal("B", Get<PdfTextFieldInfo>(Form(builder), "text").Value);
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf)]
    [InlineData(PdfFormDataFormat.Xfdf)]
    public async Task InputCeilingUsesOneBoundedProbeAndCancellationNeverCommits(PdfFormDataFormat format)
    {
        using var builder = Target(out var font);
        byte[] bytes = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("text", "/V (B)")) : Xfdf(Field("text", "<value>B</value>"));
        var before = await R2FormFillTests.Save(builder, false);
        await using var shortInput = new ShortInput(bytes, true);
        var limit = await Assert.ThrowsAsync<PdfException>(() => builder.ImportFormDataAsync(shortInput, format,
            new() { MaxInputBytes = bytes.Length - 2, Appearances = Options(font).Appearances }, Token));
        Assert.Equal("ResourceLimitExceeded", limit.Code); Assert.Equal("PDF-080", limit.FeatureId); Assert.Equal("MaxInputBytes", limit.LimitName);
        Assert.InRange(shortInput.BytesRead, bytes.Length - 2, bytes.Length - 1);
        Assert.Equal(before, await R2FormFillTests.Save(builder, false));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await using var input = new ShortInput(bytes, true) { OnRead = () => cancellation.Cancel() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => builder.ImportFormDataAsync(input, format, Options(font), cancellation.Token));
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
    }

    [Theory]
    [InlineData("MaxFields")]
    [InlineData("MaxValues")]
    [InlineData("MaxDepth")]
    [InlineData("MaxNodes")]
    [InlineData("MaxTextBytes")]
    [InlineData("MaxTokenBytes")]
    [InlineData("MaxIndirectObjects")]
    [InlineData("MaxWork")]
    [InlineData("MaxAccountedStorageBytes")]
    public async Task FiniteImportLimitsHaveTheirActualDiagnosticAndRollback(string name)
    {
        using var builder = Widgetless(out _);
        PdfFormDataImportOptions options = name switch
        {
            "MaxFields" => new PdfFormDataImportOptions { MaxFields = 1 },
            "MaxValues" => new() { MaxValues = 1 }, "MaxDepth" => new() { MaxDepth = 1 },
            "MaxNodes" => new() { MaxNodes = 1 }, "MaxTextBytes" => new() { MaxTextBytes = 1 },
            "MaxTokenBytes" => new() { MaxTokenBytes = 1 }, "MaxIndirectObjects" => new() { MaxIndirectObjects = 1 },
            "MaxWork" => new() { MaxWork = 1 }, _ => new() { MaxAccountedStorageBytes = 1 }
        };
        byte[] bytes = Objects(["<< /FDF 2 0 R >>", "<< /Fields [3 0 R 4 0 R] >>", "<< /T (text) /V (B) >>", "<< /T (other) /V (C) >>"]);
        var before = await R2FormFillTests.Save(builder, false);
        using var input = new MemoryStream(bytes, false);
        var error = await Assert.ThrowsAsync<PdfException>(() => builder.ImportFormDataAsync(input, PdfFormDataFormat.Fdf, options, Token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId); Assert.Equal(name, error.LimitName);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf)]
    [InlineData(PdfFormDataFormat.Xfdf)]
    public async Task ImportedNativeTargetRequiresOwnedFontAndAllowsExplicitRedesign(PdfFormDataFormat format)
    {
        byte[] pdf;
        using (var original = Widgetless(out var sourceFont))
        {
            original.SetForm(new([new PdfTextFieldDefinition("text", new(sourceFont)) { Value = "A", Widgets = [Widget()] }]), Token);
            pdf = await R2FormFillTests.Save(original, false);
        }
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(pdf, false))
        using (var source = PdfDocument.Open(input, new() { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 }, Token))
            builder.ImportPages(source, [0], cancellationToken: Token);
        var font = R2FormFillTests.Font(builder);
        byte[] bytes = format == PdfFormDataFormat.Fdf ? Fdf(Leaf("text", "/V (B)")) : Xfdf(Field("text", "<value>B</value>"));
        var before = await R2FormFillTests.Save(builder, false);
        using (var denied = new MemoryStream(bytes, false))
        {
            var error = Assert.Throws<PdfException>(() => builder.ImportFormData(denied, format,
                new(), Token));
            Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-041", error.FeatureId);
            Assert.Equal("ImportFormData", error.Operation);
        }
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        using var data = new MemoryStream(bytes, false);
        var report = await builder.ImportFormDataAsync(data, format, new()
        { Appearances = new() { ReplaceNativeAppearance = true, Styles = [new("text") { TextStyle = new(font) }] } }, Token);
        Assert.Equal(new[] { "text" }, report.AppliedFieldNames);
        var first = await R2FormFillTests.Save(builder, true);
        Assert.Equal(first, await R2FormFillTests.Save(builder, false));
        Assert.Equal("B", Get<PdfTextFieldInfo>(await R2FormFillTests.Read(first, true), "text").Value);
    }

    [Theory]
    [InlineData(PdfFormDataFormat.Fdf)]
    [InlineData(PdfFormDataFormat.Xfdf)]
    public async Task NoExportAndHiddenFieldsCanImportWhileStoredChoicesKeepDisplaySemantics(PdfFormDataFormat format)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792)); var font = R2FormFillTests.Font(builder);
        builder.SetForm(new([
            new PdfTextFieldDefinition("hidden", new(font)) { Value = "A", Flags = PdfFormFieldFlags.NoExport,
                Widgets = [new(0, new(30, 600, 400, 720)) { Flags = PdfFormWidgetFlags.Hidden }] },
            new PdfComboBoxFieldDefinition("editable", [new("id", "A")], new(font)) { Value = "A", Editable = true },
            new PdfListBoxFieldDefinition("list", [new("empty-id", ""), new("a-id", "A")], new(font)) { SelectedIndexes = [1] }
        ]), Token);
        byte[] bytes = format == PdfFormDataFormat.Fdf
            ? Fdf(Leaf("hidden", "/V (B)") + Leaf("editable", "/Opt [(A)] /V (C)") + Leaf("list", "/Opt [() (A)] /V ()"))
            : Xfdf(Field("hidden", "<value>B</value>") + Field("editable", "<value>C</value>") + Field("list", "<value/>"));
        using var input = new MemoryStream(bytes, false);
        var report = await builder.ImportFormDataAsync(input, format, cancellationToken: Token);
        Assert.Equal(new[] { "hidden", "editable", "list" }, report.AppliedFieldNames);
        var form = Form(builder);
        var hidden = Get<PdfTextFieldInfo>(form, "hidden"); Assert.Equal("B", hidden.Value);
        Assert.Equal(PdfFormWidgetFlags.Hidden, Assert.Single(hidden.Widgets).Flags);
        Assert.True((hidden.Flags & PdfFormFieldFlags.NoExport) != 0);
        Assert.Equal("C", Get<PdfComboBoxFieldInfo>(form, "editable").Value);
        Assert.Equal(new[] { 0 }, Get<PdfListBoxFieldInfo>(form, "list").SelectedIndexes);
        Assert.Equal(new[] { "" }, Get<PdfListBoxFieldInfo>(form, "list").Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalReadFailureWinsOverCleanupFailure(bool asynchronous)
    {
        using var builder = Widgetless(out _); var before = await R2FormFillTests.Save(builder, false);
        var primary = new IOException("read sentinel");
        var input = new ShortInput(Fdf(Leaf("text", "/V (B)")), asynchronous)
            { FailCleanup = true, OnRead = () => throw primary };
        var error = await Assert.ThrowsAsync<IOException>(() => Import(builder, input, PdfFormDataFormat.Fdf,
            asynchronous, new() { LeaveOpen = false }));
        Assert.Same(primary, error); Assert.True(input.Closed);
        Assert.Equal(1, input.AsyncDisposals + input.SyncDisposals);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
    }

    [Theory]
    [InlineData("format")]
    [InlineData("missing")]
    [InlineData("selection")]
    [InlineData("foreign-font")]
    [InlineData("input-limit")]
    public void InvalidCallerOptionsFailBeforeReadingUntrustedData(string variant)
    {
        using var builder = Target(out _); using var other = Widgetless(out var foreign);
        using var input = new ShortInput(Fdf(Leaf("text", "/V (B)")), false);
        PdfFormDataImportOptions options = variant switch
        {
            "missing" => new() { MissingValueBehavior = (PdfFormDataMissingValueBehavior)99 },
            "selection" => new() { Appearances = new() { FieldNames = [] } },
            "foreign-font" => new() { Appearances = new() { Styles = [new("text") { TextStyle = new(foreign) }] } },
            "input-limit" => new() { MaxInputBytes = 0 }, _ => new()
        };
        var error = Assert.ThrowsAny<ArgumentException>(() => builder.ImportFormData(input,
            variant == "format" ? (PdfFormDataFormat)99 : PdfFormDataFormat.Fdf, options, Token));
        Assert.Equal(variant == "format" ? "format" : "options", error.ParamName);
        Assert.Equal(0, input.BytesRead); Assert.False(input.Closed);
        Assert.Equal("A", Get<PdfTextFieldInfo>(Form(builder), "text").Value);
    }

    [Fact]
    public async Task FdfNamedPrefixesMapTheExactFullNameWithoutUsingAliases()
    {
        using var builder = Widgetless(out _, "profile.name");
        using var input = new MemoryStream(Fdf("<< /T (profile) /Kids [<< /T (name) /V (B) >>] >>"), false);
        var result = await builder.ImportFormDataAsync(input, PdfFormDataFormat.Fdf, cancellationToken: Token);
        Assert.Equal(new[] { "profile.name" }, result.AppliedFieldNames);
        Assert.Equal("B", Get<PdfTextFieldInfo>(Form(builder), "profile.name").Value);
    }

    private static PdfDocumentBuilder Target(out PdfFont font)
    {
        var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792)); font = R2FormFillTests.Font(builder);
        var style = new PdfFormTextStyle(font);
        PdfFormChoiceOption[] choices = [new("a-id", "A"), new("b-id", "B"), new("c-id", "C")];
        builder.SetForm(new([
            new PdfTextFieldDefinition("text", style) { Value = "A", DefaultValue = "C", Widgets = [Widget()] },
            new PdfCheckBoxFieldDefinition("check", [new(Widget(), "0", "label")]) { Value = "0", DefaultValue = "0" },
            new PdfRadioFieldDefinition("radio", [new(Widget(), "One"), new(Widget(), "Two")]) { Value = "One", DefaultValue = "One" },
            new PdfComboBoxFieldDefinition("combo", choices, style) { Value = "A", DefaultValue = "C", Widgets = [Widget()] },
            new PdfListBoxFieldDefinition("list", choices, style) { SelectedIndexes = [0], DefaultSelectedIndexes = [1], TopIndex = 1, MultiSelect = true, Widgets = [Widget()] },
            new PdfTextFieldDefinition("rich", style) { Value = "A", DefaultValue = "C", RichText = new(Rich("A"), RichStyle), Widgets = [Widget()] },
            new PdfPushButtonFieldDefinition("push"), new PdfUnsignedSignatureFieldDefinition("signature"),
            new PdfTextFieldDefinition("unrelated", style) { Value = "A", Widgets = [Widget()] },
            new PdfTextFieldDefinition("password", style) { Flags = PdfFormFieldFlags.Password, Value = "" }
        ]), Token);
        return builder;
    }

    private static PdfDocumentBuilder Widgetless(out PdfFont font, string name = "text", bool multiline = false)
    {
        var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792)); font = R2FormFillTests.Font(builder);
        builder.SetForm(new([new PdfTextFieldDefinition(name, new(font)) { Value = "A", Flags = multiline ? PdfFormFieldFlags.Multiline : PdfFormFieldFlags.None }]), Token);
        return builder;
    }

    private static PdfFormDataImportOptions TextOptions(PdfFont font) => new()
    {
        Appearances = new() { Styles = [new("text") { TextStyle = new(font) }] }
    };

    private static PdfFormDataImportOptions Options(PdfFont font) => new()
    {
        Appearances = new() { Styles = [new("text") { TextStyle = new(font) }, new("combo") { TextStyle = new(font) },
            new("list") { TextStyle = new(font) }, new("rich") { TextStyle = new(font), RichTextFontFamily = "ABeeZee" }] }
    };
    private static PdfFormWidgetDefinition Widget() => new(0, new(30, 600, 400, 720));
    private static PdfForm Form(PdfDocumentBuilder builder) => Assert.IsType<PdfForm>(builder.GetForm(Token));
    private static T Get<T>(PdfForm form, string name) where T : PdfFormFieldInfo => Assert.IsType<T>(Assert.Single(form.Fields, f => f.FullName == name));
    private static string Rich(string value) => "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>" + value + "</p></body>";
    private static string Hex(string text) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";
    private static string Leaf(string name, string value = "") => "<< /T (" + name + ") " + value + " >>";
    private static string Field(string name, string value = "") => "<field name=\"" + name + "\">" + value + "</field>";
    private static byte[] Xfdf(string fields) => Encoding.UTF8.GetBytes("<xfdf xmlns=\"" + XfdfNamespace + "\" xml:space=\"preserve\"><fields>" + fields + "</fields></xfdf>");
    private static byte[] Fdf(string fields, string extra = "") => Objects(["<< /Version /1.5 /FDF << /Fields [" + fields + "] " + extra + " >> >>"]);
    private static byte[] Objects(string[] objects, bool xref = false)
    {
        var text = new StringBuilder("%FDF-1.2\n"); var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        { offsets.Add(text.Length); text.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        if (xref)
        {
            int start = text.Length;
            text.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
            foreach (int offset in offsets) text.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            text.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(start).Append("\n%%EOF\n");
        }
        else text.Append("trailer\n<< /Root 1 0 R >>\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
    private static async Task<PdfFormDataImportResult> Import(PdfDocumentBuilder builder, Stream source, PdfFormDataFormat format, bool asynchronous, PdfFormDataImportOptions? options = null)
        => asynchronous ? await builder.ImportFormDataAsync(source, format, options, Token) : builder.ImportFormData(source, format, options, Token);
    private static async Task Refused(PdfDocumentBuilder builder, byte[] bytes, PdfFormDataFormat format, string code, PdfFormDataImportOptions? options = null)
    {
        var original = Form(builder); byte[] before = await R2FormFillTests.Save(builder, false);
        using var source = new MemoryStream(bytes, false);
        var error = await Assert.ThrowsAsync<PdfException>(() => builder.ImportFormDataAsync(source, format, options, Token));
        Assert.Equal(code, error.Code); Assert.Equal("PDF-042", error.FeatureId); Assert.Equal("ImportFormDataAsync", error.Operation);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        Assert.Equal(original.Fields.Select(f => f.FullName), Form(builder).Fields.Select(f => f.FullName));
    }

    private sealed class ShortInput(byte[] bytes, bool asynchronous, int start = 0) : Stream
    {
        private int position = start;
        internal bool Closed { get; private set; }
        internal bool FailCleanup { get; init; }
        internal Action? OnRead { get; init; }
        internal int BytesRead { get; private set; }
        internal int AsyncReads { get; private set; }
        internal int SyncReads { get; private set; }
        internal int AsyncDisposals { get; private set; }
        internal int SyncDisposals { get; private set; }
        public override bool CanRead => !Closed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (asynchronous) throw new InvalidOperationException("Synchronous read on async-only source.");
            SyncReads++; return Copy(buffer);
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested(); AsyncReads++; await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested(); return Copy(buffer.Span);
        }
        private int Copy(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(Closed, this);
            int count = Math.Min(3, Math.Min(buffer.Length, bytes.Length - position));
            bytes.AsSpan(position, count).CopyTo(buffer); position += count; BytesRead += count; OnRead?.Invoke(); return count;
        }
        protected override void Dispose(bool disposing)
        {
            if (asynchronous) throw new InvalidOperationException("Synchronous cleanup on async-only source.");
            SyncDisposals++; Closed = true;
            if (FailCleanup) throw new IOException("cleanup sentinel"); base.Dispose(disposing);
        }
        public override ValueTask DisposeAsync()
        {
            AsyncDisposals++; Closed = true; GC.SuppressFinalize(this);
            return FailCleanup ? ValueTask.FromException(new IOException("cleanup sentinel")) : ValueTask.CompletedTask;
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
