namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormFlattenSelection(PdfFormFlattenDataMode DataMode, PdfFormFlattenAppearanceMode AppearanceMode,
        PdfFormFlattenView View, bool[] Selected, string[] OrderedNames, PdfFormAppearanceOptions? Appearances);

    // No owner graph is changed. The common transaction subsequently snapshots
    // nested styles/fonts under the same operation and stages regeneration once.
    private FormFlattenSelection PrepareFormFlattenSelection(FormAppearanceCandidate c, PdfForm? form, PdfFormFlattenOptions? source)
    {
        source ??= new();
        var data = source.DataMode; var appearance = source.AppearanceMode; var view = source.View;
        var appearances = source.Appearances; var names = source.FieldNames;
        if (!Enum.IsDefined(data) || !Enum.IsDefined(appearance) || !Enum.IsDefined(view)) throw new ArgumentOutOfRangeException("options");
        if (appearances?.FieldNames is not null) throw new ArgumentException("Nested appearance selection must be null.", "options");
        if (appearances is not null && appearances.Styles is null) throw new ArgumentException("Appearance styles are required.", "options");
        if (appearance == PdfFormFlattenAppearanceMode.PreserveExistingNormal
            && appearances is not null && (appearances.ReplaceNativeAppearance || appearances.Styles.Count != 0))
            throw new ArgumentException("Existing-normal mode does not generate or replace artwork.", "options");
        if (appearances is not null)
        {
            PdfFormAppearanceStyle[] copiedStyles = appearance == PdfFormFlattenAppearanceMode.PreserveExistingNormal ? [] : SnapshotFormAppearanceStyles(c, appearances.Styles);
            c.Reserve(128); appearances = new PdfFormAppearanceOptions { Styles = copiedStyles, ReplaceNativeAppearance = appearances.ReplaceNativeAppearance };
        }
        int count = names?.Count ?? 0;
        RequireCapacity(options.MaxFormFields, count, "MaxFormFields", c.Operation.Name);
        string[]? copiedNames = names is null ? null : c.Array<string>(count, IntPtr.Size);
        for (int i = 0; i < count; i++)
        {
            string name = names![i] ?? throw new ArgumentException("Null field selector.", "options");
            copiedNames![i] = FlattenName(name);
            for (int j = 0; j < i; j++) if (Equal(copiedNames[j], copiedNames[i])) throw new ArgumentException("Duplicate field selector.", "options");
        }
        if (form is null && count != 0) throw new ArgumentException("The field selector is not present.", "options");
        var selected = c.Array<bool>(form?.Fields.Count ?? 0, 1); int selectedCount = 0;
        if (form is not null)
        {
            if (copiedNames is null) { for (int i = 0; i < selected.Length; i++) { c.Node(); selected[i] = true; } selectedCount = selected.Length; }
            else foreach (string name in copiedNames)
            {
                int found = -1;
                for (int i = 0; i < form.Fields.Count; i++) if (Equal(name, form.Fields[i].FullName))
                { if (found >= 0) throw c.Unsupported(); found = i; }
                if (found < 0) throw new ArgumentException("The field selector is not present.", "options");
                selected[found] = true; selectedCount++;
            }
        }
        var ordered = c.Array<string>(selectedCount, IntPtr.Size); int at = 0;
        for (int i = 0; i < selected.Length; i++)
        {
            c.Node(); if (!selected[i]) continue; var field = form!.Fields[i];
            if (appearance == PdfFormFlattenAppearanceMode.PreserveExistingNormal && field is PdfTextFieldInfo text
                && (field.Flags & PdfFormFieldFlags.Password) != 0
                && (text.ValueRedacted || text.DefaultValueRedacted || text.RichTextRedacted || !string.IsNullOrEmpty(text.Value) || !string.IsNullOrEmpty(text.DefaultValue))) throw c.Unsupported();
            ordered[at++] = FlattenName(field.FullName);
        }
        c.Reserve(192); c.Operation.Check(); return new(data, appearance, view, selected, ordered, appearances);

        string FlattenName(string text)
        {
            c.Text(checked(2L * text.Length)); c.Reserve(64L + 2L * text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                c.Work(); if (char.IsHighSurrogate(text[i])) { if (++i == text.Length || !char.IsLowSurrogate(text[i])) throw new ArgumentException("Invalid Unicode selector.", "options"); }
                else if (char.IsLowSurrogate(text[i])) throw new ArgumentException("Invalid Unicode selector.", "options");
            }
            return string.Create(text.Length, (Text: text, Candidate: c), static (destination, state) =>
            { for (int i = 0; i < destination.Length; i++) { state.Candidate.Work(); destination[i] = state.Text[i]; } });
        }
        bool Equal(string a, string b)
        { c.Work(); if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) { c.Work(); if (a[i] != b[i]) return false; } return true; }
    }

    private static bool SuppressFormFlattenWidget(FormAppearanceCandidate c, PdfFormFieldInfo field,
        PdfFormWidgetInfo widget, PdfFormFlattenView view)
    {
        c.Node(); var flags = widget.Flags;
        if ((flags & PdfFormWidgetFlags.ToggleNoView) != 0) throw c.Unsupported();
        bool suppressed = (flags & PdfFormWidgetFlags.Hidden) != 0
            || (view == PdfFormFlattenView.Screen ? (flags & PdfFormWidgetFlags.NoView) != 0 : (flags & PdfFormWidgetFlags.Print) == 0);
        var rect = widget.Rectangle;
        if (field is PdfUnsignedSignatureFieldInfo && (rect.Left == rect.Right || rect.Bottom == rect.Top)) suppressed = true;
        if (!suppressed && (flags & (PdfFormWidgetFlags.NoZoom | PdfFormWidgetFlags.NoRotate)) != 0) throw c.Unsupported();
        // Invisible alone does not suppress the standard Widget subtype.
        return suppressed;
    }

    private PdfFormFlattenResult FormFlattenReport(FormAppearanceCandidate c, PdfForm form, FormFlattenSelection selection,
        int painted, int suppressed)
    {
        int remaining = selection.DataMode == PdfFormFlattenDataMode.RetainSelectedFields ? form.Fields.Count : form.Fields.Count - selection.OrderedNames.Length;
        var retained = c.Array<string>(remaining, IntPtr.Size); var removed = c.Array<string>(form.Fields.Count - remaining, IntPtr.Size);
        int keep = 0, drop = 0;
        for (int i = 0; i < form.Fields.Count; i++)
        {
            c.Node(); string name = form.Fields[i].FullName;
            c.Reserve(64L + 2L * name.Length); c.Work(name.Length);
            string detached = string.Create(name.Length, (Name: name, Candidate: c), static (destination, state) =>
            { for (int j = 0; j < destination.Length; j++) { state.Candidate.Work(); destination[j] = state.Name[j]; } });
            if (selection.Selected[i] && selection.DataMode == PdfFormFlattenDataMode.RemoveSelectedFields) removed[drop++] = detached;
            else retained[keep++] = detached;
        }
        c.Reserve(256); c.Operation.Check(); return new(selection.OrderedNames, removed, retained, painted, suppressed,
            selection.AppearanceMode == PdfFormFlattenAppearanceMode.PreserveExistingNormal);
    }
}
