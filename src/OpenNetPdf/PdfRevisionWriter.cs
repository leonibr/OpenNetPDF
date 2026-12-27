using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace OpenNetPdf;

public static partial class PdfRevisionWriter
{
    private sealed class SourceGuard { internal int Active; }
    private static readonly ConditionalWeakTable<Stream, SourceGuard> guards = new();

    public static PdfRevisionSaveReport Save(Stream source, Stream destination, PdfRevisionChanges changes,
        PdfOpenOptions? sourceOptions = null, PdfRevisionSaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        var arguments = Arguments(source, destination, changes, sourceOptions, options);
        var pending = Execute(source, destination, changes, arguments.Source, arguments.Save, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous revision operation suspended.");
        return pending.GetAwaiter().GetResult().Save!;
    }

    public static async Task<PdfRevisionSaveReport> SaveAsync(Stream source, Stream destination, PdfRevisionChanges changes,
        PdfOpenOptions? sourceOptions = null, PdfRevisionSaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        var arguments = Arguments(source, destination, changes, sourceOptions, options);
        var result = await Execute(source, destination, changes, arguments.Source, arguments.Save, true, cancellationToken).ConfigureAwait(false);
        return result.Save!;
    }

    public static PdfRevisionSignatureImpactReport InspectSignatureImpact(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limits = ReaderBudget.CopyOptions(options ?? new());
        var pending = Execute(source, null, null, limits, null, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous inspection suspended.");
        return pending.GetAwaiter().GetResult().Impact!;
    }

    public static async Task<PdfRevisionSignatureImpactReport> InspectSignatureImpactAsync(Stream source,
        PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limits = ReaderBudget.CopyOptions(options ?? new());
        var result = await Execute(source, null, null, limits, null, true, cancellationToken).ConfigureAwait(false);
        return result.Impact!;
    }

    internal static async ValueTask<PdfSignatureInventory> InspectSignatureInventory(Stream source, PdfOpenOptions? sourceOptions,
        PdfSignatureInspectionOptions? options, bool asynchronous, CancellationToken token, IPdfSignatureIntegrityConsumer? consumer = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var inspection = PdfSignatureInspectionOptions.Snapshot(options);
        var raw = sourceOptions ?? new();
        var limits = ReaderBudget.CopyOptions(raw, inspection.Deadline);
        if (asynchronous ? limits.AsyncScratchFactory is null : limits.ScratchFactory is null)
            throw new ArgumentException("Signature inspection requires the matching explicit scratch factory.", nameof(sourceOptions));
        string operation = consumer is null ? asynchronous ? "InspectAsync" : "Inspect" : asynchronous ? "VerifyAsync" : "Verify";
        using var opening = PdfSecurityOpening.Create(raw, limits, token, operation);
        var result = await Execute(source, null, null, limits, null, asynchronous, token, inspection, opening, consumer).ConfigureAwait(false);
        return result.Inventory!;
    }

    private static (PdfOpenOptions Source, PdfRevisionSaveOptions Save) Arguments(Stream source, Stream destination,
        PdfRevisionChanges changes, PdfOpenOptions? sourceOptions, PdfRevisionSaveOptions? options)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(destination); ArgumentNullException.ThrowIfNull(changes);
        if (ReferenceEquals(source, destination)) throw new ArgumentException("Source and destination must be distinct.", nameof(destination));
        var sourceLimits = ReaderBudget.CopyOptions(sourceOptions ?? new()); var save = options ?? new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(save.MaxOutputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(save.MaxChangedObjects);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(save.MaxRevisions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(save.MaxAccountedStorageBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(save.MaxWorkPerOperation);
        if (save.Deadline <= TimeSpan.Zero || save.Deadline == Timeout.InfiniteTimeSpan) throw new ArgumentOutOfRangeException(nameof(options));
        ArgumentNullException.ThrowIfNull(changes.PageRotations); ArgumentNullException.ThrowIfNull(changes.RemovePages);
        if (changes.DocumentInfo is not null && !changes.ReplaceDocumentInfo) throw new ArgumentException("Replacing Info requires ReplaceDocumentInfo.", nameof(changes));
        // Values are init-only. Collection contents and identifier bytes are copied exactly once under the operation budget below.
        return (sourceLimits, save);
    }

    private static async ValueTask<(PdfRevisionSaveReport? Save, PdfRevisionSignatureImpactReport? Impact, PdfSignatureInventory? Inventory)> Execute(
        Stream input, Stream? destination, PdfRevisionChanges? changes, PdfOpenOptions sourceLimits,
        PdfRevisionSaveOptions? saveOptions, bool asynchronous, CancellationToken token,
        PdfSignatureInspectionOptions? inspection = null, PdfSecurityOpening? opening = null, IPdfSignatureIntegrityConsumer? consumer = null)
    {
        var operation = inspection is not null ? consumer is null ? (asynchronous ? "InspectAsync" : "Inspect") : (asynchronous ? "VerifyAsync" : "Verify") : changes is null ? (asynchronous ? "InspectSignatureImpactAsync" : "InspectSignatureImpact")
            : asynchronous ? "SaveRevisionAsync" : "SaveRevision";
        var started = Stopwatch.GetTimestamp();
        var guard = guards.GetValue(input, static _ => new SourceGuard());
        if (Interlocked.CompareExchange(ref guard.Active, 1, 0) != 0) throw new InvalidOperationException("A source operation is already active.");
        ReaderBudget? budget = null; BlankPageParser? parser = null; IPdfScratchLease? lease = null;
        Stream source = input; byte[]? buffer = null; Exception? primary = null;
        PdfRevisionSaveReport? report = null; PdfRevisionSignatureImpactReport? impact = null; PdfSignatureInventory? inventory = null;
        var destinationOwned = false;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!input.CanRead) throw new ArgumentException("Source must be readable.", nameof(input));
            var scratch = inspection is not null || !input.CanSeek;
            var length = !input.CanSeek ? 0 : input.Length;
            if (input.CanSeek && input.Position != 0) throw new ArgumentException("Source must start at position zero.", nameof(input));
            if (length < 0) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
            if (length > Math.Min(sourceLimits.MaxInputBytes, inspection?.MaxInputBytes ?? long.MaxValue)) throw new PdfException("ResourceLimitExceeded", operation, "MaxInputBytes", "PDF-080");
            budget = new ReaderBudget(sourceLimits, input, length, token, opening?.Started ?? started, scratch, operation);
            if (opening is not null) budget.AttachSecurityOpening(opening);
            if (inspection is not null) budget.SetRevisionLimits(new() { MaxWorkPerOperation = inspection.MaxWorkPerOperation,
                MaxAccountedStorageBytes = inspection.MaxAccountedStorageBytes, Deadline = inspection.Deadline });
            if (saveOptions is not null) budget.SetRevisionLimits(saveOptions);
            var deadline = saveOptions is not null && saveOptions.Deadline < sourceLimits.Deadline ? saveOptions.Deadline : sourceLimits.Deadline;
            var aggregate = new ImportOperationBudget(operation, token, started, deadline, static _ => { });
            aggregate.AdmitEntry(budget.TotalStorage, 0, scratch ? Math.Min(Math.Min(sourceLimits.MaxScratchBytes, sourceLimits.MaxInputBytes),
                inspection is null ? long.MaxValue : Math.Min(inspection.MaxInputBytes, inspection.MaxScratchBytes)) : 0);
            budget.AttachImport(aggregate, static (_, _) => { });
            budget.Check(); budget.Storage(8192); // Coordinator, continuations, bounded copy buffer and chunk-list headers.
            if (changes is not null) changes = Snapshot(changes, budget);
            if (saveOptions is not null) saveOptions = Snapshot(saveOptions, budget);
            destinationOwned = destination is not null;
            if (destination is not null)
            {
                budget.Work(1);
                if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
                if (destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
                    throw new ArgumentException("Destination must be empty at position zero.", nameof(destination));
            }
            budget.Work(1024); buffer = new byte[1024];
            if (scratch)
            {
                if (asynchronous ? sourceLimits.AsyncScratchFactory is null : sourceLimits.ScratchFactory is null)
                    throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-001");
                var maximum = Math.Min(Math.Min(sourceLimits.MaxScratchBytes, sourceLimits.MaxInputBytes),
                    inspection is null ? long.MaxValue : Math.Min(inspection.MaxInputBytes, inspection.MaxScratchBytes));
                if (maximum > 536_870_912) throw budget.Limit("AggregateScratchBytes");
                budget.Work(2);
                var acquired = asynchronous
                    ? await sourceLimits.AsyncScratchFactory!.CreateAsync(new PdfScratchRequest(maximum), token).ConfigureAwait(false)
                    : sourceLimits.ScratchFactory!.Create(new PdfScratchRequest(maximum), token);
                if (acquired is null) throw ScratchContract();
                var candidate = acquired.Stream;
                // Aliases never transfer lease ownership, matching Open's exclusive scratch contract.
                if (candidate is null || ReferenceEquals(candidate, input) || ReferenceEquals(candidate, destination)) throw ScratchContract();
                if (guards.TryGetValue(candidate, out var existingGuard) && Volatile.Read(ref existingGuard.Active) != 0) throw ScratchContract();
                lease = acquired; source = candidate;
                budget.Work(6);
                if (lease.MaximumBytes != maximum || !source.CanRead || !source.CanWrite || !source.CanSeek || source.Position != 0 || source.Length != 0)
                    throw ScratchContract();
                long copied = 0;
                while (true)
                {
                    var demand = (int)Math.Min(1024, maximum - copied); var probe = demand == 0;
                    if (probe) demand = 1;
                    budget.Work(demand + 1L);
                    var read = asynchronous ? await input.ReadAsync(buffer.AsMemory(0, demand), token).ConfigureAwait(false) : input.Read(buffer, 0, demand);
                    budget.Check();
                    if (read < 0 || read > demand) throw new IOException("Source returned an invalid read count.");
                    if (read == 0) break;
                    if (probe) throw budget.Limit(Math.Min(sourceLimits.MaxInputBytes, inspection?.MaxInputBytes ?? long.MaxValue) <= Math.Min(sourceLimits.MaxScratchBytes, inspection?.MaxScratchBytes ?? long.MaxValue) ? "MaxInputBytes" : "MaxScratchBytes");
                    budget.Work(read + 1L);
                    if (asynchronous) await source.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false); else source.Write(buffer, 0, read);
                    copied = checked(copied + read); budget.Check(); budget.Work(2);
                    if (source.Position != copied || source.Length != copied) throw ScratchContract();
                }
                budget.Work(1);
                if (asynchronous) await source.FlushAsync(token).ConfigureAwait(false); else source.Flush();
                budget.Check(); source.Position = 0; budget.StartScratchParsing(source, copied);
            }
            budget.Storage(4096);
            parser = new BlankPageParser(budget, asynchronous, operation) { RevisionMaximum = inspection is null ? saveOptions?.MaxRevisions ?? int.MaxValue
                : inspection.MaxRevisions == int.MaxValue ? int.MaxValue : inspection.MaxRevisions + 1 };
            if (inspection is not null) parser.BeginSignatureInspection(inspection);
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false); else parser.Parse(revisionEnvelope: true);
            if (changes is not null) await parser.RefuseRevisionExtensions(asynchronous).ConfigureAwait(false);
            if (inspection is not null) {
                inventory = await parser.InspectSignatureInventory(asynchronous).ConfigureAwait(false);
                if (consumer is not null) {
                    using var context = parser.CreateSignatureIntegrityContext(inventory, asynchronous);
                    var consumed = consumer.InspectAsync(context, token);
                    if (!asynchronous && !consumed.IsCompleted) throw new InvalidOperationException("Synchronous integrity consumer suspended.");
                    await consumed.ConfigureAwait(false);
                }
            }
            else impact = await parser.InspectRevisionSignatures(asynchronous).ConfigureAwait(false);
            if (changes is not null)
            {
                if (impact!.Impact != PdfRevisionSignatureImpact.NoSignatureDetected)
                    throw new PdfException("SignatureImpactRequiresPolicy", operation, featureId: "PDF-004");
                var plan = await parser.PlanRevision(changes, saveOptions!, asynchronous).ConfigureAwait(false);
                // Admit a finite upper bound for both byte passes and even one-byte short reads.
                // Once output begins, only I/O, source mutation, cancellation, deadline or cleanup can fail.
                var emitCalls = plan.AppendedBytes / 1024 + (plan.AppendedBytes % 1024 == 0 ? 0 : 1);
                if (budget.Length > (long.MaxValue - plan.AppendedBytes - emitCalls - 16) / 4) throw budget.Limit("MaxWorkPerOperation");
                var copyWork = checked(4 * budget.Length + plan.AppendedBytes + emitCalls + 16);
                while (copyWork != 0)
                { var charge = Math.Min(1024, copyWork); budget.Work(charge); copyWork -= charge; }
                source.Position = 0; budget.Check();
                long copied = 0;
                while (copied < budget.Length)
                {
                    var demand = (int)Math.Min(1024, budget.Length - copied);
                    budget.Check();
                    var read = asynchronous ? await source.ReadAsync(buffer.AsMemory(0, demand), token).ConfigureAwait(false) : source.Read(buffer, 0, demand);
                    budget.Check();
                    if (read <= 0 || read > demand) throw new IOException("Source ended before the admitted length.");
                    budget.Check();
                    if (asynchronous) await destination!.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false); else destination!.Write(buffer, 0, read);
                    copied += read; budget.Check();
                }
                foreach (var chunk in plan.Chunks)
                {
                    budget.Check();
                    if (asynchronous) await destination!.WriteAsync(chunk.Bytes.AsMemory(0, chunk.Count), token).ConfigureAwait(false); else destination!.Write(chunk.Bytes, 0, chunk.Count);
                    budget.Check();
                }
                budget.Check();
                if (asynchronous) await destination!.FlushAsync(token).ConfigureAwait(false); else destination!.Flush();
                budget.Check(); report = plan.Report;
            }
        }
        catch (PdfException error)
        {
            primary = inspection is not null ? error : error.Operation == operation && (error.Code != "UnsupportedFeature" || error.FeatureId is "PDF-004" or "PDF-006" or "PDF-050") ? error
                : new PdfException(error.Code, operation, error.LimitName,
                    error.Code == "UnsupportedFeature" && error.FeatureId is not ("PDF-006" or "PDF-050") ? "PDF-004" : error.FeatureId, error.SourceOffset);
            if (!ReferenceEquals(primary, error)) primary.Data["PdfLibrary.SourceFailure"] = error;
        }
        catch (Exception error) { primary = error; }
        finally
        {
            if (parser is not null)
            {
                try { if (asynchronous) await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); else parser.ClearAsyncParsing(); }
                catch (Exception error) { AddFailure(error); }
                parser = null;
            }
            if (lease is not null)
            {
                try { if (asynchronous) await lease.DisposeAsync().ConfigureAwait(false); else lease.Dispose(); }
                catch (Exception error) { AddFailure(error); }
                lease = null;
            }
            if (!sourceLimits.LeaveOpen)
            {
                try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
                catch (Exception error) { AddFailure(error); }
            }
            if (destinationOwned && destination is not null && !saveOptions!.LeaveOpen)
            {
                try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                catch (Exception error)
                {
                    if (primary is not null) MarkCleanup(primary);
                    else if (report is not null) report = report with { CleanupFailed = true };
                    else AddFailure(error);
                }
            }
            if (primary is null && budget is not null)
            { try { budget.CheckCompletion(); } catch (Exception error) { AddFailure(error); } }
            if (inspection is not null && buffer is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(buffer);
            buffer = null; budget?.ReleaseAllStorage(); budget = null;
            Volatile.Write(ref guard.Active, 0);
        }
        if (primary is not null) ExceptionDispatchInfo.Capture(primary).Throw();
        return (report, impact, inventory);

        void AddFailure(Exception error)
        { if (primary is null) primary = error; else MarkCleanup(primary); }
    }

    private static ArgumentException ScratchContract() => new("Scratch factory returned an invalid exclusive lease.", "ScratchFactory");
    private static void MarkCleanup(Exception error)
    { try { error.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }

    private static PdfRevisionSaveOptions Snapshot(PdfRevisionSaveOptions options, ReaderBudget budget)
    {
        if (options.UpdatedFileIdentifier.Length > budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes");
        budget.Storage(256L + options.UpdatedFileIdentifier.Length);
        var bytes = new byte[options.UpdatedFileIdentifier.Length];
        for (var i = 0; i < bytes.Length; i++) { budget.Work(1); bytes[i] = options.UpdatedFileIdentifier.Span[i]; }
        return new() { MaxOutputBytes = options.MaxOutputBytes, MaxChangedObjects = options.MaxChangedObjects,
            MaxRevisions = options.MaxRevisions, MaxAccountedStorageBytes = options.MaxAccountedStorageBytes,
            MaxWorkPerOperation = options.MaxWorkPerOperation, Deadline = options.Deadline, LeaveOpen = options.LeaveOpen,
            UpdatedFileIdentifier = bytes };
    }

    private static PdfRevisionChanges Snapshot(PdfRevisionChanges changes, ReaderBudget budget)
    {
        var rotationCount = changes.PageRotations.Count; var removalCount = changes.RemovePages.Count;
        var count = (long)rotationCount + removalCount;
        if (rotationCount < 0 || removalCount < 0) throw new ArgumentException("Invalid collection length.", nameof(changes));
        if (count > budget.Limits.MaxPages) throw budget.Limit("MaxPages");
        if (count > budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries");
        budget.Storage(512 + 96L * count);
        var rotations = new PdfPageRotationUpdate[rotationCount]; var removals = new int[removalCount]; var indices = new HashSet<int>();
        for (var i = 0; i < rotations.Length; i++)
        {
            budget.Work(1); var update = changes.PageRotations[i] ?? throw new ArgumentException("Null rotation.", nameof(changes));
            if (update.Degrees % 90 != 0 || !indices.Add(update.PageIndex)) throw new ArgumentException("Duplicate page or invalid rotation.", nameof(changes));
            rotations[i] = new(update.PageIndex, update.Degrees);
        }
        for (var i = 0; i < removals.Length; i++)
        {
            budget.Work(1); var page = changes.RemovePages[i];
            if (!indices.Add(page)) throw new ArgumentException("Duplicate page or rotation/removal overlap.", nameof(changes));
            removals[i] = page;
        }
        var original = changes.DocumentInfo; PdfDocumentInfo? info = null;
        if (original is not null)
        {
            var title = original.Title; var author = original.Author; var subject = original.Subject;
            var keywords = original.Keywords; var creator = original.Creator; var producer = original.Producer;
            long bytes = 0;
            Validate(title); Validate(author); Validate(subject); Validate(keywords); Validate(creator); Validate(producer);
            ValidateDate(original.CreationDate);
            ValidateDate(original.ModificationDate);
            void ValidateDate(string? date)
            {
                if (date is null) return;
                if (!AttachmentMetadataData.ValidDate(date, amount => budget.Work(amount)))
                    throw new ArgumentException("Invalid PDF date.", nameof(changes));
                bytes += date.Length;
                if (bytes > budget.Limits.MaxDocumentInfoBytes) throw budget.Limit("MaxDocumentInfoBytes");
            }
            budget.Storage(1024 + bytes); info = new() { Title = title, Author = author, Subject = subject, Keywords = keywords, Creator = creator, Producer = producer,
                  CreationDate = original.CreationDate, ModificationDate = original.ModificationDate };
            void Validate(string? value)
            {
                if (value is null) return;
                bytes = checked(bytes + 2L + 2L * value.Length);
                if (bytes > budget.Limits.MaxDocumentInfoBytes) throw budget.Limit("MaxDocumentInfoBytes");
                for (var i = 0; i < value.Length; i++)
                {
                    budget.Work(1);
                    if (value[i] == '\u001b') throw new ArgumentException("Unsupported document information character.", nameof(changes));
                    if (char.IsHighSurrogate(value[i]))
                    { if (++i >= value.Length || !char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid UTF-16 document information.", nameof(changes)); budget.Work(1); }
                    else if (char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid UTF-16 document information.", nameof(changes));
                }
            }
        }
        return new() { PageRotations = rotations, RemovePages = removals, ReplaceDocumentInfo = changes.ReplaceDocumentInfo, DocumentInfo = info };
    }
}
