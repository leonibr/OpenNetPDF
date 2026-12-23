using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed partial class PdfSignatureSigningContext : IDisposable
{
    private readonly ReaderBudget budget;
    private readonly bool asynchronous;
    private readonly PdfSignatureSigningRequest request;
    private BlankPageParser? parser;
    private byte[]? buffer;
    private BlankPageParser.SigningAppend? append;
    private long held;
    private bool completed;
    internal bool CandidateReady { get; private set; }
    internal string Operation => budget.OperationName;
    internal PdfSignatureAppendFacts? Facts => append?.Facts;
    internal PdfSignatureSigningContext(ReaderBudget budget, bool asynchronous, PdfSignatureSigningRequest request)
    { this.budget = budget; this.asynchronous = asynchronous; this.request = request; }
    internal void Check() { if (completed) throw new ObjectDisposedException(nameof(PdfSignatureSigningContext)); budget.Check(); }
    internal void Work(long n)
    { Check(); if (n < 0) throw new ArgumentOutOfRangeException(nameof(n)); while (n > 0) { long part = Math.Min(1024, n); budget.Work(part); n -= part; } }
    internal void Reserve(long n) { Check(); if (n < 0) throw new ArgumentOutOfRangeException(nameof(n)); budget.Storage(n); held = checked(held + n); }
    internal void Release(long n) { if (n < 0 || n > held) throw new InvalidOperationException(); held -= n; budget.ReleaseStorage(n); }

    internal async ValueTask AcquireAsync(PdfSignatureInspectionOptions inspection)
    {
        Check(); Work(2048); Reserve(1280); buffer = new byte[1024];
        parser = new BlankPageParser(budget, asynchronous, Operation) { RevisionMaximum = inspection.MaxRevisions + 1 };
        parser.BeginSignatureInspection(inspection);
        if (request.PreserveApprovalSignatures) parser.InspectApprovalSigningPolicies();
        if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false); else parser.Parse(revisionEnvelope: true);
        var inventory = await parser.InspectSignatureInventory(asynchronous).ConfigureAwait(false);
        sourceInventory = inventory;
        if (request.PreserveApprovalSignatures) { AdmitPriorSignatures(inventory); return; }
        foreach (var item in inventory.Signatures)
        {
            Work(1);
            if (item.Coverage != PdfSignatureCoverage.UnsignedPlaceholder)
                throw PdfSignatureSigningBridge.Failure(Operation, "ExistingSignature");
        }
    }

    internal async ValueTask<PdfSignatureAppendFacts> StageAsync(string field, int reservation,
        string? reason, string? location, DateTimeOffset? time)
    {
        Check(); if (append is not null || parser is null) throw new InvalidOperationException();
        if (priorSignatures.Length != 0 && !priorVerificationCompleted) throw new InvalidOperationException("Prior integrity was not consumed.");
        append = await parser.PlanSignatureAppend(field, reservation, reason, location, time, request, asynchronous).ConfigureAwait(false);
        if (append.Facts.SourceLength != budget.Length || append.Facts.GapStart < append.Facts.SourceLength
            || append.Facts.GapEnd <= append.Facts.GapStart || append.Facts.FileLength < append.Facts.GapEnd)
            throw new InvalidOperationException("Invalid producer append footprint.");
        budget.BeginSignatureStaging();
        var source = budget.Source;
        source.Position = append.Facts.SourceLength;
        foreach (var chunk in append.Output.Chunks)
        {
            Work(chunk.Count + 1L);
            if (asynchronous) await source.WriteAsync(chunk.Bytes.AsMemory(0, chunk.Count), budget.Token).ConfigureAwait(false);
            else source.Write(chunk.Bytes, 0, chunk.Count);
            budget.CheckCompletion();
        }
        if (asynchronous) await source.FlushAsync(budget.Token).ConfigureAwait(false); else source.Flush();
        if (source.Length != append.Facts.FileLength) throw new IOException("Staging length changed.");
        budget.CompleteSignatureStaging(append.Facts.FileLength);
        append.Output.ClearOwnedBytes(); return append.Facts;
    }

    internal async ValueTask VisitRangesAsync(Func<ReadOnlyMemory<byte>, ValueTask> appendHash)
    {
        Check(); var facts = append?.Facts ?? throw new InvalidOperationException();
        await Visit(0, facts.GapStart).ConfigureAwait(false);
        await Visit(facts.GapEnd, facts.FileLength - facts.GapEnd).ConfigureAwait(false);
        async ValueTask Visit(long start, long count)
        {
            budget.Source.Position = start;
            while (count > 0)
            {
                int demand = (int)Math.Min(buffer!.Length, count); Work(demand + 1L);
                int read = asynchronous ? await budget.Source.ReadAsync(buffer.AsMemory(0, demand), budget.Token).ConfigureAwait(false)
                    : budget.Source.Read(buffer, 0, demand);
                Check(); if (read <= 0 || read > demand) throw new IOException("Staging ended inside a signed range.");
                var pending = appendHash(buffer.AsMemory(0, read));
                if (!asynchronous && !pending.IsCompleted) throw new InvalidOperationException("Synchronous signing consumer suspended.");
                await pending.ConfigureAwait(false); Check(); count -= read;
            }
        }
    }

    internal async ValueTask<PdfSignatureInventory> CompleteAsync(ReadOnlyMemory<byte> cms,
        PdfSignatureInspectionOptions inspection, IPdfSignatureIntegrityConsumer verifier, string intendedField)
    {
        Check(); var facts = append?.Facts ?? throw new InvalidOperationException();
        if (cms.IsEmpty || cms.Length > (facts.GapEnd - facts.GapStart - 2) / 2)
            throw PdfSignatureSigningBridge.Failure(Operation, "ContentsReservationTooSmall");
        budget.Source.Position = facts.GapStart + 1;
        const string hex = "0123456789ABCDEF";
        for (int offset = 0; offset < cms.Length;)
        {
            int take = Math.Min(512, cms.Length - offset); Work(4L * take + 1);
            for (int i = 0; i < take; i++) { byte b = cms.Span[offset + i]; buffer![2 * i] = (byte)hex[b >> 4]; buffer[2 * i + 1] = (byte)hex[b & 15]; }
            if (asynchronous) await budget.Source.WriteAsync(buffer!.AsMemory(0, take * 2), budget.Token).ConfigureAwait(false);
            else budget.Source.Write(buffer!, 0, take * 2);
            Check(); offset += take;
        }
        if (asynchronous) await budget.Source.FlushAsync(budget.Token).ConfigureAwait(false); else budget.Source.Flush();
        await CloseParserAsync(null).ConfigureAwait(false);
        parser = new BlankPageParser(budget, asynchronous, Operation) { RevisionMaximum = inspection.MaxRevisions + 1 };
        parser.BeginSignatureInspection(inspection);
        if (request.PreserveApprovalSignatures) parser.InspectApprovalSigningPolicies();
        if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false); else parser.Parse(revisionEnvelope: true);
        var inventory = await parser.InspectSignatureInventory(asynchronous).ConfigureAwait(false);
        ValidateFinalSignatures(inventory, facts, intendedField);
        using (var context = parser.CreateSignatureIntegrityContext(inventory, asynchronous))
        {
            var pending = verifier.InspectAsync(context, budget.Token);
            if (!asynchronous && !pending.IsCompleted) throw new InvalidOperationException("Synchronous integrity consumer suspended.");
            await pending.ConfigureAwait(false);
        }
        await CloseParserAsync(null).ConfigureAwait(false); Check(); CandidateReady = true; return inventory;
    }

    internal async ValueTask CloseParserAsync(Exception? primary)
    {
        var owned = parser; parser = null;
        if (owned is null) return;
        if (asynchronous) await owned.ClearAsyncParsingAsync(primary).ConfigureAwait(false); else owned.ClearAsyncParsing();
    }
    public void Dispose()
    {
        if (completed) return;
        completed = true; append?.Output.ClearOwnedBytes(); append = null;
        System.Array.Clear(priorSignatures); priorSignatures = []; sourceInventory = null;
        if (buffer is { } bytes) CryptographicOperations.ZeroMemory(bytes);
        buffer = null; long storage = held; held = 0; budget.ReleaseStorage(storage);
    }
}
