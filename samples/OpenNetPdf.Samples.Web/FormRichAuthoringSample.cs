namespace OpenNetPdf.Samples.Web;

internal static class FormRichAuthoringSample
{
    internal static readonly string[] Recipes = ["rich-text", "unsigned-signatures", "rich-and-signatures"];
    internal static readonly string[] Controls = ["malformed-xml", "outside-profile", "uri", "dtd",
        "rich-password", "signature-flags", "signature-rectangle"];
    private const string Body = "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\">";
    private const string Xml = Body + "<p><span style=\"font:normal bold 12pt ABeeZee;color:rgb(10,20,30)\">Fixed <b>rich</b> <i>text</i></span></p></body>";
    private const string Style = "font:normal normal 12pt ABeeZee;text-align:left;color:#102030";

    private static PdfTextFieldDefinition Rich(PdfFont font, string xml = Xml, bool password = false)
        => new("profile.notes", new(font))
        {
            Value = password ? "" : "Explicit independent plain fallback",
            DefaultValue = password ? "" : "Independent reset fallback",
            Flags = password ? PdfFormFieldFlags.Password : PdfFormFieldFlags.Multiline,
            RichText = new(xml, Style), MaximumLength = 200,
            AlternateName = "Rich notes", MappingName = "profile-notes",
            Widgets = [new(0, new(30, 620, 350, 710)), new(1, new(30, 620, 350, 710))]
        };

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        var fields = new List<PdfFormFieldDefinition>();
        if (recipe != "unsigned-signatures") fields.Add(Rich(font));
        if (recipe != "rich-text")
        {
            fields.Add(new PdfUnsignedSignatureFieldDefinition("approval.visible")
            {
                AlternateName = "Unsigned signature placeholder", MappingName = "approval-visible",
                Widgets = [new(0, new(30, 480, 350, 540)), new(1, new(30, 480, 350, 540))]
            });
            fields.Add(new PdfUnsignedSignatureFieldDefinition("approval.zeroArea")
                { Widgets = [new(1, new(30, 450, 30, 450))] });
            fields.Add(new PdfUnsignedSignatureFieldDefinition("approval.widgetless"));
        }
        return new(fields);
    }

    internal static async Task<FormAuthoringSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? authored;
        using (var builder = FormAuthoringSample.Builder())
        {
            builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
            var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
            builder.SetForm(Definition(recipe, font), token); authored = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var roundtrip = await Read(output, asynchronous, token).ConfigureAwait(false);
        var repeatedRoundtrip = await Read(repeated, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, asynchronous, authored, roundtrip, repeatedRoundtrip,
            repeatedSaveBytes = repeated.Length,
            note = "Structural authoring only. Original rich XML/DS and independent plain/reset fallbacks remain separate; XHTML/CSS is inert and is not rendered. ABeeZee is explicitly registered Full with the eligible basic DA encoding; a rich font-family literal does not load a font or promise display. Signature fields are unsigned placeholders, including visible, zero-area and widgetless fields, with derived SigFlags and no V/Lock/SV/AP. No signing, certificate handling, appearance generation, stale AP reuse or viewer fidelity is claimed. Snapshots are returned after builders/readers close; repeated-save observations are not equality assertions."
        });
    }

    private static async Task<PdfForm?> Read(MemoryStream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
        try { return asynchronous ? await reader.GetFormAsync(token).ConfigureAwait(false) : reader.GetForm(token); }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = FormAuthoringSample.Builder();
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        builder.SetForm(Definition("rich-text", font), token);
        var before = builder.GetForm(token);
        string xml = control switch
        {
            "malformed-xml" => Body + "<p>Unclosed paragraph</body>",
            "outside-profile" => Body + "<p><a>Outside the selected element profile</a></p></body>",
            "uri" => Body + "<p><span href=\"https://example.invalid/\">Inert refused URI attribute</span></p></body>",
            "dtd" => "<!DOCTYPE body [<!ENTITY fixed 'refused'>]>" + Xml,
            _ => Xml
        };
        PdfFormFieldDefinition field = control is "signature-flags" or "signature-rectangle"
            ? new PdfUnsignedSignatureFieldDefinition("candidate.signature")
            {
                Flags = control == "signature-flags" ? PdfFormFieldFlags.Multiline : PdfFormFieldFlags.None,
                Widgets = [new(0, control == "signature-rectangle" ? new(40, 500, 30, 540) : new(30, 500, 350, 540))]
            }
            : Rich(font, xml, password: control == "rich-password");
        var candidate = new PdfFormDefinition([field]);
        try { builder.SetForm(candidate, token); }
        catch (ArgumentException error) when (control is ("malformed-xml" or "rich-password" or "signature-flags" or "signature-rectangle")
            && error.ParamName == "form" && error.GetType() ==
                (control == "signature-rectangle" ? typeof(ArgumentOutOfRangeException) : typeof(ArgumentException)))
        {
            return new { control, asynchronous, refused = true, diagnostic = new { exception = error.GetType().Name, error.ParamName },
                before, after = builder.GetForm(token), note = "Valid initial form and candidate construction precede the narrow SetForm catch. Before/after snapshots are observations, without a rollback equality claim. Rich-password uses only fixed inert example text; no user secret is supplied." };
        }
        catch (PdfException error) when (control is ("outside-profile" or "uri" or "dtd")
            && error.Operation == "SetForm" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041" && error.LimitName is null)
        {
            return new { control, asynchronous, refused = true, diagnostic = new { error.Code, error.Operation, error.FeatureId },
                before, after = builder.GetForm(token), note = "Exact unsupported rich-text profile refusal; no URI, entity, stylesheet or script is resolved. Unrelated errors and cancellation propagate." };
        }
        throw new InvalidOperationException("The rich-text/signature refusal unexpectedly succeeded.");
    }
}
