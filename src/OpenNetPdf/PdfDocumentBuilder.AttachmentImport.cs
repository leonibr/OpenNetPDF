using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Atomically imports explicitly selected embedded files with a literal key prefix.</summary>
    public PdfAttachmentImportReport ImportAttachments(PdfDocument source, IReadOnlyList<string> names,
        PdfAttachmentImportOptions options, CancellationToken cancellationToken = default)
    {
        var pending = ImportAttachmentEntry(source, names, options, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous attachment import suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits source reads and validation before publishing independently owned attachments.</summary>
    public Task<PdfAttachmentImportReport> ImportAttachmentsAsync(PdfDocument source, IReadOnlyList<string> names,
        PdfAttachmentImportOptions options, CancellationToken cancellationToken = default)
        => ImportAttachmentEntry(source, names, options, cancellationToken, true).AsTask();

    private ValueTask<PdfAttachmentImportReport> ImportAttachmentEntry(PdfDocument source, IReadOnlyList<string> names,
        PdfAttachmentImportOptions settings, CancellationToken token, bool asynchronous)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(names);
        if (settings is null) throw new ArgumentNullException("options");
        string prefix = settings.NamePrefix; bool includePortfolio = settings.IncludePortfolio;
        source.EnterImport();
        return ImportAttachmentCore(source, names, prefix, includePortfolio, token, asynchronous,
            sourceAlreadyEntered: true, preserveOpaquePayload: false);
    }

    internal async ValueTask<(CopiedPdfObject FileSpecification, CopiedPdfObject Payload)> ImportSanitizationFileAttachment(
        PdfDocument source, string name, CancellationToken token, bool asynchronous)
    {
        await ImportAttachmentCore(source, [name], "", false, token, asynchronous,
            sourceAlreadyEntered: false, preserveOpaquePayload: true).ConfigureAwait(false);
        for (var attachment = attachments; attachment is not null; attachment = attachment.Next)
        {
            if (!string.Equals(attachment.Name, name, StringComparison.Ordinal)) continue;
            if (attachment.Native is not { Kind: CopiedPdfKind.Reference, Target: { } fileSpecification }
                || attachment.NativePayload is not { Object: { } payload })
                throw new InvalidOperationException("The sanitizer attachment import did not retain its native closure.");
            return (fileSpecification, payload);
        }
        throw new InvalidOperationException("The sanitizer attachment import did not publish the admitted name.");
    }

    private async ValueTask<PdfAttachmentImportReport> ImportAttachmentCore(PdfDocument source, IReadOnlyList<string> requested,
        string prefix, bool includePortfolio, CancellationToken token, bool asynchronous,
        bool sourceAlreadyEntered, bool preserveOpaquePayload)
    {
        string operation = asynchronous ? "ImportAttachmentsAsync" : "ImportAttachments";
        long started = Stopwatch.GetTimestamp(), reserved = 0, work = 0, retained = 0;
        var deadline = options.Deadline < source.ImportDeadline ? options.Deadline : source.ImportDeadline;
        if (deadline > TimeSpan.FromSeconds(30)) deadline = TimeSpan.FromSeconds(30);
        bool held = false;
        ImportOperationBudget? aggregate = null;
        AttachmentResourceLimits? limits = null;
        CopiedAttachmentImport? captured = null;
        AttachmentDefinition? staged = null, stagedTail = null;
        PortfolioDefinition? stagedPortfolio = null;
        string[]? selection = null;
        AttachmentDefinition[]? publication = null;
        PdfAttachmentNameRemap[]? mappings = null;
        PdfAttachmentImportReport? report = null;
        PatternOperation? op = null;
        long actualPrefix = 0, importedDecoded = 0;
        long newPortfolioRetention = 0;
        try
        {
            EnterOperation(operation, AuthorizationAccess.ImportAttachments); held = true; ThrowIfDisposed(); Check();
            source.PreflightImportEntry(token, started, deadline, operation, liveStorage, PreflightStorage, inspectPageContent: false);
            aggregate = new(operation, token, started, deadline, PreflightStorage, GenericDecoded);
            source.AttachImportBudget(aggregate, liveStorage, MirrorWork); importOperation = aggregate;
            Reserve(2048); limits = source.EffectiveImportAttachmentLimits(AttachmentResourceLimits.From(options));
            source.SetImportAttachmentLimits(limits); source.CheckImportSource(token, deadline, operation);
            op = PatternOperation.Borrow(this, operation, Charge, Reserve, Release, Check);
            op.AttachmentTextCeiling = limits.MaxAttachmentTextBytes;
            AttachmentUnicodeBytes(prefix, op, "options", true, true);
            if (includePortfolio && portfolio is not null) throw new ArgumentException("Destination already has a portfolio.", "options");
            int count = requested.Count;
            if (count < 0 || count > limits.MaxAttachments || count > Array.MaxLength) throw Limit("MaxAttachments");
            var pendingAuthorization = count == 0 && !includePortfolio ? retainedAuthorization : StageImportAuthorization(source.ImportAuthorizationInfo, Reserve);
            var authorizationChanged = !ReferenceEquals(pendingAuthorization, retainedAuthorization);
            RequireCapacity(limits.MaxAttachments, checked((long)attachmentCount + count), "MaxAttachments", operation);
            Reserve(ImportArrayStorage(count, IntPtr.Size) * 2 + 128);
            selection = new string[count]; mappings = new PdfAttachmentNameRemap[count];
            for (int i = 0; i < count; i++)
            {
                Charge(1); string name = requested[i] ?? throw new ArgumentException("Null attachment name.", "names");
                op.AdmitAttachmentText(AttachmentUnicodeBytes(name, op, "names", false, false));
                for (int j = 0; j < i; j++) if (CompareAttachmentNames(name, selection[j], Charge) == 0)
                    throw new ArgumentException("Duplicate attachment selection.", "names");
                selection[i] = OwnImportText(name);
                long length = (long)prefix.Length + name.Length;
                if (length > int.MaxValue) throw Limit("MaxAttachmentTextBytes");
                Reserve(128 + 2 * length); Charge(1);
                string destination = string.Create((int)length, (Prefix: prefix, Name: name, Charge: (Action<long>)Charge),
                    static (span, state) =>
                    {
                        int at = 0;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            string part = pass == 0 ? state.Prefix : state.Name;
                            for (int p = 0; p < part.Length; p += 1024)
                            { int n = Math.Min(1024, part.Length - p); state.Charge(n); part.AsSpan(p, n).CopyTo(span[at..]); at += n; }
                        }
                    });
                op.AdmitAttachmentText(AttachmentUnicodeBytes(destination, op, "options", true, true));
                if (FindPortfolioAttachment(destination, Charge) is not null) throw new ArgumentException("Attachment key collision.", "names");
                Reserve(128); mappings[i] = new(selection[i], destination);
            }
            captured = await source.ProjectAttachmentImport(selection, includePortfolio, asynchronous, Retain,
                ReleaseRetention, Charge, Check, Production, op.AdmitAttachmentText, ValidatePayload).ConfigureAwait(false);
            if (captured.Entries.Length != count) throw new InvalidOperationException("Attachment import selection mismatch.");
            long nextText = attachmentTextBytes, definitionStorage = 0, metadataTransferred = 0;
            for (int i = 0; i < count; i++)
            {
                Charge(1); var entry = captured.Entries[i]; var info = entry.Info;
                Reserve(512); definitionStorage += 512;
                var item = new AttachmentDefinition
                {
                    Name = mappings[i].DestinationName, FileName = info.DisplayName,
                    FallbackFileName = info.DisplayName, Description = info.Description, MediaType = info.MediaType,
                    CreationDate = info.CreationDate, ModificationDate = info.ModificationDate,
                    Length = entry.Payload.DecodedBytes, Storage = 512 + entry.MetadataStorage,
                    Native = entry.FileSpecification, NativePayload = entry.Payload, NativeInfo = info
                };
                long nameStorage = checked(128L + 2L * item.Name.Length);
                item.Storage += nameStorage; definitionStorage += nameStorage;
                metadataTransferred += entry.MetadataStorage;
                item.TextBytes = checked(entry.MetadataTextBytes + AttachmentUnicodeBytes(item.Name, op, "options", true, true));
                nextText = checked(nextText + item.TextBytes);
                if (stagedTail is null) staged = item; else stagedTail.Next = item;
                stagedTail = item;
            }
            RequireCapacity(limits.MaxAttachmentTextBytes, nextText + (portfolio?.TextBytes ?? 0), "MaxAttachmentTextBytes", operation);
            var totals = AttachmentTotals(null, staged, Charge);
            RequireCapacity(limits.MaxAttachmentAggregateEncodedBytes, totals.Encoded, "MaxAttachmentAggregateEncodedBytes", operation);
            RequireCapacity(limits.MaxAttachmentAggregateBytes, totals.Decoded, "MaxAttachmentAggregateBytes", operation);
            if (includePortfolio)
            {
                if (captured.Portfolio is null) throw new ArgumentException("The source has no portfolio.", "options");
                Reserve(256 + ImportArrayStorage(captured.Portfolio.Items.Count, IntPtr.Size));
                var items = new PdfPortfolioItem[captured.Portfolio.Items.Count];
                for (int i = 0; i < items.Length; i++)
                {
                    Charge(1); var old = captured.Portfolio.Items[i];
                    int index = ImportNameIndex(old.AttachmentName);
                    Reserve(256 + ImportArrayStorage(old.Values.Count, IntPtr.Size));
                    var values = new PdfPortfolioItemValue[old.Values.Count];
                    for (int v = 0; v < values.Length; v++) { Charge(1); values[v] = old.Values[v]; }
                    items[i] = new(mappings[index].DestinationName, values, true);
                }
                string? initial = captured.Portfolio.InitialAttachmentName is { } name ? mappings[ImportNameIndex(name)].DestinationName : null;
                if (initial is null) RefuseActivatedInitial(captured.Collection, mappings, op);
                Reserve(ImportArrayStorage(captured.Portfolio.Fields.Count, IntPtr.Size) + ImportArrayStorage(captured.Portfolio.Sort.Count, IntPtr.Size));
                var fields = new PdfPortfolioField[captured.Portfolio.Fields.Count];
                var sorts = new PdfPortfolioSort[captured.Portfolio.Sort.Count];
                for (int i = 0; i < fields.Length; i++) { Charge(1); fields[i] = captured.Portfolio.Fields[i]; }
                for (int i = 0; i < sorts.Length; i++) { Charge(1); sorts[i] = captured.Portfolio.Sort[i]; }
                var projection = new PdfPortfolio(captured.Portfolio.View, initial, fields, sorts, items, true);
                stagedPortfolio = CreatePortfolioCandidate(projection, op, added: staged, countSharedNativeValues: true);
                stagedPortfolio.NativeStorage = captured.CollectionStorage;
                stagedPortfolio.NativeDepth = captured.MaxDirectDepth;
                stagedPortfolio.Storage += captured.CollectionStorage;
                stagedPortfolio.Native = RemapImportedCollection(captured.Collection, initial, op, out long remapStorage, out var remapOwner);
                if (remapStorage != 0)
                {
                    bool transferred = false;
                    foreach (var node in captured.Nodes)
                    { Charge(1); if (ReferenceEquals(node.Object, remapOwner)) { node.Storage += remapStorage; transferred = true; break; } }
                    if (!transferred) { stagedPortfolio.Storage += remapStorage; stagedPortfolio.NativeStorage += remapStorage; }
                    else { captured.Storage += remapStorage; retained += remapStorage; }
                }
                RequireCapacity(limits.MaxPortfolioFields, stagedPortfolio.Fields.Length, "MaxPortfolioFields", operation);
                RequireCapacity(limits.MaxPortfolioValues, stagedPortfolio.Values, "MaxPortfolioValues", operation);
                RequireCapacity(limits.MaxAttachmentTextBytes, nextText + stagedPortfolio.TextBytes, "MaxAttachmentTextBytes", operation);
                newPortfolioRetention = stagedPortfolio.Storage - captured.CollectionStorage;
            }
            int frameCapacity = Math.Max(AttachmentNativeFrameCapacity(Charge), checked(captured.MaxDirectDepth + 1));
            long frameStorage = ImportArrayStorage(frameCapacity, System.Runtime.CompilerServices.Unsafe.SizeOf<CopiedEmitFrame>());
            Reserve(frameStorage); Charge(frameCapacity);
            CopiedEmitFrame[]? nativeFrames = new CopiedEmitFrame[frameCapacity];
            try { MarkNativeAttachments(Charge, nativeFrames, collection: (stagedPortfolio ?? portfolio)?.Native, added: staged, additional: captured); }
            finally { Array.Clear(nativeFrames); nativeFrames = null; Release(frameStorage); }
            long nativeObjects = 0, authoredObjects = 0;
            foreach (var node in captured.Nodes) { Charge(1); if (node.Reachable) nativeObjects++; }
            for (var batch = attachmentImports; batch is not null; batch = batch.Next)
                foreach (var node in batch.Nodes) { Charge(1); if (node.Reachable) nativeObjects++; }
            for (var item = attachments; item is not null; item = item.Next) { Charge(1); if (item.Native is null) authoredObjects += 2; }
            RequireCapacity(options.MaxIndirectObjects, checked(2L + pageCount + contentPageCount + usedFontObjectCount
                + usedImageObjectCount + copiedObjectCount + ScaleObjectCount + nativeObjects + authoredObjects
                + (attachmentCount + count == 0 ? 0 : 1) + ((stagedPortfolio ?? portfolio) is { } p && p.Native?.Kind != CopiedPdfKind.Reference ? 1 : 0)),
                "MaxIndirectObjects", operation);
            Reserve(ImportArrayStorage(attachmentCount + count, IntPtr.Size));
            publication = new AttachmentDefinition[attachmentCount + count]; int outputAt = 0;
            for (var item = attachments; item is not null; item = item.Next) { Charge(1); publication[outputAt++] = item; }
            for (var item = staged; item is not null; item = item.Next)
            {
                int at = outputAt;
                while (at > 0 && CompareAttachmentNames(publication[at - 1].Name, item.Name, Charge) > 0)
                { Charge(1); publication[at] = publication[at - 1]; at--; }
                publication[at] = item; outputAt++;
            }
            Charge(publication.Length);
            Reserve(128); report = new(mappings, includePortfolio);
            long projectionStorage = captured.PortfolioStorage + captured.EntryStorage;
            retained = checked(retained + definitionStorage + newPortfolioRetention + (authorizationChanged ? 256 : 0));
            Check(); op.Commit();
            // No throwing operation follows publication.
            for (int i = 0; i < publication.Length; i++) publication[i].Next = i + 1 < publication.Length ? publication[i + 1] : null;
            attachments = publication.Length == 0 ? null : publication[0];
            attachmentCount += count; attachmentBytes = totals.Decoded; attachmentTextBytes = nextText;
            if (stagedPortfolio is not null) { portfolio = stagedPortfolio; stagedPortfolio = null; }
            captured.Next = attachmentImports; attachmentImports = captured;
            // Source semantic projection is not a second retained portfolio owner.
            captured.Portfolio = null; captured.PortfolioStorage = captured.EntryStorage = 0;
            captured.Entries = []; captured.Storage -= projectionStorage + metadataTransferred + captured.CollectionStorage;
            captured.Collection = null; captured.CollectionStorage = 0;
            // Prefix/name/report and staging allocations remain caller-owned or transient.
            reserved -= retained;
            if (authorizationChanged)
            {
                if (retainedAuthorization is not null) { liveStorage -= 256; aggregate.ChangeStorage(-256); }
                retainedAuthorization = pendingAuthorization;
            }
            captured = null; staged = stagedTail = null;
            liveStorage -= projectionStorage; aggregate.ChangeStorage(-projectionStorage);
            return report;
        }
        finally
        {
            captured?.Plaintext?.Clear(); captured?.Clear(); captured = null;
            DropPortfolioCandidate(stagedPortfolio); stagedPortfolio = null;
            staged = stagedTail = null; publication = null; selection = null; mappings = null; report = null;
            op?.Dispose(); op = null;
            if (held) { liveStorage -= reserved; aggregate?.ChangeStorage(-reserved); importOperation = null; }
            source.DetachImportBudget(); aggregate = null; limits = null;
            if (held) ExitOperation();
            if (sourceAlreadyEntered) source.ExitImport();
        }

        int ImportNameIndex(string name)
        { for (int i = 0; i < selection!.Length; i++) if (CompareAttachmentNames(selection[i], name, Charge) == 0) return i; throw new ArgumentException("Portfolio member was not selected.", "options"); }
        string OwnImportText(string value)
        {
            Reserve(checked(128L + 2L * value.Length));
            return string.Create(value.Length, (Value: value, Charge: (Action<long>)Charge), static (span, state) =>
            { for (int i = 0; i < span.Length; i += 1024) { int n = Math.Min(1024, span.Length - i); state.Charge(n); state.Value.AsSpan(i, n).CopyTo(span[i..]); } });
        }
        void Check() { token.ThrowIfCancellationRequested(); if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline"); }
        PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
        void PreflightStorage(long amount) { if (amount > options.MaxAccountedStorageBytes - liveStorage) throw Limit("MaxAccountedStorageBytes"); }
        void Reserve(long amount) { Check(); PreflightStorage(amount); aggregate!.PreflightStorage(amount); aggregate.ChangeStorage(amount); liveStorage += amount; reserved += amount; }
        void Release(long amount) { liveStorage -= amount; reserved -= amount; aggregate!.ChangeStorage(-amount); }
        void Retain(long amount) { Reserve(amount); retained += amount; }
        void ReleaseRetention(long amount) { Release(amount); retained -= amount; }
        void PreflightWork(long amount)
        { if (amount > options.MaxWorkPerOperation - work) throw Limit("MaxWorkPerOperation"); if (amount > options.MaxLifetimeWork - lifetimeWork) throw Limit("MaxLifetimeWork"); }
        void MirrorWork(long amount, bool commit)
        { if (commit) { work += amount; lifetimeWork += amount; } else { Check(); PreflightWork(amount); } }
        void Charge(long amount)
        { while (amount > 0) { long n = Math.Min(1024, amount); Check(); PreflightWork(n); aggregate!.PreflightWork(n); work += n; lifetimeWork += n; aggregate.CommitWork(n); amount -= n; } }
        void Production(long prefix, bool final, long origin)
        {
            if (prefix == 0 && final) { actualPrefix = 0; return; }
            if (final && prefix > actualPrefix)
            {
                long amount = prefix - actualPrefix; actualPrefix = prefix;
                lifetimeAttachmentOverflow |= amount > long.MaxValue - lifetimeAttachmentDecodedBytes;
                lifetimeAttachmentDecodedBytes = amount > long.MaxValue - lifetimeAttachmentDecodedBytes ? long.MaxValue : lifetimeAttachmentDecodedBytes + amount;
                importedDecoded = amount > long.MaxValue - importedDecoded ? long.MaxValue : importedDecoded + amount;
            }
            if (lifetimeAttachmentOverflow || lifetimeAttachmentDecodedBytes > limits!.MaxLifetimeAttachmentDecodedBytes) throw Limit("MaxLifetimeAttachmentDecodedBytes");
            if (final && prefix > limits!.MaxAttachmentDecodedBytes) throw Limit("MaxAttachmentDecodedBytes");
            if (importedDecoded > limits!.MaxAttachmentAggregateBytes - attachmentBytes) throw Limit("MaxAttachmentAggregateBytes");
            Check();
        }
        void GenericDecoded(long amount, long? offset)
        {
            if (amount > options.MaxLifetimeContentBytes - lifetimeContentBytes)
            { lifetimeContentBytes = options.MaxLifetimeContentBytes; throw Limit("MaxLifetimeContentBytes"); }
            lifetimeContentBytes += amount;
            Check();
        }
        long ValidatePayload(AttachmentPayloadValidation validation)
            => preserveOpaquePayload ? 0
                : ValidateImportedAttachmentPayload(validation, token, started, deadline, operation, Reserve, Release);
    }
}
