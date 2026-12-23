namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class SourceStructureStream(SourceStructurePage domain, int page)
    {
        internal readonly SourceStructurePage Domain = domain;
        internal readonly int Page = page;
        internal int Invocations;
        internal SourceStructureAppearanceSlot? Appearance;
        internal bool AppearanceAdmitted,AppearanceWitnessed;
    }

    private async ValueTask<int> ReadSourceStructureStream(SourceStructureData data, Dictionary mcr, int page)
    {
        var c = data.Context;
        if (!TryGet(mcr, "Stm", out var raw) || raw is not Reference reference) throw StructureMalformed(c.Origin);
        await IndexSourceStructureAppearances(data).ConfigureAwait(false);
        data.AppearanceSlots.TryGetValue(reference,out var appearance);
        if(appearance is {Shared:true})throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
        if(appearance is not null&&(appearance.Owner is null||appearance.Page!=page))throw StructureMalformed(c.Origin);
        if(appearance?.Owner is { } annotationOwner)
        {
            var ownerHeader=c.Asynchronous?await ReadImportObjectAsync(annotationOwner).ConfigureAwait(false):ReadImportObject(annotationOwner);
            if(ownerHeader.Stream||ownerHeader.Value is not Dictionary ownerDictionary)throw StructureMalformed(c.Origin);
            if(await c.Get(ownerDictionary,"StructParents").ConfigureAwait(false) is not null)
            {
                if(await c.Get(ownerDictionary,"StructParent").ConfigureAwait(false) is not null)throw StructureMalformed(c.Origin);
                throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
            }
        }
        if(await c.Get(mcr,"StmOwn").ConfigureAwait(false) is not null)
        {
            if(!TryGet(mcr,"StmOwn",out var owner)||owner is not Reference ownerReference)throw StructureMalformed(c.Origin);
            if(appearance is null)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
            if(ownerReference!=appearance.Owner)throw StructureMalformed(c.Origin);
        }
        if (data.StreamIndex.TryGetValue(reference, out int existing))
        {
            if (data.Streams[existing].Page != page) throw StructureMalformed(c.Origin);
            return existing;
        }
        var header = c.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
        if (!header.Stream || header.Value is not Dictionary dictionary
            || await c.Get(dictionary, "Subtype").ConfigureAwait(false) is not Name subtype || !Matches(subtype.Bytes, "Form")) throw StructureMalformed(c.Origin);
        if (await c.Get(dictionary, "PatternType").ConfigureAwait(false) is not null) throw StructureUnsupported(c.Origin);
        if (await c.Get(dictionary, "StructParent").ConfigureAwait(false) is not null) throw StructureMalformed(c.Origin);
        if (await c.Get(dictionary, "StructParents").ConfigureAwait(false) is not Number { Integer: >= 0 and <= int.MaxValue } key) throw StructureMalformed(c.Origin);
        int parentKey = (int)key.Integer!.Value;
        if (data.PageKeys.ContainsKey(parentKey) || data.ObjectKeys.ContainsKey(parentKey) || data.StreamKeys.ContainsKey(parentKey)) throw StructureMalformed(c.Origin);
        c.Reserve(768); int index = data.Streams.Count;
        var domain = new SourceStructurePage(reference, dictionary) { ParentKey = parentKey };
        c.Add(data.Streams, new SourceStructureStream(domain, page){Appearance=appearance});
        data.StreamIndex.Add(reference, index); data.StreamKeys.Add(parentKey, index);
        return index;
    }

    private async ValueTask AdmitSourceStructureStreamParent(Dictionary dictionary, Reference? identity, bool asynchronous)
    {
        if (!TryGet(dictionary, "StructParents", out var raw)) return;
        var value = asynchronous ? await PatternResolveAsync(raw).ConfigureAwait(false) : PatternResolve(raw);
        if (value is Null) return;
        if (sourceStructure is not { } data)
        {
            if (CanDeferStructureAdmissionOnOpen) return;
            if (importCopier?.HasStructureProjection == true) return;
            throw MissingStructureParent();
        }
        var c = data.Context; c.Node();
        if (value is not Number { Integer: >= 0 and <= int.MaxValue } key) throw StructureMalformed(c.Origin);
        if (identity is null) throw StructureMalformed(c.Origin);
        if (!data.StreamIndex.TryGetValue(identity, out int index)) throw SourceObjectBoundary("I46-stream-inverse-without-association", c.Origin);
        if (data.Streams[index].Domain.ParentKey != key.Integer) throw StructureMalformed(c.Origin);
        if (TryGet(dictionary, "StructParent", out var scalar) && await c.Resolve(scalar).ConfigureAwait(false) is not Null) throw StructureMalformed(c.Origin);
        var stream=data.Streams[index];
        if(stream.Appearance is { } appearance)
        {
            if(!stream.AppearanceAdmitted||structureAppearanceAdmissionOwner!=appearance.Owner||structureNonordinaryResourceDepth!=0||currentTransparencyResource?.MaskSource==true)
                throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
            return;
        }
        if(structureAppearanceAdmissionOwner is not null)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
        if (formAppearanceContext is not null || annotationGeometryObserver is not null || structureNonordinaryResourceDepth != 0 || currentTransparencyResource?.MaskSource == true)
            throw SourceObjectBoundary("I46-stream-rendering-domain", c.Origin);
    }

    private bool ObserveSourceStructureStream(Reference identity, bool nonordinary, bool executing)
    {
        if (sourceStructure is not { } data || !data.StreamIndex.TryGetValue(identity, out int index)) return false;
        var c = data.Context; c.Node(); var stream = data.Streams[index];
        if(stream.Appearance is not null)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
        if(structureAppearanceAdmissionOwner is not null)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
        if (nonordinary || structureNonordinaryResourceDepth != 0 || formAppearanceContext is not null || currentTransparencyResource?.MaskSource == true)
            throw SourceObjectBoundary("I46-stream-rendering-domain", c.Origin);
        if (!executing || structureWitnessPage is not { } page || data.Completed) return false;
        if (stream.Page != page || ++stream.Invocations != 1) throw SourceObjectBoundary("I46-stream-rendering-domain", c.Origin);
        if (data.Pages[page].Active) throw SourceObjectBoundary("I46-stream-rendering-domain", c.Origin);
        foreach (var parent in data.Streams) { c.Node(); if (parent.Domain.Active) throw SourceObjectBoundary("I46-stream-rendering-domain", c.Origin); }
        return true;
    }
}
