using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record ContentOccurrence(CopiedPdfPage Program, CopiedPdfObject? Form, ContentFormCall Call);

    private PdfContentEditReport EditNestedContent(PatternOperation operation, ContentSelectionKey key,
        PdfContentElement element, string? text, PdfImage? image, PdfPathGeometry? geometry, CancellationToken token)
    {
        if (key.Program is DrawingSurface)
            return EditNestedAuthoredContent(operation, key, element, text, image, geometry, token);
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        var original = key.Page.Copied ?? throw context.Unsupported();
        var frames = new List<ContentOccurrence>();
        var additions = new List<CopiedPdfObject>();
        context.Storage(512);
        long retained = 128, generated = 0, pendingDirect = 0;
        long generation = checked(key.Page.EditGeneration + 1);
        context.Storage(128); var report = new PdfContentEditReport(key.Page.Index, 1);
        ImageEditReplacement? replacement = null;
        CopiedPdfObject? remappedStructureForm = null;
        int initial = ContentRootInitialOrdinal(context);
        var current = original;
        CopiedPdfObject? form = null;
        var matrix = new PathEditMatrix(key.Page.Scale.X, 0, 0, key.Page.Scale.Y, key.Page.Scale.TranslateX, key.Page.Scale.TranslateY);
        var state = new EditTextState(null, Scale: 1, Matrix: EditTextMatrix.Identity, LineMatrix: EditTextMatrix.Identity);
        bool associated = false;
        try
        {
            for (int depth = 0; depth < key.RootScopeDepth; depth++) context.Enter(0);
            for (int depth = key.RootScopeDepth; depth < element.InvocationPath.Count - 1; depth++)
            {
                int ordinal = element.InvocationPath[depth];
                context.Enter(ordinal);
                var call = ReadContentFormCall(context, current, ordinal, initial, matrix, associated,
                    out var child, out var childResources, out var childMatrix, out var childAssociated);
                if (key.StructureFormScope is not null && !ReferenceEquals(child, key.StructureForm)
                    && (ContentInventoryField(context, child.Value, "StructParents") is not null
                        || HasStructureFormDomain(child, operation.Charge)))
                    throw StructureBoundary(operation.Name, "I46-structure-content-edit");
                if (element.Kind == PdfContentElementKind.Text)
                    _ = RewriteCopiedRootText(context, current, null, "", initial, out state,
                        state, associated, ordinal, stateOnly: true);
                context.Grow(frames, frames.Count + 1);
                context.Storage(128); frames.Add(new(current, form, call));
                form = child; matrix = childMatrix; associated = childAssociated;
                current = original with { Contents = new(CopiedPdfKind.Reference, target: child), Resources = childResources };
                initial = 0;
            }
            if (form is null || !ReferenceEquals(form, key.Program) || !ReferenceEquals(current.Resources, key.Resources))
                throw new InvalidOperationException("The selected Form occurrence changed.");
            byte[] bytes;
            var resources = current.Resources;
            int delta;
            if (element.Kind == PdfContentElementKind.Text)
            {
                var rewrite = RewriteCopiedRootText(context, current, key.Ordinal, text!, 0, out _, state, associated,
                    selectedStructureMcid: key.StructureOwner is null ? null : key.AuthoredMcid)
                    ?? throw new InvalidOperationException("The selected text show changed.");
                bytes = Splice(rewrite.Program, rewrite.Start, rewrite.End, rewrite.Show);
                delta = ContentInventoryOperatorCount(context, rewrite.Show) - 1;
            }
            else if (element.Kind == PdfContentElementKind.Image)
            {
                var invocation = ReadRootImageInvocation(context, current, key.Ordinal, 0);
                object? binding = invocation.Binding;
                if (invocation.Image?.ContentEditImage is { } previous) binding = previous.OptionalContentIdentity;
                if (binding is CopiedPdfValue raw && CopiedDereference(raw, context.Work).Kind == CopiedPdfKind.Null) binding = null;
                replacement = image is null ? null : StageImageEditReplacement(context, image, binding);
                string show = "\n";
                if (replacement is not null)
                {
                    context.Storage(256); retained = checked(retained + 256);
                    var proxy = new CopiedPdfObject(-1, CopiedPdfStreamKind.Image)
                    { Value = new(CopiedPdfKind.Dictionary), ContentEditImage = replacement.Use.Image, ContentEditStorage = 128 };
                    Add(proxy);
                    string name = NewOccurrenceResource(resources);
                    resources = Bind(resources, name, proxy);
                    show = "/" + name + " Do\n";
                    context.Storage(128 + 2L * show.Length);
                    if (replacement.LiftedBinding is { } bindingObject) Add(bindingObject);
                }
                bytes = Splice(invocation.Program, invocation.Start, invocation.End, show);
                delta = replacement is null ? -1 : 0;
            }
            else
            {
                var construction = geometry is null ? null : CopyPathEditGeometry(context, geometry);
                var path = ReadRootPathInvocation(context, current, key.Ordinal, 0, matrix);
                if (construction is not null && path.Clip) throw context.Unsupported();
                ValidatePathEditPoints(context, construction, path.Matrix);
                bool retain = construction is null && path.Clip;
                long removed = path.PaintEnd - path.PaintStart;
                if (!retain) foreach (var span in path.Construction) { context.Work(); removed += span.End - span.Start; }
                long inserted = checked(PathEditConstructionBytes(context, construction) + (construction is null ? 2 : path.Paint.Length + 1)
                    + (retain ? 0 : path.Construction.Length));
                Generated(inserted);
                long length = checked(path.Program.Length - removed + inserted);
                AdmitBytes(length); context.Storage(ImportArrayStorage((int)length, 1));
                bytes = new byte[(int)length];
                operation.OwnPlaintext(bytes);
                int input = 0, output = 0;
                if (!retain) foreach (var span in path.Construction)
                { CopyTo(span.Start); bytes[output++] = (byte)'\n'; input = span.End; }
                CopyTo(path.PaintStart);
                Span<char> buffer = stackalloc char[256];
                if (construction is not null) foreach (var command in construction)
                {
                    context.Work(); int lengthWritten = FormatCommand(command, buffer);
                    for (int j = 0; j < lengthWritten; j++) { context.Work(); bytes[output++] = checked((byte)buffer[j]); }
                }
                string paint = construction is null ? "n" : path.Paint;
                foreach (char c in paint) { context.Work(); bytes[output++] = checked((byte)c); }
                bytes[output++] = (byte)'\n'; input = path.PaintEnd; CopyTo(path.Program.Length);
                if (output != bytes.Length) throw new InvalidOperationException("Path program length mismatch.");
                delta = checked((construction?.Length ?? 0) - (retain ? 0 : path.Construction.Length));
                void CopyTo(int until)
                {
                    while (input < until)
                    { int n = Math.Min(1024, until - input); context.Work(n); path.Program.AsSpan(input, n).CopyTo(bytes.AsSpan(output)); input += n; output += n; }
                }
            }
            var node = CloneProgram(form, bytes, resources);
            if (key.StructureFormScope is not null) remappedStructureForm = node;
            for (int depth = frames.Count - 1; depth >= 0; depth--)
            {
                var parent = frames[depth];
                string name = key.StructureFormScope is not null && depth == 0
                    ? parent.Call.ResourceName
                    : NewOccurrenceResource(parent.Program.Resources);
                resources = Bind(parent.Program.Resources, name, node);
                bytes = Splice(parent.Call.Program, parent.Call.Start, parent.Call.End, "/" + name + " Do\n");
                node = CloneProgram(parent.Form, bytes, resources);
            }
            if (UsePatternPageScope(key.Page))
                RequireCapacity(options.MaxContentBytesPerStream, checked(bytes.Length + CountTextEditAuthoredBytes(context, null, null)),
                    "MaxContentBytesPerStream", operation.Name);
            RequireCapacity(options.MaxContentCommandsPerPage, checked(DrawingCommandCount(key.Page) + delta), "MaxContentCommandsPerPage", operation.Name);
            RequireImageEditObjectCapacity(operation, checked(additions.Count + (replacement?.AdditionalImageObjects ?? 0)));
            int addedCount = additions.Count;
            long candidateCount = original.Batch.Objects.Length + (long)addedCount;
            if (candidateCount > Array.MaxLength) throw ContentLimit("MaxIndirectObjects", operation.Name);
            int count = (int)candidateCount;
            long arrayStorage = ImportArrayStorage(count, IntPtr.Size);
            context.Storage(arrayStorage); retained = checked(retained + arrayStorage + (replacement?.Storage ?? 0));
            var objects = new CopiedPdfObject[count];
            for (int i = 0; i < original.Batch.Objects.Length; i++) { context.Work(); objects[i] = original.Batch.Objects[i]; }
            for (int i = 0; i < additions.Count; i++)
            { context.Work(); additions[i].Index = original.Batch.Objects.Length + i; objects[original.Batch.Objects.Length + i] = additions[i]; }
            var candidate = original with { Contents = new(CopiedPdfKind.Reference, target: node), Resources = resources,
                ContentCommands = checked(original.ContentCommands + delta) };
            var resourceInventory = StageContentResourceInventory(context, original.Batch, objects, resources);
            int nativeAfter = replacement is null ? 0 : checked(replacement.Membership.NativeOccurrences + 1);
            long replaced = checked(ImportArrayStorage(original.Batch.Objects.Length, IntPtr.Size) + (replacement?.ReplacedStorage ?? 0));
            if (key.StructureFormScope is not null && remappedStructureForm is null)
                throw context.Unsupported();
            operation.Check();
            frames.Clear(); frames.Capacity = 0; additions.Clear(); additions.Capacity = 0;
            var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
                changedPage:key.Page,candidateCopied:candidate);
            operation.CommitRetained(retained+(plaintext?.Storage??0));
            PublishContentImageReplacement(key.Page, replacement);
            PublishContentResourceInventory(resourceInventory);
            if (replacement is not null) replacement.Membership.NativeOccurrences = nativeAfter;
            original.Batch.Objects = objects; key.Page.Copied = candidate;
            if (remappedStructureForm is { } replacementForm)
            {
                key.StructureFormScope!.Stream = replacementForm;
                for (var structureNode = authoredStructure?.FirstElement; structureNode is not null; structureNode = structureNode.NextElement)
                    for (var child = structureNode.FirstChild; child is not null; child = child.Next)
                        if (child is AuthoredStructureMarkedItem marked && ReferenceEquals(marked.Page, key.Page)
                            && ReferenceEquals(marked.Stream, key.StructureForm))
                            marked.Stream = replacementForm;
            }
            copiedObjectCount += addedCount;
            key.Page.EditGeneration = generation; transparencyPageDeclared = true;
            liveStorage -= replaced;
            plaintext?.Apply();
            return report;
        }
        finally { frames.Clear(); additions.Clear(); }

        void Generated(long amount)
        { generated = checked(generated + amount); RequireCapacity(options.MaxContentEditReplacementBytes, generated, "MaxContentEditReplacementBytes", operation.Name); }
        void AdmitBytes(long length)
        { RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", operation.Name); if (length > Array.MaxLength) throw ContentLimit("MaxContentBytesPerStream", operation.Name); }
        byte[] Splice(byte[] program, int start, int end, string show)
        {
            Generated(show.Length); long length = checked(start + (long)show.Length + program.Length - end); AdmitBytes(length);
            context.Storage(ImportArrayStorage((int)length, 1)); var result = new byte[(int)length];
            operation.OwnPlaintext(result);
            Copy(program.AsSpan(0, start), result);
            for (int i = 0; i < show.Length; i++) { context.Work(); result[start + i] = checked((byte)show[i]); }
            Copy(program.AsSpan(end), result.AsSpan(start + show.Length)); return result;
        }
        void Copy(ReadOnlySpan<byte> source, Span<byte> destination)
        { for (int i = 0; i < source.Length; i += 1024) { int n = Math.Min(1024, source.Length - i); context.Work(n); source.Slice(i, n).CopyTo(destination[i..]); } }
        void Add(CopiedPdfObject value)
        { context.Grow(additions, additions.Count + 1); additions.Add(value); }
        CopiedPdfValue Owned(CopiedPdfValue value)
        { var result = CopyImageBindingValue(context, value, out long storage); retained = checked(retained + storage); pendingDirect = checked(pendingDirect + storage); return result; }
        string NewOccurrenceResource(CopiedPdfValue scope)
        {
            for (int serial = 1; ; serial = checked(serial + 1))
            {
                context.Work(128); context.Storage(256);
                string name = "AMOccurrence" + serial.ToString(CultureInfo.InvariantCulture); bool found = false;
                foreach (var entry in CopiedResourceEntries(scope, "XObject", context.Work))
                { context.Work(); if (CopiedKey(entry.Name, name, context.Work)) { found = true; break; } }
                if (!found) return name;
            }
        }
        CopiedPdfValue Bind(CopiedPdfValue scope, string name, CopiedPdfObject target)
        {
            var source = CopiedDereference(scope, context.Work);
            var copied = Owned(source);
            var xobjects = ContentInventoryField(context, copied, "XObject");
            var family = xobjects is null ? new CopiedPdfValue(CopiedPdfKind.Dictionary) : Owned(CopiedDereference(xobjects, context.Work));
            long keyStorage = 256 + ImportArrayStorage(name.Length, 1);
            context.Storage(keyStorage); retained += keyStorage; pendingDirect += keyStorage;
            var keyBytes = new byte[name.Length];operation.OwnPlaintext(keyBytes); for (int i = 0; i < name.Length; i++) { context.Work(); keyBytes[i] = checked((byte)name[i]); }
            family = Set(family, keyBytes, new(CopiedPdfKind.Reference, target: target));
            return OwnScope(Set(copied, "XObject"u8.ToArray(), family), false);
        }
        CopiedPdfValue OwnScope(CopiedPdfValue scope, bool copy)
        {
            if (copy && scope.Kind == CopiedPdfKind.Reference) return scope;
            if (copy) scope = Owned(CopiedDereference(scope, context.Work));
            context.Storage(256); retained = checked(retained + 256);
            var node = new CopiedPdfObject(-1, CopiedPdfStreamKind.None)
            { Value = scope, ContentEditStorage = pendingDirect + 128, ContentEditOwnsNumericStorage = true };
            pendingDirect = 0;
            Add(node); return new(CopiedPdfKind.Reference, target: node);
        }
        CopiedPdfValue Set(CopiedPdfValue dictionary, byte[] name, CopiedPdfValue value)
        {
            int at = -1; for (int i = 0; i < dictionary.Entries.Length; i++)
            { context.Work(1L + name.Length + dictionary.Entries[i].Name.Length); if (dictionary.Entries[i].Name.AsSpan().SequenceEqual(name)) at = i; }
            int length = dictionary.Entries.Length + (at < 0 ? 1 : 0);
            if (length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation.Name);
            long storage = checked(128 + ImportArrayStorage(length, 16)); context.Storage(storage); retained += storage; pendingDirect += storage;
            var entries = new CopiedPdfEntry[length];
            for (int i = 0; i < dictionary.Entries.Length; i++) { context.Work(); entries[i] = dictionary.Entries[i]; }
            entries[at < 0 ? length - 1 : at] = new(name, value);
            return new(CopiedPdfKind.Dictionary, entries: entries);
        }
        CopiedPdfObject CloneProgram(CopiedPdfObject? source, byte[] program, CopiedPdfValue scope)
        {
            if (source is not null) scope = OwnScope(scope, true);
            var dictionary = source is null ? new CopiedPdfValue(CopiedPdfKind.Dictionary) : Owned(CopiedDereference(source.Value, context.Work));
            // Decoded replacement bytes have no original filter or decoding parameters.
            var entries = new List<CopiedPdfEntry>(); context.Storage(128);
            foreach (var entry in dictionary.Entries)
            {
                context.Work();
                if (CopiedKey(entry.Name, "Filter", context.Work) || CopiedKey(entry.Name, "DecodeParms", context.Work)
                    || CopiedKey(entry.Name, "Length", context.Work) || CopiedKey(entry.Name, "Resources", context.Work)) continue;
                context.Grow(entries, entries.Count + 1); entries.Add(entry);
            }
            context.Grow(entries, entries.Count + (source is null ? 1 : 2));
            entries.Add(new("Length"u8.ToArray(), new(CopiedPdfKind.Number, program.Length, program.Length)));
            if (source is not null) entries.Add(new("Resources"u8.ToArray(), scope));
            long direct = checked(512L + ImportArrayStorage(entries.Count, 16));
            context.Storage(direct + 128); retained = checked(retained + direct + 128 + ImportArrayStorage(program.Length, 1));
            pendingDirect = checked(pendingDirect + direct);
            context.Work(entries.Count); var values = entries.ToArray(); entries.Clear();
            var result = new CopiedPdfObject(-1, source is null ? CopiedPdfStreamKind.Content : source.StreamKind)
            { Value = new(CopiedPdfKind.Dictionary, entries: values), Stream = program,
                ContentEditStorage = pendingDirect, ContentEditOwnsNumericStorage = true };
            pendingDirect = 0;
            Add(result); return result;
        }
    }

    private int ContentRootInitialOrdinal(ContentInventoryContext context)
    {
        if (UsePatternPageScope(context.Page)) return 0;
        int initial = context.Page.HasScale ? 2 : 0;
        initial = ReadStampContentInventory(context, context.Page, initial, PdfStampLayer.Underlay);
        return initial + (context.Page.Stamps is null ? 0 : 1);
    }

    private bool HasStructureFormDomain(CopiedPdfObject form, Action<long> work)
    {
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            work(1);
            if (ReferenceEquals(scope.Stream, form)) return true;
        }
        for (var node = authoredStructure?.FirstElement; node is not null; node = node.NextElement)
            for (var child = node.FirstChild; child is not null; child = child.Next)
            {
                work(1);
                if (child is AuthoredStructureMarkedItem marked && ReferenceEquals(marked.Stream, form))
                    return true;
            }
        return false;
    }
}
