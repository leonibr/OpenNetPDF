using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PdfSignatureInspectionOptions? signatureInspection;
    private System.Collections.Generic.Dictionary<long, long>? signatureRevisionEnds;
    private List<byte[]>? signatureContentsOwners;
    private long signatureContentsBytes, signatureFieldNodes;
    private sealed record SignatureView(int Index, Dictionary Trailer, long Xref, RevisionSection? Sync,
        AsyncRevisionOwner? Async, SortedDictionary<long, Entry>? Standalone);

    internal void BeginSignatureInspection(PdfSignatureInspectionOptions options)
    {
        budget.Storage(512);
        signatureInspection = options;
        signatureRevisionEnds = new(); signatureContentsOwners = new();
    }
    private void RecordSignatureRevisionEnd(long origin, long end)
    {
        if (signatureRevisionEnds is not { } ends) return;
        budget.Work(1, origin);
        if (ends.TryGetValue(origin, out long prior)) { if (prior != end) throw SignatureMalformed(origin); return; }
        budget.Storage(128, origin); ends.Add(origin, end);
    }
    private void TrackSignatureText(byte[] bytes)
    {
        if (signatureContentsOwners is not { } owners) return;
        try {
            budget.Work(bytes.Length); budget.Storage(64);
            owners.Add(bytes); // Cleanup clearing is paid before the owner is retained.
        }
        catch { CryptographicOperations.ZeroMemory(bytes); throw; }
    }
    private void ClearSignatureInspectionState()
    {
        ClearEmbeddedEvidence();
        if (signatureContentsOwners is { } owners) {
            foreach (var bytes in owners) CryptographicOperations.ZeroMemory(bytes);
            owners.Clear();
        }
        signatureContentsOwners = null; signatureRevisionEnds?.Clear(); signatureRevisionEnds = null;
        signatureIntegrityCandidates?.Clear(); signatureIntegrityCandidates = null;
        signatureInspection = null; signatureContentsBytes = signatureFieldNodes = 0;
    }
    private PdfException SignatureMalformed(long? origin = null)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-051", sourceOffset: origin);

    internal async ValueTask<PdfSignatureInventory> InspectSignatureInventory(bool asynchronous)
    {
        var limits = signatureInspection ?? throw new InvalidOperationException("Signature acquisition was not enabled.");
        budget.Storage(1024);
        var views = new List<SignatureView>(); var facts = new List<PdfSignatureInfo>();
        if (asynchronous && asyncRevisionState?.First is { } firstAsync) {
            for (var owner = firstAsync; owner is not null; owner = owner.Older) {
                budget.Work(1); if (owner.Primary is not null || owner.Trailer is null) continue;
                AddView(owner.Trailer, owner.Origin, null, owner, null);
            }
        }
        else if (!asynchronous && historicalSections is { } firstSync) {
            for (var owner = firstSync; owner is not null; owner = owner.Older) {
                budget.Work(1); if (owner.Trailer is null) continue;
                AddView(owner.Trailer, owner.Origin, owner, null, null);
            }
        }
        else AddView(revisionTrailer, revisionXref, null, null, index);

        budget.Storage(checked(128L + 64L * views.Count));
        var revisions = new PdfSignatureRevision[views.Count];
        foreach (var view in views) {
            if (!signatureRevisionEnds!.TryGetValue(view.Xref, out long end)) throw SignatureMalformed(view.Xref);
            long whitespaceEnd = end;
            while (whitespaceEnd < budget.Length) {
                int value = asynchronous ? await asyncLexer!.AtAsync(whitespaceEnd).ConfigureAwait(false) : lexer.At(whitespaceEnd);
                if (value is not (0 or 9 or 10 or 12 or 13 or 32)) break;
                whitespaceEnd++;
            }
            revisions[view.Index] = new(view.Index, view.Xref, end, whitespaceEnd);
        }
        foreach (var view in views) {
            var savedIndex = index; var savedAsync = asyncLookup; var savedSections = historicalSections;
            var savedResolved = resolved; var savedResolving = resolving;
            SortedDictionary<long, Entry>? syncMap = null;
            SortedDictionary<long, AsyncOwnedEntry>? asyncMap = null;
            long held = 0;
            try {
                if (view.Async is { } owner) { asyncMap = BuildAsyncView(owner, owner.DeclaredSize, null, out held); asyncLookup = asyncMap; }
                else if (view.Sync is { } ownerSync) {
                    budget.Storage(256); held = 256; syncMap = new();
                    for (var section = ownerSync; section is not null; section = section.Older)
                        foreach (var row in section.Rows) {
                            budget.Work(1); if (row.Key >= ownerSync.Size || syncMap.ContainsKey(row.Key)) continue;
                            budget.Storage(160); held += 160; syncMap.Add(row.Key, row.Value);
                        }
                    index = syncMap; historicalSections = ownerSync;
                }
                budget.Storage(512); held += 512; resolved = new(); resolving = new();
                await InspectSignatureView(view, views, revisions, facts, asynchronous).ConfigureAwait(false);
            }
            finally {
                resolved.Clear(); resolving.Clear(); resolved = savedResolved; resolving = savedResolving;
                index = savedIndex; asyncLookup = savedAsync; historicalSections = savedSections;
                syncMap?.Clear(); asyncMap?.Clear(); budget.ReleaseStorage(held);
            }
        }
        budget.Storage(checked(256L + 8L * facts.Count)); budget.Work(facts.Count);
        signatureEmbeddedViews = views;
        return new(budget.Length, revisions, facts.ToArray(), budget.Security?.Info);

        void AddView(Dictionary trailer, long xref, RevisionSection? sync, AsyncRevisionOwner? asyncOwner,
            SortedDictionary<long, Entry>? standalone)
        {
            budget.Work(1);
            if (views.Count >= limits.MaxRevisions) throw budget.Limit("MaxRevisions");
            budget.Storage(256); views.Add(new(views.Count, trailer, xref, sync, asyncOwner, standalone));
        }
    }

    private bool SignatureViewEntry(SignatureView view, long number, out Entry entry)
    {
        if (view.Standalone is { } standalone) return standalone.TryGetValue(number, out entry);
        if (view.Async is { } asyncOwner) {
            for (var owner = asyncOwner; owner is not null; owner = owner.Older) {
                budget.Work(1); if (owner.Rows!.TryGetValue(number, out entry)) return true;
            }
        }
        else for (var owner = view.Sync; owner is not null; owner = owner.Older) {
            budget.Work(1); if (owner.Rows.TryGetValue(number, out entry)) return true;
        }
        entry = default; return false;
    }
    private bool SignatureDefinitionAt(SignatureView view, Reference reference, out long offset, out long? member)
    {
        offset = 0; member = null;
        if (!SignatureViewEntry(view, reference.Object, out var entry) || entry.Generation != reference.Generation
            || entry.Kind is EntryKind.Free or EntryKind.Null) return false;
        offset = entry.Offset;
        if (entry.Kind == EntryKind.Compressed) {
            if (!SignatureViewEntry(view, entry.Offset, out var container) || container.Kind != EntryKind.Ordinary) throw SignatureMalformed();
            offset = container.Offset; member = entry.MemberIndex;
        }
        return true;
    }
    private PdfSignatureDefinition SignatureDefinition(SignatureView observed, List<SignatureView> views, Reference owner, string slot)
    {
        if (!SignatureDefinitionAt(observed, owner, out long offset, out long? member)) throw SignatureMalformed();
        int defined = observed.Index;
        foreach (var view in views) {
            budget.Work(1);
            if (SignatureDefinitionAt(view, owner, out var candidate, out var candidateMember) && candidate == offset && candidateMember == member)
                defined = Math.Max(defined, view.Index);
        }
        return new(defined, owner.Object, owner.Generation, offset, member, slot);
    }
}
