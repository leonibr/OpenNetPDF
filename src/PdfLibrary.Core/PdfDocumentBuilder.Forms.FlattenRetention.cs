namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormFlattenRetainedPart(OwnedFormPart Part, CopiedPdfObject[] HierarchyObjects);
    private sealed record FormFlattenRetention(FormFlattenRetainedPart[] Parts, CopiedPdfBatch[] RemovedRoots,
        (CopiedPdfObject Object, CopiedPdfValue Value)[] Values,
        (CopiedPdfObject Object, CopiedPdfValue Output)[] Outputs);

    // Produces dense owned snapshots and BOTH semantic and output DAG changes.
    // Publishing only output Kids/Fields would leave deleted private data rooted
    // by the ordinary rewrite inventory. Nothing here mutates an existing batch.
    private FormFlattenRetention StageFormFlattenRetention(FormAppearanceCandidate c, OwnedFormPart[] parts,
        FormFlattenSelection selection, Func<CopiedPdfObject, CopiedPdfValue> value,
        Func<CopiedPdfObject, CopiedPdfValue> output)
    {
        c.Reserve(256); var retained = new List<FormFlattenRetainedPart>(); var removed = new List<CopiedPdfBatch>();
        var changes = new List<(CopiedPdfObject, CopiedPdfValue)>(); var outputs = new List<(CopiedPdfObject, CopiedPdfValue)>();
        foreach (var part in parts)
        {
            c.Node(); var form = part.Snapshot;
            if (part.Batch.FormHierarchyObjects.Length != form.Hierarchy.Count) throw new InvalidOperationException("Form hierarchy binding differs from its snapshot.");
            var selected = c.Array<bool>(form.Fields.Count, 1); var keep = c.Array<bool>(form.Hierarchy.Count, 1);
            var indexes = c.Array<int>(form.Hierarchy.Count, 4); int fieldCount = 0;
            for (int i = 0; i < form.Fields.Count; i++)
            { selected[i] = Chosen(form.Fields[i].FullName); if (!selected[i] || selection.DataMode == PdfFormFlattenDataMode.RetainSelectedFields) fieldCount++; }
            foreach (var node in form.Hierarchy)
            {
                c.Node(); if (!node.IsTerminal || Chosen(node.FullName) && selection.DataMode == PdfFormFlattenDataMode.RemoveSelectedFields) continue;
                int current = node.Index, depth = 0;
                while (true)
                {
                    c.Node(); if (++depth > options.MaxFormDepth) throw ContentLimit("MaxFormDepth", c.Operation.Name);
                    keep[current] = true; if (form.Hierarchy[current].ParentIndex is not { } parent) break; current = parent;
                }
            }
            int nodeCount = 0;
            foreach (var node in form.Hierarchy)
            {
                c.Node(); indexes[node.Index] = keep[node.Index] ? nodeCount++ : -1;
                if (keep[node.Index] || node.IsTerminal) continue;
                // Empty ancestors may lose inherited values that were already
                // materialized at terminals. Independently surviving metadata
                // cannot be erased or promoted into an invented terminal field.
                foreach (var entry in output(part.Batch.FormHierarchyObjects[node.Index]).Entries)
                {
                    c.Node(); if (Key(entry.Name, "T") || Key(entry.Name, "Parent") || Key(entry.Name, "Kids") || Inherited(entry.Name)) continue;
                    throw c.Unsupported(); // native-empty-ancestor-semantics
                }
            }
            if (fieldCount == 0 && nodeCount == 0) { Add(removed, part.Batch); continue; }
            var native = c.Array<CopiedPdfObject>(nodeCount, IntPtr.Size); var hierarchy = c.Array<PdfFormHierarchyNode>(nodeCount, IntPtr.Size);
            foreach (var node in form.Hierarchy) if (keep[node.Index]) native[indexes[node.Index]] = part.Batch.FormHierarchyObjects[node.Index];
            var widgets = new List<OwnedFormWidget>(); c.Reserve(64);
            var fieldIndexes = c.Array<int>(form.Fields.Count, 4); int fieldAt = 0;
            for (int i = 0; i < fieldIndexes.Length; i++)
            { c.Node(); fieldIndexes[i] = selected[i] && selection.DataMode == PdfFormFlattenDataMode.RemoveSelectedFields ? -1 : fieldAt++; }
            foreach (var widget in part.Widgets)
            { c.Node(); if (!selected[widget.Field]) { c.Reserve(80); Add(widgets, new(widget.Page, widget.Native, fieldIndexes[widget.Field], widget.Info, widget.Merged)); } }
            foreach (var node in form.Hierarchy)
            {
                c.Node(); if (!keep[node.Index]) continue;
                var children = new List<int>(); var childReferences = new List<CopiedPdfValue>(); c.Reserve(128);
                foreach (int child in node.ChildIndexes)
                { c.Node(); if (keep[child]) { Add(children, indexes[child]); Add(childReferences, Reference(part.Batch.FormHierarchyObjects[child])); } }
                foreach (var widget in widgets)
                {
                    c.Node(); var originalParent = FormEntry(output(widget.Native), "Parent")?.Target;
                    if (ReferenceEquals(originalParent, part.Batch.FormHierarchyObjects[node.Index])) Add(childReferences, Reference(widget.Native));
                }
                int? parent = node.ParentIndex is { } oldParent ? indexes[oldParent] : null;
                c.Reserve(256); hierarchy[indexes[node.Index]] = new(indexes[node.Index], parent, node.PartialName, node.FullName, node.IsTerminal, Copy(children, 4));
                var target = part.Batch.FormHierarchyObjects[node.Index];
                var semantic = Rebuild(value(target), node.IsTerminal, childReferences, null);
                var emitted = Rebuild(output(target), node.IsTerminal, childReferences, parent is null ? null : native[parent.Value]);
                Add(changes, (target, semantic)); Add(outputs, (target, emitted));
            }
            var fields = c.Array<PdfFormFieldInfo>(fieldCount, IntPtr.Size); uint signatureFlags = 0; bool need = false;
            for (int i = 0; i < form.Fields.Count; i++)
            {
                c.Node(); int next = fieldIndexes[i]; if (next < 0) continue;
                var infos = new List<PdfFormWidgetInfo>(); c.Reserve(64);
                foreach (var widget in widgets) if (widget.Field == next)
                { c.Node(); Add(infos, widget.Info); if (!FormWidgetKnownCurrent(c, widget.Native, value)) need = true; }
                fields[next] = FormSnapshotProjection.Field(form.Fields[i], indexes[form.Fields[i].HierarchyIndex], form.Fields[i].FullName,
                    Copy(infos, IntPtr.Size), c.Reserve, c.Work);
                if (fields[next] is PdfUnsignedSignatureFieldInfo) signatureFlags |= 1;
            }
            var root = part.Batch.FormRoot?.Target ?? throw c.Malformed();
            var roots = new List<CopiedPdfValue>(); c.Reserve(64);
            foreach (var node in form.Hierarchy) if (keep[node.Index] && node.ParentIndex is null) Add(roots, Reference(part.Batch.FormHierarchyObjects[node.Index]));
            var rootValue = ReplaceFormEntry(c, value(root), "Fields", ArrayValue(Copy(roots, IntPtr.Size)));
            rootValue = ReplaceFormEntry(c, rootValue, "NeedAppearances", Boolean(need));
            rootValue = ReplaceFormEntry(c, rootValue, "SigFlags", signatureFlags == 0 ? null : c.Number(signatureFlags));
            rootValue = PruneDefaultFonts(rootValue, fields);
            Add(changes, (root, rootValue)); Add(outputs, (root, rootValue));
            c.Reserve(384); var snapshot = new PdfForm(fields, hierarchy, need, signatureFlags);
            c.Reserve(192); Add(retained, new(part with { Snapshot = snapshot, Widgets = Copy(widgets, IntPtr.Size) }, native));
        }
        c.Reserve(192); c.Operation.Check(); return new(Copy(retained, IntPtr.Size), Copy(removed, IntPtr.Size), Copy(changes, 24), Copy(outputs, 24));

        CopiedPdfValue Rebuild(CopiedPdfValue dictionary, bool terminal, List<CopiedPdfValue> kids, CopiedPdfObject? parent)
        {
            var entries = new List<CopiedPdfEntry>(); c.Reserve(64);
            foreach (var entry in dictionary.Entries)
            {
                c.Node(); if (Key(entry.Name, "Kids") || Key(entry.Name, "Parent") || WidgetOnly(entry.Name) || !terminal && Inherited(entry.Name)) continue;
                Add(entries, entry);
            }
            if (kids.Count != 0) Add(entries, c.Entry("Kids", ArrayValue(Copy(kids, IntPtr.Size))));
            if (parent is not null) Add(entries, c.Entry("Parent", Reference(parent)));
            return c.Dictionary(Copy(entries, 24));
        }
        CopiedPdfValue PruneDefaultFonts(CopiedPdfValue root, PdfFormFieldInfo[] fields)
        {
            var raw = FormEntry(root, "DR"); if (raw is null) return root; var dr = FormAppearanceResolve(c, raw);
            if (dr.Kind != CopiedPdfKind.Dictionary) throw c.Malformed(); var fontRaw = FormEntry(dr, "Font"); if (fontRaw is null) return root;
            var fontMap = FormAppearanceResolve(c, fontRaw); if (fontMap.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
            var entries = new List<CopiedPdfEntry>(); c.Reserve(64);
            foreach (var font in fontMap.Entries)
            {
                bool used = false;
                foreach (var field in fields)
                {
                    c.Node(); IReadOnlyList<byte>? da = field switch { PdfTextFieldInfo text => text.DefaultAppearance, PdfComboBoxFieldInfo combo => combo.DefaultAppearance, PdfListBoxFieldInfo list => list.DefaultAppearance, _ => null };
                    if (da is not null && UsesFont(da, font.Name)) used = true;
                }
                // A surviving native root DA is independent retained semantics;
                // its resource cannot be discarded merely because the same font
                // is absent from the detached Tx/Ch snapshot conveniences.
                if (FormEntry(root, "DA") is { } rootDa)
                {
                    rootDa = FormAppearanceResolve(c, rootDa); if (rootDa.Kind != CopiedPdfKind.String) throw c.Malformed();
                    if (UsesFont(rootDa.Bytes, font.Name)) used = true;
                }
                if (used) Add(entries, font);
            }
            var next = ReplaceFormEntry(c, dr, "Font", entries.Count == 0 ? null : c.Dictionary(Copy(entries, 24)));
            return ReplaceFormEntry(c, root, "DR", next.Entries.Length == 0 ? null : next);
        }
        bool UsesFont(IReadOnlyList<byte> da, byte[] key)
        {
            for (int i = 0; i < da.Count;)
            {
                c.Work(); byte b = da[i++];
                if (b == '%') { while (i < da.Count && da[i] is not (10 or 13)) { c.Work(); i++; } continue; }
                if (b != '/') continue; int at = 0; bool same = true;
                while (i < da.Count && !Delimiter(da[i]))
                {
                    c.Work(); int value = da[i++];
                    if (value == '#')
                    { if (i > da.Count - 2 || Hex(da[i]) < 0 || Hex(da[i + 1]) < 0) throw c.Malformed(); value = Hex(da[i]) * 16 + Hex(da[i + 1]); i += 2; }
                    if (at >= key.Length || key[at] != value) same = false; at++;
                }
                if (same && at == key.Length) return true;
            }
            return false;
        }
        bool Chosen(string name) { foreach (string chosen in selection.OrderedNames) if (TextEqual(chosen, name)) return true; return false; }
        bool TextEqual(string a, string b) { c.Work(); if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) { c.Work(); if (a[i] != b[i]) return false; } return true; }
        bool Key(byte[] a, string b) { c.Work(); if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) { c.Work(); if (a[i] != b[i]) return false; } return true; }
        bool Inherited(byte[] key) => Key(key, "FT") || Key(key, "Ff") || Key(key, "V") || Key(key, "DV") || Key(key, "DA") || Key(key, "Q") || Key(key, "MaxLen") || Key(key, "Opt");
        bool WidgetOnly(byte[] key) => Key(key, "Type") || Key(key, "Subtype") || Key(key, "Rect") || Key(key, "P") || Key(key, "F") || Key(key, "AP") || Key(key, "AS") || Key(key, "MK") || Key(key, "Border") || Key(key, "BS") || Key(key, "H") || Key(key, "OC");
        CopiedPdfValue Reference(CopiedPdfObject obj) { c.Node(); c.Reserve(128); return new(CopiedPdfKind.Reference, target: obj); }
        CopiedPdfValue ArrayValue(CopiedPdfValue[] items) { c.Node(); c.Reserve(128); return new(CopiedPdfKind.Array, items: items); }
        CopiedPdfValue Boolean(bool yes) { c.Node(); c.Reserve(128); return new(CopiedPdfKind.Boolean, integer: yes ? 1 : 0); }
        T[] Copy<T>(List<T> list, int size) { var result = c.Array<T>(list.Count, size); for (int i = 0; i < result.Length; i++) { c.Work(); result[i] = list[i]; } return result; }
        void Add<T>(List<T> list, T item) { c.Node(); if (list.Count == list.Capacity) { int capacity = checked(Math.Max(4, list.Capacity * 2)); c.Reserve(96L + 32L * capacity); list.Capacity = capacity; } list.Add(item); }
        static bool Delimiter(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32 or (byte)'/' or (byte)'%' or (byte)'[' or (byte)']' or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'{' or (byte)'}';
        static int Hex(byte b) => b is >= (byte)'0' and <= (byte)'9' ? b - '0' : b is >= (byte)'A' and <= (byte)'F' ? b - 'A' + 10 : b is >= (byte)'a' and <= (byte)'f' ? b - 'a' + 10 : -1;
    }
}
