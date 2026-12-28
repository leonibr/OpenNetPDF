namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormChoiceValuePlan(bool IsList, string? ComboValue, string[]? ListValue,
        int[] SelectedIndexes, int TopIndex, bool ValueChanged, bool Regeneration);

    // Called only while the common unpublished fill candidate holds the owner.
    // It changes no native dictionary, snapshot, default, option or appearance.
    private FormChoiceValuePlan PrepareFormChoiceValue(FormAppearanceCandidate c, PdfFormFieldInfo field,
        PdfFormFieldUpdate? update, bool regenerate)
    {
        c.Node(); c.Reserve(192);
        FormChoiceValuePlan result;
        if (field is PdfComboBoxFieldInfo combo)
        {
            if (!regenerate && update is not PdfFormComboBoxUpdate) throw Bad();
            string? value = regenerate ? combo.Value : ((PdfFormComboBoxUpdate)update!).Value;
            value = value is null ? null : CopyFormFillText(c, value);
            if (value is not null && !combo.Editable)
            {
                int matches = 0;
                foreach (var option in combo.Options) { c.Node(); if (Equal(value, option.DisplayText)) matches++; }
                if (matches == 0) throw regenerate ? c.Unsupported() : Bad();
                if (matches != 1) throw c.Unsupported();
            }
            result = new(false, value, null, [], 0, !OptionalEqual(value, combo.Value), regenerate);
        }
        else if (field is PdfListBoxFieldInfo list)
        {
            if (!regenerate && update is not PdfFormListBoxUpdate) throw Bad();
            var request = update as PdfFormListBoxUpdate;
            IReadOnlyList<int> input = regenerate ? list.SelectedIndexes : request!.SelectedIndexes;
            RequireCapacity(options.MaxFormOptions, input.Count, "MaxFormOptions", c.Operation.Name);
            if (!list.MultiSelect && input.Count > 1) throw regenerate ? c.Unsupported() : Bad();
            var indexes = c.Array<int>(input.Count, 4); int previous = -1;
            for (int i = 0; i < indexes.Length; i++)
            {
                c.Node(); int index = input[i];
                if (index <= previous || index < 0 || index >= list.Options.Count) throw regenerate ? c.Unsupported() : Bad();
                previous = indexes[i] = index;
            }
            int top = regenerate ? list.TopIndex : request!.TopIndex ?? list.TopIndex;
            if (top < 0 || list.Options.Count == 0 && top != 0 || list.Options.Count != 0 && top >= list.Options.Count)
                throw regenerate ? c.Unsupported() : Bad();
            if (regenerate)
            {
                // Inventory leaves an unresolved/inconsistent native V/I empty.
                // Never guess a row from a duplicated displayed label.
                if ((list.Value?.Count ?? 0) != indexes.Length) throw c.Unsupported();
                var matched = c.Array<bool>(indexes.Length, 1);
                if (list.Value is not null) foreach (string value in list.Value)
                {
                    bool found = false;
                    for (int i = 0; i < indexes.Length; i++)
                    {
                        c.Work(); if (matched[i] || !Equal(value, list.Options[indexes[i]].DisplayText)) continue;
                        matched[i] = found = true; break;
                    }
                    if (!found) throw c.Unsupported();
                }
            }
            string[]? values = null;
            if (indexes.Length != 0)
            {
                values = c.Array<string>(indexes.Length, IntPtr.Size);
                for (int i = 0; i < indexes.Length; i++)
                    values[i] = CopyFormFillText(c, regenerate ? list.Value![i] : list.Options[indexes[i]].DisplayText);
            }
            bool changed = !SameSelection(indexes, list.SelectedIndexes) || !SameValues(values, list.Value);
            result = new(true, null, values, indexes, top, changed, regenerate);
        }
        else throw Bad();
        if (!regenerate && result.ValueChanged && (field.Flags & PdfFormFieldFlags.ReadOnly) != 0) throw c.Unsupported();
        foreach (var widget in field.Widgets)
        {
            c.Node();
            if ((widget.Flags & PdfFormWidgetFlags.LockedContents) != 0
                || (regenerate || !result.ValueChanged) && (widget.Flags & PdfFormWidgetFlags.Locked) != 0) throw c.Unsupported();
        }
        c.Operation.Check(); return result;

        ArgumentException Bad() => new("The choice update does not match its field domain.", "updates");
        bool Equal(string a, string b)
        { c.Work(); if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) { c.Work(); if (a[i] != b[i]) return false; } return true; }
        bool OptionalEqual(string? a, string? b) => a is null ? b is null : b is not null && Equal(a, b);
        bool SameSelection(int[] a, IReadOnlyList<int> b)
        { if (a.Length != b.Count) return false; for (int i = 0; i < a.Length; i++) { c.Work(); if (a[i] != b[i]) return false; } return true; }
        bool SameValues(string[]? a, IReadOnlyList<string>? b)
        { if (a is null || b is null) return a is null && b is null; if (a.Length != b.Count) return false; for (int i = 0; i < a.Length; i++) if (!Equal(a[i], b[i])) return false; return true; }
    }

    private string PrepareFormChoiceLabels(FormAppearanceCandidate c, IReadOnlyList<PdfFormChoiceOption> options)
    {
        long length = Math.Max(0, options.Count - 1);
        foreach (var option in options)
        {
            c.Node(); length = checked(length + option.DisplayText.Length);
            foreach (char ch in option.DisplayText)
            { c.Work(); if (ch is '\r' or '\n' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029') throw c.Unsupported(); }
        }
        if (length > (Array.MaxLength - 32) / 2) throw ContentLimit("MaxAccountedStorageBytes", c.Operation.Name);
        c.Text(length); c.Reserve(32 + 2 * length);
        return string.Create((int)length, (Options: options, Candidate: c), static (destination, state) =>
        {
            int at = 0;
            for (int i = 0; i < state.Options.Count; i++)
            {
                state.Candidate.Work(); if (i != 0) destination[at++] = '\n';
                string label = state.Options[i].DisplayText;
                for (int j = 0; j < label.Length; j++) { state.Candidate.Work(); destination[at++] = label[j]; }
            }
        });
    }

    private PdfFormFieldInfo SnapshotFormChoiceValue(FormAppearanceCandidate c, PdfFormFieldInfo field,
        FormChoiceValuePlan plan, PdfFormWidgetInfo[] widgets, byte[] defaultAppearance)
    {
        c.Reserve(640); c.Node();
        if (field is PdfComboBoxFieldInfo combo && !plan.IsList)
            return new PdfComboBoxFieldInfo(combo.HierarchyIndex, combo.FullName, combo.AlternateName, combo.MappingName,
                (uint)combo.Flags, widgets, Copy(combo.Options), plan.ComboValue, combo.DefaultValue, defaultAppearance, combo.Quadding);
        if (field is PdfListBoxFieldInfo list && plan.IsList)
            return new PdfListBoxFieldInfo(list.HierarchyIndex, list.FullName, list.AlternateName, list.MappingName,
                (uint)list.Flags, widgets, Copy(list.Options), plan.ListValue,
                list.DefaultValue is null ? null : Copy(list.DefaultValue), plan.SelectedIndexes,
                Copy(list.DefaultSelectedIndexes), plan.TopIndex, defaultAppearance, list.Quadding);
        throw new InvalidOperationException("The prepared choice kind differs from its owned snapshot.");

        T[] Copy<T>(IReadOnlyList<T> source)
        { var result = c.Array<T>(source.Count, 16); for (int i = 0; i < result.Length; i++) { c.Work(); result[i] = source[i]; } return result; }
    }
}
