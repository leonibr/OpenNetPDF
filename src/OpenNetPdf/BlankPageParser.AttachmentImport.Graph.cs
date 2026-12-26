namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed partial class AttachmentImportCapture
    {
        private sealed class CloneFrame
        {
            internal Value Source = null!;
            internal AttachmentImportRole Role;
            internal int Depth;
            internal CopiedPdfValue[]? Items;
            internal CopiedPdfEntry[]? Entries;
            internal int Index;
            internal byte[]? Key;
        }

        private CopiedAttachmentNode Node(Reference reference, AttachmentImportRole role, int referenceDepth = 0)
        {
            Work(1);
            var identity = (reference.Object, reference.Generation);
            if (identities.TryGetValue(identity, out var found)) return found.Node;
            if (referenceDepth > owner.budget.Limits.MaxReferenceTraversalDepth)
                throw owner.budget.Limit("MaxReferenceTraversalDepth", owner.revisionXref);
            int maximum = owner.budget.Limits.MaxIndirectObjects;
            if (nodes.Count >= maximum) throw owner.budget.Limit("MaxIndirectObjects", owner.revisionXref);
            if (payloads.ContainsKey(identity)) role = AttachmentImportRole.Payload;
            else if (filespecs.Contains(identity)) role = AttachmentImportRole.Filespec;
            Reserve(512, temporary: true);
            Reserve(256); var node = new CopiedAttachmentNode { Storage = 256 }; nodeStorage += 256;
            node.Object = new CopiedPdfObject(nodes.Count, role == AttachmentImportRole.Payload ? CopiedPdfStreamKind.EmbeddedFile : CopiedPdfStreamKind.None);
            var pending = new NodeWork(reference, node, role, referenceDepth);
            identities.Add(identity, pending); nodes.Add(pending);
            return node;
        }

        internal async ValueTask CompleteNodes()
        {
            for (int index = 0; index < nodes.Count; index++)
            {
                Work(1); var pending = nodes[index];
                (Value Value, long Start, long Length, bool Stream) header;
                try
                {
                    header = asynchronous ? await owner.ReadImportObjectAsync(pending.Source).ConfigureAwait(false)
                        : owner.ReadImportObject(pending.Source);
                }
                catch (PdfException error) when (error.FeatureId != "PDF-050" && pending.Role == AttachmentImportRole.Initial && error.Code == "MalformedInput"
                    && !error.Data.Contains("PdfLibrary.CleanupFailed"))
                { throw owner.AttachmentUnsupported(error.SourceOffset ?? owner.revisionXref); }
                if (pending.Role == AttachmentImportRole.Payload)
                {
                    if (!header.Stream || header.Value is not Dictionary) throw owner.AttachmentMalformed(owner.revisionXref);
                    var fact = payloads[(pending.Source.Object, pending.Source.Generation)];
                    if (header.Length != fact.Entry.EncodedBytes || header.Start != fact.Entry.PayloadOrigin)
                        throw owner.AttachmentMalformed(header.Start);
                    if (header.Length > System.Array.MaxLength) throw owner.budget.Limit("MaxAttachmentEncodedBytes", header.Start);
                    var bytes = await owner.CopyAuthorizedImportStream((Dictionary)header.Value, header.Start, header.Length,
                        asynchronous, amount => Reserve(amount, pending.Node), Work, plaintext: Result.Plaintext,
                        plaintextReserve:amount=>Reserve(amount)).ConfigureAwait(false);
                    pending.Node.Object.Stream = bytes;
                    pending.Node.Payload = true; pending.Node.DecodedBytes = fact.DecodedBytes;
                }
                else if (header.Stream) throw owner.AttachmentUnsupported(header.Start);
                pending.Node.Object.Value = await Clone(header.Value, pending.Role, pending.Node, pending.ReferenceDepth).ConfigureAwait(false);
                if (pending.Node.Object.Stream is { } plain)
                {
                    var entries = pending.Node.Object.Value.Entries;
                    for (int slot = 0; slot < entries.Length; slot++)
                    {
                        Work(1); if (!owner.Matches(entries[slot].Name, "Length")) continue;
                        Reserve(128, pending.Node);
                        entries[slot] = new(entries[slot].Name, new(CopiedPdfKind.Number, integer: plain.Length, real: plain.Length));
                        break;
                    }
                }
            }
        }

        internal ValueTask<CopiedPdfValue> Clone(Value source, AttachmentImportRole role, CopiedAttachmentNode? node, int referenceDepth = 0)
        {
            Reserve(128, temporary: true);
            List<CloneFrame>? stack = new();
            CopiedPdfValue? result = null;
            CloneFrame? frame = null;
            Push(source, role, 0, null, null, 0, null);
            try
            {
                while (stack.Count != 0)
                {
                    Work(1); frame = stack[^1]; stack.RemoveAt(stack.Count - 1);
                    Value value = frame.Source;
                    CopiedPdfValue copied;
                    Reserve(128, node);
                    if (value is Reference reference)
                        copied = new CopiedPdfValue(CopiedPdfKind.Reference, target: Node(reference, frame.Role, referenceDepth + 1).Object);
                    else switch (value)
                    {
                        case Null: copied = new(CopiedPdfKind.Null); break;
                        case Boolean boolean: copied = new(CopiedPdfKind.Boolean, integer: boolean.IsTrue ? 1 : 0); break;
                        case Number number:
                            copied = new(CopiedPdfKind.Number, integer: number.Integer,
                                real: number.SourceToken is null ? number.Real : 0,
                                bytes: number.SourceToken is { } token ? NumericBytes(token, node) : null);
                            break;
                        case Name name: copied = new(CopiedPdfKind.Name, bytes: Bytes(name.Bytes, node)); break;
                        case Text text: copied = new(CopiedPdfKind.String, bytes: Bytes(text.Bytes, node)); break;
                        case Array array:
                        {
                            if (frame.Role is not (AttachmentImportRole.ScalarArray or AttachmentImportRole.Filter or AttachmentImportRole.Decode or AttachmentImportRole.Initial))
                                throw owner.AttachmentUnsupported(owner.revisionXref);
                            Reserve(ArrayStorage(array.Items.Count, 8), node);
                            var items = new CopiedPdfValue[array.Items.Count]; copied = new(CopiedPdfKind.Array, items: items);
                            var childRole = frame.Role == AttachmentImportRole.Initial ? AttachmentImportRole.Initial
                                : frame.Role == AttachmentImportRole.Decode ? AttachmentImportRole.Decode : AttachmentImportRole.Scalar;
                            for (int i = 0; i < items.Length; i++) Push(array.Items[i], childRole, frame.Depth + 1, items, null, i, null);
                            break;
                        }
                        case Dictionary dictionary:
                        {
                            if (frame.Role is AttachmentImportRole.Scalar or AttachmentImportRole.ScalarArray or AttachmentImportRole.Filter)
                                throw owner.AttachmentUnsupported(owner.revisionXref);
                            int count = dictionary.Items.Count;
                            if (!includePortfolio && frame.Role == AttachmentImportRole.Filespec)
                                foreach (var pair in dictionary.Items) { Work(1); if (owner.Matches(pair.Key, "CI")) count--; }
                            Reserve(ArrayStorage(count, 16), node);
                            var entries = new CopiedPdfEntry[count]; copied = new(CopiedPdfKind.Dictionary, entries: entries);
                            int index = 0;
                            foreach (var pair in dictionary.Items)
                            {
                                Work(1);
                                if (!includePortfolio && frame.Role == AttachmentImportRole.Filespec && owner.Matches(pair.Key, "CI")) continue;
                                Push(pair.Value, ChildRole(frame.Role, pair.Key), frame.Depth + 1, null, entries, index++, Bytes(pair.Key, node));
                            }
                            break;
                        }
                        default: throw owner.AttachmentMalformed(owner.revisionXref);
                    }
                    if (frame.Items is { } targetItems) targetItems[frame.Index] = copied;
                    else if (frame.Entries is { } targetEntries) targetEntries[frame.Index] = new(frame.Key!, copied);
                    else result = copied;
                    frame.Source = null!; frame.Items = null; frame.Entries = null; frame.Key = null; frame = null;
                }
                var finished = result!; result = null; return ValueTask.FromResult(finished);
            }
            finally { frame = null; result = null; stack.Clear(); stack = null; source = null!; }

            void Push(Value value, AttachmentImportRole childRole, int depth, CopiedPdfValue[]? items,
                CopiedPdfEntry[]? entries, int index, byte[]? key)
            {
                Work(1);
                int maximum = owner.budget.Limits.MaxDirectNesting;
                if (depth > maximum) throw owner.budget.Limit("MaxDirectNesting", owner.revisionXref);
                Result.MaxDirectDepth = Math.Max(Result.MaxDirectDepth, depth);
                Reserve(192, temporary: true);
                stack!.Add(new CloneFrame { Source = value, Role = childRole, Depth = depth, Items = items, Entries = entries, Index = index, Key = key });
            }
        }

        private AttachmentImportRole ChildRole(AttachmentImportRole role, byte[] key)
        {
            Work(1);
            bool Is(string text) => owner.Matches(key, text);
            return role switch
            {
                AttachmentImportRole.Filespec when Is("EF") => AttachmentImportRole.EmbeddedMap,
                AttachmentImportRole.Filespec when Is("CI") => AttachmentImportRole.Item,
                AttachmentImportRole.Filespec when Is("ID") => AttachmentImportRole.ScalarArray,
                AttachmentImportRole.EmbeddedMap => AttachmentImportRole.Payload,
                AttachmentImportRole.Payload when Is("Params") => AttachmentImportRole.Params,
                AttachmentImportRole.Payload when Is("Filter") => AttachmentImportRole.Filter,
                AttachmentImportRole.Payload when Is("DecodeParms") => AttachmentImportRole.Decode,
                AttachmentImportRole.Params when Is("Mac") => AttachmentImportRole.Mac,
                AttachmentImportRole.Item when !Is("Type") => AttachmentImportRole.ItemValue,
                AttachmentImportRole.Collection when Is("Schema") => AttachmentImportRole.Schema,
                AttachmentImportRole.Collection when Is("Sort") => AttachmentImportRole.Sort,
                AttachmentImportRole.Collection when Is("D") => AttachmentImportRole.Initial,
                AttachmentImportRole.Schema when !Is("Type") => AttachmentImportRole.Field,
                AttachmentImportRole.Sort when Is("S") || Is("A") => AttachmentImportRole.ScalarArray,
                AttachmentImportRole.Initial => AttachmentImportRole.Initial,
                _ => AttachmentImportRole.Scalar
            };
        }
        private byte[] Bytes(byte[] original, CopiedAttachmentNode? node)
        {
            ChargeText(original.LongLength);
            Reserve(ArrayStorage(original.Length, 1), node); var result = new byte[original.Length];
            Result.Plaintext?.Own(result, amount => Reserve(amount));
            for (int at = 0; at < original.Length;)
            { int count = Math.Min(1024, original.Length - at); Work(count); original.AsSpan(at, count).CopyTo(result.AsSpan(at)); at += count; }
            return result;
        }
        private byte[] NumericBytes(string token, CopiedAttachmentNode? node)
        {
            Reserve(ArrayStorage(token.Length, 1), node); var result = new byte[token.Length];
            Result.Plaintext?.Own(result, amount => Reserve(amount));
            for (int i = 0; i < token.Length; i++)
            { Work(1); char c = token[i]; if (c is not (>= '0' and <= '9' or '+' or '-' or '.')) throw owner.AttachmentMalformed(owner.revisionXref); result[i] = (byte)c; }
            return result;
        }
    }
}
