namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private enum SourceMarkerKind { Neutral, ActualText, OptionalContent }
    private bool sourceInertOptionalContent;
    private void RecordSourceInertOptionalContent()
    {
        sourceInertOptionalContent = true;
        if (currentTransparencyResource is { } node) node.InertOptionalContent = true;
    }

    private void RecordSourceInertOptionalScope(Dictionary resources, long origin)
    {
        if (sourceOptionalContent is not { } context) return;
        foreach (var scope in context.InertScopes)
        { budget.Work(1, origin); if (ReferenceEquals(scope, resources)) return; }
        context.Node(); context.Add(context.InertScopes, resources);
    }
    private readonly record struct SourceMarker(SourceMarkerKind Kind, int FormDepth, string? Membership, long Origin, bool Visible);

    private Dictionary CanonicalOptionalObjectDictionary(Dictionary dictionary, Reference identity)
        => (Dictionary)CanonicalizeOptionalObjectSlot(identity, "ObjectDictionary", dictionary)!;

    private void ReadOptionalObjectMembership(Dictionary dictionary, long origin)
    {
        if (!TryGet(dictionary, "OC", out var raw)) return;
        if (ResolveOptionalValue(raw, origin) is Null) return;
        if (importCopier is not null && sourceOptionalContent is not { Active: true }) RecordSourceInertOptionalContent();
        if (ReadSourceOptionalMembership(raw, origin) is null && sourceOptionalContent is { Active: true })
            throw OptionalMalformed(origin);
    }

    private async ValueTask ReadOptionalObjectMembershipAsync(Dictionary dictionary, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (!TryGet(dictionary, "OC", out var raw)) return;
        if (await ResolveOptionalValueAsync(raw, origin).ConfigureAwait(false) is Null) return;
        if (importCopier is not null && sourceOptionalContent is not { Active: true }) RecordSourceInertOptionalContent();
        if (await ReadSourceOptionalMembershipAsync(raw, origin).ConfigureAwait(false) is null
            && sourceOptionalContent is { Active: true }) throw OptionalMalformed(origin);
    }

    private void ReadOptionalPropertyResources(Dictionary resources, long origin)
    {
        if (!TryGet(resources, "Properties", out var raw)) return;
        origin = raw is Reference reference ? AttachmentOwnerOrigin(reference, sourceOptionalContent?.Origin ?? origin, false)
            : sourceOptionalContent?.Origin ?? origin;
        var value = ResolveOptionalValue(raw, origin);
        if (value is Null) return;
        if (value is not Dictionary properties) throw OptionalMalformed(origin);
        foreach (var pair in properties.Items)
        {
            budget.Work(1, origin);
            if (ResolveOptionalValue(pair.Value, origin) is not Dictionary) throw OptionalMalformed(origin);
            bool previousInert = sourceInertOptionalContent;
            sourceInertOptionalContent = false;
            try
            {
                _ = ReadSourceOptionalMembership(pair.Value, origin);
                if (sourceInertOptionalContent) RecordSourceInertOptionalScope(resources, origin);
            }
            finally { sourceInertOptionalContent |= previousInert; }
        }
    }

    private async ValueTask ReadOptionalPropertyResourcesAsync(Dictionary resources, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (!TryGet(resources, "Properties", out var raw)) return;
        origin = raw is Reference reference ? AttachmentOwnerOrigin(reference, sourceOptionalContent?.Origin ?? origin, true)
            : sourceOptionalContent?.Origin ?? origin;
        var value = await ResolveOptionalValueAsync(raw, origin).ConfigureAwait(false);
        if (value is Null) return;
        if (value is not Dictionary properties) throw OptionalMalformed(origin);
        foreach (var pair in properties.Items)
        {
            budget.Work(1, origin);
            if (await ResolveOptionalValueAsync(pair.Value, origin).ConfigureAwait(false) is not Dictionary) throw OptionalMalformed(origin);
            bool previousInert = sourceInertOptionalContent;
            sourceInertOptionalContent = false;
            try
            {
                _ = await ReadSourceOptionalMembershipAsync(pair.Value, origin).ConfigureAwait(false);
                if (sourceInertOptionalContent) RecordSourceInertOptionalScope(resources, origin);
            }
            finally { sourceInertOptionalContent |= previousInert; }
        }
    }

    private void BeginSourceMarkedContent(TextProgram state, Value?[] operands, int count, int formDepth,
        Dictionary? resources, long origin, bool properties, bool point = false)
    {
        var pending = BeginSourceMarkedContentCore(state, operands, count, formDepth, resources, origin, properties, point, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous marked-content admission suspended.");
        pending.GetAwaiter().GetResult();
    }

    private ValueTask BeginSourceMarkedContentAsync(TextProgram state, Value?[] operands, int count, int formDepth,
        Dictionary? resources, long origin, bool properties, bool point = false)
        => BeginSourceMarkedContentCore(state, operands, count, formDepth, resources, origin, properties, point, true);

    private async ValueTask BeginSourceMarkedContentCore(TextProgram state, Value?[] operands, int count, int formDepth,
        Dictionary? resources, long origin, bool properties, bool point, bool asynchronous)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (count != (properties ? 2 : 1) || operands[0] is not Name tag) throw OptionalMalformed(origin);
        SourceMarkerKind kind = SourceMarkerKind.Neutral; string? membership = null; Dictionary? structureProperties = null; bool structureObserved = false;
        if (properties)
        {
            Value raw = operands[1] ?? throw OptionalMalformed(origin);
            if (raw is Name name)
            {
                if (resources is null || !TryGet(resources, "Properties", out var rawList)) throw OptionalMalformed(origin);
                var list = asynchronous ? await ResolveOptionalValueAsync(rawList, origin).ConfigureAwait(false) : ResolveOptionalValue(rawList, origin);
                if (list is not Dictionary dictionary || !dictionary.Items.TryGetValue(name.Bytes, out var property)) throw OptionalMalformed(origin);
                raw = property;
            }
            else if (raw is not Dictionary) throw OptionalMalformed(origin);
            var value = asynchronous ? await ResolveOptionalValueAsync(raw, origin).ConfigureAwait(false) : ResolveOptionalValue(raw, origin);
            if (value is not Dictionary attributes) throw OptionalMalformed(origin);
            structureProperties = attributes;
            if (sourceStructure is { } structureData)
            {
                try { _ = await BeginSourceStructureMarker(structureData, structureWitnessPage, formDepth, attributes, Matches(tag.Bytes, "Artifact"), point, state.StructureStream, state.StructureExecution,state.StructureAppearanceExecution).ConfigureAwait(false); }
                catch (PdfException error) when (DeferStructureRefusalOnOpen(error)) { }
                structureObserved = true;
            }
            if (Matches(tag.Bytes, "OC"))
            {
                membership = asynchronous ? await ReadSourceOptionalMembershipAsync(raw, origin).ConfigureAwait(false)
                    : ReadSourceOptionalMembership(raw, origin);
                if (membership is not null) kind = SourceMarkerKind.OptionalContent;
            }
            if (TryGet(attributes, "ActualText", out _))
            {
                if (point) throw OptionalUnsupported(origin);
                var previous = operands[1]; operands[1] = attributes;
                try { BeginActualText(state, operands, count, formDepth, origin); }
                finally { operands[1] = previous; }
                kind = SourceMarkerKind.ActualText;
            }
        }
        if (!structureObserved && sourceStructure is { } structure)
        {
            try { _ = await BeginSourceStructureMarker(structure, structureWitnessPage, formDepth, structureProperties, Matches(tag.Bytes, "Artifact"), point, state.StructureStream, state.StructureExecution,state.StructureAppearanceExecution).ConfigureAwait(false); }
            catch (PdfException error) when (DeferStructureRefusalOnOpen(error)) { }
        }
        if (point) return;
        int maximum = sourceOptionalContent?.Limits.MaxOptionalContentDepth ?? budget.Limits.MaxOptionalContentDepth;
        if (state.MarkerDepth >= maximum) throw budget.Limit("MaxOptionalContentDepth", origin);
        sourceOptionalContent?.Node();
        if (state.MarkerDepth == state.Markers.Length)
        {
            int capacity = (int)Math.Min(Math.Min(maximum, System.Array.MaxLength), Math.Max(4L, state.Markers.Length * 2L));
            if (capacity <= state.MarkerDepth) throw budget.Limit("MaxOptionalContentDepth", origin);
            long storage = checked(64L + (long)capacity * System.Runtime.CompilerServices.Unsafe.SizeOf<SourceMarker>());
            budget.Work(checked(2L * capacity), origin); // Initial zeroing and eventual cleanup.
            budget.Storage(storage, origin);
            var replacement = new SourceMarker[capacity];
            for (int i = 0; i < state.MarkerDepth; i++) { budget.Work(1, origin); replacement[i] = state.Markers[i]; }
            var old = state.Markers; long oldStorage = state.MarkerStorage;
            state.Markers = replacement; state.MarkerStorage = storage;
            System.Array.Clear(old); old = null!; budget.ReleaseStorage(oldStorage);
        }
        bool visible = ExtractOptionalMembership(membership, origin);
        state.Markers[state.MarkerDepth++] = new(kind, formDepth, membership, origin, visible);
    }

    private void EndSourceMarkedContent(TextProgram state, int count, int formDepth, long origin)
    {
        if (count != 0 || state.MarkerDepth == 0 || state.Markers[state.MarkerDepth - 1].FormDepth != formDepth)
            throw OptionalMalformed(origin);
        var marker = state.Markers[state.MarkerDepth - 1];
        if (sourceStructure is { } structure) EndSourceStructureMarker(structure, structureWitnessPage, formDepth, state.StructureStream, state.StructureExecution,state.StructureAppearanceExecution);
        if (marker.Kind == SourceMarkerKind.ActualText) EndActualText(state, count, formDepth, origin);
        state.Markers[--state.MarkerDepth] = default;
    }

    private void FinishSourceMarkerProgram(TextProgram state, int formDepth, long origin)
    {
        if (state.MarkerDepth != 0 && state.Markers[state.MarkerDepth - 1].FormDepth == formDepth)
            throw OptionalMalformed(origin);
    }

    private void ClearSourceMarkerState(TextProgram? state)
    {
        if (state is null) return;
        var markers = state.Markers;
        long storage = state.MarkerStorage;
        state.Markers = []; state.MarkerStorage = 0; state.MarkerDepth = 0;
        state.ActualText = null;
        state.ActualTextVisible = state.ActualTextHidden = false;
        state.OptionalObjectVisible = true;
        System.Array.Clear(markers); markers = null!;
        budget.ReleaseStorage(storage);
    }
}
