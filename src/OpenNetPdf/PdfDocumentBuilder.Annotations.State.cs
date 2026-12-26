namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static bool AnnotationClosureUsesImage(CopiedPdfObject[] objects,int count,PdfImage image,Action<long> work)
    {
        for(int i=0;i<count;i++){work(1);if(ReferenceEquals(objects[i].ContentEditImage,image))return true;}return false;
    }

    private bool annotationOwnerActive;
    private sealed record OwnedAnnotation(CopiedPdfBatch Batch, CopiedPdfObject Native, PdfAnnotationInfo Info, OptionalContentBinding? Optional = null, bool InertOptionalContent = false)
    { internal readonly CopiedPdfValue Reference = new(CopiedPdfKind.Reference, target: Native); }
    private sealed record AnnotationSlot(NavigationLink? Link, CopiedPdfObject? Widget, OwnedAnnotation? Annotation, PdfAnnotationInfo? Source = null);
    private sealed class AnnotationCandidate(PdfDocumentBuilder owner, PatternOperation operation)
    {
        internal readonly PatternOperation Operation = operation;
        internal AnnotationStampResources? StampResources;
        internal long Storage, Nodes, TextBytes, Points, AppearanceBytes;
        internal void Work(long n = 1) => Operation.Charge(n);
        internal void Reserve(long n) { Operation.Reserve(n); Storage = checked(Storage + n); }
        internal void Release(long n) { Operation.Release(n); Storage -= n; }
        internal void Node(long n = 1) { Work(n); RequireCapacity(owner.options.MaxAnnotationNodes, Nodes = checked(Nodes + n), "MaxAnnotationNodes", Operation.Name); }
        internal void Point(long n) { Work(n); RequireCapacity(owner.options.MaxAnnotationPoints, Points = checked(Points + n), "MaxAnnotationPoints", Operation.Name); }
        internal void Text(long n) { Work(n); RequireCapacity(owner.options.MaxAnnotationTextBytes, TextBytes = checked(TextBytes + n), "MaxAnnotationTextBytes", Operation.Name); }
        internal void Appearance(long n) { Work(n); RequireCapacity(owner.options.MaxAnnotationAppearanceBytes, AppearanceBytes = checked(AppearanceBytes + n), "MaxAnnotationAppearanceBytes", Operation.Name); }
        internal T[] Array<T>(int n, int size = 16) { if (n < 0 || n > System.Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Operation.Name); Reserve(ImportArrayStorage(n, size)); Work(n); var result=new T[n];if((object)result is byte[] bytes)Operation.OwnPlaintext(bytes);return result; }
        internal PdfException Unsupported() => new("UnsupportedFeature", Operation.Name, featureId: "PDF-043");
        internal CopiedPdfValue Ref(CopiedPdfObject o) { Node(); Reserve(128); return new(CopiedPdfKind.Reference, target: o); }
        internal CopiedPdfValue Number(double n) { Node(); Reserve(128); return new(CopiedPdfKind.Number, real: n); }
        internal CopiedPdfValue Bool(bool value) { Node(); Reserve(128); return new(CopiedPdfKind.Boolean, integer: value ? 1 : 0); }
        internal byte[] Ascii(string s) { var bytes = Array<byte>(s.Length, 1); for (int i = 0; i < bytes.Length; i++) { Work(); if (s[i] > 127) throw new InvalidOperationException(); bytes[i] = (byte)s[i]; } return bytes; }
        internal CopiedPdfValue Name(string s) { Node(); Reserve(128); return new(CopiedPdfKind.Name, bytes: Ascii(s)); }
        internal CopiedPdfEntry Entry(string name, CopiedPdfValue value) { Node(); return new(Ascii(name), value); }
        internal CopiedPdfValue Dict(CopiedPdfEntry[] entries) { Node(entries.Length + 1); Reserve(128); return new(CopiedPdfKind.Dictionary, entries: entries); }
        internal CopiedPdfValue Values(CopiedPdfValue[] items) { Node(items.Length + 1); Reserve(128); return new(CopiedPdfKind.Array, items: items); }
        internal string? Copy(string? s)
        {
            if (s is null) return null; Text(3L * s.Length); Reserve(128L + 2L * s.Length);
            for (int i = 0; i < s.Length; i++) { Work(); if (char.IsHighSurrogate(s[i])) { if (++i >= s.Length || !char.IsLowSurrogate(s[i])) throw new ArgumentException("Invalid Unicode annotation text.", "annotation"); } else if (char.IsLowSurrogate(s[i])) throw new ArgumentException("Invalid Unicode annotation text.", "annotation"); }
            return string.Create(s.Length, (s, this), static (span, state) => { for (int i = 0; i < span.Length; i++) { state.Item2.Work(); span[i] = state.s[i]; } });
        }
        internal CopiedPdfValue String(string s)
        {
            var bytes = Array<byte>(checked(2 + 2 * s.Length), 1); bytes[0] = 254; bytes[1] = 255;
            for (int i = 0; i < s.Length; i++) { Work(); bytes[2 + 2 * i] = (byte)(s[i] >> 8); bytes[3 + 2 * i] = (byte)s[i]; }
            Node(); Reserve(128); return new(CopiedPdfKind.String, bytes: bytes);
        }
        internal CopiedPdfValue Rectangle(PdfPageBox r)
        { var items = Array<CopiedPdfValue>(4, IntPtr.Size); items[0] = Number(r.Left); items[1] = Number(r.Bottom); items[2] = Number(r.Right); items[3] = Number(r.Top); return Values(items); }
    }

    private (Page Page, AnnotationSlot[] Slots)[] BindImportedAnnotations(CopiedPdfBatch batch, Page[] destination, int offset,
        NavigationPageLinks? links, Action<long> reserve, Action<long> work, string operation, bool activeOptionalContent,
        NativeOptionalDefinition[]? optionalDefinitions)
    {
        int occurrences = destination.Length - offset; reserve(ImportArrayStorage(occurrences, 24)); var result = new (Page, AnnotationSlot[])[occurrences];
        for (int occurrence = 0; occurrence < occurrences; occurrence++)
        {
            int count = 0; foreach (var row in batch.AnnotationSlots) { work(1); if (row.Occurrence == occurrence) count++; }
            if (count > options.MaxAnnotationsPerPage) throw ContentLimit("MaxAnnotationsPerPage", operation);
            reserve(ImportArrayStorage(count, IntPtr.Size)); var slots = new AnnotationSlot[count]; int at = 0; var page = destination[offset + occurrence];
            foreach (var row in batch.AnnotationSlots)
            {
                work(1); if (row.Occurrence != occurrence) continue; reserve(128);
                if (row.Annotation is { } native)
                {
                    if (activeOptionalContent && row.InertOptionalContent) throw new InvalidOperationException("Import would activate retained formerly inert annotation content.");
                    reserve(256); slots[at++] = new(null, null, new(batch, native, BoundInfo(row.Info, native.Value), InertOptionalContent: row.InertOptionalContent));
                    var old = native.FormOutputValue ?? native.Value; reserve(512 + ImportArrayStorage(old.Entries.Length + 1, 24));
                    var entries = new CopiedPdfEntry[old.Entries.Length + 1]; for (int i = 0; i < old.Entries.Length; i++) { work(1); entries[i] = old.Entries[i]; }
                    var proxy = new CopiedPdfObject(-1, CopiedPdfStreamKind.None) { AnnotationPageIdentity = page };
                    entries[^1] = new("P"u8.ToArray(), new(CopiedPdfKind.Reference, target: proxy)); native.FormOutputValue = new(CopiedPdfKind.Dictionary, entries: entries);
                }
                else if (row.LinkIndex >= 0)
                {
                    NavigationLink? found = null;
                    for (var group = links; group is not null; group = group.Next)
                    { work(1); if (!ReferenceEquals(group.Page, page)) continue; foreach (var link in group.Links) { work(1); if (ReferenceEquals(link.Batch, batch) && link.SourcePageIndex == row.SourcePage && link.SourceLinkIndex == row.LinkIndex) found = link; } }
                    if (found is null) continue; // The explicit navigation DropReferences policy removed this link.
                    slots[at++] = new(found, null, null, found.Native is { } raw ? BoundInfo(row.Info, raw) : row.Info);
                }
                else
                {
                    CopiedPdfObject? widget = null;
                    foreach (var binding in batch.FormAnnotationOrder) { work(1); if (binding.OccurrencePage == occurrence && binding.Ordinal == row.Ordinal) widget = binding.Widget; }
                    if (widget is null) throw new InvalidOperationException("An imported widget has no field owner."); slots[at++] = new(null, widget, null, BoundInfo(row.Info, widget.Value));
                }
            }
            if (at != slots.Length) { reserve(ImportArrayStorage(at, IntPtr.Size)); var kept = new AnnotationSlot[at]; for (int i = 0; i < at; i++) { work(1); kept[i] = slots[i]; } slots = kept; }
            result[occurrence] = (page, slots);
        }
        return result;

        PdfAnnotationInfo BoundInfo(PdfAnnotationInfo info, CopiedPdfValue dictionary)
        {
            if (optionalDefinitions is null) return info;
            while (dictionary.Kind == CopiedPdfKind.Reference) { work(1); dictionary = dictionary.Target!.Value; }
            var raw = FormEntry(dictionary, "OC"); if (raw is null || raw.Kind == CopiedPdfKind.Null) return info;
            NativeOptionalDefinition? selected = null;
            foreach (var definition in optionalDefinitions)
            { work(1); if (ReferenceEquals(raw, definition.Value) || raw.Kind == CopiedPdfKind.Reference && definition.Value.Kind == CopiedPdfKind.Reference && ReferenceEquals(raw.Target, definition.Value.Target)) { selected = definition; break; } }
            if (selected is null) throw new InvalidOperationException("An imported annotation membership was not captured.");
            reserve(1280); return AnnotationSnapshots.WithCommon(info, AnnotationCommon(info, info.Index) with { OptionalContentId = selected.Id });
        }
    }

    private void VisitPageAnnotations(Page page, OwnedFormPart[] parts, Action<OwnedFormWidget?, NavigationLink?, OwnedAnnotation?> visit, Action<long> work)
    {
        var links = NavigationLinksFor(page, work)?.Links ?? [];
        foreach (var slot in page.AnnotationOrder)
        {
            work(1);
            if (slot.Link is { } oldLink)
            {foreach(var link in links){work(1);if(SameNavigationLinkIdentity(link,oldLink)){visit(null,link,null);break;}}}
            else if (slot.Widget is { } native)
            {
                foreach (var part in parts) foreach (var widget in part.Widgets)
                { work(1); if (ReferenceEquals(widget.Page, page) && ReferenceEquals(widget.Native, native)) visit(widget, null, null); }
            }
            else if (slot.Annotation is { } annotation) visit(null, null, annotation);
        }
        foreach(var link in links)
        {bool known=false;foreach(var slot in page.AnnotationOrder){work(1);if(slot.Link is { } old&&SameNavigationLinkIdentity(link,old)){known=true;break;}}if(!known)visit(null,link,null);}
        foreach (var part in parts) foreach (var widget in part.Widgets)
        {
            work(1); if (!ReferenceEquals(widget.Page, page)) continue; bool known = false;
            foreach (var slot in page.AnnotationOrder) { work(1); if (ReferenceEquals(slot.Widget, widget.Native)) known = true; }
            if (!known) visit(widget, null, null);
        }
    }
    private static bool SameNavigationLinkIdentity(NavigationLink a,NavigationLink b)=>ReferenceEquals(a.StructureIdentity??a,b.StructureIdentity??b);

    private bool HasPageAnnotations(Page page) => page.AnnotationOrder.Length != 0 || HasFormWidgets(page);

    private CopiedPdfValue AnnotationOutput(AnnotationCandidate c, CopiedPdfValue body, Page page, CopiedPdfValue? oldOutput = null)
    {
        var entries = new List<CopiedPdfEntry>(); c.Reserve(128 + ImportArrayStorage(body.Entries.Length + 4, 24));
        foreach (var entry in body.Entries) { c.Work(); if (!entry.Name.AsSpan().SequenceEqual("P"u8)) entries.Add(entry); }
        if (oldOutput is not null) foreach (var entry in oldOutput.Entries)
        { c.Work(); if (entry.Name.AsSpan().SequenceEqual("Popup"u8) || entry.Name.AsSpan().SequenceEqual("Parent"u8) || entry.Name.AsSpan().SequenceEqual("IRT"u8)) entries.Add(entry); }
        c.Reserve(256); entries.Add(c.Entry("P", c.Ref(new(-1, CopiedPdfStreamKind.None) { AnnotationPageIdentity = page })));
        var array = c.Array<CopiedPdfEntry>(entries.Count, 24); for (int i = 0; i < array.Length; i++) { c.Work(); array[i] = entries[i]; } return c.Dict(array);
    }
}
