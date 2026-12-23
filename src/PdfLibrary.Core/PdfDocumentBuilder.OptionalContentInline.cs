using System.Diagnostics;
using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class InlineAlias(CopiedPdfObject? form, int page, int ordinal, CopiedPdfValue membership, byte[] name)
    {
        internal readonly CopiedPdfObject? Form = form;
        internal readonly int Page = page, Ordinal = ordinal;
        internal readonly CopiedPdfValue Membership = membership;
        internal readonly byte[] Name = name;
        internal bool Found, Bound;
    }
    private sealed class InlineScope(CopiedPdfValue original)
    {
        internal readonly CopiedPdfValue Original = original;
        internal CopiedPdfValue? Overlay;
        internal readonly List<InlineAlias> Aliases = new();
    }
    private sealed record InlineReplacement(int Start, int End, InlineAlias Alias);
    private sealed record InlineFormRewrite(CopiedPdfObject Form, byte[] Bytes);

    private void NormalizeImportedInlineOptionalContent(CopiedPdfBatch batch, PdfImportOptions limits,
        OptionalContentResourceLimits optionalLimits, long priorNodes, long priorTextBytes,
        int[] selection, Page[] staged, CopiedPdfValue[] resources, CopiedPdfValue[] contents,
        Action<long> charge, Action<long> retain, Action<long> releaseRetention, Action<long> payload,
        Action<long> reserve, Action<long> release, Action checkpoint, CancellationToken token, string operation)
    {
        if (batch.OptionalInlineBindings.Length == 0) return;
        reserve(2048);
        var borrowed = PatternOperation.Borrow(this, operation, charge, reserve, release, checkpoint);
        var aliases = new List<InlineAlias>(); var scopes = new List<InlineScope>();
        var formRewrites = new List<InlineFormRewrite>(); var appended = new List<CopiedPdfObject>();
        CopiedPdfValue[]? rootCandidates = null;
        var facts = batch.OptionalInlineBindings;
        long factsStorage = batch.OptionalInlineBindingStorage;
        long addedNodes = 0, addedTextBytes = 0;
        try
        {
            foreach (var raw in resources) { charge(1); Scope(raw); }
            foreach (var obj in batch.Objects)
            {
                charge(1);
                if (obj.StreamKind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern
                    && Field(obj.Value, "Resources") is { } local) Scope(local);
            }
            int serial = 0;
            foreach (var fact in facts)
            {
                charge(1);
                var form = fact.Program.Kind == CopiedPdfKind.Reference && fact.Program.Target is { StreamKind: CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern } target ? target : null;
                InlineAlias? alias = null;
                foreach (var existing in aliases)
                {
                    charge(1);
                    if (ReferenceEquals(existing.Form, form) && (form is not null || existing.Page == fact.SourcePageIndex)
                        && existing.Ordinal == fact.Ordinal) { alias = existing; break; }
                }
                if (alias is null)
                {
                    byte[] name;
                    while (true)
                    {
                        checkpoint();
                        if (serial == int.MaxValue) throw ContentLimit("MaxOptionalContentNodes", operation);
                        serial++; borrowed.Reserve(192);
                        string label = "AMInlineOC" + serial.ToString(CultureInfo.InvariantCulture);
                        bool collision = false;
                        foreach (var scope in scopes)
                        {
                            charge(1);
                            var properties = Field(scope.Original, "Properties");
                            if (properties is null) continue;
                            var dictionary = Closed(properties);
                            if (dictionary.Kind == CopiedPdfKind.Null) continue;
                            if (dictionary.Kind != CopiedPdfKind.Dictionary) throw Failure();
                            foreach (var entry in dictionary.Entries)
                            {
                                charge(1);
                                if (entry.Name.Length != label.Length) continue;
                                bool equal = true;
                                for (int n = 0; n < entry.Name.Length; n++) { charge(1); if (entry.Name[n] != label[n]) { equal = false; break; } }
                                if (equal) { collision = true; break; }
                            }
                            if (collision) break;
                        }
                        if (collision) continue;
                        borrowed.Reserve(ImportArrayStorage(label.Length, 1)); name = new byte[label.Length];
                        for (int n = 0; n < name.Length; n++) { charge(1); name[n] = (byte)label[n]; }
                        break;
                    }
                    borrowed.Reserve(128); alias = new(form, fact.SourcePageIndex, fact.Ordinal, fact.Membership, name);
                    Add(aliases, alias);
                }
                else if (!SameReference(alias.Membership, fact.Membership)) throw Failure();
                var lexical = Closed(fact.Resources);
                bool matched = false;
                foreach (var scope in scopes)
                {
                    charge(1);
                    if (!EquivalentScope(scope.Original, lexical)) continue;
                    matched = true;
                    bool present = false;
                    foreach (var existing in scope.Aliases) { charge(1); if (ReferenceEquals(existing, alias)) present = true; }
                    if (!present) Add(scope.Aliases, alias);
                    alias.Bound = true;
                }
                if (!matched) throw Failure();
            }
            foreach (var scope in scopes) PrepareScope(scope);
            borrowed.Reserve(ImportArrayStorage(contents.Length, IntPtr.Size)); rootCandidates = new CopiedPdfValue[contents.Length];
            for (int slot = 0; slot < contents.Length; slot++)
            {
                charge(1); rootCandidates[slot] = contents[slot];
                bool needed = false;
                foreach (var alias in aliases) { charge(1); if (alias.Form is null && alias.Page == selection[slot]) needed = true; }
                if (!needed) continue;
                int previous = -1;
                for (int n = 0; n < slot; n++) { charge(1); if (selection[n] == selection[slot]) { previous = n; break; } }
                if (previous >= 0) { rootCandidates[slot] = rootCandidates[previous]; continue; }
                byte[]? program = null, rewritten = null;
                try
                {
                    program = ReadProgram(contents[slot]); rewritten = Rewrite(program, null, selection[slot]);
                    rootCandidates[slot] = RootOutput(rewritten);
                }
                finally
                {
                    if (program is not null) { long held = ImportArrayStorage(program.Length, 1); program = null; borrowed.Release(held); }
                    if (rewritten is not null) { long held = ImportArrayStorage(rewritten.Length, 1); rewritten = null; borrowed.Release(held); }
                }
            }
            foreach (var alias in aliases)
            {
                charge(1); if (alias.Form is not { } form) continue;
                bool done = false;
                foreach (var existing in formRewrites) { charge(1); if (ReferenceEquals(existing.Form, form)) done = true; }
                if (done) continue;
                byte[]? program = null, rewritten = null;
                try
                {
                    program = Decode(form); rewritten = Rewrite(program, form, -1);
                    RequireCapacity(options.MaxContentBytesPerStream, rewritten.Length, "MaxContentBytesPerStream", operation);
                    payload(rewritten.Length); retain(ImportArrayStorage(rewritten.Length, 1));
                    var owned = new byte[rewritten.Length]; Copy(rewritten, owned);
                    borrowed.Reserve(96); Add(formRewrites, new(form, owned));
                }
                finally
                {
                    if (program is not null) { long held = ImportArrayStorage(program.Length, 1); program = null; borrowed.Release(held); }
                    if (rewritten is not null) { long held = ImportArrayStorage(rewritten.Length, 1); rewritten = null; borrowed.Release(held); }
                }
            }
            foreach (var alias in aliases) { charge(1); if (!alias.Found || !alias.Bound) throw Failure(); }
            // All source bytes, aliases, scope matches and output bounds have
            // been admitted before changing the unpublished import candidate.
            checkpoint();
            foreach (var rewrite in formRewrites)
            {
                charge(1); rewrite.Form.Value = StreamHeader(rewrite.Form.Value, rewrite.Bytes.Length);
                var previous = rewrite.Form.Stream; rewrite.Form.Stream = rewrite.Bytes;
                if (rewrite.Form.StreamKind == CopiedPdfStreamKind.TilingPattern) rewrite.Form.PatternDecodedBytes = rewrite.Bytes.LongLength;
                if (previous is not null)
                { long bytes = ImportArrayStorage(previous.Length, 1); previous = null; releaseRetention(bytes); }
            }
            foreach (var obj in batch.Objects)
            {
                charge(1);
                if (obj.StreamKind is not (CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern)
                    || Field(obj.Value, "Resources") is not { } raw) continue;
                var scope = Scope(raw);
                if (scope.Overlay is not null) obj.Value = ReplaceField(obj.Value, "Resources", scope.Overlay);
            }
            for (int slot = 0; slot < contents.Length; slot++)
            {
                charge(1); var scope = Scope(resources[slot]);
                if (scope.Overlay is not null) resources[slot] = scope.Overlay;
                contents[slot] = rootCandidates[slot];
            }
            if (appended.Count != 0)
            {
                RequireCapacity(limits.MaxClosureObjects, batch.Objects.Length + (long)appended.Count, "MaxClosureObjects", operation);
                retain(ImportArrayStorage(batch.Objects.Length + appended.Count, IntPtr.Size));
                var objects = new CopiedPdfObject[batch.Objects.Length + appended.Count];
                for (int n = 0; n < batch.Objects.Length; n++) { charge(1); objects[n] = batch.Objects[n]; }
                for (int n = 0; n < appended.Count; n++) { charge(1); objects[batch.Objects.Length + n] = appended[n]; }
                long previous = ImportArrayStorage(batch.Objects.Length, IntPtr.Size); batch.Objects = objects; releaseRetention(previous);
            }
            batch.OptionalInlineBindings = []; batch.OptionalInlineBindingStorage = 0;
            for (int n = 0; n < facts.Length; n++) { charge(1); facts[n] = null!; }
            facts = []; releaseRetention(factsStorage); factsStorage = 0;
            batch.OptionalNativeNodes -= batch.OptionalInlineSnapshotNativeNodes;
            batch.OptionalNativeTextBytes -= batch.OptionalInlineSnapshotNativeTextBytes;
            batch.OptionalInlineSnapshotNativeNodes = batch.OptionalInlineSnapshotNativeTextBytes = 0;
        }
        finally
        {
            foreach (var scope in scopes) scope.Aliases.Clear();
            aliases.Clear(); scopes.Clear(); formRewrites.Clear(); appended.Clear(); rootCandidates = null; facts = [];
            try { borrowed.Dispose(); }
            finally { borrowed = null!; release(2048); }
        }

        PdfException Failure() => new("UnsupportedFeature", operation, featureId: "PDF-023");
        void PrepareScope(InlineScope scope)
        {
            charge(1); if (scope.Aliases.Count == 0) return;
            var properties = Field(scope.Original, "Properties");
            var entries = properties is null ? Array.Empty<CopiedPdfEntry>() : Closed(properties).Entries;
            long textBytes = properties is null ? 10 : 0;
            foreach (var alias in scope.Aliases) { charge(1); textBytes = checked(textBytes + alias.Name.Length); }
            long nodes = checked(3L + 2L * scope.Aliases.Count);
            long nextNodes = checked(addedNodes + nodes), nextText = checked(addedTextBytes + textBytes);
            RequireCapacity(optionalLimits.MaxOptionalContentNodes - Math.Max(priorNodes, batch.OptionalInlineSourceNodes),
                nextNodes, "MaxOptionalContentNodes", operation);
            RequireCapacity(optionalLimits.MaxOptionalContentTextBytes - Math.Max(priorTextBytes, batch.OptionalInlineSourceTextBytes),
                nextText, "MaxOptionalContentTextBytes", operation);
            addedNodes = nextNodes; addedTextBytes = nextText;
            var expanded = Entries(entries, scope.Aliases.Count);
            for (int n = 0; n < scope.Aliases.Count; n++)
            {
                charge(1); var alias = scope.Aliases[n]; retain(ImportArrayStorage(alias.Name.Length, 1));
                var ownedKey = new byte[alias.Name.Length]; Copy(alias.Name, ownedKey);
                expanded[entries.Length + n] = new(ownedKey, alias.Membership);
            }
            retain(128); var dictionary = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: expanded);
            var originalProperties = properties is null ? null : Closed(properties);
            dictionary.OptionalInlineNodes = checked((originalProperties?.OptionalInlineNodes ?? 0) + nodes);
            dictionary.OptionalInlineTextBytes = checked((originalProperties?.OptionalInlineTextBytes ?? 0) + textBytes);
            batch.OptionalInlineNodes = checked(batch.OptionalInlineNodes + nodes);
            batch.OptionalInlineTextBytes = checked(batch.OptionalInlineTextBytes + textBytes);
            scope.Overlay = ReplaceField(scope.Original, "Properties", dictionary);
        }
        void Add<T>(List<T> list, T value)
        {
            if (list.Count == list.Capacity)
            {
                int capacity = checked((int)Math.Min(Array.MaxLength, Math.Max(4L, 2L * list.Capacity)));
                if (capacity <= list.Capacity) throw ContentLimit("MaxAccountedStorageBytes", operation);
                borrowed.Reserve(ImportArrayStorage(capacity, IntPtr.Size)); charge(list.Count); list.Capacity = capacity;
            }
            charge(1); list.Add(value);
        }
        CopiedPdfValue Closed(CopiedPdfValue value)
        {
            for (int depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
            { charge(1); if (depth >= limits.MaxReferenceDepth) throw ContentLimit("MaxReferenceDepth", operation); value = value.Target?.Value ?? throw Failure(); }
            return value;
        }
        CopiedPdfValue? Field(CopiedPdfValue raw, string name)
        {
            var dictionary = Closed(raw);
            if (dictionary.Kind == CopiedPdfKind.Null) return null;
            if (dictionary.Kind != CopiedPdfKind.Dictionary) throw Failure();
            foreach (var entry in dictionary.Entries) { charge(1); if (CopiedKey(entry.Name, name, charge)) return entry.Value; }
            return null;
        }
        bool SameReference(CopiedPdfValue left, CopiedPdfValue right)
            => left.Kind == CopiedPdfKind.Reference && right.Kind == CopiedPdfKind.Reference && ReferenceEquals(left.Target, right.Target);
        bool EquivalentScope(CopiedPdfValue left, CopiedPdfValue right)
        {
            left = Closed(left); right = Closed(right);
            bool emptyLeft = left.Kind == CopiedPdfKind.Null || left.Kind == CopiedPdfKind.Dictionary && left.Entries.Length == 0;
            bool emptyRight = right.Kind == CopiedPdfKind.Null || right.Kind == CopiedPdfKind.Dictionary && right.Entries.Length == 0;
            if (emptyLeft || emptyRight) return emptyLeft && emptyRight;
            return OptionalContentMetadataEquality.Same(left, right, charge, ChangeStorage, checkpoint, batch.OptionalInlineMaxDirectNesting);
        }
        InlineScope Scope(CopiedPdfValue raw)
        {
            var value = Closed(raw);
            foreach (var scope in scopes) { charge(1); if (ReferenceEquals(scope.Original, value)) return scope; }
            borrowed.Reserve(128); var created = new InlineScope(value); Add(scopes, created); return created;
        }
        void ChangeStorage(long delta) { if (delta >= 0) borrowed.Reserve(delta); else borrowed.Release(-delta); }
        void Copy(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            for (int at = 0; at < source.Length; at += 1024)
            { int size = Math.Min(1024, source.Length - at); charge(size); source.Slice(at, size).CopyTo(destination.Slice(at, size)); }
        }
        byte[] Decode(CopiedPdfObject original)
        {
            borrowed.Reserve(256); var view = new CopiedPdfObject(-1, CopiedPdfStreamKind.EmbeddedFile) { Value = original.Value, Stream = original.Stream };
            byte[] buffer = []; int used = 0;
            try
            {
                using var decoder = new AttachmentOwnedDecoder(this, view, charge, token, Stopwatch.GetTimestamp(), limits.Deadline,
                    operation, static (_, _, _) => { }, ChangeStorage, Decoded);
                Span<byte> block = stackalloc byte[1024];
                while (true)
                {
                    int read = decoder.Read(block); if (read == 0) break;
                    Grow(ref buffer, used, read); Copy(block[..read], buffer.AsSpan(used, read)); used += read;
                }
                return Exact(ref buffer, used);
            }
            finally { buffer = []; view.Value = null!; view.Stream = null; borrowed.Release(256); }
        }
        void Decoded(long amount)
        {
            charge(1); RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, amount, "MaxLifetimeContentBytes", operation);
            importOperation?.Decoded(amount); lifetimeContentBytes += amount;
        }
        void Grow(ref byte[] buffer, int used, int adding)
        {
            long wanted = used + (long)adding;
            if (wanted > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation);
            if (wanted <= buffer.Length) return;
            int capacity = (int)Math.Min(Array.MaxLength, Math.Max(wanted, Math.Max(1024L, 2L * buffer.Length)));
            borrowed.Reserve(ImportArrayStorage(capacity, 1)); charge(capacity); var next = new byte[capacity];
            Copy(buffer.AsSpan(0, used), next); long previous = buffer.Length == 0 ? 0 : ImportArrayStorage(buffer.Length, 1);
            buffer = next; if (previous != 0) borrowed.Release(previous);
        }
        byte[] Exact(ref byte[] buffer, int used)
        {
            if (used == buffer.Length && used != 0) { var result = buffer; buffer = []; return result; }
            borrowed.Reserve(ImportArrayStorage(used, 1)); var exact = new byte[used]; Copy(buffer.AsSpan(0, used), exact);
            long previous = buffer.Length == 0 ? 0 : ImportArrayStorage(buffer.Length, 1); buffer = [];
            if (previous != 0) borrowed.Release(previous); return exact;
        }
        byte[] ReadProgram(CopiedPdfValue raw)
        {
            if (raw.Kind == CopiedPdfKind.Reference && raw.Target is { Stream: not null } stream) return Decode(stream);
            var array = Closed(raw);
            if (array.Kind != CopiedPdfKind.Array) throw Failure();
            byte[] buffer = []; int used = 0;
            foreach (var child in array.Items)
            {
                charge(1); if (child.Kind != CopiedPdfKind.Reference || child.Target is not { Stream: not null } target) throw Failure();
                byte[]? part = Decode(target);
                try { Grow(ref buffer, used, part.Length); Copy(part, buffer.AsSpan(used, part.Length)); used += part.Length; }
                finally { long held = ImportArrayStorage(part.Length, 1); part = null; borrowed.Release(held); }
            }
            return Exact(ref buffer, used);
        }
        byte[] Rewrite(byte[] program, CopiedPdfObject? form, int page)
        {
            var replacements = new List<InlineReplacement>();
            ScanOptionalInlineDictionaries(program, charge, ChangeStorage, checkpoint,
                int.MaxValue, batch.OptionalInlineMaxDirectNesting, options.MaxContentCommandsPerPage,
                (ordinal, start, end) =>
                {
                    foreach (var alias in aliases)
                    {
                        charge(1);
                        if (!ReferenceEquals(alias.Form, form) || form is null && alias.Page != page || alias.Ordinal != ordinal) continue;
                        borrowed.Reserve(64); Add(replacements, new(start, end, alias)); alias.Found = true; return;
                    }
                }, operation);
            long length = program.Length;
            foreach (var item in replacements) { charge(1); length = checked(length + item.Alias.Name.Length + 2L - (item.End - item.Start)); }
            if (length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation);
            borrowed.Reserve(ImportArrayStorage((int)length, 1)); var result = new byte[(int)length]; int input = 0, output = 0;
            foreach (var item in replacements)
            {
                charge(1); Copy(program.AsSpan(input, item.Start - input), result.AsSpan(output)); output += item.Start - input;
                result[output++] = (byte)'/'; Copy(item.Alias.Name, result.AsSpan(output)); output += item.Alias.Name.Length;
                result[output++] = (byte)' '; input = item.End;
            }
            Copy(program.AsSpan(input), result.AsSpan(output)); replacements.Clear(); return result;
        }
        CopiedPdfEntry[] Entries(CopiedPdfEntry[] existing, int adding)
        {
            int length = checked(existing.Length + adding); retain(ImportArrayStorage(length, 16)); var result = new CopiedPdfEntry[length];
            for (int n = 0; n < existing.Length; n++) { charge(1); result[n] = existing[n]; } return result;
        }
        byte[] Key(string name)
        {
            retain(ImportArrayStorage(name.Length, 1)); var bytes = new byte[name.Length];
            for (int n = 0; n < bytes.Length; n++) { charge(1); bytes[n] = (byte)name[n]; } return bytes;
        }
        CopiedPdfValue ReplaceField(CopiedPdfValue raw, string name, CopiedPdfValue value)
        {
            var dictionary = Closed(raw); var source = dictionary.Kind == CopiedPdfKind.Null ? Array.Empty<CopiedPdfEntry>() : dictionary.Entries;
            int index = -1;
            for (int n = 0; n < source.Length; n++) { charge(1); if (CopiedKey(source[n].Name, name, charge)) index = n; }
            var entries = Entries(source, index < 0 ? 1 : 0);
            if (index < 0) entries[^1] = new(Key(name), value); else entries[index] = new(source[index].Name, value);
            retain(128); return new(CopiedPdfKind.Dictionary, entries: entries);
        }
        CopiedPdfValue StreamHeader(CopiedPdfValue raw, int length)
        {
            var dictionary = Closed(raw); int keep = 0;
            foreach (var entry in dictionary.Entries)
            { charge(1); if (!CopiedKey(entry.Name, "Filter", charge) && !CopiedKey(entry.Name, "DecodeParms", charge) && !CopiedKey(entry.Name, "Length", charge)) keep++; }
            retain(ImportArrayStorage(keep + 1, 16) + 256); var entries = new CopiedPdfEntry[keep + 1]; int at = 0;
            foreach (var entry in dictionary.Entries)
            { charge(1); if (!CopiedKey(entry.Name, "Filter", charge) && !CopiedKey(entry.Name, "DecodeParms", charge) && !CopiedKey(entry.Name, "Length", charge)) entries[at++] = entry; }
            entries[at] = new(Key("Length"), new(CopiedPdfKind.Number, integer: length, real: length));
            return new(CopiedPdfKind.Dictionary, entries: entries);
        }
        CopiedPdfValue RootOutput(byte[] bytes)
        {
            int chunk = (int)Math.Min(int.MaxValue, options.MaxContentBytesPerStream);
            int count = bytes.Length == 0 ? 1 : checked((int)((bytes.LongLength + chunk - 1) / chunk));
            retain(ImportArrayStorage(count, IntPtr.Size)); var values = new CopiedPdfValue[count];
            int at = 0;
            for (int n = 0; n < count; n++)
            {
                checkpoint(); int size = Math.Min(chunk, bytes.Length - at);
                RequireCapacity(limits.MaxClosureObjects, batch.Objects.Length + (long)appended.Count + 1, "MaxClosureObjects", operation);
                payload(size); retain(ImportArrayStorage(size, 1) + 512);
                var owned = new byte[size]; Copy(bytes.AsSpan(at, size), owned); at += size;
                var target = new CopiedPdfObject(batch.Objects.Length + appended.Count, CopiedPdfStreamKind.Content) { Stream = owned,
                    Value = new(CopiedPdfKind.Dictionary, entries: [new(Key("Length"), new(CopiedPdfKind.Number, integer: size, real: size))]) };
                retain(ImportArrayStorage(1, 16)); Add(appended, target); values[n] = new(CopiedPdfKind.Reference, target: target);
            }
            if (values.Length == 1) { var value = values[0]; values[0] = null!; releaseRetention(ImportArrayStorage(1, IntPtr.Size)); return value; }
            retain(128); return new(CopiedPdfKind.Array, items: values);
        }
    }
}
