using System.Globalization;
using System.Runtime.InteropServices;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private Dictionary revisionTrailer = null!;
    private long revisionXref;
    private bool revisionStream, revisionHybrid, revisionGraphHeaders;
    internal int RevisionMaximum { private get; set; } = int.MaxValue;

    private sealed class RevisionFieldFrame(Reference reference, Name? type, Array? kids, int depth, RevisionFieldFrame? parent)
    {
        internal readonly Reference Reference = reference;
        internal readonly Name? Type = type;
        internal readonly Array? Kids = kids;
        internal readonly int Depth = depth;
        internal readonly RevisionFieldFrame? Parent = parent;
        internal int Next;
    }
    private sealed class RevisionPageFrame(Reference reference, Dictionary node, Array? kids, int depth, RevisionPageFrame? parent, List<Value>? survivors)
    {
        internal readonly Reference Reference = reference;
        internal readonly Dictionary Node = node;
        internal readonly Array? Kids = kids;
        internal readonly int Depth = depth;
        internal readonly RevisionPageFrame? Parent = parent;
        internal readonly List<Value>? Survivors = survivors;
        internal int Next, Count;
    }
    private sealed class RevisionGraphFrame(Value value, int depth, RevisionGraphFrame? parent)
    {
        internal Value? Value = value;
        internal readonly int Depth = depth;
        internal readonly RevisionGraphFrame? Parent = parent;
        internal IEnumerator<KeyValuePair<byte[], Value>>? Dictionary;
        internal Array? Array;
        internal int Next;
        internal bool Entered;
    }

    private void ClearRevisionEditingState()
    {
        ClearSignatureInspectionState();
        revisionTrailer = null!;
        for (var section = historicalSections; section is not null;)
        {
            var older = section.Older; section.Rows.Clear(); section.Trailer = null;
            section.Lengths = null; section.Older = null; section = older;
        }
        historicalSections = null;
    }

    private void ValidateRevisionIdentifier(Value value)
    {
        if (value is Null) return;
        if (value is Reference) throw RevisionUnsupported();
        if (value is not Array { Items.Count: 2 } array) throw budget.Malformed();
        foreach (var item in array.Items)
        {
            budget.Work(1);
            if (item is Reference) throw RevisionUnsupported();
            if (item is not Text) throw budget.Malformed();
        }
    }

    private void CaptureRevisionEnvelope(Dictionary trailer, long origin, bool stream)
    {
        revisionTrailer = trailer; revisionXref = origin; revisionStream = stream;
        RecordSignatureRevisionEnd(origin, eof + 5);
        if (RevisionMaximum < 2) throw budget.Limit("MaxRevisions");
        revisionHybrid = !stream && SupplementalSection(trailer, origin) is not null;
        if (TryGet(trailer, "ID", out var id)) ValidateRevisionIdentifier(id);
    }

    private PdfException RevisionUnsupported(long? offset = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-004", sourceOffset: offset);

    private ValueTask<Value> RevisionResolve(Reference reference, int depth, bool asynchronous)
        => asynchronous ? ResolveAsync(reference, depth) : ValueTask.FromResult(Resolve(reference, depth));

    internal async ValueTask<PdfRevisionSignatureImpactReport> InspectRevisionSignatures(bool asynchronous)
    {
        budget.Storage(1024);
        var detected = new HashSet<(long Object, long Offset, long Member, string Slot)>();
        var uncertain = false;
        await InspectView(revisionTrailer).ConfigureAwait(false);
        if (asynchronous)
        {
            for (var section = asyncRevisionState?.First?.Older; section is not null; section = section.Older)
            {
                budget.Work(1);
                if (section.Primary is not null || section.Trailer is null) continue;
                var savedMap = asyncLookup; var savedResolved = resolved; var savedResolving = resolving;
                var view = BuildAsyncView(section, section.DeclaredSize, null, out var held);
                budget.Storage(512);
                try
                {
                    asyncLookup = view; resolved = new(); resolving = new();
                    await InspectView(section.Trailer).ConfigureAwait(false);
                }
                finally
                {
                    view.Clear(); asyncLookup = savedMap; resolved = savedResolved; resolving = savedResolving;
                    budget.ReleaseStorage(held + 512);
                }
            }
        }
        else
        {
            for (var section = historicalSections?.Older; section is not null; section = section.Older)
            {
                budget.Work(1);
                if (section.Trailer is null) continue;
                var savedIndex = index; var savedResolved = resolved; var savedResolving = resolving;
                var savedSections = historicalSections;
                budget.Storage(512); var view = new SortedDictionary<long, Entry>(); long held = 0;
                try
                {
                    for (var current = section; current is not null; current = current.Older)
                        foreach (var pair in current.Rows)
                        {
                            budget.Work(1);
                            if (pair.Key >= section.Size || view.ContainsKey(pair.Key)) continue;
                            budget.Storage(160); held += 160; view.Add(pair.Key, pair.Value);
                        }
                    index = view; resolved = new(); resolving = new(); historicalSections = section;
                    await InspectView(section.Trailer).ConfigureAwait(false);
                }
                finally
                {
                    index = savedIndex; resolved = savedResolved; resolving = savedResolving; historicalSections = savedSections;
                    view.Clear(); budget.ReleaseStorage(held + 512);
                }
            }
        }
        return new(detected.Count != 0 ? PdfRevisionSignatureImpact.PolicyRequired : uncertain
            ? PdfRevisionSignatureImpact.Indeterminate : PdfRevisionSignatureImpact.NoSignatureDetected, detected.Count);

        async ValueTask InspectView(Dictionary trailer)
        {
            budget.Storage(512);
            var visited = new HashSet<long>(); var active = new HashSet<long>();
            try
            {
                var root = RequiredReference(trailer, "Root");
                var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
                RequireName(catalog, "Type", "Catalog");
                foreach (var pair in catalog.Items)
                {
                    budget.Work(1);
                    if (pair.Value is Null) continue;
                    if (!Matches(pair.Key, "Type") && !Matches(pair.Key, "Pages") && !Matches(pair.Key, "AcroForm")
                        && !Matches(pair.Key, "Perms") && !Matches(pair.Key, "Version") && !Matches(pair.Key, "OutputIntents") && !Matches(pair.Key, "Metadata")
                        && !Matches(pair.Key, "Dests") && !Matches(pair.Key, "Names") && !Matches(pair.Key, "Outlines") && !Matches(pair.Key, "PageLabels") && !Matches(pair.Key, "URI")
                        && !Matches(pair.Key, "Collection") && !Matches(pair.Key, "AF") && !Matches(pair.Key, "AFRelationship")
                        && !Matches(pair.Key, "OCProperties")) uncertain = true;
                }
                if (TryGet(catalog, "AcroForm", out var form) && form is not Null)
                {
                    var dictionary = RequireDictionary(await Dereference(form, 1).ConfigureAwait(false));
                    foreach (var pair in dictionary.Items)
                    {
                        budget.Work(1);
                        if (pair.Value is not Null && !Matches(pair.Key, "Fields") && !Matches(pair.Key, "SigFlags")
                            && !Matches(pair.Key, "NeedAppearances") && !Matches(pair.Key, "DA") && !Matches(pair.Key, "DR")
                            && !Matches(pair.Key, "Q") && !Matches(pair.Key, "CO")) uncertain = true;
                    }
                    if (TryGet(dictionary, "Fields", out var fields) && fields is not Null)
                    {
                        var array = await Dereference(fields, 1).ConfigureAwait(false) as Array ?? throw budget.Malformed();
                        foreach (var field in array.Items) await Field(field, null, 2).ConfigureAwait(false);
                    }
                }
                if (TryGet(catalog, "Perms", out var perms) && perms is not Null)
                {
                    var dictionary = RequireDictionary(await Dereference(perms, 1).ConfigureAwait(false));
                    foreach (var pair in dictionary.Items)
                    {
                        budget.Work(1);
                        if (pair.Value is Null) continue;
                        if (Matches(pair.Key, "DocMDP") || Matches(pair.Key, "UR") || Matches(pair.Key, "UR3"))
                            await Signature(pair.Value, root, Matches(pair.Key, "DocMDP") ? "DocMDP" : Matches(pair.Key, "UR") ? "UR" : "UR3", 2).ConfigureAwait(false);
                        else uncertain = true;
                    }
                }
            }
            catch (PdfException error) when (error.Code == "UnsupportedFeature") { uncertain = true; }

            async ValueTask<Value> Dereference(Value value, int depth)
            {
                budget.Work(1);
                if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
                return value is Reference reference ? await RevisionResolve(reference, depth, asynchronous).ConfigureAwait(false) : value;
            }
            async ValueTask Field(Value value, Name? inherited, int depth)
            {
                var current = await Enter(value, inherited, depth, null).ConfigureAwait(false);
                while (current is not null)
                {
                    budget.Work(1);
                    if (current.Kids is not null && current.Next < current.Kids.Items.Count)
                    {
                        current = await Enter(current.Kids.Items[current.Next++], current.Type, checked(current.Depth + 1), current).ConfigureAwait(false);
                        continue;
                    }
                    active.Remove(current.Reference.Object); current = current.Parent; budget.ReleaseStorage(512);
                }

                async ValueTask<RevisionFieldFrame> Enter(Value next, Name? parentType, int level, RevisionFieldFrame? parent)
                {
                    budget.Work(1); budget.Storage(768);
                    if (level > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
                    if (next is not Reference reference) throw budget.Malformed();
                    if (active.Contains(reference.Object) || !visited.Add(reference.Object)) throw budget.Malformed();
                    if (visited.Count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects");
                    active.Add(reference.Object);
                    var dictionary = RequireDictionary(await RevisionResolve(reference, level, asynchronous).ConfigureAwait(false));
                    var type = parentType;
                    if (TryGet(dictionary, "FT", out var ft) && ft is not Null) type = ft as Name ?? throw budget.Malformed();
                    if (TryGet(dictionary, "V", out var v) && v is not Null)
                    {
                        if (type is not null && Matches(type.Bytes, "Sig")) await Signature(v, reference, "V", checked(level + 1)).ConfigureAwait(false);
                        else
                        {
                            var actual = await Dereference(v, checked(level + 1)).ConfigureAwait(false);
                            if (actual is Dictionary signature && TryGet(signature, "Type", out var st) && st is Name name && Matches(name.Bytes, "Sig"))
                                await Signature(v, reference, "V", checked(level + 1)).ConfigureAwait(false);
                        }
                    }
                    Array? children = null;
                    if (TryGet(dictionary, "Kids", out var kids) && kids is not Null)
                        children = await Dereference(kids, checked(level + 1)).ConfigureAwait(false) as Array ?? throw budget.Malformed();
                    return new(reference, type, children, level, parent);
                }
            }
            async ValueTask Signature(Value value, Reference owner, string slot, int depth)
            {
                var dictionary = RequireDictionary(await Dereference(value, depth).ConfigureAwait(false));
                var reference = value as Reference ?? owner;
                if (!RevisionEntry(reference.Object, asynchronous, out var entry)) throw budget.Malformed();
                var definitionOffset = entry.Offset;
                if (entry.Kind == EntryKind.Compressed)
                {
                    if (!RevisionEntry(entry.Offset, asynchronous, out var container) || container.Kind != EntryKind.Ordinary) throw budget.Malformed();
                    definitionOffset = container.Offset;
                }
                var key = (reference.Object, definitionOffset, entry.MemberIndex, value is Reference ? "" : slot);
                budget.Work(1);
                if (!detected.Contains(key))
                {
                    if (detected.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects");
                    budget.Storage(192); detected.Add(key);
                }
                // Only structural presence is reported; no ByteRange or CMS validation.
                _ = dictionary;
            }
        }
    }

    private bool RevisionEntry(long number, bool asynchronous, out Entry entry)
        => asynchronous ? TryAsyncEntry(number, out entry) : index.TryGetValue(number, out entry);

    internal async ValueTask<RevisionOutputPlan> PlanRevision(PdfRevisionChanges changes, PdfRevisionSaveOptions options, bool asynchronous)
    {
        if (TryGet(revisionTrailer!, "Encrypt", out var encryption) && encryption is not Null)
            throw SecurityUnsupported("EncryptedRevisionOutputUnavailable");
        var revisions = 1;
        if (asynchronous)
        {
            for (var section = asyncRevisionState?.First; section is not null; section = section.Older)
            { budget.Work(1); if (section.Primary is null) revisions++; }
        }
        else for (var section = historicalSections; section is not null; section = section.Older)
        { budget.Work(1); if (section.Trailer is not null) revisions++; }
        if (revisions == 1) revisions = 2;
        if (revisions > options.MaxRevisions) throw budget.Limit("MaxRevisions");

        var root = RequiredReference(revisionTrailer, "Root");
        var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
        AdmitEdition(catalog);
        RefuseUnknownExtensions(catalog);
        if (asynchronous) await RefuseSourceAttachmentAssociationsAsync(catalog, revisionXref).ConfigureAwait(false);
        else RefuseSourceAttachmentAssociations(catalog, revisionXref);
        Allowed(catalog, "Type", "Pages", "Version", "OutputIntents", "Metadata", "Dests", "Names", "Outlines", "PageLabels", "OpenAction", "AA", "URI", "Collection", "AF", "AFRelationship", "OCProperties", "AcroForm", "StructTreeRoot", "MarkInfo", "Lang"); RequireName(catalog, "Type", "Catalog");
        await ReadSourceOptionalContentCatalogCore(catalog, revisionXref, asynchronous).ConfigureAwait(false);
        await ValidateSourceAttachmentInventory(catalog, revisionXref, asynchronous).ConfigureAwait(false);
        if (asynchronous) await ValidateSourceCatalogXmpAsync(catalog, revisionXref).ConfigureAwait(false);
        else ValidateSourceCatalogXmp(catalog, revisionXref);
        using var catalogIntents = TryGet(catalog, "OutputIntents", out var rawIntents) && rawIntents is not Null
            ? asynchronous ? await ReadSourceOutputIntentsAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceOutputIntents(catalog, revisionXref)
            : null;
        sourceCatalogOutputIntents = catalogIntents;
        var pagesRoot = RequiredReference(catalog, "Pages");
        using var structureAcquisition = await BeginStructureAcquisition(catalog, revisionXref, asynchronous).ConfigureAwait(false);
        var pages = asynchronous ? await ReadPagesAsync(pagesRoot, root.Object).ConfigureAwait(false) : ReadPages(pagesRoot, root.Object);
        retainFormInspection = true;
        await ValidateSourceCatalogForm(catalog, revisionXref, asynchronous).ConfigureAwait(false);
        var nativeForm = DetachFormInventory(); retainFormInspection = false;
        using var catalogNavigation = await HasSourceNavigation(catalog, revisionXref, asynchronous).ConfigureAwait(false)
            ? asynchronous ? await ReadSourceNavigationAsync(catalog, revisionXref).ConfigureAwait(false) : ReadSourceNavigation(catalog, revisionXref)
            : null;
        FinishStructureAcquisition();
        Reference? oldInfo = null; PdfDocumentInfo? previousInfo = null;
        if (TryGet(revisionTrailer, "Info", out var old) && old is not Null)
        {
            oldInfo = old as Reference ?? throw budget.Malformed();
            if (RevisionEntry(oldInfo.Object, asynchronous, out var available) && available.Generation == oldInfo.Generation
                && available.Kind is EntryKind.Ordinary or EntryKind.Compressed)
                previousInfo = ReadInfo(RequireDictionary(await ResolveInfoReferenceAsync(oldInfo, asynchronous).ConfigureAwait(false)), out _);
            else oldInfo = null;
        }
        budget.Storage(1024);
        var replacements = new SortedDictionary<long, (Reference Reference, Dictionary Body)>(new ObjectNumberComparer(budget, revisionXref));
        var candidates = new SortedDictionary<long, Reference>(new ObjectNumberComparer(budget, revisionXref));
        var rotations = new SortedDictionary<int, int>(); var removed = new HashSet<int>();
        foreach (var update in changes.PageRotations)
        {
            budget.Work(1);
            if (update.PageIndex < 0 || update.PageIndex >= pages.Length) throw new ArgumentOutOfRangeException(nameof(changes.PageRotations));
            budget.Storage(96); rotations.Add(update.PageIndex, (update.Degrees % 360 + 360) % 360);
        }
        foreach (var page in changes.RemovePages)
        {
            budget.Work(1);
            if (page < 0 || page >= pages.Length) throw new ArgumentOutOfRangeException(nameof(changes.RemovePages));
            budget.Storage(64); removed.Add(page);
        }
        if (removed.Count == pages.Length) throw new ArgumentException("A revision must retain at least one page.", nameof(changes));
        if (sourceStructure is { } structure)
        {
            foreach (int removedPage in removed)
            { structure.Context.Node(); if (structure.Pages[removedPage].ParentKey is not null) throw RevisionStructureRemoval(); }
            foreach (var node in structure.Elements)
            { structure.Context.Node(); if (node.StoredPage is { } stored && removed.Contains(stored)) throw RevisionStructureRemoval(); }
            foreach(var target in structure.Objects)foreach(int objectPage in target.Pages.Keys){structure.Context.Node();if(removed.Contains(objectPage))throw RevisionStructureRemoval();}
            foreach (var association in structure.Associations.Values)
            { structure.Context.Node(); if (removed.Contains(association.Page)) throw RevisionStructureRemoval(); }
        }
        PdfException RevisionStructureRemoval()
        { var failure = StructureUnsupported(revisionXref); failure.Data["PdfLibrary.UnsupportedBoundary"] = "I46-structure-revision-page-removal"; return failure; }
        if (nativeForm is not null)
            foreach (var field in nativeForm.Fields)
            foreach (var widget in field.Widgets)
            { budget.Work(1); if (removed.Contains(widget.PageIndex)) throw FormUnsupported(revisionXref); }
        if (catalogNavigation is not null) RefuseAffectedRevisionNavigation(catalogNavigation.Navigation, removed);
        var nextNumber = RequiredInteger(revisionTrailer, "Size");
        var originalSize = nextNumber;
        if (asynchronous && asyncRevisionState is { } retainedAsync)
        {
            for (var section = retainedAsync.First; section is not null; section = section.Older)
                foreach (var pair in section.Rows!) { budget.Work(1); if (pair.Key >= originalSize) throw RevisionUnsupported(section.Origin); }
        }
        else if (!asynchronous)
        {
            for (var section = historicalSections; section is not null; section = section.Older)
                foreach (var pair in section.Rows) { budget.Work(1); if (pair.Key >= originalSize) throw RevisionUnsupported(section.Origin); }
        }
        var pageIndex = 0;
        await EditNode(pagesRoot, 0).ConfigureAwait(false);
        var info = oldInfo; var added = 0;
        if (changes.ReplaceDocumentInfo && !InfoEqual(changes.DocumentInfo, previousInfo))
        {
            if (changes.DocumentInfo is null)
            {
                info = null;
                if (oldInfo is not null) Candidate(oldInfo);
            }
            else
            {
                if (oldInfo is null) { info = Allocate(); added++; }
                Put(info!, InfoDictionary(changes.DocumentInfo));
            }
        }
        if (replacements.Count == 0 && candidates.Count == 0 && info == oldInfo)
            throw new ArgumentException("The request has no effective changes.", nameof(changes));

        byte[]? newIdentifier = null;
        Array? identifiers = null;
        if (TryGet(revisionTrailer, "ID", out var id) && id is not Null)
        {
            ValidateRevisionIdentifier(id); identifiers = (Array)id;
            if (options.UpdatedFileIdentifier.IsEmpty) throw new ArgumentException("An updated file identifier is required.", nameof(options));
            if (options.UpdatedFileIdentifier.Length > budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes");
            var oldSecond = ((Text)identifiers.Items[1]).Bytes;
            var equal = oldSecond.Length == options.UpdatedFileIdentifier.Length;
            for (var i = 0; equal && i < oldSecond.Length; i++) { budget.Work(1); equal = oldSecond[i] == options.UpdatedFileIdentifier.Span[i]; }
            if (equal) throw new ArgumentException("The second file identifier must change.", nameof(options));
            if (!MemoryMarshal.TryGetArray(options.UpdatedFileIdentifier, out var identifierSegment)
                || identifierSegment.Offset != 0 || identifierSegment.Count != identifierSegment.Array!.Length)
                throw new InvalidOperationException("The admitted identifier must be an owned snapshot.");
            newIdentifier = identifierSegment.Array;
        }
        else if (!options.UpdatedFileIdentifier.IsEmpty) throw new ArgumentException("The source has no file identifier.", nameof(options));

        var live = new HashSet<long>();
        if (candidates.Count != 0)
        {
            revisionGraphHeaders = true;
            try
            {
                await VisitLive(root, 0).ConfigureAwait(false);
                if (info is not null) await VisitLive(info, 0).ConfigureAwait(false);
            }
            finally { revisionGraphHeaders = false; }
        }
        var rows = new SortedDictionary<long, Entry>(new ObjectNumberComparer(budget, revisionXref));
        var freed = new List<Reference>();
        foreach (var pair in candidates)
        {
            budget.Work(1);
            if (live.Contains(pair.Key)) continue;
            if (!RevisionEntry(pair.Key, asynchronous, out var entry) || entry.Kind is EntryKind.Free or EntryKind.Null
                || entry.Generation != pair.Value.Generation) throw budget.Malformed();
            if (entry.Generation == 65535) throw RevisionUnsupported();
            budget.Storage(96); freed.Add(new(pair.Key, entry.Generation + 1));
        }
        if (freed.Count != 0)
        {
            var head = ValidateFreeChain();
            for (var i = 0; i < freed.Count; i++)
            {
                budget.Work(1); budget.Storage(128);
                rows.Add(freed[i].Object, new(i + 1 < freed.Count ? freed[i + 1].Object : head, freed[i].Generation, EntryKind.Free));
            }
            budget.Storage(128); rows.Add(0, new(freed[0].Object, 65535, EntryKind.Free));
        }
        var changed = checked(replacements.Count + freed.Count + (revisionStream || revisionHybrid ? 1 : 0));
        if (changed > options.MaxChangedObjects) throw budget.Limit("MaxChangedObjects");
        if (!revisionStream && !revisionHybrid && replacements.Count == 0 && rows.Count == 0)
        {
            if (!RevisionEntry(0, asynchronous, out var zero)) throw RevisionUnsupported();
            budget.Storage(128); rows.Add(0, zero);
        }
        long physicalRows = 0;
        if (asynchronous && asyncRevisionState is { } asyncHistory) physicalRows = asyncHistory.PhysicalRows;
        else if (!asynchronous && historicalSections is not null)
            for (var section = historicalSections; section is not null; section = section.Older)
            { budget.Work(1); physicalRows = checked(physicalRows + section.Rows.Count); }
        else physicalRows = index.Count;
        var additionalRows = checked((long)rows.Count + replacements.Count + (revisionHybrid ? 2 : revisionStream ? 1 : 0));
        if (additionalRows > budget.Limits.MaxIndirectObjects - physicalRows) throw budget.Limit("MaxIndirectObjects");
        var output = new RevisionOutputPlan(budget, options.MaxOutputBytes, budget.Length, pages.Length - removed.Count);
        output.Ascii("\n");
        foreach (var pair in replacements)
        {
            budget.Work(1); budget.Storage(128);
            rows.Add(pair.Key, new(output.AbsolutePosition, pair.Value.Reference.Generation, EntryKind.Ordinary));
            output.Ascii(pair.Key.ToString(CultureInfo.InvariantCulture)); output.Ascii(" ");
            output.Ascii(pair.Value.Reference.Generation.ToString(CultureInfo.InvariantCulture)); output.Ascii(" obj\n");
            SerializeRevisionValue(pair.Value.Body, output, 0); output.Ascii("\nendobj\n");
        }
        long supplemental = 0;
        if (revisionStream || revisionHybrid)
        {
            var xrefReference = Allocate(); added++;
            supplemental = output.AbsolutePosition;
            budget.Storage(128); rows.Add(xrefReference.Object, new(supplemental, 0, EntryKind.Ordinary));
            budget.Storage(256);
            var streamRows = revisionHybrid ? new SortedDictionary<long, Entry>(new ObjectNumberComparer(budget, revisionXref)) { [xrefReference.Object] = rows[xrefReference.Object] } : rows;
            output.Ascii($"{xrefReference.Object.ToString(CultureInfo.InvariantCulture)} 0 obj\n<< /Type /XRef /W [1 8 2] /Index [");
            Ranges(streamRows, (first, count) => output.Ascii($"{first.ToString(CultureInfo.InvariantCulture)} {count.ToString(CultureInfo.InvariantCulture)} "));
            output.Ascii("] "); TrailerData(output, includePrevious: !revisionHybrid);
            output.Ascii($"/Length {(11L * streamRows.Count).ToString(CultureInfo.InvariantCulture)} >>\nstream\n");
            foreach (var pair in streamRows)
            {
                budget.Work(1); output.Byte(pair.Value.Kind == EntryKind.Free ? (byte)0 : (byte)1);
                var offset = (ulong)pair.Value.Offset;
                for (var shift = 56; shift >= 0; shift -= 8) output.Byte((byte)(offset >> shift));
                output.Byte((byte)(pair.Value.Generation >> 8)); output.Byte((byte)pair.Value.Generation);
            }
            output.Ascii("\nendstream\nendobj\n");
        }
        var latest = revisionStream ? supplemental : output.AbsolutePosition;
        if (!revisionStream)
        {
            output.Ascii("xref\n");
            Ranges(rows, (first, count) =>
            {
                output.Ascii($"{first.ToString(CultureInfo.InvariantCulture)} {count.ToString(CultureInfo.InvariantCulture)}\n");
                for (long n = first; n < first + count; n++)
                {
                    budget.Work(1); var row = rows[n];
                    if (row.Offset > 9_999_999_999 || row.Generation > 65535) throw RevisionUnsupported();
                    output.Ascii(row.Offset.ToString("D10", CultureInfo.InvariantCulture)); output.Ascii(" ");
                    output.Ascii(row.Generation.ToString("D5", CultureInfo.InvariantCulture));
                    output.Ascii(row.Kind == EntryKind.Free ? " f \n" : " n \n");
                }
            });
            output.Ascii("trailer\n<< "); TrailerData(output, true);
            if (revisionHybrid) output.Ascii($"/XRefStm {supplemental.ToString(CultureInfo.InvariantCulture)} ");
            output.Ascii(">>\n");
        }
        output.Ascii($"startxref\n{latest.ToString(CultureInfo.InvariantCulture)}\n%%EOF\n");
        output.Complete(latest, replacements.Count - (info is not null && oldInfo is null ? 1 : 0), added, freed.Count);
        return output;

        Reference Allocate()
        {
            budget.Work(1);
            if (nextNumber == long.MaxValue) throw RevisionUnsupported();
            return new(nextNumber++, 0);
        }
        void Candidate(Reference reference)
        { budget.Work(1); if (!candidates.ContainsKey(reference.Object)) { budget.Storage(128); candidates.Add(reference.Object, reference); } }
        void Put(Reference reference, Dictionary body)
        {
            budget.Work(1);
            if (!replacements.ContainsKey(reference.Object))
            { if (replacements.Count >= options.MaxChangedObjects) throw budget.Limit("MaxChangedObjects"); budget.Storage(160); }
            replacements[reference.Object] = (reference, body);
        }
        Dictionary Copy(Dictionary source)
        {
            budget.Storage(128); var items = new SortedDictionary<byte[], Value>(new ByteComparer(budget));
            foreach (var pair in source.Items) { budget.Work(1); budget.Storage(96); items.Add(pair.Key, pair.Value); }
            return new(items);
        }
        void Set(Dictionary dictionary, string name, Value value)
        {
            budget.Work(name.Length + 1); budget.Storage(96 + name.Length);
            dictionary.MutableItems[System.Text.Encoding.ASCII.GetBytes(name)] = value;
        }
        async ValueTask<int> EditNode(Reference reference, int depth)
        {
            RevisionPageFrame? current = await Enter(reference, depth, null).ConfigureAwait(false);
            var total = 0;
            while (current is not null)
            {
                budget.Work(1);
                if (current.Kids is not null && current.Next < current.Kids.Items.Count)
                {
                    var child = current.Kids.Items[current.Next++] as Reference ?? throw budget.Malformed();
                    current = await Enter(child, checked(current.Depth + 1), current).ConfigureAwait(false);
                    continue;
                }
                if (current.Kids is not null)
                {
                    if (current.Count == 0 && current.Parent is not null) Candidate(current.Reference);
                    else if (current.Count != RequiredInteger(current.Node, "Count"))
                    {
                        var copy = Copy(current.Node); Set(copy, "Kids", new Array(current.Survivors!));
                        Set(copy, "Count", new Number(current.Count, current.Count)); Put(current.Reference, copy);
                    }
                }
                var completed = current; current = current.Parent;
                if (current is not null)
                {
                    if (completed.Count != 0) current.Survivors!.Add(completed.Reference);
                    current.Count = checked(current.Count + completed.Count);
                }
                else total = completed.Count;
                budget.ReleaseStorage(512);
            }
            return total;

            async ValueTask<RevisionPageFrame> Enter(Reference next, int level, RevisionPageFrame? parent)
            {
                budget.Work(1); budget.Storage(512);
                if (level > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
                var node = RequireDictionary(await RevisionResolve(next, level, asynchronous).ConfigureAwait(false));
                var type = Required(node, "Type") as Name ?? throw budget.Malformed();
                if (Matches(type.Bytes, "Page"))
                {
                    var originalIndex = pageIndex++; var keep = !removed.Contains(originalIndex);
                    if (!keep) Candidate(next);
                    else if (rotations.TryGetValue(originalIndex, out var degrees) && pages[originalIndex].Rotation != degrees)
                    { var copy = Copy(node); Set(copy, "Rotate", new Number(degrees, degrees)); Put(next, copy); }
                    return new(next, node, null, level, parent, null) { Count = keep ? 1 : 0 };
                }
                var kids = Required(node, "Kids") as Array ?? throw budget.Malformed();
                budget.Storage(64L + 8L * kids.Items.Count);
                return new(next, node, kids, level, parent, new List<Value>(kids.Items.Count));
            }
        }
        async ValueTask VisitLive(Value value, int depth)
        {
            budget.Storage(512); RevisionGraphFrame? current = new(value, depth, null);
            try
            {
                while (current is not null)
                {
                    budget.Work(1);
                    if (!current.Entered)
                    {
                        if (current.Depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
                        var next = current.Value!;
                        if (next is Reference nextReference)
                        {
                            if (live.Contains(nextReference.Object)) { current = Pop(current); continue; }
                            if (live.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects");
                            budget.Storage(96); live.Add(nextReference.Object);
                            next = replacements.TryGetValue(nextReference.Object, out var replaced) ? replaced.Body
                                : await RevisionResolve(nextReference, current.Depth, asynchronous).ConfigureAwait(false);
                        }
                        current.Value = null; current.Entered = true;
                        if (next is Dictionary dictionary) current.Dictionary = dictionary.Items.GetEnumerator();
                        else current.Array = next as Array;
                    }
                    Value? child = null;
                    if (current.Dictionary is not null && current.Dictionary.MoveNext()) child = current.Dictionary.Current.Value;
                    else if (current.Array is not null && current.Next < current.Array.Items.Count) child = current.Array.Items[current.Next++];
                    if (child is null) { current = Pop(current); continue; }
                    budget.Storage(512); current = new(child, checked(current.Depth + 1), current);
                }
            }
            finally { while (current is not null) current = Pop(current); }

            RevisionGraphFrame? Pop(RevisionGraphFrame completed)
            {
                completed.Dictionary?.Dispose(); completed.Dictionary = null; completed.Array = null; completed.Value = null;
                budget.ReleaseStorage(512); return completed.Parent;
            }
        }
        long ValidateFreeChain()
        {
            if (!RevisionEntry(0, asynchronous, out var zero) || zero.Kind != EntryKind.Free || zero.Generation != 65535) throw RevisionUnsupported();
            var head = zero.Offset; var current = head; budget.Storage(128); var visited = new HashSet<long>();
            while (current != 0)
            {
                budget.Work(1);
                if (current < 0 || current >= originalSize || !visited.Add(current)) throw RevisionUnsupported();
                if (visited.Count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects");
                budget.Storage(96);
                if (!RevisionEntry(current, asynchronous, out var free) || free.Kind != EntryKind.Free) throw RevisionUnsupported();
                current = free.Offset;
            }
            return head;
        }
        void Ranges(SortedDictionary<long, Entry> entries, Action<long, long> emit)
        {
            long first = -1, previous = -1, count = 0;
            long ranges = 0;
            foreach (var pair in entries)
            {
                budget.Work(1);
                if (first >= 0 && pair.Key != previous + 1) { AdmitRange(); emit(first, count); first = -1; count = 0; }
                if (first < 0) first = pair.Key;
                count++; previous = pair.Key;
            }
            if (first >= 0) { AdmitRange(); emit(first, count); }
            void AdmitRange()
            { if ((revisionStream || revisionHybrid) && ++ranges > budget.Limits.MaxCollectionEntries / 2) throw budget.Limit("MaxCollectionEntries"); }
        }
        void TrailerData(RevisionOutputPlan target, bool includePrevious)
        {
            target.Ascii($"/Size {nextNumber.ToString(CultureInfo.InvariantCulture)} /Root "); SerializeRevisionValue(root, target, 0); target.Ascii(" ");
            if (includePrevious) target.Ascii($"/Prev {revisionXref.ToString(CultureInfo.InvariantCulture)} ");
            if (info is not null) { target.Ascii("/Info "); SerializeRevisionValue(info, target, 0); target.Ascii(" "); }
            if (identifiers is not null)
            {
                target.Ascii("/ID ["); SerializeRevisionValue(identifiers.Items[0], target, 0); target.Ascii(" ");
                SerializeRevisionValue(new Text(newIdentifier!), target, 0); target.Ascii("] ");
            }
        }
    }

    private bool InfoEqual(PdfDocumentInfo? first, PdfDocumentInfo? second)
    {
        if (first is null || second is null) return first is null && second is null;
        return Equal(first.Title, second.Title) && Equal(first.Author, second.Author) && Equal(first.Subject, second.Subject)
            && Equal(first.Keywords, second.Keywords) && Equal(first.Creator, second.Creator) && Equal(first.Producer, second.Producer)
            && Equal(first.CreationDate, second.CreationDate) && Equal(first.ModificationDate, second.ModificationDate);
        bool Equal(string? left, string? right)
        {
            budget.Work(1);
            if (left is null || right is null) return left is null && right is null;
            if (left.Length != right.Length) return false;
            for (var i = 0; i < left.Length; i++) { budget.Work(1); if (left[i] != right[i]) return false; }
            return true;
        }
    }

    private Dictionary InfoDictionary(PdfDocumentInfo info)
    {
        budget.Storage(512); var items = new SortedDictionary<byte[], Value>(new ByteComparer(budget));
        Add("Title", info.Title); Add("Author", info.Author); Add("Subject", info.Subject);
        Add("Keywords", info.Keywords); Add("Creator", info.Creator); Add("Producer", info.Producer);
        Add("CreationDate", info.CreationDate, true); Add("ModDate", info.ModificationDate, true);
        return new(items);
        void Add(string key, string? text, bool ascii = false)
        {
            if (text is null) return;
            var count = ascii ? text.Length : checked(2L + 2L * text.Length);
            if (count > budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes");
            budget.Storage(192 + key.Length + count);
            if (ascii)
            {
                budget.Work(count);
                items.Add(System.Text.Encoding.ASCII.GetBytes(key), new Text(System.Text.Encoding.ASCII.GetBytes(text)));
                return;
            }
            var bytes = new byte[(int)count]; bytes[0] = 254; bytes[1] = 255;
            for (var i = 0; i < text.Length; i++)
            { budget.Work(2); bytes[2 + 2 * i] = (byte)(text[i] >> 8); bytes[3 + 2 * i] = (byte)text[i]; }
            items.Add(System.Text.Encoding.ASCII.GetBytes(key), new Text(bytes));
        }
    }

    private void SerializeRevisionValue(Value value, RevisionOutputPlan output, int depth)
    {
        budget.Work(1);
        if (depth > budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting");
        if (signingDepthLimit is { } signingDepth && depth > signingDepth) throw budget.Limit("MaxSigningDepth");
        switch (value)
        {
            case Null: output.Ascii("null"); break;
            case Boolean boolean: output.Ascii(boolean.IsTrue ? "true" : "false"); break;
            case Reference reference: CountSigningReference(); output.Ascii($"{reference.Object.ToString(CultureInfo.InvariantCulture)} {reference.Generation.ToString(CultureInfo.InvariantCulture)} R"); break;
            case Number number:
                if (!double.IsFinite(number.Real)) throw RevisionUnsupported();
                budget.Storage(4096);
                try
                {
                    var numeric = RevisionNumber(number);
                    if (numeric.Length > budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes");
                    output.Ascii(numeric);
                }
                finally { budget.ReleaseStorage(4096); }
                break;
            case Name name: WriteName(name.Bytes); break;
            case Text text:
                output.Byte((byte)'<');
                foreach (var b in text.Bytes) { budget.Work(1); output.Byte((byte)"0123456789ABCDEF"[b >> 4]); output.Byte((byte)"0123456789ABCDEF"[b & 15]); }
                output.Byte((byte)'>'); break;
            case Array array:
                output.Ascii("["); foreach (var item in array.Items) { SerializeRevisionValue(item, output, depth + 1); output.Ascii(" "); } output.Ascii("]"); break;
            case Dictionary dictionary:
                output.Ascii("<< ");
                foreach (var pair in dictionary.Items)
                { budget.Work(1); WriteName(pair.Key); output.Ascii(" "); SerializeRevisionValue(pair.Value, output, depth + 1); output.Ascii(" "); }
                output.Ascii(">>"); break;
            default: throw RevisionUnsupported();
        }
        void WriteName(byte[] bytes)
        {
            output.Byte((byte)'/');
            foreach (var b in bytes)
            {
                budget.Work(1);
                if (b is >= 33 and <= 126 && b is not (byte)'#' and not (byte)'/' and not (byte)'%' and not (byte)'(' and not (byte)')'
                    and not (byte)'<' and not (byte)'>' and not (byte)'[' and not (byte)']' and not (byte)'{' and not (byte)'}') output.Byte(b);
                else { output.Byte((byte)'#'); output.Byte((byte)"0123456789ABCDEF"[b >> 4]); output.Byte((byte)"0123456789ABCDEF"[b & 15]); }
            }
        }
    }

    private string RevisionNumber(Number number)
    {
            if (number.Integer is long integer) return integer.ToString(CultureInfo.InvariantCulture);
            var roundtrip = number.Real.ToString("R", CultureInfo.InvariantCulture);
            var exponentIndex = roundtrip.IndexOf('E');
            if (exponentIndex < 0) return roundtrip;
            var exponent = int.Parse(roundtrip.AsSpan(exponentIndex + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            var negative = roundtrip[0] == '-'; var start = negative ? 1 : 0;
            var point = roundtrip.IndexOf('.');
            if (point < 0 || point > exponentIndex) point = exponentIndex;
            var digits = roundtrip[start..exponentIndex].Replace(".", "", StringComparison.Ordinal);
            var decimalPosition = point - start + exponent;
            budget.Work(1024);
            var body = decimalPosition <= 0 ? "0." + new string('0', -decimalPosition) + digits
                : decimalPosition >= digits.Length ? digits + new string('0', decimalPosition - digits.Length)
                : digits.Insert(decimalPosition, ".");
            return negative ? "-" + body : body;
    }
}

internal sealed class RevisionOutputPlan(ReaderBudget budget, long maximumOutput, long original, int pages,
    string outputLimitName = "MaxOutputBytes", bool retireBytes = false)
{
    private readonly List<(byte[] Bytes, int Count)> chunks = [];
    private byte[]? current;
    private int used;
    internal long AppendedBytes { get; private set; }
    internal long AbsolutePosition => checked(original + AppendedBytes);
    internal PdfRevisionSaveReport Report { get; private set; } = null!;
    internal IReadOnlyList<(byte[] Bytes, int Count)> Chunks => chunks;
    internal void Byte(byte value)
    {
        budget.Work(1);
        if (original > maximumOutput || AppendedBytes >= maximumOutput - original) throw budget.Limit(outputLimitName);
        if (current is null)
        { budget.Work(retireBytes ? 2048 : 1024); budget.Storage(1152); current = new byte[1024]; used = 0; }
        current[used++] = value; AppendedBytes++;
        if (used == current.Length) { budget.Work(1); budget.Storage(64); chunks.Add((current, used)); current = null; }
    }
    internal void Ascii(string value)
    { foreach (var c in value) { budget.Work(1); if (c > 127) throw new InvalidOperationException(); Byte((byte)c); } }
    internal void Complete(long latest, int replaced, int added, int freed)
    {
        if (current is not null) { budget.Storage(64); chunks.Add((current, used)); current = null; }
        budget.Storage(128);
        Report = new(original, AppendedBytes, latest, replaced, added, freed, pages, PdfRevisionSignatureImpact.NoSignatureDetected, false);
    }
    internal void ClearOwnedBytes()
    {
        if (current is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(current);
        foreach (var chunk in chunks) System.Security.Cryptography.CryptographicOperations.ZeroMemory(chunk.Bytes);
        chunks.Clear(); current = null;
    }
    internal void PatchAscii(long offset, string value)
    {
        if (offset < 0 || value.Length > AppendedBytes - offset) throw new InvalidOperationException("Invalid producer patch slot.");
        long start = 0; int copied = 0;
        foreach (var chunk in chunks)
        {
            budget.Work(1);
            if (offset >= start + chunk.Count) { start += chunk.Count; continue; }
            int local = (int)Math.Max(0, offset - start);
            int count = Math.Min(chunk.Count - local, value.Length - copied); budget.Work(count);
            for (int i = 0; i < count; i++) { char c = value[copied++]; if (c > 127) throw new InvalidOperationException(); chunk.Bytes[local + i] = (byte)c; }
            offset += count; start += chunk.Count;
            if (copied == value.Length) return;
        }
        throw new InvalidOperationException("Producer patch slot was not staged.");
    }
}
