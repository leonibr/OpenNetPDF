using System.Security.Cryptography;
using System.Text;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private List<SignatureView>? signatureEmbeddedViews;
    private readonly List<byte[]> embeddedPayloads = new();
    private long embeddedDecoded;

    private void ClearEmbeddedEvidence()
    {
        foreach (var bytes in embeddedPayloads) { CryptographicOperations.ZeroMemory(bytes); budget.ReleaseStorage(PatternPayloadStorage(bytes.Length)); }
        embeddedPayloads.Clear(); signatureEmbeddedViews = null; embeddedDecoded = 0;
    }

    private async ValueTask<PdfEmbeddedEvidenceAcquisition> AcquireEmbeddedEvidence(PdfEmbeddedEvidenceRequest request, bool asynchronous)
    {
        var views = signatureEmbeddedViews ?? throw new InvalidOperationException("Historical signature views are unavailable.");
        budget.Storage(1024);
        var stores = new List<EmbeddedStore>(); var artifacts = new List<EmbeddedArtifact>();
        var references = new List<EmbeddedReference>(); var vriEntries = new List<EmbeddedVri>();
        List<EmbeddedPhysicalExtent>? currentExtents = null;
        HashSet<(long, int)>? extentIdentities = null;
        foreach (var view in views)
        {
            budget.Work(1); if (!request.Historical && view.Index != 0) continue;
            if (stores.Count == request.Stores) throw budget.Limit("MaxEmbeddedStores");
            var savedIndex = index; var savedAsync = asyncLookup; var savedSections = historicalSections;
            var savedResolved = resolved; var savedResolving = resolving;
            var savedVersion = VersionInfo; var savedSourceVersion = budget.SourceVersionInfo;
            SortedDictionary<long, Entry>? syncMap = null; SortedDictionary<long, AsyncOwnedEntry>? asyncMap = null; long held = 0;
            try
            {
                if (view.Async is { } owner) { asyncMap = BuildAsyncView(owner, owner.DeclaredSize, null, out held); asyncLookup = asyncMap; }
                else if (view.Sync is { } sync)
                {
                    budget.Storage(256); held = 256; syncMap = new();
                    for (var section = sync; section is not null; section = section.Older)
                        foreach (var row in section.Rows)
                        {
                            budget.Work(1); if (row.Key >= sync.Size || syncMap.ContainsKey(row.Key)) continue;
                            budget.Storage(160); held += 160; syncMap.Add(row.Key, row.Value);
                        }
                    index = syncMap; historicalSections = sync;
                }
                budget.Storage(512); held += 512; resolved = new(); resolving = new();
                if (request.ChronologyStep is not null)
                {
                    budget.Storage(512); currentExtents = new(); extentIdentities = new();
                    request.ChronologyStep();
                    long end = signatureRevisionEnds![view.Xref];
                    budget.Storage(128); currentExtents.Add(new(view.Xref, end - view.Xref, true));
                }
                await Store(view).ConfigureAwait(false);
                if (currentExtents is not null)
                {
                    budget.Storage(64L + 8L * currentExtents.Count); budget.Work(currentExtents.Count);
                    stores[^1] = stores[^1] with { Extents = currentExtents.ToArray() };
                }
            }
            finally
            {
                resolved.Clear(); resolving.Clear(); resolved = savedResolved; resolving = savedResolving;
                index = savedIndex; asyncLookup = savedAsync; historicalSections = savedSections;
                VersionInfo = savedVersion; budget.SourceVersionInfo = savedSourceVersion;
                syncMap?.Clear(); asyncMap?.Clear(); budget.ReleaseStorage(held);
                currentExtents?.Clear(); extentIdentities?.Clear(); currentExtents = null; extentIdentities = null;
            }
        }
        budget.Storage(256L + 8L * (stores.Count + artifacts.Count + references.Count + vriEntries.Count));
        budget.Work(stores.Count + artifacts.Count + references.Count + vriEntries.Count);
        return new(stores.ToArray(), artifacts.ToArray(), references.ToArray(), vriEntries.ToArray());

        async ValueTask<Value> Resolve(Value value, int depth)
        {
            if (depth > request.Depth) throw budget.Limit("MaxEmbeddedDepth");
            var seen = new HashSet<(long, int)>(); budget.Storage(128);
            while (value is Reference reference)
            {
                budget.Work(1);
                if (depth++ > request.Depth) throw budget.Limit("MaxEmbeddedDepth");
                budget.Storage(128); if (!seen.Add((reference.Object, reference.Generation))) throw SignatureMalformed();
                await Extent(reference, depth).ConfigureAwait(false);
                value = await RevisionResolve(reference, depth, asynchronous).ConfigureAwait(false);
            }
            return value;
        }

        async ValueTask Store(SignatureView view)
        {
            int storeIndex = stores.Count; budget.Storage(384);
            var root = RequiredReference(view.Trailer, "Root");
            await Extent(root, 0).ConfigureAwait(false);
            var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RequireName(catalog, "Type", "Catalog");
            var profile = await Profile(catalog).ConfigureAwait(false);
            if (!TryGet(catalog, "DSS", out var raw) || raw is Null)
            { stores.Add(new(storeIndex, view.Index, null, EmbeddedEvidenceReason.MissingStore)); return; }
            var definition = SignatureDefinition(view, views, raw as Reference ?? root, raw is Reference ? "" : "DSS");
            if (await Resolve(raw, 1).ConfigureAwait(false) is not Dictionary dss)
            { stores.Add(new(storeIndex, view.Index, definition, EmbeddedEvidenceReason.InvalidStoreShape)); return; }
            stores.Add(new(storeIndex, view.Index, definition, profile));
            budget.Storage(256); var members = new HashSet<(EmbeddedEvidenceKind, int)>();
            await Collection(dss, "Certs", EmbeddedEvidenceKind.Certificate, null, profile).ConfigureAwait(false);
            await Collection(dss, "CRLs", EmbeddedEvidenceKind.Crl, null, profile).ConfigureAwait(false);
            await Collection(dss, "OCSPs", EmbeddedEvidenceKind.Ocsp, null, profile).ConfigureAwait(false);
            if (!TryGet(dss, "VRI", out var table) || table is Null) return;
            if (await Resolve(table, 2).ConfigureAwait(false) is not Dictionary vri)
            { stores[storeIndex] = stores[storeIndex] with { Reason = EmbeddedEvidenceReason.InvalidStoreShape }; return; }
            foreach (var pair in vri.Items)
            {
                budget.Work(1); if (vriEntries.Count == request.VriEntries) throw budget.Limit("MaxEmbeddedVriEntries");
                budget.Storage(512L + 4L * pair.Key.Length); budget.Work(pair.Key.Length);
                string key = Encoding.Latin1.GetString(pair.Key); int vriIndex = vriEntries.Count;
                var reason = profile; var signatureIndices = new List<int>(); var identities = new List<PdfSignatureDefinition>();
                bool canonical = pair.Key.Length == 40 && vri.EscapedKeys?.Contains(pair.Key) != true;
                foreach (byte b in pair.Key) { budget.Work(1); canonical &= b is >= (byte)'0' and <= (byte)'9' or >= (byte)'A' and <= (byte)'F'; }
                if (!canonical) reason = EmbeddedEvidenceReason.InvalidVriKey;
                else
                {
                    foreach (var binding in request.Bindings)
                    {
                        budget.Work(40);
                        if (binding.Identifier != key) continue;
                        budget.Storage(64); signatureIndices.Add(binding.SignatureIndex);
                        bool distinct = true;
                        foreach (var identity in identities) { budget.Work(1); if (identity == binding.Definition) distinct = false; }
                        if (distinct) { budget.Storage(64); identities.Add(binding.Definition); }
                    }
                    if (identities.Count == 0) reason = EmbeddedEvidenceReason.MissingSignatureAssociation;
                    else if (identities.Count > 1) reason = EmbeddedEvidenceReason.AmbiguousSignatureAssociation;
                    else if (view.Index >= identities[0].RevisionIndex) reason = EmbeddedEvidenceReason.InvalidChronology;
                }
                int firstReference = references.Count; string? time = null; bool timestamp = false;
                if (await Resolve(pair.Value, 3).ConfigureAwait(false) is not Dictionary entry) reason = EmbeddedEvidenceReason.InvalidStoreShape;
                else
                {
                    await Collection(entry, "Cert", EmbeddedEvidenceKind.Certificate, vriIndex, reason).ConfigureAwait(false);
                    await Collection(entry, "CRL", EmbeddedEvidenceKind.Crl, vriIndex, reason).ConfigureAwait(false);
                    await Collection(entry, "OCSP", EmbeddedEvidenceKind.Ocsp, vriIndex, reason).ConfigureAwait(false);
                    if (TryGet(entry, "TU", out var tu) && tu is not Null)
                    {
                        var actual = await Resolve(tu, 4).ConfigureAwait(false);
                        if (actual is Text text) { budget.Storage(128L + 2L * text.Bytes.Length); budget.Work(text.Bytes.Length); time = Encoding.Latin1.GetString(text.Bytes); }
                        else reason = EmbeddedEvidenceReason.InvalidStoreShape;
                    }
                    if (TryGet(entry, "TS", out var ts) && ts is not Null)
                    { timestamp = true; await Occurrence(ts, EmbeddedEvidenceKind.Timestamp, vriIndex, "TS", EmbeddedEvidenceReason.TimestampNotEvaluated).ConfigureAwait(false); }
                }
                if (reason == EmbeddedEvidenceReason.None)
                    for (int i = firstReference; i < references.Count; i++)
                    {
                        budget.Work(1); if (references[i].Kind != EmbeddedEvidenceKind.Timestamp && references[i].Reason != EmbeddedEvidenceReason.None)
                        { reason = references[i].Reason; break; }
                    }
                budget.Storage(128L + 4L * (signatureIndices.Count + references.Count - firstReference));
                var referenceIndices = new int[references.Count - firstReference];
                for (int i = 0; i < referenceIndices.Length; i++)
                {
                    budget.Work(1); referenceIndices[i] = firstReference + i;
                    if (reason != EmbeddedEvidenceReason.None && references[firstReference + i].Reason == EmbeddedEvidenceReason.None)
                        references[firstReference + i] = references[firstReference + i] with { Reason = reason };
                }
                vriEntries.Add(new(vriIndex, storeIndex, key, reason, signatureIndices.ToArray(), referenceIndices, time, timestamp));
            }

            async ValueTask Collection(Dictionary owner, string name, EmbeddedEvidenceKind kind, int? vriIndex, EmbeddedEvidenceReason reason)
            {
                if (!TryGet(owner, name, out var value) || value is Null) return;
                if (await Resolve(value, vriIndex is null ? 2 : 4).ConfigureAwait(false) is not Array array)
                {
                    if (vriIndex is null) stores[storeIndex] = stores[storeIndex] with { Reason = EmbeddedEvidenceReason.InvalidArrayShape };
                    AddReference(kind, vriIndex, null, null, name, EmbeddedEvidenceReason.InvalidArrayShape); return;
                }
                for (int i = 0; i < array.Items.Count; i++)
                { budget.Work(1); await Occurrence(array.Items[i], kind, vriIndex, name + "[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", reason).ConfigureAwait(false); }
            }
            async ValueTask Occurrence(Value rawArtifact, EmbeddedEvidenceKind kind, int? vriIndex, string slot, EmbeddedEvidenceReason reason)
            {
                if (references.Count == request.References) throw budget.Limit("MaxEmbeddedReferences");
                if (rawArtifact is not Reference reference)
                { AddReference(kind, vriIndex, null, null, slot, EmbeddedEvidenceReason.IndirectStreamRequired); return; }
                await Extent(reference, 3).ConfigureAwait(false);
                var identity = SignatureDefinition(view, views, reference, ""); int? artifactIndex = null;
                foreach (var candidate in artifacts)
                { budget.Work(1); if (candidate.Definition == identity && candidate.Kind == kind) { artifactIndex = candidate.Index; break; } }
                if (vriIndex is not null && kind != EmbeddedEvidenceKind.Timestamp
                    && (artifactIndex is null || !members.Contains((kind, artifactIndex.Value))))
                {
                    if (!SignatureViewEntry(view, reference.Object, out var entry)) throw SignatureMalformed();
                    if (entry.Kind == EntryKind.Ordinary) _ = await FeatureObject(reference, entry, asynchronous).ConfigureAwait(false);
                    else _ = await RevisionResolve(reference, 3, asynchronous).ConfigureAwait(false);
                    AddReference(kind, vriIndex, artifactIndex, identity, slot, EmbeddedEvidenceReason.InvalidMembership); return;
                }
                if (artifactIndex is null)
                {
                    if (artifacts.Count == request.Artifacts) throw budget.Limit("MaxEmbeddedArtifacts");
                    budget.Storage(256); var artifact = new EmbeddedArtifact(artifacts.Count, identity, view.Index, kind);
                    artifactIndex = artifact.Index; artifacts.Add(artifact);
                    if (!SignatureViewEntry(view, reference.Object, out var physical)) throw SignatureMalformed();
                    if (physical.Kind != EntryKind.Ordinary) artifact.Reason = EmbeddedEvidenceReason.IndirectStreamRequired;
                    else
                    {
                        var header = await FeatureObject(reference, physical, asynchronous).ConfigureAwait(false);
                        if (!header.Stream || header.Value is not Dictionary dictionary) artifact.Reason = EmbeddedEvidenceReason.IndirectStreamRequired;
                        else
                        {
                            artifact.EncodedBytes = await FeatureLength(dictionary, asynchronous).ConfigureAwait(false);
                            if (TryGet(dictionary, "F", out var locator) && locator is not Null
                                || TryGet(dictionary, "FFilter", out _) || TryGet(dictionary, "FDecodeParms", out _)) artifact.Reason = EmbeddedEvidenceReason.ExternalDataUnsupported;
                            else
                            {
                                try { artifact.Bytes = await ReadEmbeddedPayload(reference, identity.PhysicalOffset, kind, request, asynchronous).ConfigureAwait(false); }
                                catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId != "PDF-050" && !error.Data.Contains("PdfLibrary.CleanupFailed"))
                                { artifact.Reason = EmbeddedEvidenceReason.UnsupportedFilter; }
                            }
                        }
                    }
                }
                artifacts[artifactIndex.Value].FirstReferencedRevision = Math.Max(artifacts[artifactIndex.Value].FirstReferencedRevision, view.Index);
                if (vriIndex is null) { budget.Storage(128); members.Add((kind, artifactIndex.Value)); }
                AddReference(kind, vriIndex, artifactIndex, identity, slot, reason);
            }
            void AddReference(EmbeddedEvidenceKind kind, int? vriIndex, int? artifact, PdfSignatureDefinition? identity, string slot, EmbeddedEvidenceReason reason)
            {
                if (references.Count == request.References) throw budget.Limit("MaxEmbeddedReferences");
                budget.Work(slot.Length + 1L); budget.Storage(256L + 2L * slot.Length);
                references.Add(new(references.Count, storeIndex, vriIndex, kind, artifact, identity, slot, reason));
            }
        }

        async ValueTask Extent(Reference reference, int depth)
        {
            if (currentExtents is null) return;
            request.ChronologyStep!();
            if (depth > request.Depth) throw budget.Limit("MaxEmbeddedDepth");
            if (extentIdentities!.Contains((reference.Object, reference.Generation))) return;
            budget.Storage(128); extentIdentities.Add((reference.Object, reference.Generation));
            Entry entry;
            if (asynchronous)
            {
                if (asyncLookup is null || !asyncLookup.TryGetValue(reference.Object, out var row)) throw SignatureMalformed();
                entry = row.Value;
            }
            else if (!index.TryGetValue(reference.Object, out entry)) throw SignatureMalformed();
            budget.Storage(128);
            if (entry.Kind != EntryKind.Ordinary)
            { currentExtents.Add(new(entry.Offset, 0, false)); return; }
            var header = await FeatureObject(reference, entry, asynchronous).ConfigureAwait(false);
            currentExtents.Add(new(entry.Offset, header.EndPosition - entry.Offset, true));
            // Stream framing and decoding may depend on indirect header values.
            if (header.Stream) await HeaderDependencies(header.Value, depth + 1).ConfigureAwait(false);
        }

        async ValueTask HeaderDependencies(Value value, int depth)
        {
            request.ChronologyStep!();
            if (depth > request.Depth) throw budget.Limit("MaxEmbeddedDepth");
            if (value is Reference reference) { await Extent(reference, depth).ConfigureAwait(false); return; }
            if (value is Dictionary dictionary)
                foreach (var pair in dictionary.Items) await HeaderDependencies(pair.Value, depth + 1).ConfigureAwait(false);
            else if (value is Array array)
                foreach (var child in array.Items) await HeaderDependencies(child, depth + 1).ConfigureAwait(false);
        }

        async ValueTask<EmbeddedEvidenceReason> Profile(Dictionary catalog)
        {
            if (VersionInfo?.EffectiveVersion is not { Major: 1, Minor: 7 }) return EmbeddedEvidenceReason.UnsupportedProfile;
            if (!TryGet(catalog, "Extensions", out var extensions) || extensions is Null) return EmbeddedEvidenceReason.MissingProfile;
            if (await Resolve(extensions, 1).ConfigureAwait(false) is not Dictionary table) return EmbeddedEvidenceReason.UnsupportedProfile;
            foreach (var pair in table.Items)
            {
                budget.Work(1); bool esic = Matches(pair.Key, "ESIC"), adbe = Matches(pair.Key, "ADBE");
                if (!esic && !adbe) continue;
                if (await Resolve(pair.Value, 2).ConfigureAwait(false) is not Dictionary extension) continue;
                if (TryGet(extension, "BaseVersion", out var baseValue) && baseValue is Name name && Matches(name.Bytes, "1.7")
                    && TryGet(extension, "ExtensionLevel", out var level) && level is Number { Integer: { } value }
                    && (esic && value == 1 || adbe && value == 8)) return EmbeddedEvidenceReason.None;
            }
            return EmbeddedEvidenceReason.UnsupportedProfile;
        }
    }
}
