using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace OpenNetPdf;

internal static class StreamFeatureInspector
{
    private sealed class SourceGuard { internal int Active; }
    private static readonly ConditionalWeakTable<Stream, SourceGuard> guards = new();

    internal static PdfStreamFeatureInspection Inspect(Stream source,
        PdfStreamFeatureInspectionOptions? inspectionOptions, PdfOpenOptions? options, CancellationToken token)
    {
        var arguments = Arguments(source, inspectionOptions, options);
        using var opening=PdfSecurityOpening.CreateForSource(options??new(),arguments.Owner,token,"InspectStreamFeatures",source);
        var pending = Execute(source, arguments.Inspection, arguments.Owner, false, token,opening);
        // Every sync branch performs synchronous I/O. This is an invariant check,
        // never a blocking bridge to asynchronous reads or cleanup.
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous inspection suspended.");
        return pending.GetAwaiter().GetResult();
    }

    internal static async Task<PdfStreamFeatureInspection> InspectAsync(Stream source,
        PdfStreamFeatureInspectionOptions? inspectionOptions, PdfOpenOptions? options, CancellationToken token)
    {
        var arguments = Arguments(source, inspectionOptions, options);
        using var opening=PdfSecurityOpening.CreateForSource(options??new(),arguments.Owner,token,"InspectStreamFeaturesAsync",source);
        return await Execute(source, arguments.Inspection, arguments.Owner, true, token,opening).ConfigureAwait(false);
    }

    private static (PdfStreamFeatureInspectionOptions Inspection, PdfOpenOptions Owner) Arguments(Stream source,
        PdfStreamFeatureInspectionOptions? inspectionOptions, PdfOpenOptions? options)
    {
        ArgumentNullException.ThrowIfNull(source);
        var value = inspectionOptions ?? new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxStreams);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxExtensions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxResultBytes);
        if (value.Deadline <= TimeSpan.Zero || value.Deadline == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(inspectionOptions));
        var snapshot = new PdfStreamFeatureInspectionOptions
        {
            MaxStreams = value.MaxStreams, MaxExtensions = value.MaxExtensions,
            MaxResultBytes = value.MaxResultBytes, RequireComplete = value.RequireComplete,
            Deadline = value.Deadline
        };
        return (snapshot, ReaderBudget.CopyOptions(options ?? new(), snapshot.Deadline));
    }

    private static async ValueTask<PdfStreamFeatureInspection> Execute(Stream input,
        PdfStreamFeatureInspectionOptions inspection, PdfOpenOptions limits, bool asynchronous, CancellationToken token,PdfSecurityOpening opening)
    {
        var operation = asynchronous ? "InspectStreamFeaturesAsync" : "InspectStreamFeatures";
        var started = opening.Started;
        var guard = guards.GetValue(input, static _ => new SourceGuard());
        if (Interlocked.CompareExchange(ref guard.Active, 1, 0) != 0)
            throw new InvalidOperationException("A source inspection is already active.");
        SourceGuard? scratchGuard = null;
        ReaderBudget? budget = null;
        BlankPageParser? parser = null;
        IPdfScratchLease? lease = null;
        Stream source = input;
        byte[]? buffer = null;
        PdfStreamFeatureInspection? result = null;
        Exception? primary = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!input.CanRead) throw new ArgumentException("Source must be readable.", nameof(input));
            var scratch = !input.CanSeek;
            var length = scratch ? 0 : input.Length;
            if (!scratch && input.Position != 0)
                throw new ArgumentException("Source must start at position zero.", nameof(input));
            if (length < 0) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
            if (length > limits.MaxInputBytes)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxInputBytes", "PDF-080");
            var initial = scratch ? 7232L : 20_480L;
            if (limits.MaxAccountedStorageBytes < initial)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            budget = new ReaderBudget(limits, input, length, token, started, scratch, operation);
            budget.AttachSecurityOpening(opening);
            // Options, source guards and synchronous/asynchronous operation frames
            // remain live through parser cleanup and result publication.
            budget.Check(); budget.Storage(4096);
            if (scratch)
            {
                if (asynchronous ? limits.AsyncScratchFactory is null : limits.ScratchFactory is null)
                    throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-001");
                var maximum = Math.Min(limits.MaxInputBytes, limits.MaxScratchBytes);
                budget.Work(2);
                var acquired = asynchronous
                    ? await limits.AsyncScratchFactory!.CreateAsync(new PdfScratchRequest(maximum), token).ConfigureAwait(false)
                    : limits.ScratchFactory!.Create(new PdfScratchRequest(maximum), token);
                if (acquired is null) throw ScratchContract(asynchronous);
                // An alias or a throwing identity getter does not transfer lease
                // ownership. A distinct lease transfers before capability checks.
                var candidate = acquired.Stream;
                if (candidate is null || ReferenceEquals(candidate, input)) throw ScratchContract(asynchronous);
                var candidateGuard = guards.GetValue(candidate, static _ => new SourceGuard());
                if (Interlocked.CompareExchange(ref candidateGuard.Active, 1, 0) != 0)
                    throw ScratchContract(asynchronous);
                scratchGuard = candidateGuard; lease = acquired; source = candidate;
                budget.Work(6);
                if (lease.MaximumBytes != maximum || !source.CanRead || !source.CanWrite || !source.CanSeek
                    || source.Position != 0 || source.Length != 0) throw ScratchContract(asynchronous);
                budget.Work(1025); buffer = new byte[1024];
                long copied = 0;
                while (true)
                {
                    var demand = (int)Math.Min(1024, maximum - copied);
                    var probe = demand == 0;
                    if (probe) demand = 1;
                    budget.Work(demand + 1L);
                    var read = asynchronous
                        ? await input.ReadAsync(buffer.AsMemory(0, demand), token).ConfigureAwait(false)
                        : input.Read(buffer, 0, demand);
                    budget.Check();
                    if (read < 0 || read > demand) throw new IOException("Source returned an invalid read count.");
                    if (read == 0) break;
                    budget.Work(read);
                    if (probe) throw budget.Limit(limits.MaxInputBytes <= limits.MaxScratchBytes ? "MaxInputBytes" : "MaxScratchBytes");
                    budget.Work(read + 1L);
                    if (asynchronous) await source.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    else source.Write(buffer, 0, read);
                    budget.Check(); copied = checked(copied + read); budget.Work(2);
                    if (source.Position != copied || source.Length != copied) throw ScratchContract(asynchronous);
                }
                budget.Work(1);
                if (asynchronous) await source.FlushAsync(token).ConfigureAwait(false); else source.Flush();
                budget.Check(); source.Position = 0;
                budget.Work(2);
                if (source.Position != 0 || source.Length != copied) throw ScratchContract(asynchronous);
                buffer = null; budget.ReleaseStorage(5184);
                budget.StartScratchParsing(source, copied);
            }
            parser = new BlankPageParser(budget, asynchronous, operation);
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            result = await parser.InspectFeatures(inspection, asynchronous).ConfigureAwait(false);
            budget.Check();
        }
        catch (PdfException error)
        {
            // Envelope helpers retain their structural feature classifications;
            // unsupported edition/envelope errors are reader capability failures.
            primary = error.Operation == operation ? error : new PdfException(error.Code, operation,
                error.LimitName, error.FeatureId, error.SourceOffset);
            if (!ReferenceEquals(primary, error)) primary.Data["PdfLibrary.SourceFailure"] = error;
        }
        catch (Exception error) { primary = error; }
        finally
        {
            if (parser is not null)
            {
                try
                {
                    if (asynchronous) await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false);
                    else parser.ClearAsyncParsing();
                }
                catch (Exception error) { AddFailure(error); }
                parser = null;
            }
            buffer = null;
            try{budget?.ClearSecurity();}catch(Exception error){AddFailure(error);}
            if (lease is not null)
            {
                try { if (asynchronous) await lease.DisposeAsync().ConfigureAwait(false); else lease.Dispose(); }
                catch (Exception error) { AddFailure(error); }
                lease = null;
            }
            if (!limits.LeaveOpen)
            {
                try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
                catch (Exception error) { AddFailure(error); }
            }
            if (primary is null && budget is not null)
            {
                try { budget.CheckCompletion(); }
                catch (Exception error) { AddFailure(error); }
            }
            // Detached result storage remains charged through required cleanup.
            // No parser/source/lease references escape in the immutable result.
            budget?.ReleaseAllStorage();
            if (scratchGuard is not null) Volatile.Write(ref scratchGuard.Active, 0);
            Volatile.Write(ref guard.Active, 0);
        }
        if (primary is not null)
        {
            result = null;
            ExceptionDispatchInfo.Capture(primary).Throw();
        }
        return result!;

        void AddFailure(Exception error)
        {
            if (primary is null) primary = error;
            else
            {
                try { primary.Data["PdfLibrary.CleanupFailed"] = true; }
                catch (Exception) { /* Cleanup diagnostics never replace the primary failure. */ }
            }
        }
    }

    private static ArgumentException ScratchContract(bool asynchronous)
        => new("Scratch factory returned an invalid exclusive lease.", asynchronous ? "AsyncScratchFactory" : "ScratchFactory");
}
