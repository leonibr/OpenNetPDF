namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct OptionalInventoryAnchor(string Id, string Key);
    private OptionalInventoryAnchor[] optionalInventoryAnchors = [];
    private Page? optionalInventoryAnchorPage;
    private long optionalInventoryAnchorStorage;

    private bool OptionalMemberHasEmittedBinding(string id, Action<long> charge)
    {
        if (NativeOptionalMemberHasResourceBinding(id, charge)) return true;
        for (int i = 0; i < pageCount; i++) { charge(1); if (Contains(pages[i])) return true; }
        for (int i = 0; i < pageCount; i++) foreach (var slot in pages[i].AnnotationOrder)
        { charge(1); if (MatchesBinding(slot.Annotation?.Optional)) return true; }
        for (var group = transparencyGroups; group is not null; group = group.Next)
        { charge(1); if (group.Used && (MatchesBinding(group.OptionalContent) || Contains(group))) return true; }
        for (var pattern = patterns; pattern is not null; pattern = pattern.Next)
        { charge(1); if (pattern.Used && Contains(pattern)) return true; }
        for (var page = navigationLinks; page is not null; page = page.Next)
        {
            charge(1); if (page.Page.Index < 0) continue;
            foreach (var link in page.Links) { charge(1); if (MatchesBinding(link.OptionalContent)) return true; }
        }
        return false;
        bool MatchesBinding(OptionalContentBinding? binding)
            => binding is not null && OptionalIdEqual(binding.Id, id, charge);
        bool Contains(DrawingSurface surface)
        {
            for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
            for (int i = 0; i < chunk.Count; i++)
            {
                charge(1); var command = chunk.Commands[i];
                if (MatchesBinding(command.OptionalContent)
                    || command.Image?.Image.OptionalContentIdentity is OptionalContentBinding imageBinding && MatchesBinding(imageBinding)) return true;
            }
            return false;
        }
    }

    private bool NativeOptionalMemberHasResourceBinding(string id, Action<long> charge)
    {
        var membership = FindNativeOptionalDefinition(id, charge);
        if (membership is null) return false;
        for (int i = 0; i < pageCount; i++)
        { charge(1); if (pages[i].Copied is { } copied && Scope(copied.Resources)) return true; }
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        foreach (var obj in batch.Objects)
        {
            charge(1); if (!obj.SaveReachable) continue;
            if (obj.StreamKind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.Image
                && Field(obj.Value, "OC") is { } raw && Same(raw)) return true;
            if (obj.StreamKind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern
                && Field(obj.Value, "Resources") is { } resources && Scope(resources)) return true;
        }
        for (var page = navigationLinks; page is not null; page = page.Next)
        foreach (var link in page.Links)
        { charge(1); if (page.Page.Index >= 0 && link.Native is { } native && Field(native, "OC") is { } raw && Same(raw)) return true; }
        for (int i = 0; i < pageCount; i++) foreach (var slot in pages[i].AnnotationOrder)
        { charge(1); if (slot.Annotation is { } annotation && Field(annotation.Native.Value, "OC") is { } raw && Same(raw)) return true; }
        return false;

        bool Same(CopiedPdfValue value) => ReferenceEquals(value, membership)
            || value.Kind == CopiedPdfKind.Reference && membership.Kind == CopiedPdfKind.Reference
                && ReferenceEquals(value.Target, membership.Target);
        CopiedPdfValue? Field(CopiedPdfValue raw, string key)
        {
            var value = CopiedDereference(raw, charge);
            foreach (var entry in value.Entries) { charge(1); if (CopiedKey(entry.Name, key, charge)) return entry.Value; }
            return null;
        }
        bool Scope(CopiedPdfValue resources)
        {
            if (Field(resources, "Properties") is not { } raw) return false;
            var properties = CopiedDereference(raw, charge);
            foreach (var entry in properties.Entries) { charge(1); if (Same(entry.Value)) return true; }
            return false;
        }
    }

    private void PrepareOptionalInventoryAnchors(Action<long> charge, string operation)
    {
        ReleaseOptionalInventoryAnchors();
        if (optionalContent is not { } graph || pageCount == 0) return;
        int count = 0;
        foreach (var member in graph.Memberships)
        { charge(1); if (!OptionalMemberHasEmittedBinding(member.Id, charge)) count++; }
        if (count == 0) return;
        long nodes = checked(optionalContentNodes + VisitOptionalCommands(null, charge) + 1L + 2L * count);
        RequireCapacity(options.MaxOptionalContentNodes, nodes, "MaxOptionalContentNodes", operation);
        long bytes = ImportArrayStorage(count, 16);
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, bytes, "MaxAccountedStorageBytes", operation);
        liveStorage += bytes; optionalInventoryAnchorStorage = bytes;
        try
        {
            charge(count); optionalInventoryAnchors = new OptionalInventoryAnchor[count];
            optionalInventoryAnchorPage = pages[0];
            int at = 0; long text = optionalContentTextBytes;
            for (int i = 0; i < graph.Memberships.Count; i++)
            {
                charge(1); var member = graph.Memberships[i];
                if (OptionalMemberHasEmittedBinding(member.Id, charge)) continue;
                RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 256, "MaxAccountedStorageBytes", operation);
                liveStorage += 256; optionalInventoryAnchorStorage += 256;
                string key = PatternScopeKey(pages[0], "Properties", "AMOCInventory", i + 1, charge);
                long keyStorage = checked(128L + 2L * key.Length);
                if (keyStorage > 256) throw ContentLimit("MaxAccountedStorageBytes", operation);
                optionalInventoryAnchors[at++] = new(member.Id, key);
                liveStorage -= 256 - keyStorage; optionalInventoryAnchorStorage -= 256 - keyStorage;
                text = checked(text + key.Length);
                RequireCapacity(options.MaxOptionalContentTextBytes, text, "MaxOptionalContentTextBytes", operation);
            }
        }
        catch { ReleaseOptionalInventoryAnchors(); throw; }
    }

    private bool HasOptionalInventoryAnchors(DrawingSurface surface, bool scopePageResources)
        => optionalInventoryAnchors.Length != 0 && ReferenceEquals(surface, optionalInventoryAnchorPage)
            && scopePageResources == UsePatternPageScope(optionalInventoryAnchorPage!);

    private void EmitOptionalInventoryAnchorEntries(DrawingSurface surface, bool scopePageResources,
        TextFragment emit, Action<long> charge)
    {
        if (!HasOptionalInventoryAnchors(surface, scopePageResources)) return;
        Span<char> buffer = stackalloc char[128];
        foreach (var anchor in optionalInventoryAnchors)
        {
            charge(128);
            int n = FormatColorPatternResource("AMOCInventory", 0, anchor.Key, OptionalContentObject(anchor.Id, charge), buffer, ColorPatternEmissionOrigin(true));
            emit(buffer[..n]);
        }
    }

    private async ValueTask WriteOptionalInventoryAnchorEntriesAsync(BlankAsyncWriter writer,
        DrawingSurface surface, bool scopePageResources)
    {
        try
        {
            if (!HasOptionalInventoryAnchors(surface, scopePageResources)) return;
            foreach (var anchor in optionalInventoryAnchors)
            {
                writer.ChargeGeometry(128);
                int n = FormatColorPatternResource("AMOCInventory", 0, anchor.Key,
                    OptionalContentObject(anchor.Id, writer.ChargeGeometry), writer.Characters!, writer.BytesWritten);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
            }
        }
        finally { writer = null!; surface = null!; }
    }

    private void ReleaseOptionalInventoryAnchors()
    {
        Array.Clear(optionalInventoryAnchors); optionalInventoryAnchors = []; optionalInventoryAnchorPage = null;
        liveStorage -= optionalInventoryAnchorStorage; optionalInventoryAnchorStorage = 0;
    }
}
