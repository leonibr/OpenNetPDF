namespace PdfLibrary;

// The codec owns immutable wire strings. This mapping retains only typed requests
// and report names; the owning importer must stage once, close its source if
// requested, then publish the I43 candidate once. It never invokes public Fill.
internal sealed class FormDataImportPlan
{
    internal readonly PdfFormFieldUpdate[] Updates;
    internal readonly string[] Applied, Unchanged;

    private FormDataImportPlan(PdfFormFieldUpdate[] updates, string[] applied, string[] unchanged)
    { Updates = updates; Applied = applied; Unchanged = unchanged; }

    internal static FormDataImportPlan Create(FormDataTransport transport, PdfForm? form,
        PdfFormDataFormat format, PdfFormDataMissingValueBehavior missing, FormDataImportBudget b,
        Func<PdfTextFieldInfo, string> targetDefaultStyle)
    {
        if (form is null) throw new InvalidOperationException("Form data requires an existing target form.");
        b.Reserve(256);
        var updates = new List<PdfFormFieldUpdate>(); var applied = new List<string>(); var unchanged = new List<string>();
        for (int recordIndex = 0; recordIndex < transport.Fields.Length; recordIndex++)
        {
            b.Node(); var record = transport.Fields[recordIndex];
            for (int prior = 0; prior < recordIndex; prior++)
                if (b.Equal(record.FullName, transport.Fields[prior].FullName)) throw b.Malformed();
            PdfFormFieldInfo? field = null;
            foreach (var candidate in form.Fields)
            {
                b.Node(); if (!b.Equal(record.FullName, candidate.FullName)) continue;
                if (field is not null) throw b.Unsupported(); field = candidate;
            }
            if (field is null) throw b.Malformed();
            Witness(record, field);
            if (field is PdfPushButtonFieldInfo or PdfUnsignedSignatureFieldInfo)
            {
                if (record.Kind != FormDataValueKind.Missing || record.RichXml is not null) throw b.Malformed();
                b.Add(unchanged, record.FullName); continue;
            }
            if (record.Kind == FormDataValueKind.Missing && record.RichXml is null
                && missing == PdfFormDataMissingValueBehavior.Preserve)
            { b.Add(unchanged, record.FullName); continue; }
            bool clear = record.Kind == FormDataValueKind.Null
                || record.Kind == FormDataValueKind.Missing && missing == PdfFormDataMissingValueBehavior.ClearNamedFields;
            if ((clear || record.Kind == FormDataValueKind.Missing) && record.RichXml is not null) throw b.Malformed();
            if (field is not PdfTextFieldInfo && record.RichXml is not null) throw b.Unsupported();
            b.Reserve(128); PdfFormFieldUpdate update;
            switch (field)
            {
                case PdfTextFieldInfo text:
                {
                    string? value = clear ? null : Scalar(record, FormDataValueKind.Text);
                    bool password = (text.Flags & PdfFormFieldFlags.Password) != 0;
                    if (password && (!string.IsNullOrEmpty(value) || record.RichXml is not null)) throw b.Malformed();
                    if (value is not null) TextDomain(text, value);
                    PdfFormRichText? rich = null;
                    bool richTarget = text.RichText is not null || (text.Flags & PdfFormFieldFlags.RichText) != 0;
                    if (record.RichXml is { } xml)
                    {
                        if (!richTarget) throw b.Unsupported();
                        string style = targetDefaultStyle(text);
                        b.Reserve(96); rich = new(xml, style);
                        FormRichTextValidation.Validate(rich, b.MaxTextBytes, b.MaxDepth, 7, b.Reserve, b.Work,
                            () => b.Node(), () => b.Unsupported(), () => b.Malformed(),
                            name => b.Limit(name == "MaxFormDepth" ? "MaxDepth" : name));
                        int cursor = 0;
                        FormRichTextProjection.Visit(xml, b.MaxTextBytes, b.MaxDepth, b.Reserve, b.Work,
                            () => b.Node(), chunk =>
                            {
                                b.Work(chunk.Length);
                                if (value is null || chunk.Length > value.Length - cursor
                                    || !value.AsSpan(cursor, chunk.Length).SequenceEqual(chunk.AsSpan())) throw b.Malformed();
                                cursor += chunk.Length;
                            }, () => b.Unsupported(), name => b.Limit(name));
                        if (value is null || cursor != value.Length) throw b.Malformed();
                    }
                    else if (richTarget && !clear) throw b.Malformed();
                    update = new PdfFormTextUpdate(record.FullName, value, rich); break;
                }
                case PdfCheckBoxFieldInfo check:
                {
                    string? state = clear ? null : Scalar(record, StateKind());
                    if (state is not null and not "Off") RequireOnState(check, state, false);
                    update = new PdfFormCheckBoxUpdate(record.FullName, state); break;
                }
                case PdfRadioFieldInfo radio:
                {
                    string? state = clear ? null : Scalar(record, StateKind());
                    int? selected = state is null or "Off" ? null : RequireOnState(radio, state, true);
                    if (selected is null && (radio.Flags & PdfFormFieldFlags.NoToggleToOff) != 0) throw b.Malformed();
                    update = new PdfFormRadioUpdate(record.FullName, selected); break;
                }
                case PdfComboBoxFieldInfo combo:
                {
                    string? value = clear ? null : Scalar(record, FormDataValueKind.Text);
                    if (value is not null && !combo.Editable) _ = OptionIndex(value, combo.Options);
                    update = new PdfFormComboBoxUpdate(record.FullName, value); break;
                }
                case PdfListBoxFieldInfo list:
                {
                    if (!clear && record.Kind is not (FormDataValueKind.Text or FormDataValueKind.TextArray)) throw b.Malformed();
                    int length = clear ? 0 : record.Values.Length;
                    if (!list.MultiSelect && length > 1) throw b.Malformed();
                    var indexes = b.Array<int>(length, sizeof(int));
                    for (int i = 0; i < indexes.Length; i++)
                    {
                        indexes[i] = OptionIndex(record.Values[i], list.Options);
                        if (i != 0 && indexes[i] <= indexes[i - 1]) throw b.Malformed();
                    }
                    // The public immutable request copies its index collection.
                    b.Reserve(128L + sizeof(int) * (long)length); b.Work(length);
                    update = new PdfFormListBoxUpdate(record.FullName, indexes); break;
                }
                default: throw b.Unsupported();
            }
            b.Add(updates, update); b.Add(applied, record.FullName);
        }
        b.Reserve(128);
        return new(b.Finish(updates), b.Finish(applied), b.Finish(unchanged));

        FormDataValueKind StateKind() => format == PdfFormDataFormat.Fdf ? FormDataValueKind.Name : FormDataValueKind.Text;

        string Scalar(FormDataRecord record, FormDataValueKind kind)
        {
            b.Node(); if (record.Kind != kind || record.Values.Length != 1) throw b.Malformed();
            return record.Values[0];
        }

        void Witness(FormDataRecord record, PdfFormFieldInfo field)
        {
            var options = field is PdfComboBoxFieldInfo combo ? combo.Options
                : field is PdfListBoxFieldInfo list ? list.Options : null;
            if (options is null)
            { if (record.ChoiceOptions is not null) throw b.Unsupported(); return; }
            if (format != PdfFormDataFormat.Fdf) return;
            if (record.ChoiceOptions is not { } witness || witness.Length != options.Count) throw b.Unsupported();
            for (int i = 0; i < witness.Length; i++)
            { b.Node(); if (!b.Equal(witness[i], options[i].DisplayText)) throw b.Unsupported(); }
        }

        int OptionIndex(string value, IReadOnlyList<PdfFormChoiceOption> options)
        {
            int index = -1;
            for (int i = 0; i < options.Count; i++)
            {
                b.Node(); if (!b.Equal(value, options[i].DisplayText)) continue;
                if (index >= 0) throw b.Unsupported(); index = i;
            }
            if (index < 0) throw b.Malformed(); return index;
        }

        int RequireOnState(PdfFormFieldInfo field, string state, bool radio)
        {
            int index = -1;
            for (int i = 0; i < field.Widgets.Count; i++)
            {
                b.Node(); if (field.Widgets[i].OnStateName is not { } on || !b.Equal(state, on)) continue;
                if (radio && index >= 0 && (field.Flags & PdfFormFieldFlags.RadiosInUnison) == 0) throw b.Unsupported();
                if (index < 0) index = i;
            }
            if (index < 0) throw b.Malformed(); return index;
        }

        void TextDomain(PdfTextFieldInfo field, string value)
        {
            int scalars = 0;
            for (int i = 0; i < value.Length; i++)
            {
                b.Work(); char ch = value[i];
                if (char.IsSurrogate(ch))
                {
                    if (!char.IsHighSurrogate(ch) || ++i >= value.Length || !char.IsLowSurrogate(value[i])) throw b.Malformed();
                    b.Work();
                }
                if ((field.Flags & PdfFormFieldFlags.Multiline) == 0
                    && ch is '\r' or '\n' or '\u000b' or '\u000c' or '\u0085' or '\u2028' or '\u2029') throw b.Malformed();
                scalars++;
            }
            if (field.MaximumLength is { } maximum && scalars > maximum) throw b.Malformed();
        }
    }
}
