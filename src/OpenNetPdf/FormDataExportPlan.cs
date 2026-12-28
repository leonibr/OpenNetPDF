using System.Xml;

namespace OpenNetPdf;

internal sealed class FormDataExportPlan
{
    internal sealed class Field(string name, Field? parent)
    {
        internal readonly string Name = name;
        internal readonly Field? Parent = parent;
        internal Field? First, Last, Next;
        internal Value? Data;
    }
    internal sealed record Value(string[] Values, bool NameValue, byte[]? NameBytes, string[]? Options, string? RichXml, RichToken[]? RichTokens);
    internal sealed record RichToken(string? Name, (string Name, string Value)[] Attributes, string? Text, bool End, int Depth);
    internal Field? First, Last;
    internal bool HasRich;
    internal string[] Written = [], NameOnly = [];
    internal PdfFormDataOmission[] Omitted = [];

    internal static string[]? Selectors(IReadOnlyList<string>? source, FormDataExportBudget b)
    {
        if (source is null) return null;
        var result = b.Array<string>(source.Count);
        for (var i = 0; i < result.Length; i++)
        {
            b.Node(); var name = source[i] ?? throw new ArgumentException("Null field selector.", "options");
            for (var j = 0; j < name.Length; j++)
            { b.Work(); if (char.IsControl(name[j]) || char.IsSurrogate(name[j]) && (!char.IsHighSurrogate(name[j]) || ++j >= name.Length || !char.IsLowSurrogate(name[j]))) throw new ArgumentException("Invalid field selector.", "options"); }
            result[i] = b.Text(name);
            for (var j = 0; j < i; j++) if (Equal(result[i], result[j], b)) throw new ArgumentException("Duplicate field selector.", "options");
        }
        return result;
    }

    internal static FormDataExportPlan Create(PdfForm? form, string[]? selectors, PdfFormDataFormat format, FormDataExportBudget b)
    {
        b.Reserve(1024); var plan = new FormDataExportPlan();
        var written = new List<string>(); var empty = new List<string>(); var omissions = new List<PdfFormDataOmission>();
        var found = selectors is null ? null : b.Array<bool>(selectors.Length, 1);
        if (form is not null) foreach (var field in form.Fields)
        {
            b.Node(); bool selected = selectors is null;
            if (selectors is not null) for (var i = 0; i < selectors.Length; i++)
            { b.Node(); if (Equal(selectors[i], field.FullName, b)) { selected = true; found![i] = true; } }
            if (!selected) continue;
            var name = b.Text(field.FullName);
            ValidateName(name, b);
            PdfFormDataOmissionReason? reason = (field.Flags & PdfFormFieldFlags.Password) != 0 ? PdfFormDataOmissionReason.Password
                : (field.Flags & PdfFormFieldFlags.NoExport) != 0 ? PdfFormDataOmissionReason.NoExport
                : field is PdfPushButtonFieldInfo or PdfUnsignedSignatureFieldInfo ? PdfFormDataOmissionReason.NoValueFieldType : null;
            if (reason is { } omitted)
            { b.Reserve(96); b.Add(omissions, new PdfFormDataOmission(name, omitted)); continue; }
            var data = Freeze(field, format, b);
            Field? parent = null; var start = 0; int depth = 0;
            for (var at = 0; at <= name.Length; at++)
            {
                b.Work(); if (at != name.Length && name[at] != '.') continue;
                b.Depth(++depth); b.Reserve(96L + 2L * (at - start)); var partial = name.Substring(start, at - start); start = at + 1;
                b.MeasureText(partial);
                Field? node = parent is null ? plan.First : parent.First;
                while (node is not null) { b.Node(); if (Equal(node.Name, partial, b)) break; node = node.Next; }
                if (node is null)
                {
                    b.Field(); b.Reserve(128); node = new(partial, parent);
                    if (parent is null) { if (plan.Last is null) plan.First = node; else plan.Last.Next = node; plan.Last = node; }
                    else { if (parent.Last is null) parent.First = node; else parent.Last.Next = node; parent.Last = node; }
                }
                if (node.Data is not null) throw b.Unsupported(); parent = node;
            }
            if (parent is null || parent.First is not null) throw b.Unsupported();
            parent.Data = data; plan.HasRich |= data.RichXml is not null;
            b.Add(written, name); if (data.Values.Length == 0 && data.RichXml is null) b.Add(empty, name);
        }
        if (found is not null) foreach (var item in found) { b.Work(); if (!item) throw new ArgumentException("Unknown field selector.", "options"); }
        plan.Written = b.Copy(written); plan.NameOnly = b.Copy(empty); plan.Omitted = b.Copy(omissions);
        b.Reserve(384); return plan; // Result object and immutable collection wrappers, before output.
    }

    private static Value Freeze(PdfFormFieldInfo field, PdfFormDataFormat format, FormDataExportBudget b)
    {
        string? scalar = null, rich = null; bool name = false;
        IReadOnlyList<string>? list = null; IReadOnlyList<PdfFormChoiceOption>? options = null;
        RichToken[]? tokens = null;
        switch (field)
        {
            case PdfTextFieldInfo text:
                scalar = text.Value;
                if (text.RichText is { } rv)
                {
                    if (scalar is null) throw b.Unsupported();
                    string plain = scalar;
                    rich = b.Text(rv.Xml); b.MeasureText(rv.DefaultStyle);
                    // The immutable inventory has already admitted RV/DS under
                    // its actual source edition. Export does not relabel older
                    // XFA metadata as newly authored PDF 1.7 rich text.
                    var position = 0;
                    FormRichTextProjection.Visit(rich, b.Options.MaxTextBytes, b.Options.MaxDepth, b.Reserve,
                        amount => b.Work(amount), () => b.Node(), Part, () => b.Unsupported(), limit => b.Limit(limit));
                    if (position != plain.Length) throw b.Unsupported();
                    if (format == PdfFormDataFormat.Xfdf) tokens = RichTokens(rich, b);
                    void Part(string part)
                    {
                        b.MeasureText(part);
                        if (part.Length > plain.Length - position) throw b.Unsupported();
                        for (var i = 0; i < part.Length; i++) { b.Work(); if (part[i] != plain[position++]) throw b.Unsupported(); }
                    }
                }
                else if ((field.Flags & PdfFormFieldFlags.RichText) != 0 && scalar is not null) throw b.Unsupported();
                break;
            case PdfCheckBoxFieldInfo check: scalar = check.Value; name = true; Button(field, scalar, false, b); break;
            case PdfRadioFieldInfo radio: scalar = radio.Value; name = true; Button(field, scalar, true, b); break;
            case PdfComboBoxFieldInfo combo:
                scalar = combo.Value; options = combo.Options;
                if (scalar is not null && !combo.Editable && OptionIndex(scalar, options, b) < 0) throw b.Unsupported();
                break;
            case PdfListBoxFieldInfo choice:
                list = choice.Value; options = choice.Options;
                if (list is { Count: > 0 })
                {
                    if (!choice.MultiSelect && list.Count > 1 || choice.SelectedIndexes.Count != list.Count) throw b.Unsupported();
                    int previous = -1;
                    for (var i = 0; i < list.Count; i++)
                    {
                        var index = OptionIndex(list[i], options, b);
                        if (index <= previous || index != choice.SelectedIndexes[i]) throw b.Unsupported(); previous = index;
                    }
                }
                break;
            default: throw b.Unsupported();
        }
        var values = b.Array<string>(list?.Count ?? (scalar is null ? 0 : 1));
        for (var i = 0; i < values.Length; i++) { b.Value(); values[i] = b.Text(list is null ? scalar! : list[i]); }
        string[]? witness = null;
        if (options is not null && format == PdfFormDataFormat.Fdf)
        {
            witness = b.Array<string>(options.Count);
            for (var i = 0; i < witness.Length; i++) { b.Value(); witness[i] = b.Text(options[i].DisplayText); }
        }
        if (rich is not null) b.Value();
        byte[]? nameBytes = null;
        if (name && scalar is not null && format == PdfFormDataFormat.Fdf)
        {
            nameBytes = b.Array<byte>(scalar.Length, 1);
            for (var at = 0; at < scalar.Length; at++)
            {
                bool found = false;
                for (var code = 0; code < 256; code++)
                {
                    b.Work();
                    if (PdfDocEncodingData.TryDecode((byte)code, out var ch) && ch == scalar[at])
                    { nameBytes[at] = (byte)code; found = true; break; }
                }
                if (!found) throw b.Unsupported();
            }
        }
        b.Reserve(128); return new(values, name, nameBytes, witness, rich, tokens);
    }

    private static int OptionIndex(string value, IReadOnlyList<PdfFormChoiceOption> options, FormDataExportBudget b)
    {
        int result = -1;
        for (var i = 0; i < options.Count; i++)
        { b.Node(); if (!Equal(value, options[i].DisplayText, b)) continue; if (result >= 0) throw b.Unsupported(); result = i; }
        return result;
    }
    private static void Button(PdfFormFieldInfo field, string? value, bool radio, FormDataExportBudget b)
    {
        int matches = 0, active = 0;
        foreach (var widget in field.Widgets)
        {
            b.Node(); bool on = value is not null and not "Off" && widget.OnStateName is { } state && Equal(state, value, b);
            if (on) matches++;
            if (widget.AppearanceState is { } appearance)
            { if (!Equal(appearance, on ? value! : "Off", b)) throw b.Unsupported(); if (on) active++; }
        }
        if (value is not null and not "Off" && (matches == 0 || active != matches
            || radio && matches > 1 && (field.Flags & PdfFormFieldFlags.RadiosInUnison) == 0)) throw b.Unsupported();
    }
    private static void ValidateName(string name, FormDataExportBudget b)
    {
        if (name.Length == 0 || name[0] == '.' || name[^1] == '.') throw b.Unsupported();
        for (var i = 0; i < name.Length; i++)
        { b.Work(); if (char.IsControl(name[i]) || name[i] == '.' && i != 0 && name[i - 1] == '.') throw b.Unsupported(); }
    }
    private static bool Equal(string a, string b, FormDataExportBudget budget)
    {
        budget.Work(); if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) { budget.Work(); if (a[i] != b[i]) return false; } return true;
    }
    private static RichToken[] RichTokens(string source, FormDataExportBudget b)
    {
        b.Reserve(16_384L + 2L * source.Length); var result = new List<RichToken>();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = b.Options.MaxTextBytes, MaxCharactersFromEntities = 1 };
        using var input = new StringReader(source); using var xml = XmlReader.Create(input, settings);
        while (xml.Read())
        {
            b.Node(); b.Depth(xml.Depth + 1);
            if (xml.NodeType == XmlNodeType.XmlDeclaration || xml.Depth == 0 && xml.NodeType is (XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)) continue;
            if (xml.NodeType == XmlNodeType.Element)
            {
                var name = b.Text(xml.LocalName); var attrs = b.Array<(string, string)>(xml.AttributeCount, 32);
                bool empty = xml.IsEmptyElement; int depth = xml.Depth;
                for (var i = 0; i < attrs.Length; i++) { xml.MoveToAttribute(i); b.Node(); attrs[i] = (b.Text(xml.Name), b.Text(xml.Value)); }
                xml.MoveToElement(); b.Reserve(128); b.Add(result, new(name, attrs, null, false, depth));
                if (empty) { b.Reserve(128); b.Add(result, new(name, [], null, true, depth)); }
            }
            else if (xml.NodeType == XmlNodeType.EndElement)
            { b.Reserve(128); b.Add(result, new(b.Text(xml.LocalName), [], null, true, xml.Depth)); }
            else if (xml.Depth > 0)
            { b.Reserve(128); b.Add(result, new(null, [], b.Text(xml.Value), false, xml.Depth)); }
        }
        return b.Copy(result);
    }
}
