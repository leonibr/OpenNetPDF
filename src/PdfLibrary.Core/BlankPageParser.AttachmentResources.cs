namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class SourceAttachmentEntry
    {
        internal string Name = null!;
        internal byte[] RawNameBytes = [];
        internal Reference FileSpecification = null!;
        internal Dictionary Dictionary = null!;
        internal Reference Payload = null!;
        internal Dictionary PayloadDictionary = null!;
        internal long PayloadOrigin, EncodedBytes;
        internal PdfAttachmentInfo Info = null!;
        internal void Clear()
        {
            Name = null!; RawNameBytes = []; FileSpecification = Payload = null!;
            Dictionary = PayloadDictionary = null!; Info = null!;
        }
    }

    private sealed class SourceAttachmentInventory : IDisposable
    {
        private BlankPageParser? owner;
        private long storage, snapshotStorage;
        private PdfAttachmentInfo[] infos = [];
        internal PdfPortfolio? Portfolio;
        internal SourceAttachmentEntry[] Entries = [];
        internal readonly List<PdfRedactionSourceIdentity> SourceIdentities = new();
        private readonly HashSet<(long Object, int Generation)> sourceIdentitySet = new();
        private long sourceReferenceOccurrences;
        internal long SnapshotStorage => snapshotStorage;
        internal SourceAttachmentInventory(BlankPageParser owner, long origin)
        { owner.budget.Storage(2048, origin); this.owner = owner; storage = 2048; }
        internal void Reserve(long bytes, long origin, bool snapshot = false)
        {
            owner!.budget.Storage(bytes, origin); storage = checked(storage + bytes);
            if (snapshot) snapshotStorage = checked(snapshotStorage + bytes);
        }
        internal void AdoptSnapshot(long bytes)
        { storage = checked(storage + bytes); snapshotStorage = checked(snapshotStorage + bytes); }
        internal void PromoteSnapshot(long bytes) => snapshotStorage = checked(snapshotStorage + bytes);
        internal void SetInfos(PdfAttachmentInfo[] values) => infos = values;
        internal void Track(Reference reference, long origin)
        {
            if ((owner!.sanitizationAttachmentsSelected || owner.sanitizationAttachmentPassThrough)
                && owner.redactionOperation is IPdfSanitizationOperation sanitization)
            {
                if (sourceReferenceOccurrences >= sanitization.MaximumSanitizationReferences)
                    throw sanitization.Limit("MaxReferences");
                sanitization.Edge(1);
            }
            sourceReferenceOccurrences = checked(sourceReferenceOccurrences + 1);
            var identity = (reference.Object, reference.Generation);
            if (!sourceIdentitySet.Add(identity)) return;
            Reserve(48, origin, snapshot: true);
            SourceIdentities.Add(new(reference.Object, reference.Generation));
        }
        internal PdfSanitizationAttachmentSnapshot SanitizationSnapshot(long origin, int attachmentOwners)
        {
            var retainedTextField = owner!.sanitizationWidgetedTextFieldAfRetainedIdentity;
            if (retainedTextField is not null)
                owner.budget.Work(checked(1 + retainedTextField.Fields.Length + retainedTextField.Widgets.Length
                    + (retainedTextField.Owners?.Length ?? 1) + (retainedTextField.Appearances?.Length ?? 0)
                    + (retainedTextField.OwnerRoots?.Length ?? 0) + (retainedTextField.OwnerFileCounts?.Length ?? 0)), origin);
            long retainedBytes = retainedTextField?.Storage ?? 0;
            long bytes = checked(64L + 16L * SourceIdentities.Count + retainedBytes);
            Reserve(bytes, origin, snapshot: true);
            var identities = new PdfRedactionSourceIdentity[SourceIdentities.Count];
            for (int i = 0; i < identities.Length; i++)
            { owner!.budget.Work(1, origin); identities[i] = SourceIdentities[i]; }
            int portfolioOwners = Portfolio is null ? 0 : checked(1 + Portfolio.Items.Count);
            return new(identities, attachmentOwners, portfolioOwners, bytes,
                RetainedTextField: retainedTextField);
        }
        internal IReadOnlyList<PdfAttachmentInfo> DetachInfos()
        {
            var result = System.Array.AsReadOnly(infos);
            infos = []; Portfolio = null;
            // No entry may keep an alias of mutable caller-owned F bytes, nor
            // retain source bindings once this metadata-only result is detached.
            foreach (var entry in Entries) entry?.Clear();
            Entries = [];
            long released = snapshotStorage; snapshotStorage = 0; storage -= released;
            owner!.budget.ReleaseStorage(released);
            return result;
        }
        internal PdfPortfolio? DetachPortfolio()
        {
            var result = Portfolio; Portfolio = null; infos = [];
            foreach (var entry in Entries) entry?.Clear();
            Entries = [];
            long released = snapshotStorage; snapshotStorage = 0; storage -= released;
            owner!.budget.ReleaseStorage(released);
            return result;
        }
        public void Dispose()
        {
            var parser = owner; if (parser is null) return;
            owner = null; infos = []; Portfolio = null;
            foreach (var entry in Entries) entry?.Clear();
            Entries = []; SourceIdentities.Clear(); sourceIdentitySet.Clear();
            long released = storage; storage = snapshotStorage = 0;
            parser.budget.ReleaseStorage(released);
        }
    }

    private sealed class SourceAttachmentFile
    {
        internal Reference Reference = null!;
        internal Dictionary Dictionary = null!;
        internal SourceAttachmentPayload Payload = null!;
        internal byte[]? OriginalF;
        internal string Display = null!, Suggested = null!;
        internal string? Unicode, Description;
    }
    private sealed class SourceAttachmentPayload
    {
        internal Reference Reference = null!;
        internal Dictionary Dictionary = null!;
        internal long Origin, EncodedBytes;
        internal string? MediaType, CreationDate, ModificationDate;
        internal long? Size;
    }
    private sealed class SourceAttachmentContext
    {
        internal readonly BlankPageParser Owner;
        internal readonly SourceAttachmentInventory Inventory;
        internal readonly AttachmentResourceLimits Limits;
        internal readonly long Origin;
        internal readonly bool Asynchronous;
        internal long TextBytes, EncodedBytes;
        internal readonly List<SourceAttachmentEntry> Entries = new();
        internal readonly List<PdfAttachmentInfo> Infos = new();
        internal readonly System.Collections.Generic.Dictionary<(long, int), SourceAttachmentFile> Files = new();
        internal readonly System.Collections.Generic.Dictionary<(long, int), SourceAttachmentPayload> Payloads = new();

        internal SourceAttachmentContext(BlankPageParser owner, SourceAttachmentInventory inventory, long origin, bool asynchronous)
        {
            Owner = owner; Inventory = inventory; Origin = origin; Asynchronous = asynchronous;
            var limits = AttachmentResourceLimits.From(owner.budget.Limits, owner.budget.ImportAttachmentLimits);
            Limits = (owner.sanitizationAttachmentsSelected || owner.sanitizationAttachmentPassThrough)
                && owner.redactionOperation is IPdfSanitizationOperation sanitization
                ? limits with { MaxAttachments = Math.Min(limits.MaxAttachments, sanitization.MaximumAttachments) }
                : limits;
            inventory.Reserve(4096, origin);
        }
        internal ValueTask<Value> Resolve(Value value)
        {
            if (value is Reference reference) Inventory.Track(reference, Origin);
            return Asynchronous ? Owner.PatternResolveAsync(value) : ValueTask.FromResult(Owner.PatternResolve(value));
        }
        internal void Reserve(long bytes, bool snapshot = false) => Inventory.Reserve(bytes, Origin, snapshot);
        internal void Text(long bytes)
        {
            if (bytes > Limits.MaxAttachmentTextBytes - TextBytes)
                throw Owner.budget.Limit("MaxAttachmentTextBytes", Origin);
            TextBytes += bytes;
        }
        internal void Add<T>(List<T> values, T value, int maximum, string limit)
        {
            Owner.budget.Work(1, Origin);
            if (values.Count >= maximum) throw Owner.budget.Limit(limit, Origin);
            if (values.Count == values.Capacity)
            {
                int capacity = (int)Math.Min(maximum, Math.Max(4L, 2L * values.Capacity));
                Reserve(checked(64L + 16L * capacity)); values.Capacity = capacity;
            }
            values.Add(value);
        }
        internal void Clear() { Entries.Clear(); Infos.Clear(); Files.Clear(); Payloads.Clear(); }
    }

    private SourceAttachmentInventory ReadSourceAttachments(Dictionary catalog, long origin)
    {
        var pending = ReadSourceAttachmentsCore(catalog, origin, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous attachment admission suspended.");
        return pending.GetAwaiter().GetResult();
    }
    private ValueTask<SourceAttachmentInventory> ReadSourceAttachmentsAsync(Dictionary catalog, long origin)
        => ReadSourceAttachmentsCore(catalog, origin, true);

    private async ValueTask<SourceAttachmentInventory> ReadSourceAttachmentsCore(Dictionary catalog, long origin, bool asynchronous)
    {
        SourceAttachmentInventory? inventory = new(this, origin);
        SourceAttachmentContext? context = null;
        int associatedFileOwners = 0;
        bool exactPageAfNameTree = false;
        try
        {
            context = new(this, inventory, origin, asynchronous);
            await AttachmentReject(context, catalog, "AFRelationship").ConfigureAwait(false);
            if (await AttachmentOptional(context, catalog, "Names").ConfigureAwait(false) is { } namesValue)
            {
                if (namesValue is not Dictionary names) throw AttachmentMalformed(origin);
                if (sanitizationAttachmentsSelected || sanitizationAttachmentPassThrough)
                    foreach (var entry in names.Items)
                    {
                        budget.Work(1, origin);
                        if (!Matches(entry.Key, "EmbeddedFiles") && await context.Resolve(entry.Value).ConfigureAwait(false) is not Null)
                            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                    }
                if (TryGet(names, "EmbeddedFiles", out var tree) && await context.Resolve(tree).ConfigureAwait(false) is not Null)
                {
                    if (sanitizationNonLeafPageAfOwnerOccurrences != 0)
                    {
                        var expectedPageAfFiles = sanitizationPageAfOwnerOccurrences;
                        if (expectedPageAfFiles is < 1 or > 2 || names.Items.Count != 1
                            || await context.Resolve(tree).ConfigureAwait(false) is not Dictionary pageAfLeaf
                            || pageAfLeaf.Items.Count != 1 || !TryGet(pageAfLeaf, "Names", out var pageAfLeafNamesValue)
                            || await context.Resolve(pageAfLeafNamesValue).ConfigureAwait(false) is not Array pageAfNames
                            || pageAfNames.Items.Count != 2 * expectedPageAfFiles)
                            throw AttachmentUnsupported(origin);
                        foreach (var item in names.Items)
                        {
                            budget.Work(1, origin);
                            if (!Matches(item.Key, "EmbeddedFiles")) throw AttachmentUnsupported(origin);
                        }
                        foreach (var item in pageAfLeaf.Items)
                        {
                            budget.Work(1, origin);
                            if (!Matches(item.Key, "Names")) throw AttachmentUnsupported(origin);
                        }
                        exactPageAfNameTree = true;
                    }
                    if (sanitizationAttachmentPassThrough)
                    {
                        if (!TryGet(catalog, "Names", out _) || names.Items.Count != 1
                            || sanitizationFileAttachmentAnnotations is not { Count: > 0 and <= 2 } passThroughAnnotations
                            || passThroughAnnotations.Count == 2 && (!sanitizationMetadataSelected || sanitizationActionsSelected)
                            || tree is not Reference
                            || await context.Resolve(tree).ConfigureAwait(false) is not Dictionary leaf
                            || leaf.Items.Count != 1 || !TryGet(leaf, "Names", out var leafNamesValue)
                            || await context.Resolve(leafNamesValue).ConfigureAwait(false) is not Array leafNames
                            || leafNames.Items.Count != 2 * passThroughAnnotations.Count)
                            throw AttachmentUnsupported(origin);
                        foreach (var entry in leaf.Items)
                        {
                            budget.Work(1, origin);
                            if (!Matches(entry.Key, "Names")) throw AttachmentUnsupported(origin);
                        }
                    }
                    RequireEdition(4, origin);
                    await ReadAttachmentTree(context, tree).ConfigureAwait(false);
                }
            }
            if (sanitizationAttachmentPassThrough
                && ((TryGet(catalog, "Collection", out var collection) && collection is not Null)
                    || (TryGet(catalog, "AF", out var catalogAf) && catalogAf is not Null)))
                throw AttachmentUnsupported(origin);
            var associatedFiles = await AttachmentOptional(context, catalog, "AF").ConfigureAwait(false);
            if (associatedFiles is not null)
            {
                if (!sanitizationAttachmentsSelected || associatedFiles is not Array af)
                    throw AttachmentUnsupported(origin);
                foreach (var item in af.Items)
                {
                    budget.Work(1, origin);
                    if (item is not Reference fileSpecification) throw AttachmentUnsupported(origin);
                    if (await context.Resolve(fileSpecification).ConfigureAwait(false) is not Dictionary)
                        throw AttachmentUnsupported(origin);
                    if (!context.Files.ContainsKey((fileSpecification.Object, fileSpecification.Generation)))
                        throw AttachmentUnsupported(origin);
                    associatedFileOwners = checked(associatedFileOwners + 1);
                }
            }
            if (sanitizationAttachmentsSelected || sanitizationAttachmentPassThrough)
            {
                if (sanitizationPageAfArrayReferences is { } pageArrays)
                    foreach (var arrayReference in pageArrays) inventory.Track(arrayReference, origin);
                if (sanitizationPageAfFileReferences is { } pageFiles)
                    foreach (var fileReference in pageFiles)
                    {
                        if (!context.Files.ContainsKey((fileReference.Object, fileReference.Generation)))
                            throw AttachmentUnsupported(origin);
                        if (await context.Resolve(fileReference).ConfigureAwait(false) is not Dictionary)
                            throw AttachmentUnsupported(origin);
                    }
                associatedFileOwners = checked(associatedFileOwners + sanitizationPageAfOwnerOccurrences);
                if (sanitizationFileAttachmentFiles is { } annotationFiles)
                    foreach (var fileReference in annotationFiles)
                    {
                        if (!context.Files.ContainsKey((fileReference.Object, fileReference.Generation)))
                            throw AttachmentUnsupported(origin);
                        if (await context.Resolve(fileReference).ConfigureAwait(false) is not Dictionary)
                            throw AttachmentUnsupported(origin);
                        inventory.Track(fileReference, origin);
                    }
                if (sanitizationFileAttachmentAnnotations is { } attachmentAnnotations)
                {
                    foreach (var annotationReference in attachmentAnnotations) inventory.Track(annotationReference, origin);
                    associatedFileOwners = checked(associatedFileOwners + sanitizationFileAttachmentOwnerOccurrences);
                }
            }
            inventory.Portfolio = await ReadSourcePortfolio(context, catalog).ConfigureAwait(false);
            if (sanitizationWidgetedTextFieldAfOwnerOccurrences != 0)
            {
                if (!sanitizationAttachmentsSelected || sanitizationWidgetedTextFieldAfOwnerOccurrences != 1
                    || sanitizationWidgetedTextFieldAfFileReferences is not { Length: >= 1 } fieldFiles
                    || fieldFiles.Length > budget.Limits.MaxAttachments
                    || associatedFileOwners != 0 || sanitizationPageAfOwnerOccurrences != 0
                    || sanitizationFileAttachmentOwnerOccurrences != 0
                    || context.Entries.Count != fieldFiles.Length || context.Infos.Count != fieldFiles.Length || inventory.Portfolio is not null
                    || (TryGet(catalog, "Collection", out var fieldAfCollection) && fieldAfCollection is not Null))
                    throw AttachmentUnsupported(origin);
                for (int fileIndex = 0; fileIndex < fieldFiles.Length; fileIndex++)
                {
                    var fieldFile = fieldFiles[fileIndex];
                    int aliases = 0;
                    foreach (var entry in context.Entries)
                    {
                        budget.Work(1, origin);
                        if (entry.FileSpecification == fieldFile) aliases = checked(aliases + 1);
                    }
                    if (aliases != 1 || !context.Files.ContainsKey((fieldFile.Object, fieldFile.Generation))
                        || await context.Resolve(fieldFile).ConfigureAwait(false) is not Dictionary)
                        throw AttachmentUnsupported(origin);
                    var capturedFile = context.Files[(fieldFile.Object, fieldFile.Generation)];
                    for (int previous = 0; previous < fileIndex; previous++)
                    {
                        budget.Work(1, origin);
                        if (fieldFiles[previous] == fieldFile) throw AttachmentUnsupported(origin);
                        var previousFile = context.Files[(fieldFiles[previous].Object, fieldFiles[previous].Generation)];
                        if (previousFile.Payload.Reference == capturedFile.Payload.Reference)
                            throw AttachmentUnsupported(origin);
                    }
                    inventory.Track(fieldFile, origin);
                }
                associatedFileOwners = checked(associatedFileOwners + fieldFiles.Length);
            }
            if (sanitizationNonLeafPageAfOwnerOccurrences != 0)
            {
                var expectedPageAfFiles = sanitizationPageAfOwnerOccurrences;
                if (sanitizationNonLeafPageAfOwnerOccurrences != 1 || sanitizationPageAfOwnerSlots != 1
                    || expectedPageAfFiles is < 1 or > 2 || sanitizationFileAttachmentOwnerOccurrences != 0
                    || !exactPageAfNameTree || context.Entries.Count != expectedPageAfFiles || context.Infos.Count != expectedPageAfFiles
                    || sanitizationPageAfFileReferences is not { } pageAfFiles || pageAfFiles.Count != expectedPageAfFiles
                    || associatedFileOwners != expectedPageAfFiles
                    || inventory.Portfolio is not null
                    || (TryGet(catalog, "Collection", out var pageAfCollection) && pageAfCollection is not Null)
                    || (TryGet(catalog, "AF", out var pageAfCatalog) && pageAfCatalog is not Null))
                    throw AttachmentUnsupported(origin);
                for (var pageFileIndex = 0; pageFileIndex < pageAfFiles.Count; pageFileIndex++)
                {
                    budget.Work(1, origin);
                    var aliasCount = 0;
                    for (var entryIndex = 0; entryIndex < context.Entries.Count; entryIndex++)
                    {
                        budget.Work(1, origin);
                        if (pageAfFiles[pageFileIndex] == context.Entries[entryIndex].FileSpecification)
                            aliasCount = checked(aliasCount + 1);
                    }
                    if (aliasCount != 1) throw AttachmentUnsupported(origin);
                }
            }
            if (sanitizationAttachmentPassThrough)
            {
                var annotationFiles = sanitizationFileAttachmentFiles;
                var annotations = sanitizationFileAttachmentAnnotations;
                if (annotations is { Count: > 0 })
                {
                    if (annotations.Count is < 1 or > 2 || sanitizationFileAttachmentOwnerOccurrences != annotations.Count
                        || annotations.Count == 2 && (!sanitizationMetadataSelected || sanitizationActionsSelected)
                        || sanitizationNonemptyAnnotationArrayOccurrences != 1 || annotationFiles is null
                        || annotationFiles.Count != annotations.Count
                        || context.Entries.Count != annotations.Count || context.Infos.Count != annotations.Count
                        || TryGet(catalog, "Names", out _) == false)
                        throw AttachmentUnsupported(origin);
                    context.Reserve(checked(64L + 128L * annotations.Count), true);
                    var retained = new PdfSanitizationFileAttachmentPassThrough[annotations.Count];
                    for (var annotationIndex = 0; annotationIndex < annotations.Count; annotationIndex++)
                    {
                        var annotation = annotations[annotationIndex];
                        var fileReference = annotationFiles[annotationIndex];
                        for (var previous = 0; previous < annotationIndex; previous++)
                        {
                            budget.Work(1, origin);
                            if (annotations[previous] == annotation || annotationFiles[previous] == fileReference)
                                throw AttachmentUnsupported(origin);
                        }

                        SourceAttachmentEntry? matchingEntry = null;
                        int matchingEntries = 0;
                        foreach (var entry in context.Entries)
                        {
                            budget.Work(1, origin);
                            if (entry.FileSpecification != fileReference) continue;
                            matchingEntry = entry;
                            matchingEntries++;
                        }
                        if (matchingEntries != 1 || matchingEntry is null)
                            throw AttachmentUnsupported(origin);

                        var file = matchingEntry.FileSpecification;
                        var payload = matchingEntry.Payload;
                        if (matchingEntry.PayloadDictionary is null || matchingEntry.PayloadDictionary.Items.Count == 0
                            || !TryGet(matchingEntry.Dictionary, "EF", out var rawEf)
                            || await context.Resolve(rawEf).ConfigureAwait(false) is not Dictionary ef
                            || !TryGet(ef, "F", out var rawF) || rawF is not Reference fReference
                            || fReference != payload)
                            throw AttachmentUnsupported(origin);
                        foreach (var alias in ef.Items)
                        {
                            budget.Work(1, origin);
                            if (Matches(alias.Key, "F")) continue;
                            if (!Matches(alias.Key, "UF") || alias.Value is not Reference unicodeReference
                                || unicodeReference != payload)
                                throw AttachmentUnsupported(origin);
                        }
                        retained[annotationIndex] = new(matchingEntry.Name,
                            new(file.Object, file.Generation), new(payload.Object, payload.Generation),
                            new(annotation.Object, annotation.Generation));
                    }
                    sanitizationAttachments = inventory.SanitizationSnapshot(origin, 0) with { PassThroughAttachments = retained };
                }
                else if (TryGet(catalog, "Names", out var namesRaw) && await context.Resolve(namesRaw).ConfigureAwait(false) is not Null)
                    throw AttachmentUnsupported(origin);
            }
            if (sanitizationAttachmentsSelected && redactionOperation is IPdfSanitizationOperation)
            {
                if (sanitizationWidgetedChoiceAppearanceReferences is { } choiceAppearances)
                    foreach (var choiceAppearance in choiceAppearances)
                    foreach (var identity in inventory.SourceIdentities)
                    {
                        budget.Work(1, origin);
                        if (identity.Object == choiceAppearance.Object
                            && identity.Generation == choiceAppearance.Generation)
                            throw AttachmentUnsupported(origin);
                    }
                sanitizationAttachments = inventory.SanitizationSnapshot(origin,
                    checked(context.Entries.Count + associatedFileOwners));
            }
            context.Reserve(checked(128L + 16L * context.Entries.Count));
            inventory.Entries = new SourceAttachmentEntry[context.Entries.Count];
            for (int i = 0; i < inventory.Entries.Length; i++)
            { budget.Work(1, origin); inventory.Entries[i] = context.Entries[i]; }
            context.Reserve(checked(256L + 16L * context.Infos.Count), true);
            var infos = new PdfAttachmentInfo[context.Infos.Count];
            for (int i = 0; i < infos.Length; i++)
            { budget.Work(1, origin); infos[i] = context.Infos[i]; }
            inventory.SetInfos(infos);
            budget.Check(origin);
            var result = inventory; inventory = null;
            return result;
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-023" or "PDF-050") && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated = new PdfException(error.Code, budget.OperationName, featureId: "PDF-023", sourceOffset: error.SourceOffset ?? origin);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            throw translated;
        }
        finally
        {
            context?.Clear(); context = null; catalog = null!;
            inventory?.Dispose(); inventory = null;
        }
    }

    private PdfException AttachmentMalformed(long origin)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
    private PdfException AttachmentUnsupported(long origin)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
    private async ValueTask<Value?> AttachmentOptional(SourceAttachmentContext context, Dictionary dictionary, string key)
    {
        if (!TryGet(dictionary, key, out var raw)) return null;
        var value = await context.Resolve(raw).ConfigureAwait(false);
        return value is Null ? null : value;
    }
    private async ValueTask AttachmentReject(SourceAttachmentContext context, Dictionary dictionary, params string[] keys)
    {
        foreach (string key in keys)
            if (await AttachmentOptional(context, dictionary, key).ConfigureAwait(false) is not null)
                throw AttachmentUnsupported(context.Origin);
    }
}
