namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private PdfFormRichText? PrepareAuthoredRichText(FormAuthoringCandidate c, PdfTextFieldDefinition definition)
    {
        if (definition.RichText is not { } supplied) return null;
        if ((definition.Flags & PdfFormFieldFlags.Password) != 0)
            throw new ArgumentException("Password fields cannot contain newly supplied rich text.", "form");
        var xml = c.Text(supplied.Xml);
        var style = c.Text(supplied.DefaultStyle);
        // Includes the returned immutable value, continuation/delegate captures and parser context.
        c.Reserve(1024); var rich = new PdfFormRichText(xml, style);
        FormRichTextValidation.Validate(rich, options.MaxFormTextBytes, options.MaxFormDepth, 7,
            amount => c.Reserve(amount), amount => c.Operation.Charge(amount), () => c.Node(),
            () => new PdfException("UnsupportedFeature", c.Operation.Name, featureId: "PDF-041"),
            () => new ArgumentException("Malformed rich text.", "form"),
            name => ContentLimit(name, c.Operation.Name));
        return rich;
    }

    private void BuildAuthoredUnsignedSignatureField(FormAuthoringCandidate c, PdfUnsignedSignatureFieldDefinition definition)
    {
        uint flags = (uint)definition.Flags;
        if ((flags & ~7u) != 0) throw new ArgumentException("Invalid unsigned signature field flags.", "form");
        var terminal = BeginAuthoredField(c, definition);
        string? alternate = c.Optional(definition.AlternateName), mapping = c.Optional(definition.MappingName);
        var widgets = BuildAuthoredWidgets(c, terminal, definition.Widgets, allowZeroArea: true);
        var entries = new List<CopiedPdfEntry>();
        c.Entry(entries, "FT", c.Name("Sig")); c.Entry(entries, "Ff", c.Number(flags));
        if (alternate is not null) c.Entry(entries, "TU", c.TextValue(alternate));
        if (mapping is not null) c.Entry(entries, "TM", c.TextValue(mapping));
        // No V/DV/Lock/SV or AP is manufactured; these widgets remain unsigned structures.
        FinishAuthoredField(c, terminal, entries, widgets.Infos, widgets.Native,
            (index, name) => new PdfUnsignedSignatureFieldInfo(index, name, alternate, mapping, flags, widgets.Infos));
        c.SignatureFlags |= 1u;
    }
}
