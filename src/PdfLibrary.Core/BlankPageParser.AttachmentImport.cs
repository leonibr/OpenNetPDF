namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    internal async ValueTask<CopiedAttachmentImport> CaptureAttachmentImport(IReadOnlyList<string> names,
        bool includePortfolio, bool asynchronous, Action<long> retain, Action<long> releaseRetention,
        Action<long> work, Action checkpoint, Action<long, bool, long> production, Action<long> text,
        Func<AttachmentPayloadValidation, long> validate)
    {
        SourceAttachmentInventory? inventory = null;
        Dictionary? catalog = null;
        AttachmentImportCapture? capture = null;
        SourceAttachmentEntry[]? selected = null;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            inventory = asynchronous ? await ReadSourceAttachmentsAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceAttachments(catalog, revisionXref);
            budget.Storage(256, revisionXref);
            try { capture = new AttachmentImportCapture(this, asynchronous, includePortfolio, retain, releaseRetention, work, checkpoint, text); }
            catch { budget.ReleaseStorage(256); throw; }
            capture.Start();
            selected = capture.Select(names, inventory);
            if (includePortfolio)
            {
                if (inventory.Portfolio is null) throw new ArgumentException("A source portfolio is required.", "options");
                foreach (var entry in inventory.Entries)
                {
                    bool found = false;
                    foreach (var selectedEntry in selected)
                    {
                        capture.Work(1);
                        if (capture.Equal(entry.Name, selectedEntry.Name)) { found = true; break; }
                    }
                    if (!found) throw new ArgumentException("Every source collection member must be selected.", "options");
                }
                await capture.AdmitInitial(Required(catalog, "Collection")).ConfigureAwait(false);
            }
            foreach (var entry in selected)
            {
                capture.Work(1);
                if (capture.HasPayload(entry.Payload)) continue;
                capture.AdmitPayload(entry, 0);
            }
            await capture.CopyEntries(selected).ConfigureAwait(false);
            if (includePortfolio)
            {
                long start = capture.Retained;
                capture.Result.Portfolio = capture.CopyPortfolio(inventory.Portfolio!);
                capture.Result.PortfolioStorage = capture.Retained - start;
                start = capture.Retained;
                capture.Result.Collection = await capture.Clone(Required(catalog, "Collection"), AttachmentImportRole.Collection, null).ConfigureAwait(false);
                capture.Result.CollectionStorage = capture.Retained - start;
            }
            await capture.CompleteNodes().ConfigureAwait(false);
            capture.ValidatePayloads(production, validate);
            for (int i = 0; i < selected.Length; i++) { capture.Work(1); selected[i] = null!; }
            selected = null;
            capture.Work(1);
            return capture.Finish();
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-023" or "PDF-050") && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated = new PdfException(error.Code, budget.OperationName, featureId: "PDF-023", sourceOffset: error.SourceOffset ?? revisionXref);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            throw translated;
        }
        finally
        {
            catalog = null;
            if (selected is not null) System.Array.Clear(selected);
            selected = null;
            capture?.Dispose(); capture = null;
            inventory?.Dispose(); inventory = null; names = null!;
        }
    }

    private enum AttachmentImportRole
    { Scalar, ScalarArray, Filespec, EmbeddedMap, Payload, Params, Mac, Item, ItemValue, Collection, Schema, Field, Sort, Filter, Decode, Initial }

    private sealed partial class AttachmentImportCapture(BlankPageParser owner, bool asynchronous, bool includePortfolio,
        Action<long> retain, Action<long> releaseRetention, Action<long> work, Action checkpoint, Action<long> admitText) : IDisposable
    {
        private sealed record NodeWork(Reference Source, CopiedAttachmentNode Node, AttachmentImportRole Role, int ReferenceDepth);
        private sealed record PayloadFact(SourceAttachmentEntry Entry, long DecodedBytes);
        private List<NodeWork> nodes = null!;
        private System.Collections.Generic.Dictionary<(long, int), NodeWork> identities = null!;
        private System.Collections.Generic.Dictionary<(long, int), PayloadFact> payloads = null!;
        private HashSet<(long, int)> filespecs = null!;
        private AttachmentResourceLimits limits = null!;
        internal CopiedAttachmentImport Result = null!;
        private long retained, sourceStorage = 256, nodeStorage, copiedText;
        private bool transferred;
        internal long Retained => retained - nodeStorage;

        internal void Start()
        {
            Reserve(2048, temporary: true);
            nodes = new(); identities = new(); payloads = new(); filespecs = new();
            limits = AttachmentResourceLimits.From(owner.budget.Limits, owner.budget.ImportAttachmentLimits);
            Reserve(128); Result = new CopiedAttachmentImport();
            Result.Plaintext = PdfImportPlaintext.Create(owner.budget.Security is not null, amount => Reserve(amount));
        }
        internal void Work(long amount)
        {
            while (amount > 0)
            {
                long part = Math.Min(1024, amount);
                owner.budget.Work(part, owner.revisionXref);
                if (owner.budget.ImportOperation is null) work(part);
                checkpoint(); amount -= part;
            }
        }
        private void Reserve(long bytes, CopiedAttachmentNode? node = null, bool temporary = false)
        {
            if (temporary)
            {
                owner.budget.Storage(bytes, owner.revisionXref);
                sourceStorage = checked(sourceStorage + bytes);
                return;
            }
            retain(bytes); retained = checked(retained + bytes);
            if (node is not null)
            { node.Storage = checked(node.Storage + bytes); nodeStorage = checked(nodeStorage + bytes); }
        }
        private static long ArrayStorage(int count, int elementSize)
            => checked((64L + (long)count * elementSize + 7) & ~7L);

        internal SourceAttachmentEntry[] Select(IReadOnlyList<string> names, SourceAttachmentInventory inventory)
        {
            if (names.Count > limits.MaxAttachments)
                throw owner.budget.Limit("MaxAttachments", owner.revisionXref);
            Reserve(ArrayStorage(names.Count, 8), temporary: true);
            var selected = new SourceAttachmentEntry[names.Count];
            for (int i = 0; i < selected.Length; i++)
            {
                Work(1);
                string name = names[i] ?? throw new ArgumentException("Attachment names cannot be null.", nameof(names));
                for (int prior = 0; prior < i; prior++)
                    if (Equal(name, selected[prior].Name)) throw new ArgumentException("Attachment selection contains a duplicate.", nameof(names));
                SourceAttachmentEntry? found = null;
                foreach (var entry in inventory.Entries)
                { Work(1); if (Equal(name, entry.Name)) { found = entry; break; } }
                if (found is null) throw new ArgumentException("Attachment name was not found.", nameof(names));
                selected[i] = found;
                Reserve(160, temporary: true); filespecs.Add((found.FileSpecification.Object, found.FileSpecification.Generation));
            }
            return selected;
        }
        internal bool Equal(string a, string b)
        {
            Work(1); if (a.Length != b.Length) return false;
            for (int at = 0; at < a.Length; at += 1024)
            { int count = Math.Min(1024, a.Length - at); Work(count); if (!a.AsSpan(at, count).SequenceEqual(b.AsSpan(at, count))) return false; }
            return true;
        }
        internal bool HasPayload(Reference reference) => payloads.ContainsKey((reference.Object, reference.Generation));
        internal void AdmitPayload(SourceAttachmentEntry entry, long decodedBytes)
        {
            Reserve(256, temporary: true);
            payloads.Add((entry.Payload.Object, entry.Payload.Generation), new PayloadFact(entry, decodedBytes));
        }
        internal void ValidatePayloads(Action<long, bool, long> production, Func<AttachmentPayloadValidation, long> validate)
        {
            foreach (var fact in payloads.Values)
            {
                Work(1); Reserve(1024, temporary: true);
                var entry = fact.Entry; long origin = entry.PayloadOrigin;
                var node = identities[(entry.Payload.Object, entry.Payload.Generation)].Node;
                var attempt = owner.budget.BeginAttachmentDecoding(entry.Payload.Object, entry.Payload.Generation, entry.EncodedBytes, origin);
                production(0, true, origin);
                node.DecodedBytes = validate(new(node, entry.Info, Produced, Work, Decoded, origin));
                void Produced(long prefix, bool final, long ignored)
                {
                    attempt.RecordProduction(prefix, final);
                    production(prefix, final, origin);
                    if (prefix > owner.budget.Limits.MaxContentBytesPerStream)
                        throw owner.budget.Limit("MaxContentBytesPerStream", origin);
                    attempt.CheckProduction(prefix, final, origin);
                }
                void Decoded(long amount)
                {
                    owner.budget.AcceptDecoded(amount, origin);
                    if (amount > owner.budget.Limits.MaxLifetimeContentBytes - owner.budget.LifetimeContentBytes)
                    { owner.budget.LifetimeContentBytes = owner.budget.Limits.MaxLifetimeContentBytes; throw owner.budget.Limit("MaxLifetimeContentBytes", origin); }
                    owner.budget.LifetimeContentBytes += amount;
                }
            }
        }
        internal async ValueTask CopyEntries(SourceAttachmentEntry[] selected)
        {
            Reserve(ArrayStorage(selected.Length, 8));
            Result.Entries = new CopiedAttachmentEntry[selected.Length];
            Result.EntryStorage = ArrayStorage(selected.Length, 8);
            for (int i = 0; i < selected.Length; i++)
            {
                Work(1);
                Reserve(128); var entry = new CopiedAttachmentEntry(); Result.Entries[i] = entry;
                Result.EntryStorage += 128;
                long start = Retained;
                long textStart = copiedText;
                entry.Info = CopyInfo(selected[i].Info);
                entry.MetadataStorage = Retained - start;
                entry.MetadataTextBytes = copiedText - textStart;
                var fileNode = Node(selected[i].FileSpecification, AttachmentImportRole.Filespec);
                entry.FileSpecification = await Clone(selected[i].FileSpecification, AttachmentImportRole.Filespec, fileNode).ConfigureAwait(false);
                entry.Payload = Node(selected[i].Payload, AttachmentImportRole.Payload);
            }
            selected = null!;
        }
        internal CopiedAttachmentImport Finish()
        {
            Reserve(ArrayStorage(nodes.Count, 8));
            Result.Nodes = new CopiedAttachmentNode[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) { Work(1); Result.Nodes[i] = nodes[i].Node; }
            ClearScratch();
            long released = sourceStorage; sourceStorage = 0;
            owner.budget.ReleaseStorage(released);
            Result.Storage = retained; Result.TextBytes = copiedText; transferred = true;
            return Result;
        }
        private void ClearScratch()
        {
            nodes?.Clear(); identities?.Clear(); payloads?.Clear(); filespecs?.Clear();
            nodes = null!; identities = null!; payloads = null!; filespecs = null!; limits = null!;
        }
        public void Dispose()
        {
            if (!transferred)
            {
                Result?.Plaintext?.Clear();
                if (Result is not null) Result.Clear();
                if (nodes is not null)
                    foreach (var workItem in nodes) { workItem.Node.Object.Value = null!; workItem.Node.Object.Stream = null; }
            }
            ClearScratch(); Result = null!;
            long source = sourceStorage; sourceStorage = 0;
            owner.budget.ReleaseStorage(source);
            if (!transferred) { long released = retained; retained = 0; releaseRetention(released); }
        }
    }
}
